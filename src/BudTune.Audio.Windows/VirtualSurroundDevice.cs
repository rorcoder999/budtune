using NAudio.CoreAudioApi;

namespace BudTune.Audio.Windows;

/// <summary>The playback device used as the virtual 7.1 speaker set (e.g. VB-Audio's "CABLE Input").</summary>
public sealed record VirtualSurroundDevice(string Id, string Name, int Channels)
{
    public const string DefaultNameMatch = "CABLE Input";

    public bool Is7Point1 => Channels >= 8;

    /// <summary>First active playback device whose name contains <paramref name="nameMatch"/>, or null.</summary>
    public static VirtualSurroundDevice? Find(string nameMatch)
    {
        if (string.IsNullOrWhiteSpace(nameMatch)) return null;
        using var e = new MMDeviceEnumerator();
        foreach (var d in e.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            using (d)
            {
                if (!d.FriendlyName.Contains(nameMatch, StringComparison.OrdinalIgnoreCase)) continue;
                int channels;
                try { channels = d.AudioClient.MixFormat.Channels; }
                catch (System.Runtime.InteropServices.COMException) { channels = 0; }
                return new VirtualSurroundDevice(d.ID, d.FriendlyName, channels);
            }
        return null;
    }
}
