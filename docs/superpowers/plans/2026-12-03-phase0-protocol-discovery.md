# BudTune Phase 0 — Protocol Discovery Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Prove we can talk to the realme Buds Air 5 from Windows, record every command realme Link sends, and write `docs/protocol.md` + test vectors that Phase 1 (and the future Android app) build on.

**Architecture:** A pure C# protocol library (framing, parsers, send policy, request/response client) with no I/O; a thin WinRT RFCOMM transport; a `BudProbe` console tool that runs read-only queries against the real buds; and a capture library + `SnoopDecode` tool that turns an Android Bluetooth HCI snoop log from the owner's Samsung S24 into decoded OPPO frames.

**Tech Stack:** .NET 10 (LTS) SDK, C#, xUnit, `Windows.Devices.Bluetooth` / `Windows.Networking.Sockets` via the `net10.0-windows10.0.19041.0` TFM, ADB (through the session's `phone` tools).

**Spec:** `docs/superpowers/specs/2026-12-03-budtune-pc-design.md` (§3, §6.1, §8 are the parts this plan implements).

## Global Constraints

- Windows 11 x64. .NET 10 LTS. Framework-dependent builds. Test framework: xUnit.
- Control service UUID: `0000079a-d102-11e1-9b23-00025b00a5a5`. Buds address: `00:11:22:33:44:55`.
- **Never open or write to** the SPP service `00001101-…` (COM10) or `DF21FE2C-2515-4FDB-8886-F12C4D67927C`.
- **Phase 0 sends only two commands to the buds:** `BATTERY_REQ 0x0106` and `FIRMWARE_REQ 0x0105`, both with an empty payload. `SendPolicy` enforces this in code.
- Gadgetbridge (AGPL-3.0) is a reference only. Write our own code from this plan; do not copy its source.
- **Raw Android bug reports are never committed** (they hold personal data). Only the decoded OPPO-frame JSONL is committed. The repo stays private.
- Wire format (from Gadgetbridge, confirmed in Task 3): `0xAA` · LEB128(totalLength) · then `totalLength` bytes = `flags:u16 LE` · `code:u16 LE` · `seq:u8` · `payloadLength:u16 LE` · `payload`. `totalLength = 7 + payloadLength`. We send `flags = 0`; realme buds may reply with `flags = 4` (or 8). Response code = request code | `0x8000`. ACK/RET payloads start with a status byte, `0` = OK.

## Review Focus

1. **Socket reads that split a frame, or carry several frames in one chunk.** Expected: every frame comes out exactly once, in order. Test in Task 1 (`Feed_SplitAcrossChunks`, `Feed_TwoFramesInOneChunk`).
2. **Junk bytes before a preamble, and frames whose header length disagrees with the LEB128 length.** Expected: junk is skipped and counted, the bad frame is dropped and counted, and the next good frame still decodes. Test in Task 1.
3. **Buds asleep, in the case, out of range, or the channel held by the phone.** Expected: `BudProbe` exits with a clear one-line reason within ~10 s; never hangs. Fake-transport timeout test in Task 2, error mapping in Task 3.
4. **Battery replies with `0xFF` slots, case level 0, or the charging bit set.** Expected: missing values are `null`, not 0 % or 127 %. Test in Task 2.
5. **Snoop logs with ACL fragmentation, 2-byte RFCOMM lengths, and credit bytes.** Expected: the payload is reassembled byte-exact. Tests in Task 4.

---

## File Structure

```
budtune/
  BudTune.sln
  Directory.Build.props                 nullable, implicit usings, warnings-as-errors, LangVersion latest
  src/BudTune.Protocol/                 net10.0 — pure, no I/O
    Framing/Leb128.cs
    Framing/OppoFrame.cs
    Framing/FrameCodec.cs
    Framing/FrameReader.cs
    Commands/CommandCode.cs
    Messages/BatteryReport.cs
    Messages/FirmwareInfo.cs
    Messages/ProtocolException.cs
    Safety/SendPolicy.cs
    Client/IBudTransport.cs
    Client/BudClient.cs
  src/BudTune.Bluetooth/                net10.0-windows10.0.19041.0
    RfcommTransport.cs
    BudConnectionException.cs
  src/BudTune.Capture/                  net10.0 — btsnoop → OPPO frames
    BtSnoopReader.cs
    RfcommExtractor.cs
    OppoStreamFinder.cs
  tools/BudProbe/Program.cs             net10.0-windows10.0.19041.0 console
  tools/SnoopDecode/Program.cs          net10.0 console
  tests/BudTune.Protocol.Tests/
  tests/BudTune.Capture.Tests/
  docs/protocol.md
  docs/protocol-vectors/air5-realmelink-capture1.jsonl
  docs/protocol-vectors/air5-pc-probe.jsonl
  captures/                             gitignored working folder for raw logs
```

