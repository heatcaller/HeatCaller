# Call Up's right-click, a "Where we are" segment, and their settings

28 Nov 2026, asked for by Asher: "add more options to a right click on the call up button on next steps. marshals by name, what race is next, what should be in inspection, who should be thinking about getting going." Then: "also plan an AI commentary segment that goes through where you are in the night and the call ups. make same options configurable in the voices tab."

**Status:** steps 1 to 4 and 7 (the menu on both buttons, its words, the automatic lines and their settings, the docs) were built on 28 Nov 2026 and merged as #371. Step 5 (the "Where we are" segment) was built the same day and merged as #375. Step 6 (the phone remote's MORE CALLS) was built on 29 Nov 2026 on `claude/remote-call-menu`. Sections 6, 7 and 8 look back against this plan.

## 0. Where things stand now

- **Call Up** is on Race Control's flag row after the flag (F12, and `callup` on the phone remote). It is `_btnBarCallUp` in `RaceControlControl.cs`. Its press is `CallUpNow` in `RaceControlControl.BetweenRaces.cs`.
- Its right-click menu, `BuildCallUpMenu`, has four items: **Push the next race back 1 minute**, **Call up two races out**, **Marshals only**, **Not checked in**. Each item is greyed out or hidden when there is nothing to call. That is worked out when the menu opens.
- Everything the calls say comes from `GapFacts` (`BetweenRaces.cs`). It holds the next race, its drivers, its marshals with their posts, who is not checked in, the race after it, and when the next race is due. `GapFactsNow` builds it, and it holds the call back when the phones and the PA disagree about which race is next.
- The words are pure static functions in `GapWords` (`CallUp`, `TwoOut`, `Marshals`, `NotCheckedIn`, `LongBreak`). Every line is counted in `GapState`, which the Announcer screen's director shares, so manual and automatic calls keep one spacing.
- The automatic lines are switched on and off in **What it says** on the **Between races** card. The card is `BetweenRacesCard.cs`, on the Voice page's **AI Commentary** tab.
- Tech already exists, but only as a gate at check-in: a driver is Done, Failed, or Waiting (`CheckInControl.ReadinessOf`, `RaceControlControl.DeskJudgesTechFor`). Nothing checks cars after a race (no impound, no "top three to tech").
- AI segments are `SegmentKind` and `SegmentSpec` in `CommentaryBudget.cs`. Each one has a facts builder in `CommentaryDirector.cs` and a writing brief in `CommentaryService.cs`, as `MidMeetingStandings` and `ComingUpNext` do.

- The run sheet (Today page) has its own button, **Call to the Stand**, on the current race card (`NowCard` in `TodayControl.cs`). It runs Race Control's `CallUpNow` through `today.CallUp` (`MainForm.Pages.cs`) and shows the answer under the buttons. It has no right-click today.

**Decided (28 Nov 2026, Asher):** the menu goes on **Call to the Stand** on the run sheet, which is the button Asher meant, and on Race Control's **Call Up** too. Both get the same menu from one builder. See section 5 for every decision.

## 1. The new right-click menu

Most of the new items are submenus, so a long night doesn't give a menu 20 lines tall. Every item says one line straight away, the way the current items do. Each item's tooltip shows the exact words it will say, so the director knows before clicking.

```
Push the next race back 1 minute
─────────────────────────────
What's next                  ▸  Next race only
                                Next three races
Call up two races out
Get ready                    ▸  Three races out
                                Everyone in the next 15 minutes
─────────────────────────────
Marshals                     ▸  All marshals for Heat 3
                                ──────────
                                Sam - Turn 1
                                Bill - Turn 2
                                Priya - Turn 3
To tech                      ▸  Everyone still to inspect (next 3 races)
                                ──────────
                                Frank (Heat 3)
                                Joe (Heat 4)
Not checked in
```

**Marshals by name.** The submenu lists each marshal of the next race with their post, built from the same `MarshalAssigner` list the marshals call uses. Clicking a name calls that one person: "Sam, you're marshalling Turn 1 for Heat 3. Out to your post please." **All marshals** does what **Marshals only** does now, so it replaces that item. Calling one name doesn't use up the once-a-race marshals call, because a director chasing one late marshal hasn't called them all.

