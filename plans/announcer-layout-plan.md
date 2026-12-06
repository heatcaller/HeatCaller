# Announcer screen: the banner layout with columns you arrange (2.0)

From 6 Dec 2026. For 2.0 only (`next`).

Asher, looking at the 2.0 preview's Announcer screen: "this is a lot of real estate for settings that can be put on another menu. give me 6 options on how fit the things that announcer needs to see on one screen and glancable." Six layouts were drawn (mockups: https://claude.ai/artifact/TFJ6rbEMRdKgU9LjwGq7L4). He picked the second, the teleprompter banner: "build 2 with customizable column. us build it skill".

## 1. What is wrong now

The co-announcer card (`AnnouncerControl.Booth.cs`, `BuildBoothCard` and `BuildBoothRowsOnce`) holds, top to bottom: Quiet and You Take It, the card's heading and lines, Say It and Not Now, **HeatCaller talks to the room**, then the setup rows MainForm hands in: **Mic:** and **Comes in from:** with **This mic can't hear the speakers** and the mic's line (`AnnouncerControl.Mic.cs`), **Earpiece:** and its line (`AnnouncerControl.Ear.cs`), **Hear what I say (on this PC only)**, **Keep what's heard until 6am**, **Answer "HeatCaller, ..." said on the mic** and the hearing line (`AnnouncerControl.Hearing.cs`), then the ask row: the ask box, **Ask**, **Hold to ask**, **Juniors too (sent to ElevenLabs)**, **Chat**, and the answer line (`AnnouncerControl.Ask.cs`, `Talkback.cs`, `Chat.cs`).

On a 1080p screen that card takes about two thirds of the height before the running order starts. Most of it is set once per PC and never touched during a race.

## 2. What it becomes

Top to bottom, as the Option 2 mockup draws it:

1. **The now strip**: the state, the clock, ON DECK, the names-not-checked link, **Race Control**. The clock says what is LEFT, in big letters, by whichever way the race is set to end: "2:48 left" for a timed race, "Lap 14 of 20" for a race to a lap count, with the time gone beside it, smaller ("02:12 elapsed"). Before the green it says how long the race will be ("5:00 race", "20 laps"); a warm-up counts down its own time; finished, and practice or an open session with no end, show the time gone as before. Laps first, then time, as Race Control's countdown line (`GetCountdownText`). As wide as the longest it can say ("100:00 left", "Lap 999 of 999"), so the strip never hops. Added 6 Dec 2026 at Asher's request, on an announcer's review of the iPad Announcer plan (PR 461 section 9a): "add that all in and make the changes".
2. **The banner**: one strong band across the page. On the left, the card's heading, its big line and its small line, the big line at about twice the body size so it reads from a step back. On the right, **Say It** and **Not Now** stacked, then a divider, then **Quiet** and **You Take It** stacked, the biggest buttons on the page. The Quiet / handed-over heading (`HandsHeading`) shows in the banner's heading line, as it does on the card now. **Tonight's counts** and **How Did HeatCaller Do Tonight?** show in the banner after the night's last race, where they show on the card now.
   - While the card says **Nothing to hand you right now.** or **The race is yours.**, the banner keeps its height. It must not hop as nudges come and go (the same rule the spotlight follows: `ReserveLines`).
   - Colors come from the theme (`AppTheme`), so it works in every soundscape look. A dark band in the light look, as drawn. Text and buttons on it must keep 4.5:1 contrast.
3. **The columns** (section 3): the running order, the talking points, the spotlight and the last race summary, in two columns.
4. **The ask bar**, pinned under the columns: the ask box (wide), **Ask**, **Hold to ask**, **Chat**, then the status chips (section 4), **HeatCaller talks to the room**, and a gear button that opens **Co-announcer Settings**. The answer line sits right under the bar.

Only the banner and the ask bar need the co-announcer. Without it (`BoothOn` false), neither shows and the page is the now strip and the columns, as the beta's Announcer screen is.

## 3. The columns you arrange

Two columns under the banner. Four cards: **Running order**, **Talking points**, **Spotlight**, **Last race summary**.

- Each card is in the left column, the right column, or hidden. Within a column, the cards are in the order you set.
- By default: left is Running order then Spotlight; right is Talking points then Last race summary. That is today's page.
- The line between the columns can be dragged. Where it sits is kept as a share of the width (0.25 to 0.75, default 0.5), so it holds when the window is resized. The column widths still never go below what `SideWidth` protects today (the order's headings, the spotlight picker's longest name, Clear Points), and the drag stops there.
- In a column, Running order and Talking points take the height that is left (shared equally if both are in one column). Spotlight and Last race summary are as tall as their lines (`KeepLowerCards` still caps them).
- An empty column is not shown: the other one takes the whole width, and the line can't be dragged.
- To arrange: a right-click on any card's caption gives **Move to Left Column** / **Move to Right Column**, **Move Up**, **Move Down**, **Hide This Card**. Hidden cards come back from **Show Hidden Cards** in the same menu and on the gear's menu, and **Put the Cards Back** returns the default.
- Kept in `AppSettings` (two new settings: the arrangement as a short string, the share as a number), saved as they change, per PC. A missing, unknown or broken value falls back to the default for the cards it doesn't name.

