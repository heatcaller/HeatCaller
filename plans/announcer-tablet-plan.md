# The Announcer screen on an iPad (2.0)

From 6 Dec 2026. For 2.0 only (`next`). Built 6 Dec 2026 except step 8, the iPad test: see section 10.

Asher asked whether the relay was fast enough to put the Announcer screen in a web app, and then: "explore and plan adding the announcer screen as a web formated for an ipad as a new local screen. perform a lookback when your done". This is for 2.0.

Mockups (landscape, portrait, and the sign-in and lost-connection states): https://claude.ai/artifact/T77mjiPBVwz112P4WEaoVX

## 1. Why a local screen, not the relay

Measured from Asher's PC on 6 Dec 2026: the relay (one Fly machine in Newark, `ewr`) answers in 61 to 66 ms. The network is not the problem. Polling is:

- The PC sends the live race to the relay once or twice a second while a race is on, and the relay's Live page reads it every 2 seconds. A phone is about 1 to 3 seconds behind the PC.
- A press from a phone waits on the relay until the PC collects it, every 4 seconds (`RelayPublisher.PollEvery`), and the phone then has to fetch the answer. **Quiet** would take up to 4 seconds or more to reach the speakers. That is far too slow for a kill switch.
- The relay has no way to carry the earpiece, and race control is kept off it on purpose (`RaceDayService` runs it only on the track's own Wi-Fi).

The Local Screens server (`WebServerService`) is already on the PC and already serves `/remote` and `/manage` to phones on the track's Wi-Fi. A press from an iPad to the PC on the same Wi-Fi takes a few milliseconds. This is an estimate, not a measurement, and step 8 measures it. So the iPad Announcer is a new Local Screens page, `/announcer`, and **it never goes over the relay**.

## 2. What the announcer gets

The same screen the PC's Announcer screen becomes in `announcer-layout-plan.md` (Option 2, the banner over columns), reworked for an iPad on a stand at the fence after the announcer review (section 9a, A1 to A13) and the UI review (section 9b, U1 to U13). Landscape on a stand comes first. Every control is in portrait too.

The page is laid out by its own width, never by orientation, so Split View, Slide Over and Stage Manager work (U7): two columns from 1000 points wide, one column under that, and under 600 points the rail becomes a row along the bottom. The page itself never scrolls. Only the cards scroll inside (U9).

1. **The now strip**: the club's logo and name with **Announcer** (section 6a), the state (GREEN, COUNTDOWN and the rest, in the flag's color), then **what's left** in large type: "2:48 left" for a timed race, "Lap 14 of 20" for a lap race, with the elapsed time small beside it (A1). Then the race and ON DECK, and one **More** button at the end (U8). **More** holds **Text size and look** (the reading sheet, section 6a), **Arrange** (section 3a), **Race Control** (a link to `/remote` that opens in a new tab and asks for its own Remote PIN, A10) and the PC's address. A dot shows only when the PC is lost (section 6).
2. **The banner**: the card's heading, big line and small line, the countdown bar to when the card goes stale, and **Say It** and **Not Now** beside them, since they belong to the card.
   - **The big line fits two lines** (U4): it shrinks from 38 px to as small as 28 px rather than grow the banner. The small line keeps to two lines and is never cut short. The whole story is in the spotlight. The banner keeps its height when it says **Nothing to hand you right now.** or **The race is yours.** (the `ReserveLines` rule). Nothing above the order ever changes height.
   - **A new card** flashes the banner's edge once, which is off under Reduce Motion (A12). Say It and Not Now ignore taps for **0.6 s** after the card changes (U2).
   - **Not Now** leaves a **Bring back** button in its place for 5 seconds (U3).
   - Without the co-announcer (`BoothOn` false) there is no banner, as on the PC.
3. **The rail** (U1): the hand controls, down the right edge, full height, in the same place in every state, between races included. From top to bottom:
   - **Quiet** (or **Talk Again**), the strongest thing on the screen.
   - **You Take It** (or **I'm Back**).
   - **Hold to ask**, at the bottom, clear of the home-indicator swipe (U6).
   - Every rail button is at least 88 points tall and 180 wide, against the screen's edge so the finger can't overshoot. Under 600 points wide, the rail becomes one row along the bottom, in the same order from left to right. Without the co-announcer, the rail has none of these and isn't shown.
4. **The columns**: **Running order**, **Talking points**, **Spotlight** and **Last race summary**. They start where the PC's arrangement (`AnnouncerColumns`) puts them, and the announcer can then arrange them on the iPad (section 3a). In one column, the left column's cards come first and then the right column's.
   - **Running order** (A2, A7): place, the car's colors as a small swatch (from the car's **Colors:** in the Garage, `CarLivery.CleanColours`, left out when it has none), the name at 24 px or larger, and the gap. A lapped car's gap reads "1 lap". The race's fastest lap gets a mark on its row. Laps and last lap move into the spotlight.
   - **Full heats** (U5): over 8 cars, rows tighten from 44 to 36 points and names to 22 px. If 12 cars still don't fit, the card scrolls, with the leader and any open spotlight kept in view.
   - **Passes and battles** (U10, U11): rows slide to their new place over 150 ms, off under Reduce Motion. A car that just gained a place shows a small up mark for 3 seconds. A gap of 1 second or less is bold, with a bracket joining the two rows. This only changes the display. The nudges already call battles (`LeadBattleMs`).
   - **It holds still under a finger** (A3). From the moment a touch starts, the order stays as it was for 1.5 seconds, with a thin bar along the card's top to show it's held. A tap opens the spotlight for the driver whose name was under the finger when it went down. The spotlight closes when the race ends.
   - **Between races it's the next grid** (A8). With the race Idle or Finished and a heat on deck, the caption reads "Next: Heat 5", and the card lists that heat's drivers in grid order, with car colors and the heat's marshals. The order comes back when the next race stages.
   - **Spotlight** is a tap on a driver. Their story opens under their row, with their laps, last three laps and best. Picking one on the iPad doesn't change the PC's pick, and the PC's pick doesn't change the iPad's.
   - **Talking points** (A9) shows the newest three at 20 px. Older ones are a scroll away, and HeatCaller's own lines keep their own color. **Correction** is on its caption, as on the PC.
