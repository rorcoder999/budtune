# BudTune Phases 1–5 — App, Buds Control and Sound Engine Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The complete BudTune Windows tray app: live buds control, an Equalizer APO–based sound engine with every effect in the spec, profiles with per-app switching, ear calibration, and the codec / hands-free guard.

**Architecture:** `BudTune.Audio` (pure, net10.0) turns a `SoundProfile` into Equalizer APO config text and computes response curves. `BudTune.Audio.Windows` handles the Windows side: APO detection, endpoints, the hands-free guard, the surround relay and the calibration tone player. `BudTune.Protocol` (from Phase 0) gains feature encoders gated by captured vectors. `BudTune.App` is the WPF tray app that ties it together.

**Tech Stack:** .NET 10, WPF, xUnit, NAudio 2.x (MIT; WASAPI + endpoints), H.NotifyIcon.Wpf (MIT; tray), Equalizer APO 1.3+, Airwindows VST2 x64 plugins (MIT), AutoEq target curves (MIT).

**Spec:** `docs/superpowers/specs/2026-12-03-budtune-pc-design.md`. Depends on the Phase 0 plan (`2026-12-03-phase0-protocol-discovery.md`) being done first, including `docs/protocol.md`.

## Global Constraints

- Windows 11 x64, .NET 10 LTS, WPF, **framework-dependent** build. RAM target ~60–80 MB with the window open; the window is fully released on close.
- **Brick safety:** a command code may be in `SendPolicy`'s allow-list only if `docs/protocol-vectors/*.jsonl` has at least one `phone->buds` frame with that code (enforced by a test). Values must be inside the range `docs/protocol.md` records. Never open SPP `00001101` or `DF21FE2C-…`.
- **Hearing safety:** auto preamp is on by default, so total positive EQ gain never exceeds 0 dBFS. A limiter ends the chain whenever any boost is active. Calibration tones start at −60 dBFS and never exceed −20 dBFS. Correction boosts are capped at +6 dB by default.
- Equalizer APO: BudTune writes only `budtune.txt` (and files under `budtune\`) in APO's config folder, plus exactly one `Include: budtune.txt` line in `config.txt`. Never edit other user lines. All processing sits inside a `Device:` block matching the buds.
- Normal listening never goes through the surround relay. The relay runs only while surround is on.
- Nothing is installed silently (APO, virtual 7.1 device, .NET runtime): show what is needed and link the official download.
- VST plugins bundled: Airwindows only (MIT). HRIR sets with no redistribution licence are not bundled: the owner picks a folder.
- Settings live in `%APPDATA%\BudTune\` (`settings.json`, `profiles.json`, `calibration.json`).

## Review Focus

1. **The buds disconnect or reconnect mid-session** (put in the case, out of range, the phone takes over). Expected: the UI shows "disconnected" within 5 s, keeps sound-engine settings working, and reconnects on its own within 10 s of the buds returning. Test in Task 3 (`BudSession_Reconnects_AfterTransportDrops`).
2. **Equalizer APO not installed, or installed without the buds ticked in its Configurator.** Expected: a clear banner with the fix, not a silent no-op. Test in Task 6 (`ApoStatus_DeviceNotEnabled_IsReported`).
3. **The owner already has their own lines in APO's `config.txt`.** Expected: those lines are untouched after enabling and after disabling BudTune. Test in Task 5 (`IncludeLine_PreservesUserLines`).
4. **Extreme EQ (many bands at +20 dB).** Expected: auto preamp brings the peak to ≤ 0 dB. Test in Task 4 (`AutoPreamp_ExtremeBoosts_PeakAtOrBelowZero`).
5. **A corrupt or hand-edited `profiles.json`.** Expected: the app starts with built-in profiles, keeps the bad file as `profiles.json.bad`, and tells the owner. Test in Task 8 (`ProfileStore_CorruptFile_FallsBackAndKeepsBackup`).

---

## File Structure

```
src/BudTune.Protocol/Features/           (Phase 1, from protocol.md)
  NoiseControl.cs  Touch.cs  MiscToggles.cs  FindBuds.cs  OnboardEq.cs  EarbudsStatus.cs  Subscription.cs
src/BudTune.Protocol/Client/BudSession.cs   connect/reconnect loop + live BudState
src/BudTune.Protocol/State/BudState.cs
src/BudTune.Audio/                        net10.0, pure
  Model/FilterType.cs  Model/EqBand.cs  Model/SoundProfile.cs  Model/Effects.cs
  Dsp/Biquad.cs  Dsp/ResponseCurve.cs  Dsp/AutoPreamp.cs
  Correction/FrequencyResponse.cs  Correction/CorrectionBuilder.cs  Correction/StateOffsets.cs
  Apo/ApoConfigWriter.cs  Apo/ApoSections.cs  Apo/IncludeLine.cs
  Surround/HrirSet.cs
  Calibration/ThresholdCurve.cs
  Profiles/ProfileStore.cs  Profiles/BuiltInProfiles.cs  Profiles/AppRules.cs
src/BudTune.Audio.Windows/               net10.0-windows10.0.19041.0
  ApoInstallation.cs  BudsEndpoints.cs  HandsFreeGuard.cs  SurroundRelay.cs  TonePlayer.cs  CodecProbe.cs
src/BudTune.App/                         WPF, net10.0-windows10.0.19041.0
  App.xaml(.cs)  Tray/TrayController.cs  Tray/TrayIconRenderer.cs
  Views/MainWindow.xaml  Views/EqView.xaml  Views/BudsView.xaml  Views/SpatialView.xaml
  Views/EnhanceView.xaml  Views/ProfilesView.xaml  Views/SetupView.xaml  Views/CalibrationView.xaml
  ViewModels/*.cs  Services/EngineService.cs  Services/ForegroundWatcher.cs  Services/HotkeyService.cs
assets/
  measurements/realme-buds-air-5-ixbt.csv
  targets/*.csv                           from AutoEq (MIT), with LICENSE copied
  vst/airwindows/*.dll + LICENSE
  impulses/room-small.wav room-medium.wav room-large.wav   (generated by tools/ImpulseGen)
tools/ImpulseGen/Program.cs              synthetic room impulse generator (no licence issues)
tests/BudTune.Audio.Tests/  tests/BudTune.Protocol.Tests/ (extended)
```

---

### Task 1: Feature encoders gated by captured vectors (Phase 1)

**Files:**
- Create: `src/BudTune.Protocol/Features/*.cs` (list above)
- Modify: `src/BudTune.Protocol/Safety/SendPolicy.cs`
- Test: `tests/BudTune.Protocol.Tests/Features/*Tests.cs`, `Safety/SendPolicyVectorTests.cs`

**Interfaces:**
- Consumes: `FrameCodec`, `CommandCode`, `ProtocolException`, `SendPolicy` (Phase 0), `docs/protocol.md`
- Produces (encoders return `(ushort Code, byte[] Payload)`; decoders take the RET payload):
  - `enum NoiseMode { Off, Transparency, AncLow, AncNormal, AncHigh, AncAdaptive }`; `NoiseControl.Request() / Set(NoiseMode) / Parse(payload) -> NoiseMode?`
  - `enum TouchSide { Left, Right, Both }`, `enum TouchGesture { DoubleTap, TripleTap, Hold }`, `enum TouchAction { Off, PlayPause, VoiceAssistant, Previous, Next, NoiseControl, GameMode, VolumeUp, VolumeDown }`; `Touch.Request() / Set(side, gesture, action) / Parse(payload) -> IReadOnlyDictionary<(TouchSide, TouchGesture), TouchAction>`
  - `enum MiscToggle { GameMode, DualConnection, FindPhone, HiResCodec }` + any found in capture; `MiscToggles.Request(params MiscToggle[]) / Set(MiscToggle, bool) / Parse -> IReadOnlyDictionary<MiscToggle,bool>`
  - `FindBuds.Start() / Stop()`; `EarbudsStatus.Request() / Parse -> (InEar L, InEar R)`; `Subscription.Set(params byte[] types)`
  - `OnboardEq.Request() / SetPreset(int id) / SetCustom(IReadOnlyList<int> gains)` — encoding exactly as `docs/protocol.md` records it; if protocol.md says "not offered", omit these members
  - `SendPolicy.AllowedCodes : IReadOnlySet<ushort>` (now built from the confirmed rows of protocol.md, hard-coded as constants)

Reference encodings from Gadgetbridge (**candidates**: each becomes real only once a captured vector agrees):

| Feature | Code | Payload |
|---|---|---|
| Noise request | `0x010C` | `01 01` |
| Noise set | `0x0404` | `01 01 <v>`: Off `01`, Transparency `02`, ANC `08`; levels Low `04`, Normal `10`, High `08`, Dynamic `20` |
| Touch request | `0x0108` | `02 03 01` |
| Touch set | `0x0401` | `01 <side> <gesture u16 LE> <action>`: side L `01`, R `02`, Both `04`; gesture 2-tap `0x0201`, 3-tap `0x0301`, hold `0x0401`; action codes Off `00`, PlayPause `01`, Assistant (realme) `04`, Prev `05`, Next `06`, Noise `08`, VolUp `0B`, VolDown `0C`, Game `11` |
| Misc request | `0x010D` | `<n> <type…>` |
| Misc set | `0x0403` | `<type> <0/1>`: GameMode `06`, Multipoint `11`, FindPhone `26`, HiRes `18` |
| Find buds | `0x0400` | `01` start / `00` stop |
| Earbuds status | `0x0109` | (empty) |
| Subscribe | `0x0205` | `09 <types…>`: battery `01`, status `02`, noise `03`, game `05`, multipoint `06` |

- [ ] **Step 1: Write the failing tests.** For every feature row that protocol.md confirms: an `Encode_<Feature>_MatchesCapturedVector` test that loads the matching `phone->buds` vector and asserts `Set(...)` gives the same code and payload bytes. A `Parse_<Feature>_FromCapturedRet` test for its RET frame. Plus:

```csharp
[Fact] public void EveryAllowedCode_HasACapturedSentVector()   // brick rule: AllowedCodes ⊆ codes of phone->buds vectors
[Fact] public void OutOfRangeValue_ThrowsBeforeEncoding()       // e.g. a custom-EQ gain outside protocol.md's range → ArgumentOutOfRangeException
```

- [ ] **Step 2: Run** `dotnet test tests/BudTune.Protocol.Tests` → FAIL.
- [ ] **Step 3: Implement** the encoders and parsers, and widen `SendPolicy.AllowedCodes` to the confirmed codes only.
- [ ] **Step 4: Run** → PASS. **Commit** `feat(protocol): confirmed feature encoders`

---

### Task 2: Live bud state and reconnecting session

**Files:**
- Create: `src/BudTune.Protocol/State/BudState.cs`, `src/BudTune.Protocol/Client/BudSession.cs`
- Test: `tests/BudTune.Protocol.Tests/Client/BudSessionTests.cs` (uses `FakeTransport` from Phase 0)

**Interfaces:**
- Consumes: `BudClient`, `IBudTransport`, Task 1 features
- Produces:
  - `sealed record BudState(bool Connected, BatteryReport? Battery, NoiseMode? Noise, IReadOnlyDictionary<(TouchSide,TouchGesture),TouchAction>? Touch, IReadOnlyDictionary<MiscToggle,bool>? Toggles, int? EqPreset, (bool L, bool R)? InEar, string? Firmware, DateTimeOffset? LastBatteryAt)`
  - `sealed class BudSession : IAsyncDisposable { BudSession(Func<CancellationToken, Task<IBudTransport>> connect, TimeSpan pollInterval); BudState State { get; } event Action<BudState>? StateChanged; Task StartAsync(CancellationToken ct); Task<bool> SendAsync((ushort Code, byte[] Payload) cmd, CancellationToken ct); }`
  - On connect: battery, firmware, status, noise, touch, misc, EQ (each only if confirmed), then subscribe. Pushed frames (`SubscriptionRet 0x0204`, RETs) update `State`. After a successful `Set`, re-request that setting so the UI shows what the buds report, not what we assumed.
  - Reconnect: on transport failure set `Connected=false`, retry with backoff 1 s, 2 s, 5 s, then every 10 s. If `ChannelBusy` happens twice in a row, switch to on-demand mode (spec §8): connect, refresh, close, every `pollInterval` (default 5 min).

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public async Task Start_PopulatesStateFromReplies()
[Fact] public async Task PushedNoiseChange_UpdatesState_AndRaisesEvent()
[Fact] public async Task BudSession_Reconnects_AfterTransportDrops()      // fake drops → Connected false within 5 s; next connect → true
[Fact] public async Task ChannelBusyTwice_SwitchesToOnDemand()
[Fact] public async Task Set_ThenRequeries_StateReflectsBudsReply()
```

- [ ] **Step 2:** Run → FAIL. **Step 3:** Implement. **Step 4:** Run → PASS. **Step 5: Commit** `feat(protocol): live bud session`

---

### Task 3: Tray app shell with battery and buds controls (Phase 1 deliverable)

**Files:**
- Create: `src/BudTune.App/` (WPF project; packages `H.NotifyIcon.Wpf`, `CommunityToolkit.Mvvm`), `App.xaml(.cs)`, `Tray/TrayController.cs`, `Tray/TrayIconRenderer.cs`, `Views/MainWindow.xaml`, `Views/BudsView.xaml`, `ViewModels/BudsViewModel.cs`

**Interfaces:**
- Consumes: `BudSession`, `RfcommTransport.ConnectAsync`, Task 1 features
- Produces: `TrayController` (single instance via a named `Mutex` `Local\BudTune`; left-click toggles `MainWindow`; right-click menu: profiles, noise modes, Bypass, Open, Quit); `TrayIconRenderer.Render(BudState, string profileName) -> System.Drawing.Icon` (16×16: lowest bud % as a bar, grey when disconnected); `MainWindow` is created on open and fully released on close (`Close` → set to null, `GC.Collect` not required).

- [ ] **Step 1: Build the shell.** The tray icon appears; the window opens and closes; the second launch focuses the first.
- [ ] **Step 2: Buds panel**: battery L/R/case with charging marks; noise-mode segmented buttons; EQ preset list; per-gesture combo boxes (only the options protocol.md allows); toggles; Find buds (Left/Right/Stop); firmware version. Disabled controls with a tooltip "not supported by Buds Air 5" for anything protocol.md marks as not offered.
- [ ] **Step 3: Low-battery toast** once per discharge when any bud ≤ 15 %.
- [ ] **Step 4: Manual check with the real buds**: each control changes the buds (heard or felt), and tapping the buds to change noise mode updates the UI within 2 s. Taking the buds out of range shows "disconnected" ≤ 5 s; bringing them back reconnects ≤ 10 s. Record results in `docs/manual-checks.md`.
- [ ] **Step 5: Commit** `feat(app): tray app with live buds control`

---

### Task 4: Filters, response curve and auto preamp

**Files:**
- Create: `src/BudTune.Audio/Model/FilterType.cs`, `Model/EqBand.cs`, `Dsp/Biquad.cs`, `Dsp/ResponseCurve.cs`, `Dsp/AutoPreamp.cs`
- Test: `tests/BudTune.Audio.Tests/Dsp/*Tests.cs`

**Interfaces:**
- Produces:
  - `enum FilterType { Peak, LowShelf, HighShelf, LowPass, HighPass, Notch, AllPass }` with APO codes `PK, LSC, HSC, LPQ, HPQ, NO, AP`
  - `sealed record EqBand(FilterType Type, double FreqHz, double GainDb, double Q, bool Enabled = true)`
  - `static class Biquad { double MagnitudeDb(EqBand b, double freqHz, double sampleRate = 48000); }` (RBJ Audio EQ Cookbook formulas)
  - `static class ResponseCurve { static readonly double[] Frequencies; /* 240 log-spaced points, 20 Hz–20 kHz */ double[] Sum(IEnumerable<EqBand> bands, IReadOnlyList<(double Hz, double Db)>? graphic = null); }` (graphic points are linearly interpolated in log-frequency)
  - `static class AutoPreamp { double Compute(double[] summedDb); }` → `-max(0, max(summedDb))`

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void Peak_AtCenter_EqualsGain()            // Peak 1 kHz +6 dB Q1 → 6.0 ± 0.05 at 1 kHz
[Fact] public void Peak_FarAway_IsFlat()                 // same band at 20 Hz → |dB| < 0.1
[Fact] public void LowShelf_BelowCorner_ApproachesGain() // LSC 100 Hz +8 dB Q0.71 → 20 Hz within 0.5 of 8
[Fact] public void HighPass_HalfCorner_IsBelowMinus10()  // HPQ 200 Hz Q0.71 → 100 Hz < −10 dB
[Fact] public void AutoPreamp_ExtremeBoosts_PeakAtOrBelowZero() // 10 peaks +20 dB → Sum + preamp max ≤ 0.001
[Fact] public void AutoPreamp_AllCuts_IsZero()
```

