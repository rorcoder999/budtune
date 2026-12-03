namespace BudTune.Audio.Model;

public sealed record EqBand(FilterType Type, double FreqHz, double GainDb, double Q, bool Enabled = true);
