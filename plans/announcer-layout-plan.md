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

(Filled in as the steps are built.)

## 7. Not in this change

- The other five layouts.
- A Big text switch (Option 6's idea). Worth its own small change later.
- Anything in the relay. Nothing here touches it.
