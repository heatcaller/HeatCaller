# Stream page: motion while it works

30 Nov 2026, Asher: "act as an expert user interface engineer. explore and plan on adding a working animation for the different streaming steps. The goal is for the user to know that something is being worked on or waited for in the process without getting antsy pantscy. give me 6 detailed mockups. perform a lookback on the plan for missed items and loose ends."

Mockups: [stream-wait-motion-mockups.html](stream-wait-motion-mockups.html). Open it in a browser. The tabs along the top are **Today**, options **A** to **F**, **G** (the first pick) and **H** (B with C and E, section 10). Each one plays the same five scripts (**Go live, OBS closed**, **OBS slow to start**, **Needs you: two cameras**, **Stops: no internet**, **Test the stream**). It has speed controls (0.25× to 4×), a scrubber, **Press it again**, and a tick box for Windows' "Show animations" being off.

Plan only. Nothing here is built.

---

## 1. Where the waits are (from the code)

Every wait on the Stream page, what it says today and how long it can take. The bounds are the code's own.

"Usual" is an estimate from the plans and the card's own words ("usually within ten seconds"), not measured; phase 0's history replaces it with this laptop's own times. "Bound in code" is the code's. The mockups use 12 s for the measure and 60 s for W13: both are proposals.

| # | Wait | Started by | Says today | Usual (estimate) | Bound in code | Who it's waiting on |
|---|---|---|---|---|---|---|
| W1 | Summary | Go live | `OneClick.Summary`: "Go live will start OBS, set up OBS and pick the camera first." | at once | - | - |
| W2 | Race video on | Go live (G1) | "Turning on race video..." | at once | - | HeatCaller |
| W3 | Internet check | Go live (NE1) | *nothing* until it fails | < 1 s | 5 s (`NetCheck`) | the internet |
| W4 | Phone pages server | Go live (G2, NE11) | "Starting the phone pages server (OBS's graphics and sound come from it)..." | 1-3 s | page check | HeatCaller |
| W5 | Start OBS | Go live (G3), **Start OBS** | "Starting OBS..." / card: "Starting OBS... HeatCaller connects as soon as it opens, usually within ten seconds." | 5-15 s | **45 s** (`OneClick.ObsWait`) | OBS |
| W6 | Measure the upload | Go live, **Measure** | "Measuring the upload speed (about ten seconds)..." | ~10 s | 8 s of sending, 10 sends | the internet |
| W7 | Set up OBS | Go live (G4), **Set up OBS** | "Setting up OBS for HeatCaller...", then a line a step (`InOrderProgress`) | 5-20 s | `StepWait` per request | OBS (HeatCaller driving it) |
| W8 | Pick the camera | Go live (G5), **Find cameras** | "Picking the camera..." | 1-2 s | `StepWait` | OBS |
| W9 | YouTube's stream and key | Go live (G6) | "Getting the club's YouTube stream ready..." | 2-5 s | YouTube's timeouts | YouTube |
| W10 | Key into OBS | Go live | `pushed.Words` (second PC: the key shown, a person pastes it) | < 1 s | `StepWait` | OBS, or the person |
| W11 | Tonight's broadcast | Go live (G7) | "Making tonight's broadcast on YouTube..." | 3-10 s | YouTube's timeouts | YouTube |
| W12 | OBS starts sending | Go live (G8) | `started.Words` + "YouTube goes live a few seconds after OBS starts sending; ..." or "Now press Start Streaming in OBS." | 1-2 s | `StepWait` | OBS, or the person |
| W13 | **YouTube shows the stream** | after Go live ends | *nothing*: the run has ended and the button is back | 10-30 s | **none** | YouTube |
| W14 | Fix all / Fix both | the fix guide (F3) | W2-W8, no YouTube | as above | as above | as above |
| W15 | Test the stream | **Test the stream** | "Testing the stream, ... This takes about a minute." and the ✓ ✗ … lines | ~60 s | **2 min** | OBS, YouTube, and the person (tick "YouTube Studio shows the picture") |
| W16 | Lower the quality / the club's stream key | the fix buttons | each its own line on its row | 3-10 s | `StepWait` | OBS |
| W17 | Stop | **Stop** | the strip's words | 2-5 s | YouTube's timeouts | YouTube |
| W18 | Camera restart | by itself, up to 3 tries (#400) | `StreamWiring.AutoRestartWords(tryNumber)` | 5-10 s a try | 3 tries, never on air | OBS |
| W19 | Sign in with YouTube | **Sign in with YouTube** | "Waiting for the browser..." then after a while the "Still waiting..." question | 10-60 s | **none** (the question) | the person, in the browser |
| W20 | A press turned away | any long button while another runs | `StreamPageLayout.WaitWords(...)` on the row's line | - | - | - |
| W21 | Camera / On air pictures | every 5 s while the page shows | the picture just changes | - | - | OBS |

**What the director feels today.** One line of words changes and the main button goes grey. Nothing moves. On the 38 s an OBS first start can take, or the 10-30 s after Go live has finished but before YouTube shows the stream (W13), the page looks the same whether it's working or stuck. That's the "antsy" Asher means.

## 2. Rules every option keeps

1. **Answer on the next frame.** The press shows at once (the button presses in, the strip opens). Motion starts on the first frame after that, never after a "waiting" pause (the Focus lesson: plans/focus-motion-plan.md).
2. **Three states, never confused, and never by colour alone:**
   - **HeatCaller working**: `AppTheme.Accent` (cyan in Synthwave, blue in Midnight and Daylight). Solid, quicker motion.
   - **Waiting on OBS, YouTube or the internet**: `AppTheme.TextMuted` (grey). Hollow, slower motion, and the words say on whom.
   - **Needs you**: `AppTheme.Warning` (amber), **no motion at all**, plus the one thing to do.

   **Not `Primary`.** In Midnight and Daylight, Primary is orange (`#E8833A`, `#E07B39`), right beside Warning (`#F0B429`, `#D99400`), so "working" would read as "needs you". Amber already means a light that needs attention on this page. Clubs can also make their own looks (`LookEditorForm`), so the shape, the speed and the words must carry the state with the colours ignored.
3. **A stop or a wait on you ends the motion on its first frame.** Nothing keeps going over a red or amber line.
4. **Calm speeds.** Nothing faster than a 1.1 s cycle, and no spinning. "Working" passes take 1.6-2.4 s and "waiting" breathes at 2.6 s. Only one or two things move at once.
5. **Say more only as the wait gets longer** (the ladder):
   - 0 s: the step's words.
   - Past `max(3 s, 1.5 × its usual time)`: "Taking longer than usual" and why, in plain words.
   - Over its usual time, for a step with a bound: its limit ("Up to 45 s").
   - At the bound: the existing stop words.
6. **Honest progress (the On Air rule, RaceControlControl.OnAir).** A fill or countdown never runs ahead of the step under way. Times are learned on this laptop, never guessed. Past its estimate a step drops the countdown and just names itself.
7. **Drawn from state, not from history.** What's drawn is a pure function of (the steps, which one is running, how long it's been, now). A page shown half-way through a run draws correctly at once. The mockups' engine works this way, and the app's `StreamWaitLook` (phase 0) will too.
8. **Cheap.** OBS is encoding on the same laptop. One 30 fps timer runs only while long work runs **and** the Stream page shows, and it repaints small areas only. Nothing moves while live (L20).
9. **Windows' "Show animations" off** (Settings > Accessibility > Visual effects). That switch is `SPI_GETCLIENTAREAANIMATION`, read with `SystemParametersInfo`. `SystemInformation.UIEffectsEnabled` reads a different switch (`SPI_GETUIEFFECTS`); check this on a real Windows 11 laptop in phase 4. When it's off: nothing travels or breathes. Colour, words and the per-second numbers still change. Every mockup has this version (the tick box).
10. **Words are the app's own** where they exist. New words are marked **new** in the mockups and listed in section 8.

