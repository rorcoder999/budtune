using BudTune.Audio.Model;
using BudTune.Audio.Profiles;
using BudTune.Audio.Windows;

namespace BudTune.App.Services;

/// <summary>
/// The profile list, the active profile, per-app switching and hotkeys. Edits made anywhere in the app go to the
/// engine; this service writes them back into the active profile and saves (at most once a second).
/// Create on the UI thread (hotkeys and the foreground hook need its message loop).
/// </summary>
public sealed class ProfileService : IDisposable
{
    private readonly EngineService _engine;
    private readonly ProfileStore _store = new(AppPaths.DataDir);
    private readonly ForegroundWatcher _foreground = new();
    private readonly HotkeyService _hotkeys = new();
    private readonly AutoSwitcher _switcher;
    private readonly Throttle<IReadOnlyList<SoundProfile>> _save;
    private List<SoundProfile> _profiles;

    public AppSettings Settings { get; private set; }
    public IReadOnlyList<SoundProfile> Profiles => _profiles;
    public string Active { get; private set; }

    /// <summary>Set when profiles.json could not be read at startup.</summary>
    public string? LoadWarning { get; }

    /// <summary>Hotkeys that could not be registered (taken by another app, or not understood).</summary>
    public IReadOnlyList<string> HotkeyFailures { get; private set; } = [];

    /// <summary>The list or the active profile changed (raised on the UI thread).</summary>
    public event Action? Changed;

    /// <summary>A switched-to profile carries bud settings (noise mode, onboard EQ, game mode) to send to the buds.</summary>
    public event Action<BudSettings>? BudSettingsRequested;

    public ProfileService(EngineService engine)
    {
        _engine = engine;
        Settings = SettingsStore.Load();
        _profiles = _store.Load(out var warning).ToList();
        LoadWarning = warning;
        _save = new Throttle<IReadOnlyList<SoundProfile>>(_store.Save, TimeSpan.FromSeconds(1));

        Active = _profiles.Any(p => p.Name == Settings.ActiveProfile) ? Settings.ActiveProfile : _profiles[0].Name;
        _switcher = new AutoSwitcher(() => Settings.Rules, Active);

        _engine.ProfileChanged += OnEngineChanged;
        _foreground.Changed += OnForeground;
        _hotkeys.Pressed += OnHotkey;
        HotkeyFailures = _hotkeys.Register(Settings.Hotkeys);

        _engine.Apply(Find(Active)!);
    }

    public SoundProfile? Find(string name) => _profiles.FirstOrDefault(p => p.Name == name);

    /// <summary>Switch by the owner's choice (window, tray or hotkey).</summary>
    public void SwitchTo(string name)
    {
        if (Find(name) is null) return;
        _switcher.ManualSwitch(name, _foreground.Current);
        Activate(name);
    }

    private void Activate(string name)
    {
        var p = Find(name);
        if (p is null) return;
        Active = name;
        _engine.Apply(p);
        UpdateSettings(Settings with { ActiveProfile = name });
        if (p.Buds is { } buds) BudSettingsRequested?.Invoke(buds);
        Changed?.Invoke();
    }

    public void AddCopyOfActive()
    {
        var name = UniqueName(Active + " copy");
        _profiles.Add(_engine.Current with { Name = name });
        Persist();
        SwitchTo(name);
    }

    public void Add(SoundProfile p)
    {
        _profiles.Add(p with { Name = UniqueName(p.Name) });
        Persist();
        Changed?.Invoke();
    }

    public bool Rename(string oldName, string newName)
    {
        newName = newName.Trim();
        var i = _profiles.FindIndex(p => p.Name == oldName);
        if (i < 0 || newName.Length == 0 || _profiles.Any(p => p.Name == newName)) return false;
        _profiles[i] = _profiles[i] with { Name = newName };
        var rules = Settings.Rules.Select(r => r.ProfileName == oldName ? r with { ProfileName = newName } : r).ToArray();
        UpdateSettings(Settings with { Rules = rules });
        if (Active == oldName) { Active = newName; _engine.Apply(_profiles[i]); UpdateSettings(Settings with { ActiveProfile = newName }); }
        Persist();
        Changed?.Invoke();
        return true;
    }

    public void Delete(string name)
    {
        if (_profiles.Count <= 1) return;
        _profiles.RemoveAll(p => p.Name == name);
        UpdateSettings(Settings with { Rules = Settings.Rules.Where(r => r.ProfileName != name).ToArray() });
        Persist();
        if (Active == name) Activate(_profiles[0].Name);
        else Changed?.Invoke();
    }

    public void Export(string name, string path) { if (Find(name) is { } p) _store.Export(p, path); }

    /// <exception cref="FormatException">Not a profile or parametric EQ file.</exception>
    public string Import(string path)
    {
        var p = _store.Import(path);
        var name = UniqueName(p.Name);
        _profiles.Add(p with { Name = name });
        Persist();
        Changed?.Invoke();
        return name;
    }

    public void SetRules(IReadOnlyList<AppRule> rules) { UpdateSettings(Settings with { Rules = rules.ToArray() }); Changed?.Invoke(); }

    public void SetAutoSwitch(bool on) { UpdateSettings(Settings with { AutoSwitch = on }); Changed?.Invoke(); }

    public IReadOnlyList<string> SetHotkeys(IReadOnlyDictionary<string, string> bindings)
    {
        UpdateSettings(Settings with { Hotkeys = new Dictionary<string, string>(bindings) });
        HotkeyFailures = _hotkeys.Register(Settings.Hotkeys);
        Changed?.Invoke();
        return HotkeyFailures;
    }

    private void OnEngineChanged(SoundProfile p)
    {
        if (p.Name != Active) return;
        var i = _profiles.FindIndex(x => x.Name == p.Name);
        if (i < 0 || ReferenceEquals(_profiles[i], p)) return;
        _profiles[i] = p;
        Persist();
    }

    private void OnForeground(string process)
    {
        if (!Settings.AutoSwitch) return;
        var target = _switcher.OnForeground(process);
        if (target is not null && target != Active && Find(target) is not null) Activate(target);
    }

    private void OnHotkey(string action)
    {
        if (action == HotkeyService.Bypass) { _engine.SetBypass(!_engine.Current.Bypass); return; }
        for (var n = 1; n <= 9; n++)
            if (action == HotkeyService.ProfileAction(n) && n <= _profiles.Count) SwitchTo(_profiles[n - 1].Name);
    }

    private string UniqueName(string name)
    {
        var candidate = name;
        for (var n = 2; _profiles.Any(p => p.Name == candidate); n++) candidate = $"{name} {n}";
        return candidate;
    }

    private void Persist() => _save.Submit(_profiles.ToArray());

    /// <summary>Changes and saves settings that have no page of their own here (surround device, restore id).</summary>
    public void EditSettings(Func<AppSettings, AppSettings> change) => UpdateSettings(change(Settings));

    private void UpdateSettings(AppSettings s)
    {
        Settings = s;
        try { SettingsStore.Save(s); } catch (IOException) { /* next change retries */ }
    }

    public void Dispose()
    {
        _engine.ProfileChanged -= OnEngineChanged;
        _save.Dispose(); // flushes the pending save
        _hotkeys.Dispose();
        _foreground.Dispose();
    }
}