5. **The foot bar** (A5, A11), under the columns and left of the rail: the **HeatCaller talks to the room** switch and **Ask**. **Ask** opens a typing sheet **only between races**. Mid-race it is dimmed and says "between races". The sheet opens at the **top** of the screen with the field ready, Return sends, and the answer shows above the field, all clear of the keyboard (U12). The **Mic**, **Earpiece** and hearing chips show here only when one needs looking at (amber or off). **Co-announcer Settings** opens only on the PC, because those settings are about the PC's own mic and outputs. The PC's pedal (F15) still works while the iPad is in use.

**Every press shows at once** (U13): the button goes to a dimmed "sending" look the moment it's touched, then shows the PC's answer. The press id (section 4) makes a second tap harmless.

**Touch** (U6, U9): every button has `touch-action: manipulation` (no double-tap zoom), the page has `overscroll-behavior: none`, and `user-select: none` covers everything outside the typing sheet. Pinch-zoom stays on, for accessibility. Hold to ask uses `setPointerCapture`, so a finger sliding off doesn't let go. It ends on lifting, on `pointercancel` (an iOS swipe or alert) and on `lostpointercapture`, with the PC's 1-second timeout behind them. The layout keeps clear of the safe areas (`viewport-fit=cover`, `env(safe-area-inset-*)`).

Words are copied from the PC's screen character for character, and the colors come from the look (section 6a). A big line still reads from a step back: up to 38 px on the iPad, about twice the body size, as on the PC.

## 3. One set of rules for both screens

CLAUDE.md asks for rules that must be right to be pure static functions, and the coordinator asked for the PC and iPad to share them. Today most of what the Announcer screen says is worked out inside `AnnouncerControl`, straight into its controls, and only when the window is open: `RefreshLive` returns before the order, the talking points, the spotlight and the summary if the window isn't `Visible`. The iPad has to work with the PC's Announcer window shut.

So the screen's content becomes a record built once per tick, and both screens draw that one record:

- **`AnnouncerView`** (new, pure): an immutable record of everything the screen shows. That is the state word and its flag, the clock (elapsed, and what's left as time or laps), ON DECK, the order rows (place, name, car colors, laps, gap, last lap, whether it holds the race's fastest lap, and an opaque row id), the next heat's grid and marshals between races, the talking points (time, text, and whether HeatCaller said it), the banner (`BoothCardView` plus the hands state and the stale bar's share), the last summary and its caption, each car's spotlight lines, the chips' marks, the answer line, and the room switch.
- **`AnnouncerViewRules`** (new, pure static): the pieces lifted out of the control, each tested with no form:
  - `StateWord(state, flag, warmingUp)`, from `RefreshLive`.
  - `Left(timeLimit, elapsed, lapLimit, leaderLaps)`: "2:48 left" or "Lap 14 of 20", with tests for a race with no limit, a red flag, and the last lap. The PC's Announcer screen uses it too (the desktop layout thread has it).
  - `NextGrid(entry, profiles)`: the on-deck heat's drivers in grid order, with colors and marshals, for between races.
  - `OnDeck(entry)`, from `RefreshLive`.
  - `OrderRows(standings, nameOf)`, from `RefreshOrder`.
  - `SpotlightLines(...)`, from `RefreshSpotlight`. It takes the personal best and the layout's name as arguments, so it stays pure.
  - `TalkingPoints(feed, suggestion)`.
- **`AnnouncerControl`** builds the view in its 500 ms tick, before the `Visible` check, and then draws its own controls from it when visible. It keeps the record in a `volatile` field that the web server reads from any thread (the same hand-off as the live state: `WebServerService.LiveInputs`). In threaded mode it works the same way, because the control's tick is already on the UI thread.
- Spotlight lines for every car in the order are built **once a second**, not twice. The personal bests behind them are read once per race (`PersonalBestBeforeTonight` per car, kept by race generation), so this costs nothing that matters on a club laptop.

**Order of work with the layout build.** The desktop layout (`announcer-layout-plan.md`, being built now on Spectre) moves these same controls around. Step 1 below starts only after that build is merged into `next`, so the two don't fight over `AnnouncerControl.cs`.

## 3a. Arranging the cards on the iPad

Asher, 6 Dec 2026: "it should populate what the pc is showing but then allow the user to cusomize them on ipad".

