namespace BudTune.Audio.Surround;

/// <summary>
/// Putting the default playback device back when surround stops. The device saved at start (usually the buds) can
/// be gone at that moment (buds in the case); then the PC must not stay on the silent virtual cable, and the saved
/// id must survive so the next stop or start can still restore it.
/// </summary>
public static class SurroundRestore
{
    /// <param name="KeepRestoreId">Keep the saved device id (it could not be restored yet).</param>
    /// <param name="Fallback">The output switched to in the meantime, if any.</param>
    public sealed record Result(bool KeepRestoreId, string? Fallback);

    /// <param name="restoreId">The device saved when surround started (null = nothing to do).</param>
    /// <param name="current">The current default device.</param>
    /// <param name="virtualId">The virtual 7.1 device (null if it no longer exists).</param>
    /// <param name="fallback">An output this logic switched to earlier because the saved one was gone.</param>
    /// <param name="set">Makes a device the default; returns whether it now is.</param>
    /// <param name="pickFallback">Another active, real output, or null.</param>
    public static Result Run(string? restoreId, string? current, string? virtualId, string? fallback,
        Func<string, bool> set, Func<string?> pickFallback)
    {
        if (restoreId is null) return new Result(false, null);
        // Only take over while the default is still ours (the virtual device or our stand-in): a device the owner
        // picked meanwhile stays, and the saved id is no longer needed.
        var ours = virtualId is null || current is null || current == virtualId || (fallback is not null && current == fallback);
        if (!ours) return new Result(false, null);
        if (set(restoreId)) return new Result(false, null);
        if (current == fallback && fallback is not null) return new Result(true, fallback); // already on the stand-in
        return pickFallback() is { } other && set(other) ? new Result(true, other) : new Result(true, null);
    }
}
