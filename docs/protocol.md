# realme Buds Air 5 — control protocol

Status: **Phase 0 complete.** Everything here was observed on the owner's Buds Air 5 (firmware 1.1.0.52), either
from BudTune's own read-only probe on the PC or from one realme Link session recorded on an Android phone.
Anything not observed is marked *unknown* or *hypothesis*; those are never sent.

Vectors (`docs/protocol-vectors/`, checked by `tests/BudTune.Protocol.Tests/Vectors/CapturedVectorTests.cs`):

- `air5-pc-probe.jsonl`: BudProbe on the PC (battery and firmware).
- `air5-realmelink-capture1.jsonl`: realme Link 2026-12-04, 1,377 frames in 74 bursts.
  Frame times are UTC; the owner's taps were logged on the phone clock, which matched UTC to within a few
  seconds. "A12" below means action 12 of that session (the action log itself is not committed).

## 1. Framing

Service: Bluetooth Classic RFCOMM, UUID `0000079a-d102-11e1-9b23-00025b00a5a5` (Windows calls it `oppointeraction`).

```
AA | LEB128(totalLength) | flags u16 LE | code u16 LE | seq u8 | payloadLength u16 LE | payload
                           \__________________ totalLength = 7 + payloadLength ___________/
```

- **Flags:** `0` in both directions on the Air 5, from both the PC and realme Link (Gadgetbridge notes `4`
  on some realme models; not here).
- **Seq:** the sender's own counter. The reply carries the request's seq; realme Link counts 0, 1, 2… and
  wraps. Pushes from the buds use the buds' own counter.
- **Response:** reply code = request code | `0x8000`. Replies to `…Set` commands are a status byte (custom EQ adds the preset id);
  replies to reads start with the status byte. `00` = OK. Every write in the capture was answered `00`.
- **Pushes:** the buds send `SubscriptionRet` (`0x0204`) and `0x050E` without being asked (see §2.4).
- **Session start:** on every page open realme Link re-reads almost everything (bursts 0, 2, 6, 9–11, 13, 43,
  52, 54–57, 63–64). Reading state is cheap and safe; BudTune does the same on connect.

## 2. Command table

Payloads are hex bytes. "Range" is what realme Link's own controls offer; BudTune refuses anything outside it.

### 2.1 Reads (phone → buds, reply = code | 0x8000)

| Code | Name | Request payload | Reply payload (after status `00`) | Meaning |
|---|---|---|---|---|
| `0x0106` | BatteryReq | — | `count, (index, level\|charging<<7)…` | index 1 L, 2 R, 3 case. `03 01 5a 02 46 03 64` = L 90, R 70, case 100 |
| `0x0105` | FirmwareReq | — | `09`, ASCII `part,type,value,…` | version `1.1.0.52`; type 1 = `111` |
| `0x010D` | MiscConfigReq | `count, key…` | `count, (key, value)…` | toggles, see §2.3. realme Link's 16-key read gets a reply whose count byte says 16 but carries only 13 pairs, then 6 unrelated bytes; keys not supported are left out. BudTune sends only realme Link's exact reads (the 16-key one, `01 06`, `01 1b`, `01 26`) |
| `0x010C` | AncConfigReq | `key, 01` | `key, len, value` | key `01` = noise mode (§2.2); key `02` → `0b` (*unknown*) |
| `0x0108` | TouchConfigReq | `0e 01 03 04 05 06 0b 0c 08 0d 11 1f 1a 1b 00` (fixed) | `count, (side, 01, gesture, action)…` | see §2.2 Gestures |
| `0x010F` | EqModeReq *(our name)* | — | `id` | current EQ: `00`–`03` preset, `04`/`05` custom (§2.2) |
| `0x0122` | CustomEqReq *(our name)* | — | `count, (flag, fa 06, id, nameLen, name, bandCount, (freq u16 LE, gain s8)…)…` | the saved custom EQs |
| `0x0124` | BassLevelReq *(our name)* | — | `fb 05 value` | dynamic bass level, s8 −5…+5 |
| `0x0110` | *unknown* | — | `01` | *hypothesis:* volume enhancer state (only value seen: on) |
| `0x0109` | EarbudsStatusReq | — | `count, (id, value)…` | `(01,00/01) (02,01) (03,04)`; *unknown*, see §4 |
| `0x0101` | *unknown* | `00 02` | `58 02` | |
| `0x010B` | *unknown* | — | `05` | |
| `0x0107` | *unknown* | — | `00 01 03` | |
| `0x0100`, `0x0115`, `0x0120`, `0x0128`, `0x0200` | *unknown* | — | no reply seen | sent by realme Link at start |

### 2.2 Writes (phone → buds, reply = status `00`)

