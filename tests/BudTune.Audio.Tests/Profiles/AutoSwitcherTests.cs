using BudTune.Audio.Profiles;

namespace BudTune.Audio.Tests.Profiles;

public class AutoSwitcherTests
{
    private static AutoSwitcher Make(params AppRule[] rules) => new(() => rules, baseProfile: "Music");

    [Fact]
    public void RuleApp_SwitchesToItsProfile_AndLeavingRestoresTheBase()
    {
        var s = Make(new AppRule("game.exe", "Gaming"));
        Assert.Equal("Gaming", s.OnForeground("game"));
        Assert.Equal("Music", s.OnForeground("explorer"));
    }

    [Fact]
    public void NoRules_ForegroundChangesKeepTheChosenProfile()
    {
        var s = Make();
        s.ManualSwitch("Movies", "vlc");
        Assert.Equal("Movies", s.OnForeground("chrome"));
        Assert.Equal("Movies", s.OnForeground("explorer"));
    }

    [Fact]
    public void ManualSwitch_PinsUntilTheForegroundAppChanges()
    {
        var s = Make(new AppRule("game", "Gaming"));
        Assert.Equal("Gaming", s.OnForeground("game"));
        s.ManualSwitch("Movies", "game");
        Assert.Null(s.OnForeground("game"));             // same app again: stay on the manual choice
        Assert.Equal("Movies", s.OnForeground("chrome")); // app changed: the manual choice is the new base
        Assert.Equal("Gaming", s.OnForeground("game"));   // and rules apply again
    }

    [Fact]
    public void BaseProfile_IsTheLastManualChoice()
    {
        var s = Make();
        Assert.Equal("Music", s.BaseProfile);
        s.ManualSwitch("Calls", "teams");
        Assert.Equal("Calls", s.BaseProfile);
    }
}