- [ ] **Step 2:** Run → FAIL. **Step 3:** Implement. **Step 4:** Run → PASS. **Step 5: Commit** `feat(audio): biquad response and auto preamp`

---

### Task 5: Profile model and Equalizer APO config writer (core)

**Files:**
- Create: `src/BudTune.Audio/Model/SoundProfile.cs`, `Model/Effects.cs`, `Apo/ApoConfigWriter.cs`, `Apo/ApoSections.cs`, `Apo/IncludeLine.cs`
- Test: `tests/BudTune.Audio.Tests/Apo/ApoConfigWriterTests.cs` with golden files in `tests/BudTune.Audio.Tests/Apo/golden/*.txt`, `IncludeLineTests.cs`

**Interfaces:**
- Consumes: `EqBand`, `FilterType`, `ResponseCurve`, `AutoPreamp` (Task 4)
- Produces:
  - `sealed record SoundProfile(string Name, bool Bypass, IReadOnlyList<EqBand> Bands, bool AutoPreamp, double ManualPreampDb, double BalanceDb /* + = right louder */, CorrectionSettings Correction, BassSettings Bass, ClaritySettings Clarity, LoudnessSettings Loudness, DynamicsSettings Dynamics, CrossfeedSettings Crossfeed, WideningSettings Widening, SurroundSettings Surround, BudSettings? Buds /* noise, eqPreset, gameMode applied on switch */)`
  - `BudTune.Audio` references `BudTune.Protocol` (for `NoiseMode`); both are pure net10.0. `sealed record BudSettings(NoiseMode? Noise, int? EqPreset, bool? GameMode)` lives in `Effects.cs`.
  - The settings records live in `Effects.cs`. Each has `bool Enabled` plus: `CorrectionSettings(Enabled, string TargetId, double Strength /*0..1*/, double MaxBoostDb = 6)`; `BassSettings(ShelfEnabled, ShelfDb, ShelfHz = 105, PsychoEnabled, PsychoAmount /*0..1*/)`; `ClaritySettings(Enabled, Amount /*0..1*/)`; `LoudnessSettings(Enabled, ReferenceLevel = 75)`; `DynamicsSettings(CompressorEnabled, CompressorAmount /*0..1*/, LimiterEnabled = true)`; `CrossfeedSettings(Enabled, LevelDb = -6, CutoffHz = 700, DelayMs = 0.3)`; `WideningSettings(Enabled, Width /*0..2, 1 = unchanged*/, Room /*None|Small|Medium|Large*/, RoomMix /*0..1*/)`; `SurroundSettings(Enabled, string? HrirId)`
  - `sealed class ApoConfigWriter { ApoConfigWriter(string deviceMatch /* "realme Buds Air 5" */, string assetsDir); string Write(SoundProfile p, IReadOnlyList<(double Hz,double Db)>? correctionCurve); }`
  - `static class IncludeLine { string Ensure(string configTxt); string Remove(string configTxt); }` (line: `Include: budtune.txt`)

