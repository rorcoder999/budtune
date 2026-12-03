# BudTune for Windows â€” design

Date: 2026-12-03
Status: awaiting owner approval
Working name: **BudTune** (my call; easy to rename)

## 1. Intent and why

The owner has **realme Buds Air 5** earbuds and wants an app that tunes and
controls them better than realme Link does, with as many features and as much
customisation as the hardware and the OS allow. realme Link exists only on
phones; on a PC there is nothing at all today.

The end goal is two apps, **Windows and Android**. This document covers the
**Windows app only**, which is built first. The Android app comes later and
reuses the protocol knowledge produced here (Â§6.1), so that knowledge must be
written down as a platform-neutral spec, not just buried in C# code.

The owner's existing device apps set the expectations: BasiliskModes replaced
Razer Synapse with a ~1 MB tray app, and they prefer small native apps per
platform over one heavy cross-platform app.

## 2. Goals, non-goals, anti-goals

**Goals**

1. Control everything about the buds that realme Link controls: battery,
   noise-control modes, onboard EQ presets (and custom EQ if the firmware has
   one), touch gestures, game mode, dual-device connection, in-ear detection,
   find-my-buds, firmware version.
2. A PC-side sound engine that goes well beyond realme Link: an unlimited
   parametric EQ, correction based on the buds' own tuning, virtual surround
   and 3D audio, bass enhancement, clarity, loudness, dynamics, crossfeed.
3. Profiles that bundle sound-engine settings *and* bud settings, switched
   by hotkey, from the tray, or automatically by the app in the foreground.
4. A light tray app that stays out of the way until opened.

**Non-goals (for this version)**

- The Android app (next project).
- Supporting other earbuds. The code should not make other OPPO/realme/OnePlus
  buds impossible, but nothing is built or tested for them.
- Firmware updates.
- Processing audio for other output devices (speakers, other headphones).

**Anti-goals (failure even if it "works")**

- **Anything that can brick or damage the buds.** No firmware writes, no
  writes to the second serial channel (COM10 / `DF21FE2C-â€¦` service), and no
  command sent to the buds that was not observed being sent by realme Link or
  documented by Gadgetbridge.
- **Hearing damage.** No feature may produce large boosts silently: total
  positive gain is offset by preamp/limiter, and calibration tones start quiet.
- Added audible latency for normal (non-surround) listening.
- A bloated, always-busy background app.

## 3. What is known today (recon)

**The buds on this PC.** Paired over Bluetooth Classic (address
`00:11:22:33:44:55`). Windows exposes these services:

| Service UUID | Windows name | Meaning |
|---|---|---|
| `0000110B` / `110C` / `110E` | A2DP / AVRCP | Music + media keys |
| `0000111E` | Hands-Free | Calls (mono, low quality while active) |
| `00001101` | Standard Serial (COM10) | SPP. Unknown use; treat as off-limits |
| `DF21FE2C-2515-4FDB-8886-F12C4D67927C` | Bluetooth Peripheral Device | Vendor channel, likely chipset debug/firmware. Off-limits |
| `0000079A-D102-11E1-9B23-00025B00A5A5` | `oppointeraction` | **OPPO/realme/OnePlus control protocol. This is what we use.** |

Audio endpoints: `Headphones (realme Buds Air 5)` (stereo A2DP) plus the
Hands-Free endpoint used during calls.

**The protocol.** realme shares the OPPO/OnePlus control protocol on the
`079A` service. Gadgetbridge (open-source, Android) supports the
**Buds Air 5 Pro**, T110 and T300 with it, but not the non-Pro Air 5. A public
write-up of the OnePlus Buds protocol describes packet framing (length-prefixed,
no CRC). Commands specific to the Air 5 will need confirming.

Sources: <https://gadgetbridge.org/gadgets/headphones/realme/>,
<https://gadgetbridge.org/gadgets/headphones/oppo/>,
<https://aasheesh.vercel.app/blog/oneplus-buds>

