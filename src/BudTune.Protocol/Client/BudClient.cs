using BudTune.Protocol.Commands;
using BudTune.Protocol.Framing;
using BudTune.Protocol.Safety;

namespace BudTune.Protocol.Client;

/// <summary>Request/response over an <see cref="IBudTransport"/>: one request at a time, timeout and retries.</summary>
public sealed class BudClient : IAsyncDisposable
{
    private readonly IBudTransport _transport;
    private readonly TimeSpan _timeout;
    private readonly int _retries;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _cts = new();
    private readonly FrameReader _reader = new();
    private readonly Task _readLoop;
    private readonly object _pendingLock = new();
    private (ushort Code, TaskCompletionSource<OppoFrame> Tcs)? _pending;
    private byte _seq;

    public event Action<OppoFrame>? FrameReceived;

    /// <summary>Completes when the link closes or fails; faulted with the transport's exception on failure.</summary>
    public Task Completion => _readLoop;

    public BudClient(IBudTransport transport, TimeSpan timeout, int retries = 3)
    {
        _transport = transport;
        _timeout = timeout;
        _retries = retries;
        _readLoop = Task.Run(ReadLoopAsync);
    }

    public async Task<OppoFrame> RequestAsync(ushort code, ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        SendPolicy.EnsureAllowed(code, payload.Span);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var bytes = FrameCodec.Encode(code, _seq++, payload.Span);
            var tcs = new TaskCompletionSource<OppoFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_pendingLock) _pending = (CommandCodes.ResponseFor(code), tcs);
            try
            {
                for (var attempt = 0; attempt <= _retries; attempt++)
                {
                    try { await _transport.SendAsync(bytes, ct).ConfigureAwait(false); }
                    catch (Exception e) when (e is not (IOException or OperationCanceledException)) { throw new IOException("write failed", e); }
                    var done = await Task.WhenAny(tcs.Task, Task.Delay(_timeout, ct), _readLoop).ConfigureAwait(false);
                    if (done == tcs.Task) return await tcs.Task.ConfigureAwait(false);
                    if (done == _readLoop)
                    {
                        // any way the read loop ended (WinRT socket errors are not IOExceptions) is a lost link
                        try { await _readLoop.ConfigureAwait(false); }
                        catch (Exception e) { throw new IOException("link failed", e); }
                        throw new IOException("link closed");
                    }
                    ct.ThrowIfCancellationRequested();
                }
                throw new TimeoutException($"no reply to 0x{code:x4} after {_retries + 1} attempts");
            }
            finally
            {
                lock (_pendingLock) _pending = null;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task ReadLoopAsync()
    {
        await foreach (var chunk in _transport.ReceiveAsync(_cts.Token).ConfigureAwait(false))
        {
            foreach (var frame in _reader.Feed(chunk.Span))
            {
                FrameReceived?.Invoke(frame);
                lock (_pendingLock)
                {
                    if (_pending is { } p && p.Code == frame.Code) p.Tcs.TrySetResult(frame);
                }
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        try { await _readLoop.ConfigureAwait(false); } catch { /* closing */ }
        await _transport.DisposeAsync().ConfigureAwait(false);
        _cts.Dispose();
        _gate.Dispose();
    }
}
