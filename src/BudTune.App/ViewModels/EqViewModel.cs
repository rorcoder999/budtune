using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using BudTune.App.Services;
using BudTune.Audio.Dsp;
using BudTune.Audio.Model;

namespace BudTune.App.ViewModels;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name);
        return true;
    }

    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>One editable row of the band table. Values are clamped to safe ranges as they are set.</summary>
public sealed class BandRow : Observable
{
    public const double MaxGainDb = 24, MinQ = 0.1, MaxQ = 20;
    private FilterType _type;
    private double _freq, _gain, _q;
    private bool _enabled;
    private int _number;

    public BandRow(EqBand b) => Load(b);

    public int Number { get => _number; set => Set(ref _number, value); }
    public FilterType Type { get => _type; set { if (Set(ref _type, value)) Raise(nameof(HasGain)); } }
    public double FreqHz { get => _freq; set => Set(ref _freq, Math.Round(Math.Clamp(value, 20, 20000))); }
    public double GainDb { get => _gain; set => Set(ref _gain, Math.Round(Math.Clamp(value, -MaxGainDb, MaxGainDb), 1)); }
    public double Q { get => _q; set => Set(ref _q, Math.Round(Math.Clamp(value, MinQ, MaxQ), 2)); }
    public bool Enabled { get => _enabled; set => Set(ref _enabled, value); }
    public bool HasGain => _type.HasGain();

    public EqBand ToBand() => new(Type, FreqHz, GainDb, Q, Enabled);

    public void Load(EqBand b)
    {
        Type = b.Type;
        FreqHz = b.FreqHz;
        GainDb = b.GainDb;
        Q = b.Q;
        Enabled = b.Enabled;
    }
}

public sealed record TargetOption(string Id, string Name)
{
    public override string ToString() => Name;
}

public sealed record EqPreset(string Name, IReadOnlyList<EqBand> Bands)
{
    public override string ToString() => Name;
}

/// <summary>State of the EQ screen. Every edit is pushed to the sound engine at once (the engine throttles writes).</summary>
public sealed class EqViewModel : Observable, IDisposable
{
    public const int MaxBands = 20;

    public static IReadOnlyList<FilterType> FilterTypes { get; } = Enum.GetValues<FilterType>();

    public static IReadOnlyList<EqPreset> Presets { get; } =
    [
        new("Flat", []),
        new("Bass boost", [new(FilterType.LowShelf, 105, 6, 0.71)]),
        new("Deep bass", [new(FilterType.LowShelf, 60, 7, 0.71), new(FilterType.Peak, 200, -1.5, 1)]),
        new("V-shape", [new(FilterType.LowShelf, 100, 5, 0.71), new(FilterType.Peak, 1000, -2, 0.7), new(FilterType.HighShelf, 9000, 4, 0.71)]),
        new("Vocal", [new(FilterType.Peak, 250, -2, 0.9), new(FilterType.Peak, 2500, 3, 1), new(FilterType.HighShelf, 10000, -1, 0.71)]),
        new("Treble boost", [new(FilterType.HighShelf, 8000, 4, 0.71)]),
        new("Warm", [new(FilterType.LowShelf, 150, 3, 0.71), new(FilterType.HighShelf, 7000, -3, 0.71)]),
        new("10-band graphic", new double[] { 31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 }
            .Select(f => new EqBand(FilterType.Peak, f, 0, 1.41)).ToArray()),
    ];

    private static readonly Dictionary<string, string> TargetNames = new()
    {
        ["harman-ie-2019"] = "Harman in-ear 2019",
        ["autoeq-in-ear"] = "Neutral (AutoEq in-ear)",
    };

    private readonly EngineService _engine;
    private readonly Func<SoundProfile, IReadOnlyList<(double Hz, double Db)>?> _correctionFor;
    private IReadOnlyList<(double Hz, double Db)>? _overlay;
    private bool _loading;
    private int _selected = -1;
    private IReadOnlyList<EqBand> _bands = [];

    public ObservableCollection<BandRow> Rows { get; } = new();

    public EqViewModel(EngineService engine, IReadOnlyCollection<string>? targetIds = null,
        Func<SoundProfile, IReadOnlyList<(double Hz, double Db)>?>? correctionFor = null)
    {
        _engine = engine;
        _correctionFor = correctionFor ?? (_ => null);
        Targets = (targetIds ?? [])
            .Select(id => new TargetOption(id, TargetNames.GetValueOrDefault(id, id)))
            .OrderBy(t => t.Id == "harman-ie-2019" ? 0 : 1).ThenBy(t => t.Name)
            .ToArray();
        _engine.ProfileChanged += OnProfile;
        Load(_engine.Current);
    }

    public void Dispose() => _engine.ProfileChanged -= OnProfile;

    /// <summary>The bands as the graph draws them.</summary>
    public IReadOnlyList<EqBand> Bands { get => _bands; private set => Set(ref _bands, value); }

