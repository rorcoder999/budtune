using System.Globalization;

namespace BudTune.Audio.Windows;

/// <summary>
/// The Bluetooth codec line for the UI. Windows has no public API that reports the negotiated A2DP codec, so this
/// only states what is certain:
/// - HKLM\SYSTEM\CurrentControlSet\Services\BthA2dp\Parameters\BluetoothAacEnable = 0 turns AAC off in the Windows
///   A2DP driver, so the link can only be SBC (the mandatory codec).
/// - Otherwise AAC is allowed and the Buds Air 5 support it, so AAC is expected, but nothing confirms it: shown as
///   "unknown (AAC expected)", never guessed.
/// The sample rate is the endpoint's shared-mode mix format, which Windows does expose.
/// </summary>
public static class CodecProbe
{
    public const string A2dpParametersKey = @"HKLM\SYSTEM\CurrentControlSet\Services\BthA2dp\Parameters";

    public static string Describe(IRegistryReader reg, int? sampleRateHz)
    {
        var codec = reg.GetValue(A2dpParametersKey, "BluetoothAacEnable") is int aac && aac == 0 ? "SBC" : "unknown (AAC expected)";
        return sampleRateHz is int hz
            ? $"{codec} · {(hz / 1000.0).ToString("0.#", CultureInfo.InvariantCulture)} kHz"
            : codec;
    }
}