Section order inside the `Device:` block (each emitted only when enabled):
`Preamp` (auto or manual) → `Filter:` bands → `GraphicEQ:` correction → bass shelf `Filter: ON LSC Fc <Hz> Hz Gain <dB> dB Q 0.71` → loudness `LoudnessCorrection: State 1 ReferenceLevel <n> ReferenceOffset 0 Attenuation 1` → clarity/psycho-bass/compressor VSTs (Task 9) → widening (Task 10) → crossfeed (Task 10) → surround (Task 11, only on the virtual 7.1 device block) → balance `Channel: L` / `Preamp:` / `Channel: R` / `Preamp:` / `Channel: all` → limiter VST (Task 9) last. `Bypass` → the file has only the header comment and `Device:` line. Numbers use invariant culture with at most 2 decimals.

- [ ] **Step 1: Write the failing tests** (golden files are hand-written expected outputs)

```csharp
[Fact] public void Bypass_WritesNoProcessing()                     // golden/bypass.txt
[Fact] public void ThreeBands_AutoPreamp()                         // golden/three-bands.txt: "Preamp: -6 dB" for a +6 dB peak
[Fact] public void Balance_RightLouder_AttenuatesLeftOnly()        // BalanceDb +3 → "Channel: L\nPreamp: -3 dB"
[Fact] public void BassShelf_And_Loudness()                        // golden/bass-loudness.txt
[Fact] public void UsesInvariantCulture()                          // run under de-DE → "1.5" not "1,5"
[Fact] public void IncludeLine_AddsOnce()                          // Ensure twice → one line
[Fact] public void IncludeLine_PreservesUserLines()                // user lines byte-identical after Ensure then Remove
```