**Noise control — `0x0404` AncConfigSet, payload `01 01 mode`** (key `01`, length `01`, value):

| mode | Meaning | Capture |
|---|---|---|
| `01` | Off | burst 16, 30 (A2b, A13) |
| `02` | Transparency | burst 13 (A1), 25 (A11) |
| `04` | Noise cancellation, Mild | burst 20 (A7) |
| `10` | Noise cancellation, Moderate | burst 19 (A6) |
| `08` | Noise cancellation, Max | burst 17, 21 (A3, A8) |
| `20` | Noise cancellation, Smart (the buds pick the level) | burst 18 (A4) |

Selecting "Noise cancellation" sends the remembered level's value, so there is no separate "ANC on" value.
Range: exactly these six values.

**Toggles — `0x0403` MiscConfigSet, payload `key value`** (value `00` off / `01` on):

| key | Toggle | Capture | Note |
|---|---|---|---|
| `06` | Game mode | bursts 51/53 (A33/A34) | buds also push `0x0204 05 01`/`05 00` |
| `04` | Auto play/pause (in-ear detection) | bursts 59/60 (A36/A37) | see A36 note in §4 |
| `08` | Auto-answer | bursts 61/62 (A38/A39) | |
| `09` | Enhance voices (Transparency option) | bursts 25/26 (A11/A12) | |
| `1A` | Wind noise reduction (ANC option) | bursts 22–24 (A9/A10) | |
| `1D` | Dynamic bass | bursts 43/44 (A25/A26) | |

**Dynamic bass level — `0x041B`, payload `fb 05 value`**, value s8 −5…+5 (`fb`…`05`). The first two bytes
are the range itself and stay `fb 05`. Bursts 45–48 (A27–A30): `fc`, `fb`, `00`, `05`, `04`.

**Volume enhancer — `0x0407`, payload `00` off / `01` on.** Bursts 49/50 (A31/A32).

**EQ preset — `0x0406`, payload `id`:**

| id | Preset | Capture |
|---|---|---|
| `00` | Original sound | burst 32 (A15) |
| `01` | Deep Bass | burst 34 (A17) |
| `02` | Serenade | burst 31 (A14) |
| `03` | Clear Bass | burst 33 (A16) |

**Custom EQ — `0x0418`, payload `op fa 06 id nameLen name bandCount (freq u16 LE, gain s8)×6`:**

- `fa 06` is the gain range, −6…+6 dB, and stays fixed. Bands are 62, 250, 1000, 4000, 8000, 16000 Hz.
- `op 02`: **apply** that custom EQ (reply `id`). Selecting Custom1 (A23, bursts 35, 41, 42) and live slider
  moves in the editor (A19–A21, bursts 37–39: 62 Hz gain `fa`, `06`, `02`, `00`) are all `op 02`.
  `op 02` also **stores** the bands sent: the next `0x8122` shows them. So BudTune reads `0x0122` right before
  each apply and sends the buds' own bands and name bytes back unchanged, never a cached copy.
- `op 01` with id `00`: create a new custom EQ; the buds answer with the id they assigned (`05`). Bursts 4, 36.
- `op 03`: *unclear*, either save or delete. It was sent when "save" was tapped (A22, burst 40), and the new
  preset did not appear afterwards. Not offered by BudTune.
- The owner's Custom1 = id `04`: 62 Hz 0, 250 Hz 0, 1 kHz +4, 4 kHz +6, 8 kHz +6, 16 kHz +6 dB.

**Gestures — `0x0401` TouchConfigSet, payload `01 side 01 gesture action`** (one entry):

| field | values seen |
|---|---|
| side | `01` left, `02` right |
| gesture | `01` probably single tap (reads `00` = none; realme Link offers no setting), `02` double tap, `03` triple tap, `04` touch and hold |
| action | `00` none, `01` play/pause, `06` next track, `08` switch noise control modes |

Writes seen: double tap only, both sides, actions `06` and `01` (bursts 65–70, A42–A45). realme Link's
double-tap menu also offers Voice Assistant and None. Their codes were not captured (None reads as `00` on
the single tap). **Only double tap with play/pause or next track is confirmed for writing.**

### 2.3 MiscConfig keys seen in reads

`MiscConfigReq 10 07 06 04 05 0b 08 11 13 18 09 1a 0c 1d 1b 36 26` → the reply lists `06 04 05 0b 08 11 18 09
1a 0c 1d 1b 26` (07, 13, 36 are left out). After the pairs comes a tail that changes on every read
(`ff 26 41 16 ed bc`, `f7 52 66 c4 67 9a`): *unknown*. Keys `05 0b 11 18 0c 1b 26` read `00` throughout and
match no control in realme Link: *unknown*, never written.

