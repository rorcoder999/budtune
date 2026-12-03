namespace BudTune.Bluetooth;

public enum BudConnectionFailure { DeviceNotFound, ServiceNotFound, AccessDenied, ConnectTimeout, ChannelBusy }

public sealed class BudConnectionException(BudConnectionFailure reason, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public BudConnectionFailure Reason { get; } = reason;

    /// <summary>What the owner can do about it.</summary>
    public string Hint => Reason switch
    {
        BudConnectionFailure.DeviceNotFound => "pair the buds in Windows Settings > Bluetooth & devices",
        BudConnectionFailure.ServiceNotFound or BudConnectionFailure.ConnectTimeout =>
            "take the buds out of the case and put one in your ear",
        BudConnectionFailure.AccessDenied => "allow Bluetooth access for desktop apps in Windows privacy settings",
        BudConnectionFailure.ChannelBusy => "close realme Link on the phone and retry",
        _ => "",
    };
}
