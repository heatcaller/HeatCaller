# Glossary

These are the RC racing terms and HeatCaller terms used in the app and in these docs. Where a word means something specific in HeatCaller, the definition here is what the app means by it.

This list is the standard. The app's words, these docs and the project's own plans use a term the way it's defined here, spelled the American way (color, program, canceled). Where two names have been used for one thing, the entry says which one to use.

## Racing and timing

| Term | Meaning |
|---|---|
| **Transponder** | A small electronic tag in each car that the decoder identifies as it crosses the line. Each has an ID (for example `8467BE`). HeatCaller uses the ID to know which driver crossed. A driver profile can have a second transponder for another car they run. See [Transponders](../timing/transponders.md). |
| **Decoder** | The timing box connected to the loop across the track. It reports which transponder crossed and when. HeatCaller works with direct EasyLap (USB) and I-Lap (serial) decoders, and, still marked Beta, MyLaps / AMB P3, ZRound / RiCino, Cano / RCHourglass, OpenStint and EasyLap / Robitronic serial decoders. See [Decoders](../timing/decoders.md). |
| **Loop** | The wire across the track at the timing line that the decoder listens on. |
| **Next Level Timing (NLT)** | Separate timing software. Earlier versions of HeatCaller could listen to it through its Neon API; that connection was retired in 0.50.0. HeatCaller now reads the decoder directly. |
| **Lap** | The time between two crossings of the line by the same car. |
| **Start lap** | The run from the green flag to a car's first crossing of the line. It's counted as a lap on the leaderboard, but it isn't a lap *time*, so it never counts as a best lap and is left out of best-consecutive qualifying. |
| **Minimum lap time** | Crossings quicker than this after a car's last one are treated as decoder noise (a double read), not laps. The default is 3 seconds. It's part of the race format. |
| **Rejected lap** | A crossing that came too soon after the car's last one (under the minimum lap time), so it wasn't counted as a lap. |
| **Fast lap / best lap** | A driver's quickest lap in a session. |
| **Personal best (PB)** | A driver's quickest ever lap, per track layout. Practice laps count toward personal bests. |
| **Track record** | The quickest lap ever recorded on a track layout. Practice, demo races, ghost cars, and drivers marked **Exclude from track records and points** never set records. |
| **Streak** | A run of consistent laps. A lap extends the streak if it's within a set percentage (25% by default) either side of the one before. By default a much faster lap breaks a streak as well as a slower one. The announcer can call streaks. |
| **Lapped** | When a faster car gets a full lap ahead of a slower one. The announcer can call it. |
| **Session** | One run on track that ends up in **Race History**: a race, a heat, a main or a practice. Each has a type (**Practice**, **Race** or, for a saved demo, **Demo**), a track layout and results. |
| **Practice** | Open lapping with no race structure. Practice sessions are saved flagged as Practice. They feed personal bests and lap charts but never records or championship points. |
| **Freeform session** | A race that isn't one of the program's rounds. It shows as "(freeform - no race program round)" in **Round:** on Race Control. **Quick Race** starts one. |

## Starting and flags

