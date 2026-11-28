# EasyLap / Robitronic serial ("the blue box"): will it work? (plan, 27 Nov 2026)

## Status (27 Nov 2026): steps 1-8 BUILT on `claude/easylap-serial-start`, still Beta

Asher: "the blue box is an older usb version. build what we have now and mark it as beta". So the blue box is
not a 9-pin serial box. An older USB EasyLap either shows up as a COM port, and then this serial path
is how HeatCaller reads it, or it uses a different USB chip from the CP2110, and then neither path finds it.
Built: the start command on every connect, resent after 5 s of silence; its `00` answer taken quietly;
heartbeat watched (TimingWatch, Mission Control); the practice decoder waits for the command; a
clearer 10-second message; and **Direct EasyLap Decoder (USB)**'s "No CP2110 device found" now points an
older box to **EasyLap / Robitronic Serial (Beta)**. Tests: `EasyLapSerialStartTests.cs`. The label keeps
"(Beta)" until the blue box has run an evening.

**For the test evening with the blue box:** first look in Device Manager. Under **Ports (COM & LPT)** →
choose the serial entry and that port. Under **Human Interface Devices** with a different chip →
send its USB VID/PID (Device Manager → Properties → Details → Hardware Ids) so the USB entry can be taught it.

Planned against main at e4c158dc.

## The worry

Asher: "I'm concerned that easy lap serial won't work. I think that's the blue box."

**EasyLap / Robitronic Serial (Beta)** was built on 1 Nov 2026 (decoder-support-plan step 5) on a guess:
the USB EasyLap is a 38400 8N1 UART stream wrapped in HID, so a serial box probably sends the same
bytes. It has never been connected to a real serial box. The only test is rehearsal 3's USB capture
replayed through the serial path, and that only shows the framer works on that capture.

## What the one published description says

The Flip Side Racing lap-counter wiki, page "RobitronicSerial" (archived copy, 9 May 2021, page last
edited about 2010): https://web.archive.org/web/20210509231432/http://www.flipsideracing.org/projects/fslapcounter/wiki/RobitronicSerial

- 38400 baud, 8 bits, no parity, 1 stop bit. **Same as ours.**
- **After opening the port the PC must send `03 B9 01`.** The box answers `00` and only then starts
  sending laps and time packets.
- No delimiter: each packet starts with its own length.
- Pass: `0D BD 84 1E 08 00 00 E7 36 00 00 55 F9`: length, a byte the page calls a checksum, type `84`,
  car id, `00 00`, clock in ms little-endian, hits, strength. **Same layout as the USB unit's**, and it
  passes the framer's out-of-step checks (`00 00` in bytes 5-6).
- Time packet about once a second: `0B 5C 83 9B 3A 00 00 14 D0 01 02`. Ours end `14 D0 01 03`, so this is
  likely a different unit or firmware with the same framing.

The second byte is not a simple checksum. None of seven sum/XOR variants matched the 896 messages in
rehearsal 3's capture plus the two wiki samples (scratch check, 27 Nov 2026). Leave it unchecked, as now.

How sure we are: this is one hobbyist's page about "the Robitronic lap counter". Nothing yet ties it
to the box Asher calls the blue box. It is the only description found, and it agrees with our USB
capture on everything it covers.

## What is wrong with HeatCaller today

| # | Gap | Where | What the room would see |
|---|---|---|---|
| 1 | **The start command is never sent.** `EasyLapStreamProtocol.Greeting` is empty. | `HeatCaller.Timing/DecoderProtocols.cs`, `EasyLapStreamProtocol` | Connected (green), then "Nothing has come from ... in 10 seconds". No laps all night. Very likely the whole problem. |
| 2 | The practice decoder streams without being asked, and `SimulatedLink.Send` ignores what is sent. | `HeatCaller/StreamDecoderClient.cs` `SimulatedLink`; `HeatCaller.Timing/DecoderSimulator.cs` | Why the tests passed. Nothing checks that the start command is sent. |
| 3 | **No warning when the box goes quiet mid-race.** `HeartbeatsExpected` is true only for the USB EasyLap. | `HeatCaller/MainForm.TimingWatch.cs:192` | A serial box that loses power or its cable during a heat: Race Control simply stops getting laps. The USB box would say so after 5 s. |
| 4 | **A box that is power-cycled stays dead.** The COM port (usually a USB adapter) stays open, so no reconnect runs and the start command is never sent again. | `StreamDecoderClient.Run` | After a power blip, laps stop until someone presses Disconnect and Connect. |
| 5 | The 10-second "nothing heard" line gives generic advice. | `StreamDecoderClient.cs` ~line 254 | Doesn't say what to check for this box: power, its serial cable, the adapter, the COM port. |
| 6 | The `00` reply to the start command shows as "Skipped 1 byte(s) to resynchronize". | `EasyLapFramer` | A harmless but alarming console line on every connect. |

