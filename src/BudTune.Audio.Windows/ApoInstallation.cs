namespace BudTune.Audio.Windows;

public enum ApoState { NotInstalled, InstalledDeviceNotEnabled, Ready }

/// <summary>
/// Is Equalizer APO installed, and is it active on a given playback endpoint?
/// "Active" = one of APO's CLSIDs appears in the endpoint's FxProperties, which is what APO's Configurator writes.
/// </summary>
public sealed class ApoInstallation(IRegistryReader reg)
{
    private const string ApoKey = @"HKLM\SOFTWARE\EqualizerAPO";
    private const string RenderKey = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render";

    /// <summary>Equalizer APO's pre-mix and post-mix effect CLSIDs (from its source, EqualizerAPO.h).</summary>
    public static readonly string[] ApoClsids =
    {
        "{EACD2258-FCAC-4FF4-B36D-419E924A6D79}",
        "{EC1CC9CE-FAED-4822-828A-82A81A6F018F}",
    };

    public string? ConfigDir => reg.GetValue(ApoKey, "ConfigPath") as string;

    public ApoState GetState(string endpointId)
    {
        if (string.IsNullOrEmpty(ConfigDir)) return ApoState.NotInstalled;
        var fx = $@"{RenderKey}\{EndpointGuid(endpointId)}\FxProperties";
        foreach (var name in reg.GetValueNames(fx))
        {
            var values = reg.GetValue(fx, name) switch
            {
                string s => new[] { s },
                string[] a => a,
                _ => Array.Empty<string>(),
            };
            if (values.Any(v => ApoClsids.Any(c => v.Contains(c, StringComparison.OrdinalIgnoreCase))))
                return ApoState.Ready;
        }
        return ApoState.InstalledDeviceNotEnabled;
    }

    /// <summary>"{0.0.0.00000000}.{guid}" (an MMDevice id) → "{guid}".</summary>
    public static string EndpointGuid(string endpointId)
    {
        var dot = endpointId.LastIndexOf("}.{", StringComparison.Ordinal);
        return dot < 0 ? endpointId : endpointId[(dot + 2)..];
    }
}