---

### Task 1: Toolchain, solution and framing

**Files:**
- Create: `BudTune.sln`, `Directory.Build.props`, `.gitignore` (add `bin/ obj/ captures/ *.zip`)
- Create: `src/BudTune.Protocol/BudTune.Protocol.csproj`, `Framing/Leb128.cs`, `Framing/OppoFrame.cs`, `Framing/FrameCodec.cs`, `Framing/FrameReader.cs`
- Test: `tests/BudTune.Protocol.Tests/Framing/Leb128Tests.cs`, `FrameCodecTests.cs`, `FrameReaderTests.cs`

**Interfaces:**
- Produces:
  - `static class Leb128 { byte[] Encode(uint value); bool TryDecode(ReadOnlySpan<byte> data, out uint value, out int bytesRead); }`
  - `sealed record OppoFrame(ushort Flags, ushort Code, byte Seq, byte[] Payload)`
  - `static class FrameCodec { const byte Preamble = 0xAA; byte[] Encode(ushort code, byte seq, ReadOnlySpan<byte> payload); }` (always writes flags 0)
  - `sealed class FrameReader { IReadOnlyList<OppoFrame> Feed(ReadOnlySpan<byte> chunk); int SkippedBytes { get; } int MalformedFrames { get; } }`

- [ ] **Step 1: Install the .NET 10 SDK** (the owner approved this in the design)

Run: `winget install --id Microsoft.DotNet.SDK.10 --silent --accept-package-agreements --accept-source-agreements`
Then: `dotnet --list-sdks` → a line starting `10.`

- [ ] **Step 2: Create the solution, `BudTune.Protocol` (classlib, net10.0) and `BudTune.Protocol.Tests` (xunit, net10.0, references Protocol), add both to the sln.** `dotnet build` → `Build succeeded`.

- [ ] **Step 3: Write the failing tests**

```csharp
// Leb128Tests
[Theory]
[InlineData(7u, new byte[] { 0x07 })]
[InlineData(127u, new byte[] { 0x7F })]
[InlineData(128u, new byte[] { 0x80, 0x01 })]
[InlineData(300u, new byte[] { 0xAC, 0x02 })]
public void Encode_And_Decode_RoundTrip(uint value, byte[] bytes)
{
    Assert.Equal(bytes, Leb128.Encode(value));
    Assert.True(Leb128.TryDecode(bytes, out var v, out var n));
    Assert.Equal(value, v); Assert.Equal(bytes.Length, n);
}
[Fact] public void TryDecode_Incomplete_ReturnsFalse()
    => Assert.False(Leb128.TryDecode(new byte[] { 0x80 }, out _, out _));

// FrameCodecTests
[Fact] public void Encode_BatteryRequest_MatchesWireFormat()
    => Assert.Equal(new byte[] { 0xAA, 0x07, 0x00, 0x00, 0x06, 0x01, 0x05, 0x00, 0x00 },
                    FrameCodec.Encode(0x0106, 5, ReadOnlySpan<byte>.Empty));
[Fact] public void Encode_WithPayload_SetsLengths()
    => Assert.Equal(new byte[] { 0xAA, 0x09, 0x00, 0x00, 0x05, 0x02, 0x00, 0x02, 0x00, 0x09, 0x01 },
                    FrameCodec.Encode(0x0205, 0, new byte[] { 0x09, 0x01 }));

// FrameReaderTests  (helper: Resp(code, payload) builds a frame with flags 4, like realme replies)
[Fact] public void Feed_OneFrame_WithRealmeFlags()            // flags 4 decoded, code 0x8106, payload intact
[Fact] public void Feed_SplitAcrossChunks()                   // feed bytes one at a time → exactly 1 frame on the last byte
[Fact] public void Feed_TwoFramesInOneChunk()                 // 2 frames, in order
[Fact] public void Feed_JunkBeforePreamble_IsSkipped()        // 3 junk bytes → 1 frame, SkippedBytes == 3
[Fact] public void Feed_HeaderLengthMismatch_DropsFrame_KeepsNext()  // bad frame then good → 1 frame, MalformedFrames == 1
```