## 3. One step model for every long run

`OneClick.Step` has five steps (TurnOnVideo, StartServer, StartObs, SetUpObs, FillCamera). The motion needs the whole run, so phase 0 adds a pure model:

- **`StreamRunSteps.For(LongRun, facts)`**: the run's steps in order, each with an id, a short label (for A's chips), its words, **who** (HeatCaller / OBS / YouTube / the internet / the person), its row (D), its signal-path link (B) and its bound.
- The steps **already true are kept, marked "already"**, not dropped. Go live skips them (rightly), and drawing them dashed is what makes a short second press after a stop make sense (NE6).
- **Go live**: W2, W3, W4, W5, W6, W7, W8, W9, W10, W11, W12, W13.
- **Fix all**: W2-W8.
- **Test the stream**: its six checks.
- **Set up OBS**, **Measure**, **Start OBS**, **Lower the quality**, **the club's stream key** and **Stop**: one step each. Set up OBS's lines show as that step's sub-lines.
- A step can be a **wait on the person in the middle of a run** (Test the stream's YouTube Studio tick, the second PC's pasted key, "Now press Start Streaming in OBS"), not only at its end.
- Step changes come through the same in-order path as `SayLive` (`InOrderProgress`), on the window's thread. The animation timer only reads a snapshot.

## 4. The six options

All six sit on the Stream page **as built** (H: the header with **Test the stream** and the main button, the Going live strip, What people see / Graphics / Camera, the folded guide, the rows). They differ in **where the motion lives** and **what kind of time it shows**.

### A · The step rail (in the Going live strip; time per step)

The strip shows this run's steps as chips:

- Dashed "✓ Race video · already" for steps already true.
- The running chip with a slow light passing across it (1.7 s working, 2.9 s waiting), counting its own seconds.
- Finished chips keep their time ("✓ Start OBS 9 s").
- The ladder's words show under the chips.

- **Good:** the most honest, and the strip becomes a record of what happened. Every chip's text says its state ("already", the seconds, "!" for needs you, "✗" for stopped), so it doesn't rely on its border. It's cheap, since one chip repaints.
- **Bad:** eleven chips wrap to two lines at the largest text size. Counting seconds up can make a long wait feel longer, which is why the limit only shows once a step is late.

### B · The signal path flows (in the lights; time not shown, distance along the chain shown)

