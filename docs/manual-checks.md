# Manual checks

Checks that need the real buds, Equalizer APO or the phone, so no automated test can do them.
Each check has a status: **pending** until someone runs it, then **pass** or **fail** with a date and what was seen.

## Sound engine (Equalizer APO)

Needs Equalizer APO installed with "Headphones (realme Buds Air 5)" ticked in its Configurator, then a restart.

| # | Check | How | Expected | Status |
|---|-------|-----|----------|--------|
| A1 | APO detection | Open BudTune → Setup | "✔ Active on the buds" | pending |
| A2 | FxProperties CLSID | `reg query "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\{buds endpoint}\FxProperties"` | Contains `{EACD2258-FCAC-4FF4-B36D-419E924A6D79}` or `{EC1CC9CE-FAED-4822-828A-82A81A6F018F}`; if APO uses another CLSID, update `ApoInstallation` | pending |
| A3 | Device selector | Open `<APO config>\budtune.txt` | First line after the header is `Device: <buds GUID>`; APO's Editor shows the block applying to the buds only | pending |
| A4 | Audible EQ | Equalizer → add a Peak at 1000 Hz, +12 dB, Q 1; play music | A clear, nasal boost | pending |
| A5 | Bypass | Tick "Bypass all effects" | The boost goes away within a second | pending |
| A6 | Other outputs untouched | Switch Windows output to the laptop speakers with the same EQ | No boost on the speakers | pending |
| A7 | Not writable | Remove write access to the APO config folder, change a band | Setup shows the error and "Fix config folder permissions"; the fix (UAC prompt) restores writing | pending |

## Buds protocol

| # | Check | How | Expected | Status |
|---|-------|-----|----------|--------|
| B1 | Buds in closed case | Put both buds in the case, close it, run `BudProbe battery` | Clean "device not reachable" error (exit 2), no hang | pending |
| B2 | Buds page, no buds | Start BudTune with the buds in the case; open Buds | "Looking for the buds…", battery dashes, all controls disabled, Find my buds and dual connection greyed with "Not supported by Buds Air 5" | pass 2026-12-04 (read through UI Automation) |
| B3 | Live state | Wear the buds (connected to this PC); open Buds | Within ~10 s: "Connected · firmware 1.1.0.52", battery L/R/case, the noise mode, EQ, dynamic bass level, gestures and toggles match realme Link | pending |
| B4 | Each control | Change noise mode (each of Off / Transparency / Smart / Max / Moderate / Mild), EQ preset and Custom1, dynamic bass on/off and level, volume enhancer, game mode, auto play/pause, auto-answer, wind reduction, enhance voices, left and right double-tap | Each change is heard or felt on the buds and the page shows the value the buds report back (no message) | pending |
| B5 | Buds-side change | Touch and hold a bud to switch noise mode | The page and the tray menu tick follow within 2 s | pending |
| B6 | Range | Walk out of range (or case the buds) | "Not connected · last reading HH:MM" within ~5 s; back in range reconnects within ~10 s | pending |
| B7 | Phone at the same time | Open realme Link on the phone while BudTune is connected | realme Link still works. If BudTune's page switches to "Shared with your phone…", reading every 5 min, that is on-demand mode working | pending |
| B8 | Tray | Hover and right-click the tray icon | Icon has a battery bar (grey when not connected); tooltip shows profile and L/R/case; Noise control submenu ticks the current mode and changes it | pending |
| B9 | Low battery | Let a bud run down to 15 % | One tray notification ("Left bud at 15 %"), not repeated until the buds have charged | pending |
| B10 | Profiles drive the buds | Switch to the Gaming profile | Game mode turns on on the buds | pending |

## Buds correction

| # | Check | How | Expected | Status |
|---|-------|-----|----------|--------|
| C1 | Correction by ear | Equalizer → tick "Buds correction" (Harman in-ear 2019, 100 %); A/B with the tick off on a few familiar tracks | Less boomy low-mids and less sharp 6–10 kHz; never harsh. If the treble sounds dull, note the strength that sounds right | pending |
| C2 | Target switch | Switch target to "Neutral (AutoEq in-ear)" | Noticeably less bass than Harman | pending |

## Profiles, per-app switching, hotkeys

| # | Check | How | Expected | Status |
|---|-------|-----|----------|--------|
| P1 | Per-app switch | Rule notepad → Movies; open Notepad, close it | Movies within 1 s; back to the base profile after | pass 2026-12-03 (scripted: Music → Movies → Music) |
| P2 | Hotkey | Ctrl+Alt+2 with another app in front | Gaming becomes active | pass 2026-12-03 (scripted keypress) |
| P3 | Hotkey in a full-screen game | Start a game with a rule, press Ctrl+Alt+1 and Ctrl+Alt+B in game | Profile switches within 1 s; bypass toggles; the game keeps focus | pending |
| P4 | Bud settings on switch | With the buds connected (after Task 2), switch to Gaming | Buds enter game mode | pending (needs BudSession) |

## Bass, clarity, dynamics (needs Equalizer APO and the Airwindows plugins in assets\vst\airwindows)

| # | Check | How | Expected | Status |
|---|-------|-----|----------|--------|
| V1 | Plugin parameter names | Turn on Deep bass, Clarity and Night mode; open APO's Configuration Editor on `config\budtune.txt` | Each VSTPlugin line loads (no red error); the plugin panels show the values BudTune wrote (BassKit Drive/BassOut, Exciter Excite, Pressure4 Pressure) | pending |
| V2 | Plugins load from APO's folder | After V1, check `config\budtune-vst\` | The four DLLs are there and the VSTPlugin lines point at them | pending |
| V3 | Limiter keeps peaks below 0 dBTP | Shelf +12 dB, Deep bass 100 %, play a loud track; record the output (loopback) and measure it with earshot `measure` | True peak ≤ −0.3 dBTP, no audible crackle | pending |
| V4 | Night mode by ear | A film with quiet dialogue and loud effects, Night mode 60 % | Dialogue easier to follow; explosions not startling | pending |