### 2.4 Pushes (buds → phone, no request)

| Code | Payload | Meaning |
|---|---|---|
| `0x0204` | `01 count (index, level)…` | battery, same layout as BatteryRet |
| `0x0204` | `02 03 (01,v1) (02,v2) (03,04)` | earbuds status. v1 flips `01`↔`03` and the buds then change noise mode themselves (see §4) |
| `0x0204` | `03 01 01 mode` | noise mode changed (values as in §2.2) |
| `0x0204` | `03 04 01 level` | the level Smart ANC picked (`04` Mild, `10` Moderate) |
| `0x0204` | `03 02 01 0b` | *unknown* (same as AncConfig key 02) |
| `0x0204` | `05 00/01` | game mode changed |
| `0x8124` | `00 fb 05 level` | the bass level, announced unasked right after every `0x0406`/`0x0418` ack (with the write's seq): Custom1 `+4`, Custom2 `0`, presets `ff`. `ff` with a preset may mean "not adjustable"; every captured `0x041B` write had a custom EQ active, so BudTune sets the level only then |
| `0x050E` | `03 (01, minutes u32 LE) (02, minutes u32 LE) (03, …)` | total listening time per bud, about every 70 s. `74 35 00 00` = 13 684 min = 228 h 4 min, as the More page showed |

## 3. Feature map (spec §6.2)

| Feature | Status |
|---|---|
| Battery L/R/case | **Confirmed**: `0x0106` + push `0x0204 01` |
| Noise control: off, transparency, ANC Mild/Moderate/Max/Smart | **Confirmed**: `0x0404 01 01 mode`, push `0x0204 03` |
| Wind noise reduction, Enhance voices | **Confirmed**: MiscConfig `1A`, `09` (extra; not in the spec list) |
| Onboard EQ presets | **Confirmed**: `0x0406`, read `0x010F` |
| Onboard custom EQ | **Apply confirmed** (`0x0418 op 02`), create seen, save/delete unclear |
| Dynamic bass on/off and level | **Confirmed**: MiscConfig `1D`, `0x041B` (extra) |
| Volume enhancer | **Confirmed**: `0x0407` (extra) |
| Gesture remapping | **Double tap, play/pause and next track confirmed.** Triple tap, hold, Voice Assistant, None: seen in reads only |
| Game mode | **Confirmed**: MiscConfig `06` |
| In-ear detection (auto play/pause) | **Confirmed**: MiscConfig `04` |
| Auto-answer | **Confirmed**: MiscConfig `08` (extra) |
| Dual-device connection | **Not offered by realme Link** for the Air 5 (no control on any screen) |
| Find my buds (beep) | **Not offered by realme Link** for the Air 5. ("Find my phone" exists, but it is a phone feature.) |
| Firmware version | **Confirmed**: `0x0105` |
| Listening time | **Confirmed** (push `0x050E`; extra) |
| Earbud fit test | Offered by realme Link; **not captured** |

## 4. Unknowns and observations

- **Buds-side mode changes.** Twice in the session (01:16:03 and 01:30:41–01:32:29 UTC) the buds pushed an
  earbuds-status change (`02 …(01, 01↔03)…`) and then switched noise mode themselves (`03 01 01 02`, `… 01`).
  realme Link sent nothing at those moments. Most likely the buds react to an earbud being taken out or put
  back. BudTune must take noise mode from these pushes, never assume its last write still holds.
- **A36 (auto play/pause off)** produced `08 01` (auto-answer on), then 8 s later `04 00` and `08 00` together.
  The first frame is probably a stray tap. The pair suggests realme Link turns auto-answer off with auto
  play/pause. BudTune does not imitate that link; it writes only what the owner changes.
- **Enhance voices** read `01` in the first read of the session, but realme Link showed it off. Unlogged toggles
  (bursts 14, 27, 28) left it at `00`. Its value at the start is therefore unclear.
- AncConfig key `02` = `0b`; EarbudsStatus ids 02/03; MiscConfig keys `05 0b 11 18 0c 1b 26` and the changing
  tail; reads `0x0101`, `0x010B`, `0x0107`, `0x0110`; startup requests without replies.
- `0x0418 op 03`, and the codes for Voice Assistant / None and for triple-tap and hold writes.

## 5. Phase 1 readiness

**Go.** Battery, noise control and EQ presets are all confirmed, with reads, writes and pushes. BudTune's send
policy widens to exactly the writes marked confirmed above, with values inside the ranges listed. Custom EQ
is limited to applying existing custom presets (`op 02` with the buds' own stored bands). Gesture writes are
limited to double tap with play/pause or next track. Everything else stays read-only until a later capture
confirms it.
