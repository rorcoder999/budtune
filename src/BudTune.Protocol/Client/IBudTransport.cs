namespace BudTune.Protocol.Client;

/// <summary>A byte pipe to the buds' control channel (RFCOMM on Windows, a fake in tests).</summary>
public interface IBudTransport : IAsyncDisposable
{
    Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct);

    /// <summary>Yields inbound chunks until the link closes; throws when the link fails.</summary>
    IAsyncEnumerable<ReadOnlyMemory<byte>> ReceiveAsync(CancellationToken ct);
}
