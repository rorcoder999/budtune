namespace BudTune.Protocol.Framing;

/// <summary>One decoded OPPO/realme control frame. Flags is 0 when we send; realme buds reply with 4 (sometimes 8).</summary>
public sealed record OppoFrame(ushort Flags, ushort Code, byte Seq, byte[] Payload);