- [ ] **Step 4: Run** `dotnet test tests/BudTune.Protocol.Tests` → FAIL (types missing).

- [ ] **Step 5: Implement** `Leb128`, `OppoFrame`, `FrameCodec`, `FrameReader` in the files above. `FrameReader` keeps an internal growable buffer and leaves incomplete data for the next `Feed`. A frame is malformed when `payloadLength != totalLength - 7`.

- [ ] **Step 6: Run** `dotnet test` → all PASS.

- [ ] **Step 7: Commit** `feat(protocol): OPPO frame codec and stream reader`

---

### Task 2: Command codes, parsers, send policy, client

**Files:**
- Create: `src/BudTune.Protocol/Commands/CommandCode.cs`, `Messages/BatteryReport.cs`, `Messages/FirmwareInfo.cs`, `Messages/ProtocolException.cs`, `Safety/SendPolicy.cs`, `Client/IBudTransport.cs`, `Client/BudClient.cs`
- Test: `tests/BudTune.Protocol.Tests/Messages/BatteryReportTests.cs`, `FirmwareInfoTests.cs`, `Safety/SendPolicyTests.cs`, `Client/BudClientTests.cs` (with a `FakeTransport`)

**Interfaces:**
- Consumes: `FrameCodec.Encode`, `FrameReader.Feed`, `OppoFrame` (Task 1)
- Produces:
  - `enum CommandCode : ushort` with exactly: `BatteryReq=0x0106, BatteryRet=0x8106, SubscriptionSet=0x0205, SubscriptionAck=0x8205, SubscriptionRet=0x0204, FirmwareReq=0x0105, FirmwareRet=0x8105, TouchConfigReq=0x0108, TouchConfigSet=0x0401, TouchConfigRet=0x8108, TouchConfigAck=0x8401, FindDeviceReq=0x0400, FindDeviceAck=0x8400, FindPhone=0x0502, MiscConfigSet=0x0403, MiscConfigReq=0x010D, MiscConfigAck=0x8403, MiscConfigRet=0x810D, AncConfigSet=0x0404, AncConfigReq=0x010C, AncConfigAck=0x8404, AncConfigRet=0x810C, MultipointDevicesSet=0x040B, MultipointDevicesReq=0x0112, MultipointDevicesAck=0x840B, MultipointDevicesRet=0x8112, EarbudsStatusReq=0x0109, EarbudsStatusRet=0x8109` (names for decoding captures; not permission to send)
  - `sealed record BatteryLevel(int Percent, bool Charging)`; `sealed record BatteryReport(BatteryLevel? Left, BatteryLevel? Right, BatteryLevel? Case) { static BatteryReport Parse(ReadOnlySpan<byte> payload); }`
  - `sealed record FirmwareInfo(string Raw, string Version) { static FirmwareInfo Parse(ReadOnlySpan<byte> payload); }`
  - `sealed class ProtocolException : Exception`
  - `static class SendPolicy { void EnsureAllowed(ushort code); }` throws `UnsafeCommandException` (in `Safety/UnsafeCommandException.cs`) for anything but `0x0106`, `0x0105`
  - `interface IBudTransport : IAsyncDisposable { Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct); IAsyncEnumerable<ReadOnlyMemory<byte>> ReceiveAsync(CancellationToken ct); }`
  - `sealed class BudClient : IAsyncDisposable { BudClient(IBudTransport t, TimeSpan timeout, int retries = 3); Task<OppoFrame> RequestAsync(ushort code, ReadOnlyMemory<byte> payload, CancellationToken ct); event Action<OppoFrame>? FrameReceived; }`

- [ ] **Step 1: Write the failing tests**

