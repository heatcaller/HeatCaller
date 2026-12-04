# Streaming that just works: reliability plan

3 Dec 2026. Asher: "I can't get streaming working now. first it hanged on setup on obs (obs was open and streaming) then on go live it hanged on youtube. should be automatic and easy. ... I can't expect someone to pay for it in it's current state."

This plan comes from tonight's logs (HeatCaller's session log, OBS's log, the saved stream state) and a read of the code behind Set up OBS, Test the stream and Go live. No code is changed by it.

## 1. What happened tonight

| Time | What the logs show |
|---|---|
| 4:45 | Start the setup again (the temporary button): signed out, race video off, the saved YouTube stream forgotten. (The log shows the stream mix going off at 4:45:28.) |
| 4:51 | OBS closed its link to HeatCaller at 4:51:22 and wasn't running again until 4:53:15. Who closed it isn't logged. Signed in to YouTube again (the sign-in file was written at 4:51:50). |
| 4:53, 5:21, 5:23 | Three runs of Test the stream (plus two at 4:37 and 4:41 before the reset). Each streamed about 2 minutes. **None passed.** None of the five test pieces ever got a YouTube video. |
| by 5:25:07 | Go live made a **new** YouTube stream (the reset had forgotten the old one), put its key into OBS, and started OBS at 5:25:10. OBS connected to YouTube and sent frames. |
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
| F4 | Medium | `StreamNightFlow.SetUpObsAsync` (838) | **Set up OBS refuses while OBS is streaming**, even when the stream is HeatCaller's own test or a stray one nobody is watching. It says so on the OBS card and in a box, and the guide's step stays undone. A box should have appeared, so this may not be the "hang". Other candidates: the upload speed check that runs before Set up OBS (`MeasureUploadIfNeededAsync`, through the VPN tonight), or OBS being closed and reopened between 4:51 and 4:53. | Code yes. What Asher saw isn't confirmed |
| F5 | Medium | The YouTube wait after Go live | The wait relies on YouTube's auto start alone (`enableAutoStart`). HeatCaller asks "is it live yet?" on a slowing schedule (quick, then once a minute, then every five) and never asks why not. The page does stop waiting after 60 s (`StreamRun.YouTubeShowsLimit`), but only to say "YouTube hasn't shown the stream yet. Check YouTube Studio.": no reason and no button. YouTube's stream status (`noData`, `bad` health) would give the reason. | Yes |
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
3. **Replace the 60-s dead end** ("Check YouTube Studio") with the reason YouTube's own status gives, and one button.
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

## 4. Lookback on this plan (3 Dec 2026)

What the first draft got wrong, now corrected above:
- The reset was at 4:45, not 4:47. The sign-in time is the sign-in file's time, not a logged event.
- "One test waited 100 s for OBS": that figure is in the step history, which keeps the last five runs of any night. It can't be tied to tonight, so it's gone.
- The YouTube wait isn't endless. It stops at 60 s with "YouTube hasn't shown the stream yet. Check YouTube Studio." The fault is that this gives no reason and no way on.
- Set up OBS's refusal comes with a box, so it may not be what looked like a hang (F4 now lists the other candidates).

What it missed:
1. **A paying club can't sign in with YouTube at all yet.** HeatCaller's Google project is in **Testing**, with asher@heatcaller.com as its only test user. Anyone else is refused at Google's sign-in, and even Asher's sign-in lapses after 7 days in Testing. The YouTube permission is a sensitive scope, so leaving Testing needs Google's verification (privacy wording, a demo video, then review). **This is the first blocker for selling streaming**, ahead of every phase above, and only Asher can do it.
2. **So, today, every club but Asher's pastes a link each night.** That path needs the same care: the hand-ticked test box, pasting the link, and what Go live says while it waits. Phases 1 and 2 must cover it, not just sign-in.
3. **The YouTube allowance is shared by every club.** All clubs signed in through HeatCaller's project share one daily allowance of 10,000 units. Making, binding, moving and updating a broadcast cost 50 units each; asking about a stream costs 1. Phase 2's asking every 3 s is cheap per club, but the plan needs a per-night budget per club and a request to Google for more, which also takes a review.
4. **Phases 1 and 2 rest on two YouTube behaviours nobody has tried:**
   - whether `liveStreams.list` says "active" for a stream with no broadcast bound to it;
   - whether HeatCaller can move a broadcast live itself when it was made with `enableAutoStart`.

   Both need a half-day trial against the real API before either phase is built.
