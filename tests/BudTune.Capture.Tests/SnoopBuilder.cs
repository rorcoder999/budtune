using System.Buffers.Binary;

namespace BudTune.Capture.Tests;

/// <summary>Builds synthetic btsnoop (H4) logs for tests.</summary>
public sealed class SnoopBuilder
{
    public static readonly DateTimeOffset T0 = new(2026, 12, 3, 20, 0, 0, TimeSpan.Zero);
    private const long EpochDelta = 0x00DCDDB30F2F8000;
    private readonly MemoryStream _ms = new();

    public SnoopBuilder(uint datalink = 1002, string magic = "btsnoop\0")
    {
        _ms.Write(System.Text.Encoding.ASCII.GetBytes(magic));
        WriteBE32(1);
        WriteBE32(datalink);
    }

    public byte[] Bytes => _ms.ToArray();
    public Stream Stream() => new MemoryStream(Bytes);

    /// <summary>Adds one record. received = true means the phone received it (buds→phone).</summary>
    public SnoopBuilder Record(bool received, double seconds, byte[] h4)
    {
        WriteBE32((uint)h4.Length);
        WriteBE32((uint)h4.Length);
        WriteBE32(received ? 1u : 0u);
        WriteBE32(0);
        var micros = T0.AddSeconds(seconds).ToUnixTimeMilliseconds() * 1000 + EpochDelta;
        Span<byte> ts = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(ts, micros);
        _ms.Write(ts);
        _ms.Write(h4);
        return this;
    }

    /// <summary>One ACL packet (H4 type 0x02). pb: 0b10 start, 0b01 continuation.</summary>
    public static byte[] Acl(ushort handle, int pb, byte[] data)
    {
        var b = new byte[5 + data.Length];
        b[0] = 0x02;
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(1), (ushort)(handle | (pb << 12)));
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(3), (ushort)data.Length);
        data.CopyTo(b, 5);
        return b;
    }

    public static byte[] L2cap(ushort cid, byte[] payload)
    {
        var b = new byte[4 + payload.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)payload.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), cid);
        payload.CopyTo(b, 4);
        return b;
    }

    public static byte[] ConnReq(byte id, ushort psm, ushort scid)
        => L2cap(0x0001, new byte[] { 0x02, id, 4, 0, (byte)psm, (byte)(psm >> 8), (byte)scid, (byte)(scid >> 8) });

    public static byte[] ConnRsp(byte id, ushort dcid, ushort scid)
        => L2cap(0x0001, new byte[] { 0x03, id, 8, 0, (byte)dcid, (byte)(dcid >> 8), (byte)scid, (byte)(scid >> 8), 0, 0, 0, 0 });

    /// <summary>An RFCOMM frame. uih=false gives a SABM (control 0x2F).</summary>
    public static byte[] Rfcomm(byte dlci, byte[] info, bool credit = false, bool uih = true)
    {
        var b = new List<byte> { (byte)((dlci << 2) | 0x03) };
        b.Add(uih ? (byte)(credit ? 0xFF : 0xEF) : (byte)0x3F);
        if (info.Length < 128) b.Add((byte)((info.Length << 1) | 1));
        else { b.Add((byte)((info.Length << 1) & 0xFE)); b.Add((byte)(info.Length >> 7)); }
        if (credit) b.Add(0x05);
        b.AddRange(info);
        b.Add(0x9A); // FCS (not checked)
        return b.ToArray();
    }

    private void WriteBE32(uint v)
    {
        Span<byte> s = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(s, v);
        _ms.Write(s);
    }
}