The six lights (Camera, Sound, Upload, YouTube, HeatCaller, Phones), today shown only while live, show for the run too:

- Three dots travel along the wire into the part being worked on. They're solid and quicker when HeatCaller works (each crosses in 2.4 s), hollow and slower when it's waiting (3.6 s).
- That part's ring breathes, and each part goes green as its steps finish.

- **Good:** teaches the chain, feels like broadcast software, and is the "green flow of dots" Asher asked to keep.
- **Bad:** several steps land on Camera, so the dots sit in one place for 20 s or more and the words line is still needed. Race Control's STREAM block reads the same statuses and must not change, so the run state is drawn on the page only, never put into `StreamChain`.

### C · The button fills, learned (on the main button; time left)

On Air's pattern on Go live:

- The main button fills from the left as the work gets done and reads "About 24 s · Start OBS".
- The time is from this laptop's last five runs, per step (a median).
- Past its estimate the button just names the step.

- **Good:** the smallest change, and a pattern the app already has. "About 20 s" is a promise, which is what stops the fidgeting.
- **Bad:** the first run has no history. It doesn't say on whom it's waiting. A wait on the person turns the very control that was filling into the fix, which is a jolt.

### D · The rows light up (in the checklist; time not shown)

- The row each step belongs to lights up: its light breathes in the accent colour while HeatCaller works and in grey while it waits, and the step's words show inside the row.
- Each row gets one short green pop as it finishes.
- A wait on you opens the row with its control (two cameras: the **Camera:** box), and the main button becomes the row's fix (**Find cameras**, as `StreamChain` gives it).

- **Good:** fits H best, since the guide's open row and the step under way become one value.
- **Bad:** the rows are at the fold on a 1366 × 768 laptop, and the director pressed Go live at the top. Rows opening and closing during the run shift the page.

### E · The patience line (one line under the header; time against the limit, only when late)

A 4 px line across the page:

- A soft glow travels along it while HeatCaller works, then sits and breathes at the right end while it waits on someone else.
- The strip's words go up the ladder one level at a time.
- A step that's late gets a small ring filling towards its limit.
- The whole run's time ("going for 0:23") is shown small.

- **Good:** the calmest. A normal run shows almost nothing but the glow and the words. It's the cheapest to draw.
- **Bad:** it doesn't say how far along the run is. A full-width moving line sits at the edge of sight, so it runs only during the work, never while live.

### F · Whose turn (three lanes in the strip; time with whoever has it)

- The strip has three lanes: *HeatCaller is working*, *Waiting on OBS or YouTube*, *Needs you*.
- A block slides (0.4 s, ease out) to the lane whose turn it is. Inside it are three soft dots for working, or one slow ring for waiting, and "9 s so far" after 3 s.
- Finished steps collect in a trail.

- **Good:** answers "is it me?", the question people really ask while they wait.
- **Bad:** the most new drawing and the most height (about 40 px more). Most of a run bounces between two lanes, and the third is empty most nights.

## 5. Side by side

| | A Rail | B Path | C Fill | D Rows | E Line | F Lanes |
|---|---|---|---|---|---|---|
| "Still going" seen from anywhere on the page | ● | ●● | ●● | ● | ●●● | ●● |
| What it's doing and how far along | ●●● | ●● | ●● | ●● | ● | ●● |
| How long (honestly) | ●● | ● | ●●● | ● | ●● | ●● |
| Whose turn (HeatCaller / OBS-YouTube / you) | ●● | ●● | ● | ●● | ●● | ●●● |
| Calm (less moving, slower) | ●●● | ●● | ●●● | ●● | ●●● | ●● |
| Small laptop, largest text size | ●● | ●● | ●●● | ● | ●●● | ● |
| CPU beside OBS (more dots = less) | ●●● | ●● | ●●● | ●● | ●●● | ●● |
| Build effort (more dots = less) | ●● | ●● | ●●● | ●● | ●●● | ● |

## 6. The pick: G (A's rail, with E's line and C's learned time)

Drawn in the **G · The pick** tab.

- **E's line** under the header: "still going", seen from anywhere on the page.
- **A's chips** in the Going live strip: what ran, what was already done, how long each took, and where it is now.
- **C's learned time, as words** in the strip's first line ("· about 25 s left"), dropped as soon as a step runs over. The **button doesn't fill**: it stays a button, greyed while held, as now.
- **E's ladder** for a late step, with the limit.
- **D's light only** on the row being worked on (it doesn't open), coloured by whose turn it is (F's idea, without F's lanes).
- **W13 tracked**: Go live's run ends only when YouTube shows the stream, or after 60 s with "YouTube hasn't shown the stream yet. Check YouTube Studio." (new words).

Why: every wait answers the three questions in order of how often they're asked: *is it still going* (the line), *what's it doing and how far along* (the chips), *how long or why so long* (about N s, then the ladder). Only the line, one chip and one row light move, all slowly, and all stop on the first frame of a stop or a wait on you. It changes no button behaviour, no row layout and nothing on Race Control.

## 7. Build phases (for G)

