using BudTune.Protocol.Framing;

namespace BudTune.Protocol.Tests.Framing;

public class FrameReaderTests
{
    /// <summary>Builds a reply frame the way realme buds send it: header flags = 4.</summary>
    internal static byte[] Resp(ushort code, byte[] payload, byte seq = 0, ushort flags = 4, int? lengthOverride = null)
    {
        var body = new List<byte>
        {
            (byte)(flags & 0xFF), (byte)(flags >> 8),
            (byte)(code & 0xFF), (byte)(code >> 8),
            seq,
            (byte)(payload.Length & 0xFF), (byte)(payload.Length >> 8),
        };
        body.AddRange(payload);
        var frame = new List<byte> { 0xAA };
        frame.AddRange(Leb128.Encode((uint)(lengthOverride ?? body.Count)));
        frame.AddRange(body);
        return frame.ToArray();
    }

    [Fact]
    public void Feed_OneFrame_WithRealmeFlags()
    {
        var reader = new FrameReader();
        var frames = reader.Feed(Resp(0x8106, new byte[] { 0x00, 0x03, 0x01, 0x50 }, seq: 7));
        var f = Assert.Single(frames);
        Assert.Equal(4, f.Flags);
        Assert.Equal(0x8106, f.Code);
        Assert.Equal(7, f.Seq);
        Assert.Equal(new byte[] { 0x00, 0x03, 0x01, 0x50 }, f.Payload);
    }

    [Fact]
    public void Feed_SplitAcrossChunks()
    {
        var reader = new FrameReader();
        var bytes = Resp(0x8105, new byte[] { 0x00, 0x01, 0x41, 0x42 });
        for (var i = 0; i < bytes.Length - 1; i++)
            Assert.Empty(reader.Feed(bytes.AsSpan(i, 1)));
        var f = Assert.Single(reader.Feed(bytes.AsSpan(bytes.Length - 1, 1)));
        Assert.Equal(0x8105, f.Code);
        Assert.Equal(new byte[] { 0x00, 0x01, 0x41, 0x42 }, f.Payload);
    }

    [Fact]
    public void Feed_TwoFramesInOneChunk()
    {
        var reader = new FrameReader();
        var chunk = Resp(0x8106, new byte[] { 0x00 }, seq: 1).Concat(Resp(0x0204, new byte[] { 0x01, 0x02 }, seq: 2)).ToArray();
        var frames = reader.Feed(chunk);
        Assert.Equal(2, frames.Count);
        Assert.Equal(0x8106, frames[0].Code);
        Assert.Equal(0x0204, frames[1].Code);
    }

    [Fact]
    public void Feed_JunkBeforePreamble_IsSkipped()
    {
        var reader = new FrameReader();
        var chunk = new byte[] { 0x01, 0x02, 0x03 }.Concat(Resp(0x8106, new byte[] { 0x00 })).ToArray();
        Assert.Single(reader.Feed(chunk));
        Assert.Equal(3, reader.SkippedBytes);
    }

    [Fact]
    public void Feed_HeaderLengthMismatch_DropsFrame_KeepsNext()
    {
        var reader = new FrameReader();
        // header says 2 payload bytes, outer length covers 3 → malformed
        var bad = Resp(0x8106, new byte[] { 0x00, 0x01 }, lengthOverride: 10);
        bad = bad.Concat(new byte[] { 0x09 }).ToArray(); // extra byte so outer length (10) is satisfied
        var good = Resp(0x8105, new byte[] { 0x00 });
        var frames = reader.Feed(bad.Concat(good).ToArray());
        var f = Assert.Single(frames);
        Assert.Equal(0x8105, f.Code);
        Assert.Equal(1, reader.MalformedFrames);
    }

    [Fact]
    public void Feed_StrayPreambleWithHugeLength_DoesNotStall()
    {
        var reader = new FrameReader();
        // 0xAA then LEB128 for 100000 — longer than any real frame (Gadgetbridge MTU is 2048)
        var junk = new byte[] { 0xAA, 0xA0, 0x8D, 0x06 };
        var frames = reader.Feed(junk.Concat(Resp(0x8106, new byte[] { 0x00 })).ToArray());
        Assert.Equal(0x8106, Assert.Single(frames).Code);
    }

    [Fact]
    public void Feed_StrayPreambleWithEndlessLength_DoesNotStall()
    {
        var reader = new FrameReader();
        var junk = new byte[] { 0xAA, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF };
        var frames = reader.Feed(junk.Concat(Resp(0x8106, new byte[] { 0x00 })).ToArray());
        Assert.Equal(0x8106, Assert.Single(frames).Code);
    }
}
