using BudTune.App.Services;
using BudTune.Protocol.Features;
using BudTune.Protocol.Messages;
using BudTune.Protocol.Safety;
using BudTune.Protocol.State;

namespace BudTune.App.ViewModels;

/// <summary>One onboard EQ the buds offer: a preset (0–3) or a custom EQ stored on the buds (4 and up).</summary>
public sealed record EqChoice(int Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>A gesture action as shown in a combo box.</summary>
public sealed record ActionChoice(TouchAction Action, string Name)
{
    public override string ToString() => Name;

    public static string NameOf(TouchAction a) => a switch
    {
        TouchAction.None => "None",
        TouchAction.PlayPause => "Play/Pause",
        TouchAction.NextTrack => "Next track",
        TouchAction.NoiseControl => "Switch noise control modes",
        _ => $"Other (code {(byte)a})",
    };
}

/// <summary>
/// One gesture slot. Only double tap can be changed (the only writes confirmed on the Air 5); the others show what
/// the buds report.
/// </summary>
public sealed class GestureRow(BudsViewModel owner, TouchSide side, TouchGesture gesture) : Observable
{
    public static IReadOnlyList<ActionChoice> Writable { get; } =
        Touch.WritableActions.Order().Select(a => new ActionChoice(a, ActionChoice.NameOf(a))).ToList();

    public string Label => gesture switch
    {
        TouchGesture.DoubleTap => "Double-tap",
        TouchGesture.TripleTap => "Triple-tap",
        _ => "Touch and hold",
    };

    public bool Editable => gesture == TouchGesture.DoubleTap;

    public TouchAction? Current => owner.State.Touch?.GetValueOrDefault((side, gesture));

    public string CurrentText => Current is { } a ? ActionChoice.NameOf(a) : "–";

    public ActionChoice? Selected
    {
        get => Writable.FirstOrDefault(c => c.Action == Current);
        set { if (value is not null && value.Action != Current) owner.Send(Touch.Set(side, gesture, value.Action)); }
    }

    public string ToolTip => Editable
        ? "Play/Pause and Next track are the options confirmed for the Buds Air 5. Use realme Link for Voice Assistant or None."
        : "Shown as the buds report it. Changing it is not confirmed for the Buds Air 5 yet; use realme Link.";

    internal void Refresh() => Raise(string.Empty);
}

/// <summary>The Buds page: battery, noise control, onboard EQ, bass, gestures and toggles, all read live from the buds.</summary>
public sealed class BudsViewModel : Observable, IDisposable
{
    private readonly AppServices _s;
    private readonly System.Windows.Threading.Dispatcher _ui = System.Windows.Threading.Dispatcher.CurrentDispatcher;
    private string _message = "";
    private NoiseMode _lastAnc = NoiseMode.AncHigh;

    public BudsViewModel(AppServices services)
    {
        _s = services;
        Gestures =
        [
            .. new[] { TouchSide.Left, TouchSide.Right }.SelectMany(side =>
                new[] { TouchGesture.DoubleTap, TouchGesture.TripleTap, TouchGesture.Hold }.Select(g => new GestureRow(this, side, g))),
        ];
        _s.Buds.StateChanged += OnState;
        Remember(State);
    }

    public void Dispose() => _s.Buds.StateChanged -= OnState;

    public BudState State => _s.Buds.State;

    private void OnState(BudState s) => _ui.BeginInvoke(() =>
    {
        Remember(s);
        Raise(string.Empty);
        foreach (var g in Gestures) g.Refresh();
    });

    private void Remember(BudState s)
    {
        if (s.Noise is NoiseMode.AncLow or NoiseMode.AncNormal or NoiseMode.AncHigh or NoiseMode.AncAdaptive) _lastAnc = s.Noise.Value;
    }

    // ---------- connection ----------

    public bool CanControl => State.Connected || State.OnDemand;

    public string Status
    {
        get
        {
            var s = State;
            var when = s.LastBatteryAt is { } t ? $" · last reading {t.LocalDateTime:HH:mm}" : "";
            if (s.Connected) return "Connected" + (s.Firmware is { } fw ? $" · firmware {fw}" : "");
            if (s.OnDemand) return $"Shared with your phone: BudTune reads the buds every {AppServices.BudsPollInterval.TotalMinutes:0} minutes{when}";
            return s.Battery is null
                ? "Looking for the buds… Take them out of the case; they must be paired with this PC."
                : "Not connected" + when;
        }
    }

    public string Message { get => _message; private set => Set(ref _message, value); }

    // ---------- battery ----------

    private static string Pct(BatteryLevel? b) => b is null ? "–" : $"{b.Percent} %" + (b.Charging ? " ⚡" : "");
    public string LeftBattery => Pct(State.Battery?.Left);
    public string RightBattery => Pct(State.Battery?.Right);
    public string CaseBattery => Pct(State.Battery?.Case);
    public string ListeningTime => State.ListeningMinutes is { } m
        ? $"Total listening time: left {m.Left / 60} h {m.Left % 60} min, right {m.Right / 60} h {m.Right % 60} min"
        : "";

    // ---------- noise control ----------

    public bool NoiseOff { get => State.Noise == NoiseMode.Off; set { if (value) Noise(NoiseMode.Off); } }
    public bool NoiseTransparency { get => State.Noise == NoiseMode.Transparency; set { if (value) Noise(NoiseMode.Transparency); } }
    public bool NoiseAnc { get => IsAnc; set { if (value && !IsAnc) Noise(_lastAnc); } }
    public bool IsAnc => State.Noise is NoiseMode.AncLow or NoiseMode.AncNormal or NoiseMode.AncHigh or NoiseMode.AncAdaptive;
    public bool AncSmart { get => State.Noise == NoiseMode.AncAdaptive; set { if (value) Noise(NoiseMode.AncAdaptive); } }
    public bool AncMax { get => State.Noise == NoiseMode.AncHigh; set { if (value) Noise(NoiseMode.AncHigh); } }
    public bool AncModerate { get => State.Noise == NoiseMode.AncNormal; set { if (value) Noise(NoiseMode.AncNormal); } }
    public bool AncMild { get => State.Noise == NoiseMode.AncLow; set { if (value) Noise(NoiseMode.AncLow); } }

    private void Noise(NoiseMode mode)
    {
        if (State.Noise != mode) Send(NoiseControl.Set(mode));
    }

    public bool? WindReduction { get => Toggle(MiscToggle.WindNoiseReduction); set => SetToggle(MiscToggle.WindNoiseReduction, value); }
    public bool? EnhanceVoices { get => Toggle(MiscToggle.EnhanceVoices); set => SetToggle(MiscToggle.EnhanceVoices, value); }

    // ---------- EQ and bass ----------

    public IReadOnlyList<EqChoice> EqChoices =>
    [
        .. new[] { OnboardEq.OriginalSound, OnboardEq.DeepBass, OnboardEq.Serenade, OnboardEq.ClearBass }
            .Select(id => new EqChoice(id, OnboardEq.PresetName(id))),
        .. (State.CustomEqs ?? []).Select(c => new EqChoice(c.Id, c.Name)),
    ];

    public EqChoice? SelectedEq
    {
        get => EqChoices.FirstOrDefault(c => c.Id == State.EqPreset);
        set
        {
            if (value is null || value.Id == State.EqPreset) return;
            Send(ct => _s.Buds.SelectEqAsync(value.Id, ct));
        }
    }

    public bool? DynamicBass { get => Toggle(MiscToggle.DynamicBass); set => SetToggle(MiscToggle.DynamicBass, value); }

    public bool HasBassLevel => State.BassLevel is not null;

    /// <summary>realme Link sets the level only with a custom EQ active (a preset carries its own bass).</summary>
    public bool CanSetBass => DynamicBass == true && State.EqPreset >= OnboardEq.FirstCustomId;

    public double BassLevelValue
    {
        get => State.BassLevel ?? 0;
        set
        {
            var level = (int)Math.Round(Math.Clamp(value, BassLevel.Min, BassLevel.Max));
            if (level != State.BassLevel) Send(BassLevel.Set(level));
        }
    }

    public string BassLevelText => State.EqPreset is < OnboardEq.FirstCustomId ? "set by the preset"
        : State.BassLevel is { } l ? (l > 0 ? $"+{l}" : $"{l}") : "–";

    /// <summary>Null until BudTune has set it: the buds' own read of this switch is not confirmed.</summary>
    public bool? VolumeEnhancer
    {
        get => State.VolumeEnhancer;
        set { if (value is { } on) Send(Protocol.Features.VolumeEnhancer.Set(on)); }
    }

    // ---------- gestures and toggles ----------

    public IReadOnlyList<GestureRow> Gestures { get; }
    public IEnumerable<GestureRow> LeftGestures => Gestures.Take(3);
    public IEnumerable<GestureRow> RightGestures => Gestures.Skip(3);

    public bool? GameMode { get => Toggle(MiscToggle.GameMode); set => SetToggle(MiscToggle.GameMode, value); }
    public bool? AutoPlayPause { get => Toggle(MiscToggle.AutoPlayPause); set => SetToggle(MiscToggle.AutoPlayPause, value); }
    public bool? AutoAnswer { get => Toggle(MiscToggle.AutoAnswer); set => SetToggle(MiscToggle.AutoAnswer, value); }

    private bool? Toggle(MiscToggle t) => State.Toggles is { } d && d.TryGetValue(t, out var on) ? on : null;

    private void SetToggle(MiscToggle t, bool? value)
    {
        if (value is { } on && on != Toggle(t)) Send(MiscToggles.Set(t, on));
    }

    // ---------- sending ----------

    /// <summary>Sends a command; the page then shows what the buds report back (BudSession reads the setting again).</summary>
    internal void Send((ushort Code, byte[] Payload) cmd) => Send(ct => _s.Buds.SendAsync(cmd, ct));

    private async void Send(Func<CancellationToken, Task<bool>> send)
    {
        Message = "";
        try
        {
            if (!CanControl) Message = "The buds are not connected.";
            else if (!await send(CancellationToken.None)) Message = "The buds did not accept that. Try again in a moment.";
        }
        catch (UnsafeCommandException e) { Message = e.Message; }
        catch (Exception) { Message = "The buds did not accept that. Try again in a moment."; } // async void: never let it reach the dispatcher
        Raise(string.Empty);
        foreach (var g in Gestures) g.Refresh();
    }
}