- **It starts as the PC's.** Until the announcer arranges anything on the iPad, it shows the PC's arrangement and follows it when the PC's changes.
- **Arrange** in the now strip turns arranging on. Each card then shows big buttons on its caption: **Move to Left Column** / **Move to Right Column**, **Move Up**, **Move Down** and **Hide This Card**, the same words as the PC's right-click menu. **Show Hidden Cards** and **Put the Cards Back** sit beside **Done**. A long press on a caption opens the same buttons for one card. In arranging mode the line between the columns has a handle you can drag.
- **Once arranged, it is the iPad's own.** The first change copies the PC's arrangement and changes the copy. After that, a change on the PC no longer moves the iPad's cards. **Put the Cards Back** on the iPad goes back to following the PC, not to the built-in default, and says so: "Back to the PC's arrangement."
- **Kept on the PC**, in two new settings beside the PC's own: the tablet's arrangement (the same short string `AnnouncerColumns.Write` makes, empty for "follow the PC") and its column share. Not in the iPad's storage, because that belongs to the PC's address, and the address changes from venue to venue. One tablet arrangement per PC: a club with two announcer iPads shares it. If that turns out to matter, it can later be kept per device name.
- **No second copy of the rules.** The iPad sends `arrange` presses (`{press: "arrange", want: "moveto-right", card: "spotlight"}`) and the PC runs them through `AnnouncerColumns` (`MoveTo`, `MoveUp`, `MoveDown`, `Hide`, `Show`, `ClampShare`), saves, and puts the result in the view as `columns`. The page only draws what the view says. A drag of the line sends its share once, when the finger lifts.
- **Portrait** has one column, so there the caption buttons are **Move Up**, **Move Down** and **Hide This Card** only. A card moves between columns in landscape. The arrangement itself is the same both ways round.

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
| `arrange` | the move | The iPad's arrangement, through `AnnouncerColumns` (section 3a). |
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
- **Text size, contrast and look**: see section 6a.
- **Lost the PC.** If there's no answer for 2 seconds, the dot says **Can't reach the race PC**, the banner gets an orange edge, Say It and Not Now are turned off, and the order and cards gray out with their age (mockup, state 3). Quiet and You Take It stay pressable and say **sending** until an answer comes.

## 6a. Looks like the club's relay pages

Asher, 6 Dec 2026: "should be able to change the theme from the web app and font size like you can on the relay", "with the high contrast mode", and "app needs to be branded like the relay".

**The reading buttons, as on the relay.** The relay pages have one row of buttons (`relay/src/pages.ts`, READABLE OUTDOORS and DRIVER THEMES): **A**, **A+** and **A++** (100%, 115% and 130% text), **Contrast**, and **Look**. The iPad gets the same row with the same words, behind an **Aa** button in the now strip (the screen has no footer to put them in). The row opens as a sheet, and **Done** closes it.

- **A / A+ / A++** scale the whole page, the banner included. At A++ in landscape the columns may not fit side by side. When they don't, they stack, as they do under 1000 points, and Talking points scrolls inside its card. Nothing is ever cut off.
- **Contrast** works as on the relay. One tap gives high contrast in the look's own dark or light (pure white on black, or black on white, solid borders, accents that pass 4.5:1). Another tap gives the other one, for bright sun, and a third goes back to the look. Until it's tapped, it follows the iPad's own **Increase Contrast** (`prefers-contrast: more`). The banner, the buttons and the lost-PC edge get the high-contrast colors too, and Quiet stays the strongest thing on the screen.
- **Look** opens a list: the club's look first (the crowd screens' look, which is what `/api/look` serves today), then the 18 built-in looks from `Looks.BuiltIn`, the set the app, the Big Screen and the club's pages are painted with. This is not the relay's **Look** list: that is a separate, smaller set of driver themes (Night, Daylight, Pit Lane, Paddock, Carbon and team colors, `DRIVER_THEMES` in `relay/src/pages.ts`), and copying it would mean keeping a second copy of it in the app. Each one shows a small swatch. Choosing one changes this iPad only, never the club's look or the PC's.
- **Kept on the PC** with the tablet's arrangement (section 3a), for the same reason: the iPad's storage belongs to the PC's address, which changes between venues. Three more short tablet settings: text size, contrast and look. They are sent in the view, so a restart of the iPad, or a new address, keeps them.
- **The high-contrast colors are the relay's.** They are copied into the page's CSS. The relay is frozen and is not changed. A test reads `relay/src/pages.ts` from the repo and checks that the `html.hc` colors match, so the two can't drift apart unseen.

**Branded like the relay.**

- **The club at the top**: the club's logo (`/logo.png`, which the Wi-Fi pages already serve) and its name, beside the word **Announcer**, as the relay's `brand` block draws them. With no logo, the name alone.
- **HeatCaller's mark** (`HeatCallerMark.PageFooterHtml`, the sun and the word, already shared by the Wi-Fi pages and the relay) sits small at the foot of the Arrange and reading sheets and on the PIN screen. It stays off the race screen itself, where every point of height is the announcer's.
- **The page's colors are the look's**, through the same CSS variables the other Wi-Fi pages get (`CurrentPageLook`): `--bg`, `--surface`, `--text`, `--primary` and the rest. The banner is a deep band in the look's own colors, in place of the mockups' fixed navy. The sunset look gets its sun as on the relay (`HeatCallerMark.IsSunset`).
- **Type**: the flag state, the clock and the place numbers use the condensed type the relay's Live page and the other Wi-Fi pages use (`var(--cond)` with `font-stretch: condensed`). That is a list of fonts the device already has, not a font file, so it needs no internet at the track and nothing new on the PC.
- **On the home screen**: `apple-mobile-web-app-title` is the club's name, the status bar follows the look's light or dark, and the icon is the club's logo, or HeatCaller's sun on the look's color when there is none. That is the relay's rule, drawn by the PC as a 180-pixel PNG (`/announcer/icon.png`).

## 7. What it can't do in this change, and why

- **The earpiece stays on the PC.** Nudges go to a wired, USB-dongle or Bluetooth earpiece on the PC, as today. Playing the ear clip on the iPad instead (so a Bluetooth earbud paired with the iPad works) is a later step. The page would fetch each ear clip as a short WAV and play it after one tap to unlock sound. That adds roughly a third of a second on top of the Bluetooth delay, which is about 0.2 s and still to be measured. It needs its own test that the room never hears it.
- **No iPad mic.** That needs `https` with a certificate the iPad trusts, which a club laptop on venue Wi-Fi can't easily have. It's the same reason the wake lock is out.
- **Co-announcer Settings** only on the PC.
- **Nothing in the relay.**