**Measurements.** No AutoEq or squig.link measurement of the Buds Air 5
exists. The iXBT review has a measured frequency response graph:
<https://www.ixbt.com/ds/realme-buds-air-5-review.html>.

**This machine.** Windows 11. Equalizer APO is **not installed**. .NET Desktop
Runtime 6.0 and 8.0 are installed (both out of support by now) and **no .NET
SDK** is installed; building needs the .NET 10 (LTS) SDK, and running needs
the .NET 10 Desktop Runtime. The owner has
an Android phone that this environment can reach over ADB (the `phone` tools),
which makes capturing realme Link's traffic possible.

## 4. Approaches considered

**Overall shape (owner chose 1, PC first):**

1. **Native app per platform with a shared protocol spec** â€” Windows in C#,
   Android in Kotlin, both implementing one written protocol spec with shared
   test packets. Best Bluetooth and audio access on each platform; matches
   how the owner builds. Cost: protocol code written twice. **Chosen.**
2. One Flutter app for both â€” single UI, but Bluetooth RFCOMM and system-wide
   audio still need native code per platform, Flutter's Windows Bluetooth
   support is weak, and the Windows app ends up heavy. Rejected.
3. Web app â€” browsers cannot open Bluetooth Classic RFCOMM channels. Ruled out.

**PC audio engine (my call, owner agreed):**

1. **Equalizer APO as the engine, BudTune as its UI.** APO runs inside the
   Windows audio pipeline: no added latency, no fake device, open source,
   supports filters, graphic EQ, convolution, channel routing, delays,
   loudness correction and VST plugins. **Chosen.**
2. Virtual audio device + our own DSP loop â€” adds latency, more to maintain.
3. Our own APO (audio processing object) â€” a signed system component, lots of
   work for no audible gain over (1).

## 5. Architecture

```
â”Œâ”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€ BudTune.exe (tray app, WPF, .NET LTS) â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”
â”‚  UI: tray icon + main window (EQ graph, bud controls, profiles)     â”‚
â”‚        â”‚                    â”‚                        â”‚              â”‚
â”‚  Profiles & automation   Sound engine            Buds control       â”‚
â”‚  (hotkeys, per-app)      (APO config writer)     (state + commands) â”‚
â”‚        â”‚                    â”‚                        â”‚              â”‚
â”‚        â”‚                    â–¼                        â–¼              â”‚
â”‚        â”‚           Equalizer APO config      BudTune.Protocol       â”‚
â”‚        â”‚           (budtune.txt, HRIRs)      (pure encode/decode)   â”‚
â”‚        â”‚                                             â”‚              â”‚
â”‚        â”‚                                     RFCOMM transport       â”‚
â”‚        â”‚                                     (WinRT, service 079A)  â”‚
â””â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”˜
```

Projects (my call):

- `BudTune.Protocol` â€” pure C#, no I/O. Packet framing, command and response
  types, parsing. Fully unit-tested against captured packets.
- `BudTune.Bluetooth` â€” opens the RFCOMM channel to the `079A` service with
  `Windows.Devices.Bluetooth.Rfcomm`, reconnects when the buds return, and
  surfaces connect/disconnect events.
- `BudTune.Audio` â€” turns the active profile into Equalizer APO config text,
  manages HRIR/impulse files, detects the buds' endpoints.
- `BudTune.App` â€” WPF tray app, UI, profiles, hotkeys, foreground-app watcher.

## 6. Components

### 6.1 Protocol discovery (Phase 0, before any UI)

1. Start from Gadgetbridge's OPPO headphones implementation (framing,
   battery, the commands it knows).
2. On the PC, open the `079A` channel and send **only read-style queries**
   Gadgetbridge already uses (battery, firmware version) to confirm framing
   with the Air 5.
