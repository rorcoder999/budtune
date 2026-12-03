using BudTune.Protocol.Framing;

namespace BudTune.Capture;

public sealed record CapturedFrame(DateTimeOffset Time, string Dir, int Burst, OppoFrame Frame);

/// <summary>Finds the RFCOMM streams that carry OPPO frames and numbers the phone's command bursts.</summary>
public static class OppoStreamFinder
{
    public const double MinFramedShare = 0.9;

    public static IReadOnlyList<CapturedFrame> Find(IEnumerable<RfcommPayload> payloads, TimeSpan burstGap)
    {
        var streams = new Dictionary<(ushort, byte, bool), (FrameReader Reader, long Fed, long Framed, List<(DateTimeOffset, bool, OppoFrame)> Frames)>();
        foreach (var p in payloads)
        {
            var key = (p.AclHandle, p.Dlci, p.Received);
            if (!streams.TryGetValue(key, out var s)) s = (new FrameReader(), 0, 0, new());
            s.Fed += p.Data.Length;
            foreach (var f in s.Reader.Feed(p.Data))
            {
                s.Framed += FrameCodec.EncodeFrame(f).Length;
                s.Frames.Add((p.Time, p.Received, f));
            }
            streams[key] = s;
        }

        var kept = streams.Values
            .Where(s => s.Frames.Count > 0 && s.Framed >= MinFramedShare * s.Fed)
            .SelectMany(s => s.Frames)
            .OrderBy(x => x.Item1)
            .ToList();

        var result = new List<CapturedFrame>(kept.Count);
        var burst = 0;
        DateTimeOffset? lastSent = null;
        foreach (var (time, rx, frame) in kept)
        {
            if (!rx)
            {
                if (lastSent is { } last && time - last > burstGap) burst++;
                lastSent = time;
            }
            result.Add(new CapturedFrame(time, rx ? "buds->phone" : "phone->buds", burst, frame));
        }
        return result;
    }
}