## 8. Steps

Each step builds, passes its tests and is committed before the next. Step 1 waits for the desktop layout build to merge into `next`.

1. **`AnnouncerView` and `AnnouncerViewRules`**, with tests. `AnnouncerControl` draws from the view. Its look must not change: the existing Announcer tests still pass.
2. **Publishing the view**: built before the `Visible` check, kept for other threads, spotlights once a second. Tests: the view is current with the window shut, and spotlights are per car with no transponder in them.
3. **`/api/announcer`** and its JSON (`AnnouncerJson.Write`, pure), with `v` / `same`. Tests in the style of `BugHunt17_WebServerServiceTests`.
4. **`/api/announcer/press`**: the host callback, `want`, the card check, ids, and the hold timeout. Tests: a retried Quiet stays quiet, a Say It for a card that has gone says nothing, a hold with no beat lets go after 1 s, and an unknown press is refused.
5. **Arranging and reading on the iPad**: the tablet settings (arrangement, share, text size, contrast, look), the `arrange` press, and `columns` in the view. Tests: it follows the PC until the first change, it keeps its own after that, Put the Cards Back follows the PC again, a broken saved string falls back to the PC's arrangement, and an unknown look falls back to the club's.
6. **Announcer PIN**: the Local Screens field, the lockout scope, and the index line. Tests as for the Remote PIN.
7. **The page** (`WebServerService.Announcer.cs`, `BuildAnnouncerPage`): the announcer review's changes (section 9a: time or laps left, a bigger and steadier order with car colors, Quiet apart from Say It, the grid between races, ask by typing only between races), the UI review's (section 9b: the rail, the 0.6 s guard and Bring back, the big line that fits two lines, full heats, passes and battles, the width-based layout, safe areas and touch handling), layouts for landscape and portrait, Arrange and its buttons, the reading sheet (A, A+, A++, Contrast, Look), the club's brand, the home-screen icon, the lost-PC state, and the first-screen tips. Tests: the words match the PC's and the relay's, no transponder appears, the high-contrast colors match the relay's, and every look in `Looks.BuiltIn` is offered.
8. **Try it on an iPad at the track** (Asher): a race with the PC's Announcer window shut. Arrange the cards, then restart HeatCaller and check they stay. Time a Quiet press against the PC's speakers, pull the Wi-Fi mid-hold, and rotate the iPad.
9. **Words and docs**: the glossary gets **Announcer PIN** and the page's name, `website/docs/screens/phone-and-web.md` gets a section, and the 2.0 release notes.
10. **Lookback**: read the build against this plan and the mockups, and write it up in section 10.

## 9. Lookback on this plan (6 Dec 2026)

I read the plan back against the code on `next` and the layout plan. What I changed or am still unsure of:

- **Fixed: Quiet as a toggle.** The first draft sent `quiet` and let the PC flip it, because that's what `PressQuiet` does. A retry after a lost answer would have turned HeatCaller back on, which is the worst failure this page could have. Presses now say what they want (section 4).
- **Fixed: the window has to be open.** The first draft had the web server read from the control's labels. `RefreshLive` stops at `if (!Visible)`, so with the PC's Announcer window shut, the iPad would have shown a frozen order. The view is now built before that check (section 3, step 2).
- **Fixed: talkback stuck on.** A finger lifted while the Wi-Fi was down would never have sent `holdend`, which would leave the PC listening for a question forever. The 1-second heartbeat timeout covers that.
- **Fixed on a second read: the clock.** The first version had the page count the clock up from the race's start. `ElapsedRaceTime` stops under a red flag, so the iPad would have run ahead of the PC through every red. The view now carries the elapsed time and whether it is running.
- **Fixed on a second read: no card id.** Say It's card check needs something to compare, and `BoothCardView` has no id. `CardKey` is now in section 4.
- **Fixed on a second read: names.** The callback is `RunCommand`, not `CommandHandler`, and Not Now is `PutBoothCardAway`. Both are checked against `next`.
- **Fixed: driver notes.** Spotlight lines carry Driver Hub notes, and some drivers are juniors. That is the reason for the PIN, and it is written down so nobody later moves this page onto the relay to save a step.
- **Settled with Asher (6 Dec, 10:53 PM): reading and branding.** The iPad gets the relay's **A** / **A+** / **A++**, **Contrast** and **Look**, and the relay's branding (section 6a). Two catches I found on the way: the relay's theme list lives in the relay, which is frozen, so the iPad offers the app's own `Looks.BuiltIn` (a different and longer list than the relay's driver themes) and copies only the high-contrast colors, with a test against drift. Asher chose the app's looks (6 Dec, 10:57 PM: "give me whats in the app"). And A++ on a landscape iPad can't hold two columns, so the columns stack at A++.
- **Kept, with a risk: spotlight for every car.** Building every car's spotlight once a second is simpler than asking the UI thread for one on demand, but it is more work on every tick. With 20 cars and personal bests cached per race, it should be well under a millisecond. Step 2 measures it, and if it costs more, falls back to building only the cars the iPad has opened.
- **Risk: two screens, one announcer.** The PC and the iPad can both press. That is fine, because the PC holds the only state and both screens show it. But someone at the PC could press Not Now on a card just as the announcer taps Say It. The card check turns that into "That card had changed", not a wrong line spoken to the room.
- **Risk: venue Wi-Fi.** Some venues' Wi-Fi keeps devices from seeing each other. The Local Screens page already says when phones can't reach the PC. The fallback is the PC's own hotspot or a travel router, which docs step 9 should say plainly.
- **Not checked: Safari on `http`.** Whether Add to Home Screen opens an `http` page full screen differs between iOS versions. Step 8 checks it on Asher's iPad. If it doesn't open full screen, the page still works in a Safari tab.
- **Settled with Asher (6 Dec, 10:51 PM):** "it should populate what the pc is showing but then allow the user to cusomize them on ipad". Section 3a does that. Where the iPad's arrangement is kept was the catch: the iPad's own storage belongs to the PC's address, which changes from venue to venue, so an arrangement kept there would quietly reset at the next track. It is kept on the PC instead.

### Second lookback: arranging, reading and branding (6 Dec 2026, 11 PM)

Asher asked whether the lookback was complete. It wasn't: sections 3a and 6a were added after it. Read against the code on `next` and `relay/src/pages.ts`:

- **Fixed: a font file nobody needed.** The plan said the condensed type needed a font file served by the PC. The relay loads no font file. Its "Barlow Condensed" is a list of fonts the device has, and the Wi-Fi pages already copy that list (`var(--cond)`). The app's own Barlow files (`Assets/Fonts`) are the regular width, so serving them wouldn't have helped anyway.
- **Fixed: Move to Left Column in portrait.** In one column, "Left Column" means nothing, and the plan had it secretly mean "top half". Portrait now offers only Move Up, Move Down and Hide This Card.
- **Fixed (earlier): the Look list.** It said the app's looks were the set the relay's list came from. They aren't: the relay's driver themes are a separate list. Asher chose the app's looks.
- **Checked: who can change the tablet settings.** Arranging, text size, contrast and look are presses, so they need the Announcer PIN like Quiet does. Nobody on the Wi-Fi without the PIN can rearrange the announcer's screen.
- **Checked: Contrast beats Look.** As on the relay, high contrast is drawn over whatever look is chosen, so a look can never undo it.
- **Risk: the home-screen icon is fixed when it is added.** iOS keeps the icon from the moment Add to Home Screen is pressed. A logo changed later shows on the page but not on the icon until it is added again. The docs say so.
- **Risk: A++ in landscape.** The banner's big line at 130% is about 49 px, so the banner grows by roughly a line and the columns stack. Step 8 checks A++ with a long nudge on a 10.2-inch iPad, the smallest landscape screen.
- **Risk: one tablet arrangement per PC.** Two announcers with two iPads share one arrangement and one look. That is fine for a club with one announcer, and the plan says how to change it if not.

## 9a. Review as a seasoned announcer (6 Dec 2026)

Asher: "now act as a seasoned announcer. is this helpful. is it laid out in a way that's easy to use on an ipad? when done add those findings to the plan." I read the mockups and this plan as someone who has called club racing for years would. That announcer stands at the fence or on the drivers' stand with a mic in one hand, the iPad on a stand or a clamp about an arm's length away, in sun or under lights, with their eyes on the track nine-tenths of the time.

**Is it helpful? Yes, a lot.** It gets the announcer off the laptop table and back where they can see the cars, and that's the biggest win on the list. One glance gives the nudge and the order, and Quiet is under a finger instead of across the room. Below is what would get in the way on a real night, worst first. Each finding says what the plan now does about it. Asher said to make all of these changes (6 Dec, 11:04 PM: "add that all in and make the changes"), and they are now written into section 2.

| # | Finding | What it means at the fence | Change to the plan |
|---|---|---|---|
| A1 | **Time or laps left matter more than time gone.** The strip shows 04:12 elapsed. | Mid-race, I say "two minutes to go" and "last lap", not "four minutes in". Working out time left from a clock I have to read is a sum I won't do while calling. | The strip shows **what's left** in large type ("2:48 left", or "Lap 14 of 20"), from `TimeLimit` / `LapLimit` (already read by `RefreshBooth`), with elapsed time small beside it. It goes into `AnnouncerViewRules` and the PC's screen gets the same. |
| A2 | **The order is too small to read from a stand.** About 19 px names and five columns. | At arm's length, outdoors, I need the names and the gaps. Laps and last lap I almost never read out mid-race. | Running order on the iPad: place, **name at 24 px or larger**, gap. Laps show only when a car is lapped ("1 lap"), as the gap column already does. **Last** drops to the spotlight, and the race's fastest lap gets a mark on its row instead. With A, A+ and A++ on top. |
| A3 | **The order moves under my finger.** A tap on a row opens the spotlight, and the rows reorder twice a second. | I reach for Noah, a pass happens, and I get Tom's story. Or I open one by accident while steadying the iPad. | The order **holds still for 1.5 seconds** after a touch starts, with a thin bar to show it's held. A tap opens the spotlight only for the driver whose name was under the finger when it went down. The spotlight closes itself when the race ends. |
| A4 | **Quiet sits too close to Say It in portrait.** All four banner buttons are in one row of equal buttons. | Say It sends a line to the room. Quiet stops the room. Reaching blind for one and hitting the other is the worst mistake this screen can make. | In both orientations, Quiet and You Take It sit **at the right edge, apart from Say It and Not Now**, with a clear gap and a different shape and color (Quiet the strongest thing on screen). In portrait: Say It and Not Now on the left half, Quiet and You Take It on the right half. They are always in the same place, so muscle memory works. |
| A5 | **Typing a question mid-race won't happen.** The ask box is always on screen. | Typing needs two hands, and the iPad keyboard covers about half of a landscape screen, banner and order included. Between races, maybe. Mid-race, never. | The ask bar becomes **Hold to ask** (large) plus an **Ask** button that opens a typing sheet. The sheet is offered **only between races**. Mid-race, Hold to ask is the way to ask, with the PC's headset mic. |
| A6 | **Hold to ask needs a free hand.** One hand holds the mic, the other holds the button. | That's both hands while I'm also supposed to watch the track. A pedal does this on the PC (F15). | Kept as hold-to-talk, because a tap-on, tap-off could leave the PC listening. But the button is **big, at the bottom right corner where a thumb rests on the iPad's edge**, and the plan points out the PC's pedal still works while the iPad is in use. |
| A7 | **Who's who on track.** Names only. | From the stand I see cars, not people. "The red buggy" is how I find who to talk about. | Each row gets the **car's colors as a small swatch** beside the name, from the car's **Colors:** in the Garage (`CarLivery.CleanColours`), when it has them. |
| A8 | **Between races, I need the next grid, not a feed.** | During the call-up, I want the next heat's drivers in grid order to read out, with any marshals. The talking-points feed is about the race that just ended. | Between races (state Idle or Finished, with a next heat), **Running order becomes the next heat's grid**, titled "Next: Heat 5", with the brief card in the banner as it already is. The order comes back when the next race stages. |
| A9 | **Talking points is a log of what HeatCaller already said.** | Mid-race I won't read history. What's useful is the last two or three things, so I don't say them again. | Talking points shows **the newest three, large**, with older ones a scroll away, and HeatCaller's own lines kept in their own color, as in the mockup. |
| A10 | **Race Control is one tap from leaving the screen.** | A stray tap mid-race takes me to the remote's PIN screen, and back is a fumble. | **Race Control** moves into a **More** menu at the end of the now strip, beside **Aa** and **Arrange**, and opens in a new tab so the Announcer screen stays where it was. |
| A11 | **The status chips are noise unless something is wrong.** | A green "Mic" dot doesn't help me call a race. | The chips show **only when something needs looking at** (amber or off). That frees the ask bar's space for Hold to ask. |
| A12 | **A new nudge has to catch my eye.** | I look down for half a second. If the banner changed quietly, I miss it. | When the card changes, the banner **flashes its edge once** (off under Reduce Motion), and the countdown bar starts full. The earpiece already gives the sound. |
| A13 | **Landscape on a stand is the normal case.** | Portrait is for walking around holding it, which is rarer and one-handed. | Landscape is designed first. Portrait keeps every control but may show less, and the first-screen tips say "Best on a stand, sideways". |

**What it already does right:** the banner reads from a step back, the buttons are big, the banner keeps its height so nothing jumps, a press is never shown as done before the PC confirms it, and the lost-PC state is plain. The contrast and look buttons matter outdoors, and that's a real gap in most announcer tools.

**Still to try at a real night (step 8):** whether 24 px names are enough at a club's usual stand distance, whether 1.5 seconds is the right hold, and whether announcers really ask questions mid-race at all (the co-announcer plan's phase 0b asks the same).

