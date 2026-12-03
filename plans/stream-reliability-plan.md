# Streaming that just works: reliability plan

3 Dec 2026. Asher: "I can't get streaming working now. first it hanged on setup on obs (obs was open and streaming) then on go live it hanged on youtube. should be automatic and easy. ... I can't expect someone to pay for it in it's current state."

This plan comes from tonight's logs (HeatCaller's session log, OBS's log, the saved stream state) and a read of the code behind Set up OBS, Test the stream and Go live. No code is changed by it.

## 1. What happened tonight

| Time | What the logs show |
|---|---|
| 4:47 | Start the setup again (the temporary button): signed out, race video off, the saved YouTube stream forgotten. |
| 4:51 | Signed in to YouTube again. OBS closed its link to HeatCaller, then OBS was restarted (4:53). |
| 4:53, 5:21, 5:23 | Three runs of Test the stream (plus two at 4:37 and 4:41 before the reset). Each streamed about 2 minutes. **None passed.** None of the five test pieces ever got a YouTube video. One test waited 100 s just for OBS to start sending. |
| 5:25:07 | Go live made a **new** YouTube stream (the reset had forgotten the old one), put its key into OBS, and started OBS at 5:25:10. OBS connected to YouTube and sent frames. |
| 5:25 → 5:31+ | Tonight's piece still had **no YouTube video**, and `youtube-tonight.json` (tonight's broadcast record) **did not exist**. On a good night YouTube shows the stream about 11 s after OBS starts sending (`StreamStepHistoryMs.YouTubeShows`). |

What the logs **can't** say: what YouTube answered. HeatCaller writes nothing about YouTube's broadcast or stream state to its log. So whether YouTube never went live, ended the broadcast, or was never given one is unknown. The missing record file narrows it: HeatCaller deletes it when YouTube says the broadcast is over or gone (`YouTubeNight.cs` around lines 1358, 1374 and 1440).

Things that make tonight unlike a club's first night:
- The build was the unmerged `claude/stream-setup-start-again` branch.
- The reset forced a sign-out and a brand-new YouTube stream and key.
- OBS was sending through the **ExpressVPN** adapter (OBS log: "Interface: ExpressVPN TUN Driver").

Even so, findings F1 to F4 below are in the code for every club.

## 2. Findings

