using BudTune.Protocol.Framing;
using static BudTune.Capture.Tests.SnoopBuilder;

namespace BudTune.Capture.Tests;

public class BtSnoopReaderTests
{
    [Fact]
    public void Reader_ParsesHeader_And_TwoRecords_WithDirection()
    {
        var log = new SnoopBuilder().Record(false, 0, new byte[] { 0x02, 0xAA }).Record(true, 1.5, new byte[] { 0x04, 0x0E });
        var records = BtSnoopReader.Read(log.Stream()).ToList();
        Assert.Equal(2, records.Count);
        Assert.False(records[0].Received);
        Assert.True(records[1].Received);
        Assert.Equal(T0, records[0].Time);
        Assert.Equal(T0.AddSeconds(1.5), records[1].Time);
        Assert.Equal(new byte[] { 0x02, 0xAA }, records[0].Data);
    }

    [Fact]
    public void Reader_BadMagic_Throws()
        => Assert.Throws<InvalidDataException>(() => BtSnoopReader.Read(new SnoopBuilder(magic: "notsnoop").Stream()).ToList());
}

public class RfcommExtractorTests
{
    private const ushort H = 0x000B;

    /// <summary>Connection setup: phone opens PSM 3 with SCID 0x0040, buds answer DCID 0x0041.</summary>
    private static SnoopBuilder Setup() => new SnoopBuilder()
        .Record(false, 0, Acl(H, 0b10, ConnReq(1, 0x0003, 0x0040)))
        .Record(true, 0, Acl(H, 0b10, ConnRsp(1, 0x0041, 0x0040)));

    private static List<RfcommPayload> Extract(SnoopBuilder b) => RfcommExtractor.Extract(BtSnoopReader.Read(b.Stream())).ToList();

    [Fact]
    public void Extractor_FindsRfcommCid_FromConnectionRequestPsm3()
    {
        var log = Setup()
            .Record(false, 1, Acl(H, 0b10, L2cap(0x0041, Rfcomm(2, new byte[] { 1, 2, 3 }))))
            .Record(true, 1, Acl(H, 0b10, L2cap(0x0040, Rfcomm(2, new byte[] { 4, 5 }))))
            .Record(false, 1, Acl(H, 0b10, L2cap(0x0050, Rfcomm(2, new byte[] { 9 })))); // not RFCOMM
        var p = Extract(log);
        Assert.Equal(2, p.Count);
        Assert.Equal(new byte[] { 1, 2, 3 }, p[0].Data);
        Assert.False(p[0].Received);
        Assert.Equal(new byte[] { 4, 5 }, p[1].Data);
        Assert.Equal(2, p[1].Dlci);
        Assert.Equal(H, p[1].AclHandle);
    }

    [Fact]
    public void Extractor_ReassemblesL2capAcrossAclContinuation()
    {
        var info = Enumerable.Range(0, 60).Select(i => (byte)i).ToArray();
        var l2 = L2cap(0x0041, Rfcomm(2, info));
        var log = Setup()
            .Record(false, 1, Acl(H, 0b10, l2[..20]))
            .Record(false, 1, Acl(H, 0b01, l2[20..40]))
            .Record(false, 1, Acl(H, 0b01, l2[40..]));
        Assert.Equal(info, Assert.Single(Extract(log)).Data);
    }

    [Fact]
    public void Extractor_TwoByteRfcommLength()
    {
        var info = Enumerable.Range(0, 200).Select(i => (byte)i).ToArray();
        var log = Setup().Record(false, 1, Acl(H, 0b10, L2cap(0x0041, Rfcomm(2, info))));
        Assert.Equal(info, Assert.Single(Extract(log)).Data);
    }

    [Fact]
    public void Extractor_SkipsCreditByte_WhenControlIsFF()
    {
        var log = Setup().Record(false, 1, Acl(H, 0b10, L2cap(0x0041, Rfcomm(2, new byte[] { 7, 8 }, credit: true))));
        Assert.Equal(new byte[] { 7, 8 }, Assert.Single(Extract(log)).Data);
    }

    [Fact]
    public void Extractor_IgnoresDlci0_AndNonUih()
    {
        var log = Setup()
            .Record(false, 1, Acl(H, 0b10, L2cap(0x0041, Rfcomm(0, new byte[] { 1 }))))
            .Record(false, 1, Acl(H, 0b10, L2cap(0x0041, Rfcomm(2, Array.Empty<byte>(), uih: false))));
        Assert.Empty(Extract(log));
    }
}

public class OppoStreamFinderTests
{
    private static RfcommPayload P(double s, bool rx, byte dlci, byte[] data) => new(T0.AddSeconds(s), rx, 0x000B, dlci, data);

    [Fact]
    public void Finder_KeepsOppoStream_DropsOtherDlci()
    {
        var payloads = new[]
        {
            P(0, false, 2, FrameCodec.Encode(0x0106, 0, ReadOnlySpan<byte>.Empty)),
            P(0, true, 2, FrameCodec.Encode(0x8106, 0, new byte[] { 0x00, 0x00 })),
            P(0, false, 4, new byte[] { 0x10, 0x20, 0x30, 0x40, 0x50 }),
            P(0, false, 4, new byte[] { 0xAA, 0x07, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x99, 0x98, 0x97, 0x96, 0x95, 0x94, 0x93, 0x92, 0x91, 0x90, 0x89 }),
        };
        var frames = OppoStreamFinder.Find(payloads, TimeSpan.FromSeconds(5));
        Assert.Equal(2, frames.Count);
        Assert.Equal("phone->buds", frames[0].Dir);
        Assert.Equal(0x0106, frames[0].Frame.Code);
        Assert.Equal("buds->phone", frames[1].Dir);
    }

    [Fact]
    public void Finder_NumbersBursts_ByGap()
    {
        var req = FrameCodec.Encode(0x0106, 0, ReadOnlySpan<byte>.Empty);
        var frames = OppoStreamFinder.Find(new[] { P(0, false, 2, req), P(1, false, 2, req), P(9, false, 2, req) }, TimeSpan.FromSeconds(5));
        Assert.Equal(new[] { 0, 0, 1 }, frames.Select(f => f.Burst));
    }
}