## 9b. Review as a UI engineer (6 Dec 2026)

Asher: "now act as an expert UI engineer. is this the most effecient layout for ease of use? What is missing, wrong, or could be better?" Read against the redrawn mockups and sections 2 to 6a. Asher said to apply them all (6 Dec, 11:12 PM: "yes apply them all"), and they are now written into section 2.

**Verdict: close, but not the most efficient yet.** The content is right after 9a. Where the controls sit, and how the page copes with real iPads and real heats, can be better. Worst first:

| # | Finding | Why it matters | Proposed change |
|---|---|---|---|
| U1 | **The hand controls are in three places.** Quiet and You Take It are in the banner, Hold to ask is in the bottom bar, and Say It and Not Now are beside the card. | An announcer reaching without looking needs one place that never changes, whatever the card says. Edge targets are the fastest to hit, because the screen's edge stops the finger. | In landscape, a **rail down the right edge, full height**: Quiet at the top, then You Take It, then Hold to ask at the bottom. It stays put in every state, between races included. Say It and Not Now stay with the card, since they belong to it. The banner text gets the width back. In portrait, the rail becomes one row along the bottom. |
| U2 | **A tap meant for the old card can land on the new one.** The card can change while the finger is coming down. | The PC's card check (section 4) only helps if the old card's key was sent. A card that changes 100 ms before the tap sends the new key, and the wrong line goes to the room. | Say It and Not Now ignore taps for **0.6 s after the card changes**, and show that with the flash (A12). |
| U3 | **Not Now has no way back.** | One brush and a good nudge is gone for the race. | After Not Now, a **Bring back** button shows in the banner for 5 seconds. |
| U4 | **A long nudge grows the banner.** At 38 px, three lines push the order down. That breaks the "nothing moves" rule, and A++ makes it worse. | The order jumping under a finger is the same problem A3 fixed. | The big line **shrinks to fit two lines** (38 down to 28 px, never smaller) instead of growing the banner. The small line keeps to two lines and is never cut. The rest is in the spotlight. |
| U5 | **10 to 12 car heats don't fit.** The mockup shows 7 rows. A full A-Main is 10 or more. | The bottom cars, often the ones nobody has named, fall off the card. | Over 8 cars, rows tighten from 44 to 36 points with names at 22 px. If they still don't fit, the card scrolls, with the leader and any open spotlight kept in view. The plan tests 12 cars at A++. |
| U6 | **The bottom edge belongs to iOS.** Hold to ask at the bottom right sits on the home-indicator swipe. | Swiping up there leaves the app mid-hold. iOS then cancels the touch (`pointercancel`), and if that isn't handled, talkback stays held until the 1 s timeout. | The layout keeps clear of the safe areas (`viewport-fit=cover` with `env(safe-area-inset-*)`). Hold to ask ends on `pointercancel` and `lostpointercapture`, not just on lifting, and uses `setPointerCapture`, so a finger sliding off the button doesn't let go. |
| U7 | **It must fit the window, not the iPad.** Split View, Slide Over and Stage Manager give the page a narrower window. | A layout that only checks portrait or landscape breaks in a half-width window. | Layout breakpoints go by the page's own width: two columns at 1000 points and over, one column under that, and under 600 points the rail becomes a bottom row. Orientation is never used. |
| U8 | **The now strip has three tool buttons.** Aa, Arrange and More sit beside the time left. | They're used once a night, and they take space and draw stray taps next to the most-read number on the screen. | One **More** button holds Text size and look (Aa), Arrange, Race Control and the PC's address. The strip keeps the club, the state, time left, the race and ON DECK. |
| U9 | **iPad Safari's own gestures fight the page.** A double tap zooms, a drag rubber-bands the whole screen, and a long press selects text. | Each one moves or covers the screen at the wrong moment. | `touch-action: manipulation` on every button (no double-tap zoom), `overscroll-behavior: none` and a fixed page where only the cards scroll inside, and `user-select: none` outside the typing sheet. Pinch-zoom stays allowed, for accessibility. |
| U10 | **Passes are hard to follow.** Rows jump to their new places twice a second. | The eye loses who moved where, and the pass is the story. | Rows slide to their new place over 150 ms (off under Reduce Motion), and a car that just gained a place shows a small up mark for 3 seconds. |
| U11 | **Battles aren't shown.** The gaps are numbers to read. | "Jake's on Mia's bumper" is the call. A number in a column is slower to read than a mark. | A gap of 1 second or less is drawn **bold with a bracket joining the two rows**. This is display only: the nudges already call battles (`LeadBattleMs`). |
| U12 | **The typing sheet sits under the keyboard.** | The iOS keyboard covers the bottom half, where the ask box was. | The Ask sheet opens at the **top** of the screen, with the field focused, Return sends, and the newest answer shows above the field. |
| U13 | **A press shows nothing until the PC answers.** | On a busy Wi-Fi that's a dead-feeling button for a few hundred milliseconds, and people tap again. | The button shows its pressed state **at once** (a dimmed "sending" look), then the PC's answer. The press id (section 4) makes a second tap harmless anyway. |

