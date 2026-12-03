using System.Runtime.CompilerServices;
using System.Threading.Channels;
using BudTune.Protocol.Client;

namespace BudTune.Protocol.Tests.Client;

/// <summary>In-memory transport: records writes, lets tests push inbound bytes, optionally auto-replies.</summary>
public sealed class FakeTransport : IBudTransport
{
    private readonly Channel<ReadOnlyMemory<byte>> _inbound = Channel.CreateUnbounded<ReadOnlyMemory<byte>>();
    public List<byte[]> Writes { get; } = new();
    public Func<byte[], IEnumerable<byte[]>>? OnSend { get; set; }
    public bool Disposed { get; private set; }

    public void Push(byte[] bytes) => _inbound.Writer.TryWrite(bytes);
    public void Drop() => Drop(new IOException("link lost"));

    /// <summary>Ends the inbound stream with any exception (WinRT sockets fail with plain COM-style exceptions).</summary>
    public void Drop(Exception error) => _inbound.Writer.TryComplete(error);

    public Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        var copy = data.ToArray();
        lock (Writes) Writes.Add(copy);
        if (OnSend is not null)
            foreach (var reply in OnSend(copy)) Push(reply);
        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<ReadOnlyMemory<byte>> ReceiveAsync([EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var chunk in _inbound.Reader.ReadAllAsync(ct))
            yield return chunk;
    }

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        _inbound.Writer.TryComplete();
        return ValueTask.CompletedTask;
    }
}