| Phase | What | Done when |
|---|---|---|
| 0 | Pure rules, no window. **`StreamRunSteps.For`** (section 3). **`StreamWaitLook.At(steps, running, elapsed, history, motionOn)`**: what the line, each chip, the row light and the words show at a moment, the ladder's thresholds, the learned time left, the honest cap (a step fills to at most 90% of its share). **`StreamStepHistory`**: median of the last five per step id (`AppSettings.StreamStepHistoryMs`, as `OnAirReadyHistoryMs`) | tested without a form: skips kept, ladder at max(3 s, 1.5×), no countdown past an estimate, no history means no countdown, a stop or a wait on you means no motion |
| 1 | The flow says steps, not only words. `StreamNightFlow` reports `(step id, state)` alongside `SayLive` through the same `InOrderProgress`: started / done / already / waiting on the person / stopped. W3 and W13 get words and a step | flow tests on the fake OBS and YouTube: Go live from nothing reports every step in order; the stop and two-camera flows report the right last state; nothing is reported after a stop |
| 2 | W13: after OBS starts sending, Go live watches the broadcast (the YouTube tick already reads it) until live or 60 s | flow test: the run ends on "Live", and on the 60 s words |
| 3 | Drawing: the line (`StreamWaitLine`, a 4 px control), the chips in the Going live strip, the row light. One 33 ms timer, on only while a long run runs and the page shows; `Invalidate(rect)` on the moving parts only; colours from `AppTheme` (Accent working, TextMuted waiting, Warning needs you, Success, Danger), never Primary or `SynthCyan` | screenshots in Light, Dark and Synthwave and at the largest text size; a frame-time check while a fake run plays (under 1 ms a frame) |
| 4 | Show animations off: `AppMotion.On` read from Windows (and kept fresh on `SystemEvents.UserPreferenceChanged`) | screenshot with it off: nothing moves, words and colours still change |
| 5 | Screen readers: the strip's `AccessibleName` is the step's words, and a step change (not a frame) is announced (`AccessibilityNotifyClients`) | Narrator check by hand |
| 6 | The same motion for the one-step runs: Measure, Set up OBS, Start OBS, Find cameras, Lower the quality, the club's key, Stop, the camera restart (on its row only) | each button's flow test sees its step start and end |
| 7 | Docs (`online/race-video.md`: "What Go live shows while it works"), release notes, the new words in section 8 | `mkdocs build --strict` |
| 8 | Look-back against this plan | every row ticked or written up |

## 8. New words

| Where | Words |
|---|---|
| W3 | "Checking the internet..." |
| W10 | "Putting the stream key into OBS..." |
| W12 | "OBS is starting to stream..." |
| W13 | "Waiting for YouTube to show the stream..."; after 60 s "YouTube hasn't shown the stream yet. Check YouTube Studio." |
| Ladder | "Taking longer than usual." + the step's why; "Up to *N* s."; "Waiting on OBS." / "Waiting on YouTube." / "Waiting on the internet." |
| Why, Start OBS | "OBS loads its plugins and browser sources on a first start, and Windows may be asking about OBS and the network." |
| Why, Set up OBS | "OBS is loading HeatCaller's scenes; a slow laptop takes longer the first time." |
| Why, YouTube | "YouTube is slow to answer tonight." / "YouTube takes 10 to 30 seconds to show a new stream. Nothing to do." |
| Why, internet | "Venue Wi-Fi with a sign-in page answers slowly, or not at all." |
| Time | "about *N* s left"; "already" on a chip; "under 1 s" |
| Test the stream | "Checking the stream sound..." (only "...didn't answer" / "...answers" exist today) |
| C only | "*step*: your turn" on the button while it's the person's turn |
| Decisions D1, D3 | **Stop trying**; **Open it again** |

Kept exactly as the code says them: every "...ing..." step line in section 1, the stop words (`NetCheck`, `OneClick.PickTheCamera`, `OneClick.ObsDidNotAnswer`), **Find cameras**, and "Stream tested at *time*: Everything works, from the camera to drivers' phones."

## 9. Look-back: what this plan missed, and loose ends

Done after the mockups existed, in three passes:

1. Each of the 21 waits against each option.
2. The mockups against section 2's rules.
3. The plan's colour and API claims against the code.

### Pass 1: every wait against every option