- [ ] **Step 2:** Run → FAIL. **Step 3:** Implement. **Step 4:** Run → PASS. **Step 5: Commit** `feat(audio): profile model and APO config writer`

---

### Task 6: APO installation, buds endpoints, engine service and EQ screen (Phase 2 deliverable)

**Files:**
- Create: `src/BudTune.Audio.Windows/ApoInstallation.cs`, `BudsEndpoints.cs`
- Create: `src/BudTune.App/Services/EngineService.cs`, `Views/EqView.xaml`, `ViewModels/EqViewModel.cs`, `Views/SetupView.xaml`
- Create: `src/BudTune.Audio.Windows/IRegistryReader.cs`
- Test: `tests/BudTune.Audio.Tests/Windows/ApoInstallationTests.cs` (registry read behind an `IRegistryReader` seam; from this task on, `BudTune.Audio.Tests` targets `net10.0-windows10.0.19041.0` and references `BudTune.Audio.Windows`)

**Interfaces:**
- Produces:
  - `interface IRegistryReader { object? GetValue(string keyPath, string name); IReadOnlyList<string> GetSubKeyNames(string keyPath); }` + `WindowsRegistryReader` (HKLM/HKCU paths written as `HKLM\...`); tests use a dictionary-backed fake.
  - `enum ApoState { NotInstalled, InstalledDeviceNotEnabled, Ready }`; `sealed class ApoInstallation { ApoInstallation(IRegistryReader reg); ApoState GetState(string endpointId); string ConfigDir { get; } }`. Reads `HKLM\SOFTWARE\EqualizerAPO` → `ConfigPath`; device-enabled check = APO is registered on that render endpoint (`HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\{id}\FxProperties` contains APO's CLSID, read from APO's own registry entries; the implementer confirms the exact key on this machine after installing APO and writes it in a code comment).
  - `sealed class BudsEndpoints { (string? StereoId, string? HandsFreeId) Find(); event Action? Changed; }` (NAudio `MMDeviceEnumerator`; friendly name contains `realme Buds Air 5`)
  - `sealed class EngineService { void Apply(SoundProfile p); void SetBypass(bool on); }` writes `budtune.txt` atomically (temp file + `File.Replace`) and debounces to ≤ 10 writes/s while sliders move. If the config folder isn't writable, run `BudTune.exe --grant-apo-config` elevated once (UAC). It grants the current user Modify on the config folder.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void ApoStatus_NotInstalled_WhenKeyMissing()