5. **My temporary button caused part of tonight.** It forgets the club's YouTube stream, so each press makes a new stream and key, leaves the old stream on the channel, and makes OBS's key wrong until Go live puts the new one in. It should forget only that the test passed, keep the stream, and never ship.
6. **Phase 5's list left out** OBS on a second PC, OBS not installed at all, and the paste-a-link path.
7. **Phase 6 (a week) is optimistic** for about 5,500 lines carrying eight bug hunts' worth of regression tests. It should be planned only once Phases 0 to 2 show where the stalls really are.
8. **Not asked at first:** which Google account was signed in tonight. Asher confirmed asher@heatcaller.com, the project's test user, signed in fresh at 4:51. So the Testing state didn't cause tonight's hang; it blocks every other club.

## 5. Before anything else

- **Tonight's stream is still a live repro.** OBS has been sending since 5:25 with no video attached. Before stopping it, a screenshot of the Stream page (the YouTube row and the line under the buttons) and of YouTube Studio's live dashboard would show what YouTube thinks is going on.
- Asher decides the order. Phases 0 to 2 are the ones a paying club notices.

## 6. Build log (Build IT, from 3 Dec 2026, branch `claude/stream-reliability`)

### Phase 0 lookback

Built: `StreamJournal` writes `[stream]` lines to the session log, which Save Support Info already carries. It records every Stream page press, every run step and its words, every box and question with the answer, the cards' words, every YouTube call that failed, each change in what YouTube says about a broadcast or stream, the night record's state, the test's lines and Go live's OBS key check. A line is written only when what it says changed. Keys show only their first four characters and their length.

Found and fixed in the lookback:
- **Noise from old broadcasts.** The open-broadcasts list reads up to 50 of the channel's broadcasts, finished ones included, and each one wrote a line the first time. A finished broadcast this run never saw is now left out. One seen live and then ended is still written.
- **OBS's own state wasn't recorded.** The plan asked for OBS's output state, but only Go live's key check said whether OBS was streaming. `ObsLink` now writes a line when OBS connects or drops, starts or stops streaming, starts reconnecting, or starts recording. Bytes and frames, which change every second, are not part of it.
- Checked, nothing to fix: no key reaches a logged line (`ShowStreamKey` and `AskForClubStreamKey` aren't logged, and refusals carry Google's reason code only). In tests the sink is the session log, which writes nothing unless the app started it.

Left: the plan's "a run with a fake YouTube writes the expected lines" is covered piece by piece (the parsers, the step and key-check lines, and source pins for each hook), not by one end-to-end fake run. A fake run of Go live needs the screen, OBS and YouTube all faked, which is Phase 6's work.

Tests that fail on `main` too, not touched: `ListenStreamTests.An_announcer_line_is_off_air_unless_it_was_cleared`, `AppMotionTests.Focus_reads_the_switch_the_stream_page_reads`.

### Phase 1 lookback

Built: signed in, **Test the stream** gets the club's YouTube stream (made if there's none) and, with OBS on this PC and not streaming, puts its key in OBS. Once OBS's bytes grow, it asks YouTube about that stream every 4 s or so, at 1 unit a time. "active" passes. 40 s of sending without it fails, saying OBS may have another key or a VPN may be in the way. There's no box to tick and no broadcast. "Plays on phones" is replaced by "Online publishing is on". Step 6 ticks only on a passed test or a real night's video. A one-time carry-over keeps the tick for a club that already had a saved stream. **Start the setup again** now keeps the club's stream (plan lookback item 5).

Found and fixed in the lookback:
- **Test anyway.** When YouTube gave no answer at the press and the director said Test anyway, the first build still went to YouTube for the club's stream, could wait on it, and dropped the checks that path needs. It broke `BugHunt32_NL2_Stop_after_test_anyway_ends_tonights_broadcast_on_youtube`. That test now keeps the old checks (the box and tonight's link), and the box shows only then (`ShowStudioTick`).
- **Only pure tests at first.** Added two whole runs against a fake OBS and a fake YouTube: one passes by itself once YouTube says "active", without making a broadcast; one says why when YouTube never does.
- **Docs.** The user guide's Test the stream list described the box for everyone and carried a TODO about this very gap. It now has the signed-in list and the paste-a-link list. Release notes added.
- **A test that failed only because of where I built.** `BugHunt17_RestoredSettingsTests` looks for `HeatCaller.sln` above the test files, and the Phase 0 build folder sat above it at the repo root. Building in `HeatCaller/.art-p1` passes it.