| Wait | A Rail | B Path | C Fill | D Rows | E Line | F Lanes | G |
|---|---|---|---|---|---|---|---|
| W1-W12 Go live's steps | ✓ | ✓ (several on Camera) | ✓ | ✓ | ✓ | ✓ | ✓ |
| W13 YouTube shows it | ✓ once a step | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| W14 Fix all | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| W15 Test the stream | ✓ (6 chips) | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| W16 Lower the quality, the club's key | one chip | one link | short fill | its row | ✓ | ✓ | ✓ |
| W17 Stop | one chip | ✓ | no (the button is **Stop**) | YouTube row | ✓ | ✓ | ✓ |
| W18 Camera restart | - | - | - | its row only | - | - | row light only |
| W19 Sign in with YouTube | no motion (the person's turn): words only | | | | | | words only |
| W20 A press turned away | the running chip answers it | | | | | | ✓ |
| W21 The pictures every 5 s | not a wait: never animated | | | | | | |

W16-W21 aren't in the mockup scripts. G's handling of them is written here, not drawn.

### Missed, and now in the plan

| # | Missed | Now |
|---|---|---|
| L1 | **The wait after Go live ends (W13).** The run ends when OBS starts sending; YouTube shows the stream 10-30 s later, the gap that makes people press things again. | G tracks it as a step (phase 2), with a proposed 60 s limit and its own words |
| L2 | **Primary is orange in two of the three built-in looks.** The first draft used Primary for "working". In Midnight and Daylight that sits beside the amber Warning, so "working" would read as "needs you". Found by reading `Looks.cs`. | Rule 2: Accent working, TextMuted waiting, Warning needs you; the mockups changed to match. Clubs' own looks mean the words and the motion's shape must carry the state too |
| L3 | **Waits on the person in the middle of a run.** Checking the mockups found three rule breaks. C's fill and G's "about N s left" kept counting down while it was the person's turn (Test the stream's YouTube Studio tick). D's row kept breathing. A, F and G drew the step Go live stopped on for two cameras as a green "✓ Camera", next to the amber "You". | Fixed in the mockups: no time left on the person's turn, no motion, and the step marked "!" in amber. Section 3 allows a person-wait mid-run |
| L4 | **W10, the key into OBS,** was in section 3's list but not drawn. | A "Key into OBS" chip in every Go live script; its words are new |
| L5 | **The mockups' speeds didn't match the notes.** A's light took 2.3 s and 4 s a pass, not 1.7 and 2.9. B's dots arrived every 0.4 s, under rule 4's floor. | Both fixed to the stated numbers (B: every 0.8 s working, 1.2 s waiting) |
| L6 | **Words the mockups made up.** The main button after the two-camera stop read "Pick the camera" (the app's fix is **Find cameras**), and Test the stream's verdict wasn't the code's. | Both now the code's words; section 8 lists every new word |
| L7 | **Skipped steps.** Go live skips what's already true, so a fixed list of steps would show work that never happens. | Dashed "already" chips; the two-camera script shows a second press after a stop |
| L8 | **`OneClick.Step` is too small** (five steps; no internet check, measure or YouTube steps). | `StreamRunSteps` (phase 0); `OneClick` stays for its summary line |
| L9 | **The cost beside OBS.** | Rule 8, phase 3's frame-time check, never while live |
| L10 | **Windows' "Show animations".** Nothing in the app reads it today (Focus doesn't either), and the obvious `SystemInformation.UIEffectsEnabled` is a different switch. | Rule 9 names `SPI_GETCLIENTAREAANIMATION`; phase 4 checks it on a real laptop |
| L11 | **The first run on a laptop** has no history for the time left. | No countdown until a step has history |
| L12 | **A screen reader would hear every frame** if the name changed with the seconds. | Announced on a step change only (phase 5) |
| L13 | **Single-step buttons** wait too. | Phase 6 |
| L14 | **"Usual" times looked like facts.** They're estimates; only the bounds are the code's. | Labelled in section 1 |

### Loose ends: decisions for Asher