| Term | Meaning |
|---|---|
| **On Air** | The normal start on **Race Control**: the soundscape's jingle, the race intro, the pit lane throw and the driver introductions, a bumper, and then **Stage**. It has no button: <kbd>F1</kbd> and **Start Next** start races through it, and <kbd>0</kbd> starts it by hand or, held for a second while it runs, skips to **Stage**. |
| **Stage / Countdown / Green** | The start sequence on **Race Control**. **Stage** calls the grid, **Countdown** counts down, and **Green** starts the race. By default HeatCaller runs all three for you. |
| **Yellow flag** | A caution. The race carries on and laps still count. |
| **Red flag** | The race is stopped. The race clock pauses and laps aren't counted until **Green** resumes it. |
| **Checkered flag** | The end of the race. It's thrown automatically at the lap or time limit, or by hand by pressing and holding **Checkered** (or <kbd>F6</kbd>). |
| **Finish on next crossing** | When the limit is reached, the leader takes the flag and everyone else finishes the lap they're on. |
| **Jump start** | A car crossing the line before the green flag. Each class can watch for jump starts (on by default). A jump start is always logged, announced and shown on the leaderboard. By default there's no automatic penalty (0 seconds), so the call is left to the race director. A class can set a time penalty, and can also choose for a jump start to cost the lap. |
| **Standard start** | Everyone released on the green together, on one clock. |
| **Staggered start** | Cars released one at a time, with a fixed gap between them (5 seconds by default). **Staggered - grid order** releases the leader first. |
| **Pursuit start** | A staggered start in reverse: **Staggered - reverse grid** releases the last car on the grid first. |
| **Handicap start** | **Staggered - handicap**. Each driver's delay is their handicap time credit. |
| **Warm-up** | Free laps before a race, set with **Warm-up (s, 0 = none):** in the race format (off unless you set it). **Stage** opens the warm-up first, laps aren't counted, and when the time runs out the race is staged and the countdown follows. See [Warm-up](../race-control/running-a-race.md#warm-up). |
| **Qualifying start** | **Qualifying - own clock from 1st crossing**. Everyone goes on the green together, but each driver's clock starts at their own first crossing, so the run from the grid to the line costs nobody anything. |
| **Race format** | How a race is run: lap limit, time limit, minimum lap time, start type, streak rules and finish rule. There's an app default (set with **Format** on Race Control). A class can have its own format, plus a separate one for its qualifiers, and a single round can override it. |

## Race days, heats and mains

