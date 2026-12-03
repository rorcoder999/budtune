using BudTune.Protocol.Framing;

namespace BudTune.Protocol.Tests.Framing;

public class FrameCodecTests
{
    [Fact]
    public void Encode_BatteryRequest_MatchesWireFormat()
        => Assert.Equal(new byte[] { 0xAA, 0x07, 0x00, 0x00, 0x06, 0x01, 0x05, 0x00, 0x00 },
                        FrameCodec.Encode(0x0106, 5, ReadOnlySpan<byte>.Empty));

    [Fact]
    public void Encode_WithPayload_SetsLengths()
        => Assert.Equal(new byte[] { 0xAA, 0x09, 0x00, 0x00, 0x05, 0x02, 0x00, 0x02, 0x00, 0x09, 0x01 },
                        FrameCodec.Encode(0x0205, 0, new byte[] { 0x09, 0x01 }));

    [Fact]
    public void EncodeFrame_KeepsFlags_MatchesWhatTheBudsSent()
    {
        var wire = FrameReaderTests.Resp(0x8106, new byte[] { 0x00, 0x01, 0x01, 0x50 }, seq: 3);
        var frame = Assert.Single(new FrameReader().Feed(wire));
        Assert.Equal(wire, FrameCodec.EncodeFrame(frame));
    }
}