**Already right:** the PIN screen, the lost-PC state, the press ids and `want`, keeping the banner's height, 64-point buttons, the reading and contrast controls, and keeping everything on the track's Wi-Fi.

**Missing and worth adding later** (not in this change): a small "behind by" note when the iPad's view is more than 2 seconds old but the PC still answers, and a one-tap **Mute this iPad's earpiece** once the iPad plays the earpiece (section 7).

## 10. Build log

Built 6 Dec 2026 (Claude, for Asher), steps 1-7 and 9-10, in five commits:

| Commit | Steps |
|---|---|
| `dc137da6` | 1-3: `AnnouncerView`, `AnnouncerViewRules`, `AnnouncerJson`, publishing the view, `/api/announcer` |
| `4d9f16c1` | 4-5: `/api/announcer/press`, ids, the card check, the hold, arranging and reading (`AnnouncerTablet`) |
| `109b3490` | 6: the Announcer PIN |
| `d7178f70` | 7: the page, `/announcer`, and its icon |
| `a796435d` | 9: docs, glossary, 2.0 release notes, plus the lookback fixes below |

Step 8 (the iPad at the track) is Asher's, and is not done.

### Names: the plan against the code

| The plan says | The code has | Why |
|---|---|---|
| `AnnouncerJson.Write` | `AnnouncerJson.Body`, `Live` and `Answer` | `Body` is the whole view, `Live` the part that changes every tick (the clock), and `Answer` puts them together for a `v=N` request. |
| `WebServerService.Announcer.cs` holds the page | `WebServerService.Announcer.cs` holds the two API routes; the page is `WebServerService.AnnouncerPage.cs` | The page is about 800 lines on its own. |
| An **Aa** button in the now strip | **More → Text size and look** | U8 (section 9b) already moved Aa into More; the step text still said Aa. |
| The page's words "match the PC's and the relay's" | The PC's, from its constants (`BoothHands`, `AnnouncerControl`, `AnnouncerPressRules`, `AnnouncerTabletRules`), and the relay's high-contrast colors | The relay has no words for these buttons to match. The reading buttons (A, A+, A++, Contrast, Look, Done) are the relay's labels, typed here; the relay is frozen. |
| `/logo.png` in the brand block | `look.Logo`, the same logo markup the other Wi-Fi pages use | It already serves `/logo.png` when the club has a logo. |

### Where the build differs from the plan

- **Bring back (U3) is on the iPad only.** It undoes the PC's Not Now (`BoothLive.BringBack`): the card shows again, its kind stops resting, its weight goes back, and tonight's Not Now count is one less. A card that came up in its place steps back down. The PC's own Announcer screen doesn't have the button; the plan only asked for it on the iPad.
- **The clock is in every answer**, not counted on by the page. `/api/announcer` answers "same" plus the live part (`AnnouncerJson.Live`: the clock and the banner's freshness) when nothing else changed. The page draws exactly what the PC says, twice a second, so it can't run on under a red flag. The plan's counting-on was there to keep the version steady, and `Live` does that.
- **No look-watch script.** The other Wi-Fi pages reload when the club's look changes (`LookWatchScript`). The Announcer page gets its look in the view instead, so a change on the PC or on the iPad repaints it without a reload, which would drop a hold or an open sheet.
- **The car with no name.** The PC's running order still names a car with no profile by `NameFor`. The iPad says "Car 5" (`AnnouncerViewRules.SafeName`), so a transponder number can never reach it.
- **Spotlight shows twice.** A tapped row opens its lines under the row and on the **Spotlight** card, so the story is next to the name in a long order, and still where it was when the order scrolls.
- **The hold's watch** is a 200 ms timer on the PC, which lets a hold go 1 s after its last beat. A hold is only ever let go by the PC, never by the page.
- **Ask's answer** is read from the view (the PC's own ask answer), not from the press's answer, so it shows on every screen.
- **Local Screens lists the address.** The plan only gave the index page a line. The **Phone and tablet pages** card now has **Announcer:** with **Copy** and **QR code** (poster heading "ANNOUNCER"), since the PIN alone gave the announcer nothing to open.

