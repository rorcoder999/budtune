namespace BudTune.Audio.Surround;

/// <summary>Whether virtual surround can run right now, and what to tell the user if not.</summary>
public static class SurroundPlan
{
    public enum Step { Off, Blocked, Run }

    public sealed record Inputs(bool Want, string DeviceName, bool DeviceFound, int DeviceChannels, bool ApoOnDevice,
        bool BudsConnected, bool HrirChosen);

    public sealed record Decision(Step Step, string Message);

    public static Decision Decide(Inputs i)
    {
        if (!i.Want) return new(Step.Off, "");
        if (!i.DeviceFound)
            return new(Step.Blocked, $"No virtual 7.1 device found (looking for “{i.DeviceName}”). See Setup → Virtual surround.");
        if (i.DeviceChannels < 8)
            return new(Step.Blocked, $"“{i.DeviceName}” is set to {i.DeviceChannels} channels. In Sound settings → {i.DeviceName} → Configure, choose 7.1 Surround.");
        if (!i.ApoOnDevice)
            return new(Step.Blocked, $"Tick “{i.DeviceName}” in Equalizer APO's Configurator, then restart the PC.");
        if (!i.BudsConnected) return new(Step.Blocked, "Connect the buds to use surround.");
        return new(Step.Run, i.HrirChosen ? "" : "No HRIR set chosen: using a plain 7.1 → stereo fold-down. Import one for 3D placement.");
    }
}
