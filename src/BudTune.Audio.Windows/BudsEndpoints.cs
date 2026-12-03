using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace BudTune.Audio.Windows;

/// <summary>Finds the buds' playback endpoints: the stereo (A2DP) one and the hands-free (call) one.</summary>
public sealed class BudsEndpoints : IDisposable
{
    public const string NameMatch = "realme Buds Air 5";
    private readonly MMDeviceEnumerator _enumerator = new();
    private readonly Notifier _notifier;

    public event Action? Changed;

    public BudsEndpoints()
    {
        _notifier = new Notifier(() => Changed?.Invoke());
        _enumerator.RegisterEndpointNotificationCallback(_notifier);
    }

    public (string? StereoId, string? HandsFreeId) Find()
    {
        string? stereo = null, handsFree = null;
        foreach (var d in _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            using (d)
            {
                var name = d.FriendlyName;
                if (!name.Contains(NameMatch, StringComparison.OrdinalIgnoreCase)) continue;
                if (IsHandsFree(name)) handsFree ??= d.ID;
                else stereo ??= d.ID;
            }
        }
        return (stereo, handsFree);
    }

    /// <summary>Windows names the call endpoint "Headset (... Hands-Free ...)"; the music one "Headphones (...)".</summary>
    public static bool IsHandsFree(string friendlyName)
        => friendlyName.Contains("Hands-Free", StringComparison.OrdinalIgnoreCase)
           || friendlyName.StartsWith("Headset", StringComparison.OrdinalIgnoreCase);

    /// <summary>Current default playback endpoint id (multimedia role), or null.</summary>
    public string? DefaultRenderId()
    {
        try
        {
            using var d = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            return d.ID;
        }
        catch (System.Runtime.InteropServices.COMException) { return null; }
    }

    /// <summary>
    /// Whether an app is recording from the buds' microphone right now (an active capture session on a buds
    /// capture endpoint), which is what makes Windows switch them to the hands-free profile.
    /// </summary>
    public bool MicrophoneInUse()
    {
        try
        {
            foreach (var d in _enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
            {
                using (d)
                {
                    if (!d.FriendlyName.Contains(NameMatch, StringComparison.OrdinalIgnoreCase)) continue;
                    var sessions = d.AudioSessionManager.Sessions;
                    for (var i = 0; i < sessions.Count; i++)
                        if (sessions[i].State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive) return true;
                }
            }
        }
        catch (System.Runtime.InteropServices.COMException) { /* endpoint went away mid-check */ }
        return false;
    }

    /// <summary>Shared-mode sample rate of an endpoint (what Windows mixes at before the Bluetooth encoder), or null.</summary>
    public int? MixSampleRate(string? id)
    {
        if (id is null) return null;
        try
        {
            using var d = _enumerator.GetDevice(id);
            using var client = d.AudioClient;
            return client.MixFormat.SampleRate;
        }
        catch (System.Runtime.InteropServices.COMException) { return null; }
    }

    public void Dispose()
    {
        _enumerator.UnregisterEndpointNotificationCallback(_notifier);
        _enumerator.Dispose();
    }

    private sealed class Notifier(Action changed) : IMMNotificationClient
    {
        public void OnDeviceStateChanged(string deviceId, DeviceState newState) => changed();
        public void OnDeviceAdded(string pwstrDeviceId) => changed();
        public void OnDeviceRemoved(string deviceId) => changed();
        public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId) => changed();
        public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }
    }
}
