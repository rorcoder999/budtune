using BudTune.App.Services;
using BudTune.Audio.Model;

namespace BudTune.App.ViewModels;

/// <summary>Crossfeed and 3D widening of the active profile (surround joins in Task 11).</summary>
public sealed class SpatialViewModel : Observable, IDisposable
{
    private readonly EngineService _engine;

    public SpatialViewModel(EngineService engine)
    {
        _engine = engine;
        _engine.ProfileChanged += OnProfile;
    }

    public void Dispose() => _engine.ProfileChanged -= OnProfile;

    private SoundProfile P => _engine.Current;
    private void OnProfile(SoundProfile _) => Raise(string.Empty);

    public static IReadOnlyList<RoomSize> Rooms { get; } = Enum.GetValues<RoomSize>();

    // Crossfeed
    public bool CrossfeedOn { get => P.Crossfeed.Enabled; set => Cross(P.Crossfeed with { Enabled = value }); }
    public double CrossfeedLevelDb
    {
        get => P.Crossfeed.LevelDb;
        set => Cross(P.Crossfeed with { LevelDb = Math.Clamp(Math.Round(value * 2) / 2, -15, -2) });
    }
    public double CrossfeedCutoffHz
    {
        get => P.Crossfeed.CutoffHz;
        set => Cross(P.Crossfeed with { CutoffHz = Math.Clamp(Math.Round(value / 50) * 50, 300, 1500) });
    }
    public string CrossfeedText => $"{P.Crossfeed.LevelDb:0.#} dB below {P.Crossfeed.CutoffHz:0} Hz";

    // Widening
    public bool WideningOn { get => P.Widening.Enabled; set => Widen(P.Widening with { Enabled = value }); }
    public double WidthPercent
    {
        get => P.Widening.Width * 100;
        set => Widen(P.Widening with { Width = Math.Clamp(Math.Round(value / 5) * 5, 0, 200) / 100 });
    }
    public string WidthText => P.Widening.Width switch
    {
        0 => "Mono",
        < 1 => $"{P.Widening.Width * 100:0} % (narrower)",
        1 => "100 % (as recorded)",
        _ => $"{P.Widening.Width * 100:0} % (wider)",
    };
    public RoomSize Room { get => P.Widening.Room; set => Widen(P.Widening with { Room = value }); }
    public bool HasRoom => P.Widening.Enabled && P.Widening.Room != RoomSize.None;
    public double RoomMixPercent
    {
        get => P.Widening.RoomMix * 100;
        set => Widen(P.Widening with { RoomMix = Math.Clamp(Math.Round(value / 5) * 5, 0, 60) / 100 });
    }

    private void Cross(CrossfeedSettings c) => Apply(P with { Crossfeed = c });
    private void Widen(WideningSettings w) => Apply(P with { Widening = w });

    private void Apply(SoundProfile p)
    {
        if (p != P) _engine.Apply(p);
    }
}