## 3D widening and crossfeed (needs Equalizer APO)

| # | Check | How | Expected | Status |
|---|-------|-----|----------|--------|
| S1 | Config loads | Movies profile; open APO's Configuration Editor on `config\budtune.txt` | Copy/Channel/Convolution/Delay lines load without errors; `config\budtune-impulses\room-medium.wav` exists | pending |
| S2 | Widening by ear | Width 100 % → 150 % on a stereo track | Wider image, centre vocal stays centred, no phasey hollow sound | pending |
| S3 | Room by ear | Room Medium at 20 %, then Large at 40 % | A little space around the sound; not hissy (the impulses are bright: if they hiss, add treble damping to ImpulseGen) | pending |
| S4 | Crossfeed by ear | A hard-panned old recording (e.g. early Beatles stereo), crossfeed −6 dB / 700 Hz | Less "in one ear"; overall level unchanged | pending |
| S5 | Mono collapse | Width 0 % | Plain mono, same level in both ears | pending |

## Virtual 7.1 surround (needs VB-Audio Virtual Cable set to 7.1, APO enabled on it, and an HRIR set chosen by the owner)

| # | Check | How | Expected | Status |
|---|-------|-----|----------|--------|
| SU0 | Relay engine | Scripted: relay from the default output to the buds for 3 s | Starts, delay settles at 60 ms, stops cleanly | pass 2026-12-04 (scripted smoke test: 120 → 80 → 60 ms) |
| SU1 | Speaker placement | Import an HRIR set (e.g. HeSuVi's hrir folder), turn surround on, play a 7.1 channel-test video | Each of the 7 speakers is placed distinctly (front left/right, centre, sides, rear) — this also confirms the 14-channel order | pending |
| SU2 | Delay shown | While SU1 plays | 3D page shows "relay delay" ≤ 60 ms; no crackles over 10 minutes | pending |
| SU3 | Off restores | Turn surround off (and separately: quit BudTune while on) | The previous default output comes back; CABLE Input is no longer default | pending |
| SU4 | Crash recovery | End BudTune in Task Manager while surround is on, start it again with surround off in the profile | Previous default output restored at start | pending |
| SU5 | Bypass while on | Ctrl+Alt+B during a film with dialogue | Plain stereo fold-down: dialogue (centre) still audible | pending |

## Ear calibration

| # | Check | How | Expected | Status |
|---|-------|-----|----------|--------|
| E0 | Start and cancel | Scripted: Start test, cancel after 2.5 s | Progress "Left ear · 125 Hz · 1 of 20"; "Test cancelled; nothing was changed"; calibration.json untouched | pass 2026-12-04 |
| E1 | Full test | Wear both buds in a quiet room, run the whole test (≈ 4 min) | 20 steps, left then right; results table shows offsets within ±6 dB; tones never loud | pending |
| E2 | Applied per ear | With APO installed: tick "Use my ear calibration", open budtune.txt | `Channel: L` + GraphicEQ, `Channel: R` + GraphicEQ, `Channel: all`; preamp lowered by the largest boost | pending |
| E3 | By ear | A/B "Use my ear calibration" on a familiar track | Balance between ears and treble feel more even; never harsh | pending |

## Codec and hands-free guard

| # | Check | How | Expected | Status |
|---|-------|-----|----------|--------|
| H0 | Setup card | Open Setup, scroll to Best quality | "Bluetooth codec: unknown (AAC expected) · 48 kHz", "Music quality (stereo).", music-only box enabled (buds found by the Bluetooth API) | pass 2026-12-04 |
| H1 | Toast names the app | Open Windows Voice Recorder and start recording with the buds as microphone | Within ~2 s a tray notification "Music switched to call quality because WindowsSoundRecorder is using the buds' microphone"; clicking it opens Setup, which shows the warning line | pending (no buds microphone endpoint was present on 2026-12-04) |
| H2 | Music-only on | Tick Music-only mode (accept the Windows prompt if one appears), play music, start Voice Recorder | Music stays stereo; the recorder uses the PC microphone; no toast | pending |
| H3 | Music-only off | Untick it | Call mode comes back ("call mode available" on the Buds card, the buds' microphone usable) | pending |

## Packaging and footprint

| # | Check | How | Expected | Status |
|---|-------|-----|----------|--------|
| P1 | Build | `build.ps1` | dist\BudTune.exe 25.8 MB (cap 30 MB), dist\assets\ present | pass 2026-12-04 |
| P2 | Starts from dist | Run dist\BudTune.exe | Window opens; closing it leaves the tray icon (process alive); a second launch brings the window back | pass 2026-12-04 |
| P3 | RAM, window open | Task Manager / Get-Process, Setup page | measured: working set 128 MB, private 85 MB (target ~60–80 MB: over) | measured 2026-12-04 |
| P4 | RAM, tray only | Close the window, wait 6 s | measured: working set 23 MB (27 MB after 30 s), private 81 MB | measured 2026-12-04 |
| P5 | Start with Windows | Tick it on Setup, sign out and in | BudTune starts in the tray only; unticking removes HKCU\…\Run\BudTune | pending (not ticked here: it changes the PC's startup) |
| P6 | Missing runtime | On a PC without the .NET 10 Desktop Runtime, run BudTune.exe | Windows' own dialog names the missing runtime and opens the official download | pending |
