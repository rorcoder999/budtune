using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace BudTune.Audio.Windows;

/// <summary>
/// Reads and sets the default playback device. Windows has no public API to set it; this uses the undocumented
/// IPolicyConfig COM interface (the one Sound settings itself uses), stable since Windows 7. Only the Console and
/// Multimedia roles are changed; the Communications role (calls) is left alone.
/// </summary>
public static class DefaultDevice
{
    public static string? Get()
    {
        try
        {
            using var e = new MMDeviceEnumerator();
            using var d = e.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            return d.ID;
        }
        catch (COMException) { return null; }
    }

    /// <summary>Returns false if Windows refused (the device is gone or disabled).</summary>
    public static bool Set(string deviceId)
    {
        var policy = (IPolicyConfig)new CPolicyConfigClient();
        try
        {
            return policy.SetDefaultEndpoint(deviceId, Role.Console) >= 0 & policy.SetDefaultEndpoint(deviceId, Role.Multimedia) >= 0;
        }
        finally { Marshal.ReleaseComObject(policy); }
    }

    /// <summary>Sets the default and checks that Windows now reports it.</summary>
    public static bool SetAndCheck(string deviceId) => Set(deviceId) && Get() == deviceId;

    /// <summary>The first active playback device other than <paramref name="except"/>, or null.</summary>
    public static string? FirstActiveRender(params string?[] except)
    {
        try
        {
            using var e = new MMDeviceEnumerator();
            foreach (var d in e.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                using (d)
                    if (!except.Contains(d.ID)) return d.ID;
        }
        catch (COMException) { }
        return null;
    }

    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    private class CPolicyConfigClient;

    // Slots before SetDefaultEndpoint are declared only to keep the vtable order; they are never called.
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(IntPtr a, IntPtr b);
        [PreserveSig] int GetDeviceFormat(IntPtr a, int b, IntPtr c);
        [PreserveSig] int ResetDeviceFormat(IntPtr a);
        [PreserveSig] int SetDeviceFormat(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int GetProcessingPeriod(IntPtr a, int b, IntPtr c, IntPtr d);
        [PreserveSig] int SetProcessingPeriod(IntPtr a, IntPtr b);
        [PreserveSig] int GetShareMode(IntPtr a, IntPtr b);
        [PreserveSig] int SetShareMode(IntPtr a, IntPtr b);
        [PreserveSig] int GetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int SetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, Role role);
        [PreserveSig] int SetEndpointVisibility(IntPtr a, int b);
    }
}