Changed from the plan: **the spike was not run.** The plan wanted half a day against the real API, to learn whether `liveStreams.list` says "active" for a stream with no broadcast bound. Google's reference says `streamStatus` "active" means YouTube is receiving the stream's data, with nothing about a broadcast. So I built on that and logged every answer (Phase 0), rather than create things on Asher's channel.
- **Held for Asher: one real signed-in test.** Press Test the stream with nothing live. The session log should show `[stream] YouTube stream …: active`, and the test should pass in under a minute. If it says "YouTube isn't getting the picture" while YouTube Studio shows the picture, the assumption is wrong, and the check needs the paste-a-link box back for signed-in clubs.

Left: "The club's pages show it" was meant to move into Go live's own checks. Go live has no such check yet, so it goes to Phase 2.

### Phase 2 lookback

Built:
1. **Go live reads OBS's key while OBS streams.** If OBS is on this laptop, its key could be read and it isn't the club's, OBS is stopped (waiting up to 10 s), given the club's key and started again, with one line saying so. If a real piece of tonight's stream is already out on YouTube, Go live asks first. With OBS on another PC, or the key unreadable, it carries on as before.
2. **The wait asks YouTube about the club's stream.** Once OBS is seen sending, the night asks every 3 s for 3 minutes, about 60 units of the day's allowance per Go live. After 20 s of "not active", the YouTube light goes red with the reason and what to press: Go live again, which now fixes a wrong key. When YouTube has the picture and the broadcast is still ready, created or testing after 30 s, HeatCaller moves it live itself (`liveBroadcasts.transition`, 50 units), once per broadcast. A refusal is logged and the wait goes on.
3. **The minute's end** gives what YouTube says, or "HeatCaller keeps asking, and moves it live itself once YouTube gets the picture", not "Check YouTube Studio".
4. A broadcast YouTube ended or deleted was already replaced on the next Go live (bug hunts 30 and 31). Phase 0 now logs it.

Found and fixed in the lookback:
- **OBS already streaming before Go live, the night it hung, would not have been watched.** The night only learns OBS is sending when the flow sees OBS *begin* to stream. OBS streaming all along never began, so nothing looked at the stream. A wait that isn't watching yet is now told too.
- **The red words stayed** when the look that saw the picture arrive also moved the broadcast live. They're now cleared on any look that says active.
- **Asking during an outage.** `BugHunt26 After_an_outage_obs_beginning_to_stream…` caught the stream look spending sends while YouTube wasn't answering, past the backoff the live check keeps to. It now waits until YouTube answers again.
- **Only pins for the restart.** Added two whole Go live runs against a fake OBS already streaming. One has another key: OBS is stopped, then given the club's key, then started, in that order. One has the club's key: OBS is left alone.

Changed from the plan:
- **Held for Asher: moving a broadcast live is unproven on the real API.** The plan lookback listed it as an untried behaviour, since the broadcast is made with `enableAutoStart`. It's built to be harmless if YouTube refuses: tried once, logged, and the auto start still applies. The first real Go live will show `[stream] … HeatCaller moves it live.` followed by either the broadcast going live or a refusal line.
- **Paste-a-link clubs** have no YouTube to ask, so their wait is unchanged. That path's weak spot is pasting the link, which Phase 1 kept, and Phase 5 covers it on a clean machine.
- **"The club's pages show it"**, moved here from Phase 1, is already the **Phones** light once a piece has its video, so no new check was added.

### Phase 3 lookback

Built: **Set up OBS** pressed by the director, from its button or the guide's step, no longer refuses while OBS streams. If the stream isn't tonight's race on YouTube (a test, or one started in OBS), it's stopped, with one line saying so, and setup carries on. If it is, Set up OBS asks first, since setup stops it for about a minute; a no leaves it streaming. Go live's own Set up OBS still never stops a stream. While the guide shows, a run that stopped, or left a step to the director, puts its reason on the guide's line ("Stopped: …", "Your turn: …") for a minute, where the director is looking.

Found and fixed in the lookback:
- **HeatCaller's own recording.** With "Record on this PC too", HeatCaller stops its recording just after the stream stops, so OBS still read as recording and Set up OBS refused anyway. It now waits up to 5 s for that recording to stop. A club's own recording still refuses, as before. This is pinned in the source, not run, because the fake OBS doesn't model a recording that stops by itself.
- An old pin (`BugHunt26 Hunt26_23`) quoted the button's call word for word. Updated: the order it guards, the no-address check first, is unchanged.

Left: Test the stream can't overlap Set up OBS, because long runs go one at a time (bug hunt 28), so a test's own stream can't be stopped by it. The other candidates for the night's "hang on setup" (the upload check over the VPN, OBS reopened 4:51 to 4:53) now show up in the Phase 0 record if they happen again.