[Fact] public void ApoStatus_DeviceNotEnabled_IsReported()
[Fact] public void ApoStatus_Ready()
```

- [ ] **Step 2:** Run → FAIL. **Step 3:** Implement installation, endpoints and engine service; Run → PASS.
- [ ] **Step 4: Setup view**: shows the APO state with the fix ("Install Equalizer APO" opens the official download page; "Tick 'Headphones (realme Buds Air 5)' in the Configurator, then restart Windows"), the .NET runtime note, and the exclusive-mode note for Apple Music and other players. Shown automatically while `ApoState != Ready`.
- [ ] **Step 5: EQ view**: response graph (WPF `Polyline` over `ResponseCurve.Frequencies`, log x-axis 20 Hz–20 kHz, ±24 dB), with draggable band handles (drag = freq/gain, wheel = Q). Plus a band table (type, freq, gain, Q, on/off), add/remove band, a preamp readout, and a global Bypass toggle.
- [ ] **Step 6: Install Equalizer APO on this PC with the owner** (they run the installer and tick the buds), then the manual check: a +12 dB peak at 1 kHz is clearly audible; Bypass makes it disappear instantly; other outputs are unaffected. Record in `docs/manual-checks.md`.
- [ ] **Step 7: Commit** `feat: APO engine service, setup and EQ screen`

---

### Task 7: Buds Air 5 correction and state-aware offsets

**Files:**
- Create: `assets/measurements/realme-buds-air-5-ixbt.csv`, `assets/targets/*.csv` + `assets/targets/LICENSE`
- Create: `src/BudTune.Audio/Correction/FrequencyResponse.cs`, `CorrectionBuilder.cs`, `StateOffsets.cs`
- Test: `tests/BudTune.Audio.Tests/Correction/*Tests.cs`

**Interfaces:**
- Produces:
  - `sealed class FrequencyResponse { static FrequencyResponse LoadCsv(string path); /* header "frequency,raw" */ double At(double hz); /* log-interpolated */ }`
  - `static class CorrectionBuilder { IReadOnlyList<(double Hz,double Db)> Build(FrequencyResponse measured, FrequencyResponse target, double strength, double maxBoostDb = 6, double maxCutDb = 12); }`: diff = target − measured, normalised so the 1 kHz point is 0 dB, smoothed to 1/6 octave, clamped to [−maxCut, +maxBoost], scaled by strength, sampled at 64 log-spaced points.
  - `sealed class StateOffsets { IReadOnlyList<(double Hz,double Db)> For(int? eqPreset, NoiseMode? noise); void Set(int? eqPreset, NoiseMode? noise, IReadOnlyList<(double,double)> curve); }` (key `"{preset}|{noise}"`, missing key → flat). Persisted inside `calibration.json`.

- [ ] **Step 1: Digitise the iXBT graph.** Open <https://www.ixbt.com/ds/realme-buds-air-5-review.html>, find the frequency-response chart, and read ≥ 40 points from 20 Hz to 20 kHz (more where the curve bends) into the CSV, normalised so 1 kHz = 0 dB. First line: `# digitised from iXBT review graph; approximate`.
- [ ] **Step 2: Copy targets** from the AutoEq repository (MIT): a flat/neutral in-ear target and the Harman in-ear 2019 target, as `frequency,raw` CSVs, with AutoEq's LICENSE.
- [ ] **Step 3: Write the failing tests**

