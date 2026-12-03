using System.Buffers.Binary;
using System.Text;

namespace BudTune.Capture;

/// <summary>One btsnoop record. Received = true when the logging device (the phone) received it.</summary>
public sealed record SnoopRecord(DateTimeOffset Time, bool Received, byte[] Data);

/// <summary>Reads Android "btsnoop_hci.log" files (datalink 1002, H4).</summary>
public static class BtSnoopReader
{
    private const long EpochDelta = 0x00DCDDB30F2F8000; // µs from 0000-01-01 to 1970-01-01

    public static IEnumerable<SnoopRecord> Read(Stream s)
    {
        var header = ReadExactly(s, 16) ?? throw new InvalidDataException("file too short for a btsnoop header");
        if (Encoding.ASCII.GetString(header, 0, 8) != "btsnoop\0") throw new InvalidDataException("not a btsnoop file");
        var datalink = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(12));
        if (datalink != 1002) throw new InvalidDataException($"unsupported btsnoop datalink {datalink} (expected 1002, H4)");

        while (ReadExactly(s, 24) is { } rec)
        {
            var incl = (int)BinaryPrimitives.ReadUInt32BigEndian(rec.AsSpan(4));
            var flags = BinaryPrimitives.ReadUInt32BigEndian(rec.AsSpan(8));
            var micros = BinaryPrimitives.ReadInt64BigEndian(rec.AsSpan(16)) - EpochDelta;
            var data = ReadExactly(s, incl);
            if (data is null) yield break; // truncated tail (log still being written)
            yield return new SnoopRecord(DateTimeOffset.FromUnixTimeMilliseconds(micros / 1000).AddTicks(micros % 1000 * 10),
                (flags & 1) != 0, data);
        }
    }

    private static byte[]? ReadExactly(Stream s, int n)
    {
        var buf = new byte[n];
        var got = 0;
        while (got < n)
        {
            var r = s.Read(buf, got, n - got);
            if (r == 0) return null;
            got += r;
        }
        return buf;
    }
}