**Rules as pure static functions**, away from the control (CLAUDE.md), in a new `AnnouncerColumns.cs`: the arrangement type, `Default`, `Parse` / `Write` (a broken string never throws; every card ends up exactly once), `MoveTo`, `MoveUp`, `MoveDown`, `Hide`, `Show`, `ClampShare`, and which column(s) show. All tested without a form.

## 4. Co-announcer Settings (a window of its own)

Opened from the gear in the ask bar, and from a status chip (which opens it at that chip's part). The rows move there as they are, in four groups with captions, matching the mockup's settings board:

- **Your mic**: **Mic:**, **Comes in from:**, **This mic can't hear the speakers**, the mic's line.
- **Your earpiece**: **Earpiece:** and its line.
- **Hearing what you say**: **Hear what I say (on this PC only)**, **Keep what's heard until 6am**, **Answer "HeatCaller, ..." said on the mic**, the hearing line.
- **Asking and the room**: **Juniors too (sent to ElevenLabs)**, **HeatCaller talks to the room** (the same setting as the switch in the ask bar; the two stay in step).

The controls stay the fields they are on `AnnouncerControl` (their hooks, saves and tests stay as they are); only where they are placed changes. The window is made once, owned by the Announcer window, and hidden, not disposed, when closed. Words stay as they are, character for character, except the earpiece line below.

**Status chips** in the ask bar, one each for the mic, the earpiece and hearing words. Each shows a dot and a short word: fine (green), something to check (amber, with the row's own line as its tooltip), or off (gray). They read the same lines the rows show (`EarMarkNow`, the mic's and the hearing's lines), so there is no second rule. Clicking one opens the window at its group.

**The earpiece line.** "The earpiece is the speakers' output, so the room would hear it. Pick another output." is right, but doesn't say why it thinks so. HeatCaller takes Windows' default output to be the speakers, since its voice plays there. New wording, in `EarRules.WhyNotUsable`: "This is Windows' default output, where HeatCaller's voice plays, so the room would hear the nudges. Pick another output, or make the speakers the default in Windows." Its tests move with it.

## 5. Steps

Each step builds, passes its tests, and is committed before the next.

1. **AnnouncerColumns**: the pure rules and their tests (section 3).
2. **Co-announcer Settings**: the window, the rows moved into it, the earpiece wording, and the chips. The card loses the rows. Update the tests that look for the rows on the card (`ChatBetweenRacesTests` and others that use `ChatButtonOnCard` or the rows' parents).
3. **The ask bar**: the ask box, Ask, Hold to ask and Chat move from the card to the bar, with the answer line, the room switch and the gear.
4. **The banner**: the card becomes the band; Quiet and You Take It move into it. F13, F14 and F15 are unchanged.
5. **The columns**: the two bands of cards (`_topBand`, `_bottomBand`) become two arranged columns with the draggable line, the caption menus, and the settings kept. `LeastHeight` (which AnnouncerForm uses for its least height) still holds for every arrangement.
6. **Words and docs**: the glossary gets **Co-announcer Settings** and the banner's name; the 2.0 user guide pages that show the card (`website/docs/announcer/voice.md` and the co-announcer pages) say where the rows went; 2.0's own release notes (not `release-notes.md`).
7. **The clock says what is left**: the now strip's clock as section 2 says, from a pure rule (`NowClock`) with its tests.
8. **Lookback**: read the build against this plan and the mockup, fix what it finds, and write it down in section 6.

## 6. Build log

Built 6 Dec 2026 on `claude/project-thread-r2q220`, against `next`.

**Step 1, the rules** (`6d5a3043`). `AnnouncerColumns.cs` holds the arrangement and its pure rules. They write it as a short string (`L=order,spotlight;R=talk,summary;H=`), and `Parse` never throws: a card named twice keeps its first place, and a card not named goes to its home column. The other rules are `MoveTo`, `MoveUp` and `MoveDown`; `Hide`, which refuses the last card shown; `Show`, which returns a card to its home column; `ClampShare`; `Widths`, which squeezes both columns when there isn't room for both leasts; and `ShareFromDrag`. 30 tests.

**Step 2, Co-announcer Settings** (`03a60b3f`). The mic, earpiece, hearing and asking rows are built into four groups at the first refresh, as before (the 3 Dec bug), and moved into a window that is made on first open, hidden on close, and never disposed while the page lives. The chips take their line and their dot from one rule each (`MicWords.Status`, `EarStatusNow`, `HearingStatusNow`), so the row and the chip can't disagree. The new earpiece line is in `EarRules.SpeakersLine`. The room switch has a twin in the window, kept in step.
- Lookback: talkback's "Pick a mic above" pointed at nothing once the mic moved. It now says "in Co-announcer Settings", with a test. There's no icon set in the app, so the gear is a button that reads **Settings**, named "Co-announcer Settings" for screen readers and in its tooltip.

**Step 3, the ask bar** (`6049cba4`). The box, **Ask**, **Hold to ask** and **Chat** are on one line; the chips, the room switch and **Settings** are on the line under it (a `SplitBar`, the right half wrapping under the left on a narrow window). The answer line sits under the bar.
- Lookback: the mockup draws the bar as one line. At the 1000px the window opens at, the two halves need about 1,240px, so it would wrap anyway. Two lines it is.

**Step 4, the banner** (`e277d59b`). `BoothBanner` is placed by hand. The heading gets 1 line, the big line 2 (at twice the body size) and the small line 2, kept by its text rather than `Visible`, so the band holds its height as lines come and go. A line longer than its reserve grows the band rather than being cut. The buttons go under the text when the text would have less than 300px. Colors come from the look's sidebar, and the muted gray is lifted until it reads at 4.5:1 in every look (tested over `Looks.All`). **Say It** is the primary button. Two catalog entries were added: the Announcer with the co-announcer on, at full width and narrowest.
- Lookback: the band needed a guard for the layout pass that setting `Padding` starts before its parts are in. Looks change only on a restart, so the colors are taken at construction and on layout; no repaint check is needed.

**Step 5, the columns** (`51f9e4e5`). `AnnouncerCardColumns` replaces the two `Beside` bands; the four cards are the same objects, moved in. The running order and the talking points take the height their column has left, shared equally when both are in one. When both columns end with a card that is as tall as its lines, the two are given the same height, so the bottom row ends level as before. Each card's least width is what `SideWidth` used to protect. The right-click menu is on each card (`ContextMenuStrip`, so a right-click anywhere on it, caption included), and **Settings** in the ask bar is now a menu too: **Co-announcer Settings**, **Show Hidden Cards**, **Put the Cards Back**. The new settings are `AnnouncerCards` and `AnnouncerColumnShare`, in the settings table as shown settings. Tab order follows the arrangement. Tests: the default layout, a saved arrangement, hide and show, the last card can't be hidden, a card moving between columns, the drag and its stops, Put the Cards Back, and six arrangements checked at their least height with no card cut or overlapping another.

**Step 6, words and docs** (`091e2ab3`). `voice.md` says where the rows went, quotes the new earpiece line, and has an **Arranging the cards** section. The glossary gains **Co-announcer banner**, **Ask bar** and **Co-announcer Settings**. 2.0's notes are in `website/docs/release-notes-2.0.md`, kept out of the published site like the beta's.

**Step 7, the clock says what's left** (`5c869d0b`). Added at Asher's request (6 Dec 2026). `NowClock.Words` is a pure rule, tested on its own and on the page. It shows "2:48 left" or "Lap 14 of 20" (the lap the real leader is on, never past the last) in the big face, with "02:12 elapsed" beside it, small. With both limits set, it shows whichever will end the race, by the time-left calls' own rule (`ClockEndsTheRace`), so the clock and the voice agree. Before the green it says "5:00 race" or "20 laps"; a warm-up counts down. A finished race and an open session show the time gone. Both labels are `SteadyLabel`s sized for "Lap 999 of 999" and "100:00 elapsed", so the strip doesn't hop.

## 6a. Lookback (step 8)

Read against this plan and the Option 2 mockup, with pictures of the screen taken from the layout catalog's race (made-up data, not the app):

- **Fixed: hidden cards came back.** `AnnouncerCardColumns` checked `Visible` before setting it, which is the off-screen trap. A card hidden while the window wasn't on screen read as hidden already and showed again. It's now set every time, with a test that hides a card off screen and then shows the window.
- **Fixed: words still saying "above".** "Pick a mic above to hear words." is also the Hearing chip's tooltip in the ask bar, where nothing is above. It now says "Pick a mic under Your mic to hear words." Chat's "Pick a mic above to chat." and "Pick an earpiece above..." show under the ask bar; they now say "in Co-announcer Settings". Tested.
- **Fixed: practice.** Practice sets a time limit only to drive Race Control's ring, which the time-left calls already ignore. The clock would have said "x left" in practice. It now shows the time gone, as the plan says. Tested.
- **Fixed: the guide's heading.** It's now **The co-announcer banner**, keeping its old anchor, so links still land. "The card says" lines for messages that now show under the ask bar say so.
- **Fits on one screen?** With the co-announcer on, in a race, the page's least is 952px at 1000 wide. The real window grows to that (`AnnouncerForm.FitToScreen`), so it fits a 1080p screen. It scrolls on a 768-high screen, as the beta's page already did at 1280x720. The catalog's stand-in window is a fixed 860 high, so the layout report lists it as scrolled; it found nothing cut or overlapping at any size.
- **Staggered starts:** the clock uses the same race time the time-left calls use, so in a staggered field on each driver's own clock it shows the field's window, as the voice does.
- **Not tried by hand:** a real right-click and a real mouse drag of the line. The tests go through the menu's items and `DragLineTo`. There's also no way to move the line from the keyboard; the cards' menus open with Shift+F10 on anything focusable in them.
- **Left as is:** tonight's counts still say "1 said from the card". It's the line the banner hands you, and the glossary says the banner was called the card.

## 7. Not in this change

- The other five layouts.
- A Big text switch (Option 6's idea). Worth its own small change later.
- Anything in the relay. Nothing here touches it.