### Lookback on steps 1-3

- Found: the view test passed because a control with no parent says `Visible` is true, so it never tested "the window shut". Fixed: the test sets `Visible = false` and drives `RefreshLive`.
- Found: duties for the day were worked out every tick for the view. Fixed: `AnnouncerMarshalDuties` keeps them for 5 seconds.
- Checked: the PC's Announcer screen still draws as before (the existing Announcer tests pass).

### Lookback on steps 4-5

- Checked: a retried Quiet stays quiet (the press says what it wants), a Say It for a card that has gone says "That card had changed. Nothing was said.", a hold with no beat lets go after 1 s, an unknown press is refused with a 400, and ids are kept per device, so two iPads can't collide.
- Checked: Correction finds the line by its words with transponders taken out, so a line the iPad saw is matched to the one the PC said.
- Left: presses wait up to 2 s for the UI thread. A PC stuck longer than that answers "The PC didn't answer", and the press may still happen. The page says so; it can't do better without the PC.

### Lookback on step 6

- Checked: the PIN is sealed with the other secrets, travels in a backup's keys, and is scrubbed from a copy. No other page's PIN opens the Announcer, and its PIN opens nothing else. Local Screens warns about a short PIN or one that matches another page's.
- Found and fixed in step 9: there was nowhere on Local Screens to get the address (see above).

### Lookback on step 7

Looked at in the built-in browser at 1180 x 820 and 820 x 1180, with a canned ten-car race (screenshots in `.claude/shots/`, not committed).

- Found: the page read the wrong JSON field names (`heatCaller`, `sayIt`, `notNow`). Fixed.
- Found: CSS `display` beat the `hidden` attribute, so the race screen showed under the PIN screen. Fixed with a `[hidden]` rule.
- Found: upright, the right column took a second grid row. Fixed with explicit rows.
- Found: the PIN screen kept polling, and Say It stayed turned off after a lost spell. Fixed.
- Found: the last race summary had no padding. Fixed.
- Found: the Arrange box lay across the bottom card, upright, so its Move buttons couldn't be reached. Fixed: it sits over the rail's empty middle. Pressing and holding a card's title now opens the box too, so there's always a **Done**.
- Found: upright, the cards stack left then right, but the PC moves a card within its own column, so Move Up on the first right card and Move Down on the last left card did nothing. Fixed: across the join both send the first right card to the left column (the stacked order doesn't change), then up one, a swap in presses the PC already has. A test proves the first press alone changes nothing on screen. Checked in the browser.
- Found: the page's button words were typed into its markup as well as its word table. Fixed: the markup is filled from the table, and a test checks every word the script uses is in it.
- Checked: landscape, upright, the reading sheet (all 18 looks and the club's), Contrast, Quiet → Talk Again, a tapped row's story, and Arrange.
- Not checked: Safari on a real iPad (Add to Home Screen, safe areas, the long-press menu on Hold to ask, rotation). That is step 8.

### Lookback on step 9

- The docs' button and page names were checked against the code. "Running order", "Talking points" and "Last race summary" are the PC's card names, in its case.
- The glossary has **Announcer PIN** and **Announcer page**. "Announcer" alone stays the spoken caller.

### Final lookback (whole branch)

Read the whole branch again against the plan (`git diff b7a60474..HEAD`), with a page whose view moves on by itself every 2 seconds, mid-race and between races.

- Found: Bring back (U3) was left out of step 7 and written down as held, when it needed nothing from Asher. Built: `BoothLive.NotNowWithUndo` and `BringBack`, `BoothNight.Take`, the `bringback` press, `CanBringBack` in the view, and the button where Not Now was. Tests: `AnnouncerBringBackTests`.
- Found: the words test compared the page's table with the constants it was built from, and five of its words (Say It, Not Now, Hold to ask, HeatCaller talks to the room, Ask) were typed on both screens. Fixed: the PC's buttons and the page now use the same named captions (`AnnouncerControl.SayItCaption` and the rest).
- Found: the press-and-hold timer on a card's title belonged to that title. The cards are drawn again when the view moves on, so a lift on the new title never stopped the old timer, and a plain tap mid-race could open Arrange. Fixed: one timer for the page, stopped by a lift anywhere. Checked in the browser with a view moving on.
- Found: upright, the running order and talking points split the height evenly, so a 10-car heat scrolled beside empty talking points. Fixed: the order gets twice the share in one column. All 10 rows show at 820 x 1180.
- Checked between races: the next heat's grid with its marshals, Ask opening its box, and the answer shown in it.
- Checked: the screenshots were taken again after these fixes.
- Left: Safari on a real iPad (step 8, Asher).
- The full `check.cmd app` first ran 14,048 passed and 2 failed. Both were source-pin tests that looked for code where it used to be: `BugHunt8FBTests` bounded by `private void RefreshLive()`, now `internal`, and `BugHunt24_Requests_D` looking for the on-deck time in `AnnouncerControl.cs`, now in `AnnouncerControl.View.cs`. The code still does both; the tests now look in the right place.
