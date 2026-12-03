using System.Globalization;

namespace BudTune.Protocol.Client;

public static class BluetoothAddress
{
    /// <summary>The owner's realme Buds Air 5.</summary>
    public const string BudsAir5 = "00:11:22:33:44:55";

    public static ulong Parse(string text)
    {
        var hex = text.Replace(":", "").Replace("-", "");
        if (hex.Length != 12 || !ulong.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value))
            throw new FormatException($"'{text}' is not a Bluetooth address (expected 6 hex bytes)");
        return value;
    }
}
