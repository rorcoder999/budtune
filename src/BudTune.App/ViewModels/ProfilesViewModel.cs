using System.Collections.ObjectModel;
using System.Diagnostics;
using BudTune.App.Services;
using BudTune.Audio.Profiles;

namespace BudTune.App.ViewModels;

public sealed class ProfileItem(string name, bool active, string hotkey)
{
    public string Name { get; } = name;
    public bool IsActive { get; } = active;
    public string Hotkey { get; } = hotkey;
    public string Label => IsActive ? Name + "  (active)" : Name;
}

public sealed class RuleRow : Observable
{
    private string _process;
    private string _profile;

    public RuleRow(string process, string profile) { _process = process; _profile = profile; }

    public string Process { get => _process; set => Set(ref _process, value); }
    public string Profile { get => _profile; set => Set(ref _profile, value); }
}

public sealed class HotkeyRow(string action, string label, string gesture) : Observable
{
    private string _gesture = gesture;
    public string Action { get; } = action;
    public string Label { get; } = label;
    public string Gesture { get => _gesture; set => Set(ref _gesture, value); }
}

public sealed class ProfilesViewModel : Observable, IDisposable
{
    private readonly ProfileService _svc;
    private ProfileItem? _selected;
    private string _newRuleProcess = "";
    private string? _newRuleProfile;
    private string _message = "";

    public ObservableCollection<ProfileItem> Items { get; } = new();
    public ObservableCollection<string> Names { get; } = new();
    public ObservableCollection<RuleRow> Rules { get; } = new();
    public ObservableCollection<HotkeyRow> Hotkeys { get; } = new();

    public ProfilesViewModel(ProfileService svc)
    {
        _svc = svc;
        _svc.Changed += Refresh;
        Refresh();
        foreach (var r in _svc.Settings.Rules) Rules.Add(Hook(new RuleRow(r.ProcessName, r.ProfileName)));
        Message = _svc.LoadWarning ?? "";
    }

    public void Dispose() => _svc.Changed -= Refresh;

    public ProfileItem? Selected { get => _selected; set { if (Set(ref _selected, value)) Raise(nameof(HasSelection)); } }
    public bool HasSelection => _selected is not null;
    public string Message { get => _message; set => Set(ref _message, value); }

    public bool AutoSwitch { get => _svc.Settings.AutoSwitch; set => _svc.SetAutoSwitch(value); }

    public string NewRuleProcess { get => _newRuleProcess; set => Set(ref _newRuleProcess, value); }
    public string? NewRuleProfile { get => _newRuleProfile; set => Set(ref _newRuleProfile, value); }

    /// <summary>Programs with a window right now, to pick a rule's app from.</summary>
    public IReadOnlyList<string> RunningApps =>
        Process.GetProcesses()
            .Where(p => { try { return p.MainWindowHandle != IntPtr.Zero; } catch (InvalidOperationException) { return false; } })
            .Select(p => p.ProcessName).Where(n => !n.Equals("BudTune", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();

    public void Use() { if (_selected is { } s) _svc.SwitchTo(s.Name); }
    public void NewFromActive() => _svc.AddCopyOfActive();
    public void Delete() { if (_selected is { } s) _svc.Delete(s.Name); }

    public bool Rename(string newName)
    {
        if (_selected is not { } s) return false;
        var ok = _svc.Rename(s.Name, newName);
        Message = ok ? "" : "That name is empty or already used.";
        if (ok) SyncRulesFromService();
        return ok;
    }

    public void Import(string path)
    {
        try { Message = $"Imported “{_svc.Import(path)}”."; }
        catch (FormatException e) { Message = e.Message; }
        catch (IOException e) { Message = "Could not read the file: " + e.Message; }
    }

    public void Export(string path)
    {
        if (_selected is not { } s) return;
        try { _svc.Export(s.Name, path); Message = $"Saved “{s.Name}” to {path}."; }
        catch (IOException e) { Message = "Could not save: " + e.Message; }
    }

    public void AddRule()
    {
        var process = NewRuleProcess.Trim();
        if (process.Length == 0 || NewRuleProfile is null) return;
        Rules.Add(Hook(new RuleRow(process, NewRuleProfile)));
        NewRuleProcess = "";
        PushRules();
    }

    public void RemoveRule(RuleRow row)
    {
        Rules.Remove(row);
        PushRules();
    }

    public void ApplyHotkeys()
    {
        var failed = _svc.SetHotkeys(Hotkeys.ToDictionary(h => h.Action, h => h.Gesture.Trim()));
        Message = failed.Count == 0 ? "Hotkeys saved." : "These hotkeys could not be set (not understood, or used by another app): " + string.Join(", ", failed);
    }

    private RuleRow Hook(RuleRow r)
    {
        r.PropertyChanged += (_, _) => PushRules();
        return r;
    }

    private void PushRules() =>
        _svc.SetRules(Rules.Where(r => r.Process.Trim().Length > 0).Select(r => new AppRule(r.Process.Trim(), r.Profile)).ToArray());

    private void SyncRulesFromService()
    {
        Rules.Clear();
        foreach (var r in _svc.Settings.Rules) Rules.Add(Hook(new RuleRow(r.ProcessName, r.ProfileName)));
    }

    private void Refresh()
    {
        var selected = _selected?.Name;
        Items.Clear();
        Names.Clear();
        for (var i = 0; i < _svc.Profiles.Count; i++)
        {
            var name = _svc.Profiles[i].Name;
            Items.Add(new ProfileItem(name, name == _svc.Active, _svc.Settings.Hotkeys.GetValueOrDefault(HotkeyService.ProfileAction(i + 1), "")));
            Names.Add(name);
        }
        Selected = Items.FirstOrDefault(p => p.Name == selected) ?? Items.FirstOrDefault(p => p.IsActive);
        NewRuleProfile ??= Names.FirstOrDefault();
        Raise(nameof(AutoSwitch));

        if (Hotkeys.Count == 0)
        {
            var labels = new Dictionary<string, string> { [HotkeyService.Bypass] = "Bypass on/off" };
            for (var n = 1; n <= 4; n++) labels[HotkeyService.ProfileAction(n)] = $"Profile {n}";
            foreach (var (action, label) in labels.OrderBy(l => l.Key == HotkeyService.Bypass ? 1 : 0).ThenBy(l => l.Key))
                Hotkeys.Add(new HotkeyRow(action, label, _svc.Settings.Hotkeys.GetValueOrDefault(action, "")));
        }
    }
}
