using BudTune.Protocol.Diagnostics;

namespace BudTune.Protocol.Tests.Vectors;

/// <summary>The frames recorded from the real Buds Air 5 (docs/protocol-vectors/*.jsonl, copied next to the tests).</summary>
public static class CapturedVectors
{
    private static readonly string Dir = Path.Combine(AppContext.BaseDirectory, "Vectors");

    private static readonly Lazy<IReadOnlyList<(string File, FrameLogLine Line)>> Lines = new(() =>
        (Directory.Exists(Dir) ? Directory.GetFiles(Dir, "*.jsonl") : [])
            .SelectMany(f => File.ReadLines(f).Where(l => l.Trim().Length > 0).Select(l => (Path.GetFileName(f), FrameLog.Parse(l))))
            .ToList());

    public static IReadOnlyList<(string File, FrameLogLine Line)> All => Lines.Value;

    public static IEnumerable<FrameLogLine> Sent(ushort code) =>
        All.Select(v => v.Line).Where(l => l.Dir.EndsWith("->buds", StringComparison.Ordinal) && l.Frame.Code == code);

    public static IEnumerable<FrameLogLine> Received(ushort code) =>
        All.Select(v => v.Line).Where(l => !l.Dir.EndsWith("->buds", StringComparison.Ordinal) && l.Frame.Code == code);

    /// <summary>Hex payloads of every frame the phone sent with this code.</summary>
    public static ISet<string> SentPayloads(ushort code) =>
        Sent(code).Select(l => Convert.ToHexStringLower(l.Frame.Payload)).ToHashSet();

    public static string Hex(byte[] bytes) => Convert.ToHexStringLower(bytes);
}
