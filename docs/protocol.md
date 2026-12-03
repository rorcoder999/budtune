# realme Buds Air 5 — control protocol

Status: **Phase 0, in progress.** Everything here was observed on the owner's Buds Air 5
(firmware 1.1.0.52) unless marked *candidate*. Vectors: `docs/protocol-vectors/`.

## Framing

Service: Bluetooth Classic RFCOMM, UUID `0000079a-d102-11e1-9b23-00025b00a5a5` (Windows calls it `oppointeraction`).

```
AA | LEB128(totalLength) | flags u16 LE | code u16 LE | seq u8 | payloadLength u16 LE | payload
                           \__________________ totalLength = 7 + payloadLength ___________/
```

- **Flags:** `0` in both directions on the Air 5 (Gadgetbridge notes `4` on some realme models; not here).
- **Seq:** we send our own counter from 0. The buds number their own pushes independently
  (`SubscriptionRet` seq kept counting 0x11 → 0x1c across connections). Replies so far carried seq 0 for
  our seq 0, which fits "reply echoes request seq"; not yet confirmed with a second request in one session.
- **Response:** reply code = request code | `0x8000`. ACK/RET payloads start with status byte `00` = OK.
- **Unsolicited pushes:** right after a PC connects, the buds send `SubscriptionRet` (`0x0204`) frames
  without being asked, alternating:
  - `02 03 01 00 02 00 03 04` — type `02` (earbuds status), 3 entries `(id, value)`: `(01,00) (02,00) (03,04)`
    — meaning to be confirmed against in-ear changes.
  - `01 03 01 5a 02 46 03 e4` — type `01` (battery), same layout as `BatteryRet` after its status byte:
    L 90 %, R 70 %, case 100 % charging.

## Confirmed commands

| Code | Name | Direction | Payload | Notes |
|---|---|---|---|---|
| `0x0106` | BatteryReq | PC→buds | empty | |
| `0x8106` | BatteryRet | buds→PC | `00` status, count, then `(index, level\|charging<<7)`; index 1 L, 2 R, 3 case | `00 03 01 5a 02 46 03 e4` = L 90, R 70, case 100 charging |
| `0x0105` | FirmwareReq | PC→buds | empty | |
| `0x8105` | FirmwareRet | buds→PC | `00`, `09`, ASCII `part,type,version,…` | type 1 = `111` (hardware?), type 2 = `1.1.0.52`, type 3 = `1.1.0.52`; part 3 reports `0` |
| `0x0204` | SubscriptionRet | buds→PC | `type, count, (id, value)…` | pushed unsolicited on connect |
