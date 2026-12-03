using BudTune.Protocol.Client;
using BudTune.Protocol.Framing;
using BudTune.Protocol.Safety;
using BudTune.Protocol.Tests.Framing;

namespace BudTune.Protocol.Tests.Client;

public class BudClientTests
{
    private const int SeqIndex = 6; // AA, len, flags(2), code(2), seq

    [Fact]
    public async Task Request_ReturnsMatchingResponse_IgnoresUnrelatedPush()
    {
        var t = new FakeTransport();
        t.OnSend = _ => new[]
        {
            FrameReaderTests.Resp(0x0204, new byte[] { 0x01 }),
            FrameReaderTests.Resp(0x8106, new byte[] { 0x00, 0x00 }),
        };
        await using var client = new BudClient(t, TimeSpan.FromSeconds(2));
        var seen = new List<ushort>();
        client.FrameReceived += f => { lock (seen) seen.Add(f.Code); };

        var reply = await client.RequestAsync(0x0106, ReadOnlyMemory<byte>.Empty, CancellationToken.None);

        Assert.Equal(0x8106, reply.Code);
        await WaitUntil(() => { lock (seen) return seen.Count == 2; });
        lock (seen) Assert.Equal(new ushort[] { 0x0204, 0x8106 }, seen);
    }

    [Fact]
    public async Task Request_Retries_ThenThrowsTimeout()
    {
        var t = new FakeTransport();
        await using var client = new BudClient(t, TimeSpan.FromMilliseconds(50), retries: 3);

        await Assert.ThrowsAsync<TimeoutException>(
            () => client.RequestAsync(0x0105, ReadOnlyMemory<byte>.Empty, CancellationToken.None));

        Assert.Equal(4, t.Writes.Count);
        Assert.All(t.Writes, w => Assert.Equal(t.Writes[0], w));
    }

    [Fact]
    public async Task Request_UnsafeCode_NeverWrites()
    {
        var t = new FakeTransport();
        await using var client = new BudClient(t, TimeSpan.FromSeconds(1));

        await Assert.ThrowsAsync<UnsafeCommandException>(
            () => client.RequestAsync(0x0404, new byte[] { 0x01, 0x01, 0x08 }, CancellationToken.None));

        Assert.Empty(t.Writes);
    }

    [Fact]
    public async Task Request_SeqIncrements()
    {
        var t = new FakeTransport();
        t.OnSend = w => new[] { FrameReaderTests.Resp((ushort)(BitConverter.ToUInt16(w, 4) | 0x8000), new byte[] { 0x00 }, seq: w[SeqIndex]) };
        await using var client = new BudClient(t, TimeSpan.FromSeconds(2));

        await client.RequestAsync(0x0106, ReadOnlyMemory<byte>.Empty, CancellationToken.None);
        await client.RequestAsync(0x0105, ReadOnlyMemory<byte>.Empty, CancellationToken.None);

        Assert.Equal(0, t.Writes[0][SeqIndex]);
        Assert.Equal(1, t.Writes[1][SeqIndex]);
    }

    [Fact]
    public async Task Request_LinkDrops_ThrowsIOExceptionPromptly()
    {
        var t = new FakeTransport();
        t.OnSend = _ => { t.Drop(); return Array.Empty<byte[]>(); };
        await using var client = new BudClient(t, TimeSpan.FromSeconds(30));
        var started = DateTime.UtcNow;

        await Assert.ThrowsAsync<IOException>(
            () => client.RequestAsync(0x0106, ReadOnlyMemory<byte>.Empty, CancellationToken.None));

        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(5));
    }

    internal static async Task WaitUntil(Func<bool> condition, int timeoutMs = 2000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("condition not met");
            await Task.Delay(10);
        }
    }
}
