# The Announcer screen on an iPad (2.0)

From 6 Dec 2026. For 2.0 only (`next`). Plan only: nothing is built yet.

Asher asked whether the relay was fast enough to put the Announcer screen in a web app, and then: "explore and plan adding the announcer screen as a web formated for an ipad as a new local screen. perform a lookback when your done". This is for 2.0.

Mockups (landscape, portrait, and the sign-in and lost-connection states): https://claude.ai/artifact/T77mjiPBVwz112P4WEaoVX

## 1. Why a local screen, not the relay

Measured from Asher's PC on 6 Dec 2026: the relay (one Fly machine in Newark, `ewr`) answers in 61 to 66 ms. The network is not the problem. Polling is:

- The PC sends the live race to the relay once or twice a second while a race is on, and the relay's Live page reads it every 2 seconds. A phone is about 1 to 3 seconds behind the PC.
- A press from a phone waits on the relay until the PC collects it, every 4 seconds (`RelayPublisher.PollEvery`), and the phone then has to fetch the answer. **Quiet** would take up to 4 seconds or more to reach the speakers. That is far too slow for a kill switch.
- The relay has no way to carry the earpiece, and race control is kept off it on purpose (`RaceDayService` runs it only on the track's own Wi-Fi).

The Local Screens server (`WebServerService`) is already on the PC and already serves `/remote` and `/manage` to phones on the track's Wi-Fi. A press from an iPad to the PC on the same Wi-Fi takes a few milliseconds. This is an estimate, not a measurement, and step 7 measures it. So the iPad Announcer is a new Local Screens page, `/announcer`, and **it never goes over the relay**.

## 2. What the announcer gets

The same screen the PC's Announcer screen becomes in `announcer-layout-plan.md` (Option 2, the banner over columns), sized for a finger on an iPad:

1. **The now strip**: the state (GREEN, COUNTDOWN and the rest, in the flag's color), the clock, the race, ON DECK, a dot that says **On the race PC** (or that it's lost), and **Race Control**, a link to `/remote` (which asks for its own Remote PIN).
2. **The banner**: the card's heading, big line and small line, the countdown bar to when the card goes stale, then **Say It** and **Not Now**, a divider, and **Quiet** and **You Take It** (or **Talk Again** and **I'm Back**, as they read on the PC). Every button is at least 64 points tall. The banner keeps its height when it says **Nothing to hand you right now.** or **The race is yours.** (the `ReserveLines` rule), so nothing moves under a finger. Without the co-announcer (`BoothOn` false) there is no banner, as on the PC.
3. **The columns**: **Running order**, **Talking points**, **Spotlight** and **Last race summary**, where the PC's arrangement (`AnnouncerColumns`) puts them. In portrait, the left column's cards come first and then the right column's, in one column.
   - **Spotlight** on the iPad is a tap on a driver in the running order. Their story opens under their row, as the mockup draws it. Picking one on the iPad doesn't change the PC's pick, and the PC's pick doesn't change the iPad's.
   - **Correction** is on **Talking points**, as on the PC.
4. **The ask bar**: the ask box, **Ask**, **Hold to ask**, the status chips (**Mic**, **Earpiece**, hearing) and **HeatCaller talks to the room**. The chips only show the status here. **Co-announcer Settings** opens only on the PC, because those settings are about the PC's own mic and outputs.

Words are copied from the PC's screen character for character, and the colors come from the crowd screens' look (`/api/look`, which the other Local Screens pages already read). A big line still reads from a step back: 38 px on the iPad, about twice the body size, as on the PC.

## 3. One set of rules for both screens

CLAUDE.md asks for rules that must be right to be pure static functions, and the coordinator asked for the PC and iPad to share them. Today most of what the Announcer screen says is worked out inside `AnnouncerControl`, straight into its controls, and only when the window is open: `RefreshLive` returns before the order, the talking points, the spotlight and the summary if the window isn't `Visible`. The iPad has to work with the PC's Announcer window shut.

So the screen's content becomes a record built once per tick, and both screens draw that one record:

- **`AnnouncerView`** (new, pure): an immutable record of everything the screen shows. That is the state word and its flag, the clock, ON DECK, the order rows (place, name, laps, gap, last lap, and an opaque row id), the talking points (time, text, and whether HeatCaller said it), the banner (`BoothCardView` plus the hands state and the stale bar's share), the last summary and its caption, each car's spotlight lines, the chips' marks, the answer line, and the room switch.
- **`AnnouncerViewRules`** (new, pure static): the pieces lifted out of the control, each tested with no form:
  - `StateWord(state, flag, warmingUp)`, from `RefreshLive`.
  - `OnDeck(entry)`, from `RefreshLive`.
  - `OrderRows(standings, nameOf)`, from `RefreshOrder`.
  - `SpotlightLines(...)`, from `RefreshSpotlight`. It takes the personal best and the layout's name as arguments, so it stays pure.
  - `TalkingPoints(feed, suggestion)`.
- **`AnnouncerControl`** builds the view in its 500 ms tick, before the `Visible` check, and then draws its own controls from it when visible. It keeps the record in a `volatile` field that the web server reads from any thread (the same hand-off as the live state: `WebServerService.LiveInputs`). In threaded mode it works the same way, because the control's tick is already on the UI thread.
- Spotlight lines for every car in the order are built **once a second**, not twice. The personal bests behind them are read once per race (`PersonalBestBeforeTonight` per car, kept by race generation), so this costs nothing that matters on a club laptop.

**Order of work with the layout build.** The desktop layout (`announcer-layout-plan.md`, being built now on Spectre) moves these same controls around. Step 1 below starts only after that build is merged into `next`, so the two don't fight over `AnnouncerControl.cs`.

## 4. How the page talks to the PC

**Reading.** `GET /api/announcer?v=N` answers the view as JSON, with its version number. If nothing changed since `N`, it answers `{"same":true}`. The page asks every 500 ms, which matches the PC's own tick. Once it has drawn the first answer it asks again at once, and right away when the iPad wakes (`visibilitychange`). A full answer is a few kilobytes (estimated: 20 rows, 15 talking points, and 20 spotlights of a few lines each). On the track's Wi-Fi the iPad is about half a second behind the PC at worst. The view carries the clock as the elapsed time and whether it is running. The page counts on from that between answers and corrects itself on each one, so the view doesn't change every second just for the clock. It must not count on its own from the race's start: the PC's clock stops under a red flag (`RaceControlSession.ElapsedRaceTime`).

**Pressing.** `POST /api/announcer/press` with `{press, want, card, id}`:

| Press | `want` | What runs on the PC |
|---|---|---|
| `sayit`, `notnow` | - | `SayBoothCard` / `PutBoothCardAway`, **only if `card` is still the card showing**. Otherwise: "That card had changed. Nothing was said." |
| `quiet` | `on` / `off` | `PressQuiet`, **only if it isn't already in that state**. |
| `takeit` | `on` / `off` | `PressYouTakeIt`, the same way. |
| `room` | `on` / `off` | The **HeatCaller talks to the room** switch. |
| `correction` | - | `CorrectPickedLine` on the talking point named in `card`. |
| `ask` | text | The ask box's **Ask**. |
| `holdstart`, `hold`, `holdend` | - | `TalkbackDown` / `TalkbackUpAsync`, with the PC's own mic (below). |

- **A press says what it wants, never "toggle".** `PressQuiet` on the PC flips Quiet and Talk Again. If the iPad sent a bare "Quiet" and retried it after a dropped answer, the second press would undo the first and let HeatCaller talk again. With `want`, a retry is harmless.
- **`card` is a key for the card showing**: a short hash of its heading, its big line and its race, put in the view as `banner.key`. `BoothCardView` has no id of its own today, so `AnnouncerViewRules.CardKey` adds one, with a test that two cards with the same words in different races get different keys.
- **`id` makes every press safe to send twice.** The PC keeps the last 50 ids for a minute and answers a repeat with the first answer.
- **Presses run on the UI thread, through the same methods as the PC's buttons and F13 to F15.** That uses a host callback, as `/api/command` does (`RunCommand`), so there is no second way to do anything. The answer waits for the press to finish, up to 2 seconds.
- **The page never shows a press as done before the PC says so.** Until then the button reads **Quiet · sending**. After 2 seconds without an answer it says that the PC didn't answer and asks to try again, or to use the PC.

**Hold to ask.** The page sends `holdstart` on touch-down, then `hold` every 300 ms while the finger is down, then `holdend` on release. If the PC hears nothing for 1 second, it lets go by itself (`TalkbackUpQuietlyAsync`). That way a dropped Wi-Fi link or a locked iPad can never leave talkback held on the PC. The question is heard through **the PC's mic**, as on the PC: the announcer's headset is on the PC. The iPad's own mic is not used. Safari allows the mic only on `https` pages, and the Local Screens server is `http` (see section 7).

## 5. Who can open it

- A new **Announcer PIN** (four or more digits) on the Local Screens **Server** card, next to **Remote PIN**. It gets the same lockout (`PinAccepted`, scope `announcer`), and with no PIN set the page won't open. It is separate from the Remote PIN for the same reason check-in's PIN is: whoever has the announcer's iPad shouldn't be able to throw a red flag, and a marshal holding the remote shouldn't be able to silence the PA.
- The same request guards as `/api/command` (`IsAppWrite`, `HostAccepting`).
- Order rows carry opaque ids, never transponders, for the reason `AddIdsAndGrid` gives for `/api/state`.
- Spotlight lines can include a driver's **Note:** from Driver Hub. That is why the PIN is required, and why nothing from this page is ever sent to the relay.
- The Local Screens index (`WebServerService.Index`) gets a line: `/announcer`, "Announcer", "The Announcer screen for a tablet. Asks for the announcer PIN."

## 6. On the iPad

- **Size.** Built for an 11-inch iPad (1180 x 820 points) in landscape and 820 x 1180 in portrait. It must still work on a 10.2-inch iPad (1080 x 810) and an iPad mini (744 x 1133). Under 1000 points wide, the columns stack.
- **Add to Home Screen** opens it full screen, if Safari offers that for an `http` page. The first screen says how.
- **Touch.** Every target is at least 44 points. Nothing depends on hover. On **Hold to ask**, iOS's long-press menu and text selection are turned off (`touch-action: none`, `-webkit-touch-callout: none`, `user-select: none`).
- **Keeping the screen on.** Safari's screen wake lock also needs `https`. So the first screen says to set **Auto-Lock** to **Never** in Settings (or to use Guided Access). It also says how long the iPad has been asleep when it wakes.
- **Text size.** **A−** and **A+** live on the iPad and are kept in its own storage, because an iPad on a stand is read from further away than the PC.
- **Lost the PC.** If there's no answer for 2 seconds, the dot says **Can't reach the race PC**, the banner gets an orange edge, Say It and Not Now are turned off, and the order and cards gray out with their age (mockup, state 3). Quiet and You Take It stay pressable and say **sending** until an answer comes.

## 7. What it can't do in this change, and why

- **The earpiece stays on the PC.** Nudges go to a wired, USB-dongle or Bluetooth earpiece on the PC, as today. Playing the ear clip on the iPad instead (so a Bluetooth earbud paired with the iPad works) is a later step. The page would fetch each ear clip as a short WAV and play it after one tap to unlock sound. That adds roughly a third of a second on top of the Bluetooth delay, which is about 0.2 s and still to be measured. It needs its own test that the room never hears it.
- **No iPad mic.** That needs `https` with a certificate the iPad trusts, which a club laptop on venue Wi-Fi can't easily have. It's the same reason the wake lock is out.
- **No arranging the columns from the iPad.** It follows the PC's arrangement. If a tablet needs its own arrangement, it can be added later with the same `AnnouncerColumns` string, kept per device.
- **Co-announcer Settings** only on the PC.
- **Nothing in the relay.**

## 8. Steps

Each step builds, passes its tests and is committed before the next. Step 1 waits for the desktop layout build to merge into `next`.

1. **`AnnouncerView` and `AnnouncerViewRules`**, with tests. `AnnouncerControl` draws from the view. Its look must not change: the existing Announcer tests still pass.
2. **Publishing the view**: built before the `Visible` check, kept for other threads, spotlights once a second. Tests: the view is current with the window shut, and spotlights are per car with no transponder in them.
3. **`/api/announcer`** and its JSON (`AnnouncerJson.Write`, pure), with `v` / `same`. Tests in the style of `BugHunt17_WebServerServiceTests`.
4. **`/api/announcer/press`**: the host callback, `want`, the card check, ids, and the hold timeout. Tests: a retried Quiet stays quiet, a Say It for a card that has gone says nothing, a hold with no beat lets go after 1 s, and an unknown press is refused.
5. **Announcer PIN**: the Local Screens field, the lockout scope, and the index line. Tests as for the Remote PIN.
6. **The page** (`WebServerService.Announcer.cs`, `BuildAnnouncerPage`): layouts for landscape and portrait, the lost-PC state, A− / A+, and the first-screen tips. Tests: the words match the PC's, and no transponder appears.
7. **Try it on an iPad at the track** (Asher): a race with the PC's Announcer window shut. Time a Quiet press against the PC's speakers, pull the Wi-Fi mid-hold, and rotate the iPad.
8. **Words and docs**: the glossary gets **Announcer PIN** and the page's name, `website/docs/screens/phone-and-web.md` gets a section, and the 2.0 release notes.
9. **Lookback**: read the build against this plan and the mockups, and write it up in section 10.

## 9. Lookback on this plan (6 Dec 2026)

I read the plan back against the code on `next` and the layout plan. What I changed or am still unsure of:

- **Fixed: Quiet as a toggle.** The first draft sent `quiet` and let the PC flip it, because that's what `PressQuiet` does. A retry after a lost answer would have turned HeatCaller back on, which is the worst failure this page could have. Presses now say what they want (section 4).
- **Fixed: the window has to be open.** The first draft had the web server read from the control's labels. `RefreshLive` stops at `if (!Visible)`, so with the PC's Announcer window shut, the iPad would have shown a frozen order. The view is now built before that check (section 3, step 2).
- **Fixed: talkback stuck on.** A finger lifted while the Wi-Fi was down would never have sent `holdend`, which would leave the PC listening for a question forever. The 1-second heartbeat timeout covers that.
- **Fixed on a second read: the clock.** The first version had the page count the clock up from the race's start. `ElapsedRaceTime` stops under a red flag, so the iPad would have run ahead of the PC through every red. The view now carries the elapsed time and whether it is running.
- **Fixed on a second read: no card id.** Say It's card check needs something to compare, and `BoothCardView` has no id. `CardKey` is now in section 4.
- **Fixed on a second read: names.** The callback is `RunCommand`, not `CommandHandler`, and Not Now is `PutBoothCardAway`. Both are checked against `next`.
- **Fixed: driver notes.** Spotlight lines carry Driver Hub notes, and some drivers are juniors. That is the reason for the PIN, and it is written down so nobody later moves this page onto the relay to save a step.
- **Kept, with a risk: spotlight for every car.** Building every car's spotlight once a second is simpler than asking the UI thread for one on demand, but it is more work on every tick. With 20 cars and personal bests cached per race, it should be well under a millisecond. Step 2 measures it, and if it costs more, falls back to building only the cars the iPad has opened.
- **Risk: two screens, one announcer.** The PC and the iPad can both press. That is fine, because the PC holds the only state and both screens show it. But someone at the PC could press Not Now on a card just as the announcer taps Say It. The card check turns that into "That card had changed", not a wrong line spoken to the room.
- **Risk: venue Wi-Fi.** Some venues' Wi-Fi keeps devices from seeing each other. The Local Screens page already says when phones can't reach the PC. The fallback is the PC's own hotspot or a travel router, which docs step 8 should say plainly.
- **Not checked: Safari on `http`.** Whether Add to Home Screen opens an `http` page full screen differs between iOS versions. Step 7 checks it on Asher's iPad. If it doesn't open full screen, the page still works in a Safari tab.
- **Open question for Asher:** should the iPad be able to arrange its own columns (section 7)? The plan says no for now, to keep one arrangement.

## 10. Build log

(Filled in as the steps are built.)
