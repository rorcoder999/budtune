using BudTune.Protocol.Features;

namespace BudTune.Audio.Model;

public sealed record CorrectionSettings(bool Enabled, string TargetId, double Strength, double MaxBoostDb = 6);

public sealed record BassSettings(bool ShelfEnabled, double ShelfDb, double ShelfHz = 105, bool PsychoEnabled = false, double PsychoAmount = 0);

public sealed record ClaritySettings(bool Enabled, double Amount);

public sealed record LoudnessSettings(bool Enabled, int ReferenceLevel = 75);

public sealed record DynamicsSettings(bool CompressorEnabled, double CompressorAmount, bool LimiterEnabled = true);

public sealed record CrossfeedSettings(bool Enabled, double LevelDb = -6, double CutoffHz = 700, double DelayMs = 0.3);

public enum RoomSize { None, Small, Medium, Large }

/// <summary>Width: 0 = mono, 1 = unchanged, 2 = twice as wide.</summary>
public sealed record WideningSettings(bool Enabled, double Width = 1, RoomSize Room = RoomSize.None, double RoomMix = 0);

public sealed record SurroundSettings(bool Enabled, string? HrirId);

/// <summary>Bud-side settings a profile applies when it is switched to (null = leave as is).</summary>
public sealed record BudSettings(NoiseMode? Noise, int? EqPreset, bool? GameMode);
