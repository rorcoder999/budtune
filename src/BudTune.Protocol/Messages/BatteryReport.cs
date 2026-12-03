namespace BudTune.Protocol.Messages;

public sealed record BatteryLevel(int Percent, bool Charging);

/// <summary>BATTERY_RET payload: status, count, then (index, level | charging&lt;&lt;7) pairs. Index 1 = left, 2 = right, 3 = case.</summary>
public sealed record BatteryReport(BatteryLevel? Left, BatteryLevel? Right, BatteryLevel? Case)
{
    public static BatteryReport Parse(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 2) throw new ProtocolException($"battery payload too short ({payload.Length} bytes)");
        if (payload[0] != 0) throw new ProtocolException($"battery status 0x{payload[0]:x2}");

        BatteryLevel? left = null, right = null, @case = null;
        for (var i = 2; i + 1 < payload.Length; i += 2)
        {
            var index = payload[i];
            if (index == 0xFF) continue;
            var level = new BatteryLevel(payload[i + 1] & 0x7F, (payload[i + 1] & 0x80) != 0);
            if (level.Percent > 100) continue;
            switch (index)
            {
                case 1: left = level; break;
                case 2: right = level; break;
                case 3: if (level.Percent > 0) @case = level; break; // case reports 0 when unknown/closed
                default: throw new ProtocolException($"unknown battery index {index}");
            }
        }
        return new BatteryReport(left, right, @case);
    }
}
