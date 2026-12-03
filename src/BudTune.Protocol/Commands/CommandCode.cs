namespace BudTune.Protocol.Commands;

/// <summary>
/// Command codes of the OPPO/realme control protocol (reference: Gadgetbridge). Names are for decoding captures;
/// being listed here is NOT permission to send — see <see cref="Safety.SendPolicy"/>.
/// </summary>
public enum CommandCode : ushort
{
    BatteryReq = 0x0106, BatteryRet = 0x8106,
    SubscriptionSet = 0x0205, SubscriptionAck = 0x8205, SubscriptionRet = 0x0204,
    FirmwareReq = 0x0105, FirmwareRet = 0x8105,
    TouchConfigReq = 0x0108, TouchConfigSet = 0x0401, TouchConfigRet = 0x8108, TouchConfigAck = 0x8401,
    FindDeviceReq = 0x0400, FindDeviceAck = 0x8400, FindPhone = 0x0502,
    MiscConfigSet = 0x0403, MiscConfigReq = 0x010D, MiscConfigAck = 0x8403, MiscConfigRet = 0x810D,
    AncConfigSet = 0x0404, AncConfigReq = 0x010C, AncConfigAck = 0x8404, AncConfigRet = 0x810C,
    MultipointDevicesSet = 0x040B, MultipointDevicesReq = 0x0112, MultipointDevicesAck = 0x840B, MultipointDevicesRet = 0x8112,
    EarbudsStatusReq = 0x0109, EarbudsStatusRet = 0x8109,
    // Seen in the realme Link capture of the Air 5 (names are ours, docs/protocol.md §2):
    EqModeReq = 0x010F, EqModeRet = 0x810F, EqPresetSet = 0x0406, EqPresetAck = 0x8406,
    CustomEqReq = 0x0122, CustomEqRet = 0x8122, CustomEqSet = 0x0418, CustomEqAck = 0x8418,
    BassLevelReq = 0x0124, BassLevelRet = 0x8124, BassLevelSet = 0x041B, BassLevelAck = 0x841B,
    VolumeEnhancerSet = 0x0407, VolumeEnhancerAck = 0x8407,
    ListeningTime = 0x050E,
}

public static class CommandCodes
{
    public const ushort ResponseBit = 0x8000;

    public static ushort ResponseFor(ushort request) => (ushort)(request | ResponseBit);

    /// <summary>Enum name for a code, or null when the code is unknown.</summary>
    public static string? NameOf(ushort code) => Enum.IsDefined(typeof(CommandCode), code) ? ((CommandCode)code).ToString() : null;
}
