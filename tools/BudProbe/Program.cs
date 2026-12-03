// BudProbe — read-only first contact with the buds (Phase 0). Sends only BATTERY_REQ / FIRMWARE_REQ.
using BudTune.Bluetooth;
using BudTune.Protocol.Client;
using BudTune.Protocol.Commands;
using BudTune.Protocol.Diagnostics;
using BudTune.Protocol.Framing;
using BudTune.Protocol.Messages;

var mode = args.FirstOrDefault();
if (mode is not ("battery" or "firmware" or "listen"))
{
    Console.Error.WriteLine("usage: budprobe battery|firmware|listen [--address AA:BB:CC:DD:EE:FF] [--seconds 30] [--log path.jsonl]");
    return 1;
}
string Opt(string name, string fallback)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
}
var address = BluetoothAddress.Parse(Opt("--address", BluetoothAddress.BudsAir5));
var seconds = int.Parse(Opt("--seconds", "30"));
var logPath = Opt("--log", "");
var logLock = new object();

void Log(string dir, OppoFrame f)
{
    var line = FrameLog.ToJson(DateTimeOffset.Now, dir, f);
    Console.WriteLine($"{dir,-9} {CommandCodes.NameOf(f.Code) ?? $"0x{f.Code:x4}",-16} seq={f.Seq,-3} flags={f.Flags} {Convert.ToHexStringLower(FrameCodec.EncodeFrame(f))}");
    if (logPath.Length > 0) lock (logLock) File.AppendAllText(logPath, line + Environment.NewLine);
}

RfcommTransport transport;
try
{
    transport = await RfcommTransport.ConnectAsync(address, CancellationToken.None);
}
catch (BudConnectionException e)
{
    Console.Error.WriteLine($"Cannot reach buds: {e.Reason} — {e.Message}. Fix: {e.Hint}");
    return 2;
}

await using var client = new BudClient(new SendLogger(transport, Log), TimeSpan.FromSeconds(2));
client.FrameReceived += f => Log("buds->pc", f);
try
{
    switch (mode)
    {
        case "battery":
        {
            var reply = await client.RequestAsync((ushort)CommandCode.BatteryReq, ReadOnlyMemory<byte>.Empty, CancellationToken.None);
            var r = BatteryReport.Parse(reply.Payload);
            static string Fmt(BatteryLevel? l) => l is null ? "—" : $"{l.Percent}%{(l.Charging ? " (charging)" : "")}";
            Console.WriteLine($"Left {Fmt(r.Left)} · Right {Fmt(r.Right)} · Case {Fmt(r.Case)}");
            break;
        }
        case "firmware":
        {
            var reply = await client.RequestAsync((ushort)CommandCode.FirmwareReq, ReadOnlyMemory<byte>.Empty, CancellationToken.None);
            var fw = FirmwareInfo.Parse(reply.Payload);
            Console.WriteLine($"Firmware {fw.Version}   (raw: {fw.Raw})");
            break;
        }
        case "listen":
            Console.WriteLine($"Listening {seconds} s (sending nothing)...");
            await Task.WhenAny(Task.Delay(TimeSpan.FromSeconds(seconds)), client.Completion);
            break;
    }
}
catch (Exception e) when (e is TimeoutException or IOException or ProtocolException)
{
    Console.Error.WriteLine($"Cannot reach buds: {e.GetType().Name} — {e.Message}. Fix: take the buds out of the case and retry");
    return 2;
}
return 0;

/// <summary>Logs each frame we send, then passes it to the real transport.</summary>
sealed class SendLogger(IBudTransport inner, Action<string, OppoFrame> log) : IBudTransport
{
    public Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        foreach (var f in new FrameReader().Feed(data.Span)) log("pc->buds", f);
        return inner.SendAsync(data, ct);
    }
    public IAsyncEnumerable<ReadOnlyMemory<byte>> ReceiveAsync(CancellationToken ct) => inner.ReceiveAsync(ct);
    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
