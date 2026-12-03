using System.Collections.ObjectModel;
using BudTune.App.Services;
using BudTune.Audio.Calibration;
using BudTune.Audio.Windows;

namespace BudTune.App.ViewModels;

public sealed record CalibrationRow(string Frequency, string Left, string Right);

/// <summary>Guided hearing test per ear → personal correction curves for the current buds state.</summary>
public sealed class CalibrationViewModel : Observable, IDisposable
{
    private readonly AppServices _s;
    private CancellationTokenSource? _cts;
    private int _heard;
    private bool _testing;
    private string _instruction = "";
    private string _progressText = "";
    private double _progress;
    private string _message = "";

    public CalibrationViewModel(AppServices services)
    {
        _s = services;
        _s.StatusChanged += OnStatus;
        LoadResults();
    }

    public void Dispose()
    {
        _s.StatusChanged -= OnStatus;
        _cts?.Cancel();
    }

    private void OnStatus() => System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => Raise(nameof(CanStart)));

    public static double Steps => ThresholdCurve.TestFrequencies.Length * 2; // double: bound to ProgressBar.Maximum

    public bool Testing { get => _testing; private set { if (Set(ref _testing, value)) Raise(nameof(CanStart)); } }
    public bool CanStart => !_testing && _s.Devices.StereoId is not null;
    public string Instruction { get => _instruction; private set => Set(ref _instruction, value); }
    public string ProgressText { get => _progressText; private set => Set(ref _progressText, value); }
    public double Progress { get => _progress; private set => Set(ref _progress, value); }
    public string Message { get => _message; private set => Set(ref _message, value); }

    public ObservableCollection<CalibrationRow> Results { get; } = new();
    public bool HasResults => Results.Count > 0;

    public bool UseCalibration
    {
        get => _s.Profiles.Settings.EarCalibrationOn;
        set
        {
            _s.Profiles.EditSettings(st => st with { EarCalibrationOn = value });
            _s.Engine.Reapply();
            Raise();
        }
    }

    /// <summary>Space or the "I hear it" button.</summary>
    public void Heard() => Interlocked.Exchange(ref _heard, 1);

    private bool ConsumeHeard() => Interlocked.Exchange(ref _heard, 0) == 1;

    public async Task StartAsync()
    {
        if (!CanStart || _s.Devices.StereoId is not { } buds) return;
        _cts = new CancellationTokenSource();
        Testing = true;
        Message = "";
        var thresholds = new Dictionary<Ear, Dictionary<double, double>> { [Ear.Left] = new(), [Ear.Right] = new() };
        try
        {
            using var player = TonePlayer.ForDevice(buds, _s.Engine.BeginCalibrationTest);
            var step = 0;
            foreach (var ear in new[] { Ear.Left, Ear.Right })
                foreach (var hz in ThresholdCurve.TestFrequencies)
                {
                    step++;
                    Progress = step;
                    ProgressText = $"{(ear == Ear.Left ? "Left" : "Right")} ear · {Hz(hz)} · {step} of {Steps}";
                    Instruction = "Listen… press Space the moment you hear the tone.";
                    var level = await player.FindThresholdAsync(hz, ear, ConsumeHeard, _cts.Token);
                    // Not heard up to the cap: count it as just above the cap; the ±6 dB clamp limits the result.
                    thresholds[ear][hz] = level ?? TonePlayer.MaxDbfs + TonePlayer.StepDb;
                }
            var ears = new EarCurves(ThresholdCurve.Build(thresholds[Ear.Left]), ThresholdCurve.Build(thresholds[Ear.Right]));
            _s.Offsets.SetEars(_s.BudState.EqPreset, _s.BudState.Noise, ears);
            _s.Offsets.Save(AppServices.CalibrationPath);
            _s.Engine.Reapply();
            LoadResults();
            Message = "Done. Your calibration is saved for the buds' current EQ preset and noise mode.";
        }
        catch (OperationCanceledException) { Message = "Test cancelled; nothing was changed."; }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or IOException or InvalidOperationException)
        {
            Message = "The test stopped: " + e.Message;
        }
        finally
        {
            Testing = false;
            Instruction = "";
            ProgressText = "";
            Progress = 0;
            _cts.Dispose();
            _cts = null;
        }
    }

    public void Cancel() => _cts?.Cancel();

    public void Clear()
    {
        _s.Offsets.ClearEars(_s.BudState.EqPreset, _s.BudState.Noise);
        _s.Offsets.Save(AppServices.CalibrationPath);
        _s.Engine.Reapply();
        LoadResults();
        Message = "Calibration removed.";
    }

    private void LoadResults()
    {
        Results.Clear();
        if (_s.Offsets.EarsFor(_s.BudState.EqPreset, _s.BudState.Noise) is { } ears)
            foreach (var hz in ThresholdCurve.TestFrequencies)
                Results.Add(new CalibrationRow(Hz(hz), Db(ears.Left, hz), Db(ears.Right, hz)));
        Raise(nameof(HasResults));
    }

    private static string Hz(double hz) => hz >= 1000 ? $"{hz / 1000:0.#} kHz" : $"{hz:0} Hz";

    private static string Db(IReadOnlyList<(double Hz, double Db)> curve, double hz) =>
        curve.FirstOrDefault(p => p.Hz == hz) is var p && p != default ? $"{p.Db:+0.0;-0.0;0.0} dB" : "–";
}
