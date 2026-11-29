# Stream page overhaul: six ways to make it simple

29 Nov 2026, Asher: "I want you to plan on making an overhaul to the stream tab. it's a mess right now. the experience has improved but it's confusing. explore and plan on how to improve it. act as an expert user interface designer and come up with 6 different options to simplify and clean up this tab. create detailed mockups. when done with the plan look back and see what you missed."

Mockups: [stream-tab-mockups.html](stream-tab-mockups.html) (open it in a browser; the tabs along the top switch between today's page and options A to F).

Plan only. Nothing here is built yet.

---

## 1. What the page is today

The **Stream** page (`StreamPageControl` plus the cards `MainForm.StreamSetup.cs` hands in, plus the **Race video (YouTube)** card moved from Club Website) is, top to bottom:

| # | Part | What's in it | Controls |
|---|---|---|---|
| 1 | Intro | Two sentences about the page and the signal path | 1 label |
| 2 | Tiles | **On air**, **Live for**, **Upload**, **Drivers** | 4 tiles |
| 3 | **Tonight's stream** | The signal path (Camera, Sound, Upload, YouTube, HeatCaller, Phones), the callout (worst link, words, fix button), the same-PC note, **Go live**, **Test the stream**, **Stop**, **Be right back** | ~10 |
| 4 | **Every link** | The same six links again, in words, each with its own fix button | 18 |
| 5 | **Tonight's stream: going live** | Shown once Go live starts: what's happening, **Server:** / **Stream Key:** with **Show** / **Copy the key** / **Copy the server**, **Copy chapters**, Test the stream's lines, "YouTube Studio shows the picture", **Your phone:** link + **Copy** | ~12 |
| 6 | **YouTube** | Who's signed in, **Sign in with YouTube** / **Switch channel** / **Sign out** / **Schedule tonight's stream**, viewers, **Latency:**, **Who can watch:**, **Made for kids**, **Start and stop OBS's stream with Go live**, the live-chat note, **Advanced...** (client id, secret, file, **Save the sign-in details**), a status line | ~18 |
| 7 | **OBS** | Where OBS is, **Find OBS on this laptop by itself**, **Start OBS with HeatCaller**, **Paste OBS's connect info:**, **Server IP:** / **Server Port:** / **Server Password:**, **Use this OBS**, **Camera:**, **What the camera sees:**, **Find cameras**, **Upload speed (Mbps):**, **Measure**, **Quality:**, the quality line, **Keep a recording...**, free disk, **Switch OBS to Be right back by itself...**, **Start OBS** / **Set up OBS** / **Use the club's stream key instead**, a status line | ~25 |
| 8 | **Sound** | **Stream sound**, its level, what's left off, its address, the "This event is streamed" line, **Print the notice**, the channel note | ~7 |
| 9 | **Race video (YouTube)** | **Race video** on, public results, Ultra-low latency, **OBS on:** / **Port:** / **OBS password:**, **Lead-in (seconds):**, **Switch OBS scenes with the race** and four scene names, a hint, the OBS state, tonight's pieces, **Stream went live now** / **Stream stopped** / **Hide races...** | ~20 |

**About 115 controls on one scrolling page.** On a 1366 × 768 laptop the director sees the tiles and the signal path; Go live is just above the fold and everything else is five to eight screens down.

## 2. What's wrong with it (the designer's read)

| # | Problem | What the director feels |
|---|---|---|
| P1 | **Two jobs on one page.** Setting up (once a season: OBS, YouTube sign-in, camera, sound) and running the night (every week: Go live, watch, Be right back, Stop) are mixed together, setup taking about 85% of the space. | "Where's the bit I need tonight?" |
| P2 | **The same thing said three or four times.** The status is in the signal path, the callout, **Every link**, and again in the cards' own lines (`_obsSays`, `_ytSays`, `_liveSays`). The words often differ slightly. | "Which one is right?" |
| P3 | **Duplicated settings.** **Latency** is on the YouTube card *and* as Ultra-low latency on Race video. OBS's address, port and password are on the OBS card *and* the Race video card. Scene names are typed on Race video but filled in by **Set up OBS**. | Changing one and seeing the other unchanged is a trust bug. |
| P4 | **Card order isn't the order of doing.** YouTube comes before OBS, though OBS and the camera come first; Race video, which turns everything on, is last. | "Turn it on" is at the bottom. |
| P5 | **Expert words in plain view.** WebSocket, Server Port, client secret, Lead-in, scene names, "obsws://". Second-PC pairing shows on every laptop, though most clubs stream from one. | Feels like OBS's settings, not HeatCaller's. |
| P6 | **Too many equal buttons.** About 25 buttons, most the same weight. The page's own rule ("one main button at a time") is kept in the top card, then lost below it. | Nothing says "press this". |
| P7 | **No picture where it matters.** The camera preview is halfway down the OBS card. What viewers actually see (OBS's program, e.g. Starting soon) isn't shown at all. That's how "graphics on a black background" got missed tonight. | "It says green but YouTube is black." |
| P8 | **Live state is scattered.** While live, the facts that matter (live for, viewers, upload health, which scene is on air) sit in tiles at the top, a card in the middle and lines further down. | Hard to glance at from across the room. |
| P9 | **Rare options sit next to nightly ones.** **Made for kids**, client id, **Hide races...**, **Print the notice**, the recording switch: used once or never. | Noise. |
| P10 | **No sense of progress for a first setup.** Nothing says "3 of 5 done" or what's next after signing in. | "Am I finished?" |

## 3. Rules every option keeps

1. **One page, two jobs, kept apart:** *tonight* (go live and watch) first; *setup* behind it.
2. **One status, said once.** The signal path is the status. Its words and fix appear in one place only.
3. **Each setting once.** The duplicates in P3 go; Race video's OBS fields and scene names fold into the OBS settings (scene names under **Advanced**, since **Set up OBS** fills them).
4. **One primary button on screen**, as today's `GoLiveLook` rule already says: the fix when something's wrong, **Go live** when ready, **Stop** while live (with **Be right back** next to it).
5. **Show the picture viewers see**, not only the camera: OBS's program output, labelled with its scene ("On air: Starting soon").
6. **Plain words.** Button names that docs already use stay character for character (**Go live**, **Set up OBS**, **Measure**, **Find cameras**, **Start OBS**, **Sign in with YouTube**); words that change get the docs changed with them.
7. **Nothing moves off the page that a director needs mid-night.** Rare settings go under **Advanced**, never to another page.
8. Logic stays in pure rules (`StreamChain`, `OneClick`, `UploadCheck`, a new `StreamPageLayout`), so the new page is tested without a form.

## 4. The six options

Each is drawn in the mockups at full detail, with its setup and live states where they differ.

### Option A: Control room (one screen, setup in a drawer)

**Idea.** The page *is* the night. A big status banner ("Ready to go live" / "Live · 1:24:05 · 37 watching"), a large **On air** picture beside a smaller **Camera** picture, four compact lights, and the night's buttons. Everything else, every setting, lives in a **Settings** drawer that slides in from the right, with sections Camera & OBS, YouTube, Sound, Race video and Advanced.

- **Good:** the cleanest night view; feels like broadcast software; nothing to scroll on the night.
- **Bad:** setup becomes "hidden", so a new club has to find **Settings**. A drawer is a new control in this app (none of the other pages use one). Narrow drawer for a long form.
- **Effort:** medium-high (new drawer control, two preview pictures).

### Option B: Set up once, then Tonight (a guided first run)

**Idea.** Two modes. Until the club is set up, the page is a five-step guide: **1 Turn it on → 2 Camera and OBS → 3 YouTube → 4 Sound → 5 Test the stream**, one step on screen at a time with **Next** and a progress bar ("3 of 5"). Once all five are done, it becomes the Tonight view (like option A without a drawer). **Change the setup** reopens the guide at any step.

- **Good:** answers P10 directly; brand-new clubs can't get lost; each step has room to explain.
- **Bad:** directors who already set up see the guide as extra clicks when changing one setting. Two layouts to build and test. Deciding "set up" vs "not" needs a clear rule (the five links green once).
- **Effort:** high.

### Option C: The checklist (each link is a row that opens)

**Idea.** The signal path's links become a short checklist, top to bottom in the order you do them: **Camera and OBS**, **Sound**, **YouTube**, **Upload**, **Drivers' phones**. Each row shows its light, one line of status and its fix button. Click a row and it opens in place to show that part's settings (the OBS card's contents under Camera and OBS, and so on). Only one row is open at a time; the first one not green opens by itself. **Go live** sits in a bar at the top with the On air picture.

- **Good:** status and settings become one thing (P2, P4 solved together); progress is obvious (green rows); it reads the same on the first night and the fiftieth. Works on a 1366 × 768 screen: closed rows are one line each.
- **Bad:** a row's settings can still be long (Camera and OBS has ~12 controls). Needs an accordion control (small; `Section` can collapse).
- **Effort:** medium.

### Option D: Tabs along the top (Tonight | Camera & OBS | YouTube | Sound | Race video)

**Idea.** The page gets tabs, as **Club Website** (Website / Recording) and **Setup** (Templates / Tonight / Club rules) already have. **Tonight** holds the picture, the signal path with its one callout, the night's buttons and, once going live, the key and the test link. Each other tab is today's card, cleaned up (duplicates gone, rare settings under **Advanced**). A light on each tab name says if that part needs attention ("YouTube ●").

- **Good:** smallest change for directors and docs; uses a pattern the app already has; each tab is short.
- **Bad:** status and settings stay apart (a problem on the YouTube tab means a click from Tonight); five tabs is a lot of names; the director has to know which tab a problem lives on (the callout's fix button can jump there).
- **Effort:** low-medium.

### Option E: Two columns (Now on the left, Setup on the right)

**Idea.** A fixed left column, "Now": the On air picture, the compact signal path, the callout, **Go live** / **Stop** / **Be right back** / **Test the stream**, and live numbers. The right column scrolls with the setup groups and a small table of contents ("Camera & OBS · YouTube · Sound · Race video · Advanced") that jumps to each.

- **Good:** the night's controls never scroll away; setup is still all visible for those who like one long form.
- **Bad:** needs a wide screen. At 1366 px both columns are cramped, and below ~1200 px it must fall back to one column. The right column is still long (P1 only half solved).
- **Effort:** medium.

### Option F: The signal path is the menu (click a link to open it)

**Idea.** The six-node signal path grows into the page's navigation. Each node is a big button showing its light and one word of status; the selected node's panel opens below it with the status in a sentence, the fix, and that part's settings. When something's wrong the worst node is selected by itself; when all's green, **Tonight** (the picture and the live numbers) is selected. **Go live** stays pinned at the top right.

- **Good:** teaches the chain (camera → OBS → YouTube → phones) while you use it; status, fix and settings in one place; very compact.
- **Bad:** six nodes plus Tonight is seven "tabs" in a picture, which is less obvious than words for some directors; Upload and HeatCaller have almost no settings, so their panels are thin.
- **Effort:** medium (the `SignalPathControl` already draws the nodes; they'd become clickable).

## 5. Side by side

| | A Control room | B Guide then Tonight | C Checklist | D Tabs | E Two columns | F Path as menu |
|---|---|---|---|---|---|---|
| Night view uncluttered (P1, P8) | ●●● | ●●● | ●● | ●●● | ●● | ●● |
| Status said once (P2) | ●●● | ●●● | ●●● | ●● | ●● | ●●● |
| Order of doing (P4) | ●● | ●●● | ●●● | ●● | ●● | ●●● |
| First setup progress (P10) | ● | ●●● | ●●● | ● | ● | ●● |
| Small laptop screen | ●●● | ●●● | ●●● | ●●● | ● | ●● |
| Familiar in this app | ● | ●● | ●● | ●●● | ●● | ●● |
| Build effort (more dots = less) | ●● | ● | ●● | ●●● | ●● | ●● |
| Docs and tests to change | many | most | many | fewest | many | many |

## 6. Recommendation

**Option C, the checklist, with D's split between Tonight and the settings kept as the frame.** In practice:

- At the top, always: the **On air** picture (OBS's program, labelled with its scene), the **Camera** picture beside it, and the one primary button (fix / **Go live** / **Stop** with **Be right back**).
- Under it, the checklist: five rows, plus **Graphics** once the overlay editor moves in (section 9). Each row shows a light, one line and a fix button, and opens to that part's settings. While live, the rows shrink to their lights and the live numbers take their place.
- **Advanced** (second PC pairing, scene names, client id, lead-in, Made for kids, **Hide races...**) at the bottom of each row's settings, closed.
- **Every link**, the intro, the duplicate Race video OBS fields and its Ultra-low latency tick are removed.

Why C over the cleanest-looking (A) and the safest (D): Asher's complaint is confusion, and the confusion comes from status and settings living apart and being said several times (P2, P3). C is the only option that makes "what's wrong" and "where to fix it" the same place, without hiding setup in a drawer (A) or adding a second layout (B). It also fits a small screen.

## 7. Build phases (for the recommended option)

| Phase | What | Done when |
|---|---|---|
| 0 | `StreamPageLayout` pure rules: which row opens by itself, which button is primary, what the top bar says, in setup / ready / live / stopped states | tested without a form |
| 1 | Remove the duplicates: Race video's OBS address / port / password and Ultra-low latency tick, **Every link**, the intro; Latency only on YouTube; scene names under OBS's Advanced | the suite passes; docs say where each moved |
| 2 | The top bar: On air picture (`GetSourceScreenshot` of the program scene, every 5 s while the page shows), Camera picture, scene name, primary button, live numbers | screenshot on a scrubbed copy |
| 3 | The checklist rows with their settings moved in (Camera and OBS, Sound, YouTube, Upload, Drivers' phones), opening the first not-green row | flow tests open the right row |
| 4 | The live state: rows collapse to lights; live for, watching, upload health and the scene on air big enough to read from across the room | live-state screenshot |
| 5 | Docs (`online/race-video.md` rewritten in the new order), release notes, video notes for the tutorial series | `mkdocs build --strict` |
| 6 | Look-back against this plan | every row ticked or written up |

## 8. Look-back: what this plan missed the first time

Read back against the code, the docs and tonight's real stream, the first draft missed:

| # | Missed | Now in the plan |
|---|---|---|
| L1 | **The program picture versus the camera picture.** The first draft only moved the camera preview up. Tonight's bug was the *scene* on air, so the top shows both, and the On air one is labelled with its scene name. | Rules 5, phase 2; every mockup shows both |
| L2 | **A club not signed in to YouTube (Tier 1).** It pastes one link a night and uses **Stream went live now** / **Stream stopped**. Those buttons only make sense for that club; signed-in clubs never need them. | The YouTube row shows the paste box and those two buttons only when not signed in |
| L3 | **OBS on a second PC.** Hiding the pairing under Advanced is right for one-laptop clubs but wrong for a second-PC club on every night. | When OBS's address isn't this laptop, the pairing shows open in the Camera and OBS row |
| L4 | **Race Control's STREAM block** reads `StreamPageControl.LastStatuses`. Whatever the new page draws, those six statuses must still be worked out the same way, and Race Control must not change (Asher's rule). | Phase 0 keeps `StreamChain.For` as the one source; no Race Control edits |
| L5 | **Desk View (PIN).** A locked desk can see the page; setup must stay locked there, but **Be right back** and the picture should still work. | Phase 0's rules include a locked state; the mockups mark which controls a locked desk sees |
| L6 | **Text size.** Every label is "worn" by `_textSize` so the page follows the app's text size. Big tiles and pictures must still fit at the largest size. | Phase 2 and 4 screenshots at the largest text size too |
| L7 | **The Going live card's stream key** (**Show**, **Copy the key**) must stay behind an explicit Show and never be logged, wherever it moves. | Moved into the YouTube row's open state while going live; same rule |
| L8 | **Test the stream** has its own multi-line progress and a phone link. The first draft dropped it from the top. | A secondary button in the top bar; its progress opens as a strip under the bar |
| L9 | **Video off.** With race video off the page is mostly lights that say "off". The new page needs a clear first state: one card, "Stream the night to YouTube", with **Turn it on** (today's one button) and nothing else. | Phase 0 "off" state; mockup A to F each show it in the "first visit" strip |
| L10 | **Tests and docs that name today's cards.** Several hundred tests use the cards' controls and the docs quote button names character for character. | Phase 1 and 5; button names kept where they can be |
| L11 | **Page warm-up.** `WarmPagesInTurn` builds pages in the background; two 5-second screenshots of OBS must only run while the page shows (as C6 already does). | Phase 2 |
| L12 | **Viewers' privacy notice** (**Print the notice**, "keep the camera off the pits") is a once-a-night duty, not a setting. | Kept as a line under **Go live** while not live, not buried in Sound |

### Second look-back (after drawing the mockups)

Checking the finished mockups against today's code and this plan's own rules found more:

| # | Missed | Fix |
|---|---|---|
| L13 | **The mockups broke rule 3 themselves.** In C and F the upload speed and quality were drawn in the Camera and OBS panel *and* had their own Upload row. | Fixed in the mockups: quality, upload and **Measure** live only in the Upload row (C) / Upload node (F). In B they stay in step 3, as B has no Upload step. |
| L14 | **What Go live is doing.** Today the Going live card says each step ("Go live will start OBS, set up OBS and pick the camera first.", "Measuring the upload speed..."). None of the options said where those lines go. | The top bar's second line shows the current step while Go live runs; the row being worked on opens, with its light amber. |
| L15 | **After the stream.** **Copy chapters**, the recording's file and "stream ended" have no home in any option. | A "Stream ended" state of the top bar: how long it ran, peak viewers, **Copy chapters**, where the recording is. Kept until the next Go live. |
| L16 | **Scene buttons are a new power.** C and A draw "click a scene to put it on air". That's new (today only **Be right back** switches scenes), and a mis-click while live changes what viewers see. | Optional in phase 3. While live, only **Be right back** / back to the race stay one click; other scenes ask first. |
| L17 | **The YouTube row's rare settings.** The client id / secret / file (**Advanced...**), **Made for kids**, **Schedule tonight's stream** and the live-chat note need a place in each option. | Under the YouTube row's **Advanced**, except **Schedule tonight's stream**, which stays next to **Switch channel**. |
| L18 | **Keyboard and screen readers.** Rows that open, a drawer (A) and picture-tabs (F) all need Tab order, Enter to open, and spoken names; the signal path already has an `AccessibleName`. | Phase 3: each row is a button with its light said in words ("Camera and OBS, needs you: pick the camera"). |
| L19 | **Two OBS pictures double the load.** The camera picture already asks OBS every 5 s (NE10). Adding the program picture doubles that. | Both at 320 px wide, the program one only while the page shows; the camera one only while the Camera and OBS row is open or not live. |
| L20 | **Folding HeatCaller into Drivers' phones (C).** This is a change to what's *shown*, not to `StreamChain`: Race Control's STREAM block still gets all six. | Written into phase 0: `StreamPageLayout` maps six statuses to five rows; the worst of the two wins. |

## 9. Moving the overlay editor (the Studio) into the Stream page

Added 29 Nov 2026, Asher: "add to the plan on moving the OBS editor into it". Mockup: the **G · Graphics** tab.

### Today

- The Studio (`OverlayEditorForm`, 1,120 lines: the layout's graphics on the left, the live picture in the middle, the picked graphic's settings on the right, the part-of-the-night tabs, **Play the night**) opens as a window from **Local Screens**: **Stream overlay:** picks a layout, **Edit...** opens it.
- **The pick doesn't reach the stream.** **Stream overlay:** only shows that layout's address to paste into OBS. **Set up OBS** always points HeatCaller's overlay source at **Race night (auto)** (`overlay/auto`). So a club that picks or makes its own look on Local Screens sees no change on YouTube unless it pastes the address into OBS by hand. That's the same kind of silent gap as tonight's black picture.
- So the graphics, the one part of the stream a club *designs*, live on a different page from the stream.

### The plan

| # | What | Why |
|---|---|---|
| G1 | **A Graphics row** on the Stream page (option C: between **Camera and OBS** and **Sound**; in the other options, the matching tab / node / drawer section). Closed, it reads "Graphics: Race night (auto) · 9 of 16 showing". Open: the layout picker, a small live picture of the overlay alone, and **Edit the graphics**. | The look of the stream sits with the stream. |
| G2 | **Picking a layout puts it on the stream.** The picker sets HeatCaller's overlay source in OBS (`SetInputSettings` url to `overlay/<id>`) and is saved, so **Set up OBS** keeps it rather than putting `overlay/auto` back. | Closes the gap above. A new pure rule, `ObsSetupPlan` taking the picked layout's address instead of always `overlay/auto`. |
| G3 | **Edit the graphics opens the Studio inside the Stream page.** The page body becomes the Studio's three panes, with **← Back to the stream** and the top bar kept (On air picture, the main button), so the director can still press **Be right back** or **Stop** while editing. | One place. Today's window covers the stream controls. |
| G4 | **The Studio becomes a control.** `OverlayEditorForm`'s content moves into an `OverlayStudioControl` that both the Stream page and, for now, the old window host. The window stays only until the Stream page has it; then Local Screens' **Edit...** opens the Stream page's Graphics row instead. | Lowest-risk order: no feature is lost while it moves. |
| G5 | **While live, edits go on air as they're made** (the Studio saves on every change, and an open overlay page redraws). The Studio shows a red strip "You're live: changes show on the stream as you make them", and Undo stays one click. | A drag in the wrong place is seen by every viewer. |
| G6 | **Preview against the real camera.** The Studio's middle picture today runs the demo race on a plain background. On the Stream page it can show the overlay over the camera's last picture (the same 320 px picture the page already asks OBS for), so "will the leaderboard cover the start line?" is answered by looking. | The point of designing it next to the stream. |
| G7 | **Local Screens keeps the addresses** (**Stream overlay:** for clubs that paste into their own OBS scenes, and **Broadcast graphics:**), with one line "Pick and edit the stream's graphics on the Stream page" and its **Edit...** going there. | Clubs that run OBS their own way still have the addresses. |

### Build order (after the recommended option's phases 0-3)

| Phase | What | Done when |
|---|---|---|
| G-a | `OverlayStudioControl` from `OverlayEditorForm`, the window hosting it unchanged | the Studio's tests pass unchanged |
| G-b | Graphics row: picker, picture, **Edit the graphics**; the pick saved and given to OBS (G2) with a flow test on the fake OBS (never Asher's real one) | flow test: picking a layout sends `SetInputSettings` with `overlay/<id>`; **Set up OBS** keeps it |
| G-c | The Studio in the page body with **← Back to the stream** and the top bar (G3, G5) | screenshot, live strip shown while live |
| G-d | The camera picture behind the Studio's preview (G6) | screenshot |
| G-e | Local Screens' line and **Edit...** sent to the Stream page (G7); docs (`screens/stream-overlays.md`, `online/race-video.md`), release notes | `mkdocs build --strict` |

### Look-back on this section

- **The auto layout changes with the night by itself** (grid, racing, result, between). A club's own layout has its own "when it shows" dots. The Graphics row's closed line has to say which it is ("follows the race by itself" or "your own: 9 graphics"), or the change in G2 looks like it broke the auto switching.
- **A second PC.** The overlay's address from a second PC is the laptop's Wi-Fi address, not `localhost`. G2 uses the same `LaptopAddress(samePc)` Set up OBS already uses.
- **Desk View (PIN).** Editing the graphics is setup; a locked desk sees the Graphics row's line only.
- **The Studio needs WebView2** for its live picture (the memory notes PrintWindow flag 2 for screenshots of it). The Stream page must still work when WebView2 is missing, with the Studio saying why.

## 10. The pick: C with B's guide and G's graphics (option H)

Added 29 Nov 2026, Asher: "mock up C with the guide from B in between the stream and camera feed and checklist below. add G for camera edits next to the what the people see feed". Mockup: the **H · Combined** tab, which opens first.

**Top to bottom:**

| Part | What | From |
|---|---|---|
| Header line | STREAM, then "Not live · 39.4 Mbps up · 1080p30", **Test the stream** and the one main button (**Go live**, or the fix, or **Stop** with **Be right back** while live) | C |
| What people see | OBS's program picture, 420 px wide, labelled with its scene, with the scene buttons under it (**Starting soon**, **Racing**, **Be right back**) | C, L1 |
| Graphics | Right beside it: the **Look:** picker (it goes on the stream now), which graphics are showing, **Edit the graphics** (opens the Studio in the page) and **Make a copy**; while live, the red "changes show on the stream" line | G |
| Camera | The camera on its own, 220 px, whatever scene is on air | C |
| The guide | B's progress ("3 of 6 done"), six steps (**Turn it on**, **YouTube**, **Graphics**, **Camera and OBS**, **Sound**, **Test the stream**) and the one thing to do now, with **Back** / **Next**. Once all six are done it folds to one line, "Set up · all six done · Change the setup", and a later problem doesn't reopen it | B |
| The checklist | C's rows: **Camera and OBS**, **Graphics**, **Sound**, **YouTube**, **Upload**, **Drivers' phones**. The guide's current step is the row that's open; clicking a step opens its row, and opening a row moves the guide | C |

**Rules this adds** (phase 0, `StreamPageLayout`):

- The guide's step and the open row are one value, not two, so they can't disagree.
- "Set up" means each of the six has been green at least once on this laptop (saved), not "green right now". So a stopped OBS on a later night shows as a red row, not as an unfinished guide.
- The guide puts **Graphics** before **Camera and OBS**. That only works because the graphics can be previewed on the demo race before any camera exists, and the step says so: "You can change this later; it shows on the demo race until the camera's in."
- **Upload** and **Drivers' phones** aren't guide steps, since they set themselves up (the speed is measured; the phones follow race video). They're rows only.

**Look-back on the mix:**

- **Width.** Three things side by side at the top (420 px + Graphics + 220 px) need about 1,180 px inside the page. On a 1366 px laptop with the sidebar, the camera picture moves under What people see (the mockup's state strip shows this).
- **Two pictures of nearly the same thing.** When OBS is on **Racing**, the two pictures look alike. The camera one earns its place on **Starting soon**, **Be right back** and while picking a camera; it could shrink to a thumbnail while live.
- **The Graphics panel and the Graphics row.** Both are in the mockup. The panel is where the look is picked and edited; the row only carries the light and a line ("edit above"), so each setting is still in one place (rule 3).
- **Desk View (PIN).** The Graphics panel's picker and **Edit the graphics** are setup, so a locked desk sees the look's name only.

### A problem later on: the fix guide

Added 29 Nov 2026, Asher, on H's "A problem later on" ("A problem doesn't reopen it: the row opens with its fix, and the main button becomes that fix"): "build in a fix for this to the plan". Mockup: the two windows at the bottom of the **H** tab.

**What was wrong with H as drawn.** Once set up, the guide folded for good. A problem on a later night only opened its row and changed the main button. That's fine for one problem, but:
- With two problems (OBS closed, *so* the camera can't be checked), the director fixes the first and then has to find the second.
- Nothing said what was still fine, so one red row felt like "it's all broken".
- While live, a fix button in a row is the wrong first move: viewers are watching a black picture now, and **Be right back** comes first.

**The fix: the folded guide line becomes a fix guide.** It's the same place and the same look as the set-up guide, but it only lists what's wrong.

| # | Rule | Why |
|---|---|---|
| F1 | **When any link is amber or red after set-up**, the folded "Set up · all six done" line becomes "*N* things need you before going live" (or "...while live"), with one step per problem **in the order of the signal path**. A step that can't start until an earlier one is fixed says so ("checked once OBS is open"). | Fix them in the order they depend on each other. |
| F2 | **What's still fine is said in one dashed line** under the steps ("Still fine: Graphics · Sound · YouTube · Upload · Drivers' phones"). | One red row doesn't read as everything broken. |
| F3 | **One button for all of it** when HeatCaller can do every step itself (**Start OBS**, **Set up OBS**, **Find cameras** with no doubt, starting the phone pages server): the main button reads **Fix both** / **Fix all 3**. It runs the steps in order, as Go live's `GetReadyAsync` already does, and stops only at one that needs a person. When a step needs a person (pick between two cameras, accept the venue Wi-Fi's page), the main button is that step's fix instead. | One press, as Go live is now. |
| F4 | **Each step ticks off as its link turns green**, and when all are green the line says "Fixed" for ten seconds, then folds to "Set up · all six done" again. | The director sees it worked without reading lights. |
| F5 | **While live, the fix guide puts viewers first.** If the problem is in what viewers see (camera black or frozen, OBS's stream dropped), the first line says how long it's been ("The camera went black 20 seconds ago") and the main button is **Be right back**, unless HeatCaller already switched to it (`StreamAutoBeRightBack`). Then come the steps. The last step is "Back to the race once the picture's back", done by itself only when HeatCaller put **Be right back** on; a director's own **Be right back** is left for them to take off. | A black stream is the emergency; the fix comes second. |
| F6 | **A short grace before it opens.** A link must be amber or red for 5 seconds (10 while connecting at start-up) before the fix guide opens, so OBS starting up or a one-second Wi-Fi blip doesn't flash it. | No flicker. |
| F7 | **A problem that keeps coming back says so.** The same link going red three times in ten minutes adds a line: "The upload has dropped 3 times in 10 minutes. A cable instead of Wi-Fi would help." | The fix for a flaky link isn't the button. |
| F8 | **The night keeps a list.** Each problem, how long it lasted and what fixed it goes into the "Stream ended" state (L15): "2 problems tonight: camera black 1:12 (cable), upload dropped 0:20". | So the club fixes the cause before next week. |
| F9 | **The guide never goes back to set-up mode.** "Set up" stays done (it's saved); **Change the setup** is the only way back to the six set-up steps. | A closed OBS on race night isn't "not set up". |

**Pure rules** (phase 0, `StreamPageLayout`; tested without a form):
- `FixSteps(statuses, live)` → the steps in path order, each with its words, its fix, whether HeatCaller can do it itself, and which step it waits for.
- `FixButton(steps)` → **Fix both** / **Fix all *N*** / that step's fix / **Be right back**.
- `ShouldOpen(link, redSinceUtc, now, startingUp)` → the grace in F6.
- `Flaky(history, now)` → F7's line.

**Tests:** the fix guide opens after the grace and not before; two problems give two steps in path order with the second waiting; **Fix both** runs **Start OBS** then the camera check on the fake OBS, never Asher's real one; while live, a black camera makes **Be right back** the main button; after an automatic **Be right back** the picture's return puts **Racing** back, and after a director's own it doesn't; three drops in ten minutes give the flaky line; the night's list has each problem with its time.

**Look-back on the fix guide:**
- **It must use the same words as `StreamChain`**, not new ones, so the light, the row and the step agree (rule 2: one status, said once). The step's sentence *is* the link's words.
- **Race Control's STREAM block** already shows the worst link. It stays as it is (Asher's rule); the fix guide is the Stream page only.
- **Phones and the relay** don't need it: the relay only reports.
- **Go live while problems are open.** Go live already fixes what it can first, so it stays pressable next to **Fix both**, but as the second button.

## 11. What's needed from Asher

- Pick an option (or a mix). **Asked for: H** (C with B's guide and G's graphics).
- Say whether the Race video card's manual scene names can go under Advanced (Set up OBS fills them).
- Say whether **Club Website** keeps its small "Open the Stream page" card.
- Say whether picking a layout on the Stream page should change what OBS shows straight away (G2), or only at the next **Set up OBS**.

## 12. Build status (option H with the fix guide)

Built on `claude/stream-page-h` from 29 Nov 2026, Asher: "Build it", then "complete phase after phase without seeking permission. Perform two lookbacks when you're done ... iterate until the build has parity with the plan." Decisions taken from what H drew, in place of section 11's questions: a picked look goes on air at once (G2); scene names go under Camera and OBS's **Advanced**; Club Website keeps its "Open the Stream page" card.

✅ built and tested · 🧪 built, checked by screenshot or by hand only · ⏳ not yet · ➖ not doing, with why

| Item | Status | Where / test |
|---|---|---|
| Phase 0 pure rules | ✅ | `StreamPageLayout`, `StreamProblemLog`; `StreamPageLayoutTests` (13) |
| Phase 1 duplicates gone | ✅ | Race video's OBS address / port / password and Ultra-low tick removed; scene names moved to Camera and OBS's **Advanced** (`RelaySettingsControl.SceneGrid`); **Every link** and the intro gone |
| Phase 2 top | ✅ 🧪 | **What people see** (`ObsSetup.ProgramShotAsync`, drawn over black), **Graphics**, **Camera** in `TopRow` (three across, camera under at 1366 px / big text); `What_people_see_*` flow tests; layout sweep at every size and text size; pictures on test data |
| Phase 3 rows | ✅ | `StreamRow` (light, name, words, fix, **Open**/**Close**); each card is its row's settings; `StreamPageControlTests` |
| Phase 4 live and ended | ✅ 🧪 | rows fold into the line of lights; header "LIVE 1:24:05 · 37 watching"; **Stream ended** with `StreamWiring.EndedWords` and the night's problems |
| Phase 5 docs | ✅ | `online/race-video.md` rewritten in the page's order, `screens/stream-overlays.md`, three admin/sound pages' card names, release notes; `mkdocs build --strict` clean. Tutorial video notes ➖ (the videos show the old page; a re-shoot is its own job) |
| Phase 6 look-backs | ✅ | two, below |
| Rule 1 two jobs apart | ✅ | the guide and the top for the night; setup in the rows |
| Rule 2 one status, said once | ✅ | rows and fix steps say `StreamChain`'s own words; the server's state read from the chain only (look-back fix) |
| Rule 3 each setting once | ✅ | as phase 1; Upload's speed and quality only in the Upload row |
| Rule 4 one main button | ✅ 🧪 | `StreamPageLayout.Main`; rows' fixes, **Edit the graphics**, the guide's own button and the scene buttons are second buttons (look-back 1); the on-air scene is ticked |
| Rule 5 what viewers see | ✅ | phase 2 |
| Rule 6 plain words, names kept | ✅ | **Go live**, **Set up OBS**, **Measure**, **Find cameras**, **Start OBS**, **Sign in with YouTube** unchanged; words naming the old cards now name the rows (StreamChain, OneClick, StreamNightFlow, StreamWiring) |
| Rule 7 nothing mid-night off the page | ✅ | |
| Rule 8 logic in pure rules | ✅ | phase 0 |
| L1 program vs camera | ✅ | phase 2 |
| L2 not signed in | ✅ | **Paste a link each night instead** on the guide's YouTube step (`StreamPasteLinks`); **Stream went live now** / **Stream stopped** only when not signed in (`ManualPieceButtonsShown(state, signedIn)`, tested) |
| L3 second PC | ✅ | Camera and OBS's **Advanced** opens by itself when OBS isn't on this laptop |
| L4 Race Control's STREAM block | ✅ | `Shown` still the six `StreamChain.For` statuses, worked out every tick shown or not; Race Control untouched |
| L5 Desk View | ➖ | Desk View refuses every page but **Who's Racing** (`DeskViewRefusesPage`), so a locked desk never sees the Stream page |
| L6 text size | ✅ | layout sweep at 150%, 200% and changed while running |
| L7 stream key behind Show | ✅ | unchanged, in the strip under the main button (not the YouTube row as first planned: the strip is where Go live speaks) |
| L8 Test the stream progress | ✅ | the same strip |
| L9 video off | ✅ | **Turn it on** as the main button; `Video_off_the_main_button_turns_it_on` |
| L10 tests and docs | ✅ | |
| L11 warm-up | ✅ | the program picture only while the page shows |
| L12 the door notice | ✅ | one line under the rows while not live |
| L13 the mockups' own duplicate | ✅ | |
| L14 what Go live is doing | ✅ | the strip |
| L15 after the stream | ✅ | **Stream ended** |
| L16 scene buttons | ✅ 🧪 | **Be right back** through the flow's toggle; **Racing** takes it off; other scenes ask first while live |
| L17 YouTube's rare settings | ✅ | **Made for kids** under YouTube's **Advanced**; **Schedule tonight's stream** stays by **Switch channel** |
| L18 keyboard and readers | ✅ 🧪 | each row's card named in words with its light ("Camera and OBS, needs you: ..."); **Open** named per row; the progress bar has a name |
| L19 two pictures' load | ✅ | camera 220 px every 5 s, program 420 px every 5 s, only while the page shows |
| L20 HeatCaller folded into phones | ✅ | `StreamPageLayout.Rows`, tested |
| G1 Graphics panel | ✅ 🧪 | `BuildGraphicsPanel`: **Look:**, **Edit the graphics**, **Make a copy**, the live line |
| G2 the pick reaches OBS | ✅ 🧪 | Set up OBS uses `StreamOverlayId` (`Set_up_obs_puts_the_look_picked_*`); the picker points the overlay source at it (`ObsSetup.FollowOverlayAsync`, only in HeatCaller's collection, never on load) - the picker's own path isn't in a test, as it lives in the window |
| G3 the Studio in the page | ✅ | `StreamPageControl.ShowStudio`/`HideStudio`; `The_studio_takes_the_page_body_*`; the header stays above it |
| G4 the Studio as a control | ✅ (changed) | Not a new `OverlayStudioControl`: the window gains an in-page mode (`Body`, pop-ups owned by the main window, no Close of its own) and its page is hosted. Same result, 1,100 lines left where they are; the window keeps working for anything else that opens it; `In_the_stream_page_the_studio_*` |
| G5 live warning | ✅ 🧪 | the red line in Graphics while live; the Studio's own Undo |
| G6 preview over the camera | ✅ 🧪 | `/stream/camera.png` on the laptop's server, `&behind=camera` on the overlay page; `The_overlay_page_can_draw_*`. Not yet seen with a real camera |
| G7 Local Screens | ✅ | its **Edit** opens the Studio on the Stream page with its layout (`EditOnStreamPage`) |
| G look-back: auto vs own | ✅ | the row and panel say "follows the race by itself" or "N of M graphics showing" |
| G look-back: second PC | ✅ | the look's address from `OverlayBase(obs.ObsIsThisPc)` |
| G look-back: Desk View | ➖ | as L5 |
| G look-back: no WebView2 | 🧪 | the Studio's own message, unchanged |
| F1 the fix guide's steps | ✅ | `FixSteps`, in row order, waiting for OBS |
| F2 still fine | ✅ | `StillFine` |
| F3 Fix both | ✅ | `Main`; `StreamNightFlow.FixWhatItCanAsync`; `Fix_both_starts_obs_*_never_goes_live`; page test |
| F4 ticks off, Fixed | ✅ 🧪 | "Fixed: everything's working again." for ten seconds |
| F5 viewers first | ✅ | **Be right back** as the main button (page test); back to the race by itself only after HeatCaller's own (`BackToTheRaceByItself`, wired in the tick) |
| F6 grace | ✅ | `ShouldOpen`; page test |
| F7 keeps dropping | ✅ | `StreamProblemLog.FlakyWords` |
| F8 the night's list | ✅ | `NightWords`; only while live (look-back 2); **Fix both** and each fix button recorded |
| F9 never back to set-up | ✅ | saved steps; `Set_up_is_each_step_green_once_*` |
| H: guide and row one value | ✅ | the step opens its row; opening a row moves the guide; tested both ways |
| H: set up = green once | ✅ | `StreamSetupSteps`, seeded from what's green now |
| H: Graphics before the camera | ✅ | the step says the demo race shows it until the camera's in |
| H: Upload, phones not steps | ✅ | |
| H: width | ✅ | `TopRow` |
| H: two alike pictures while live | ➖ | the camera stays 220 px; a thumbnail while live was optional |
| Real night | ⏳ | not yet tried in HeatCaller with Asher's OBS and YouTube: G2's picker, the scene buttons and Fix both are proved on the fake OBS only |

### Look-back 1 (walking this table against the code)

- Rule 4 was broken: the rows' fix buttons, **Edit the graphics** and the scene on air were all drawn as main buttons. Fixed.
- A picture kept after OBS closed looked live (the camera's used to hide itself). Both go black when OBS isn't connected.
- **Fix both** wasn't in the night's list. Recorded now.
- G4 was done differently from the plan; written up above.

### Look-back 2 (fresh, for loose ends)

- OBS closed before going live counted as one of "tonight's problems". Only what happens while live is kept now; tested.
- A look deleted in the Studio stayed picked, so OBS would show "This overlay isn't in HeatCaller any more". It goes back to **Race night (auto)**, on the stream too.
- The Studio's page, moved out of its window, wasn't disposed with it, leaving its WebView2 running. Disposed now.
- A row's fix and **Close** shared one button bar, which dropped **Close**; and a control's `Visible` reads false inside a hidden parent, so a bar hidden once never came back. Both fixed (each button its own bar; wanted visibility kept, not read back).
- "Pick it in Camera: on the OBS card" and five other messages named cards that no longer exist. They name the rows now.
- One time format lost its backslashes on the way in (`Stream ended` threw). Fixed, tested.
