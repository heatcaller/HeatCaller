# Program, heats and mains

The program is the race day's running order: every qualifying heat and main, for every class, in the order they go out. This page explains how to build it, adjust heats, start rounds, see who's qualified where, seed the mains, apply bump-ups, assign corner marshals, print heat sheets, and keep a timed running order.

Almost all of it happens on **Race Day → Next Steps**, tonight's run sheet: every race at its time, with the next one opened up on it. The timed running order is in the **Timetable** window, opened from **More** along the foot of Next Steps.

## Before you start

The program is built from the current race day, so set that up first on **Race Day → Setup** (see [Events, entries and check-in](events-and-entries.md#race-day-setup)), or let **Set Up Tonight** walk you through it:

- Start a race day on the **Templates** tab of **Setup**.
- Check the classes running today under **Classes racing:**. If none are ticked, the program is built for the classes already on today's program, or, if nothing is scheduled yet, for every class that has drivers in it.
- Set **Heats each driver gets:** and **Drivers per heat:**.
- Decide whether **Only include drivers who have checked in** should be ticked (it starts ticked on a race day, unticked on a club night).

Changes on **Setup** save themselves; there's nothing to click.

Each class also needs drivers: a driver is in a class when their profile says so (see [Driver Hub](drivers-and-classes.md#driver-hub)). How a class is scored — its qualifying method, main size and bump-ups — is set on the **Classes** page (see [Classes](drivers-and-classes.md#classes)).

!!! note "Club nights"
    On a club night (**What kind of night:** set to **Club night - just races**) there are no finals. The program builds races instead of heats, the finals commands and **Move the Top Finishers Up** aren't offered, and the card on **Next Steps** never asks for bump-ups or finals. See [Race day or club night](events-and-entries.md#race-day-or-club-night).

## Race Day → Next Steps

**Next Steps** is the first tab on the Race Day page. It's tonight's run sheet: the night as a timetable, with the next race opened up on it, what's wrong before it can go and, when the night is running late, what would bring it back. It's laid out for a glance between races:

- **Across the top**, only when the night is running late, a strip says by how much. See [The late strip](#the-late-strip).
- **Tonight's run sheet** takes most of the page: every race at its clock time, with the card for the next race on its row. See [Tonight's run sheet](#tonights-program).
- **Beside it**, the **Get back on time** card, while the night would finish past its out-by time (see [Get back on time](#get-back-on-time)), and the **Go / no-go** list (see [Go / no-go](#go-no-go)).
- **Along the foot**, the buttons for the day. See [The buttons along the foot](#the-buttons-along-the-foot).

![Race Day, Next Steps tab: tonight's run sheet at 3 of 8 run, with the card for the next race, Mod · Q2 Heat 1, warning that only demo laps are coming in, the Go / no-go list beside it with Timer red and Phones amber, and the buttons along the foot](../assets/images/race-day-next-steps.png)

While **Next Steps** is showing, the clock and the day's line sit in the Race Day tab row, to the right of the tabs. The line gives the date, "club night" on a club night, the venue, the track layout, and "closed" if the day is closed. With no race day open it says "No race day is open".

Every state on the page is told by a shape and a word as well as a color: a tick when all is well, a triangle for something to watch, a square for something that stops you.

### The card for the next race { #the-next-step-card }

The card sits on the next race's row of the run sheet, so the time, the race and its **Start** button are in one line of sight. Over the time column it says **NEXT** and the time the race should start. It names the race with its class first, for example "Stock · Q2 Heat 1", because every class has a Q2 Heat 1. Under the name are the facts to check before you start it: how many drivers, how many of them are checked in (when the night is checking drivers in), how long the race is ("5 min race") and the track layout.

- **Start** *race*, for example **Start Stock Q2 Heat 1**, starts it (see [Start a round](#start-a-round)). Press and hold it for about a second to run the same round as a demo instead: simulated laps, never filed as a result, never scored. If you let go before then, after holding it for longer than a click, nothing happens.
- **Call to the Stand** calls the race up now, the same as **Call Up** on Race Control (see [The flag row after the flag](../race-control/running-a-race.md#the-flag-row-after-the-flag)). What it says back shows under the buttons for a few seconds. Right-click it for the same menu as **Call Up**: what's next, get ready, each marshal by name, who still needs tech and more (see [Call Up's right-click](../race-control/running-a-race.md#call-ups-right-click)).
- **Skip** puts the race off: **Run It After the Next Race** or **Move It to the End of the Night**. **Undo** puts it back, and the console says where it went.

When the timer isn't connected, a strip above the buttons says "Timer not connected. Laps won't be counted." with **Connect Timer**, which opens the **Connection** page.

When there's no race to start, the card gives the next step instead: a small heading (**FIRST** while the night is still being set up, **NEXT**, or **DONE** once the program is complete), a headline, a line or two of detail, and one button that does it. It checks, in this order:

| Situation | Headline | Button |
|---|---|---|
| No race day is open, and a night template is set for today (see [Templates](events-and-entries.md#templates)) | "No race day is open." | **Start tonight's** *template*, for example **Start tonight's Tuesday club night**. It opens the [Start Tonight window](events-and-entries.md#the-start-tonight-window) on that template |
| No race day is open, and there's a race day from before tonight to go by | "No race day is open." | **Start tonight like last time**. It opens the [Start Tonight window](events-and-entries.md#the-start-tonight-window) on **Like last time**: the last race day's kind of night and classes, and everything else a new day carries forward. Press **Start Tonight**, or pick something else there |
| No race day is open | "No race day is open." | **Start Tonight** (opens the [Start Tonight window](events-and-entries.md#the-start-tonight-window)) |
| The current race day is closed | "Race Day 21 Sep 2026" is closed. | **Start Tonight** |
| There are no classes at all | "There are no classes yet." | **Set Up Classes** (opens the **Classes** page) |
| There are no drivers at all | "There are no drivers yet." | **Add Drivers** (opens **Driver Hub**) |
| No driver has a class | "No driver is in a class yet." | **Add Drivers** |
| The day only uses checked-in drivers, and nobody has checked in | "Nobody has checked in yet." | **Check Drivers In** (opens **Who's Racing**) |
| The classes picked for the day no longer exist (renamed, say) | "No classes are running today." | **Choose Today's Classes** (opens **Setup**) |
| None of today's classes has any drivers | "None of today's classes has any drivers." (or "No drivers in Stock." with one class) | **Add Drivers** |
| Nothing is scheduled yet | "Nothing is scheduled yet." | **Build tonight's heats** (**Build tonight's races** on a club night) |
| A lower main has finished and bump-ups are due | "B-Main has finished." | **Move the top finishers up** |
| Drivers checked in after the heats were posted, and the club asks before adding them | "Max Power checked in after the heats were posted." | **Add them to the heats**. See [Checked in late](#checked-in-late) |
| The heats are built, none has run, and they haven't been posted | "Tonight's heats are built - post them next." | **Post the heats** (**Post the races** on a club night). See [Post the heats](#post-the-heats) |
| A round is waiting to run | The race itself, as above | **Start** *race* |
| Everything has run, and a class has qualified but has no mains | "Qualifying is complete for Stock." | **Build the finals from qualifying** |
| Everything has run | "The program is complete." | **Qualifying Standings** (**Tonight's Standings** on a club night), or **Close the night** with the [closing checklist](#the-closing-checklist) on |

The line under the headline gives the numbers behind it, for example how many rounds have run and how many are left. If one class has no drivers while others do, it says that class will be skipped. With **Entries close at:** set on **Setup**, the card counts down to it while the heats are still to build ("Entries close at 18:30, in 12 min."), then says "Entries closed at 18:30 - build the heats and post them." Once everything has run, it lists what's left before lights out (see [Closing the night](#closing-the-night)). When the night will finish is on the run sheet and the late strip, not on the card (see [When the night finishes](#when-the-night-finishes)).

### When the night finishes

The run sheet's **Time** column gives each race still to run the time it should start, and its last row, **Racing done**, the time racing should end. HeatCaller works them out like this:

- Every race still to run takes its format's time limit plus staging and the countdown. A lap race with no time limit is counted as 5 minutes.
- After each race comes the gap before the next green. Once tonight has run three races, that's tonight's own typical gap (the same figure as the event report's [night pace](../race-control/results-and-championships.md)). Before then it's 3 minutes.
- A race on track is taken as half done.
- On a race day, a class with heats but no finals yet is given the finals it will have (one per heat's worth of drivers), so the finish includes them. They show on the sheet as one row, for example "Stock · Mains" (or "Mains · 2 classes"), "built from qualifying", marked **Not built**.
- Each break planned with **Breaks** on **Setup** is added where it falls. See [Planned breaks](#planned-breaks).

The times are worked out again whenever the program changes, and each is an estimate.

With **Out of the venue by:** set on **Setup**, the sheet also shows that time:

- A dashed **OUT BY** line runs across the sheet above the first race that would start after it, and every time past it is in red.
- The **Racing done** row says **On time**, or how far past the out-by time racing would end, for example "+15 min" or "+3 h 30".
- Once racing would end 10 minutes or more past it, the [late strip](#the-late-strip) appears across the top, and while it would end past it at all, the [Get back on time](#get-back-on-time) card offers what would help.

### The late strip

The strip across the top of **Next Steps** shows only when the night is running late: amber once racing would end 10 minutes past the out-by time, red at 30 minutes. It reads, for example, "4 h 02 min late", then when racing ends, the out-by time and how many races are left: "Ends 9:01 PM · out by 5:00 PM · 8 races left". While fixes are ticked on the **Get back on time** card, it also says what the end would become: "With the fixes ticked: ends 7:40 PM".

### Get back on time

The **Get back on time** card beside the run sheet is there while racing would end past the out-by time. It lists what would help, biggest saving first, each with what it would save in green, for example "−48 min":

- **Drop Q3 (6 races)**: the last qualifying round, when none of its heats has run, and never the first.
- **Qualifiers 1 min shorter**: a minute off every qualifier still to run that can spare one.
- **One main fewer in Stock** (or **One main fewer in each class**): in a class with more than one main still to come, while those mains are still to be built.

Tick one or more and the run sheet shows the change before anything is made: the dropped round becomes one row with its old time crossed out and **Dropped**, every later time moves up, and **Racing done** comes earlier. The late strip says what the end would become. Untick to take the preview away.

**Apply** (it reads **Apply 1 Change** or **Apply 2 Changes** as you tick) makes the ticked changes, all as one step for **Undo**. The card then says what changed, for example "Changed tonight's program: Q3 dropped (6 races); 12 qualifiers a minute shorter. Racing should now finish about 22:40." One main fewer is kept on the race day and applied when the finals are built, as with [We're done after this round](#were-done-after-this-round). **Tell the Drivers** then has the announcer say it to the room, with the words on the screens: "A change to tonight's program: Q3 is canceled, and qualifiers will be a minute shorter. Racing should now finish about 22:40." When the change puts the night back on time, the card stays with just **Tell the Drivers** until you press it.

What HeatCaller can't change itself is under the boxes as advice, for example "Also: run Stock and Mod together (Run Together on the program) (−12 min)." See [Mixed-class heats](#mixed-class-heats). A main fewer when the mains are already built is advice too: delete the main yourself. To drop the rest of qualifying at once, use [We're done after this round](#were-done-after-this-round).

### Go / no-go

The **Go / no-go** list beside the run sheet says whether the next race can go. A check that's fine is quiet gray text with a tick; something to watch is amber with a triangle; something that stops you is red with a square, and has a button that sorts it:

| Check | What it says | Button |
|---|---|---|
| The timer | "Timer connected" or "Timer not connected". | **Connect** opens the **Connection** page |
| Check-in | "5 of 6 checked in", or "Check-in not used tonight" on a night that doesn't check drivers in. | **Who's Out** opens **Who's Racing**, while anybody isn't here |
| The night | "Night set up", or the first thing still to do, with how many more, for example "Build the program (+1 more)": open tonight's race day (or start a new one, when this one is closed), add your classes, choose tonight's classes, check drivers in (or add drivers to tonight's classes), and build the program (build the races, on a club night). | **Set Up** opens the Set Up Tonight wizard at the first step that isn't done (see [The Set Up Tonight wizard](events-and-entries.md#the-set-up-tonight-wizard)) |
| The phones | The club website: "Phones · relay live", "Phones · off", or what's wrong, such as "Phones · offline". | |
| The caller | "Caller on" or "Caller muted". | |

### The buttons along the foot

| Button | What it does |
|---|---|
| **Drivers' Meeting** | Opens the drivers' meeting, any time a race day is open. See [The drivers' meeting](#the-drivers-meeting). |
| **Ready to Race** | Opens the start-of-night checklist. It's there once the night is set up and the program is built, until the first race has run. See [The Ready to race checklist](#the-ready-to-race-checklist). |
| **Edit Drivers** | Changes who's in the round picked on the sheet, or the next race with nothing picked. See [Change who's in a round](#change-whos-in-a-round). |
| **+ Add Race** | On a race day, adds a main by hand (see [Add a main by hand](#add-a-main-by-hand)); on a club night, builds tonight's races. There while a race day is open. |
| **Standings** | The class's qualifying order, or tonight's order on a club night. See [Qualifying standings](#qualifying-standings). |
| **Marshals** | Who marshals each round. See [Corner marshals](#corner-marshals). |
| **More** | **Timetable...** (see [The Timetable](#the-timetable)), **Move the Top Finishers Up...** (not on a club night), **Glossary...** (it opens **What these words mean**, a plain-English list of the racing terms used on this page), **Build Tonight's Heats...** (**Build Tonight's Races...** on a club night), **Build the Finals from Qualifying...** (not on a club night), **Add a Late Entry...**, **Move Drivers Between Heats...**, **Save Heat Sheet...**, **Print Heat Sheet...** and **We're Done After This Round...**. Everything on it is also on the sheet's right-click menu. |
| **↶ Undo** | Takes back the last change, as <kbd>Ctrl</kbd>+<kbd>Z</kbd> does. |

The class tools work on the class chosen in the **Class:** filter. If the filter shows all classes, they use the class of the selected round, or the only class racing. If none of those settles it, HeatCaller asks you to pick a class. What a command did goes to the console.

### Post the heats

Posting is the moment tonight's heats go on the board. Drivers look up their heat once and trust it, so HeatCaller treats it as a step of its own. With **Post the heats before the first race** ticked on **Race Day → Setup** (on by default), once the heats are built the card reads "Tonight's heats are built - post them next." and its button is **Post the heats**.

The card also lists any car on tonight's heats that the loop hasn't heard tonight, for example "2 cars on tonight's heats haven't crossed the loop tonight: Al Gorithim and Rhoda Rage." A car counts as heard when it has crossed the line since 6am (practice counts), or when it has a timed lap in a race saved tonight. Get those cars out in practice, or check their transponders, before Q1. In Demo Mode every car counts as heard.

**Post the heats** opens the **Post the Heats** window, which says the same, with three boxes, all ticked to start with:

- **Print the heat sheets** (**Print the race sheets** on a club night) for every class racing tonight, with their estimated start times (see [Heat sheets](#heat-sheets)).
- **Print the marshal list**, the same roster as the **Marshals** window (see [Corner marshals](#corner-marshals)).
- **Tell the room (the announcer)**: "Tonight's heats are posted. Check the board, or your phone, for your heat and your marshal post."

Click **Post the Heats**. The print preview opens with all the pages together, and the card moves on to the first race. **Undo** takes the posting back.

Posting also keeps each race's estimated start, as printed and shown on the phones, as the time drivers were given. Auto start never starts a race more than 2 minutes before it (see [Auto start between races](../race-control/running-a-race.md#auto-start-between-races)). The time from **Entries close at:** to posting is the first of the race director's two measures in the event report's [night pace](../race-control/results-and-championships.md).

Once the heats are posted, **Move Drivers Between Heats** and **Redo Remaining Heats** (on **Race Control**) ask before changing them: "The heats were posted at 18:42, so drivers and marshals may already have looked theirs up." **Add a Late Entry** doesn't ask, because it moves nobody else (see [A late entry](#a-late-entry)).

If you start the first race without posting, the heats count as out and the card stops asking. Untick **Post the heats before the first race** to go straight from building to the first race.

### Planned breaks

**Breaks** on **Race Day → Setup** plans breaks into the night before it starts: watering the track, dinner, track repairs. Each break has:

- **When**: **After Q1**, **After Q2** and so on (**After Race 1** on a club night), or **Before the finals**.
- **Minutes**: from 1 to 120.
- **What for**: said to the room, for example "water the track". It can be left blank.

Up to four breaks. **No break** on a line leaves it out. The **Breaks:** line on **Setup** sums them up, for example "After Q2, 10 min (water the track) · Before the finals, 20 min (dinner)".

A break falls between the last race of its round and the next race. A break after Q2 still comes before the finals if Q3 is dropped. HeatCaller allows for breaks in:

- **The estimated starts and the end of racing** on the run sheet, the heat sheets and the phones' **Schedule** page (see [When the night finishes](#when-the-night-finishes)).
- **Auto start.** The gap before the race after a break is the usual gap plus the break, and the announcer says it as the break begins: "Time for a 10-minute break - water the track. Racing starts again about 20:40." **Hold**, **+1 min** and **Start now** work as usual. With **Auto start** off, nothing is said and the break is yours to time.

A new race day at the same venue starts with the last day's breaks.

### Closing the night

Once everything on the program has run, the card adds what's left to do:

- rental transponders still out, with who has them
- results not on the club website yet (only when publishing is on)
- night emails still to send (only when night emails are on and the mailbox is set up)
- **back up tonight's results**, when the last backup is older than the last race
- drivers who raced and still owe their entry, when the race day has an entry fee (see [Money at the desk](events-and-entries.md#money-at-the-desk))
- **Close Day**, while the day is still open

For example: "Before lights out: 2 rentals still out (Sam, Jo) · 14 night emails to send · back up tonight's results · Close Day." With nothing left, it says "All wrapped up - lights out."

### The closing checklist

With **Close the night with a checklist** ticked on **Race Day → Setup** (on by default), the card's button reads **Close the night** once everything has run. It opens a window listing the same things, one per line, plus any lines of your own:

- Each line the app can check ticks itself when it sees the job done, for example when the last rental is checked back in on **Rentals**. The window stays open beside the rest of the app and checks again every couple of seconds.
- The button beside a line goes to the screen that sorts it: **Rentals**, **Who's Racing** (for entries still owed) or **Club Website** (for results and night emails). **Back Up Now** takes a backup to your usual backup folder straight away.
- **Close Day** closes the race day right there, with the same question as on **Setup**. Ticking that line does the same: it only ticks once the day is really closed, so the list can't say "All wrapped up - lights out." while the night is still open.
- If you've dealt with something the app can't see (a rental handed back over the fence, an entry paid to the treasurer), tick it off by hand. It drops off the card too. Hand ticks are kept for tonight's race day only.
- **Your Own Lines** adds your club's own jobs, one per line, for example "Lock the clubhouse" or "Pack up the timing loop". They're on the list every night, ticked off by hand.
- **Close** at the foot only shuts the window. It doesn't close the race day.

Checks that don't apply tonight, such as money when the day has no entry fee, aren't listed. With the checklist off, the card just shows the one line, and its button opens **Qualifying Standings** (**Tonight's Standings** on a club night). **Standings** along the foot always opens them too.

Bump-ups come *before* starting the next round on purpose: once the upper main has gone out, it's too late to add the bumped drivers. The Next Up bar on **Race Control** follows the same rule: while bump-ups or finals are owed, its **Start Next** button offers them instead of the next race. See [The Next Up bar](../race-control/running-a-race.md#the-next-up-bar).

The card is only a shortcut. Every program command it offers is also on **More** along the foot or on the sheet's right-click menu, so you can build or seed at any time, not only when the card suggests it.

!!! tip
    A helper can run the program from a phone or tablet too: the race-day manager's **Program** tab builds the finals, applies bump-ups, moves drivers between heats and reorders or deletes rounds. See [Race-day manager](../screens/phone-and-web.md#race-day-manager).

### The Ready to race checklist

**Ready to Race** along the foot opens a list of what to check before the first race, the start-of-night twin of [the closing checklist](#the-closing-checklist). It's there once the night is set up and the program is built, until the first race has run. Each line ticks itself as HeatCaller sees it done, has a button to the screen that sorts it, and can be ticked off by hand:

- **The decoder is connected and hearing cars**: connected, and a car has crossed the loop tonight. **Connection**.
- **The phone pages are up on the Wi-Fi**, when the club uses them. **Local Screens**.
- **The club website is taking tonight's results**, when publishing is on. **Club Website**.
- **The announcer has a voice**, or why it can't speak (the same reason **Sounds → Mixer** gives). **Mixer**.
- **Tonight's heats are built and posted**. **Next Steps**.
- **Every car on tonight's heats has been on the loop**, or which haven't (see [Post the heats](#post-the-heats)). **Race Control**.
- **Everybody's papers are in order**, when the club checks waivers or memberships (see [Papers](events-and-entries.md#papers-waivers-and-memberships)). **Who's Racing**.
- **Backed up in the last week**. **Back Up Now** takes one.
- **Hold the drivers' meeting**. **Meeting Sheet** opens it (see below), and printing it or reading it out ticks this line.

**Your Own Lines** adds your club's own jobs, such as "Water the track" or "Set out the marshal posts". They're on the list every night, ticked off by hand. Hand ticks are kept for tonight's race day only. The window stays open beside the rest of the app and checks again every couple of seconds.

### The drivers' meeting

**Drivers' Meeting** along the foot (any time a race day is open), or **Meeting Sheet** on the Ready to race checklist, opens the **Drivers' Meeting** window. It writes the meeting from tonight's day, one point to a line: the classes in running order, how many rounds and heats, the first race, the breaks, the out-by time, the marshal rule (each heat marshals the next, and whether the start waits for them), how long results stay provisional, the papers, and the day's **Notes:** from **Setup**. Change anything in the box, then:

- **Print** prints it on a page for the board.
- **Read It Out** has the announcer say it to the room. Once it has been read, the button reads **Read It Again**.

Changes in the box are for tonight only. To say something every week, put it in the day's **Notes:**.

## Tonight's run sheet { #tonights-program }

The **Tonight's run sheet** card lists the race day's races, all classes together, in the order they run, each at its clock time. Above it, the **Class:** filter shows one class at a time (**All classes** shows everything), and beside it a count says how far through the night you are, for example "4 of 12 run". HeatCaller remembers the filter. It lists only the classes racing today, not every class on the club's books; a remembered class that isn't racing today falls back to **All classes** and is picked up again on the next race day that runs it. The next race is the next one for the whole day, whichever class you're looking at: when it isn't on show, the card sits on a row of its own between what has run and what is to come.

| Column | Shows |
|---|---|
| **Due** | The race's time on the timetable. Only shown once at least one race has a time there. See [The Timetable](#the-timetable). |
| **Time** | For a race already run, when it started. For one still to run, when it should start, from tonight's pace (see [When the night finishes](#when-the-night-finishes)). |
| (the timeline) | A dot for each race, down a line through the night. |
| **Race** | The race with its class first, for example "Stock · Q2 Heat 1", in the class's color while it's still to run. A shared heat names both classes: "Stock + Mod · Q1 Heat 1". |
| **Drivers** | For a race still to run, how many of its drivers are here, for example "4 of 5 here" (or "5 drivers" on a night that doesn't check drivers in). Point at it to see who they are, in running order. |
| **Length** | How long the race is on track, for example "5 min". |
| **Status** | **Recorded** (run and saved), **Ready** (everybody in it is here), "2 missing" (two of its drivers aren't checked in), or **No drivers**. |

The sheet reads down the night:

- **Races already run** are quiet gray. The last one stays in view; the earlier ones fold into one row, for example "▸ 3 earlier races recorded". Click it to show them, and "▾ Hide the earlier races" to fold them again. So the next race is always near the top, and its **Start** button stays put through the night.
- **A NOW line** with the time runs across the top of the next race's row, where [the card](#the-next-step-card) sits.
- **The races still to run** follow, each at its time.
- **The finals still to build**, on a race day, are one row marked **Not built**.
- **Racing done** ends the sheet, at the time racing should end, with **On time** or how late, when the day has an out-by time. The dashed **OUT BY** line sits above the first race that would start after it.

Only rounds that belong to the current race day are listed, so last week's heats don't appear.

Double-click a race to start it. Everything else is on the round menu: right-click the sheet, on a race to act on that race, or anywhere in the sheet for the commands that don't need one.

| Menu item | What it does |
|---|---|
| **Start This Round** | Starts the race (see [Start a round](#start-a-round)). |
| **Start as Demo...** | Runs the round as a simulated race, with no timing hardware. Nothing is recorded against the round unless **Let a demo fill in the race program (rehearse a whole night)** is ticked on **Demo Mode**; then the demo marks it as run. See [Practice, ghosts and demo mode](../race-control/practice-and-ghosts.md). |
| **Edit Drivers...** | Changes who's in the round. |
| **Edit Result** | For a round that has been raced: opens its race in **Race History** with **Edit Result** open, to add a missed lap, a penalty or a DNF after the next race is under way. Grayed out for a round not raced yet. See [Correcting a saved result](../race-control/corrections-and-recovery.md#correcting-a-saved-result). |
| **Move Drivers Between Heats...** | Opens the class's heats side by side. See [Balance heats](#balance-heats). |
| **Add a Late Entry...** | Puts a driver who has just arrived into a heat of each round still to run, without moving anyone else. See [A late entry](#a-late-entry). |
| **Run Together...** | With two heats selected, runs them as one race, each class scored on its own. See [Mixed-class heats](#mixed-class-heats). |
| **Move Up** / **Move Down** | Moves the round one place in the running order. |
| **Build Tonight's Heats...** | Builds (or rebuilds) the qualifying heats. On a club night it's **Build Tonight's Races...**. |
| **Build the Finals from Qualifying...** | Seeds a class's mains. Not shown on a club night. |
| **Add a Main by Hand...** | Adds a main you choose the drivers for. Not shown on a club night. |
| **Save Heat Sheet...** | Saves a printable heat sheet for a class. |
| **Print Heat Sheet...** | Prints the class's heat sheet, with a preview first. |
| **We're Done After This Round...** | Finishes the qualifying round under way and drops every later one. See [We're done after this round](#were-done-after-this-round). |
| **Delete** | Deletes the selected rounds from the program (it says **Delete 3 Rounds** when several are selected). |

### We're done after this round

For rain, a curfew, or a track that has to close early. Right-click the run sheet (or click **More** along the foot) and choose **We're Done After This Round...**. HeatCaller lists the races it would drop: every heat of the later qualifying rounds (Q3, Q4...), none of them run. The round under way is the one on track, or else the next to run, and it's finished as normal. Click **Yes** to drop them.

When the race day has an **Out by** time and finals still to run, the question also offers the finals' share, with what each saves from tonight's estimate:

- **...and finals 2 min shorter**: every main that stays at least 3 minutes long runs 2 minutes shorter than its format.
- **...and one main fewer**: each class with more than one main runs one fewer. The lowest main isn't built, so its drivers' night ends with qualifying.
- **Just finish after this round** drops the rounds and leaves the finals as they are.

The choice is kept on the race day and applied when the finals are built: **Build the finals from qualifying** says "Tonight's finals are cut to finish in time" and builds them that way, and the night's finish estimate counts them that way. **Undo** takes the choice off with the dropped rounds.

- Nothing that has run is touched, and the dropped races' lines leave the timetable.
- The announcer tells the room, with the words on the Big Screen: "Change of plan, everyone: qualifying finishes after Q2, and the finals are next." On a club night: "...tonight finishes after Race 2."
- When the round is done, the card on **Next Steps** offers **Build the finals from qualifying** as usual, from the qualifying that ran.
- **Undo** puts the dropped races back, with their timetable lines.

The command is grayed out when there's no later qualifying round still to run, and refused on a closed day.

## Build the qualifying program

1. Click **Build tonight's heats** on the card on **Next Steps** (or choose **Build Tonight's Heats...** on **More** or the run sheet's right-click menu).
2. Check the summary: how many heats per class, how many drivers, the heat size, the track, and whether only checked-in drivers are used. It also says how many unrun qualifiers will be replaced (only today's are counted and replaced).
3. Click **Yes**.

HeatCaller builds every planned qualifying round for every class that's racing and has drivers:

- **Heats per round.** Each class's drivers are split into as few heats as the **Drivers per heat:** setting allows. For example, 13 drivers with 8 per heat makes 2 heats (7 and 6). Drivers are dealt into the heats in turn, so heats come out within one driver of each other.
- **The first round, by recent pace.** With **First round seeded:** on **By recent pace** (the default), Q1 puts similar pace together: each driver's best lap in the class over the last 60 days, the fastest in the last heat, the next fastest in the one before it, and drivers with no lap yet (a rookie, say) in the first heat with the slowest. Later rounds are dealt in turn from that order. A class where nobody has a recent lap is dealt alphabetically, as with **Alphabetical**. **Random** shuffles the field, the same way for every rebuild of that race day. **By race number** (the BRCA way) deals the drivers into the heats in race-number order, from the **Race number** on each driver's profile: numbers in number order (2 before 10), then any other number such as "7a", then drivers with no number, alphabetically. **Heads-up (HRQF, from practice)** builds every round its own way: see [Heads-up qualifying](#heads-up-qualifying).
- **Drivers in more than one class** are dealt into each class's heats. See [A driver in more than one class](drivers-and-classes.md#a-driver-in-more-than-one-class).
- **Rotation.** In each new round, the starting point in the driver list moves on by one heat's worth, so the same drivers aren't first out on a cold track every round. When the heats divide the class exactly (16 drivers in two heats of 8, say), the groups are mixed as well from Q2 on, so the same drivers don't share a heat every round.
- **Names.** Heats are called "Heat 1", "Heat 2" and so on when there's one qualifying round, or "Q1 Heat 1", "Q2 Heat 3" and so on when there's more than one. On a club night they're races: "Race 1", "Race 2", or "Race 1 Heat 2" when a class is split into groups.
- **Order.** All classes' Q1 heats come first, then all Q2 heats, and so on. Within a round the classes run in the order set by **Class running order:** on **Setup** (the **Classes** page's order until you set one), turned round each round if you ticked that. Then the heats are put in an order that gives a driver in two classes the rest set by **Races off between a driver's races:** on **Setup** (1 unless you change it, 0 to 3): if a heat would put a driver back on track sooner than that, a later heat is brought forward between them. When every heat left is too close, the one whose driver raced longest ago goes, and [Auto start](../race-control/running-a-race.md#auto-start-between-races) gives that driver an extra 2 minutes instead. The build's message says how many drivers were kept apart. With 0, the built order stands.
- **Track.** Every heat starts on the race day's **Track layout:**.

Rebuilding replaces any of today's qualifiers for those classes that haven't been run yet. Recorded rounds, and rounds from earlier race days, are never touched. A qualifying round that already has a recorded heat isn't built again, and its heats still to run stay as they are, so a rebuild after Q1 has started builds only the rounds after it; the summary marks those rounds "already run". If every planned round has already been run, the build is refused with **Qualifying already run**: to fit a driver into a heat still to run, use [Move Drivers Between Heats...](#balance-heats). A heat that's out on track can't be replaced: the build is refused until it has been recorded. You can undo the build with **Undo**.

If some of the new heats have been run by the time you undo, they're kept with their results, and the rest of the build is undone. A heat that's on track right now is kept too. A **Some rounds were kept** box lists them.

### Heads-up qualifying

Set **First round seeded:** to **Heads-up (HRQF, from practice)** on **Setup** to run heads-up qualifying. It works best with three qualifying rounds and the class set to **Points per round** (see [Points per round](#points-per-round)).

- **The seed.** Drivers are seeded on tonight's practice: each driver's best 3 laps in a row in a practice session today, either open practice or a practice round of that class. A driver with no practice run is seeded after those with one, by their best lap in the class over the last 60 days. Anyone left is seeded in roster order.
- **Round 1.** Each heat takes every other seed. With two heats, seeds 1, 3, 5 and 7 race together and seeds 2, 4, 6 and 8 race together, so every driver is on track with the drivers just quicker and just slower than them. Each grid is in seed order, quickest on pole.
- **Round 2.** The same heats, with each grid reversed.
- **Round 3.** The field is reseeded on the points from rounds 1 and 2, then spread the same way. When you first build the program, rounds 1 and 2 haven't run yet, so round 3 is built from the practice seed. Click **Build tonight's heats** again once round 2 is recorded: rounds that have run stay as they are, and round 3 is rebuilt on points. The build's message reminds you.
- **The mains** are seeded on the class's qualifying order, so set the class to **Points per round** to seed them on points. The build's message names any class that isn't.

!!! note
    Building needs an open race day. With none open, the build opens the Set Up Tonight wizard instead. A closed race day refuses new rounds with **That day is closed**: reopen it on **Setup**, or start a new day for tonight.

## Adjust the program

### Change who's in a round

Select a race on the run sheet and click **Edit Drivers** along the foot of **Next Steps** (with nothing selected, it opens the next race), or right-click it and choose **Edit Drivers...**. In **Drivers in *round***, tick the drivers to include and use **Move Up** / **Move Down** to set their order — that's the order they appear on the heat sheet. **Select All** and **Clear All** tick or untick everyone. Click **Save**.

The list shows the class's drivers, including those who race it as one of their other classes. To add someone from another class (a late entry, say), click **Add Driver** — they're shown with "(not in this class)" beside their name, every time the round is opened.

If the round has already run, HeatCaller warns you that changing its drivers only affects the program, not the recorded results. A round that's on track can't be changed until it has finished. The change can be undone with **Undo**.

For a no-show or a late entry across every heat still to run, **Redo Remaining Heats** on **Race Control** rebuilds them all from who is checked in now. Drivers you added to a heat by hand from another class stay in it, and nobody is put into a round they have already raced. See [The Next Up bar](../race-control/running-a-race.md#the-next-up-bar).

### Balance heats

**Move Drivers Between Heats...** (on **More**, or the run sheet's right-click menu) shows all of a class's rounds for the day side by side, one column per round, so you can see everyone at once.

<!-- screenshot: Move drivers between heats window with several heat columns and the NOT IN A HEAT column -->

- Drag a driver from one heat to another, or up and down within a heat to change the order.
- Drag a driver onto **NOT IN A HEAT**, or select them and press <kbd>Delete</kbd>, to take them out. That column lists the class's drivers who aren't in any heat, and drivers who are missing from one of the qualifying rounds, marked with the rounds they're missing, for example "(not in Q2, Q3)". Drag from it to put someone in.
- A driver can only be in one heat of each qualifying round. Dropping a driver on a heat they're already in, or on a heat in a qualifying round they already have a heat in, is refused with a message saying where they are. That includes a heat they've already raced tonight ("... has already raced ..., which is in the same round as ..."). Mains aren't limited this way.
- Rounds that have already been recorded are marked "recorded, locked", and the one on track "on track, locked". Neither can be changed.
- The line at the bottom shows the spread, for example "3 heats, between 6 and 7 drivers each."
- **Group by pace** and **Spread by pace** re-sort every qualifying round's heats by pace. See [Heats by pace](#heats-by-pace).

Nothing is saved until you click **Save**, and **Cancel** discards everything. If a heat ends up empty, HeatCaller asks before saving. If a move puts a driver closer than tonight's **Races off between a driver's races:**, **Save** asks first, naming them: "Max Power would race in Q2 Heat 1 and Q2 Heat 2 back to back." **No** leaves the window open so you can move them back. Only clashes your changes make are named. The whole session's changes are one step for **Undo**.

#### Heats by pace

Two buttons at the bottom of **Move Drivers Between Heats...** sort the drivers in each qualifying round's heats by pace:

- **Group by pace** puts drivers of similar pace together, with the quickest in the last heat. That's close racing in every heat, and the quickest cars on track last.
- **Spread by pace** makes every heat as evenly matched as the next. The quickest goes to the first heat, the next to the second, and so on to the last heat and back again.

Pace is each driver's best lap in this class in the races saved over the last 60 days. Drivers with no lap in that time go after everyone who has one. The buttons are only there once someone in the class has a lap from that time. Each heat keeps the number of drivers it had, and each heat's order (its grid) is quickest first.

Only heats that can still change are sorted: a recorded heat, or the one on track, keeps its drivers. Each qualifying round is sorted on its own, and mains aren't touched. With no round of two or more such heats, or no lap times for these drivers, HeatCaller says so and changes nothing. As with a drag, nothing is saved until you click **Save**.

### Change the running order

Drag races up or down the run sheet to reorder them — a line shows where they'll land. You can drag several selected rounds together.

A drag that starts on a round that's already selected moves it. A drag that starts on a round that isn't selected selects every round you pass instead. So to move a run of rounds, drag down them to select them, then drag them to where they go. **Move Up** and **Move Down** on the round menu do the same one place at a time. **Move Up** and **Move Down** on a round's line in the Timetable move the round here too.

When the run sheet is filtered to one class, moves are made relative to what you can see. A drag that would put a driver closer than tonight's **Races off between a driver's races:** asks first, with the same warning as **Move Drivers Between Heats** ("... would race in Q2 Heat 1 and Q2 Heat 2 back to back"). A move can be undone with **Undo**, which puts the whole running order back as it was.

### Delete rounds

Select one or more rounds, right-click them and choose **Delete**, then confirm. Deleting a round removes it from the program but doesn't delete any recorded results. A round that's on track can't be deleted until it has finished. Undo puts the rounds back in their original places in the running order, and their lines on [the timetable](#the-timetable) come back with the time and tick they had.

### A late entry

For a driver who turns up after the heats are posted. Choose **Add a Late Entry...** on **More** or the run sheet's right-click menu (it works on the class in the **Class:** filter, or the selected round's class). Pick the driver from the class's drivers who aren't in a heat still to run, and click **Add to Heats**.

They go into one heat of each qualifying round still to run that they aren't already in, never a heat on track or already run. Which heat:

- **The heat nearest their pace**, when they have a best lap in the class from the last 60 days: the heat whose drivers' typical best lap is closest to theirs. So a fast driver who turns up late doesn't land in the slow heat of a round seeded by pace.
- **A heat with room** before one that's already at **Drivers per heat:**, so a late entry doesn't make a heat bigger than the track runs.
- **The smallest heat** when they have no recent lap (the first of two the same size).

Nobody else moves, so the heat sheet on the wall and everybody's phones stay right; only the heats they joined change. **Undo** takes them out again. On a day that only counts checked-in drivers, check them in first. To re-deal every heat still to run instead, use **Redo Remaining Heats** on Race Control.

### Checked in late

A driver who checks in after tonight's heats are built (at the desk, on a phone, or by scanning) goes into them the same way as **Add a Late Entry**, without anyone having to notice:

- **Before the heats are posted**, they go in by themselves within a few seconds, and nobody else moves. The console says where each went, and **Undo** takes them out.
- **After the heats are posted** (or once a race has run), the card asks first: "Max Power checked in after the heats were posted." **Add them to the heats** opens **Checked In Late**, which lists each driver and the heats they'd go in. Untick anyone who isn't racing tonight (say they've only come to marshal), and click **Add the Ticked**. An unticked driver isn't asked about again tonight. **Undo** takes back either.
- Tick **Add late check-ins to posted heats without asking** on **Setup** to have them go in by themselves after posting too.

Only drivers who check in after the heats are built count. A driver you take out of the heats on purpose, with **Move Drivers Between Heats** say, isn't put back. After HeatCaller restarts, everybody already checked in counts as known.

### Mixed-class heats

Two small classes can share a heat: 3 Stock and 4 Mod on track as one race. Each class is still scored on its own. The Stock drivers are ranked against each other and the Mod drivers against each other, with their own qualifying, mains, championship points and recap.

There are two ways to make a shared heat:

- **When you build.** On **Setup**, set **Share a heat under (drivers):** to the size below which a class shares, for example 5. When you build, a class whose round is a single heat with fewer drivers than that shares it with another small class, as long as the two fit in **Drivers per heat:** and nobody is in both. A third small class can join while there's room. 0 (the default) never shares. The build's summary and its message say when heats were shared.
- **By hand.** Select two heats (Ctrl+click the second), right-click and choose **Run Together...**. The earlier heat keeps its place and name, and the other heat comes off the program. **Undo** puts both heats back as they were, until the shared heat has been run.

**Run Together...** refuses two heats of the same class (use [Move Drivers Between Heats...](#balance-heats)), a driver in both heats, heats from different qualifying rounds (Q1 and Q2), a main, and a heat that has been run or is on track. It warns you if the heat would be bigger than **Drivers per heat:**.

How a shared heat shows up:

- **The program, Race Control, the Timetable and the Big Screen** name both classes, for example "Stock + Mod". Filtering the program to one class shows the shared heat under each of its classes.
- **The heat sheet** names both classes on the heat and each driver's class in the car column.
- **The announcer** says both classes at the grid call ("Stock and Mod"). The position report calls each car by its place in its own class, in the order they're running: "Mo leads Mod, Sam leads Stock, Bea second in Stock." It says no gaps in a shared heat, even with **Say each car's gap to the leader** ticked, because a gap to the overall leader means nothing to a car leading another class. At the flag, after the winner, it names each class's winner: "Sam wins Stock, Alex wins Mod." The recap is told each class's top three.
- **Race History** adds a **Class Place** column for a shared race, for example "2nd in Stock", beside the overall position. The printed results sheet puts the same beside each name, for example "Bea K (2nd Stock)".
- **Export Results...** gives each driver's own class in the **Class** column (not just the heat's first class) and their place in it in a last **ClassPosition** column. The JSON has `className` and `classPosition` on each result. Both are empty for a race only one class ran in.
- **The phone results** say "2nd in Stock" under the driver's name, and a driver's own card shows their class place before the overall one: "2nd in Stock · 3rd of 7". This needs the relay redeployed.
- **Qualifying, the projection and the mains** count the shared heat as one heat of each class, with only that class's drivers in it. Under **Points per round**, a driver's place is their place in their class, and the field is their class's.
- **Championships.** A championship for one class counts the shared race with only that class's drivers, and they score their place in their class: the first Stock driver home scores first place even if a Mod car beat them. A championship for every class scores each class separately.
- **The event report** lists the shared race under each class, with that class's drivers and their places in it.

Each driver's class in the heat is the class whose heat they came from (or the class they were added to as a late entry). A driver added by hand some other way counts in their main class if it's one of the heat's, otherwise their first other class that is. A driver who races both classes is in one of them for that heat.

The curfew planner can suggest it too: when the night is running late and two classes each run one small heat a round, the **Get back on time** card suggests "Also: run Stock and Mod together (Run Together on the program) (−12 min)." See [Get back on time](#get-back-on-time).

## Start a round

Click **Start** on the card for the next race, double-click a race on the run sheet, or right-click it and choose **Start This Round**. HeatCaller asks you to confirm ("Staging and the countdown begin immediately."), then switches to **Race Control**, calls the grid, and begins staging and the countdown straight away. See [Running a race](../race-control/running-a-race.md).

You'll get an extra warning if the round has no drivers, or has already been run — starting a recorded round again records a new session and doesn't replace the existing result.

If a race is already running on **Race Control**, HeatCaller asks "Abandon the running race?" before anything is announced. See [Staging over a running race](../race-control/corrections-and-recovery.md#staging-over-a-running-race). Starting a round is refused while practice is running.

### Which round a race counts for

A race started from the program is recorded against its round. A race run without a round picked on **Race Control** (a race started by hand, for example) is handled by **Start the next race automatically** on **Race Day → Setup** (on by default): HeatCaller records it against the next round that hasn't run yet, so you work through the program without picking each round by hand. **Next race is:** sets which round it picks:

- **the class that was racing** (the default) — the unrun heat whose drivers were the ones on track: the one that holds the most of them, the earliest in the program on a tie. If no unrun heat has them, the next round for the class most of the drivers on track belong to.
- **any class, in program order** — the next unrun round overall.
- **only "*class*"** — the next round for that one class.

When **Start the next race automatically** is off and no round is picked, the race is saved to history but isn't tied to any heat. The console says so.

It only picks from the open race day's rounds. With no race day open it picks nothing, since the only rounds left would be unrun ones from an earlier meeting; the race is saved but not tied to a heat, and the console says why. Open the race day, or pick the round in the **Round:** box before the start.

Demo races are never tied to a round.

## How qualifying ranks drivers

Qualifying is worked out from a class's **recorded qualifying heats** in the active race day — even on a brand-new race day, earlier days' heats aren't used. With no race day open, nothing counts: the standings and seeding the mains say "No race day is open, so there are no standings to show - qualifying counts one race day's heats. Open the race day, or start tonight's, to see them." instead of ranking every heat the class has ever run. The same today-only results feed seeding, standings and ranking. Each class's rules come from its settings on the **Classes** page. Ghost cars are never counted.

### Most laps, then lowest time

Each heat is scored on laps completed; ties are broken by the lower total time. With **Heats that count:** at 1, a driver's best heat decides their place. With 2 or more, their best heats are added together (laps and time) and the rest are dropped.

### Best consecutive laps

Each heat is scored on the driver's quickest unbroken run of N laps (N is **Consecutive laps to count:**). The run from the start to the car's first crossing of the line isn't a lap and is never part of a run. A driver who didn't complete N laps in a heat has no valid run for that heat.

Penalties count. A time penalty, whether given during the race or afterwards in the result, is added to the run's time, and each lap of a lap penalty adds one average lap of the run. The lap times themselves are left alone, so a penalized run comes to more than its laps add up to.

With **Heats that count:** at 2 or more, a driver's best heats' runs are added together. Drivers are then ranked:

1. By **how many valid runs** make up their total — more runs rank higher.
2. Then by the **total time** of those runs — lower is better.
3. Drivers with no valid run at all go to the bottom, ranked among themselves by most laps, then lowest time.

Ranking by the number of runs first means you can't top qualifying by missing a heat: a one-heat total is never compared with a two-heat total. Running more heats can only help a driver.

A counted heat where the driver had no valid run is shown with **(no valid run)** after its name, so a total made of fewer runs than heats explains itself.

### Points per round

Points qualifying (the ROAR "Qual-Points" style) scores each qualifying **round**, not each heat. A round is all the heats with the same round number: "Q2 Heat 1" and "Q2 Heat 2" are both round 2.

1. Every driver who ran one of the round's heats is ranked against everyone else in that round: most laps, then lowest time.
2. Each driver scores their place: 1st scores 1 point, 2nd scores 2, and so on (or 0 for 1st, the IFMAR and EFRA way: see [The top qualifier on 0 points](#the-top-qualifier-on-0-points-ifmar-and-efra)). Two drivers level on laps and time share the place and its points, and the next driver takes the place after them.
3. A driver who didn't run the round, or was disqualified from it, scores the field plus one. The field is every driver with a qualifying result in the class. For example, in a class of 12, a missed round scores 13.
4. **Heats that count:** sets how many **rounds** count. Each driver's best (lowest) rounds are added up and the rest are dropped. For example, set it to 2 for "best 2 of 3".
5. Fewest points wins.

Ties are broken in this order:

1. The best finish in any single round. A driver who won a round beats one who never did.
2. The best single heat, by most laps then lowest time.

A missed round always scores worse than last place, so missing a round can never beat running it. With best 2 of 3, it is the round that's dropped.

Penalties count, because they're already in the laps and time each round is ranked on. A heat added by hand without a round number ("Extra heat") beside numbered rounds is scored as a round of its own. On a one-round night, all the heats are one round. A driver on their alternate transponder is scored once, under their main transponder.

During a heat, the [qualifying projection](#qualifying-projection) ranks the running heat with the rest of its round. The announcer's provisional pole call follows most laps then time in the heat on track.

#### The top qualifier on 0 points (IFMAR and EFRA)

IFMAR, EFRA and ROAR (at Level 5) score the fastest driver in a round **0 points**, then 2, 3, 4 and so on. That's 1 point less for every round a driver wins, and it can change the order, not only the totals:

| | Q1 | Q2 | **1st = 1 point** | **Top qualifier on 0** |
|---|---|---|---|---|
| Driver A | 1st | 4th | 1 + 4 = **5** | 0 + 4 = **4**, and A is ahead on the round win |
| Driver B | 2nd | 2nd | 2 + 2 = **4**, ahead | 2 + 2 = **4** |

To score a class the rulebook way, set **Top qualifier scores:** in the class editor (see [Class settings](drivers-and-classes.md#class-settings)). Each body's choice also brings its rules for a missed round and for ties:

| **Top qualifier scores:** | A missed or DQ'd round scores | Ties, using the counted rounds only |
|---|---|---|
| **1 point (club)** | The field plus one. | The best finish in any round, then the best heat anywhere. |
| **0 points - IFMAR (a missed round scores 500)** | 500 (IFMAR track rules 1.4.5; the off-road rules say "no points", which isn't zero). | The counted scores, lowest first, then the laps and time of the lowest-scoring round. |
| **0 points - EFRA (a missed round scores last place)** | Last place: the number of drivers in the class's qualifying (EFRA Appendix 3, 9.4.1). | The best finish in the counted rounds, then the laps and time of the best points round, then the second best. |

On the IFMAR and EFRA scales, a dropped round isn't looked at for a tie, as their rules say. The standings, the mains, the projection, heads-up qualifying, the event report and the phones all use the class's scale, and a marshal who [loses their best qualifier](#marshals-in-place) has that round scored as a missed round on the same scale.

!!! note
    IFMAR and EFRA count fewer rounds when fewer are run (for example IFMAR's best 3 of 5, but best 2 of 3 or 4). **Heats that count:** is a fixed number, so change it if the schedule is cut short. ROAR's Level 5 Qual-Points uses the same 0, 2, 3 scale; its last tie-break (the better laps and time of the two counted rounds) isn't one HeatCaller offers.

### Qualifying standings

Click **Standings** along the foot of **Next Steps** (or **Qualifying Standings** on the card once the program is complete) to see the class's current qualifying order.

<!-- screenshot: Qualifying Standings window for a best-3-consecutive class with dropped heats -->

| Column | Shows |
|---|---|
| **Pos** | Qualifying position. |
| **Driver**, **Car** | Who. |
| **Best Laps** | Laps in the counted heats. |
| **Best 3 Consecutive** | *Best-consecutive classes only.* The run time, or its total over several heats ("Best 3 Consec. x2"). |
| **Avg / Lap** | *Best-consecutive classes only.* Average lap within the counted runs. |
| **From Lap** | *Best-consecutive classes only.* Which lap the run started on. |
| **Fastest Lap** | Fastest single lap in the counted heats. |
| **Heats** | Heats run, or counted/run (for example "2/3") when some were dropped. |
| **Counted Heat** | Which heat (and when) the figures came from, or the counted heats joined with "+". |
| **Dropped** | *Only when more than one heat counts.* The heats that didn't count, and what they scored. |
| **Points** | *Points classes only.* The points total and how it was counted, for example "6 pts (best 2 of 3)". |
| **Each Round** | *Points classes only.* Every round's place and points, for example "Q1 1st (1 pt), Q2 DNS (13 pts), Q3 2nd (2 pts)". |

For a points class, **Best Laps** is headed **Best Heat** and shows the driver's best single heat (the second tie-breaker), and **Counted Heat** is headed **Counted Rounds**.

A driver who qualifies on their alternate transponder is ranked once, under their main transponder. If both of their cars ran in the same heat, the better result counts.

Drivers who couldn't be scored under the best-consecutive rule are grayed out. Double-click a row (even after sorting the table) to see exactly which session the figures came from, so you can check them in **Race Analytics → Lap Times**.

### Qualifying projection

While a qualifying heat is running, **Qualifying Projection** on the **Race Control** page opens a window showing where everyone in the class would qualify if the heat ended right now. It shows the whole class, not just the drivers on track, and updates as laps come in.

- Drivers on track are highlighted.
- The unlabeled column shows places gained (▲) or lost (▼) by this heat so far, or **NEW** if it's the driver's first heat.
- **Score** and **Heats** follow the class's qualifying rule.
- **Keep this window on top** keeps it above other windows — handy on a second screen facing the pits.

If no qualifier is running, the window says so.

## Seed the mains

When a class has finished qualifying, the card on **Next Steps** offers **Build the finals from qualifying** (it's also **Build the Finals from Qualifying...** on **More** and on the run sheet's right-click menu, available at any time).

1. Click **Build the finals from qualifying**.
2. Check the preview: every driver under the main they go in, in order, with the qualifying result that put them there (for example "14 laps, 5:02.3 (Q2 Heat 1)", "best 3 in a row 36.912" for best-consecutive qualifying, or "6 pts (best 2 of 3)" for points qualifying), the places that bump up marked **[bump-up place]**, and whether bump-ups are on. While the class's results are still provisional, it starts by saying so (see [The protest window](#the-protest-window)).
3. Click **Yes**.

How the mains are built:

- Drivers are taken in qualifying order and split into mains of **Drivers per main:** (from the class settings). The fastest go in the **A-Main**, the next group in the **B-Main**, and so on.
- If the numbers don't divide evenly, the **last** (slowest) main is the short one, never the A-Main.
- The mains are added to the program **lowest first** — C, then B, then A — so a lower main has run before the one above it and its top finishers can bump up.
- Each main except the lowest is set to receive the class's **Bump up:** number of drivers from the main below.
- A class set to a double or triple A-main gets its A-Main as two or three legs. See [Double and triple A-mains](#double-and-triple-a-mains).
- A class with a Pole Shootout gets its shootout runs first, before its mains, and a class run as an Invitational gets a series of mains for its whole field instead of A, B and C mains. The question says which. See [Pole Shootout and Invitational](pole-shootout-and-invitational.md).

### Double and triple A-mains

Set **A-main:** in the class settings to run the A-Main as more than one race, so one bad start doesn't decide the night. Each leg is added to the program as its own main, **A-Main Leg 1**, **A-Main Leg 2** and so on, after the lower mains. Every leg starts with the same seeded grid, and the announcer, Big Screen and results name the leg by its label.

Each leg is scored like a points round:

1. 1st scores 1 point, 2nd scores 2, and so on.
2. A driver who didn't start a leg, or was disqualified from it, scores the field plus one.
3. The best legs count: best 1 of 2 or best 2 of 3, or every leg if you chose that. Fewest points wins.

Ties are broken by the best finish in any single leg, then by the better finish in the last leg run.

The overall result is in the event report, under **A-Main overall**, with each driver's place and points in every leg. Each leg's own result is in **Results** like any race. Once the last leg is recorded, the announcer says who won overall straight after that leg's result, for example "Sam wins the A-Main overall, best two of three legs", and the race recap mentions it too.

The legs take their bump-ups from the B-Main together. **Move the Top Finishers Up...** (or the card on **Next Steps**) asks once and puts the B-Main's top finishers into every leg that hasn't run, with one **Undo**. Skipping bump-ups skips them for every leg too. A leg that has already run, or already has its bump-ups, is left alone.

Seeding only looks at the current race day's mains. If the class already has mains today that haven't run, seeding replaces them. If any of today's mains have already been run, seeding stops with **Mains already run** — take the ones you don't want off the program first, so recorded results aren't orphaned. Mains from earlier race days are left alone and never block seeding. A main that's out on track can't be replaced either. Seeding can be undone. As with the qualifying build, any new mains that have been run by the time you undo are kept, along with a main that's on track right now, and a **Some rounds were kept** box lists them.

### The protest window

Each qualifying round of a class, once all its heats are recorded, and each main, as soon as it's recorded, has results that stay provisional for the club's **Protest window (min):**, so a lap-count query can be dealt with while it can still be put right. It's set on the **Club Website** page, under **Let drivers query a result** (5 minutes unless you change it, up to 60). It used to be on **Race Day → Setup**; a race day that had its own value hands it over the first time you open this version.

- The announcer says it once per round, naming it: "That's Q1 done for Stock. Results are provisional for five minutes - any queries to the race desk, please." After the last round: "That's Q3 done for Stock, and that's qualifying." After a main: "That's the A-Main done for Stock."
- On the phones, the class's qualifying on the **Schedule** page, and a driver's own qualifying line, say "Provisional until 20:42" while the latest qualifying round's window is open.
- The **Big Screen**'s finished board says "RACE COMPLETE — PROVISIONAL UNTIL 20:42" while the window of the race on it is open.
- Drivers can query a result from their phone in the meantime (see [Querying a result](../online/driver-requests.md#querying-a-result)). When a round's window closes, **Something wrong?** goes from its races on each driver's night page. A round with heats still to run keeps it as before.
- A query asked while its race's window was open goes to the top of the [Inbox](../race-control/inbox.md), counted as race-blocking, marked **In the protest window** in its notes.
- The finals still wait only for the class's last qualifying round: the card on **Next Steps** says "Results are provisional until 20:42 (the protest window)." above **Build the finals from qualifying**. Building the finals before then is allowed. The question starts with the same words and "A query still to come could change this order."
- A window of 0 turns it off, and the phones behave as before.

#### Result alerts wait until results are final

Drivers who turned on result alerts on their phone (and anyone following them) are told their result only once it's final, so nobody gets told a place that a query then changes. Until then the race is on their night page as usual, but the "Your result is in" alert waits.

A qualifying round's or a main's results are final when:

- its protest window has run out, **and** every query about a race in that round has been answered in the [Inbox](../race-control/inbox.md) (noted, approved or declined), or
- you press **Make Results Final** on **Next Steps**.

The alert then goes within about 10 seconds, with the final place, including any correction you made in the meantime. Once a round is final it stays final: correcting a result after that doesn't send the alert again.

A heat waits for its whole round: the drivers in Q1 Heat 1 aren't told until every Q1 heat of the class has run and Q1's window has run out. A main is its own round. If the rest of a round is never run (rained off, or skipped), the strip offers it 20 minutes after its last heat, saying "results are waiting for the rest of the round to run", so you can make it final.

While results are held, a strip at the top of **Next Steps** says which, and why: for example "Stock Q2 results have a query waiting in the Inbox. Drivers' result alerts are held until they're final." Press **Make Results Final** to make them final at once. With several rounds held, the strip shows the one that has waited longest, and how many more there are.

To make every round wait for you, tick **Only the race director makes results final** on the **Club Website** page, under **Protest window (min):**. Then a round's alerts go only when you press **Make Results Final**, even after the window has run out. This works with a window of 0 too.

The screens and the announcer say the same:

| While results are | The phones say | The Big Screen says |
|---|---|---|
| in the protest window | "Provisional until 20:42" | "PROVISIONAL UNTIL 20:42" |
| waiting on a query | "Provisional - a query is being checked" | "PROVISIONAL - QUERY BEING CHECKED" |
| waiting for you (with the option ticked) | "Provisional until the race director makes it final" | "PROVISIONAL - AWAITING RACE DIRECTOR" |
| final | nothing | nothing |

With the option ticked, the announcer says "Results are provisional until the race director makes them final" in place of "for five minutes". When a round's results go final, the announcer says so, for example "Q2 results for Stock are now final." It says it only for a round it saw held since HeatCaller was opened, so a round that went final while the laptop was shut isn't announced later. After **Make Results Final**, **Something wrong?** goes from those races on drivers' phones straight away.

A practice, a demo race and a race outside a race day aren't held. With a window of 0 and the option unticked, alerts go as soon as the race is filed, as before. Closing the race day makes everything still held final, and drivers are sent their alerts then; someone following a driver isn't told about a race that ended more than an hour before.

!!! note
    This needs the new relay. Until your relay is updated, alerts still go as soon as a race is filed.

If the class has no recorded qualifying yet, seeding offers to add a main by hand instead.

### Add a main by hand

For a one-off main, click **+ Add Race** along the foot of **Next Steps**, or right-click the run sheet and choose **Add a Main by Hand...**. In the **Add Main** window, enter a **Round Label:** (it suggests the first letter not already used by the class's mains in today's program: "A-Main", then "B-Main", "C-Main" and so on), pick a **Track Layout:**, and tick the drivers under **Drivers in this main**. **Top:** with **from Qualifying** ticks the top N qualifiers; **All** and **None** tick or clear everyone.

A hand-added main takes part in bump-ups only if its label names a tier — "A-Main", "B Main", "A Final", "C" and so on. A label like "Consolation" isn't treated as a tier, and shows as **Main (no tier)** in the **Kind** column.

Lower mains run first, so their top finishers can bump up before the main above them runs. A tiered main you add goes in front of the first higher main still to run, and HeatCaller says where it put it. If every main above it has already run or is on track, it says its finishers can't bump up into them.

## Bump-ups

Bump-ups move the top finishers of a lower main up into the main above it. For example, with **Bump up:** set to 2, the top two in the B-Main join the A-Main. Only the current race day's mains are considered.

A bump-up can happen only when **all** of these are true:

- The lower (feeder) main has been run and recorded.
- The upper main hasn't been run yet.
- The upper main is set to receive bump-ups, and they haven't already been applied to it.

When a bump-up is due, the card on **Next Steps** says so ("B-Main has finished.") and offers **Move the top finishers up**. You can also choose **Move the Top Finishers Up...** on **More** along the foot at any time.

1. Click **Move the top finishers up** (or choose **Move the Top Finishers Up...** on **More**).
2. Check the drivers and positions listed. The list shows exactly who will move.
3. Choose:
    - **Yes** to move them up now.
    - **No** to skip bump-ups for that main and carry on. The main is marked as done, so the card moves on. You can undo it.
    - **Cancel** to decide later. The card keeps offering bump-ups.

If every driver who would bump up is already in the upper main, there's nobody to promote: HeatCaller says so in **Nothing to bump** and marks that main's bump-ups as done, so the program can move on.

The upper main **grows** to take the bumped drivers — nobody is moved down, because the lower main has already run. The bumped drivers join at the back of the upper main's list. Anyone who's already in the upper main (for example, moved there by hand), under either of their transponders, is left alone and not counted twice. A driver who raced the lower main on their alternate transponder is promoted under their main transponder and takes one place, not two. Bump-ups can only be applied once per main, and can be undone.

If no main is ready, **Nothing to bump** explains why for each main — for example "B-Main hasn't been run yet." or "This main has already been run - bump-ups have to happen before it runs."

!!! warning
    Apply bump-ups **before** starting the upper main. Once it's been run, its bump-ups can't be applied.

## Corner marshals

Many clubs have the drivers from the previous heat marshal the next one. **Marshals** works out who marshals which corner for every round of a class on the current race day.

The number of posts comes from the track layout's **Corner marshal posts:** setting (see [Track Layouts](drivers-and-classes.md#track-layouts)), using the layout of the class's rounds. If it's 0, the window tells you to set it on **Track Layouts**.

<!-- screenshot: Corner Marshals window with one round highlighted for an uncovered post -->

For each round, the **Corner Marshals** window lists **Round**, **Marshaled By**, **Post** and **Marshal**:

- Each round is marshaled by the drivers of the class's previous round, one per post in order.
- **A driver who's racing in the round is never assigned to marshal it** — for example a late addition or a driver in back-to-back heats. They're skipped, and the next driver from the previous round takes the post.
- The first round has no previous heat, so its posts are left for you to assign by hand.
- If there aren't enough free drivers, the uncovered posts are shown and the round is highlighted, for example "Q1 Heat 2 has 3 drivers free for 4 posts - 1 corner uncovered. (1 more is driving in Q2 Heat 1.)"

**Swap** covers a post with somebody else: a driver who needs to fix their car can swap their marshal duty with a friend. Select the post's row, click **Swap**, and pick who covers it (anybody racing tonight who isn't driving in that round). The roster then reads, for example, "Sam (covering Jo)", and the announcer's marshal call, the Next Up bar and drivers' phones all follow it. Pick the original driver again to put them back, or use **Undo**. A swap is for that one round.

**Copy as Text** copies the whole roster as plain text, ready to print or paste into a group chat.

### Marshals in place

To stop Auto start going green with empty posts, right-click the **Auto Start** pill on **Race Control** and tick **Wait for the marshals before starting** (off to start with). From then on, for every race with marshals:

- A minute before the start, a banner names them: "Marshals for Q2 Heat 3: Hugh Turn (Turn 1), Rhoda Rage (Turn 2). In place?"
- **Marshals in place** confirms them, and the race starts on time.
- If nobody has confirmed by zero, the race waits: the banner reads "Q2 Heat 3 is waiting for its marshals", and the announcer calls them once: "Marshals for Q2 Heat 3, to your posts please: Hugh Turn on Turn 1 and Rhoda Rage on Turn 2."
- **Someone's missing** logs a marshal who didn't turn up, and applies your club's rule, **A marshal who doesn't turn up:** on **Setup** (see [Setup](events-and-entries.md)). Get someone onto the post, then press **Marshals in place**.
    - **Loses their best qualifying result** (the default): their best counted qualifier tonight in their class goes, and their next best stands in. Under points qualifying it's their best round, which then scores as missed. **Qualifying Standings** marks them with a * and says which and why: "Marshal rule: Max Power: Lost Q1 Heat 1 (14 laps) - marshal no-show, Q3 Heat 2 (Turn 1)." The mains are seeded from it, and the event report shows it.
    - **Time penalty in their next race** (10 seconds unless you change it): added when their next race is saved, as a correction with its reason, so **Race History** shows it.
    - **Nothing**: logged only.
    - The event report lists every no-show under **Marshal no-shows**, with what the rule did. Clicking the same line in **Someone's missing** again ("... did turn up - take the no-show off") takes it back off, the time penalty too. So does **Undo**.
- **Start now** on the Hold button's menu starts without waiting.

**From the marshals' own phones.** While a driver's marshal duty is the next race to start, their night page offers **I'm at my post (Turn 3)**. A tap tells Race Control they're in, and the banner says who's in and who isn't: "Marshals for Q2 Heat 3 - 2 of 3 in: Hugh Turn, Rhoda Rage; waiting for Axel Grease (Turn 3)." When every marshal of the race has tapped it, the race no longer waits for them, as if you'd pressed **Marshals in place**. At zero the announcer calls only the posts still empty. **Marshals in place** still confirms them all, whatever the phones say. This needs the driver's own night and [Driver requests](../online/driver-requests.md) turned on.

**Swaps from phones.** On their marshal duty a driver can tap **Ask someone to cover...** and pick a driver who's checked in tonight and isn't racing or marshaling that race. The asked driver's phone says "Max P. asks you to cover Turn 3 in Q2 Heat 3 (Stock)" with **Accept** and **Decline**. A yes is the same swap **Swap** makes. While **Marshal swaps from phones need the desk's OK** is ticked under **Rules** in the [Inbox](../race-control/inbox.md) (it is to start with), the yes waits there as a **Marshal swap**, at the top as race-blocking, for you to **Approve...**. Untick it and the swap is made by itself. A no never waits.

A race with nobody on a post (a layout with no **Corner marshal posts:**) never waits.

The same marshal list is what the announcer reads out for the `{marshals}` placeholder in grid calls. See [Voice announcements](../announcer/voice.md). The Next Up bar on **Race Control** also names the round that marshals the next one.

!!! note
    The marshal roster and the heat sheet only list the current race day's rounds. With no race day open, they list every round saved for the class.

## Heat sheets

A heat sheet is a printable page for the pit table: the current race day's rounds of a class with its drivers, cars, transponders and blank columns to write laps and times in.

**To print it straight away:** choose **Print Heat Sheet...** on **More** along the foot of **Next Steps**, or on the run sheet's right-click menu. It uses the class in the **Class:** filter (or the selected round's class). Pick the printer, check the preview, and print from the preview's toolbar. Each page is fitted inside the printer's margins without being stretched.

**To save it as a picture instead:**

1. Choose **Save Heat Sheet...** on **More** or the run sheet's right-click menu.
2. Choose where to save the PNG.
3. Open it and print it at full page size.

The sheet is black on white for easy reading, with a band of the class's color across the top and beside each round, so you can sort a pile of sheets by class at a glance. It's letter-size. A class with more rounds than fit on one page runs onto as many pages as it needs, each marked "page 1 of 2" and so on. Saved, the first page goes to the file you chose and the others beside it with "-page2", "-page3" added to the name; HeatCaller asks before replacing pages already in that folder.

Each round still to run shows its estimated start after its title, for example "Q2 Heat 1 - about 20:42", from the same plan of the night as the times on the **Next Steps** run sheet. The times are worked out when you print or save, so print the sheet again later in the night for times that have moved. Rounds already run, and a sheet printed with no race day open, show none.

## The Timetable

The timetable is the day's running order with times: every heat and final in the order it runs, plus anything else happening that day — doors open, lunch, the prize-giving. It shows what's done, what's on track now and how far off its slot it started, and what's next.

Choose **Timetable...** on **More** along the foot of **Next Steps** to open it. It opens in a window of its own, titled **Timetable**; close it with **Close** or <kbd>Esc</kbd> to get back to the main window.

<!-- screenshot: Timetable window with done, on-track and up-next lines -->

### It follows the program

You don't need to build the timetable. As soon as the open race day has a program, every heat and final gets a line, in program order, and the lines keep up with the program whenever it changes — a build, seeding, bump-ups, a reorder or a delete — even while the window is shut. Lines you added yourself stay where you put them.

A round's line looks after itself:

- Starting the round stamps the line with the actual start time.
- Recording the round ticks the line off. If that race is deleted, the line goes back to not done.
- A class rename or a rebuilt final updates its wording.
- A time you set against it, its tick and its start time survive the program changing around it.

The timetable only follows the program of a real race day. With no race day open, it's left alone.

### Reading the sheet

**Up Next:** above the grid names the first line that isn't done, with its time, class and description. With nothing left it says which: "nothing - the timetable is empty." or "nothing - every line is done."

The grid shows **Done**, **Time**, **Class**, **What** and **Status**. The **Status** column shows:

- **done** (and when it started) for finished lines, faded.
- **on track · started 14:05** for a line that's started but not finished, with how far off its slot it started — **on time**, **4 min late** or **3 min early** — when the slot is a clock time.
- **up next** for the first line not yet done.
- **expected 20:47 · 7 min late** (or early) for a line still to come, once the night is 3 minutes or more off its times. It's the lateness of the last line started, plus how far Race Control has put the next race back (an approved **Need 5 more minutes**, **+1 min** or **Hold**) for that race's line and every line after it. The **Time** you typed isn't changed. The next line up shows it after **up next**.
- **(round deleted from program)** for a line whose round no longer exists.

Click the **Done** checkbox to tick a line off (or back on) by hand. Double-click a line to edit it.

The timetable's times show up elsewhere too: in the **Due** column of the run sheet on **Next Steps**, as minutes behind or ahead on the Race Control Next Up bar (at 3 minutes or more), in the **ON DECK** bar on the [Big Screen](../screens/big-screen.md), and on your club's online schedule.

### Add and change lines

**Add Entry** adds a line of your own. In **Add Schedule Entry**, set a **Time:** (or tick **No set time**), a **Class:**, and a **Description:** such as "Lunch". You need at least a class or a description. The new line goes straight after the selected line, or at the end if nothing is selected, and it stays in that place as the program changes around it.

A line from an older version may have a time typed as text, such as "TBD". It opens in **Edit Schedule Entry** with **No set time** ticked, and saving keeps the text as long as you leave the time alone. To clear it, untick **No set time** and tick it again.

Everything else is on the **More** button, which opens the same menu as right-clicking the grid:

| Menu item | What it does |
|---|---|
| **Edit...** | Changes the selected line in **Edit Schedule Entry**. On a round's line, only the time can be changed: its class and wording come from the program, so HeatCaller keeps your time and puts the rest back ("That belongs to the program"). |
| **Move Up** / **Move Down** | Moves the selected line one place. On a round's line this moves the round itself in the program, and both lists follow. On your own line it moves just that line. |
| **Fill In the Times...** | Stamps a time on every line. See below. |
| **Fill from the Program** | Puts the program's rounds back on the sheet, in program order, after asking. Rounds already there keep their time and tick, and your own lines stay where they are. You only need it after **Clear Schedule**. |
| **Print Run Sheet...** | Saves the sheet as a printable picture. See below. |
| **Delete** | Deletes the selected lines of your own, after you confirm (**Delete 3 Lines** when several are selected). A round's line can't be deleted here: take the round off the program on **Next Steps** and its line goes with it. |
| **Clear Schedule** | Removes every line on this race day's timetable, after you confirm. |

**Edit...**, **Move Up** and **Move Down** need one line selected. **Fill In the Times...**, **Print Run Sheet...** and **Clear Schedule** need at least one line on the sheet.

Edits, deletes, filling in the times, **Fill from the Program** and **Clear Schedule** can all be undone with **Undo**. Undoing only changes the race day the change was made on, and keeps any lines you've typed since. The **Clear Schedule** confirmation says it plainly: "Undo puts it back - but only until a few more changes are made or the app is closed." So if you clear it by mistake, click **Undo** straight away.

### Fill in the times

**Fill In the Times...** gives every line a time, worked down the sheet from the first race.

1. In the **Fill in the times** window, check **First race at:**. It starts from the race day's **First race at:** on **Setup**, or 10:00 if the day has none.
2. Set **Minutes per race:** (1–240). It's start to start, so allow for the changeover as well as the race itself. HeatCaller remembers the last number you used until the app closes.
3. Click **Fill In the Times**.

The rule:

- Each of the program's rounds gets the current time, and the clock moves on by the minutes per race.
- One of your own lines that already has a time keeps it, and the clock carries on from that time. So typing "13:00" against lunch moves the afternoon rather than being moved by it.
- One of your own lines without a time gets the current time, without moving the clock on. "Doors open" and "presentation" are moments, not slots.

The time you started from is written back to the race day's **First race at:**, so the two always agree.

### Print the run sheet

**Print Run Sheet...** saves the sheet as a black-on-white PNG for the drivers' stand, with a tick box, time, class and description for each line. Lines already done are ticked and struck through, and started lines show their start time. It's letter-size, and a long day runs onto more pages, saved beside the first as for the heat sheet. Open each one and print it at full page size.

### Countdown calls

The announcer can count down to each race on its own, from the time against it in the grid. Switch it on on **Voice → AI Commentary** with **Start the countdown by itself from the run sheet, at** on the **Between races** card, where you also pick which calls it makes (10, 5, 2 or 1 minutes, and time's up). It works with commentary off. See [Between races](../announcer/commentary.md#between-races). **Hold Talk** on Race Control holds it too.

The Timetable used to have a **Reminder countdown** card with its own **Start** button. It was taken out on 13 Nov 2026 because it ran alongside the Between races countdown and could call the same race twice.
