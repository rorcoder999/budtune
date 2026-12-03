using BudTune.Protocol.Client;

namespace BudTune.Protocol.Tests.Client;

public class BluetoothAddressTests
{
    [Theory]
    [InlineData("00:11:22:33:44:55")]
    [InlineData("84-0f-2a-93-8b-53")]
    [InlineData("001122334455")]
    public void Parse_AcceptsCommonForms(string text)
        => Assert.Equal(0x001122334455UL, BluetoothAddress.Parse(text));

    [Theory]
    [InlineData("00:11:22:33:44")]
    [InlineData("zz:0F:2A:93:8B:53")]
    public void Parse_RejectsBadInput(string text)
        => Assert.Throws<FormatException>(() => BluetoothAddress.Parse(text));
}
