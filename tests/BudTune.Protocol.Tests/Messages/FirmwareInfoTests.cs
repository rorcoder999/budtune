using System.Text;
using BudTune.Protocol.Messages;

namespace BudTune.Protocol.Tests.Messages;

public class FirmwareInfoTests
{
    private static byte[] Payload(string s, bool trailingZero = false)
    {
        var bytes = new List<byte> { 0x00, 0x09 };
        bytes.AddRange(Encoding.ASCII.GetBytes(s));
        if (trailingZero) bytes.Add(0x00);
        return bytes.ToArray();
    }

    [Fact]
    public void Parse_RealmeStyle_StopsAtDottedVersion()
        => Assert.Equal("1.2.3.4", FirmwareInfo.Parse(Payload("1,2,1.2.3.4,2,2,1.2.3.4", trailingZero: true)).Version);

    [Fact]
    public void Parse_OppoStyle_JoinsParts()
        => Assert.Equal("160.160.827", FirmwareInfo.Parse(Payload("1,2,160,2,2,160,3,2,827")).Version);

    [Fact]
    public void Parse_Unstructured_ReturnsRawAsVersion()
    {
        var info = FirmwareInfo.Parse(Payload("abc"));
        Assert.Equal("abc", info.Version);
        Assert.Equal("abc", info.Raw);
    }
}
