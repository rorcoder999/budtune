using Windows.Devices.Bluetooth;

namespace BudTune.Bluetooth;

/// <summary>
/// Reports when Windows sees the buds' Bluetooth link come up or go down (BluetoothDevice.ConnectionStatusChanged),
/// so the control channel can reconnect at once instead of waiting out its backoff. Opens no channel itself.
/// </summary>
public sealed class BudsLinkWatcher : IDisposable
{
    private readonly BluetoothDevice _device;
    private readonly Action<bool> _changed;

    private BudsLinkWatcher(BluetoothDevice device, Action<bool> changed)
    {
        _device = device;
        _changed = changed;
        _device.ConnectionStatusChanged += OnChanged;
    }

    /// <summary>Starts watching; null when the buds are not known to this PC.</summary>
    public static async Task<BudsLinkWatcher?> StartAsync(ulong address, Action<bool> changed)
    {
        var device = await BluetoothDevice.FromBluetoothAddressAsync(address);
        return device is null ? null : new BudsLinkWatcher(device, changed);
    }

    private void OnChanged(BluetoothDevice sender, object args) =>
        _changed(sender.ConnectionStatus == BluetoothConnectionStatus.Connected);

    public void Dispose()
    {
        _device.ConnectionStatusChanged -= OnChanged;
        _device.Dispose();
    }
}
