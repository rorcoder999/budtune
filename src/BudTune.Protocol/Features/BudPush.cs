using System.Buffers.Binary;
using BudTune.Protocol.Commands;
using BudTune.Protocol.Framing;
using BudTune.Protocol.Messages;

namespace BudTune.Protocol.Features;

/// <summary>A change the buds report on their own (docs/protocol.md §2.4).</summary>
public abstract record BudPush
{
    /// <summary>The push this frame carries, or null when it is not a push or its meaning is not known.</summary>
    public static BudPush? Parse(OppoFrame frame)
    {
        var p = frame.Payload;
        if (frame.Code == (ushort)CommandCode.SubscriptionRet && p.Length >= 2)
        {
            switch (p[0])
            {
                case 0x01:
                    byte[] asRet = [0x00, .. p.AsSpan(1)];
                    try { return new BatteryPush(BatteryReport.Parse(asRet)); }
                    catch (ProtocolException) { return null; }
                case 0x03 when p.Length >= 4 && p[1] == 0x01 && p[2] == 0x01:
                    return NoiseControl.FromWire(p[3]) is { } mode ? new NoiseModePush(mode) : null;
                case 0x05 when p[1] <= 1:
                    return new GameModePush(p[1] == 1);
            }
            return null;
        }
        // The buds announce the bass level on their own after every EQ change (with the EQ write's seq).
        if (frame.Code == (ushort)CommandCode.BassLevelRet)
        {
            try { return new BassLevelPush(BassLevel.Parse(p)); }
            catch (ProtocolException) { return null; }
        }
        if (frame.Code == (ushort)CommandCode.ListeningTime && p.Length >= 11 && p[1] == 0x01 && p[6] == 0x02)
            return new ListeningTimePush(BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)), BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(7)));
        return null;
    }
}

public sealed record BatteryPush(BatteryReport Report) : BudPush;

public sealed record NoiseModePush(NoiseMode Mode) : BudPush;

public sealed record GameModePush(bool On) : BudPush;

public sealed record BassLevelPush(int Level) : BudPush;

/// <summary>Total listening time per bud, in minutes.</summary>
public sealed record ListeningTimePush(uint LeftMinutes, uint RightMinutes) : BudPush;