**What's next.** "Next up, Heat 3 for Box Stock. Then Heat 4 for Mod, and Heat 1 for Buggy." It uses the same list as the phones (`UpcomingRaces`), so the PA and the phones never name different races. A race that has a run-sheet time is said with it: "Heat 3 at about 7:40."

**Get ready ("who should be thinking about getting going").**
- *Three races out:* "Heat 5 and Heat 6 drivers, you're three races away. Batteries in, cars ready."
- *Everyone in the next 15 minutes:* uses each race's due time (`RaceEta.ScheduledUtc` and the minutes late) and names the races inside the window: "Heats 4, 5 and 6, you're all on in the next 15 minutes. Start getting ready." With no run sheet that item is greyed out and its tooltip says why.
- More than four drivers in one race are called by race, not by name, the way **Not checked in** turns a long list into a count.

**To tech ("what should be in inspection").** Drivers in the next three races whose tech is Waiting or Failed:
- Waiting: "Frank, Joe, bring your cars to tech before Heat 4 please."
- Failed: "Frank, your car still needs to pass tech before Heat 3."

This only shows when the desk runs tech tonight. One name says that driver alone.

**Not checked in** stays as it is.

### Where the code goes

- `GapFacts` gains `Upcoming`: up to four races, each with its id, round, class, spoken driver names and due time. It also gains `NeedsTech`: name, race id, and Waiting or Failed. Both are filled in `GapFactsNow`. The 5-second cache already keeps this cheap.
- The tech gate moves out of the window, so Race Control can read it without the check-in page. `ReadinessOf`'s tech part becomes a pure static `TechGate.For(profile, inspection, judgesTechFor)` in a new file, and `CheckInControl` calls it.
- New pure words in `GapWords`: `MarshalOne`, `WhatsNext`, `GetReady(races, window)`, `ToTech(needs)`. The window-based choice ("which races are due inside 15 minutes") goes in a pure function too, `GetReady.RacesWithin(upcoming, now, window)`.
- `CallUpChoice` gains `MarshalOne(name)`, `WhatsNext(count)`, `GetReady(kind)`, `ToTech(name?)`. That makes it a small record rather than an enum. `CallUpNow` keeps its refusals: not over a race, not while muted, and the "already called" guard for each kind.
- `GapLine` gains `WhatsNext`, `GetReady` and `Tech`, appended at the end, so the shared spacing counts them. `GapState.Said` records the manual ones; one name doesn't count as the whole line.
- One builder makes the menu for both buttons. `BuildCallUpMenu` becomes `internal ContextMenuStrip CallUpMenu()` on Race Control, and it gives each button a menu of its own, because a strip can't belong to two controls. The submenus are filled in `Opening` from the facts read at that moment, so a name never comes from an old list.
- **Call to the Stand** gets a `CallMenu` hook on `TodayControl`, the way `CallUp` is passed in now. `NowCard` attaches the menu to `_btnCall` and shows what each item said back under the buttons, the way a click does now. Its tooltip says "Right-click for more calls."
- The phone remote gets the same items later (step 6 below), not in the first build.

## 2. The "Where we are" AI segment

A short piece from the commentary, between races, that tells the room where the night is and who needs to move: "That's qualifying round two done, 14 races of 31. Mains are on at about 9:15, and we're running six minutes late. Heat 3 Box Stock, you're up next. Heat 4, get your cars ready. And Frank, the tech table is waiting on you."

### What it's given (exact facts only)

- Where the night is, from what is already worked out for the Next Steps run sheet (`NightPlan`, `NightPace.Report`): races run and planned, the part of the night ("qualifying round 2 of 3", "the mains"), when the next part starts, and how late the night is running.
- What's next and the call-ups, from the same `GapFacts` the menu uses: the next race, two and three races out, marshals by name, not checked in, still to tech.
- Which parts the club has switched on (section 3). A part that is off is never handed to the model, so it can't say it.

