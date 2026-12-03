using BudTune.Audio.Windows;

namespace BudTune.App.Services;

/// <summary>The app's long-lived services, created once at startup.</summary>
public sealed class AppServices : IDisposable
{
    public IRegistryReader Registry { get; } = new WindowsRegistryReader();
    public ApoInstallation Apo { get; }
    public BudsEndpoints Endpoints { get; } = new();
    public EngineService Engine { get; }

    /// <summary>Last write error, shown by the Setup view; null when the last write worked.</summary>
    public string? LastWriteError { get; private set; }

    public event Action? StatusChanged;

    public AppServices()
    {
        Apo = new ApoInstallation(Registry);
        Engine = new EngineService(Apo, _ => null);
        Engine.WriteFailed += e => { LastWriteError = e.Message; StatusChanged?.Invoke(); };
        Engine.Written += () => { if (LastWriteError is null) return; LastWriteError = null; StatusChanged?.Invoke(); };
        Endpoints.Changed += RefreshDevices;
        RefreshDevices();
    }

    public (string? StereoId, string? HandsFreeId) Devices { get; private set; }

    public ApoState ApoState => Devices.StereoId is { } id ? Apo.GetState(id) :
        string.IsNullOrEmpty(Apo.ConfigDir) ? ApoState.NotInstalled : ApoState.InstalledDeviceNotEnabled;

    public void RefreshDevices()
    {
        Devices = Endpoints.Find();
        Engine.SetDevices(Devices.StereoId, Devices.HandsFreeId);
        StatusChanged?.Invoke();
    }

    public void Dispose()
    {
        Engine.Dispose();
        Endpoints.Dispose();
    }
}
