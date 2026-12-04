# Streaming on a clean machine: the release checklist

Phase 5 of [stream-reliability-plan.md](stream-reliability-plan.md), 3 Dec 2026. A release with streaming changes doesn't ship until every run below has been done once and written up under **Results**.

The goal it checks: **Turn it on → Sign in with YouTube → Go live, in under 3 minutes and about 5 clicks, on a PC that has never streamed. Every wait has a limit, and every stop says what to press.**

## Before each run

- A Windows user that has never run HeatCaller: no `%APPDATA%\HeatCaller` or `%LOCALAPPDATA%\HeatCaller`.
- A YouTube channel with live streaming turned on at least 24 hours before. YouTube makes a new channel wait a day.
- Google's sign-in only lets in the test users of HeatCaller's Google project while it is in Testing (asher@heatcaller.com today). Any other channel goes through the paste-a-link run (run 7) until Google has verified the project.
- A stopwatch, and a tally for clicks (every press in HeatCaller, OBS, the browser and Windows counts).
- Afterwards, press **Save Support Info...** (the **Backup & Restore** page) and keep the zip. The `[stream]` lines in its console log tell the whole run.

## What to write down for every run

| | |
|---|---|
| Clicks | from **Turn it on** to the stream showing live |
| Time | the same, by the stopwatch |
| Each stall | anything that took over 10 s with nothing changing, or a box that wasn't clear: what it said, and what was pressed to get past it |
| The `[stream]` lines | does each stall show in them? A stall that isn't in the record is itself a finding |
| Passed? | under 3 minutes and about 5 clicks, with no stall that needed knowing what to do |

## The runs

1. **The first night.** OBS not installed. Install HeatCaller, open the **Stream** page, follow **Set up streaming** from step 1. The Camera and OBS row should say "OBS isn't installed on this laptop. It's free from obsproject.com: press Get OBS." and carry on once OBS is installed.
2. **OBS installed, never opened.** As 1, with OBS installed fresh and never started.
3. **OBS open and streaming already** to some other key or service. Go live should restart OBS with the club's key, saying so in one line (phase 2). Set up OBS should stop the stray stream and carry on (phase 3).
4. **OBS signed in to another YouTube channel** in its own Stream settings (Service: YouTube, Connect Account). Go live should still put the club's key in.
5. **A VPN connected** (ExpressVPN, or any). Go live and Test the stream should name it once (phase 4). Then the same with the VPN disconnected: the line must not show.
6. **The camera unplugged**, then plugged back in during the run.
7. **Paste a link each night** (not signed in). Follow the guide with **Paste a link each night instead**. Test the stream should ask for the "YouTube Studio shows the picture" tick, and the night's link should be pasted into the piece.
8. **OBS on a second PC.** OBS on another PC on the same network. Go live should show the key to paste, then carry on with the next press.
9. **A second night.** Close HeatCaller, open it again the next day (or after 6am), press **Go live** only. It should go live in one click.

## Checks held from the build (do these on the first run they fit)

| From | Check | Fits run |
|---|---|---|
| Phase 1 | Signed in, **Test the stream** with nothing live passes in under a minute, and the record shows `[stream] YouTube stream …: active`. If it says "YouTube isn't getting the picture" while YouTube Studio shows the picture, the test's YouTube check is wrong and must go back to the tick box. | 1, 9 |
| Phase 2 | Go live: the record shows either the broadcast going live by itself, or `HeatCaller moves it live.` followed by the broadcast going live or a refusal line. A refusal means moving it live by hand doesn't work with auto start: take it out. | 1, 3, 9 |
| Phase 2 | With OBS streaming to an old key (run 3), the YouTube light goes red with "YouTube isn't getting the picture from OBS" if Go live didn't fix the key. | 3 |
| Phase 4 | In OBS, Service: YouTube - RTMPS with the club's key, stream a minute: does OBS's log say `keyint: 120` (60 fps) or `60` (30 fps), and does YouTube Studio stop warning about keyframes? If yes, HeatCaller should push that service instead of Custom. | any |
| Phase 4 | With the VPN off, no VPN line. | 5 |

## Results

Nothing run yet. Copy this table for each release.

| Run | Date | Release | Clicks | Time | Stalls (and whether the record showed them) | Passed? |
|---|---|---|---|---|---|---|
| 1 | | | | | | |
| 2 | | | | | | |
| 3 | | | | | | |
| 4 | | | | | | |
| 5 | | | | | | |
| 6 | | | | | | |
| 7 | | | | | | |
| 8 | | | | | | |
| 9 | | | | | | |