```csharp
// BatteryReport: payload = status, count, then (index, level|charging<<7) pairs; index 1=L 2=R 3=Case; 0xFF index = absent
[Fact] public void Parse_LeftRightCase()
{   var r = BatteryReport.Parse(new byte[] { 0x00, 0x03, 0x01, 0x50, 0x02, 0xE4, 0x03, 0x3C });
    Assert.Equal(new BatteryLevel(80, false), r.Left);
    Assert.Equal(new BatteryLevel(100, true), r.Right);
    Assert.Equal(new BatteryLevel(60, false), r.Case); }
[Fact] public void Parse_FFSlot_And_CaseZero_AreNull()
{   var r = BatteryReport.Parse(new byte[] { 0x00, 0x03, 0x01, 0x50, 0xFF, 0xFF, 0x03, 0x00 });
    Assert.Null(r.Right); Assert.Null(r.Case); }
[Fact] public void Parse_NonZeroStatus_Throws()
    => Assert.Throws<ProtocolException>(() => BatteryReport.Parse(new byte[] { 0x01, 0x00 }));

// FirmwareInfo: payload = status, 1 byte, then ASCII "part,type,version,..." (optional trailing 0x00); Version = type-2 parts joined
// by "." in part order 1,2,3, stopping after the first part that already contains '.'
[Fact] public void Parse_RealmeStyle_StopsAtDottedVersion()  // "1,2,1.2.3.4,2,2,1.2.3.4" → Version "1.2.3.4"
[Fact] public void Parse_OppoStyle_JoinsParts()              // "1,2,160,2,2,160,3,2,827" → "160.160.827"
[Fact] public void Parse_Unstructured_ReturnsRawAsVersion()  // "abc" → Version "abc"

// SendPolicy
[Theory] [InlineData(0x0106)] [InlineData(0x0105)]
public void Allowed(ushort c) => SendPolicy.EnsureAllowed(c);
[Theory] [InlineData(0x0404)] [InlineData(0x0401)] [InlineData(0x0400)] [InlineData(0x0205)]
public void Refused(ushort c) => Assert.Throws<UnsafeCommandException>(() => SendPolicy.EnsureAllowed(c));

// BudClient (FakeTransport records writes and lets the test push inbound chunks)
[Fact] public async Task Request_ReturnsMatchingResponse_IgnoresUnrelatedPush()  // push 0x0204 then 0x8106 → returns 0x8106; FrameReceived saw both
[Fact] public async Task Request_Retries_ThenThrowsTimeout()   // no reply, timeout 50 ms, retries 3 → 4 identical writes, then TimeoutException
[Fact] public async Task Request_UnsafeCode_NeverWrites()      // 0x0404 → UnsafeCommandException, transport saw 0 writes
[Fact] public async Task Request_SeqIncrements()               // two requests → seq bytes 0 then 1
```

- [ ] **Step 2: Run** `dotnet test` → new tests FAIL.

- [ ] **Step 3: Implement** the types above. `BudClient` calls `SendPolicy.EnsureAllowed` before anything else, runs one background read loop feeding a `FrameReader`, raises `FrameReceived` for every frame, and completes the pending request when `frame.Code == (code | 0x8000)`. One request at a time (a `SemaphoreSlim`). Retries resend the same bytes (same seq).

- [ ] **Step 4: Run** `dotnet test` → all PASS.

- [ ] **Step 5: Commit** `feat(protocol): command codes, battery/firmware parsers, send policy, client`

---

### Task 3: RFCOMM transport and BudProbe (first contact with the real buds)

**Files:**
- Create: `src/BudTune.Bluetooth/BudTune.Bluetooth.csproj` (net10.0-windows10.0.19041.0), `RfcommTransport.cs`, `BudConnectionException.cs`
- Create: `tools/BudProbe/BudProbe.csproj`, `tools/BudProbe/Program.cs`
- Create: `docs/protocol-vectors/air5-pc-probe.jsonl`

**Interfaces:**
- Consumes: `IBudTransport`, `BudClient`, `BatteryReport`, `FirmwareInfo`, `CommandCode` (Task 2)
- Produces:
  - `sealed class RfcommTransport : IBudTransport { static readonly Guid OppoService = new("0000079a-d102-11e1-9b23-00025b00a5a5"); static Task<RfcommTransport> ConnectAsync(ulong address, CancellationToken ct); }`
  - `enum BudConnectionFailure { DeviceNotFound, ServiceNotFound, AccessDenied, ConnectTimeout, ChannelBusy }`; `sealed class BudConnectionException(BudConnectionFailure reason, string message) : Exception`
  - CLI: `budprobe battery | firmware | listen [--address 00:11:22:33:44:55] [--seconds 30] [--log <path.jsonl>]`

