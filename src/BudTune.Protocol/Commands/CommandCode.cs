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
}

public static class CommandCodes
{
    public const ushort ResponseBit = 0x8000;

    public static ushort ResponseFor(ushort request) => (ushort)(request | ResponseBit);

    /// <summary>Enum name for a code, or null when the code is unknown.</summary>
    public static string? NameOf(ushort code) => Enum.IsDefined(typeof(CommandCode), code) ? ((CommandCode)code).ToString() : null;
}
