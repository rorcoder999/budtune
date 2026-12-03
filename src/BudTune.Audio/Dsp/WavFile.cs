using System.Text;

namespace BudTune.Audio.Dsp;

/// <summary>Minimal WAV I/O: reads PCM 16/24/32-bit and IEEE float 32 (plain or WAVE_FORMAT_EXTENSIBLE); writes float 32.</summary>
public sealed record WavFile(int SampleRate, float[][] Channels)
{
    private const short Pcm = 1, Float = 3, Extensible = unchecked((short)0xFFFE);

    public static WavFile Read(string path)
    {
        using var r = new BinaryReader(File.OpenRead(path));
        if (r.BaseStream.Length < 12 || Tag(r) != "RIFF") throw new FormatException("Not a WAV file.");
        r.ReadInt32();
        if (Tag(r) != "WAVE") throw new FormatException("Not a WAV file.");

        short format = 0, channels = 0, bits = 0;
        var rate = 0;
        while (r.BaseStream.Position + 8 <= r.BaseStream.Length)
        {
            var id = Tag(r);
            var size = r.ReadInt32();
            var next = r.BaseStream.Position + size + (size & 1);
            if (id == "fmt ")
            {
                format = r.ReadInt16(); channels = r.ReadInt16(); rate = r.ReadInt32();
                r.ReadInt32(); r.ReadInt16(); bits = r.ReadInt16();
                if (format == Extensible && size >= 40)
                {
                    r.ReadInt16(); r.ReadInt16(); r.ReadInt32();
                    format = r.ReadInt16(); // first two bytes of the sub-format GUID = the plain format code
                }
            }
            else if (id == "data")
            {
                if (channels <= 0) throw new FormatException("WAV data before format.");
                var bytesPer = bits / 8;
                if (!(format == Pcm && bits is 16 or 24 or 32) && !(format == Float && bits == 32))
                    throw new FormatException($"Unsupported WAV format (code {format}, {bits}-bit).");
                var frames = size / (bytesPer * channels);
                var data = new float[channels][];
                for (var c = 0; c < channels; c++) data[c] = new float[frames];
                for (var i = 0; i < frames; i++)
                    for (var c = 0; c < channels; c++)
                        data[c][i] = format == Float ? r.ReadSingle() : bits switch
                        {
                            16 => r.ReadInt16() / 32768f,
                            24 => Int24(r) / 8388608f,
                            _ => r.ReadInt32() / 2147483648f,
                        };
                return new WavFile(rate, data);
            }
            r.BaseStream.Position = next;
        }
        throw new FormatException("WAV file has no audio data.");
    }

    /// <summary>IEEE float 32-bit WAV, one array per channel (all the same length).</summary>
    public static void WriteFloat(string path, int sampleRate, float[][] channels)
    {
        int ch = channels.Length, n = channels[0].Length, block = ch * 4, data = n * block;
        using var w = new BinaryWriter(File.Create(path));
        w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + data); w.Write(Encoding.ASCII.GetBytes("WAVE"));
        w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write(Float); w.Write((short)ch);
        w.Write(sampleRate); w.Write(sampleRate * block); w.Write((short)block); w.Write((short)32);
        w.Write(Encoding.ASCII.GetBytes("data")); w.Write(data);
        for (var i = 0; i < n; i++)
            for (var c = 0; c < ch; c++) w.Write(channels[c][i]);
    }

    private static string Tag(BinaryReader r) => Encoding.ASCII.GetString(r.ReadBytes(4));

    private static int Int24(BinaryReader r)
    {
        var b = r.ReadBytes(3);
        return (b[0] | b[1] << 8 | (sbyte)b[2] << 16);
    }
}