- [ ] **Step 1: Implement `RfcommTransport.ConnectAsync`.** `BluetoothDevice.FromBluetoothAddressAsync` → `GetRfcommServicesForIdAsync(RfcommServiceId.FromUuid(OppoService), BluetoothCacheMode.Uncached)` → `StreamSocket.ConnectAsync(service.ConnectionHostName, service.ConnectionServiceName)`, with a 10 s overall timeout. Map each failure to a `BudConnectionFailure` (null device → `DeviceNotFound`; zero services → `ServiceNotFound`; `UnauthorizedAccessException` / access status denied → `AccessDenied`; timeout → `ConnectTimeout`; socket error on connect while the device is connected → `ChannelBusy`). It must only ever be called with `OppoService`; there is no overload taking another UUID.

- [ ] **Step 2: Implement BudProbe.** `battery` and `firmware` send one request through `BudClient` (timeout 2 s, retries 3) and print the parsed result. `listen` sends nothing and prints every inbound frame for `--seconds`. All modes print each frame as hex and append it to `--log` as JSONL `{"t":ISO8601,"dir":"pc->buds"|"buds->pc","flags":n,"code":"0x8106","name":"BatteryRet","seq":n,"payload":"hex","raw":"hex"}`. `BudConnectionException` → print `Cannot reach buds: <reason> — <hint>` and exit code 2. Hints: DeviceNotFound "pair the buds in Windows Settings"; ServiceNotFound/ConnectTimeout "take the buds out of the case and put one in your ear"; ChannelBusy "close realme Link on the phone and retry".

- [ ] **Step 3: Build** `dotnet build` → `Build succeeded`.

- [ ] **Step 4: Run against the real buds** (buds out of the case, connected to the PC):
  - `dotnet run --project tools/BudProbe -- battery --log docs/protocol-vectors/air5-pc-probe.jsonl` → three lines like `Left 80% · Right 78% · Case 60%` that match what Windows Settings shows.
  - `dotnet run --project tools/BudProbe -- firmware --log docs/protocol-vectors/air5-pc-probe.jsonl` → a version string.
  - `dotnet run --project tools/BudProbe -- listen --seconds 30 --log docs/protocol-vectors/air5-pc-probe.jsonl` while taking one bud out and back in → any pushed frames are printed (zero is an acceptable result; write down which).
  - With the buds in a closed case: `battery` exits within ~10 s with code 2 and a reason line.

  **Stop condition:** if no valid `0x8106` reply arrives, stop here and report. Do not try other commands or services. The fallback in spec §6.1 then applies.

- [ ] **Step 5: Write down the header `flags` value the Air 5 uses in replies** (expected 4) at the top of `docs/protocol.md` (create the file with just a "Framing" section for now).

- [ ] **Step 6: Commit** `feat(bluetooth): RFCOMM transport and BudProbe; first Air 5 vectors`

---

### Task 4: btsnoop → OPPO frame decoder

**Files:**
- Create: `src/BudTune.Capture/BudTune.Capture.csproj` (net10.0, references Protocol), `BtSnoopReader.cs`, `RfcommExtractor.cs`, `OppoStreamFinder.cs`
- Create: `tools/SnoopDecode/SnoopDecode.csproj`, `Program.cs`
- Test: `tests/BudTune.Capture.Tests/` with `SnoopBuilder.cs` (test helper that writes synthetic btsnoop bytes), `BtSnoopReaderTests.cs`, `RfcommExtractorTests.cs`, `OppoStreamFinderTests.cs`

**Interfaces:**
- Consumes: `FrameReader`, `OppoFrame`, `CommandCode` (Tasks 1–2)
- Produces:
  - `sealed record SnoopRecord(DateTimeOffset Time, bool Received, byte[] Data)`; `static class BtSnoopReader { IEnumerable<SnoopRecord> Read(Stream s); }`
  - `sealed record RfcommPayload(DateTimeOffset Time, bool Received, ushort AclHandle, byte Dlci, byte[] Data)`; `static class RfcommExtractor { IEnumerable<RfcommPayload> Extract(IEnumerable<SnoopRecord> records); }`
  - `sealed record CapturedFrame(DateTimeOffset Time, string Dir, int Burst, OppoFrame Frame)`; `static class OppoStreamFinder { IReadOnlyList<CapturedFrame> Find(IEnumerable<RfcommPayload> payloads, TimeSpan burstGap); }`
  - CLI: `snoopdecode <btsnoop_hci.log> [--burst-gap 5] [--out frames.jsonl]`

