namespace BudTune.Protocol.State;

/// <summary>
/// Decides when to warn about a low bud: once per discharge, when a bud that is not charging is at or below
/// <see cref="Threshold"/> %. It re-arms once the buds charge or every bud is back above the threshold.
/// </summary>
public sealed class LowBatteryAlert
{
    public const int Threshold = 15;
    private bool _fired;

    /// <summary>The message to show now, or null.</summary>
    public string? Check(BudState state)
    {
        if (state.Battery is not { } b) return null;
        var left = b.Left;
        var right = b.Right;
        if (left?.Charging == true || right?.Charging == true)
        {
            _fired = false;
            return null;
        }
        var leftLow = left is { Percent: <= Threshold };
        var rightLow = right is { Percent: <= Threshold };
        if (!leftLow && !rightLow)
        {
            if (left is not null || right is not null) _fired = false;
            return null;
        }
        if (_fired) return null;
        _fired = true;
        return (leftLow, rightLow) switch
        {
            (true, true) => $"Both buds low (L {left!.Percent} %, R {right!.Percent} %)",
            (true, false) => $"Left bud at {left!.Percent} %",
            _ => $"Right bud at {right!.Percent} %",
        };
    }
}