3. Capture realme Link's traffic on the phone: enable the Bluetooth HCI snoop
   log, perform each action in realme Link once (each noise mode, each EQ
   preset, custom EQ edits, each gesture remap, each toggle, find-my-buds),
   pull the log over ADB, decode the RFCOMM payloads.
4. Write `docs/protocol.md`: framing, every command and response with byte
   layout, observed value ranges, and the capture each came from. Store the
   raw packets as test vectors in `docs/protocol-vectors/` (shared with the
   future Android app).

Rule: a command enters `BudTune.Protocol` only once it has been seen in a
capture or in Gadgetbridge. This is the brick-safety rule from Â§2.

*My call â€” what "seen" means:* the **command structure** must be confirmed
on the Air 5 itself (a Gadgetbridge command written for the Air 5 Pro / T110 /
T300 counts only after the Air 5 answers it correctly). Once confirmed, a
command may carry **any value inside the range realme Link itself offers**
(for example the custom-EQ gain limits of realme Link's sliders, or any
action from realme Link's gesture menu), because realme Link sends those
values too. Each parameter carries its observed range in `docs/protocol.md`,
and `BudTune.Protocol` refuses out-of-range values before anything is sent.

*My call â€” use and licence:* this is for the owner's own use. Gadgetbridge
(AGPL-3.0) is read as a reference, and our code is written from our own
`docs/protocol.md`, not ported line by line. That keeps a public release
possible later without an AGPL obligation.

*My call â€” if Phase 0 fails* (framing differs, control turns out to be BLE
only, or too little can be confirmed): the project continues as a
sound-engine app. The sound engine never depends on the protocol; features
that read bud state (Â§6.4 state-aware correction) fall back to the owner
picking the current preset/noise mode by hand.

### 6.2 Buds control

Exactly the features the firmware turns out to support (Phase 0 decides);
the target list:

- Battery: left, right, case; shown in the tray icon; low-battery toast.
- Noise control: off, transparency, ANC strengths / adaptive if present.
- Onboard EQ presets; onboard custom EQ if present.
- Touch gesture remapping per bud and per gesture.
- Toggles: game mode (low latency), dual-device connection, in-ear detection.
- Find my buds (beep), firmware version.

The app reads state on connect and listens for changes the buds push (for
example noise mode changed by a tap), so the UI never shows stale state.

### 6.3 Sound engine (Equalizer APO)

BudTune writes its own file (for example `config\budtune.txt`) and adds a
single `Include: budtune.txt` line to APO's `config.txt`, leaving any
existing user config alone. All processing is wrapped in a `Device:` condition
matching the buds' endpoints, so other outputs are untouched. APO reloads
config changes on its own; edits feel live.

Features and how they map:

| Feature | APO mechanism |
|---|---|
| Parametric EQ, unlimited bands (peak, low/high shelf, low/high pass, notch, all-pass) | `Filter:` lines |
| Preamp and clipping protection (auto preamp = -max positive gain) | `Preamp:` |
| Buds Air 5 correction toward a target (neutral/Harman-style, switchable) | `GraphicEQ:` from curve |
| Loudness mode (full bass/treble at low volume) | `LoudnessCorrection:` |
| Bass boost â€” shelf | `Filter: LS` |
| Bass boost â€” psychoacoustic (added harmonics) | VST plugin |
| Clarity / vocal enhancer | EQ shapes + optional exciter VST |
| Compressor / night mode, limiter | VST plugins |
| Crossfeed | `Copy:` + low-pass `Filter:` + `Delay:` |
| Stereo 3D / soundstage widening, room size | `Copy:` mid/side + `Convolution:` with a room impulse |
| L/R balance | `Preamp:` per channel |
| Virtual 7.1 surround | `Convolution:` with HRIR sets (HeSuVi-style) |

**Virtual 7.1 surround** needs a 7.1 *source*: Bluetooth earbuds are a stereo
endpoint, so games will not output 7.1 to them. Surround mode therefore uses a
free virtual 7.1 audio device (set as the game's/Windows' output). APO on that
device convolves the 7.1 channels down to binaural stereo, and the result
goes to the buds. This route adds some latency; it is used only while
surround mode is on, and the UI says so.

*My call â€” the relay:* APO cannot send one device's audio to another, so
BudTune runs a small WASAPI relay (capture the virtual device, render to the
buds, small event-driven buffer) **only while surround is on**. This is not
the "own DSP loop" rejected in Â§4: no DSP happens in it (APO still does the
processing), and normal listening never uses it. Chosen over Windows "Listen
to this device" (no reliable public API to configure it, latency not
controllable) and Voicemeeter (another app to install and configure).

