using BudTune.Protocol.Client;
using BudTune.Protocol.Features;
using BudTune.Protocol.Framing;
using BudTune.Protocol.State;

namespace BudTune.Protocol.Tests.Client;

public class BudSessionTests
{
    /// <summary>Replies taken from the realme Link capture of the owner's buds (docs/protocol-vectors).</summary>
    private sealed class FakeBuds
    {
        public string Noise = "00010101";
        public readonly Dictionary<ushort, string> Replies = new()
        {
            [0x0106] = "0003015a02460364",
            [0x0105] = "0009312c312c3131312c312c322c312e312e302e35322c312c332c312e312e302e35322c322c312c3131312c322c322c312e312e302e35322c322c332c312e312e302e35322c332c312c3131312c332c322c302c332c332c30",
            [0x0108] = "00080101010001010201010103060101040802010100020102010201030602010408",
            [0x010D] = "00100600040105000b0008001100180009011a010c001d011b002600ff264116edbc",
            [0x010F] = "0004",
            [0x0122] = "000101fa060407437573746f6d31063e0000fa0000e80304a00f06401f06803e06",
            [0x0124] = "00fb0504",
        };
        public Func<ushort, byte[], string?>? OnWrite;

        public FakeTransport NewTransport()
        {
            var reader = new FrameReader();
            var t = new FakeTransport();
            t.OnSend = bytes => reader.Feed(bytes).Select(f =>
            {
                string? payload = f.Code == 0x010C ? Noise : OnWrite?.Invoke(f.Code, f.Payload) ?? Replies.GetValueOrDefault(f.Code) ?? "00";
                return FrameCodec.Encode((ushort)(f.Code | 0x8000), f.Seq, Convert.FromHexString(payload));
            }).ToList();
            return t;
        }
    }

    private sealed class BusyException : Exception;

    private static async Task WaitFor(Func<bool> condition, int ms = 5000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(ms);
        while (!condition())
        {
            if (DateTime.UtcNow > until) throw new TimeoutException("condition not reached");
            await Task.Delay(10);
        }
    }

    private static readonly Func<TimeSpan, CancellationToken, Task> FastDelay = (_, ct) => Task.Delay(10, ct);

    [Fact]
    public async Task Start_PopulatesStateFromReplies()
    {
        var buds = new FakeBuds();
        await using var session = new BudSession(_ => Task.FromResult<IBudTransport>(buds.NewTransport()), TimeSpan.FromMinutes(5));
        await session.StartAsync(CancellationToken.None);
        await WaitFor(() => session.State is { Connected: true, BassLevel: not null });

        var s = session.State;
        Assert.Equal(90, s.Battery!.Left!.Percent);
        Assert.Equal(70, s.Battery.Right!.Percent);
        Assert.Equal("1.1.0.52", s.Firmware);
        Assert.Equal(NoiseMode.Off, s.Noise);
        Assert.Equal(4, s.EqPreset);
        Assert.Equal("Custom1", Assert.Single(s.CustomEqs!).Name);
        Assert.Equal(4, s.BassLevel);
        Assert.False(s.Toggles![MiscToggle.GameMode]);
        Assert.True(s.Toggles[MiscToggle.DynamicBass]);
        Assert.Equal(TouchAction.PlayPause, s.Touch![(TouchSide.Left, TouchGesture.DoubleTap)]);
        Assert.NotNull(s.LastBatteryAt);
        Assert.Null(s.InEar); // wear state is not understood yet (docs/protocol.md §4)
    }

