// SnoopDecode — Android btsnoop_hci.log → OPPO frames as JSONL (Phase 0 capture analysis).
using System.Globalization;
using BudTune.Capture;
using BudTune.Protocol.Commands;
using BudTune.Protocol.Diagnostics;

if (args.Length < 1 || !File.Exists(args[0]))
{
    Console.Error.WriteLine("usage: snoopdecode <btsnoop_hci.log> [--burst-gap 5] [--out frames.jsonl]");
    return 1;
}
string Opt(string name, string fallback)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
}
var gap = TimeSpan.FromSeconds(double.Parse(Opt("--burst-gap", "5"), CultureInfo.InvariantCulture));
var outPath = Opt("--out", "");

using var input = File.OpenRead(args[0]);
var frames = OppoStreamFinder.Find(RfcommExtractor.Extract(BtSnoopReader.Read(input)), gap);
var lines = frames.Select(f => FrameLog.ToJson(f.Time, f.Dir, f.Frame, f.Burst)).ToList();
if (outPath.Length > 0) File.WriteAllLines(outPath, lines);
else lines.ForEach(Console.WriteLine);

var sent = frames.Count(f => f.Dir == "phone->buds");
Console.Error.WriteLine($"{frames.Count} OPPO frames ({sent} phone->buds), {frames.Select(f => f.Burst).DefaultIfEmpty(-1).Max() + 1} bursts");
foreach (var g in frames.Where(f => f.Dir == "phone->buds").GroupBy(f => f.Burst))
    Console.Error.WriteLine($"  burst {g.Key,3} @ {g.First().Time.ToLocalTime():HH:mm:ss}: " +
        string.Join(", ", g.Select(f => $"{CommandCodes.NameOf(f.Frame.Code) ?? $"0x{f.Frame.Code:x4}"} {Convert.ToHexStringLower(f.Frame.Payload)}")));
return 0;