```csharp
[Fact] public void Build_IdenticalCurves_IsFlat()
[Fact] public void Build_ClampsBoostTo6dB()                 // measured −15 dB dip → +6
[Fact] public void Build_StrengthHalf_HalvesCurve()
[Fact] public void Build_NormalisedAt1kHz()
[Fact] public void StateOffsets_UnknownState_IsFlat()
```

- [ ] **Step 4:** Run → FAIL. **Step 5:** Implement; `EngineService` adds `StateOffsets.For(state.EqPreset, state.Noise)` to the correction curve and re-applies on `BudSession.StateChanged`. Run → PASS.
- [ ] **Step 6: UI:** a correction panel in `EqView`: on/off, target picker, strength slider, the label "Based on one review measurement", and a curve overlay on the graph.
- [ ] **Step 7: Commit** `feat(audio): Buds Air 5 correction and state-aware offsets`

---

### Task 8: Profiles, hotkeys and per-app switching (Phase 3 deliverable)

**Files:**
- Create: `src/BudTune.Audio/Profiles/ProfileStore.cs`, `BuiltInProfiles.cs`, `AppRules.cs`
- Create: `src/BudTune.App/Services/ForegroundWatcher.cs`, `HotkeyService.cs`, `Views/ProfilesView.xaml`, `ViewModels/ProfilesViewModel.cs`
- Test: `tests/BudTune.Audio.Tests/Profiles/*Tests.cs`

**Interfaces:**
- Produces:
  - `sealed class ProfileStore { ProfileStore(string dir); IReadOnlyList<SoundProfile> Load(out string? warning); void Save(IReadOnlyList<SoundProfile> profiles); void Export(SoundProfile p, string path); SoundProfile Import(string path); /* accepts our JSON or AutoEq "ParametricEQ.txt" (Preamp + Filter lines) */ }`
  - `BuiltInProfiles.All`: Music (correction on, gentle bass shelf +3 dB), Gaming (correction on, surround on if available, game mode on), Movies (loudness on, widening 1.3, room Medium), Calls (bypass EQ, applies to the hands-free endpoint)
  - `sealed record AppRule(string ProcessName, string ProfileName)`; `static class AppRules { string? Match(IReadOnlyList<AppRule> rules, string processName); /* case-insensitive, ".exe" optional */ }`
  - `ForegroundWatcher` (`SetWinEventHook(EVENT_SYSTEM_FOREGROUND)` → process name → `Changed` event). A manual switch pins the profile until the foreground app changes. `HotkeyService` (`RegisterHotKey`; default Ctrl+Alt+1..4 = profiles 1–4, Ctrl+Alt+B = bypass; rebindable).
  - Switching a profile applies its `BudSettings` through `BudSession` when connected.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void SaveLoad_RoundTrip()
[Fact] public void ProfileStore_CorruptFile_FallsBackAndKeepsBackup()   // built-ins returned, profiles.json.bad exists, warning set
[Fact] public void Import_AutoEqParametric()                            // "Preamp: -6.2 dB\nFilter 1: ON PK Fc 100 Hz Gain 4.0 dB Q 0.70" → 1 Peak band
[Fact] public void AppRules_MatchIgnoresCaseAndExe()
```

- [ ] **Step 2:** Run → FAIL. **Step 3:** Implement. **Step 4:** Run → PASS.
- [ ] **Step 5: Manual check**: switching to a game with a rule changes the profile within 1 s; hotkeys work while a game is focused. Record in `docs/manual-checks.md`.
- [ ] **Step 6: Commit** `feat: profiles, hotkeys, per-app switching`

---

### Task 9: Bass, clarity, compressor and limiter VSTs (Phase 5 part 1)

**Files:**
- Create: `assets/vst/airwindows/` (x64 VST2 DLLs + LICENSE), `src/BudTune.Audio/Apo/VstChain.cs`
- Modify: `src/BudTune.Audio/Apo/ApoConfigWriter.cs`
- Test: `tests/BudTune.Audio.Tests/Apo/VstChainTests.cs` + golden files

**Interfaces:**
- Produces: `static class VstChain { IEnumerable<string> Lines(BassSettings b, ClaritySettings c, DynamicsSettings d, string vstDir, bool anyBoost); }` emitting APO `VSTPlugin: Library "<path>" <param> <value> …` lines (exact syntax per APO's documentation).

Plugin choice (Airwindows, MIT): pick one plugin each for **psychoacoustic bass** (adds harmonics), **clarity/exciter**, **compressor** and **brickwall limiter**. Before choosing, load each candidate in APO's Configuration Editor on this PC, and write the chosen names, parameter names and the 0..1 mappings in a comment block at the top of `VstChain.cs`. Download from the official Airwindows release (Windows VST 64-bit bundle) and copy its licence.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void LimiterLast_WheneverAnyBoost()     // anyBoost true → last VST line is the limiter
[Fact] public void NoBoost_NoLimiterUnlessEnabled()
[Fact] public void PsychoBassAmount_MapsToParam()     // 0.5 → documented param value
[Fact] public void PathsAreQuotedAndAbsolute()
```

- [ ] **Step 2:** Run → FAIL. **Step 3:** Implement and wire into the writer's section order (Task 5). **Step 4:** Run → PASS.
- [ ] **Step 5: UI:** `EnhanceView`: bass (shelf dB + psycho amount), clarity amount, loudness on/off + reference, compressor/night mode amount, limiter on/off (forced on with a note while boosts are active).
- [ ] **Step 6: Check with earshot:** render pink noise through the chain with APO's `Benchmark.exe` (or play it and record via loopback). `earshot measure` → true peak ≤ −0.5 dBTP with the limiter and +12 dB bass; describe/compare shows more low-end with psycho bass on than off. Record in `docs/manual-checks.md`.
- [ ] **Step 7: Commit** `feat(audio): bass enhancement, clarity, dynamics`