The writing brief, in the way `MidMeetingStandings` does it, says: use the times, counts and names exactly as given; don't make up a time or a race; don't call a provisional order a result; at most N sentences (from the card's length); call-ups last, because they are what the room has to act on.

### Rules so it can be trusted (stale calls: trust over chatter)

- The facts carry the next race's id and the time they were read. The line is checked again just before it plays. If the next race has changed, or a named driver has checked in or passed tech since it was written, it is **dropped, not said**. A wrong call-up sends a driver to the wrong stand. Its time is checked the same way: "about 7:40" is only said if the time is still true to the minute.
- When the segment runs, it **is** that gap's call-up. It is counted through `GapState.Said` for every part it covered (CallUp, TwoOut, Marshals, and so on), so the written call-ups don't then say the same thing again. If it's dropped or the relay can't write it, the written call-ups go out as usual. The fallback is `BrainFallback.Templates`, because a call-up has to happen.
- **The option to run it again (decision 3).** Two ways:
  - A tick box under **Where we are**: **Say the call-up again after it**. When it's ticked, the written call-up follows the segment. It's off by default.
  - A right-click item, **Say Where We Are again**, that replays the segment's audio from tonight's kept audio, the way Play Again does. It only appears while that piece is still true: the same next race, and nobody it named has since checked in or passed tech. Otherwise it's greyed out, and its tooltip says why. A press of **Call Up** or **Call to the Stand** after the segment isn't refused as "already called". It says the written call-up as a repeat.
- Its tier is Core, at most once per gap. Its spoken title is "Where we are".
- **Hear the Gap** on the card plays a sample of it, with sample names when the night has no facts.

### Where the code goes

- `SegmentKind.WhereWeAre`, appended at the end (the comment there says why). Its `SegmentSpec` goes in `CommentaryBudget.cs`, its facts in `CommentaryDirector.cs`, and its brief and short title in `CommentaryService.cs`. It gets a `ShowBlock` title.
- A pure `WhereWeAreFacts.From(nightPlan, paceReport, gapFacts, parts)` builds the facts block, so it can be tested without a form or the relay.
- The relay's prompt list gets the new kind if it checks kinds (check `relay/src` first). A relay change needs a deploy.

## 3. The settings on the Voice page (AI Commentary tab, Between races card)

"Make same options configurable": every kind of call the menu can make gets a tick box. The automatic gap uses the same boxes, and so does the "Where we are" segment.

Under **What it says**, beside the current boxes:

- **Call-up: what's next** (next race, or next three races: a drop-down)
- **Call-up: get ready** (three races out, or the next N minutes: a drop-down plus minutes)
- **Marshals by name** (each marshal called on their own, instead of one list)
- **To tech** (drivers in the next N races who still need tech; only when the desk runs tech)
- **Where we are (written by the commentary)**, with its own row of ticks for what it may cover: **Where the night is**, **Running late or early**, **What's next**, **Call-ups**, **Marshals**, **Not checked in**, **To tech**

**Defaults (decision 5): all on**, including **Where we are**, in the settings and in every preset. Just the call-ups is the exception: it has no commentary, so its **Where we are** stays off. Three things follow from that:
- A club that updates will hear the new lines on its next night without ticking anything. The release notes must say so plainly, and say where to turn each one off.
- With everything on, a gap holds more lines. The gap's cap on lines (**At most … lines**) and its spacing still apply, and **Where we are** standing in for the separate call-ups keeps the gap from getting longer. Hear the Gap is checked with every preset, so no preset's gap runs over its time.
- **Where we are** uses the commentary's allowance. When commentary is off, or the month's allowance is spent, the written lines go out instead.

**Get ready (decision 4):** by time, the next **15** minutes by the run sheet. With no run sheet, or no time for those races, it falls back to "three races out". The card's drop-down picks the minutes, and the fallback is said in its hint.

The right-click menu shows every item whatever is ticked. The boxes are for what the gap says by itself. This is the same rule **Two races out** and **Not checked in** follow now.

Settings: new `BetweenRaces...` properties in `AppSettings`, carried through `GapRules.From` and `To`, with every preset (`GapPreset`) setting each one. The search words in `MainForm.Navigation.cs` get "tech", "inspection", "get ready", "where we are".

## 4. Steps

1. **Facts.** `TechGate` out of the window, `GapFacts.Upcoming` and `NeedsTech`, and `GetReady.RacesWithin`, with tests.
2. **Words.** `GapWords.MarshalOne`, `WhatsNext`, `GetReady`, `ToTech`, with tests on every count (one name, four names, more than four, no class, no run sheet).
3. **The menu.** The submenus, tooltips that show the words, `CallUpChoice`, refusals and spacing counts, on both **Call Up** and **Call to the Stand**. Tests that drive `CallUpNow` without a form, the way the current Call Up tests do, and a test that both buttons get the same items.
4. **The automatic lines and settings.** Four new `GapLine` kinds in `GapState.CallOrder` and `DueNext`, the boxes on the card, the presets, and Hear the Gap.
5. **"Where we are".** The segment, its facts, its brief, the drop-if-stale check, the count as that gap's call-ups, and the template fallback. Relay deploy if needed.
6. **Phone remote.** The same choices on the phone's Call Up (relay page plus `RunRemoteCommand` actions such as `callup:marshal:<name>`). Relay deploy.
7. **Docs.** `race-control/running-a-race.md` (the Call Up row and the flag-row section), `announcer/commentary.md` (Between races, What it says, the new segment), and release notes. Button and menu names copied from the code.
8. `check.cmd`, ALL GREEN.

Steps 1 to 4 are one pull request. Step 5 is a second, and step 6 a third.

## 5. Decisions (answered by Asher, 28 Nov 2026)

1. **Which button.** "It's the call to the stand button on run sheet." The menu goes on **Call to the Stand** on the run sheet's current race card, and on Race Control's **Call Up** as well, from one builder (section 1).
2. **Inspection.** Pre-race tech from the check-in desk: drivers in the next three races whose tech is waiting or failed. Tech after a race (top three to tech, impound) isn't part of this plan.
3. **Where we are and the call-ups.** The segment stands in for that gap's written call-ups, with the option to run them again: a **Say the call-up again after it** tick box (off), and **Say Where We Are again** on the right-click while it's still true (section 2).
4. **Get ready.** By time, the next 15 minutes by the run sheet, falling back to three races out when there are no times.
5. **Defaults.** Everything on, in the settings and every preset. Just the call-ups is the one exception: it keeps **Where we are** off, since it has no commentary. The release notes must say so (section 3).

## 6. Look back (28 Nov 2026, after building steps 1 to 4 and 7)

Each part of sections 1 and 3 against what was built on `claude/call-up-menu`.

**Built as planned**

- The menu, with the layout in section 1, on both **Call Up** and **Call to the Stand**, from one builder (`CallUpMenu`). Each button has its own copy, because a menu can belong to only one control. The run sheet asks for its copy on the first right-click, since Race Control may not exist yet when the run sheet is built.
- Every item's tooltip shows its exact words, or why it's greyed out. That includes each marshal's and each driver's name, which needed `MenuTips.AttachItem`, because those names are rebuilt every time the menu opens.
- **What's next**, **Get ready** (three out, or the time window), **Marshals** (all, or one by name), **To tech** (everybody, or one by name), and **Not checked in**.
- Calling one name doesn't use up that gap's marshal or tech call. What's next, Get ready and Everyone to tech do count, so the gap doesn't say them twice.
- Picking the same item twice within 30 seconds says it once, tracked separately for each item and each name (`WhyNotSayAgain`).
- `GapFacts.Upcoming` and `NeedsTech`, and four new automatic lines: three new `GapLine`s, plus Marshals by name as a way of saying the marshal call. Get ready is said once per race; What's next and To tech once per gap.
- The settings on the Between races card, the presets, and the search words. Every new line is on in every preset (decision 5).
- Get ready works by time, falling back to three races out (decision 4).
- The docs and the release notes, which say the new lines are on and where to turn each one off.

**Built differently, and why**

- **Tech gate.** It didn't move out of the check-in window into a new `TechGate`. Race Control already had the same rule as a pure function, `UninspectedDriversOf`, which the Next Up bar's "not through tech" uses. That function now returns who and whether they failed (`UninspectedOf`), so the PA and the Next Up bar can't disagree.
- **`CallUpChoice`.** It stayed an enum, with new members and a `who` argument on `CallUpNow`, instead of becoming a record. The phone remote's `callup` still means the plain call-up, and nothing else had to change.
- **Window logic.** It went into `GapWords.GetReadyRaces`, not a separate `GetReady.RacesWithin`.
- **Order of the lines.** What's next goes before two out and get ready, not last. It's talk, so it counts toward **Most lines in one gap:**. Placed last, it was nearly always crowded out by the calls ahead of it, which get past that limit. A test checks that it still fits in a default four-line gap.
- **Search words.** These are "get ready", "what's next", "to tech" and "marshals by name". Plain "tech" and "inspection" already find the Tech Inspection pages, and "where we are" waits for step 5.
- **Just the call-ups.** It is Quiet, so What's next (talk, not a call) still says nothing there. Its description now reads "Quiet: call-ups, marshals, get ready and to tech only."

**Checked by test**

- Every preset still calls the next race up, and says get ready and to tech, in Hear the Gap's sample gap.
- The menu's words, refusals and booking are all pure (`MenuCall`, `BookMenuCall`) and are tested without a window.
- The run sheet's card takes its menu once, and waits while Race Control has none.

**Not built yet (later pull requests, as planned)**

- Step 5, the "Where we are" commentary segment. That includes its tick boxes, **Say the call-up again after it**, and **Say Where We Are again**.
- Step 6, the same choices on the phone remote. The remote's **CALL UP** is still the plain call-up.

**Left as it was**

- **Call-up: two races out** stays off by default. Decision 5 covered the new lines, not this one.

## 7. Look back (28 Nov 2026, after building step 5, "Where we are")

Section 2 and the Where we are parts of section 3, checked against what was built on `claude/where-we-are`.

**Built as planned**

- **A new segment.** `SegmentKind.WhereWeAre`, appended, in the Core tier and said once for each next race, with "Where We Are" as its spoken title.
- **Its facts.** These are where the night is, how late it's running, the running order and the calls, with the calls given last (`WhereWeAreFacts.Block`). A part that is unticked is never handed to the model.
- **Its brief.** Use every race, name, post and time exactly as given; add nothing; and say nothing about who might win.
- **It stands in for the call-ups.** When it's heard, every call it covered is booked as said (`GapState.SaidWhereWeAre`), so the written lines don't say them again.
- **The written call-up waits for it.** It waits a few seconds to see whether Where we are is being written (`WhereWeAreGrace`, 6 s), and up to 30 s while it is (`WhereWeAreWait`). It goes at once if the write gives up or is dropped (`WriteStarted`, `WriteGaveUp`, `WhereWeAreLetGo`). It doesn't wait at all with commentary off, with the announcer muted, or while On Air has the gap.
- **The check before it plays** (`WhereWeAreFacts.WhyStale`). It's dropped if the next race changed, someone it names checked in or passed tech, the marshals changed, or a time it gives moved or passed.
- **Decision 3, "with the option to run again":**
  - a **Say the call-up again after it** tick box, off by default;
  - **Say Where We Are again** on the right-click, which replays the kept audio and is greyed out with the reason once it's no longer true;
  - a **Call Up** press straight after it, which says the written call-up as a repeat rather than "Already called up".
- **Settings.** It's on in every preset but Just the call-ups (decision 5). The tick boxes on the card cover its seven parts and **Say the call-up again after it**.
- **The rest.** Hear the Gap plays it first when the commentary is on. NightPace still records when the race was called (`RaceCalledUp`). The search words, the docs and the release notes are done. The relay needed no change.

**Built differently, and why**

- **Where the night is.** It's worked out from tonight's program and run sheet in Race Control (`NightWhereOf`), not from `NightPlan` or `NightPace`. Race Control already holds the program and the run sheet, and the figures go out with the gap's own facts, so the check before it plays compares like with like.
- **Its facts builder.** It is `WhereWeAreFacts.Block(facts, rules, now)`, not `From(nightPlan, paceReport, gapFacts, parts)`. The parts are on the rules.
- **No `BrainFallback.Templates`.** If it can't be written, the written call-ups are the fallback, through the wait being let go. A template version of Where we are would have said the same as those lines, only longer.
- **It's allowed at Light but not at Quiet.** It's talk written by the commentary, like What's next.
- **No sentence count in the brief.** The card's **Longest a line can run:** is already added to every line in the gap, and a number in the brief would contradict it.

**Checked by test** (`WhereWeAreTests`, 26 tests)

- The facts and what each tick box leaves out, and where the night is, worked out from the program.
- The check before it plays.
- How the call-up waits and lets go, what Where we are books, and Say the call-up again after it.
- Say Where We Are again, and the Call Up press straight after it.
- Hear the Gap, with the commentary on and off.
- The director's and the Announcer screen's wiring.

**Found in this look back, and still to do**

- **Coming up next** stands down once Where we are has given the running order, so the gap doesn't say what's next twice. Found in this look back and fixed.
- Step 6, the phone remote, isn't built.
- Step 6, the phone remote, was built on 29 Nov 2026: see section 8.

## 8. Look back (29 Nov 2026, after building step 6, the phone remote)

Step 6, checked against what was built on `claude/remote-call-menu`.

**Built as planned**

- **The same choices.** Every item on Call Up's right-click is on the phone: **Push the next race back 1 minute**, **What's next** (one or three), **Call up two races out**, **Get ready** (three out or the card's minutes), **Marshals** (all, or each by name with their post), **To tech** (everybody, or one driver), **Not checked in** and **Say Where We Are again**. They come in the menu's order, under its submenu names, and the menu's hidden items are hidden on the phone too (`RemoteCalls.Of`).
- **Commands such as `callup:marshal:<name>`.** `callup:<pick>` and `callup:<pick>:<name>` go through `RunRemoteCommand` into the same `CallUpNow`, `PushNextRaceBack` and `SayWhereWeAreAgain` the menu uses (`RunRemoteCall`). A refusal comes back to the phone as "... not done:" with the laptop's reason, as for the other buttons.

**Built differently, and why**

- **No relay page, and no relay deploy.** The phone remote is served by the laptop on the track's Wi-Fi and never goes through the relay (by design: flags are never thrown over the internet). So the list and the commands are on the laptop's own web server: `/api/callmenu` for the list and `/api/command` for the pick. Both need the remote PIN.
- **MORE CALLS rather than a press-and-hold on CALL UP.** A long press on a phone is hard to find and easy to set off by accident, and a tap on **CALL UP** must stay the plain call-up. **MORE CALLS** fills the empty third place next to **SAY AGAIN**, so no button moves.
- **The words show under each choice.** A phone can't hover over an item, so the words the laptop shows as a tooltip are printed under each choice's name.
- **The list is asked for each time MORE CALLS opens.** The menu reads its names as it opens, so the phone does the same, rather than adding names to `/api/state`, which needs no PIN and is what the relay publishes.

**Checked by test** (`RemoteCallMenuTests`, 42 tests)

- Which commands are taken and which are turned away: unknown picks, a name on a pick that takes none, a blank, over-long or control-character name.
- The list's order, headings, words, greyed items and hidden items, compared with the menu's own source, and every listed choice being one the laptop will take back.
- Over a real socket: a named pick reaching Race Control whole, a bad one never reaching it, and the list needing the PIN, coming back with it, or saying "Try again".
- Race Control taking every pick, and the page building the list from text, never markup.

**Found in this look back**

- The first build listed the menu's own items under a "Call up" heading in a different order from the laptop's. Fixed: the order is now the menu's, and only its submenus have headings.
- **Say Where We Are again could play over a race on track.** It waited only for mute and for being out of date, and **Call to the Stand**'s menu on the run sheet opens mid-race, so the laptop had this too. It now waits for the race, as Call Up does ("Call Up waits until the race on track is finished."), and the phone greys every choice but **Push the next race back 1 minute** while a race is on track.
- **No limit on `/api/callmenu`.** Unlike `/api/command` it has no `RemoteCommandGate`. It only reads, it needs the remote PIN (wrong guesses count toward the PIN lockout), and it's asked once each time MORE CALLS opens, so it was left without one.
- After a pick, the answer shows on the line above the flag buttons, which may be scrolled off a phone's screen, as it is for **CALL UP** and the other between-races buttons today.
