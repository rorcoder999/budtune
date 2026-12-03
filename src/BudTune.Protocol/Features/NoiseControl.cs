namespace BudTune.Protocol.Features;

/// <summary>Noise-control modes. Encoders are added once the realme Link capture confirms them (plan 2, Task 1).</summary>
public enum NoiseMode { Off, Transparency, AncLow, AncNormal, AncHigh, AncAdaptive }
