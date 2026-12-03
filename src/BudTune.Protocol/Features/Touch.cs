using BudTune.Protocol.Commands;
using BudTune.Protocol.Messages;

namespace BudTune.Protocol.Features;

public enum TouchSide : byte { Left = 0x01, Right = 0x02 }

public enum TouchGesture : byte { DoubleTap = 0x02, TripleTap = 0x03, Hold = 0x04 }

/// <summary>Gesture actions seen on the Air 5. Other values can be read back as unnamed enum values.</summary>
public enum TouchAction : byte { None = 0x00, PlayPause = 0x01, NextTrack = 0x06, NoiseControl = 0x08 }

/// <summary>
/// Touch gestures (docs/protocol.md §2.2). Reading is complete; writing is confirmed only for double tap with
/// play/pause or next track, so everything else is refused before encoding.
/// </summary>
public static class Touch
{
    /// <summary>The fixed request realme Link sends.</summary>
    private static readonly byte[] RequestPayload = [0x0e, 0x01, 0x03, 0x04, 0x05, 0x06, 0x0b, 0x0c, 0x08, 0x0d, 0x11, 0x1f, 0x1a, 0x1b, 0x00];

    public static IReadOnlySet<TouchAction> WritableActions { get; } = new HashSet<TouchAction> { TouchAction.PlayPause, TouchAction.NextTrack };

    public static (ushort Code, byte[] Payload) Request() => ((ushort)CommandCode.TouchConfigReq, (byte[])RequestPayload.Clone());

    internal static bool IsRequest(ReadOnlySpan<byte> p) => p.SequenceEqual(RequestPayload);

    public static (ushort Code, byte[] Payload) Set(TouchSide side, TouchGesture gesture, TouchAction action)
    {
        if (!Enum.IsDefined(side)) throw new ArgumentOutOfRangeException(nameof(side), side, null);
        if (gesture != TouchGesture.DoubleTap)
            throw new ArgumentOutOfRangeException(nameof(gesture), gesture, "only double tap is confirmed for writing");
        if (!WritableActions.Contains(action))
            throw new ArgumentOutOfRangeException(nameof(action), action, "only play/pause and next track are confirmed for writing");
        return ((ushort)CommandCode.TouchConfigSet, [0x01, (byte)side, 0x01, (byte)gesture, (byte)action]);
    }

    /// <summary>TouchConfigRet: status, count, then (side, 01, gesture, action) entries. The gesture-01 slot is not a setting and is skipped.</summary>
    public static IReadOnlyDictionary<(TouchSide Side, TouchGesture Gesture), TouchAction> Parse(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 2) throw new ProtocolException($"touch reply too short ({payload.Length} bytes)");
        if (payload[0] != 0) throw new ProtocolException($"touch status 0x{payload[0]:x2}");
        var map = new Dictionary<(TouchSide, TouchGesture), TouchAction>();
        for (int i = 0, pos = 2; i < payload[1] && pos + 3 < payload.Length; i++, pos += 4)
        {
            var side = (TouchSide)payload[pos];
            var gesture = (TouchGesture)payload[pos + 2];
            if (Enum.IsDefined(side) && Enum.IsDefined(gesture)) map[(side, gesture)] = (TouchAction)payload[pos + 3];
        }
        return map;
    }
}
