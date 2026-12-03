// impulsegen <out.wav> --rt60 <s> --predelay <ms> --seed <n>
// Writes a stereo 48 kHz 24-bit room impulse for BudTune's widening "room" (see BudTune.Audio.Dsp.ImpulseGen).
using System.Globalization;
using BudTune.Audio.Dsp;

if (args.Length < 1 || args[0].StartsWith("--"))
{
    Console.Error.WriteLine("usage: impulsegen <out.wav> --rt60 <s> --predelay <ms> --seed <n>");
    return 2;
}

double Arg(string name, double fallback)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? double.Parse(args[i + 1], CultureInfo.InvariantCulture) : fallback;
}

var rt60 = Arg("--rt60", 0.5);
var predelay = Arg("--predelay", 10);
var seed = (int)Arg("--seed", 1);
ImpulseGen.WriteWav(args[0], ImpulseGen.Generate(rt60, predelay, seed));
Console.WriteLine($"{args[0]}: rt60 {rt60} s, predelay {predelay} ms, seed {seed}");
return 0;
