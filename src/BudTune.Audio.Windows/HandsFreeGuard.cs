namespace BudTune.Audio.Windows;

/// <summary>
/// Notices when the buds drop from stereo music to the hands-free (call) profile because an app opened their
/// microphone, names the app(s), and can turn the buds' Hands-Free service off on the PC ("music-only mode").
/// </summary>
public sealed class HandsFreeGuard : IDisposable
{
    private readonly IRegistryReader _reg;
    private readonly BudsEndpoints _eps;
    private readonly Func<bool, Task<int>> _setService;
    private readonly Timer _timer;
    private int _active; // 0/1, read and written on the timer thread

    /// <summary>Raised (on a worker thread) when the buds' microphone starts being used, with the apps using a microphone.</summary>
    public event Action<IReadOnlyList<string>>? HandsFreeStarted;

    /// <summary>Raised (on a worker thread) whenever <see cref="HandsFreeActive"/> changes.</summary>
    public event Action? ActiveChanged;

    /// <param name="setService">
    /// Turns the Hands-Free service on (true) or off; returns the Win32 result. Default: in this process.
    /// </param>
    public HandsFreeGuard(IRegistryReader reg, BudsEndpoints eps, Func<bool, Task<int>>? setService = null,
        TimeSpan? poll = null)
    {
        _reg = reg;
        _eps = eps;
        _setService = setService ?? (on => Task.Run(() => BluetoothServices.SetEnabled(BudsEndpoints.NameMatch, BluetoothServices.HandsFree, on)));
        var period = poll ?? TimeSpan.FromSeconds(2);
        _timer = new Timer(_ => Check(), null, period, period);
    }

    /// <summary>Apps using a microphone right now (any microphone; see <see cref="MicrophoneUse"/>).</summary>
    public IReadOnlyList<string> AppsUsingMicrophone() => MicrophoneUse.ActiveApps(_reg);

    public bool HandsFreeActive => Volatile.Read(ref _active) == 1;

    /// <summary>Whether the buds' Hands-Free service is off on this PC (null: buds not paired).</summary>
    public static bool? MusicOnly => BluetoothServices.IsEnabled(BudsEndpoints.NameMatch, BluetoothServices.HandsFree) is { } on ? !on : null;

    /// <summary>
    /// Music-only mode on = the buds' Hands-Free service disabled on the PC (stereo stays, calls use another mic);
    /// off = enabled again. Returns the Win32 result: 0 done, <see cref="BluetoothServices.ErrorAccessDenied"/> when
    /// it needs admin (the app then re-runs it elevated), 2 when the buds are not paired.
    /// </summary>
    public Task<int> SetMusicOnlyAsync(bool on) => _setService(!on);

    private void Check()
    {
        bool now;
        try { now = _eps.MicrophoneInUse(); }
        catch (Exception) { return; } // a COM hiccup is not worth crashing the timer thread for
        var was = Interlocked.Exchange(ref _active, now ? 1 : 0) == 1;
        if (now == was) return;
        ActiveChanged?.Invoke();
        if (now) HandsFreeStarted?.Invoke(AppsUsingMicrophone());
    }

    public void Dispose() => _timer.Dispose();
}
