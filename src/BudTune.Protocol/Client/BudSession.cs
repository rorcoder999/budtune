using BudTune.Protocol.Commands;
using BudTune.Protocol.Features;
using BudTune.Protocol.Framing;
using BudTune.Protocol.Messages;
using BudTune.Protocol.Safety;
using BudTune.Protocol.State;

namespace BudTune.Protocol.Client;

/// <summary>
/// Keeps a live picture of the buds: reads every confirmed setting on connect, follows the buds' own pushes, and
/// reconnects after a drop (1 s, 2 s, 5 s, then every 10 s). When the channel is busy twice in a row (the phone
/// holds it), it switches to on-demand mode: open, read or send, close, every <c>pollInterval</c> (spec §8).
/// </summary>
public sealed class BudSession : IAsyncDisposable
{
    private static readonly TimeSpan[] Backoff = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)];
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(2);

    private readonly Func<CancellationToken, Task<IBudTransport>> _connect;
    private readonly TimeSpan _pollInterval;
    private readonly Func<Exception, bool> _isChannelBusy;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _link = new(1, 1); // one on-demand connection at a time
    private readonly object _stateLock = new();
    private BudState _state = BudState.Empty;
    private volatile BudClient? _client;
    private Task? _loop;

    public event Action<BudState>? StateChanged;

    public BudState State { get { lock (_stateLock) return _state; } }

    /// <param name="connect">Opens the control channel (throws when the buds cannot be reached).</param>
    /// <param name="pollInterval">How often on-demand mode reads the buds.</param>
    /// <param name="isChannelBusy">Recognises "another device holds the channel" among connect failures.</param>
    /// <param name="delay">Waiting between attempts (tests pass a fast one).</param>
    public BudSession(Func<CancellationToken, Task<IBudTransport>> connect, TimeSpan pollInterval,
        Func<Exception, bool>? isChannelBusy = null, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _connect = connect;
        _pollInterval = pollInterval;
        _isChannelBusy = isChannelBusy ?? (_ => false);
        _delay = delay ?? Task.Delay;
    }

    /// <summary>Starts connecting in the background and returns at once.</summary>
    public Task StartAsync(CancellationToken ct)
    {
        _loop ??= Task.Run(() => RunAsync(CancellationTokenSource.CreateLinkedTokenSource(ct, _cts.Token).Token));
        return Task.CompletedTask;
    }

    /// <summary>
    /// Sends a feature command and then reads that setting back, so <see cref="State"/> shows what the buds report.
    /// Returns false when the buds are unreachable or refuse it. Commands outside the send policy throw
    /// <see cref="UnsafeCommandException"/> before anything is written.
    /// </summary>
    public async Task<bool> SendAsync((ushort Code, byte[] Payload) cmd, CancellationToken ct)
    {
        SendPolicy.EnsureAllowed(cmd.Code, cmd.Payload);
        if (_client is { } live)
        {
            try { return await SendOnAsync(live, cmd, ct).ConfigureAwait(false); }
            catch (Exception ex) when (ex is IOException or TimeoutException) { return false; }
        }
        if (!State.OnDemand) return false;

        await _link.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var client = await TryOpenAsync(ct).ConfigureAwait(false);
            if (client is null) return false;
            await using (client.ConfigureAwait(false))
            {
                try { return await SendOnAsync(client, cmd, ct).ConfigureAwait(false); }
                catch (Exception ex) when (ex is IOException or TimeoutException) { return false; }
            }
        }
        finally { _link.Release(); }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        var attempt = 0;
        var busy = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (State.OnDemand)
                {
                    await PollOnceAsync(ct).ConfigureAwait(false);
                    await _delay(_pollInterval, ct).ConfigureAwait(false);
                    continue;
                }
                IBudTransport transport;
                try { transport = await _connect(ct).ConfigureAwait(false); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    busy = _isChannelBusy(ex) ? busy + 1 : 0;
                    if (busy >= 2)
                    {
                        Update(s => s with { OnDemand = true });
                        await _delay(_pollInterval, ct).ConfigureAwait(false);
                        continue;
                    }
                    await _delay(Backoff[Math.Min(attempt++, Backoff.Length - 1)], ct).ConfigureAwait(false);
                    continue;
                }
                busy = 0;
                attempt = 0;
                await RunLiveAsync(transport, ct).ConfigureAwait(false);
                await _delay(Backoff[attempt++], ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
        }
    }

    private async Task RunLiveAsync(IBudTransport transport, CancellationToken ct)
    {
        var client = NewClient(transport);
        await using (client.ConfigureAwait(false))
        {
            try
            {
                _client = client;
                await RefreshAsync(client, ct).ConfigureAwait(false);
                Update(s => s with { Connected = true });
                try { await client.Completion.WaitAsync(ct).ConfigureAwait(false); }
                catch (Exception ex) when (ex is not OperationCanceledException) { /* link failed */ }
            }
            catch (Exception ex) when (ex is IOException or TimeoutException) { /* dropped while reading */ }
            finally
            {
                _client = null;
                Update(s => s with { Connected = false });
            }
        }
    }

    private async Task PollOnceAsync(CancellationToken ct)
    {
        await _link.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var client = await TryOpenAsync(ct).ConfigureAwait(false);
            if (client is null) return;
            await using (client.ConfigureAwait(false))
            {
                try { await RefreshAsync(client, ct).ConfigureAwait(false); }
                catch (Exception ex) when (ex is IOException or TimeoutException) { /* try again next poll */ }
            }
        }
        finally { _link.Release(); }
    }

    private async Task<BudClient?> TryOpenAsync(CancellationToken ct)
    {
        try { return NewClient(await _connect(ct).ConfigureAwait(false)); }
        catch (Exception ex) when (ex is not OperationCanceledException) { return null; }
    }

    private BudClient NewClient(IBudTransport transport)
    {
        var client = new BudClient(transport, RequestTimeout, retries: 1);
        client.FrameReceived += OnFrame;
        return client;
    }

    private void OnFrame(OppoFrame frame)
    {
        switch (BudPush.Parse(frame))
        {
            case BatteryPush b: Update(s => s with { Battery = b.Report, LastBatteryAt = DateTimeOffset.Now }); break;
            case NoiseModePush n: Update(s => s with { Noise = n.Mode }); break;
            case GameModePush g: Update(s => s with { Toggles = With(s.Toggles, MiscToggle.GameMode, g.On) }); break;
            case ListeningTimePush l: Update(s => s with { ListeningMinutes = (l.LeftMinutes, l.RightMinutes) }); break;
        }
    }

    /// <summary>Reads every confirmed setting. A read the buds do not answer leaves its value as it was.</summary>
    private async Task RefreshAsync(BudClient c, CancellationToken ct)
    {
        await Step(async () =>
        {
            if (await ReadAsync(c, ((ushort)CommandCode.BatteryReq, []), ct) is { } p)
                Update(s => s with { Battery = BatteryReport.Parse(p), LastBatteryAt = DateTimeOffset.Now });
        });
        await Step(async () =>
        {
            if (await ReadAsync(c, ((ushort)CommandCode.FirmwareReq, []), ct) is { } p)
                Update(s => s with { Firmware = FirmwareInfo.Parse(p).Version });
        });
        await Step(() => ReadNoiseAsync(c, ct));
        await Step(() => ReadTouchAsync(c, ct));
        await Step(() => ReadTogglesAsync(c, Enum.GetValues<MiscToggle>(), ct));
        await Step(() => ReadEqAsync(c, ct));
        await Step(async () =>
        {
            if (await ReadAsync(c, OnboardEq.RequestCustom(), ct) is { } p)
                Update(s => s with { CustomEqs = OnboardEq.ParseCustom(p) });
        });
        await Step(() => ReadBassAsync(c, ct));
    }

    /// <summary>One read of the refresh: a reply we cannot parse skips that value; link failures still end the refresh.</summary>
    private static async Task Step(Func<Task> read)
    {
        try { await read().ConfigureAwait(false); }
        catch (ProtocolException) { }
    }

    private async Task ReadNoiseAsync(BudClient c, CancellationToken ct)
    {
        if (await ReadAsync(c, NoiseControl.Request(), ct) is { } p) Update(s => s with { Noise = NoiseControl.Parse(p) });
    }

    private async Task ReadTouchAsync(BudClient c, CancellationToken ct)
    {
        if (await ReadAsync(c, Touch.Request(), ct) is { } p) Update(s => s with { Touch = Touch.Parse(p) });
    }

    private async Task ReadTogglesAsync(BudClient c, MiscToggle[] which, CancellationToken ct)
    {
        if (await ReadAsync(c, MiscToggles.Request(which), ct) is not { } p) return;
        var read = MiscToggles.Parse(p);
        Update(s =>
        {
            var merged = new Dictionary<MiscToggle, bool>(s.Toggles ?? new Dictionary<MiscToggle, bool>());
            foreach (var (k, v) in read) merged[k] = v;
            return s with { Toggles = merged };
        });
    }

    private async Task ReadEqAsync(BudClient c, CancellationToken ct)
    {
        if (await ReadAsync(c, OnboardEq.Request(), ct) is { } p) Update(s => s with { EqPreset = OnboardEq.ParseCurrent(p) });
    }

    private async Task ReadBassAsync(BudClient c, CancellationToken ct)
    {
        if (await ReadAsync(c, BassLevel.Request(), ct) is { } p) Update(s => s with { BassLevel = BassLevel.Parse(p) });
    }

    /// <summary>The reply payload, or null when the buds did not answer or answered something unexpected.</summary>
    private static async Task<byte[]?> ReadAsync(BudClient c, (ushort Code, byte[] Payload) cmd, CancellationToken ct)
    {
        try
        {
            var reply = await c.RequestAsync(cmd.Code, cmd.Payload, ct).ConfigureAwait(false);
            return reply.Payload is [0, ..] ? reply.Payload : null;
        }
        catch (TimeoutException) { return null; }
    }

    private async Task<bool> SendOnAsync(BudClient c, (ushort Code, byte[] Payload) cmd, CancellationToken ct)
    {
        var reply = await c.RequestAsync(cmd.Code, cmd.Payload, ct).ConfigureAwait(false);
        if (reply.Payload is not [0, ..]) return false;
        try
        {
            switch ((CommandCode)cmd.Code)
            {
                case CommandCode.AncConfigSet: await ReadNoiseAsync(c, ct).ConfigureAwait(false); break;
                case CommandCode.MiscConfigSet: await ReadTogglesAsync(c, [(MiscToggle)cmd.Payload[0]], ct).ConfigureAwait(false); break;
                case CommandCode.BassLevelSet: await ReadBassAsync(c, ct).ConfigureAwait(false); break;
                case CommandCode.EqPresetSet or CommandCode.CustomEqSet: await ReadEqAsync(c, ct).ConfigureAwait(false); break;
                case CommandCode.TouchConfigSet: await ReadTouchAsync(c, ct).ConfigureAwait(false); break;
                case CommandCode.VolumeEnhancerSet: Update(s => s with { VolumeEnhancer = cmd.Payload[0] == 1 }); break;
            }
        }
        catch (ProtocolException) { /* the write was accepted; the read-back was not understood */ }
        return true;
    }

    private static IReadOnlyDictionary<MiscToggle, bool> With(IReadOnlyDictionary<MiscToggle, bool>? toggles, MiscToggle key, bool value) =>
        new Dictionary<MiscToggle, bool>(toggles ?? new Dictionary<MiscToggle, bool>()) { [key] = value };

    private void Update(Func<BudState, BudState> change)
    {
        BudState next;
        lock (_stateLock)
        {
            next = change(_state);
            if (next == _state) return;
            _state = next;
        }
        StateChanged?.Invoke(next);
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        if (_loop is not null)
        {
            try { await _loop.ConfigureAwait(false); } catch (OperationCanceledException) { }
        }
        _cts.Dispose();
        _link.Dispose();
    }
}
