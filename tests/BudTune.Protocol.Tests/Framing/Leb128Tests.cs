using BudTune.Protocol.Framing;

namespace BudTune.Protocol.Tests.Framing;

public class Leb128Tests
{
    [Theory]
    [InlineData(7u, new byte[] { 0x07 })]
    [InlineData(127u, new byte[] { 0x7F })]
    [InlineData(128u, new byte[] { 0x80, 0x01 })]
    [InlineData(300u, new byte[] { 0xAC, 0x02 })]
    public void Encode_And_Decode_RoundTrip(uint value, byte[] bytes)
    {
        Assert.Equal(bytes, Leb128.Encode(value));
        Assert.True(Leb128.TryDecode(bytes, out var v, out var n));
        Assert.Equal(value, v);
        Assert.Equal(bytes.Length, n);
    }

    [Fact]
    public void TryDecode_Incomplete_ReturnsFalse()
        => Assert.False(Leb128.TryDecode(new byte[] { 0x80 }, out _, out _));
}
