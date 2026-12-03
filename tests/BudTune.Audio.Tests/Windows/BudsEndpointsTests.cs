using BudTune.Audio.Windows;

namespace BudTune.Audio.Tests.Windows;

public class BudsEndpointsTests
{
    [Theory]
    [InlineData("Headphones (realme Buds Air 5)", false)]
    [InlineData("Headset (realme Buds Air 5 Hands-Free)", true)]
    [InlineData("Headset (realme Buds Air 5)", true)]
    public void IsHandsFree(string name, bool expected) => Assert.Equal(expected, BudsEndpoints.IsHandsFree(name));

    [Fact]
    public void Find_OnThisMachine_DoesNotThrow()
    {
        using var eps = new BudsEndpoints();
        _ = eps.Find();
    }
}
