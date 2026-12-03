using System.Buffers.Binary;

namespace BudTune.Protocol.Framing;

/// <summary>
/// Wire format: 0xAA · LEB128(totalLength) · flags u16 LE · code u16 LE · seq u8 · payloadLength u16 LE · payload,
/// where totalLength = 7 + payloadLength.
/// </summary>
public static class FrameCodec
{
    public const byte Preamble = 0xAA;
    public const int HeaderLength = 7;

    public static byte[] Encode(ushort code, byte seq, ReadOnlySpan<byte> payload)
        => Encode(0, code, seq, payload);

    /// <summary>Wire bytes of a decoded frame, header flags included (used to log what the buds sent).</summary>
    public static byte[] EncodeFrame(OppoFrame frame) => Encode(frame.Flags, frame.Code, frame.Seq, frame.Payload);

    private static byte[] Encode(ushort flags, ushort code, byte seq, ReadOnlySpan<byte> payload)
    {
        if (payload.Length > ushort.MaxValue) throw new ArgumentOutOfRangeException(nameof(payload));
        var total = (uint)(HeaderLength + payload.Length);
        var len = Leb128.Encode(total);
        var buf = new byte[1 + len.Length + total];
        buf[0] = Preamble;
        len.CopyTo(buf, 1);
        var body = buf.AsSpan(1 + len.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(body, flags);
        BinaryPrimitives.WriteUInt16LittleEndian(body[2..], code);
        body[4] = seq;
        BinaryPrimitives.WriteUInt16LittleEndian(body[5..], (ushort)payload.Length);
        payload.CopyTo(body[HeaderLength..]);
        return buf;
    }
}