Fine as it is: car ids. The serial layout is the same as USB, so transponders read as the same six hex
digits (`84xxxx`; the `84` is the packet type) and a club's driver list works on either box.

## Build with no box (one branch, `claude/easylap-serial-start`)

1. **Send `03 B9 01` on connect** for `DecoderConnection.EasyLapSerial`: set `Greeting`. Reconnects get
   it too, because `Run` sends the greeting on every connect. It lands in the raw capture as `sent:`.
2. **Accept the `00` answer quietly.** When the very first byte after connecting is `00`, the console
   says "The decoder answered the start command" instead of a skip line. Framing is otherwise unchanged.
3. **Resend after silence.** On the serial EasyLap, when the box has talked before and then nothing
   arrives for 5 s, send `03 B9 01` again, at most once every 5 s, and log it. Only on silence: nobody
   knows whether resending mid-stream is safe. A box that restarts resets its clock, and the clock map
   already reports that ("If the decoder restarts, the console says so").
4. **Quiet warning for the serial box too:** `HeartbeatsExpected` true for `EasyLapSerial`, and feed its
   time packets to `TimingWatch.Heartbeat` as the USB client's are. Check the Mission Control
   **Heartbeat** tile and the docs line "Only the EasyLap sends a heartbeat".
5. **Make the practice decoder behave like the box:** the simulated serial EasyLap sends nothing until it
   receives `03 B9 01`, then answers `00` and starts. It goes quiet again when asked to restart, for the
   resend test.
6. **Clearer "nothing heard" line** for this decoder: "Check the box has power, its serial cable and
   USB adapter are plugged in, and this is the adapter's COM port."
7. **Tests** (`EasyLapSerialStartTests.cs`): the greeting bytes; the simulator stays silent without
   them; the first `00` is accepted and a later `00` is still framed as now; silence on a live link
   resends, a link that never talked doesn't, and resends are rate-limited; heartbeats expected for
   the serial box; rehearsal 3 replay unchanged.
8. **Docs:** `website/docs/timing/decoders.md`, Beta decoders section: the start command, the
   cable/adapter note, and the heartbeat line. Release notes entry.

Then `check.cmd`, ALL GREEN.

## What only a real box can settle

- That the blue box is this model: a 9-pin serial plug, no USB, and it really does wait for `03 B9 01`.
- Cable and adapter: does it need a straight-through or a null-modem (crossed) cable? Use an FTDI-chip
  USB-serial adapter. Cheap Prolific clones are unreliable on Windows 11.
- Whether raising DTR and RTS (we do, for the I-Lap) upsets it. If so, make it a per-decoder setting.
- Whether resending the start command mid-stream is harmless.

**The test evening:** connect it, look for `sent: 03 b9 01`, the `00` and the first time packets in
`decoder-raw-easylap-serial-*.log`. Drive two cars for a practice beside the club's usual timing.
Pull the box's power once and check it comes back on its own. Keep the capture as
`HeatCaller.Tests/Captures/easylap-serial-*.log` and replay it in a test, as rehearsal 3 is. Only then
drop "(Beta)" from this one.

**If no box can be borrowed:** ship steps 1-8 anyway, since they can't make things worse (today it
almost certainly hears nothing). Ask the first beta club with a serial box to send the raw capture from
**Save Support Info**.

## Open questions for Asher

1. Does the blue box have a 9-pin serial plug and no USB? Is it the one you already test with over USB,
   or a different box?
2. Can you get one for an evening, and the club's usual software to run alongside?