    [Fact]
    public async Task PushedNoiseChange_UpdatesState_AndRaisesEvent()
    {
        var buds = new FakeBuds();
        var t = buds.NewTransport();
        await using var session = new BudSession(_ => Task.FromResult<IBudTransport>(t), TimeSpan.FromMinutes(5));
        await session.StartAsync(CancellationToken.None);
        await WaitFor(() => session.State is { Connected: true, BassLevel: not null });

        NoiseMode? seen = null;
        session.StateChanged += s => seen = s.Noise;
        t.Push(FrameCodec.Encode(0x0204, 0x40, Convert.FromHexString("03010120")));
        await WaitFor(() => seen == NoiseMode.AncAdaptive);
        Assert.Equal(NoiseMode.AncAdaptive, session.State.Noise);

        t.Push(FrameCodec.Encode(0x0204, 0x41, Convert.FromHexString("0501")));
        await WaitFor(() => session.State.Toggles![MiscToggle.GameMode]);
    }

    [Fact]
    public async Task BudSession_Reconnects_AfterTransportDrops()
    {
        var buds = new FakeBuds();
        var transports = new List<FakeTransport>();
        var delays = new List<TimeSpan>();
        var connects = 0;
        await using var session = new BudSession(_ =>
        {
            connects++;
            if (connects is 2 or 3) throw new IOException("buds in the case");
            var t = buds.NewTransport();
            transports.Add(t);
            return Task.FromResult<IBudTransport>(t);
        }, TimeSpan.FromMinutes(5), delay: (d, ct) => { delays.Add(d); return Task.Delay(10, ct); });
        await session.StartAsync(CancellationToken.None);
        await WaitFor(() => session.State is { Connected: true, BassLevel: not null });

        transports[0].Drop();
        await WaitFor(() => !session.State.Connected);
        Assert.Equal(90, session.State.Battery!.Left!.Percent); // last known values stay visible

        await WaitFor(() => session.State.Connected && transports.Count == 2);
        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5)], delays.Take(3));
        Assert.True(transports[0].Disposed);
    }

    [Fact]
    public async Task Backoff_SettlesAtTenSeconds()
    {
        var delays = new List<TimeSpan>();
        await using var session = new BudSession(_ => throw new IOException("out of range"), TimeSpan.FromMinutes(5),
            delay: (d, ct) => { lock (delays) delays.Add(d); return Task.Delay(1, ct); });
        await session.StartAsync(CancellationToken.None);
        await WaitFor(() => { lock (delays) return delays.Count >= 6; });
        lock (delays)
            Assert.Equal(new[] { 1, 2, 5, 10, 10, 10 }.Select(s => TimeSpan.FromSeconds(s)), delays.Take(6));
        Assert.False(session.State.Connected);
    }

    [Fact]
    public async Task ChannelBusyTwice_SwitchesToOnDemand()
    {
        var buds = new FakeBuds();
        var transports = new List<FakeTransport>();
        var delays = new List<TimeSpan>();
        var connects = 0;
        var poll = TimeSpan.FromMinutes(5);
        await using var session = new BudSession(_ =>
        {
            if (++connects <= 2) throw new BusyException();
            var t = buds.NewTransport();
            lock (transports) transports.Add(t);
            return Task.FromResult<IBudTransport>(t);
        }, poll, isChannelBusy: ex => ex is BusyException, delay: (d, ct) => { lock (delays) delays.Add(d); return Task.Delay(10, ct); });
        await session.StartAsync(CancellationToken.None);

        await WaitFor(() => session.State.OnDemand && session.State.Battery is not null);
        lock (delays) Assert.Equal(poll, delays[1]); // after the 2nd busy, wait a whole poll interval
        await WaitFor(() => { lock (transports) return transports[0].Disposed; }); // open, read, close
        Assert.False(session.State.Connected);
        Assert.NotNull(session.State.LastBatteryAt);
    }

    [Fact]
    public async Task Set_ThenRequeries_StateReflectsBudsReply()
    {
        var buds = new FakeBuds();
        var t = buds.NewTransport();
        // The buds accept "Max" but then report Transparency (e.g. an earbud was just taken out).
        buds.OnWrite = (code, _) => { if (code == 0x0404) buds.Noise = "00010102"; return null; };
        await using var session = new BudSession(_ => Task.FromResult<IBudTransport>(t), TimeSpan.FromMinutes(5));
        await session.StartAsync(CancellationToken.None);
        await WaitFor(() => session.State is { Connected: true, BassLevel: not null });

        Assert.True(await session.SendAsync(NoiseControl.Set(NoiseMode.AncHigh), CancellationToken.None));
        Assert.Equal(NoiseMode.Transparency, session.State.Noise);
        var codes = t.Writes.Select(w => new FrameReader().Feed(w).Single().Code).ToList();
        Assert.Equal((ushort)0x010C, codes[codes.LastIndexOf(0x0404) + 1]);
    }

    [Fact]
    public async Task Set_RefusedByBuds_ReturnsFalse()
    {
        var buds = new FakeBuds { OnWrite = (code, _) => code == 0x0406 ? "01" : null };
        await using var session = new BudSession(_ => Task.FromResult<IBudTransport>(buds.NewTransport()), TimeSpan.FromMinutes(5));
        await session.StartAsync(CancellationToken.None);
        await WaitFor(() => session.State is { Connected: true, BassLevel: not null });
        Assert.False(await session.SendAsync(OnboardEq.SetPreset(OnboardEq.DeepBass), CancellationToken.None));
    }

    [Fact]
    public async Task Send_WhileDisconnected_ReturnsFalse_AndWritesNothing()
    {
        await using var session = new BudSession(_ => throw new IOException("off"), TimeSpan.FromMinutes(5), delay: FastDelay);
        Assert.False(await session.SendAsync(NoiseControl.Set(NoiseMode.Off), CancellationToken.None));
    }

    [Fact]
    public async Task OnDemand_Send_ConnectsSendsRequeriesAndCloses()
    {
        var buds = new FakeBuds();
        var transports = new List<FakeTransport>();
        var connects = 0;
        var longWaits = 0;
        await using var session = new BudSession(_ =>
        {
            if (++connects <= 2) throw new BusyException();
            var t = buds.NewTransport();
            lock (transports) transports.Add(t);
            return Task.FromResult<IBudTransport>(t);
        }, TimeSpan.FromHours(1), isChannelBusy: ex => ex is BusyException,
            // the first poll wait passes quickly; later ones never end, so only SendAsync opens the channel again
            delay: (d, ct) => Task.Delay(d > TimeSpan.FromMinutes(1) && Interlocked.Increment(ref longWaits) > 1 ? Timeout.InfiniteTimeSpan : TimeSpan.FromMilliseconds(10), ct));
        await session.StartAsync(CancellationToken.None);
        await WaitFor(() => session.State.OnDemand && session.State.Battery is not null);
        await WaitFor(() => { lock (transports) return transports[0].Disposed; });

        Assert.True(await session.SendAsync(MiscToggles.Set(MiscToggle.GameMode, true), CancellationToken.None));
        lock (transports)
        {
            Assert.Equal(2, transports.Count);
            Assert.True(transports[1].Disposed);
            var codes = transports[1].Writes.Select(w => new FrameReader().Feed(w).Single().Code).ToList();
            Assert.Equal(new ushort[] { 0x0403, 0x010D }, codes);
        }
    }

    [Fact]
    public async Task UnsafeCommand_IsRefused_NotSent()
    {
        var buds = new FakeBuds();
        var t = buds.NewTransport();
        await using var session = new BudSession(_ => Task.FromResult<IBudTransport>(t), TimeSpan.FromMinutes(5));
        await session.StartAsync(CancellationToken.None);
        await WaitFor(() => session.State is { Connected: true, BassLevel: not null });
        var before = t.Writes.Count;
        await Assert.ThrowsAsync<BudTune.Protocol.Safety.UnsafeCommandException>(
            () => session.SendAsync((0x0400, [0x01]), CancellationToken.None));
        Assert.Equal(before, t.Writes.Count);
    }
}