| # | Loose end | Why it matters | Suggestion |
|---|---|---|---|
| D1 | **No way to stop a Go live that's running.** `StreamRunMain` has a token, but no button cancels it. With "up to 45 s" on screen, someone will want out. | Each step is safe to run again (NE6), so stopping between steps is safe | A small **Stop trying** (new) in the strip, acting between steps only (never part-way through setting up OBS) |
| D2 | **Race Control during a Go live.** The director often presses Go live and goes back to Race Control. The motion is on the Stream page only, and Race Control's STREAM block must not change (Asher's rule). | 40 s with no sign anywhere | Leave Race Control alone. Maybe a small working dot on the sidebar's **Stream** entry, which isn't Race Control |
| D3 | **Sign in with YouTube (W19)** waits on the person in a browser, with no limit. By rule 2 it doesn't move, so it can look stuck. | | Static "Waiting for the browser..." with **Open it again** (new), which the "Still waiting" question already offers |
| D4 | **The camera restart (W18)** runs by itself, never on air (#400), and can take three tries. | It's the one long work that starts without a press | Its row's light only, with "Restarting the camera (try 2 of 3)" (`AutoRestartWords`). Not the line or the strip, which belong to work the director started |
| D5 | **Should Focus follow "Show animations" too?** | Same Windows setting | A separate follow-up once `AppMotion.On` exists |

### About the mockups

- Checked headless: every script, both motion settings, every 50 ms (69,072 frames), with no errors or blanks.
- Looked at in the browser pane: G (OBS slow to start), B (Go live) and D (two cameras), with no console errors.
- **Not looked at:** the other tabs and moments, and the motion itself moving (each check was a still frame). Play them at 1× and 0.25× before picking.
- The scripts' times are made up but plausible. The bounds (5 s, 45 s, 2 min) are the code's.
- The mockups are drawn in the Synthwave look. G must also be seen in Midnight and Daylight (phase 3).
- In C, the button's fill and caption change while it's held. WinForms greys a disabled button, so C needs its own button paint. That's one more reason G keeps the button still.

## 10. H: B with C and E

30 Nov 2026, Asher: "mock up B with C and E". Drawn in the mockups' **H · B + C + E** tab.

### What it is

| From | What | Where on the page |
|---|---|---|
| E | The thin line, a glow travelling while HeatCaller works and breathing at the right end while it waits | Straight under the header |
| B | The six lights (Camera, Sound, Upload, YouTube, HeatCaller, Phones), shown for the whole run and **moved up** under the line. Dots flow into the part being worked on, solid when working and hollow when waiting. Each part goes green as its steps finish | Under the line, above the Going live strip |
| C | The Go live button fills from this laptop's last five runs and counts down ("About 24 s · Start OBS"). Past an estimate it just names the step ("Start OBS..."). On the person's turn it counts nothing | The main button |
| E | The ladder in the strip: the step's words, "Waiting on OBS.", "Taking longer than usual" with the reason, then the ring to the limit ("HeatCaller gives it up to 45 s.") | The Going live strip |

Each question has one place:
- *where it's got to*: the lights
- *how long*: the button
- *is it still going, and why so long*: the line and the words

H has one clock only. E's "going for 0:23" is dropped, so the button's time left is the only number counting.

### What it fixes in B, C and E on their own

- **B's dots sit still on Camera** for 20 s or more (Start OBS, Set up OBS, the camera all land there). In H the button keeps counting and the words keep changing, so a still dot doesn't read as stuck.
- **C doesn't say who it's waiting on.** In H the dots are hollow and the strip says "Waiting on OBS."
- **E doesn't say how far along it is.** In H the lights show it.

### Look-back on H

| # | Found | Answer |
|---|---|---|
| H1 | **Three things move at once** (the line, the dots, the fill), the most of any option. | All are slow (the line 2.4 s a pass, dots one every 0.8 s or 1.2 s, the fill following real steps). All stop on the first frame of a stop or a wait on you. If it feels busy on a real laptop, drop E's travelling glow and keep the line as a still colour bar: the lights already move |
| H2 | **The button changes under the director's hand.** It fills, then on a wait on you becomes **Find cameras** (from `StreamChain`'s fix), then after the stop is plain **Go live** again. | Proposed, not drawn (the mockup changes it at once): the fill empties over 0.3 s before the caption changes, never mid-fill. Worth trying both ways with Asher |
| H3 | **C's fill needs the button drawn by HeatCaller** while it's held, because WinForms greys a disabled button and the fill would be greyed with it. | A painted "held" state on that one button (phase 3). Rule 4 still holds: one main button, its own colour |
| H4 | **The fill is the button's own colour (Primary)**, which is orange in Midnight and Daylight, beside amber. | That's the button, not a state light, so it keeps Primary as every main button does. The states stay on the lights and the line (Accent, TextMuted, Warning). A wait on you never shows as a full orange bar: the fill empties first (H2) |
| H5 | **Where the lights live.** Today they show only while live, below the guide. In H they move up under the header for the run. | Either they jump up for the run and back down when live, which moves them under the director's eyes twice a night, or they live under the header for good. **Decided 30 Nov 2026, Asher: "Under the header always".** See "The lights under the header" below |
| H6 | **Race Control's STREAM block** reads the same six statuses. | Unchanged: the run's state is drawn on the page from `StreamWaitLook`, never put into `StreamChain` (as for B) |
| H7 | **Test the stream lights Phones last**, and its "OBS is sending" check belongs on Upload, not Camera. | Fixed in the mockup while checking it |
| H8 | **The parts that don't map to a light.** The internet check and the measure both land on Upload; the phone pages server on HeatCaller. | Fine for the lights. The strip's words name the step exactly, so nothing is lost |

### The lights under the header (decided)

30 Nov 2026, Asher: "Under the header always." The six lights (`SignalPathControl`) move for good from below the guide to straight under the header and E's line, and show in every state: setting up, ready, going live, live and stream ended. What that changes, and the answer to each:

| # | What changes | Answer |
|---|---|---|
| U1 | **Today they show only while live** (`_lights`, `Visible = false` until then, StreamPageControl.cs:88). | Always shown. Off states draw as the chain says today: grey "off" with race video off, the worst link amber or red when something's wrong |
| U2 | **Status said twice.** At rest, the lights and the rows both carry each part's light, which the redesign's rule 2 ("one status, said once") warned about. | The lights carry the colour and one word; the rows carry the sentence and the fix. Clicking a light opens its row, as `LinkClicked` already does, so they read as one thing in two sizes. Nothing on a row repeats the light's word |
| U3 | **The live fold.** While live, the rows fold away and the lights show with **Show each part** under them (29 Nov 2026, "where did the green flow of dots go"). | The lights stay where they now always are; **Show each part** moves to sit under them, there; the rows still fold while live |
| U4 | **The Studio in the page** (G3) hides the lights today (`SetStudioShown`). | Kept under the header with the main button, so the chain is watched while the graphics are edited; they're one row high |
| U5 | **Height on a 1366 × 768 laptop.** The lights row is about 70 px, which pushes What people see down by that much. | Compact row: the rings at 22 px and labels beside the line, about 48 px. Checked in phase 3's screenshot at the largest text size |
| U6 | **Motion at rest.** Lights always on screen mustn't move when nothing is running. | Still unless a long run runs (rule 8). While live they're drawn as today: the green dots between the lights are drawn still (`SignalPathControl` has no timer), and stay still |
| U7 | **Docs and tests** name where the lights are ("the lights show whenever you're live"). | `online/race-video.md` and the page's flow tests updated in phase 7; `StreamPageLayout`'s rule for showing the lights becomes "always" |
| U8 | **Race Control** is unchanged (Asher's rule). | Only the Stream page moves its lights; `StreamChain.For` and `LastStatuses` are untouched |

### H against G

| | G (A's rail + E + C in words) | H (B + C on the button + E) |
|---|---|---|
| How far along | chips: every step, exact | lights: six parts, rough |
| How long | "about 25 s left" in the strip | the button fills and counts down |
| What moves | line, one chip, one row light | line, dots, fill |
| Changes the button | no | yes (painted held state) |
| Teaches the chain | no | yes |
| Record of the run afterwards | yes (chip times) | no |

H feels more like broadcast software and teaches the chain, and G is calmer and more exact. Picking between them is Asher's call, best made by playing both tabs at 1×.

## 11. Build and look-back

Built 30 Nov 2026 on `claude/stream-wait-motion`: option H (B's lights, C's learned fill, E's line and ladder), with the lights under the header always. Asher: "commit the plan then build it ... perform a look back when done."

✅ built and tested. 🧪 built, checked by its rule or by eye only. ⏳ left.

| Item | State | Where, and the test |
|---|---|---|
| Phase 0: the steps, the history, the tracker, the look | ✅ | `StreamRun`, `StreamStepHistory`, `StreamRunTracker`, `StreamWaitLook` (StreamRun.cs); `StreamRunTests` (16): the plan's order, skips as "already", the median of five, the ladder at max(3 s, 1.5×), no countdown without history or past a step's usual time, the fill capped at 90% of the step under way, no motion on the person's turn or a stop, the speeds within rule 4 |
| Phase 1: the flow says its steps | ✅ | `IStreamNightScreen.RunStep` / `RunPlan`, said beside `SayLive` in `GetReadyAsync`, `GoLiveAsync`, `StartObsForGoLiveAsync`; `Go_live_from_nothing_says_each_step_in_order...`, `Two_cameras_end_the_run_on_the_persons_turn...`, `Offline_stops_the_internet_step...` |
| Test the stream's checks as steps | 🧪 | `StreamRun.TestStepFor` (tested); the flow's reports in the test loop have no flow test of their own |
| Phase 2: W13, YouTube showing the stream | ✅ | the tracker's tail, ended by the page when the broadcast is `live` or after 60 s; `Youtube_showing_the_stream_ends_the_run_once_the_broadcast_is_live` |
| Phase 3: the line, the lights, the button | ✅ / 🧪 | `StreamWaitLine`, `StreamGoingButton` (StreamWaitControls.cs), `SignalPathControl.ShowRun`; page tests for what each shows and that the timer stops. Pictures (DrawToBitmap) looked at in Daylight only |
| The lights under the header always (U1-U4, U8) | ✅ | `The_lights_sit_under_the_header_when_not_live_too`; the live fold test unchanged and passing; the Studio keeps the lights |
| Phase 4: Windows' Animation effects | 🧪 | `AppMotion` (SPI_GETCLIENTAREAANIMATION, read again on UserPreferenceChanged); the page honouring it is tested (`With_windows_animations_off...`); the Windows switch itself only by reading the API's documentation |
| Phase 5: screen readers | 🧪 | name changes announced on a step change, never a frame (the button, the lights); not tried with Narrator |
| Phase 6: one-step runs | ✅ | Set up OBS, Measure, Lower the quality, the club's stream key (`StreamRun.OnlyStep`); `Learned_times_are_kept_and_the_next_run_counts_down_from_them` |
| Learned times | ✅ | `AppSettings.StreamStepHistoryMs` (in SettingsTable's kept-by-the-app list), saved as each step is learned |
| Phase 7: docs, release notes | ✅ | `online/race-video.md` (the page tour, **While it works**), `release-notes.md` |
| `mkdocs build --strict` | ⏳ | Python isn't installed on this laptop |

### Found while building, and changed

| # | Found | Changed |
|---|---|---|
| B1 | **The button's words couldn't be read.** The first picture showed white words over the pale, unfilled part: TextRenderer ignores a Graphics clip, so the filled part's words were drawn across the whole button. | Drawn with GDI+, which keeps to the clip |
| B2 | **The light being worked on kept the chain's amber "!"**, which reads "needs you" while HeatCaller is fixing that very part. | It takes the run's colour and shows "…" while working or waiting |
| B3 | **"Show animations" is the Windows 10 name.** Windows 11 calls it **Animation effects** (Settings → Accessibility → Visual effects). | Docs, release note and the code's comment use Windows 11's name |
| B4 | **The docs first said a stop shows "Camera: your turn"** on the button. A stop ends Go live's run, so the buttons come back; only a turn mid-run (Test the stream's YouTube Studio tick) is on the button. | Docs say which is which |
| B5 | **The tail's end is seen inside a full draw**, which raised a second full draw inside the first. | A guard: the draw under way carries on and draws it |
| B6 | **Building into a folder at the repo root broke a test** that walks up from the build output looking for `HeatCaller/<file>`. Not the change. | Built inside `HeatCaller/` instead; deleted afterwards |
| B7 | **Set up OBS pressed by hand learned a time of nothing.** It measures the upload first, and the press's Set up OBS step was taken as done the moment the measure began, so the next countdown would have promised a set-up in no time. Found reading the diff, not by a test. The same would have happened to Test the stream's first step. | The press's step is a placeholder until the flow says a step; Set up OBS says its own step after any measure; a refusal stops the step instead of ending it as done. `Set_up_obs_by_hand_that_measures_first_learns_each_its_own_time`, `A_run_of_one_step_refused_at_once_learns_nothing` |

### Left, and loose ends

| # | What | Why it's left |
|---|---|---|
| X1 | **Not every wait moves yet.** **Start OBS** on its own (the OBS row's button), **Find cameras**, **Stop** (W17), **Sign in with YouTube** (W19) and the camera restart (W18) don't go through the page's long-run path, so they still show words only. | Each needs its own run kind. Stop and Sign in also touch decisions D3 and D4 |
| X2 | **The lights' height.** Always under the header, they take their full height (about 70 px at the normal text size), pushing What people see down. The compact row (U5, about 48 px) isn't built. | Worth seeing on Asher's 1366 × 768 laptop first |
| X3 | **The fill empties before the button's words change (H2)** isn't built: the button turns back into **Go live** or the fix at once. | Asher to try both |
| X4 | **Three things move at once (H1).** If it feels busy on a real night, the line's travelling glow can go and stay a still bar. | Needs a real night |
| X5 | **The tail moves while live.** Up to 60 s after OBS starts sending, the line and the YouTube light keep going, the one exception to "nothing moves while live". | Deliberate: it's the wait that made people press things again |
| X6 | **The plan is a guess.** A step Go live predicted but didn't need (the key already in OBS) shows as "already"; one it didn't predict is added when it starts. The countdown is only shown when every step still to come has been timed here. | Fine as it is; the words never claim more than is known |
| X7 | **Seen in Daylight only, at the normal text size.** Midnight, Synthwave and the largest text size aren't looked at yet, nor a real run in the app. | The app was open on this laptop during the build; a real press from OBS closed is the check that matters |
| X8 | **Decisions D1-D5** (Stop trying, a dot on the sidebar's Stream, Sign in's wait, the camera restart, Focus following Animation effects). | Decided 30 Nov 2026, Asher: "All as suggested". D1-D4 built (below); D5 held while Asher asked about it |

### The decisions, built

30 Nov 2026, Asher: "All as suggested", on `claude/stream-wait-decisions`.

| # | What | State | Where, and the test |
|---|---|---|---|
| D1 | **Stop trying** beside the filling button, for Go live and Fix all only. It stops as the next step would start (never inside one, so never inside Set up OBS), says "Stopping after this step" until then, and the strip says "Stopped. Everything done so far stays done: press Go live again to carry on." YouTube showing the stream (the tail) isn't stopped: OBS is already sending. A press too late for the last step is forgotten at the next run's start | ✅ | `StreamNightFlow.Step` / `StopTrying` / `ForgetStopTrying`, `StreamStoppedTrying`; `Stop_trying_stops_go_live_as_the_next_step_starts...`, `A_stop_trying_left_from_a_finished_run...`, `Stop_trying_shows_for_go_live_only...` |
| D2 | **A still dot on the sidebar's Stream** while the work or the tail goes on, where a count would sit (the rail's corner when the sidebar is narrow). Race Control is unchanged | ✅ / 🧪 | `SidebarNavList.SetWorking`; `SidebarWorkingDotTests`; the drawing by eye only |
| D3 | **Open it again** on the YouTube card while Sign in waits for the browser: stops the waiting sign-in and opens Google's page again, as the "still waiting" question's Yes does. Nothing moves (the director's turn) | 🧪 | `MainForm.OpenSignInAgain`; in the window, no test |
| D4 | **The camera restart on its row only**: the Camera and OBS light in the working colour, "Restarting the camera (try 2 of 3)...", and the row's own Restart camera put away while it runs. Not the line or the strip | ✅ | `StreamPageControl.RowWorking`, `StreamRow.WorkingWords`, `StreamWiring.AutoRestartingWords`; `The_camera_restarting_itself_shows_on_its_row_only` |
| D5 | **Focus following Animation effects**: Focus and Restore animate only with both Windows switches on (the older UI effects one they read, and Animation effects). The docs already said Animation effects off stills Focus; now it surely does | ✅ | `AppMotion.FocusMoves` in both places `MainForm.Focus` checked; `AppMotionTests` (Asher, 30 Nov 2026: "Add D5 and ship") |

Found while building them:

- **"Stopping after this step..." lost its dots on the button.** The app strips a trailing "..." from button captions, so the words are "Stopping after this step".
- **`StreamRun` inside MainForm is MainForm's own method**, so the step type is written out in full there.
- `One_click_leaves_an_obs_that_is_already_streaming_alone` failed once in 2 ms under load and passed alone three times and in its class: a timing-sensitive test, not this change.