---

### Task 10: Crossfeed and 3D widening (Phase 4 part 1)

**Files:**
- Create: `tools/ImpulseGen/Program.cs`, `assets/impulses/room-{small,medium,large}.wav`
- Modify: `src/BudTune.Audio/Apo/ApoSections.cs`
- Test: golden files `crossfeed.txt`, `widening.txt`, `widening-room.txt`; `ImpulseGenTests`

**Interfaces:**
- Produces:
  - `ApoSections.Crossfeed(CrossfeedSettings)` →
    ```
    Copy: XL=R XR=L
    Channel: XL XR
    Filter: ON LP Fc <CutoffHz> Hz
    Delay: <DelayMs> ms
    Channel: all
    Copy: L=L+<g>*XL R=R+<g>*XR
    ```
    where `g = 10^(LevelDb/20)`, followed by `Preamp: <-20*log10(1+g)> dB` to keep level.
  - `ApoSections.Widening(WideningSettings, string impulsesDir)` → `Copy: M=0.5*L+0.5*R S=0.5*L-0.5*R` then `Copy: L=M+<w>*S R=M-<w>*S`. If the room isn't None: `Copy: RL=L RR=R`, `Channel: RL RR`, `Convolution: <room>.wav`, `Channel: all`, then `Copy: L=<1-mix>*L+<mix>*RL R=<1-mix>*R+<mix>*RR`.
  - `ImpulseGen`: `impulsegen <out.wav> --rt60 <s> --predelay <ms> --seed <n>`: stereo 48 kHz 24-bit, exponentially decaying decorrelated noise with a 1/f tilt, normalised to −6 dBFS peak. Small: rt60 0.25 s / 5 ms; Medium: 0.5 s / 10 ms; Large: 1.0 s / 20 ms.

- [ ] **Step 1: Write the failing tests** (golden outputs, plus `ImpulseGen_DecaysByRt60`: the energy in the last 10 % is ≥ 50 dB below the first 10 % for rt60 0.5 s at length 1.5×rt60).
- [ ] **Step 2:** Run → FAIL. **Step 3:** Implement and generate the three impulses. **Step 4:** Run → PASS.
- [ ] **Step 5: UI:** `SpatialView`: crossfeed (on, level, cutoff), widening (width slider, room picker, mix).
- [ ] **Step 6: Commit** `feat(audio): crossfeed and 3D widening`

---

### Task 11: Virtual 7.1 surround with relay (Phase 4 part 2)

**Files:**
- Create: `src/BudTune.Audio/Surround/HrirSet.cs`, `src/BudTune.Audio.Windows/SurroundRelay.cs`
- Modify: `src/BudTune.Audio/Apo/ApoConfigWriter.cs` (second `Device:` block for the virtual 7.1 device)
- Test: `tests/BudTune.Audio.Tests/Surround/HrirSetTests.cs`, golden `surround.txt`

**Interfaces:**
- Produces:
  - `sealed class HrirSet { static HrirSet Import(string wavPath, string outDir); /* splits a HeSuVi-format 14-channel WAV into per-speaker per-ear mono WAVs, named "<speaker>-<ear>.wav" */ string Id { get; } }`. The channel order follows HeSuVi's documentation; write it as a constant with a link to the source. Folder: `%APPDATA%\BudTune\hrir\<id>\`.
  - `ApoSections.Surround(HrirSet set)`: for each input speaker `s` ∈ {L, R, C, SL, SR, RL, RR} → `Copy: s_l=s s_r=s`, `Channel: s_l`, `Convolution: <s>-left.wav`, `Channel: s_r`, `Convolution: <s>-right.wav`. Then `Channel: all` and `Copy: L=<sum of *_l> + 0.5*LFE R=<sum of *_r> + 0.5*LFE`, then `Preamp: -6 dB`.
  - `sealed class SurroundRelay : IDisposable { SurroundRelay(string virtualDeviceId, string budsDeviceId); void Start(); void Stop(); int LatencyMs { get; } }`: NAudio `WasapiLoopbackCapture` on the virtual device → `BufferedWaveProvider` → `WasapiOut(budsDevice, AudioClientShareMode.Shared, useEventSync: true, latency: 30)`. Takes only the first 2 channels (APO has already downmixed). Measures latency and shows it in the UI.
  - Surround on: check that a virtual 7.1 device exists (friendly name configured in settings). If none, the setup view links VB-Audio Virtual Cable and explains setting it to 7.1 in Sound settings and ticking it in APO's Configurator. Then set it as the default playback device (via the `IPolicyConfig` COM interface; restore the previous default on surround off), and start the relay. Surround off reverses all of it.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void Import_Splits14Channels_IntoNamedMonoFiles()   // synthetic 14-ch WAV with channel i = constant i → file for channel i holds value i