Format facts the code must follow:
- **btsnoop:** 16-byte file header `"btsnoop\0"`, version u32 BE = 1, datalink u32 BE = 1002 (H4). Each record: origLen u32 BE, inclLen u32 BE, flags u32 BE (bit 0: 0 = sent by phone, 1 = received by phone), drops u32 BE, timestamp i64 BE (microseconds since 0000-01-01; subtract `0x00DCDDB30F2F8000` for Unix epoch µs), then `inclLen` bytes. Keep only records whose first byte is H4 type `0x02` (ACL) and strip that byte.
- **ACL:** handle u16 LE (low 12 bits = handle; bits 12–13 = PB flag: `0b00`/`0b10` start, `0b01` continuation), length u16 LE. Reassemble L2CAP per (handle, direction) until `l2capLength + 4` bytes.
- **L2CAP:** length u16 LE, CID u16 LE. On CID `0x0001` read signaling commands: Connection Request (code `0x02`: id, len, PSM u16, SCID u16) and Connection Response (code `0x03`: id, len, DCID u16, SCID u16, result u16). A channel is RFCOMM when its request had PSM `0x0003`; record both CIDs for that handle.
- **RFCOMM** (on those CIDs): address byte (DLCI = `addr >> 2`), control byte; keep only UIH (`control & 0xEF == 0xEF`) with DLCI ≠ 0. Length: if `b0 & 1` then `b0 >> 1`, else `(b0 >> 1) | (b1 << 7)` (2 bytes). If control == `0xFF` there is one credit byte before the data. Last byte is FCS (drop it).
- **Stream finding:** one `FrameReader` per (handle, DLCI, direction). A stream is OPPO when it decodes ≥ 1 frame and ≥ 90 % of its bytes end up inside frames. `Dir` = `"phone->buds"` for sent, `"buds->phone"` for received. `Burst` increments when the gap since the previous phone->buds frame exceeds `burstGap`.

- [ ] **Step 1: Write the failing tests** (all inputs built by `SnoopBuilder`)

```csharp
[Fact] public void Reader_ParsesHeader_And_TwoRecords_WithDirection()
[Fact] public void Reader_BadMagic_Throws()                                  // InvalidDataException
[Fact] public void Extractor_FindsRfcommCid_FromConnectionRequestPsm3()
[Fact] public void Extractor_ReassemblesL2capAcrossAclContinuation()          // payload split over 3 ACL packets → byte-exact
[Fact] public void Extractor_TwoByteRfcommLength()                           // 200-byte UIH payload
[Fact] public void Extractor_SkipsCreditByte_WhenControlIsFF()
[Fact] public void Extractor_IgnoresDlci0_AndNonUih()
[Fact] public void Finder_KeepsOppoStream_DropsOtherDlci()                    // DLCI 2 = OPPO frames, DLCI 4 = random bytes → only DLCI 2 frames
[Fact] public void Finder_NumbersBursts_ByGap()                               // frames at t=0, 1 s, 9 s with gap 5 → bursts 0,0,1
```

- [ ] **Step 2: Run** `dotnet test tests/BudTune.Capture.Tests` → FAIL.

- [ ] **Step 3: Implement** the three classes and the CLI. JSONL line format = BudProbe's format plus `"burst":n`, with `dir` from `CapturedFrame.Dir`.

- [ ] **Step 4: Run** `dotnet test` → all PASS.

- [ ] **Step 5: Commit** `feat(capture): btsnoop to OPPO frame decoder`

---

### Task 5: Capture realme Link on the Samsung S24

Operational task, no product code. Uses the session's `phone` tools (ADB). Raw files go in `captures/` (gitignored).

**Files:**
- Create: `captures/` (gitignored), `captures/actions.txt` (not committed)
- Create: `docs/protocol-vectors/air5-realmelink-capture1.jsonl` (committed)

- [ ] **Step 1: Check the phone.** `phone` `devices` shows the S24. `shell pm list packages | grep -i -E "realme|heytap|oplus"` finds realme Link. If it's missing, stop and ask the owner to install realme Link from the Play Store.