| # | Severity | Where | What the director sees | Confirmed? |
|---|---|---|---|---|
| F1 | High | `StreamNightFlow.TestTheStreamAsync` (2304), `StreamWiring.TestLines` (1540) | **Test the stream can't pass for a club signed in to YouTube.** It starts by letting go of tonight's broadcast (bug hunt 31 N4), so its stream goes to the club's YouTube stream with no broadcast on it. Two of its checks, "YouTube lets the video play" and "The club's pages are showing it", need a video id, and a piece only gets one when tonight's broadcast goes live (`OnYouTubeWentLive`). The test always runs out at 2 minutes and says it didn't pass. It also waits for a box ticked by hand ("YouTube Studio shows the picture"). Step 6 of the guide only ever ticks because a saved YouTube stream id counts as tested (`MainForm.StreamPage.cs` `Tested = ... || YouTubeReusableStreamId.Length > 0`). That is why "Test" was ticked at 5:25 without any test passing. | Yes: code, and five failed tests tonight |
| F2 | High | All of streaming | **When it stalls, nothing says why, and nothing is kept to find out afterwards.** The session log only has "The stream went live/stopped". No presses, run steps, refusals, or YouTube answers (broadcast lifecycle, which stream it's bound to, stream status and health) are logged. Tonight's hang can't be diagnosed from the logs. | Yes |
| F3 | High | `StreamNightFlow.GoLiveAsync` (1356) | **With OBS already streaming, Go live never checks which key OBS is sending to.** If OBS is streaming to the wrong key (an old stream, a key typed by hand, a new stream after a sign-in), YouTube's broadcast never gets the picture and Go live waits on "YouTube shows the stream". | Yes: code. Not shown to be tonight's cause, since OBS was restarted with the new key at 5:25 |
| F4 | Medium | `StreamNightFlow.SetUpObsAsync` (838) | **Set up OBS refuses while OBS is streaming**, even when the stream is HeatCaller's own test or a stray one nobody is watching. It says so on the OBS card and in a box, but the guide's step just stays undone. To the director this reads as "it hung". | Code yes. What Asher saw on screen isn't confirmed |
| F5 | Medium | The YouTube wait after Go live | The wait relies on YouTube's auto start alone (`enableAutoStart`). HeatCaller asks "is it live yet?" on a slowing schedule (quick, then once a minute, then every five) and never asks why not. YouTube's stream status (`noData`, `bad` health) would tell it. | Yes |
| F6 | Low, unproven | `ObsSetup.cs` (662) | In OBS's Simple output mode HeatCaller doesn't set the keyframe interval. OBS's log shows `keyint: 0` (auto). YouTube wants a keyframe every 2 s (4 s at most). Only Advanced mode gets told. | Setting yes; effect on YouTube unproven |
| F7 | Low | Upload check, OBS | A VPN carries the stream and the speed check through the tunnel. Nothing warns about it. | Yes (OBS log) |
| F8 | Structural | `StreamNightFlow.cs` (3,450 lines), `YouTubeNight.cs` (2,010) | Eight bug hunts on streaming have each added a guard (`_testOwnStream`, `_stillBoundId`, `_endOnceStarted`, `_stoppedVideo`, ...). Each fix is right on its own, but the flow is now a web of flags that no one can hold in their head, and each new fix risks the next stall. | Yes |

## 3. The plan

Goal for a paying club: **Turn it on → Sign in with YouTube → Go live, in under 3 minutes and about 5 clicks, on a PC that has never streamed. Every wait has a limit, and every stop says what to press.**

### Phase 0: a flight recorder (first, about a day)

Without it, the next hang is as hard to explain as tonight's.

- Log every Stream page press, each run step's start, end and stop (with its words), and every refusal.
- Log every change in YouTube's answers: the broadcast's lifecycle (`created`, `ready`, `testing`, `live`, `complete`), which stream it's bound to, the stream's status (`active`, `inactive`, `noData`) and its health. Also log OBS's output state, and whether the key in OBS matches the club's stream. Keys are never written in full.
- Put it in the session log with a `[stream]` tag, and make sure Save Support Info carries it.
- Test: a run with a fake YouTube writes the expected lines; no key appears in full.

### Phase 1: a test that can pass, by itself (about a day)

- For a signed-in club, the test asks YouTube about the **club's stream** (`liveStreams.list`: `streamStatus` and `healthStatus`) instead of waiting for a video id. "YouTube is getting the picture: good" ticks it. No broadcast is made, nothing goes public, and no box is ticked by hand.
- "The club's pages show it" moves to Go live's own checks, where there is a video to show.
- Keep the hand-ticked box only for clubs that paste a link each night.
- Step 6 ticks only on a passed test, never just because a stream id is saved. A club that was already streaming keeps its tick through a one-time migration.
- Expected: a test passes in about 20 s.

### Phase 2: Go live never waits blind (about two days)

1. **Always check OBS's key, streaming or not.** If OBS is streaming to a different key and nothing is live tonight, stop OBS, put the club's key in and start again, saying so in one line. If something is live, ask first.
2. **After OBS starts sending, ask YouTube about the stream every 3 s.**
   - `noData` after 20 s: "YouTube isn't getting the picture from OBS." Then the reason (key, network, VPN) and one button.
   - `active` but the broadcast isn't live after 30 s: HeatCaller moves the broadcast live itself (`liveBroadcasts.transition`), instead of waiting on YouTube's auto start.
3. **Hard limit of 90 s** with a specific reason and one button: no endless "waiting for YouTube".
4. A broadcast YouTube ended or deleted is replaced in the same press, and the log says so (Phase 0).

### Phase 3: Set up OBS doesn't refuse what it can fix (half a day)

- When OBS is streaming and nothing is live tonight (a test, or a stream started in OBS), Set up OBS stops the stream and carries on. When something is live, it asks.
- Every refusal and stop shows on the guide's own "Now:" line, where the director is looking, as well as on the OBS card.

### Phase 4: defaults that suit YouTube (half a day)

- Set up OBS sets keyframes to 2 s in Simple output mode too. That needs checking: OBS exposes it through the encoder settings file or `SetProfileParameter`.
- Warn once when the stream goes out through a VPN adapter: "Your stream goes through ExpressVPN. If YouTube stutters, turn the VPN off for race night."

### Phase 5: prove it on clean machines (a day, repeated each release)

- A fresh Windows user, a fresh YouTube channel (live streaming enabled 24 h before) and OBS not installed: count clicks and time from Turn it on to live, and log every stall.
- The same with OBS already open and streaming, signed in on another channel, with a VPN on, and with the camera unplugged.
- Record the results in `plans/`. A release doesn't ship streaming changes without this pass.

### Phase 6: one state machine (after Phases 0 to 3, a week)

Replace the flags in `StreamNightFlow` and `YouTubeNight` with one night state (`Off`, `Ready`, `KeyChecked`, `ObsSending`, `YouTubeReceiving`, `Live`, `Ending`, `Ended`, `Stuck(reason)`). Each move is logged by Phase 0, and each state has one timeout and one way out. The bug hunts' regression tests become tests of moves between states. This is the change that stops the next eight hunts.

## 4. Before anything else

- **Tonight's stream is still a live repro.** OBS has been sending since 5:25 with no video attached. Before stopping it, a screenshot of the Stream page (the YouTube row and the line under the buttons) and of YouTube Studio's live dashboard would show what YouTube thinks is going on.
- Asher decides the order. Phases 0 to 2 are the ones a paying club notices.
