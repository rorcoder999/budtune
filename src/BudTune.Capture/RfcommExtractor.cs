using System.Buffers.Binary;

namespace BudTune.Capture;

public sealed record RfcommPayload(DateTimeOffset Time, bool Received, ushort AclHandle, byte Dlci, byte[] Data);

/// <summary>ACL → L2CAP (with reassembly) → RFCOMM UIH data, for L2CAP channels opened on PSM 3.</summary>
public static class RfcommExtractor
{
    private const byte H4Acl = 0x02;
    private const ushort SignalingCid = 0x0001;
    private const ushort RfcommPsm = 0x0003;

    public static IEnumerable<RfcommPayload> Extract(IEnumerable<SnoopRecord> records)
    {
        var partial = new Dictionary<(ushort Handle, bool Rx), List<byte>>();
        var rfcommCids = new Dictionary<ushort, HashSet<ushort>>();
        var pendingReqs = new HashSet<(ushort Handle, byte Id)>();

        foreach (var rec in records)
        {
            if (rec.Data.Length < 5 || rec.Data[0] != H4Acl) continue;
            var hdr = BinaryPrimitives.ReadUInt16LittleEndian(rec.Data.AsSpan(1));
            var handle = (ushort)(hdr & 0x0FFF);
            var pb = (hdr >> 12) & 0x3;
            var len = BinaryPrimitives.ReadUInt16LittleEndian(rec.Data.AsSpan(3));
            var data = rec.Data.AsSpan(5, Math.Min(len, rec.Data.Length - 5));

            var key = (handle, rec.Received);
            if (pb == 0b01)
            {
                if (!partial.TryGetValue(key, out var buf)) continue; // continuation without a start
                buf.AddRange(data.ToArray());
            }
            else
            {
                partial[key] = new List<byte>(data.ToArray());
            }

            var acc = partial[key];
            if (acc.Count < 4) continue;
            var l2len = BinaryPrimitives.ReadUInt16LittleEndian(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(acc));
            if (acc.Count < l2len + 4) continue;

            var l2 = acc.ToArray();
            partial.Remove(key);
            var cid = BinaryPrimitives.ReadUInt16LittleEndian(l2.AsSpan(2));
            var payload = l2.AsSpan(4, l2len);

            if (cid == SignalingCid)
            {
                ReadSignaling(payload, handle, rfcommCids, pendingReqs);
                continue;
            }
            if (!rfcommCids.TryGetValue(handle, out var cids) || !cids.Contains(cid)) continue;
            if (ParseUih(payload) is { } uih)
                yield return new RfcommPayload(rec.Time, rec.Received, handle, uih.Dlci, uih.Data);
        }
    }

    private static void ReadSignaling(ReadOnlySpan<byte> p, ushort handle,
        Dictionary<ushort, HashSet<ushort>> rfcommCids, HashSet<(ushort, byte)> pendingReqs)
    {
        while (p.Length >= 4)
        {
            var code = p[0];
            var id = p[1];
            var len = BinaryPrimitives.ReadUInt16LittleEndian(p[2..]);
            if (p.Length < 4 + len) return;
            var body = p.Slice(4, len);
            if (!rfcommCids.TryGetValue(handle, out var set)) rfcommCids[handle] = set = new HashSet<ushort>();

            if (code == 0x02 && len >= 4 && BinaryPrimitives.ReadUInt16LittleEndian(body) == RfcommPsm)
            {
                set.Add(BinaryPrimitives.ReadUInt16LittleEndian(body[2..]));
                pendingReqs.Add((handle, id));
            }
            else if (code == 0x03 && len >= 4 && pendingReqs.Contains((handle, id)))
            {
                var dcid = BinaryPrimitives.ReadUInt16LittleEndian(body);
                if (dcid != 0) set.Add(dcid);
            }
            p = p[(4 + len)..];
        }
    }

    private static (byte Dlci, byte[] Data)? ParseUih(ReadOnlySpan<byte> f)
    {
        if (f.Length < 4) return null;
        var dlci = (byte)(f[0] >> 2);
        var control = f[1];
        if ((control & 0xEF) != 0xEF || dlci == 0) return null; // only UIH data on data channels
        int length, pos;
        if ((f[2] & 1) != 0) { length = f[2] >> 1; pos = 3; }
        else
        {
            if (f.Length < 5) return null;
            length = (f[2] >> 1) | (f[3] << 7);
            pos = 4;
        }
        if (control == 0xFF) pos++; // credit byte
        if (length == 0 || f.Length < pos + length + 1) return null; // + FCS
        return (dlci, f.Slice(pos, length).ToArray());
    }
}
