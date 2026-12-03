using System.Runtime.InteropServices;

namespace BudTune.Audio.Windows;

/// <summary>
/// The buds' profile services as Windows' own Bluetooth stack has them enabled (the "Services" tab of the device in
/// Devices and Printers). Only the PC side changes: nothing is sent to the buds.
/// </summary>
public static class BluetoothServices
{
    /// <summary>Hands-Free Profile (call audio + microphone).</summary>
    public static readonly Guid HandsFree = new("0000111E-0000-1000-8000-00805F9B34FB");

    public const int ErrorAccessDenied = 5;

    /// <summary>Whether a paired device whose name contains <paramref name="nameMatch"/> has <paramref name="service"/> enabled; null if no such device.</summary>
    public static bool? IsEnabled(string nameMatch, Guid service)
    {
        if (Find(nameMatch) is not { } info) return null;
        uint count = 32;
        var guids = new Guid[count];
        if (BluetoothEnumerateInstalledServices(IntPtr.Zero, ref info, ref count, guids) != 0) return null;
        return guids.Take((int)Math.Min(count, (uint)guids.Length)).Contains(service);
    }

    /// <summary>Enables or disables a service on the paired device. Returns the Win32 error code (0 = done, 5 = needs admin, 2 = device not found).</summary>
    public static int SetEnabled(string nameMatch, Guid service, bool enabled)
    {
        if (Find(nameMatch) is not { } info) return 2;
        return BluetoothSetServiceState(IntPtr.Zero, ref info, ref service, enabled ? 1u : 0u);
    }

    private static DeviceInfo? Find(string nameMatch)
    {
        var search = new SearchParams
        {
            dwSize = Marshal.SizeOf<SearchParams>(),
            fReturnAuthenticated = 1, fReturnRemembered = 1, fReturnConnected = 1,
        };
        var info = new DeviceInfo { dwSize = Marshal.SizeOf<DeviceInfo>() };
        var h = BluetoothFindFirstDevice(ref search, ref info);
        if (h == IntPtr.Zero) return null;
        try
        {
            do
            {
                if (info.szName?.Contains(nameMatch, StringComparison.OrdinalIgnoreCase) == true) return info;
                info = new DeviceInfo { dwSize = Marshal.SizeOf<DeviceInfo>() };
            } while (BluetoothFindNextDevice(h, ref info));
            return null;
        }
        finally { BluetoothFindDeviceClose(h); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SearchParams
    {
        public int dwSize;
        public int fReturnAuthenticated, fReturnRemembered, fReturnUnknown, fReturnConnected, fIssueInquiry;
        public byte cTimeoutMultiplier;
        public IntPtr hRadio;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DeviceInfo
    {
        public int dwSize;
        public ulong Address;
        public uint ulClassofDevice;
        public int fConnected, fRemembered, fAuthenticated;
        public SystemTime stLastSeen, stLastUsed;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] public string szName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemTime { public ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds; }

    [DllImport("bthprops.cpl", SetLastError = true)]
    private static extern IntPtr BluetoothFindFirstDevice(ref SearchParams search, ref DeviceInfo info);

    [DllImport("bthprops.cpl", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BluetoothFindNextDevice(IntPtr hFind, ref DeviceInfo info);

    [DllImport("bthprops.cpl")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BluetoothFindDeviceClose(IntPtr hFind);

    [DllImport("bthprops.cpl")]
    private static extern int BluetoothEnumerateInstalledServices(IntPtr hRadio, ref DeviceInfo info, ref uint count,
        [Out] Guid[] guids);

    [DllImport("bthprops.cpl")]
    private static extern int BluetoothSetServiceState(IntPtr hRadio, ref DeviceInfo info, ref Guid service, uint flags);
}