### Phase 4 lookback

Built: **a VPN is named.** `VpnCheck` looks at the laptop's network adapters when Go live or Test the stream is pressed. If one belongs to a connected VPN, the Camera and OBS row says once a run, and the record notes: "The stream goes out through ExpressVPN. If YouTube stutters or gets no picture, turn the VPN off for race night." HeatCaller never turns a VPN off.

Found and fixed in the lookback, by checking the rule against this laptop with ExpressVPN connected: the first rule wanted a default gateway on the VPN's adapter. ExpressVPN has none. It takes the traffic with two half routes, `0.0.0.0/1` and `128.0.0.0/1`, over the "ExpressVPN TUN Driver", which reads Up. So the rule missed the very VPN it was written for. Now an adapter with a VPN's name counts when it is up. A tunnel with no VPN name still needs a gateway, so Windows' own tunnels (Teredo) stay out. A test now uses the adapter exactly as read here.

**Changed from the plan: 2-s keyframes in Simple mode is held.** The plan said this "needs checking". Building it showed it can't be done the way the plan thought: OBS's Simple output mode has no keyframe setting at all, so there is nothing for `SetProfileParameter` to set. In Simple mode the keyframe interval comes only from the streaming service's recommendation. Choosing OBS's own "YouTube - RTMPS" service gives YouTube's 2 s. HeatCaller pushes a Custom server, which recommends nothing, hence `keyint: 0` (auto) in OBS's log. The fix would be to push the YouTube service with the club's key instead of Custom. That changes what the key check compares (OBS lists YouTube's server as `rtmps://a.rtmps.youtube.com:443/live2`), and a wrong service name would stop the stream outright, which is worse than auto keyframes. So:
- **Held for Asher: one try on real OBS.** In OBS, choose Service: YouTube - RTMPS with the club's key, stream for a minute, and check OBS's log says `keyint: 120` (60 fps) or `60` (30 fps) and YouTube Studio stops warning about keyframes. If both hold, switching the push to that service is a small change with tests. F6 is still unproven as a cause of trouble.

Left: if ExpressVPN's adapter stays Up while the VPN is disconnected, the line would show when it shouldn't. That couldn't be checked without turning Asher's VPN off. It's said once, on the OBS card, so the harm is small. **Held for Asher:** with the VPN off, press Test the stream and check the line isn't there.

### Phase 5 lookback

Built: [stream-clean-machine-checklist.md](stream-clean-machine-checklist.md). It has nine runs: the six the plan named, plus the three its lookback added (OBS not installed, OBS on a second PC, paste a link). It also has what to write down for each run, a table of the checks held from Phases 1, 2 and 4 saying which run each fits, and a results table per release. The rule that no release with streaming changes ships without the pass is written at its top.

Found and fixed in the lookback, checking the checklist against the code:
- It said HeatCaller "offers OBS's download". The row actually says "OBS isn't installed on this laptop. It's free from obsproject.com: press Get OBS." The run now quotes that, so the tester knows what to expect.
- The support button is **Save Support Info...**, with the dots, on the **Backup & Restore** page.
- Added a column that asks whether each stall showed in the `[stream]` record, so the runs check Phase 0 as well as the flow.
- A second night (run 9) wasn't in the plan's list. It's the night a paying club repeats every week: Go live should be one click.

**Held for Asher: every run.** They need a fresh Windows user, a fresh YouTube channel (live streaming turned on 24 hours before), OBS installed or not, a VPN and a second PC. None of that can be reached from here, and a run makes real broadcasts on a real channel. Google's sign-in also lets in only the Google project's test users until it's verified (plan lookback item 1), so the runs on any channel but asher@heatcaller.com's go through run 7.

### Phase 6: groundwork only (not built), and its lookback

**Why it wasn't built.** The plan's own lookback (item 7) says Phase 6 "should be planned only once Phases 0 to 2 show where the stalls really are". Phases 0 to 2 are built now, but they haven't run on a real night, so no `[stream]` record shows a stall yet. Building the state machine now would mean rewriting about 5,800 lines and the code under 1,035 streaming regression tests on guesses, just before the first nights that could prove or disprove Phases 1 and 2. That is the risk the lookback warned about, so the build stops at the groundwork.

**The groundwork: what the state machine would replace.** Today the night is spread over `YouTubeNightState` (Off, Scheduled, Preparing, WaitingForLive, Live, Ended, Failed, QuotaGone) plus these fields:

| Field | Class | What it remembers | Proposed state it folds into |
|---|---|---|---|
| `_testing`, `_testOwnStream`, `_testUnchecked`, `_testStop` | flow | a test is running, started OBS, went ahead without YouTube | `Testing(ownStream, checked)`, a state of its own beside the night's |
| `_stoppedVideo`, `_endedVideo`, `_endOnceStarted`, `_stillBoundId` | flow, night | which broadcast Stop ended, which YouTube ended, one to end once it starts, one still holding the stream | `Ending(id, once started)` and `Ended(id, by whom)` |
| `_obsWasSending`, `_sendingSince` (phase 2) | flow, night | OBS seen sending during the wait | `ObsSending(since)` |
| `_waitingSince`, `_lastLiveCheck`, `_askFresh`, `_freshAskAt`, `_lastStreamCheck`, `_movedLiveId` (phase 2) | night | the wait for live and its asking | `YouTubeReceiving` / `WaitingForLive(since, moved)` |
| `_liveAt`, `_healthChecked`, `_poorHealthAt`, `_healthWords`, `_lastViewers` | night | live and its health | `Live(since, health)` |
| `_saidTryLater`, `_quotaGoneSeenUtc` | night, flow | YouTube not answering, allowance gone | `Stuck(reason)` |
| `_keyShownForStream`, `_refusedWith`, `_stopsGoneAhead`, `_stopTryingAsked` | flow | Go live's own run | stay with the run (`StreamRunTracker`), not the night |
| `_topTailWanted`, `_following`, `_standInCamera`, `_standInAwaitingPicture`, `_vpnSaid` | flow | scenes, camera and notes | not night state; stay as they are |

So about 20 of the fields are the night's state in pieces, and the rest belong to a run or to OBS's scenes. The state machine is smaller than "every flag".

**What the first real nights decide.** Read the `[stream]` lines of the first three streamed nights (Save Support Info...). If every stall sits at one move (most likely `ObsSending` to `YouTubeReceiving`, which Phase 2 now watches), a small state machine for that wait alone is the next step. If the stalls are spread across the night, the whole machine as the plan describes. **Held for Asher:** which of the two, once the records exist.

Lookback on this phase:
- The plan's estimate of "a week" was already doubted in its lookback. The table shows the real size: about 20 fields, two classes, and 1,035 tests whose words would be checked against new states. A week is optimistic for all of it and about right for the wait alone.
- Phases 1 to 3 each added a field (`_sendingSince`, `_lastStreamCheck`, `_movedLiveId`, `_vpnSaid`), which is the pattern F8 warned about. They are in the table so the state machine takes them in rather than adding to the web.

### Final lookback (all phases)

The whole app suite ran once all six phases were in: 13,115 passed, 2 failed. Neither failure was in a stream test, and both are fixed:
- **An empty strip at the top of the Stream page during setup.** The setup commits before Phase 0 (the header steps aside, Be right back hidden) hid every button in the header's row, but left the row itself showing, squeezed to no height. `LayoutTests.EveryPageFitsAtEverySize` caught it at every screen size. It came from the work just before this plan, not from the phases. The row now hides when none of its buttons shows.
- **The record's broadcast times had no date.** Phase 0 wrote "live since 23:15:04Z", which the rule against fixed clock times refuses, and which can't be placed in a log read the next day. They're now the whole UTC time: "live since 2026-12-03 23:15:04Z".

Checked across the phases, nothing to fix:
- The phases' new words are plain, name the button to press, and are in the user guide and the release notes.
- No key reaches the record. Phase 2's restart line and Phase 4's VPN line carry no key.
- The relay is unchanged, so nothing needs deploying.
- Each phase's YouTube asking is counted against the day's allowance: Test the stream about 10 units, Go live's watch about 60, and a move to live 50 once. A night stays well inside the 10,000.

What the build didn't reach. **Held for Asher**, in the order they're worth doing:
1. One signed-in **Test the stream** with nothing live (Phase 1). It decides whether the test's YouTube check stays.
2. One real **Go live** (Phase 2). Its record shows whether YouTube lets HeatCaller move the broadcast live.
3. The clean-machine runs (Phase 5), with the checks held from Phases 1, 2 and 4 folded in.
4. Keyframes with OBS's YouTube service (Phase 4), and the VPN line with the VPN off.
5. Phase 6, once three streamed nights' records exist.

The plan's goal was "Turn it on, Sign in with YouTube, Go live, in under 3 minutes and about 5 clicks, on a PC that has never streamed. Every wait has a limit, and every stop says what to press." The build now gives every wait it touched a limit and words. Whether a PC that has never streamed makes it in 3 minutes is only known after the Phase 5 runs.