| Term | Meaning |
|---|---|
| **Race night** | The evening at the track: practice, check-in, the racing and the packing up. HeatCaller counts a night from 6am to 6am, so racing that runs past midnight still belongs to the night it started. Say race night, not meeting or event. In the app, a race night is kept as a race day. |
| **Race day (event)** | The app's record of one race night. Check-ins, tech, the program and the timetable are all filed against the current race day. You start one on the **Templates** tab of **Race Day → Setup**. **Close Day** stops new rounds joining it. Its results stay readable forever. See [Events, entries and check-in](../race-day/events-and-entries.md). |
| **Start Tonight** | The window that starts a race night from a choice made elsewhere: **Something different...** on Setup's **Templates** tab, Next Steps' **Start tonight like last time...**, the Calendar's **New Race Day**, **Set Up Tonight** or <kbd>Shift</kbd>+<kbd>S</kbd> when no race day is open. It can start tonight like the last race day, from a night template, or from scratch. See [The Start Tonight window](../race-day/events-and-entries.md#the-start-tonight-window). |
| **Templates, Tonight, Club rules** | The three tabs of **Race Day → Setup**. **Templates** starts a night from a saved set of night settings (its kind of night, classes, rounds, heat size, times and so on, never its heats or results). **Tonight** is the night that's open. **Club rules** holds the settings that are the club's for every night, and a change there saves straight away. See [Templates](../race-day/events-and-entries.md#templates) and [Club rules](../race-day/events-and-entries.md#club-rules). |
| **Club night** | A race day set to **Club night - just races** in **What kind of night:**: a flat list of races with no finals, seeding or bump-ups. The other kind is **Race day - heats, then finals**. |
| **Legacy event** | Holds everything recorded before HeatCaller tracked race days. It's read-only. |
| **Class** | The rulebook a group of drivers races under: how qualifying is scored, how many heats count, main size, bump-ups, race format and tech checklist. Every driver has a class. |
| **Check-in** | Marking who is actually here today, on **Race Day → Who's Racing**. Heats can be built from checked-in drivers only. |
| **Desk View** | A lock for the laptop while a volunteer minds the desk: **Desk View...** on **Race Day → Who's Racing** keeps it to check-ins, papers and money until the PIN you chose is typed. Shortcuts and the sidebar do nothing meanwhile. See [Events and entries](../race-day/events-and-entries.md#self-check-in-poster). |
| **Round** | One line in the race program: a qualifying heat or a main. |
| **Heat** | A qualifying race for a group of drivers from one class. The number of drivers per heat is set on the race day. On a club night, the program's rounds are called races instead. |
| **Qualifying rounds** | How many times each driver goes out in qualifying (3 by default), set on the race day as **Heats each driver gets:**. |
| **Qualifying** | The heats that decide the order drivers are seeded into the mains. Each class scores it one of three ways: **total laps** (most laps, then the lowest time), **best-N consecutive**, or **points per round**. |
| **Best-N consecutive** | A qualifying method that scores a driver's quickest unbroken run of N laps (3 by default, 5 is also common) and ignores the rest. It rewards a clean, sustained run over one lucky lap. The start lap is never part of the window. |
| **Heats that count** | How many of a driver's heats count toward qualifying. 1 means their single best heat decides it. 2 means "best 2 of 3": their two best heats are totaled and the worst is dropped. |
| **Points per round** | A qualifying method where each round is scored on its own by finishing position, and the fewest points wins. The class's **Top qualifier scores:** setting gives the round's winner 1 point (the club scale) or 0 points (the IFMAR and EFRA scales). See [Points per round](../race-day/program-and-mains.md#points-per-round). |
| **Heads-up qualifying (HRQF)** | A first round seeded from tonight's practice, so each driver races the ones just quicker and just slower than them. Chosen with **First round seeded:** on **Race Day → Setup**. See [Heads-up qualifying](../race-day/program-and-mains.md#heads-up-qualifying). |
| **Mixed-class heats** | Two or more small classes sharing one heat on track, each still scored on its own: its own qualifying, mains and points. See [Mixed-class heats](../race-day/program-and-mains.md#mixed-class-heats). |
| **Late entry** | A driver added after the heats are posted, with **Add a Late Entry...**. They go into the heats still to run. See [A late entry](../race-day/program-and-mains.md#a-late-entry). |
| **Drivers' meeting** | The short talk before racing: the classes in running order, the rounds, the first race, the breaks and the marshal rule. **Drivers' Meeting** on **Race Day → Next Steps** opens the **Drivers' Meeting** window, which writes it from tonight's settings to read out or print. See [The drivers' meeting](../race-day/program-and-mains.md#the-drivers-meeting). |
| **TQ (top qualifier)** | The fastest driver in qualifying. In HeatCaller, the qualifying order is what seeds the mains, so the TQ is the first driver seeded into the A-main. |
| **Main** | A final. After qualifying, drivers are split into mains by qualifying order, up to the class's main size (8 by default). |
| **A-main, B-main, C-main...** | The mains in order of pace. The fastest qualifiers go in the A-main, the next group in the B-main, and so on. If the field doesn't divide evenly, the slowest main is the short one. Lower mains run first. |
| **Bump-up** | The top finishers of a lower main (2 by default) move up into the main above it, which grows to take them. That's why lower mains run first. Set the bump-up count to 0 to switch it off. |
| **Pole Shootout** | A finals format where the top qualifiers each run alone after qualifying, slowest first and the top qualifier last, and the fastest run takes pole. Set per class in **Finals Formats**, beside the **Invitational**. See [Pole Shootout and Invitational](../race-day/pole-shootout-and-invitational.md). |
| **Seeding** | Building the mains from the qualifying order (**Build the finals from qualifying** on **Race Day → Next Steps**). |
| **Program** | The night's list of rounds, shown as **Tonight's run sheet** on **Race Day → Next Steps** and built with **Build tonight's heats**. Spelled program, never programme. |
| **Timetable** | The day's timed running order, in the **Timetable** window (**More → Timetable...** along the foot of **Race Day → Next Steps**). It follows the program's rounds by itself and holds any lines you add yourself, like lunch or prize-giving. **Print Run Sheet...** prints it. |
| **Run sheet** | A name used for two things, so say which one: the program as it shows on **Race Day → Next Steps** (**Tonight's run sheet**), or the printout of the timetable (**Print Run Sheet...** in the **Timetable** window). On its own, the program is the list of rounds and the timetable is when they run. |
| **Next Up bar** | The strip on **Race Control** showing what's running **NOW**, what's **NEXT**, and progress through the **DAY**. **Start Next** starts the next round. |
| **Auto start** | Starting the next race by itself after a gap (2:30 by default) from the last race's checkered flag. On by default; **Hold** stops the count. See [Auto start between races](../race-control/running-a-race.md#auto-start-between-races). |
| **DNS (did not start)** | A driver taken out of the next race (a broken car, gone home) with **Skip ... (DNS)**. They're listed under the finishers, grayed, and score nothing for that race. See [Skip a driver in the next race (DNS)](../race-control/running-a-race.md#skip-a-driver-in-the-next-race-dns). |
| **Protest window** | The minutes after each qualifying round and each main while its results are provisional, so a lap-count query can still be put right. See [The protest window](../race-day/program-and-mains.md#the-protest-window). |
| **Inbox** | The one window for everything waiting for the desk: drivers' requests from their phones, result queries, crew picks, club notes, the room vote and online sign-ups. Opened with **Inbox** on Race Control. See [The Inbox](../race-control/inbox.md). |
| **Marshal** | A person at a corner who puts crashed cars back on the track. If a track layout has **Corner marshal posts:** set, each heat is marshaled by the drivers from the previous heat, and the announcer can read the marshals out in the grid call. |
| **Marshals in place** | The banner button that confirms a race's marshals are at their posts, so a race set to wait for them can start. Marshals can also tap **I'm at my post** on their phones. See [Marshals in place](../race-day/program-and-mains.md#marshals-in-place). |
| **Race director** | The person running the night from the laptop: starting races, throwing the flags and settling queries. HeatCaller is written for them. |
| **Tech (scrutineering)** | Checking cars against the class rules. Each class can have a tech checklist. Inspections are recorded from **Race Day → Who's Racing**, and the full list is in the **Scrutineering log**. When a heat is staged, Race Control warns about any driver in it who hasn't passed tech today (a per-class setting, on by default). It's a warning, not a block. |
| **Rental** | A club transponder loaned to a driver who doesn't have one, tracked on the **Rentals** page. |
| **Livery** | How a car is painted, in **Livery:** (the owner's own words, like "red and gold") and **Colors:** (up to three from a fixed list) on the car in the **Garage**. The announcer says it in the driver introductions. A brand that isn't a club sponsor, or a rude word, is said as the colors instead. See [Livery](../race-day/drivers-and-classes.md#livery). |
| **Handicap** | A credit that evens out a mixed-ability grid: either seconds taken off a driver's time, or whole laps added. Handicaps are applied when results are shown. Recorded lap times, personal bests and track records are never changed. See [Practice, ghosts and demo](../race-control/practice-and-ghosts.md). |
| **Ghost car** | A virtual opponent you can race when you're on track alone. Ghosts go through the same timing as real cars, so they appear in standings, get announced and show on the Big Screen. They never count toward track records and are left out of saved results. |
| **Demo Mode** | A fake race run through the real race logic, announcer and sounds, with no decoder needed. A demo race can be saved to Race History, but it's marked Demo and never scored. |
| **Pre-race check** | A check before the green that every car in the round is being heard by the decoder. **Pre-race check** on **Race Control**, or <kbd>R</kbd>. |
| **Call-up** | The announcer calling the next race's drivers and marshals to get ready, between races. **Call Up** on the flag row (or <kbd>F12</kbd>) does it now. **Call to the Stand** on **Race Day → Next Steps** does the same. Right-click either one for more calls: what's next, get ready, one marshal by name or to tech. See [Call Up's right-click](../race-control/running-a-race.md#call-ups-right-click). |
| **Race Mode** | Full-screen Race Control with no sidebar. Toggle it with <kbd>F11</kbd>. |

## Results and championships

| Term | Meaning |
|---|---|
| **Race History** | Every saved session. Races are saved automatically when they finish. |
| **Championship (season)** | A series of rounds scored for points, on the **Championship** page. The default points are 10 for first, 9 for second, and so on down to 1 for tenth. You can edit the table. See [Results and championships](../race-control/results-and-championships.md). |
| **Best-N rounds (drop rounds)** | A championship rule like "best 5 of 7". Only each driver's N best rounds count and the rest are dropped. It's per driver, so someone who missed two rounds drops nothing. 0 counts every round. |
| **DNF (did not finish)** | In championship standings, a driver who was in a session but completed no laps. They score no points, and the round doesn't count toward their total or their dropped rounds. |
| **Podium** | A finish in the top three. |
| **Results card** | A shareable image of a race's result. One is saved automatically in `Documents\HeatCaller Results` each time a race finishes. |
| **Highlight video** | A short upright video of a driver's race, made after the flag from the announcer's calls, with captions. Every video stays on the race PC, in the night's **Highlights** folder; none goes on the club's page. See [Highlight videos](../announcer/sounds-and-music.md#highlight-videos). |
| **Achievement badge** | An award a driver earns automatically for something they did on track. Shown on the **Achievements** page and announced when earned. |

## Phones and online

| Term | Meaning |
|---|---|
| **Local Screens server** | The web server built into HeatCaller that serves pages to phones and tablets on the same Wi-Fi as the laptop. See [Local Screens](../screens/phone-and-web.md). |
| **Remote PIN** | The PIN (four or more digits) that the phone remote on the Wi-Fi server asks for before it lets anyone throw flags. The remote doesn't work without one. |
| **Manager PIN** | The PIN (six or more digits) that the race-day manager asks for before it lets anyone touch entries, the program or saved results - on the Wi-Fi server or, if turned on, through the relay. The manager doesn't work without one. See [Race-day manager](../screens/phone-and-web.md#race-day-manager). |
| **Announcer PIN** | The PIN (four or more digits) that the Announcer page asks for before it opens. It is separate from the Remote PIN, so whoever has the announcer's tablet can't throw flags, and a marshal with the remote can't silence the PA. See [Announcer](../screens/phone-and-web.md#announcer). |
| **Announcer page** | The Announcer screen on a tablet, such as an iPad on a stand: `/announcer` on the Local Screens server, listed as **Announcer:** on the **Local Screens** page. It shows the PC's Announcer screen and its buttons do the same, with its own arrangement, text size, contrast and look, kept on the PC. See [Announcer](../screens/phone-and-web.md#announcer). |
| **Relay** | A small online server, usually hosted on Fly.io, that the laptop publishes to. It gives your club a public web address for results, standings, the live race and online check-in. The laptop only ever sends to the relay. Nothing connects in to the laptop. See [Online](../online/index.md). |
| **Club id** | Your club's short name on the relay, for example `your-club`. It's part of every page address, such as `/c/your-club`. |
| **Publish token** | The secret that lets your laptop publish to your club on the relay. It starts with `hg_` and names exactly one club. Treat it like a password. See [Security and privacy](../admin/security-and-privacy.md). |
| **QR check-in** | A printed card with a QR code for one driver, made with **Print QR Check-ins** on **Race Day → Who's Racing**. Scan it at the desk with a USB scanner, or, with online check-in on, with any phone camera to open that driver's **Check In** button. It keeps working from one race night to the next. |
| **Staff PIN** | The PIN that opens *everybody's* check-in list on the club's online check-in page, for a tablet on the desk. Set on the **Club Website** page. |
| **Personal PIN (racer PIN)** | A six-digit PIN for one racer, switched on with **Give every racer their own PIN**. A racer's PIN checks in only that racer. It can't open the list or check anyone else in. No two racers share one. PINs can be changed automatically (**Every race day**, **Weekly** or **Monthly**) and emailed to racers. See [Online check-in](../online/check-in.md) and [Emailing racer PINs](../online/email.md). |
| **Look** | A set of colors HeatCaller paints with, chosen on the **Themes** page. The app has one look, and the crowd screens (Big Screen, Wi-Fi pages and online pages) have one, which can match the app. There are 18 built in, and you can make your own. See [Looks and the club logo](../screens/looks-and-logo.md). |
| **Crowd screens** | The screens other people watch: the Big Screen, the Wi-Fi pages and the club's online pages. They share one look and show the club logo. |
| **Sponsor** | A business the club has sold airtime to, listed on the **Sponsors** page: slides and videos on the Big Screen, and a spoken **sponsor read** (under [Sound and voice](#sound-and-voice) below). Nothing to do with a *driver's* **Sponsors:** on **Driver Hub**, which is what fills the `{sponsors}` placeholder in an announcement line. See [Big Screen](../screens/big-screen.md) and [Driver details used in calls](../announcer/voice.md#driver-details-used-in-calls). |
| **Backup password** | The password that protects the copy of your keys (API keys, tokens, PINs) inside a backup, so they can be unlocked on a different PC. See [Backups](../admin/backups.md). |
| **Standby PC** | A second laptop that keeps a copy of the timing laptop's race data and can **Take Over** if it dies during a race night. See [Standby PC](../admin/standby-pc.md). |
| **Go live** | The one button on the **Stream** page that starts the night's video stream: OBS opens on its **Starting soon** scene, and when signed in to YouTube HeatCaller makes tonight's broadcast and starts the stream itself. See [Go live](../online/race-video.md#go-live). |
| **Stream overlays** | Graphics laid over the camera on a race stream: positions, the closest battle, fastest laps, the grid, the podium, sponsors and what's next. They sit in OBS as a **Browser** source; seven layouts come built in, and you can make your own. See [Stream overlays](../screens/stream-overlays.md). |

## Sound and voice

| Term | Meaning |
|---|---|
| **Announcer** | HeatCaller's spoken race caller. It speaks with the HeatCaller voice, with ElevenLabs text-to-speech on your own account, or with the free Kokoro voice, chosen under **Speak with** on **Voice → Voice**. See [Voice announcements](../announcer/voice.md). |
| **HeatCaller voice** | A natural announcer voice that comes with HeatCaller, spoken through the club's relay on HeatCaller's own ElevenLabs account. The club needs no account and no key; it has a monthly allowance of characters, and the wording it speaks is fixed. See [The HeatCaller voice](../announcer/voice.md#the-heatcaller-voice). |
| **Allowance** | The characters a club may have spoken on the HeatCaller voice in a calendar month. Lines already saved on the laptop, and most fixed lines, cost nothing. See [Your club's monthly allowance](../announcer/voice.md#your-clubs-monthly-allowance). |
| **Kokoro voice** | The free voice that comes with HeatCaller: natural-sounding, running on the laptop's own processor, needing no account and no internet, and costing nothing however much the announcer talks. A new install speaks with it, and it also stands in whenever the HeatCaller voice or ElevenLabs can't speak a line. Its voice file is about 310 MB and ships in the installer; if it's missing, **Voice → Voice** shows a **Download (about 310 MB)** button. Nothing stands in underneath it, so a PC without that file can't speak at all. See [Use the Kokoro voice](../announcer/voice.md#use-the-kokoro-voice). |
| **Commentary** | Extra color commentary written by an AI model: through your club's relay when it can, and otherwise by the small model built into HeatCaller, on your own PC. See [Commentary](../announcer/commentary.md). |
| **Broadcast window** | The window that shows what the announcer is doing and has the buttons to change it, such as Hold, Play again and Skip. Opened with **Broadcast** on **Race Control**. See [The Broadcast window](../announcer/commentary.md#the-broadcast-window). |
| **Recap show** | The announcer's show after the flag: the race recap and the parts around it, such as the honors, the color segments and the pit-lane interview. See [Recap show](../announcer/commentary.md#recap-show). |
| **Where we are** | A between-races call written by the commentary: how far through the night it is, whether it's running late, and then the call-ups, in one piece. See [Where we are](../announcer/commentary.md#where-we-are). |
| **Co-announcer banner** | The band across the top of the Announcer screen where HeatCaller, your co-announcer, hands you its line, with **Say It**, **Not Now**, **Quiet** and **You Take It** beside it. It was called the co-announcer card until 2.0. See [The co-announcer banner](../announcer/voice.md#the-co-announcer-card). |
| **Ask bar** | The bar under the cards on the Announcer screen: the box to ask HeatCaller a question, **Ask**, **Hold to ask** and **Chat**, **Mic**, **Earpiece** and **Hearing**, each with a dot that's green when it's working, amber when it needs a look and gray when it's off, **HeatCaller talks to the room** and **Settings**. See [Asking HeatCaller](../announcer/voice.md#asking-heatcaller). |
| **Co-announcer Settings** | The window with the co-announcer's setup: the mic, the earpiece, hearing what you say, and asking. Opened from **Settings** in the ask bar, or by clicking **Mic**, **Earpiece** or **Hearing** in it. See [The mic and the earpiece](../announcer/voice.md#the-mic-and-the-earpiece). |
| **Drivers' own crew** | A Team Principal and a Technical Lead that each driver can pick from their phone, with a name and a voice, for the interviews. Off until **Drivers can pick their own crew** is ticked on **Voice → Cast**. See [Drivers' own crew](../announcer/commentary.md#drivers-own-crew). |
| **Sailor-mouth** | The one writing tone that swears: **Adult: Sailor-mouth - swears, crude, 18+**. Picking it asks first, every time, and a club can take it away with **Allow Sailor-mouth commentary** on **Race Day → Setup → Club rules**. See [Sailor-mouth](../announcer/commentary.md#sailor-mouth). |
| **Block** | One run of the between-races show, start to finish. It opens once, works through two or three parts with a sting between them, and plays out - so the club's playlist is interrupted once rather than once per announcement. A block never runs longer than a minute and a half, and it gives way when racing starts. See [How long a show gets](../announcer/commentary.md#how-long-a-show-gets). |
| **Opener** | The piece of music a show comes on air with. It lands, rings out, and the first words arrive over its tail. Your club's is chosen beside **Opener:** on the **Show treatment** card on **Sounds → Imaging**; a soundscape with a recap opener of its own uses that for the race recap. Later shows in the night come in part way through it, so the same fanfare isn't heard whole all evening. See [The show's music](../announcer/commentary.md#the-shows-music). |
| **Bed** | The music that runs quietly under everything a show says. It's looped, so it needn't be long, and it drops a little further while the announcer is actually speaking. Your club's is chosen beside **Music bed:** on the **Show treatment** card on **Sounds → Imaging**; a soundscape with a recap bed of its own uses that under the race recap. See [The show's music](../announcer/commentary.md#the-shows-music). |
| **Sting** | A second or two of music between one part of a show and the next, like punctuation. The soundscape's stinger is used where it has one; otherwise your club's, chosen beside **Club's sting:** on the **Show treatment** card on **Sounds → Imaging**. With none at all, a swell of the bed marks the breaks instead. See [Punctuation between the parts](../announcer/commentary.md#punctuation-between-the-parts). |
| **Sponsor read** | The few sentences a club sponsor paid to have read out loud, typed into **Their read:** on the **Sponsors** page and spoken by the announcer as written. **Share of the reads:** decides how often each sponsor is heard. Not the same thing as a *driver's* sponsors - see **Sponsor**. |
| **Rivalry** | Custom lines the announcer uses when two particular drivers are racing each other. |
| **Ambience** | Continuous background sound, such as a crowd or pit lane, that follows the race. |
| **Lap beep** | A per-driver sound played when that driver completes a lap. |
| **Soundscape** | A saved bundle of voice and sound settings on **Sounds → Soundscapes** (called an announcer style before 0.56, and a theme before 0.48). It changes how the app sounds, not how it looks. See [Soundscapes](../announcer/sounds-and-music.md#soundscapes). |
| **Venue** | A saved set of settings for one physical track: connection, preferred layout, soundscape and race defaults. Applied in one click on the **Venues** page. |