    public int SelectedIndex { get => _selected; set { if (Set(ref _selected, value)) Raise(nameof(CanRemove)); } }
    public bool CanAdd => Rows.Count < MaxBands;
    public bool CanRemove => _selected >= 0 && _selected < Rows.Count;

    public bool AutoPreampOn
    {
        get => _engine.Current.AutoPreamp;
        set => _engine.Apply(_engine.Current with { AutoPreamp = value });
    }

    public string PreampText
    {
        get
        {
            var p = _engine.Current;
            var db = p.AutoPreamp ? AutoPreamp.Compute(p.Bands, _correctionFor(p)) : p.ManualPreampDb;
            return $"Preamp {db:+0.0;-0.0;0.0} dB" + (p.AutoPreamp ? " (auto, prevents clipping)" : "");
        }
    }

    // ----- Buds correction -----

    public IReadOnlyList<TargetOption> Targets { get; }
    public bool CorrectionAvailable => Targets.Count > 0;

    public bool CorrectionOn
    {
        get => _engine.Current.Correction.Enabled;
        set => SetCorrection(_engine.Current.Correction with { Enabled = value });
    }

    public TargetOption? SelectedTarget
    {
        get => Targets.FirstOrDefault(t => t.Id == _engine.Current.Correction.TargetId);
        set { if (value is not null) SetCorrection(_engine.Current.Correction with { TargetId = value.Id }); }
    }

    /// <summary>0–100 %, in 5 % steps.</summary>
    public double StrengthPercent
    {
        get => _engine.Current.Correction.Strength * 100;
        set => SetCorrection(_engine.Current.Correction with { Strength = Math.Clamp(Math.Round(value / 5) * 5, 0, 100) / 100 });
    }

    public string StrengthText => $"{StrengthPercent:0} %";

    /// <summary>The correction curve currently applied, drawn on the graph (null when off).</summary>
    public IReadOnlyList<(double Hz, double Db)>? Overlay { get => _overlay; private set => Set(ref _overlay, value); }

    private void SetCorrection(CorrectionSettings c)
    {
        if (c == _engine.Current.Correction) return;
        _engine.Apply(_engine.Current with { Correction = c });
    }

    private void RaiseCorrection()
    {
        Overlay = _correctionFor(_engine.Current);
        Raise(nameof(CorrectionOn));
        Raise(nameof(SelectedTarget));
        Raise(nameof(StrengthPercent));
        Raise(nameof(StrengthText));
    }

    public void AddBand(double hz = 1000, double gain = 0)
    {
        if (!CanAdd) return;
        var row = new BandRow(new EqBand(FilterType.Peak, hz, gain, 1.0));
        Rows.Add(row);
        Hook(row);
        Push();
        SelectedIndex = Rows.Count - 1;
    }

    public void RemoveSelected()
    {
        if (!CanRemove) return;
        var i = _selected;
        Rows[i].PropertyChanged -= OnRowChanged;
        Rows.RemoveAt(i);
        SelectedIndex = Math.Min(i, Rows.Count - 1);
        Push();
    }

    public void ApplyPreset(EqPreset preset) => _engine.Apply(_engine.Current with { Bands = preset.Bands.ToArray() });

    /// <summary>Edit from the graph (drag or wheel).</summary>
    public void EditBand(int index, EqBand band)
    {
        if (index < 0 || index >= Rows.Count) return;
        SelectedIndex = index;
        _loading = true;
        try { Rows[index].Load(band); }
        finally { _loading = false; }
        Push();
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(BandRow.Number) or nameof(BandRow.HasGain)) return;
        Push();
    }

    private void Push()
    {
        if (_loading) return;
        Renumber();
        _engine.Apply(_engine.Current with { Bands = Rows.Select(r => r.ToBand()).ToArray() });
    }

    private void OnProfile(SoundProfile p)
    {
        if (!p.Bands.SequenceEqual(Rows.Select(r => r.ToBand()))) Load(p);
        Bands = p.Bands;
        Raise(nameof(PreampText));
        Raise(nameof(AutoPreampOn));
        Raise(nameof(CanAdd));
        RaiseCorrection();
    }

    private void Load(SoundProfile p)
    {
        _loading = true;
        try
        {
            foreach (var r in Rows) r.PropertyChanged -= OnRowChanged;
            Rows.Clear();
            foreach (var b in p.Bands)
            {
                var row = new BandRow(b);
                Rows.Add(row);
                Hook(row);
            }
            Renumber();
            if (_selected >= Rows.Count) SelectedIndex = Rows.Count - 1;
        }
        finally { _loading = false; }
        Bands = p.Bands;
        Raise(nameof(PreampText));
        Raise(nameof(AutoPreampOn));
        Raise(nameof(CanAdd));
        RaiseCorrection();
    }

    private void Hook(BandRow row) => row.PropertyChanged += OnRowChanged;

    private void Renumber()
    {
        for (var i = 0; i < Rows.Count; i++) Rows[i].Number = i + 1;
    }
}