- [ ] **Step 2: Ask the owner, in chat, to** (a) enable *Developer options → Enable Bluetooth HCI snoop log*, (b) turn Bluetooth off and on, (c) take the buds out (find-my-buds beeps loudly). Wait for their "done".

- [ ] **Step 3: Before changing anything, screenshot every realme Link settings screen** for the Buds Air 5 (`phone` `screenshot` / `ui_elements`) and note the current value of every setting in `captures/actions.txt`. These screens define the full feature list and the value ranges.

- [ ] **Step 4: Perform each action once, ≥ 8 s apart, appending `HH:MM:SS action` to `captures/actions.txt`.** Cover: each noise-control mode (and each ANC level if offered); each onboard EQ preset; custom EQ if offered (one band to min, max, middle, then reset); every gesture slot set to each offered action; every toggle on and off (game mode, dual connection, in-ear detection, anything else shown); find-my-buds start/stop (left, right); any other control on those screens. **Then restore every setting to the values noted in Step 3.**

- [ ] **Step 5: Pull the log.** `adb bugreport captures/br.zip`, then extract only the file whose name contains `btsnoop_hci` (usually under `FS/data/log/bt/`) to `captures/btsnoop_hci.log`. Delete `captures/br.zip` straight away.

- [ ] **Step 6: Decode.** `dotnet run --project tools/SnoopDecode -- captures/btsnoop_hci.log --burst-gap 5 --out docs/protocol-vectors/air5-realmelink-capture1.jsonl` → a non-empty file with `phone->buds` frames. The number of bursts after realme Link's startup burst should equal the number of actions in `actions.txt`. If it doesn't, re-run with `--burst-gap 3` and note the mismatch.

- [ ] **Step 7: Ask the owner to switch the HCI snoop log off again.** Commit only the JSONL: `docs: realme Link capture of Buds Air 5`.

---

### Task 6: `docs/protocol.md` and vector tests

**Files:**
- Modify: `docs/protocol.md`
- Test: `tests/BudTune.Protocol.Tests/Vectors/CapturedVectorTests.cs` (reads every `docs/protocol-vectors/*.jsonl`, copied to the test output dir via csproj `<None Include=... CopyToOutputDirectory>`)

**Interfaces:**
- Consumes: `FrameCodec`, `FrameReader`, `BatteryReport`, `FirmwareInfo`, `CommandCode` and the JSONL from Tasks 3 and 5

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void EveryVectorRaw_DecodesToItsFields()        // FrameReader.Feed(raw) → exactly 1 frame equal to the line's flags/code/seq/payload
[Fact] public void EverySentVector_ReEncodesByteExact()      // dir ends "->buds" and flags 0 → FrameCodec.Encode(code, seq, payload) == raw
[Fact] public void BatteryVectors_Parse()                    // every 0x8106 payload → BatteryReport.Parse succeeds, levels 0..100
[Fact] public void FirmwareVectors_Parse()                   // every 0x8105 payload → non-empty Version
```

- [ ] **Step 2: Run** → FAIL until the vectors are copied to the output (fix the csproj), then PASS. If a vector fails because of a real format difference, fix the protocol code (Tasks 1–2) and write the difference into `protocol.md`.

- [ ] **Step 3: Write `docs/protocol.md`** with these sections:
  1. **Framing** (wire format, flags value seen on the Air 5, seq behaviour, response bit).
  2. **Command table**: one row per code seen. Columns: code, name, direction, payload layout (byte by byte), value meanings, **allowed range** (from the realme Link screens in Task 5 Step 3), capture burst(s) and the `actions.txt` line that produced it.
  3. **Feature map** (spec §6.2 list): for each feature, the command and payload, or **"not offered by realme Link"**, or **"seen but not understood"**. Also note any extra features realme Link showed that the spec doesn't list.
  4. **Unknowns**: payloads not fully understood.
  5. **Phase 1 readiness**: go if battery, noise control and EQ presets are understood; otherwise the spec §6.1 fallback applies (sound engine first, buds control optional).

- [ ] **Step 4: Run** `dotnet test` → all PASS.

- [ ] **Step 5: Commit** `docs: Buds Air 5 protocol spec and vector tests`

---

## After this plan

Phase 1's plan (tray app + live state + battery + noise modes + EQ presets) is written from `docs/protocol.md`. That's where `SendPolicy` widens, per spec §6.1: confirmed commands, with values inside realme Link's ranges.
