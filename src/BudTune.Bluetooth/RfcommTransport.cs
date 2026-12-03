using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.WindowsRuntime;
using BudTune.Protocol.Client;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Devices.Enumeration;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;

namespace BudTune.Bluetooth;

/// <summary>
/// The buds' OPPO control channel over Bluetooth Classic RFCOMM. Deliberately has no way to open any other
/// service: SPP (00001101, COM10) and DF21FE2C-… are off-limits (spec §2).
/// </summary>
public sealed class RfcommTransport : IBudTransport
{
    public static readonly Guid OppoService = new("0000079a-d102-11e1-9b23-00025b00a5a5");
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);

    private readonly StreamSocket _socket;
    private readonly BluetoothDevice _device;

    private RfcommTransport(StreamSocket socket, BluetoothDevice device)
    {
        _socket = socket;
        _device = device;
    }

    public static async Task<RfcommTransport> ConnectAsync(ulong address, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ConnectTimeout);
        try
        {
            var device = await BluetoothDevice.FromBluetoothAddressAsync(address).AsTask(timeout.Token)
                ?? throw new BudConnectionException(BudConnectionFailure.DeviceNotFound, "the buds are not paired with this PC");
            if (!device.DeviceInformation.Pairing.IsPaired)
            {
                device.Dispose();
                throw new BudConnectionException(BudConnectionFailure.DeviceNotFound, "no paired Bluetooth device has that address");
            }

            var services = await device.GetRfcommServicesForIdAsync(
                RfcommServiceId.FromUuid(OppoService), BluetoothCacheMode.Uncached).AsTask(timeout.Token);
            if (services.Error == BluetoothError.ConsentRequired || services.Error == BluetoothError.DisabledByUser)
                throw new BudConnectionException(BudConnectionFailure.AccessDenied, $"Bluetooth access refused ({services.Error})");
            if (services.Error != BluetoothError.Success || services.Services.Count == 0)
                throw new BudConnectionException(BudConnectionFailure.ServiceNotFound,
                    $"the buds' control service is not reachable ({services.Error}, {services.Services.Count} found)");

            var service = services.Services[0];
            var access = await service.RequestAccessAsync().AsTask(timeout.Token);
            if (access != DeviceAccessStatus.Allowed)
                throw new BudConnectionException(BudConnectionFailure.AccessDenied, $"access to the buds was {access}");

            var socket = new StreamSocket();
            try
            {
                await socket.ConnectAsync(service.ConnectionHostName, service.ConnectionServiceName).AsTask(timeout.Token);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                socket.Dispose();
                var status = SocketError.GetStatus(e.HResult);
                var reason = status == SocketErrorStatus.ConnectionTimedOut ? BudConnectionFailure.ConnectTimeout : BudConnectionFailure.ChannelBusy;
                throw new BudConnectionException(reason, $"could not open the control channel ({status}, 0x{e.HResult:x8})", e);
            }
            return new RfcommTransport(socket, device);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new BudConnectionException(BudConnectionFailure.ConnectTimeout, "no answer from the buds within 10 s");
        }
    }

    public async Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        await _socket.OutputStream.WriteAsync(data.ToArray().AsBuffer()).AsTask(ct);
        await _socket.OutputStream.FlushAsync().AsTask(ct);
    }

    public async IAsyncEnumerable<ReadOnlyMemory<byte>> ReceiveAsync([EnumeratorCancellation] CancellationToken ct)
    {
        var buffer = new Windows.Storage.Streams.Buffer(2048);
        while (!ct.IsCancellationRequested)
        {
            var read = await _socket.InputStream.ReadAsync(buffer, buffer.Capacity, InputStreamOptions.Partial).AsTask(ct);
            if (read.Length == 0) yield break; // link closed
            yield return read.ToArray();
        }
    }

    public ValueTask DisposeAsync()
    {
        _socket.Dispose();
        _device.Dispose();
        return ValueTask.CompletedTask;
    }
}