*My call â€” HRIR sets:* HRIR sets whose licence forbids redistribution are not
bundled; the app downloads them or loads them from a folder the owner picks. Several HRIR profiles ship so the
owner can pick the one that places sound best for their ears. Non-surround
listening never goes through this route.

**VST plugins**: only plugins whose licence allows redistribution are
bundled; where none fits, a small plugin is written. Builder's call which.

### 6.4 Tuning based on the buds themselves

- **Base correction curve:** digitise the iXBT measurement of the Buds Air 5
  into a frequency-response file, compute a correction toward the chosen
  target, cap boosts (default max +6 dB), smooth it. The UI labels it as
  "from one review measurement" with a strength slider (0â€“100 %).
- **State-aware correction:** the correction is keyed by the buds' current
  onboard EQ preset and noise mode (read live over the protocol). Each state
  has an offset curve. Defaults are flat except where the onboard preset's
  shape is known; the owner can adjust them, and the ear calibration
  can fill them per state.
- **Personal ear calibration:** a guided tone test (per ear, ~10 frequencies,
  quiet start, sound engine bypassed during the test) that yields a gentle
  personal curve, capped and smoothed, stored per buds-state.

### 6.5 Profiles and automation

- A profile = sound-engine settings + bud settings (noise mode, onboard EQ,
  game mode). Built-ins: Music, Gaming, Movies, Calls; owner can add any.
- Switch via tray menu, global hotkeys, or automatically from the foreground
  app's process name (rules list, with a default profile).
- The Calls profile applies to the Hands-Free endpoint when a call is active.
- Import/export profiles as files; import AutoEq/APO-style EQ text.

### 6.6 UI

- Tray icon shows battery and active profile; left-click opens the window,
  right-click gives the quick menu (profiles, noise mode, bypass, quit).
- Main window: live frequency-response graph with draggable EQ points, panels
  for buds control, spatial, bass and enhancement, dynamics, profiles, settings.
- A global **bypass** to A/B the whole engine instantly.
- Starts with Windows (opt-in), single instance.

### 6.7 First run

Detect Equalizer APO. If it is missing, explain and offer to download the
official installer; the owner runs it and ticks the buds in APO's
Configurator (APO requires that step). If surround is enabled and no virtual
7.1 device exists, same flow for that. Nothing is installed silently.

### 6.8 Bluetooth codec and source quality

Owner request: "more codecs" for better quality; they listen with **Apple Music**.

**The limit.** A Bluetooth codec has to exist in the buds' firmware *and* the
PC's Bluetooth stack. The Buds Air 5 (non-Pro) decode **SBC and AAC only**
(Gizmochina; LDAC is a Buds Air 5 Pro feature). No app can add LDAC/aptX to
them, and firmware modification is ruled out by the brick-safety anti-goal.
Windows 11 supports AAC natively, so **AAC is the best codec available**
for this pair.

What BudTune does instead:

- **Make sure AAC is in use**, and show the active codec (and sample rate /
  bitrate where Windows exposes them) in the UI. If Windows offers no reliable
  way to read the codec, show "unknown" rather than guess (builder to find
  the source, e.g. Bluetooth ETW traces).
