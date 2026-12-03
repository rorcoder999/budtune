using BudTune.Protocol.Safety;

namespace BudTune.Protocol.Tests.Safety;

public class SendPolicyTests
{
    [Theory]
    [InlineData((ushort)0x0106)]
    [InlineData((ushort)0x0105)]
    public void Allowed(ushort code) => SendPolicy.EnsureAllowed(code, []);

    [Theory]
    [InlineData((ushort)0x0400)]
    [InlineData((ushort)0x0205)]
    [InlineData((ushort)0x0502)]
    [InlineData((ushort)0x040B)]
    public void Refused(ushort code) => Assert.Throws<UnsafeCommandException>(() => SendPolicy.EnsureAllowed(code, [0x01]));
}
