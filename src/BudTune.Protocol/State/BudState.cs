using BudTune.Protocol.Features;
using BudTune.Protocol.Messages;

namespace BudTune.Protocol.State;

/// <summary>
/// What the buds last reported. Values stay after a disconnect (shown with <see cref="LastBatteryAt"/>), and are
/// null when never read. <see cref="InEar"/> stays null until the wear state is understood (docs/protocol.md §4).
/// </summary>
public sealed record BudState(
    bool Connected,
    BatteryReport? Battery,
    NoiseMode? Noise,
    IReadOnlyDictionary<(TouchSide Side, TouchGesture Gesture), TouchAction>? Touch,
    IReadOnlyDictionary<MiscToggle, bool>? Toggles,
    int? EqPreset,
    (bool L, bool R)? InEar,
    string? Firmware,
    DateTimeOffset? LastBatteryAt)
{
    public static BudState Empty { get; } = new(false, null, null, null, null, null, null, null, null);

    /// <summary>On-demand mode (spec §8): the channel is opened only to read or send, then closed again.</summary>
    public bool OnDemand { get; init; }

    public int? BassLevel { get; init; }

    public IReadOnlyList<CustomEq>? CustomEqs { get; init; }

    /// <summary>Known only after BudTune has set it: the buds' read of it is not confirmed.</summary>
    public bool? VolumeEnhancer { get; init; }

    public (uint Left, uint Right)? ListeningMinutes { get; init; }
}