- **Stop silent quality drops to hands-free.** When an app opens the buds'
  microphone, Windows switches them to the Hands-Free profile (mono, narrow
  band). BudTune detects this, tells the owner which app caused it, and offers
  a "music-only" option that disables the buds' Hands-Free service while
  enabled (reversible from the app).
- **No damage before the encoder.** The chain runs in 32-bit float inside APO,
  with auto preamp and a final limiter so nothing clips before AAC encoding;
  endpoint format set to the highest the AAC link accepts (44.1/48 kHz).
- **Apple Music.** On Windows Apple Music plays AAC 256 kbps or lossless (ALAC),
  which Windows re-encodes to AAC for the buds. AACâ†’AAC is the cleanest path
  available. If Apple Music (or any player) offers an *exclusive mode*
  output setting it must stay off, because exclusive mode bypasses Equalizer
  APO and every BudTune effect. The first-run screen checks this and explains it.
- On Android (later project; the owner's phone is a **Samsung Galaxy S24**),
  codec selection is exposed by the OS, so the Android app can force AAC and
  show codec details directly. The S24 itself supports LDAC and Samsung's own
  high-quality codecs, but those need the earbuds to support them too
  (Samsung's work only with Galaxy Buds). With the Buds Air 5 the ceiling is AAC
  on the S24 as well.

Source: <https://www.gizmochina.com/?p=560562>

## 7. Phases

0. Protocol discovery and `docs/protocol.md` (Â§6.1).
1. Tray app + connection + battery + noise modes + onboard EQ presets.
2. Sound engine core: APO integration, parametric EQ, preamp, graph, bypass,
   Buds Air 5 correction, codec display and hands-free guard (Â§6.8).
3. Remaining bud controls (gestures, toggles, find-my-buds), profiles,
   hotkeys, per-app switching.
4. Spatial: crossfeed, 3D widening, virtual 7.1.
5. Bass enhancement, clarity, loudness, dynamics, ear calibration,
   state-aware correction.

Each phase ends usable on its own.

## 8. Constraints

- Windows 11, x64. .NET current LTS, WPF. **Framework-dependent build**
  (owner's decision): the exe stays a few MB and relies on the Microsoft .NET
  Desktop Runtime being installed once; first run checks for it and links
  the official download if missing. Expected RAM ~60â€“80 MB with the window
  open; the window is fully released when closed so the tray-only footprint
  stays lower. Considered and rejected: self-contained (~100 MB exe, same
  RAM) and native C/Win32 (~1â€“2 MB, but the graph and every panel hand-drawn,
  much slower to build).
- Must coexist with Equalizer APO configs the owner may add later.
- The buds can be connected to the phone at the same time (dual connection);
  the app must tolerate the control channel being busy or refused.
  *My call:* with multipoint, the phone and the PC each have their own link
  to the buds, so each should get its own control channel. BudTune keeps its
  channel open for live state and battery. If Phase 0 shows the buds allow
  only one control client and holding it breaks realme Link on the phone,
  BudTune switches to connect-on-demand (open, read or send, close) with a
  battery poll every few minutes, and shows the time of the last reading.
- Bluetooth Classic RFCOMM only; no BLE assumed (verify in Phase 0).

## 9. Testing

- `BudTune.Protocol`: unit tests against captured packet vectors.
- `BudTune.Audio`: golden-file tests of generated APO config for each feature.
- DSP checks: render test signals through the generated chain (APO's
  Benchmark tool or an offline equivalent) and inspect with the `earshot`
  tools (frequency response, loudness, clipping).
- Manual on-device checklist per phase with the real buds.

## 10. Left to the builder

- Exact HRIR sets, room impulses and VST plugins (licence permitting).
- Which virtual 7.1 device to recommend.
- Profile/settings file format and location.
- Exact UI layout and visual style beyond Â§6.6.
- How to digitise the iXBT graph (tooling and smoothing).
