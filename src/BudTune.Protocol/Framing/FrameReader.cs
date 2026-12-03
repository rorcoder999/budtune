using System.Buffers.Binary;

namespace BudTune.Protocol.Framing;

/// <summary>Reassembles frames from a byte stream: tolerates split reads, several frames per read, and junk.</summary>
public sealed class FrameReader
{
    /// <summary>Longest frame body we accept; a larger length means the 0xAA was not a real preamble.</summary>
    public const int MaxFrameLength = 2048;

    private readonly List<byte> _buffer = new();

    public int SkippedBytes { get; private set; }
    public int MalformedFrames { get; private set; }

    public IReadOnlyList<OppoFrame> Feed(ReadOnlySpan<byte> chunk)
    {
        foreach (var b in chunk) _buffer.Add(b);
        var frames = new List<OppoFrame>();
        var pos = 0;
        var data = _buffer.ToArray();

        while (pos < data.Length)
        {
            if (data[pos] != FrameCodec.Preamble)
            {
                pos++;
                SkippedBytes++;
                continue;
            }
            if (!Leb128.TryDecode(data.AsSpan(pos + 1), out var total, out var lenBytes))
            {
                if (data.Length - (pos + 1) < 5) break; // length not complete yet
                pos++; // 5+ continuation bytes: not a real length
                SkippedBytes++;
                continue;
            }
            if (total > MaxFrameLength)
            {
                pos++;
                SkippedBytes++;
                continue;
            }
            var start = pos + 1 + lenBytes;
            if (data.Length - start < total)
                break; // frame not complete yet

            var body = data.AsSpan(start, (int)total);
            pos = start + (int)total;

            if (total < FrameCodec.HeaderLength ||
                BinaryPrimitives.ReadUInt16LittleEndian(body[5..]) != total - FrameCodec.HeaderLength)
            {
                MalformedFrames++;
                continue;
            }
            frames.Add(new OppoFrame(
                BinaryPrimitives.ReadUInt16LittleEndian(body),
                BinaryPrimitives.ReadUInt16LittleEndian(body[2..]),
                body[4],
                body[FrameCodec.HeaderLength..].ToArray()));
        }

        _buffer.RemoveRange(0, pos);
        return frames;
    }
}
