# Drivers' phones: Listen and the video, together

30 Nov 2026, Asher:
- "on the web app, auto start isn't reliable. when i click to another tab and back it presents a youtube play button. it should just start. also put the sound toggle right below the video feed."
- "if it helps plan out a way to have listen now and the video feed play nice with each other and the user having a good experience switching"
- "add to the plan that the minimized video window should follow the user from tab to tab"

Both parts are built on `claude/phone-player-autoplay` (Part 2 on 30 Nov 2026, Asher: "Build Part 2 too"). Not yet tried on a real phone.

## The problem

The live video's sound is the stream mix: the announcer, the effects and the safe music, a few seconds behind the race. **Listen** is the same announcer, live. With both on, the announcer talks over himself a few seconds apart. There was no single place to say which you want, and coming back to the Live page gave you a paused YouTube player.

## Part 1: one sound at a time (built)

| # | Rule | How |
|---|---|---|
> **30 Nov 2026, later: the switch is removed.** Asher: "I want the listen and audio buttons we just created removed. If a club has both listen live and video, tapping one or the other should auto stop the other. I think that's more intuitive." So S1, S2, S4, S5 and S6 are gone: no Video / Listen / Off under the video, no hand-over, no Listen coming back on Close (`hcStartListen` and `listenBefore` are deleted). Now a tap on **Watch live**, a race video's play, or **Tap for sound** stops Listen at once, and a tap on **Listen live** closes the live video (here, small on another tab, or kept) and any race video sheet. **Tap for sound** is back over the player's corner, shown only while the video plays muted. S3 and S7 stand: a player put back by itself plays muted and never stops Listen. Part 2 (the small window following the tabs) is unchanged.

| S1 | **A Sound switch right under the video**: **Video**, **Listen**, **Off**. Only one plays; the one playing is lit (`aria-pressed`). | `hcVideoAutoplay(frame, under, o)` draws it; the race sheet (**Watch my race**) gets **Video** and **Off** |
| S2 | **Watch live gives the video its sound.** With Listen on, Listen keeps playing until the video's own sound has started, then stops: no silence in between, and none at all if the phone won't play the video with sound. | `o.handOver`: Listen stops on the player's first "playing, not muted" |
| S3 | **Put back by itself, the video plays, muted** (back from another tab, or sent by Home's Watch). No YouTube play button; a muted video never talks over Listen, and every phone plays a muted video by itself. | `autoplay=1&mute=1`, `o.startMuted` |
| S4 | **Picking Listen on the switch starts it inside that tap**, so the phone lets it play. | `window.hcStartListen` (the Listen button's own click) |
| S5 | **Closing the video puts Listen back** if it was playing when Watch live was tapped (again inside the tap). | `listenBefore` in the dock |
| S6 | **Listen turned on or off elsewhere** on the page: the switch keeps up within a second. | a one-second redraw while the player is there |
| S7 | A player put back by itself never switches Listen off behind the driver's back (bug hunt 19 #39 still holds). | tested |

## Part 2: the small video follows you from tab to tab (built)

**What Asher asked for.** When you leave the Live tab with the video playing, it shouldn't stop or disappear. It stays on screen as the small video window, in the corner above the tab bar, on whichever tab you're on.

**How the tabs work today.** There are two cases.
- **The home-screen app (the shell).** Each tab is a frame. A Live page that is listening is kept, hidden (`hckept`), when another tab is shown, so the sound carries on.
- **A phone's browser.** The Live page holds the tab bar itself while it listens (`hcHold`, `html.hcheld`), and shows the other tabs in frames over itself.

Neither keeps a page that is only *watching*, and neither shows the kept page.

| # | Step | Detail |
|---|---|---|
| T1 | **A watching page is kept too.** | The Live page says whether a video is docked (`window.hcWatching`). Where the tabs now ask `hcListeningIn`, they ask "listening or watching", so a page playing video survives a tab switch the way a listening one does. |
| T2 | **In the home-screen app, the kept frame is shown small.** | The kept Live frame gets a `hcmini` class: fixed in the corner above the tab bar, 16:9 plus the window's own buttons, rounded, above the tab's page (`z-index` over the stage), taking taps. The shell tells the frame to show its video only (`frame.contentWindow.hcMini(true)`). The Live page then adds `html.hcmini`, which hides everything but the dock and lets the dock fill the frame. |
| T3 | **In a phone's browser, the Live page's own dock floats above the other tabs.** | While held (`html.hcheld`), the dock is the small window: fixed in the corner above the tab bar, above the stage of frames. |
| T4 | **The small window's buttons work from any tab.** | **Make the player bigger** takes you back to Live with the video big (`parent.hcGo` to Live / `hcUnhold`). **Close the player** closes it there, and the kept page goes back to hidden, or is let go if it isn't listening either. The **Sound** switch is under the video as on Live: in the small window it shows as a single sound button, so the window stays small. |
| T5 | **One window, never two.** | Only one page is ever kept (as now). Going back to Live brings back that same page, still playing, rather than a second player. A race video opened on another tab (**Watch my race**) closes the small live one first, as Listen is stopped today. |
| T6 | **It stays out of the way.** | Drag to the other corner (left or right) and it stays there for the night (`localStorage`). It sits above the tab bar and below the page's own sheets (a race sheet, a sign-in), and it never covers the tab bar. |
| T7 | **Sound follows the rules of Part 1.** | The window carries its sound with it. Moving tabs never starts or stops a sound by itself. |

**Tests (relay, FakePage):**
- leaving Live with a video docked keeps the page, in both the shell and a phone's browser;
- the other tab shows the small window;
- **Make the player bigger** brings back the same page;
- **Close the player** lets the page go when it isn't listening;
- only one page is ever kept;
- a race video on another tab closes the small live one;
- the window never covers the tab bar (its CSS bottom is above the bar's height).

**Look-back items to check when it's built:**
- iPhone Safari pauses a video in a page made `visibility: hidden`. The kept frame must stay visible (small), not hidden, or it pauses.
- A phone's own picture-in-picture is a different thing. The `allow` list already permits it, and the small window doesn't replace it.
- Tab switches inside the Live page's held stage: the stage covers the whole screen (`z-index: 14`), so the floating dock needs a higher `z-index` than the stage and a lower one than the tab bar's sheets.
- Slow phones: two pages alive at once (the kept Live, the tab shown). Already true for Listen, so no new cost.

## Build notes (Part 2)

- T1-T5 as planned: `hcWatchingIn` / `hcPlayingIn` in the tabs' code; `hcKeep` shows a watching frame as `hckept hcmini` and calls its `hcMini(true)`; `hcBringBack` calls `hcMini(false)`; `hcMiniGone` lets the frame go unless it listens; `hcDropKept` (lap times) stops its Listen but keeps its video; `hcWouldHold` holds for a watching page; `hcVideoSheet` closes the live video first (`hcCloseLiveVideo`) and quiets Listen once its own sound starts.
- T6 changed: not a drag. A frame-in-a-frame drag is fragile on phones, so the small window has a **Move the player to the other corner** button (⇄), remembered for the night on the phone as `hc-mini-corner`. The cookie policy names it (version 6).
- Tests: `test/phone-video-follows.test.ts` (9). Relay suite 2573 of 2573.
- Left to check on a real iPhone and Android: the kept frame keeps playing while small (it is never hidden); the small window's buttons take taps; the hand-over from Listen to the video's sound.
