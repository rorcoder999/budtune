using BudTune.Protocol.Commands;
using BudTune.Protocol.Diagnostics;
using BudTune.Protocol.Framing;
using BudTune.Protocol.Messages;

namespace BudTune.Protocol.Tests.Vectors;

/// <summary>
/// Every frame recorded from the real Buds Air 5 (docs/protocol-vectors/*.jsonl: BudProbe on the PC and the realme
/// Link capture) must round-trip through our framing and parsers.
/// </summary>
public class CapturedVectorTests
{
    private static readonly string VectorDir = Path.Combine(AppContext.BaseDirectory, "Vectors");

    public static IReadOnlyList<(string File, FrameLogLine Line)> Vectors()
    {
        var files = Directory.Exists(VectorDir) ? Directory.GetFiles(VectorDir, "*.jsonl") : [];
        return files
            .SelectMany(f => File.ReadLines(f).Where(l => l.Trim().Length > 0).Select(l => (Path.GetFileName(f), FrameLog.Parse(l))))
            .ToList();
    }

    [Fact]
    public void VectorFiles_ArePresent_IncludingTheRealmeLinkCapture()
    {
        var vectors = Vectors();
        Assert.Contains(vectors, v => v.File == "air5-pc-probe.jsonl");
        Assert.True(vectors.Count(v => v.File == "air5-realmelink-capture1.jsonl") > 1000);
    }

    [Fact]
    public void EveryVectorRaw_DecodesToItsFields()
    {
        var vectors = Vectors();
        Assert.NotEmpty(vectors);
        foreach (var (file, line) in vectors)
        {
            var reader = new FrameReader();
            var frames = reader.Feed(line.Raw);
            var f = Assert.Single(frames);
            Assert.True(f.Flags == line.Frame.Flags && f.Code == line.Frame.Code && f.Seq == line.Frame.Seq,
                $"{file}: header mismatch for code 0x{line.Frame.Code:x4}");
            Assert.Equal(line.Frame.Payload, f.Payload);
            Assert.Equal(0, reader.SkippedBytes + reader.MalformedFrames);
        }
    }

    [Fact]
    public void EverySentVector_ReEncodesByteExact()
    {
        var sent = Vectors().Where(v => v.Line.Dir.EndsWith("->buds", StringComparison.Ordinal) && v.Line.Frame.Flags == 0).ToList();
        Assert.True(sent.Count > 500);
        foreach (var (_, line) in sent)
            Assert.Equal(line.Raw, FrameCodec.Encode(line.Frame.Code, line.Frame.Seq, line.Frame.Payload));
    }

    [Fact]
    public void BatteryVectors_Parse()
    {
        var battery = Vectors().Where(v => v.Line.Frame.Code == (ushort)CommandCode.BatteryRet).ToList();
        Assert.NotEmpty(battery);
        foreach (var (_, line) in battery)
        {
            var report = BatteryReport.Parse(line.Frame.Payload);
            foreach (var level in new[] { report.Left, report.Right, report.Case })
                if (level is not null) Assert.InRange(level.Percent, 0, 100);
            Assert.NotNull(report.Left);
        }
    }

    [Fact]
    public void FirmwareVectors_Parse()
    {
        var firmware = Vectors().Where(v => v.Line.Frame.Code == (ushort)CommandCode.FirmwareRet).ToList();
        Assert.NotEmpty(firmware);
        foreach (var (_, line) in firmware)
            Assert.Equal("1.1.0.52", FirmwareInfo.Parse(line.Frame.Payload).Version);
    }
}
