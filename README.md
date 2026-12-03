# BudTune

A Windows app that tunes and controls the **realme Buds Air 5**. It does more than realme Link: a measured
correction for these buds, a parametric equalizer, bass and clarity enhancement, crossfeed, 3D widening, virtual 7.1
surround, a personal ear calibration, profiles that switch per app, and global hotkeys.

All sound processing runs on the PC through [Equalizer APO](https://sourceforge.net/projects/equalizerapo/), only
on the buds. Other speakers and headphones are never touched.

## What it does

| Page | What you get |
|------|--------------|
| Equalizer | Buds correction (from measurements, follows the buds' own EQ preset and noise mode), up to 20 parametric bands, AutoEq import, preamp with auto headroom |
| Bass & Enhance | Bass shelf, psychoacoustic bass, clarity (exciter), loudness compensation, compressor, limiter |
| 3D & Surround | Crossfeed, 3D widening with an optional room, virtual 7.1 surround with your own HRIR set |
| Ear calibration | A short hearing test per ear; small per-ear corrections (at most ±6 dB) |
| Profiles | Music / Gaming / Movies / Calls and your own; switch automatically by app |
| Setup | Engine status, start with Windows, the Bluetooth codec, and music-only mode |

## Setup

1. **.NET 10 Desktop Runtime.** BudTune needs it installed once. If it is missing, Windows shows a message with
   the official download link the first time you start BudTune.
2. **Equalizer APO** (the sound engine). Install it, tick **Headphones (realme Buds Air 5)** in its Configurator,
   then restart Windows. BudTune's Setup page checks this and links the download.
3. **Virtual 7.1 (optional).** Install the free [VB-Audio Virtual Cable](https://vb-audio.com/Cable/), set
   "CABLE Input" to 7.1 in Sound settings, and tick it in Equalizer APO's Configurator too. Then import a HeSuVi
   HRIR file (a 14-channel WAV) on the 3D & Surround page. Imported sets are kept in `%APPDATA%\BudTune\hrir\`.
4. **Effect plugins (optional).** Bass, clarity, compressor and limiter use the free Airwindows VST plugins
   (MIT licence). Put the 64-bit `.dll` files in `assets\vst\airwindows\` next to `BudTune.exe`. Effects whose
   plugin is missing are greyed out; everything else works without them.

### Apple Music and other players

If a player offers an **exclusive mode** output setting, leave it off. Exclusive mode skips Equalizer APO, so none
of BudTune's effects would apply.

### Bluetooth codec

The Buds Air 5 support SBC and AAC, and Windows 11 normally uses AAC. No app can add LDAC or aptX to these buds.
Windows does not report the codec in use, so BudTune shows "unknown (AAC expected)" instead of guessing. It shows
"SBC" only when AAC has been turned off in Windows.

When an app opens the buds' microphone, Windows switches them to call quality (mono). BudTune names the app in a
notification. **Music-only mode** (Setup) turns the buds' call profile off on this PC so music stays in stereo;
untick it to make calls with the buds again.

## Hotkeys

| Keys | Action |
|------|--------|
| Ctrl+Alt+1 … 4 | Switch to the 1st … 4th profile |
| Ctrl+Alt+B | Bypass all effects |

## Where things live

| Path | Contents |
|------|----------|
| `%APPDATA%\BudTune\settings.json` | App settings |
| `%APPDATA%\BudTune\profiles.json` | Your profiles |
| `%APPDATA%\BudTune\calibration.json` | Ear calibration and per-state offsets |
| `%APPDATA%\BudTune\hrir\` | Imported HRIR sets |
| `%APPDATA%\BudTune\error.log` | Details of any UI error |
| `<Equalizer APO>\config\budtune.txt` | The generated engine config (do not edit; BudTune rewrites it) |

## Safety

- **Nothing is ever written to the buds' firmware.** BudTune talks to the buds only on their control channel,
  and only with commands seen in realme Link's own traffic, using values within realme Link's ranges.
- **Hearing.** Auto preamp lowers the level by the largest boost of the EQ, bass shelf, correction, ear calibration
  and widening, so they do not clip. With manual preamp and no limiter plugin, the preamp still never leaves less
  headroom than auto would. Loudness correction and the plugin effects are only fully guarded once the limiter
  plugin is installed; with it, any boost turns the limiter on. The 3D room is never louder than the dry sound. Values from imported or hand-edited
  profiles are kept within the same limits as the app's controls. The ear calibration test starts quiet (−60 dBFS)
  and never goes above −20 dBFS.
- **Reversible.** Bypass (tray menu or Ctrl+Alt+B) turns every effect off at once. Surround puts your previous
  default output back when it stops, and music-only mode is undone by the same checkbox.

## Building

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

This produces `dist\BudTune.exe` (framework-dependent, single file, about 26 MB) with `dist\assets\` next to it.
Run the tests with `dotnet test BudTune.sln`.
