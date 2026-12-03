namespace BudTune.Protocol.Framing;

/// <summary>Unsigned LEB128, used for the outer length of OPPO frames.</summary>
public static class Leb128
{
    public static byte[] Encode(uint value)
    {
        var bytes = new List<byte>(5);
        do
        {
            var b = (byte)(value & 0x7F);
            value >>= 7;
            if (value != 0) b |= 0x80;
            bytes.Add(b);
        } while (value != 0);
        return bytes.ToArray();
    }

    /// <summary>Returns false when <paramref name="data"/> ends before the number does (or it exceeds 32 bits).</summary>
    public static bool TryDecode(ReadOnlySpan<byte> data, out uint value, out int bytesRead)
    {
        value = 0;
        bytesRead = 0;
        var shift = 0;
        for (var i = 0; i < data.Length && i < 5; i++)
        {
            var b = data[i];
            value |= (uint)(b & 0x7F) << shift;
            if ((b & 0x80) == 0)
            {
                bytesRead = i + 1;
                return true;
            }
            shift += 7;
        }
        value = 0;
        return false;
    }
}