[Fact] public void Surround_SumsAllSpeakersPerEar()               // golden surround.txt
```

- [ ] **Step 2:** Run → FAIL. **Step 3:** Implement. **Step 4:** Run → PASS.
- [ ] **Step 5: Manual check with the owner** (needs the virtual device installed and an HRIR set chosen by the owner): a 7.1 channel-test video places each speaker distinctly; relay latency shown ≤ 60 ms; turning surround off restores the previous default device. Record in `docs/manual-checks.md`.
- [ ] **Step 6: Commit** `feat: virtual 7.1 surround with relay`

---

### Task 12: Ear calibration (Phase 5 part 2)

**Files:**
- Create: `src/BudTune.Audio/Calibration/ThresholdCurve.cs`, `src/BudTune.Audio.Windows/TonePlayer.cs`, `src/BudTune.App/Views/CalibrationView.xaml`, `ViewModels/CalibrationViewModel.cs`
- Test: `tests/BudTune.Audio.Tests/Calibration/ThresholdCurveTests.cs`

**Interfaces:**
- Produces:
  - `enum Ear { Left, Right }` (in `ThresholdCurve.cs`)
  - `static class ThresholdCurve { static readonly double[] TestFrequencies = { 125, 250, 500, 1000, 2000, 3000, 4000, 6000, 8000, 12000 }; IReadOnlyList<(double Hz,double Db)> Build(IReadOnlyDictionary<double,double> thresholdsDbfs, double maxBoostDb = 6); }`: offset = threshold − median(thresholds), clamped to ±maxBoost, smoothed with a 3-point moving average, applied **per ear** (one curve per channel).
  - `sealed class TonePlayer : IDisposable { Task<double?> FindThresholdAsync(double hz, Ear ear, Func<bool> heard, CancellationToken ct); }`: sine at `hz` to one ear only, starting at −60 dBFS, +2 dB every 500 ms, capped at −20 dBFS (returns `null` if never heard), 20 ms fades. Engine bypass is on for the duration and restored afterwards, even on cancel or exception.
  - The result is saved through `StateOffsets.Set(currentPreset, currentNoise, curve)` and applied per channel in the writer (`Channel: L` + `GraphicEQ:` …, `Channel: R` + `GraphicEQ:` …).

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void Build_EqualThresholds_IsFlat()
[Fact] public void Build_ClampsTo6dB()
[Fact] public void TonePlayer_NeverExceedsMinus20dBFS()      // ramp model test via an injected clock + sink
[Fact] public void TonePlayer_RestoresBypass_OnCancel()
```

- [ ] **Step 2:** Run → FAIL. **Step 3:** Implement and the guided UI ("Press Space the moment you hear the tone"), per ear. **Step 4:** Run → PASS.
- [ ] **Step 5: Commit** `feat: personal ear calibration`

---

### Task 13: Codec display, hands-free guard and Apple Music check (spec §6.8)

**Files:**
- Create: `src/BudTune.Audio.Windows/HandsFreeGuard.cs`, `CodecProbe.cs`
- Modify: `src/BudTune.App/Views/BudsView.xaml`, `Views/SetupView.xaml`
- Test: `tests/BudTune.Audio.Tests/Windows/HandsFreeGuardTests.cs` (registry seam)

**Interfaces:**
- Produces:
  - `sealed class HandsFreeGuard { HandsFreeGuard(IRegistryReader reg, BudsEndpoints eps); IReadOnlyList<string> AppsUsingMicrophone(); /* CapabilityAccessManager\ConsentStore\microphone\NonPackaged\* + packaged entries whose LastUsedTimeStop == 0 */ bool HandsFreeActive { get; } event Action<IReadOnlyList<string>>? HandsFreeStarted; Task SetMusicOnlyAsync(bool on); }`. `SetMusicOnlyAsync` toggles the buds' Hands-Free service (`0000111E`) with `BluetoothSetServiceState`. If that needs admin, it runs `BudTune.exe --hfp on|off` elevated. Reversible from the same toggle.
  - `sealed class CodecProbe { string Describe(); }` returns `"AAC"`/`"SBC"` only from a reliable Windows source found by the implementer (document it in a comment), otherwise `"unknown (AAC expected)"`. Never guess.
  - UI: the Buds view shows the codec line. A toast "Music switched to call quality because <app> is using the buds' microphone" offers [Music-only mode]. The Setup view has the exclusive-mode explanation (Apple Music and others).

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void AppsUsingMicrophone_ListsOnlyActive()       // two entries, one with LastUsedTimeStop 0 → that one
[Fact] public void AppsUsingMicrophone_HandlesMissingKeys()
```

- [ ] **Step 2:** Run → FAIL. **Step 3:** Implement. **Step 4:** Run → PASS.
- [ ] **Step 5: Manual check:** open the Windows Voice Recorder → the toast names it; music-only mode keeps stereo quality; turning it off restores calls. Record in `docs/manual-checks.md`.
- [ ] **Step 6: Commit** `feat: codec display and hands-free guard`

---

### Task 14: Packaging, start with Windows, README

**Files:**
- Create: `README.md`, `build.ps1`, `src/BudTune.App/Services/StartupRegistration.cs`

- [ ] **Step 1:** `StartupRegistration.Set(bool)` writes or removes `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\BudTune` (opt-in toggle in settings). On first run, check for the .NET 10 Desktop Runtime and link the official download if it's missing.
- [ ] **Step 2:** `build.ps1` → `dotnet publish src/BudTune.App -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist` and copy `assets/` next to the exe. Verify: `dist\BudTune.exe` ≤ 15 MB, and it starts and shows the tray icon.
- [ ] **Step 3:** `README.md`: what it does, setup (APO, optional virtual 7.1 device, HRIR folder), safety notes, hotkeys, where settings live.
- [ ] **Step 4:** Full `dotnet test` → all PASS. Measure RAM with the window open and closed, and record both in `docs/manual-checks.md` (target ~60–80 MB open).
- [ ] **Step 5: Commit** `chore: packaging, startup option, README`
