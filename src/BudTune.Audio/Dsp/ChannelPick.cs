namespace BudTune.Audio.Dsp;

public static class ChannelPick
{
    /// <summary>
    /// Copies channels 1–2 of interleaved 32-bit float frames into <paramref name="dst"/> (stereo). Returns the bytes
    /// written; a trailing partial frame is ignored. <paramref name="dst"/> needs 8 bytes per whole source frame.
    /// </summary>
    public static int FirstTwoFloat(ReadOnlySpan<byte> src, int channels, Span<byte> dst)
    {
        var frameBytes = channels * 4;
        var frames = src.Length / frameBytes;
        for (var f = 0; f < frames; f++) src.Slice(f * frameBytes, 8).CopyTo(dst.Slice(f * 8, 8));
        return frames * 8;
    }
}
