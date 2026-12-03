namespace BudTune.Audio.Windows;

/// <summary>
/// Applies submitted values at most once per interval, always ending on the latest value (leading + trailing).
/// Used so dragging a slider does not rewrite Equalizer APO's config hundreds of times a second.
/// </summary>
public sealed class Throttle<T> : IDisposable
{
    private readonly Action<T> _apply;
    private readonly Action<Exception>? _onError;
    private readonly TimeSpan _interval;
    private readonly Timer _timer;
    private readonly object _lock = new();
    private DateTime _lastApply = DateTime.MinValue;
    private bool _hasPending;
    private bool _timerArmed;
    private T _pending = default!;

    public Throttle(Action<T> apply, TimeSpan interval, Action<Exception>? onError = null)
    {
        _apply = apply;
        _interval = interval;
        _onError = onError;
        _timer = new Timer(_ => Flush(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public void Submit(T value)
    {
        lock (_lock)
        {
            _pending = value;
            _hasPending = true;
            if (_timerArmed) return;
            var wait = _lastApply + _interval - DateTime.UtcNow;
            _timerArmed = true;
            _timer.Change(wait > TimeSpan.Zero ? wait : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        }
    }

    private void Flush()
    {
        T value;
        lock (_lock)
        {
            _timerArmed = false;
            if (!_hasPending) return;
            value = _pending;
            _hasPending = false;
            _lastApply = DateTime.UtcNow;
        }
        try { _apply(value); }
        catch (Exception e) { _onError?.Invoke(e); }
    }

    /// <summary>Stops the timer and applies any value still waiting, so the last change is never lost.</summary>
    public void Dispose()
    {
        _timer.Dispose();
        Flush();
    }
}
