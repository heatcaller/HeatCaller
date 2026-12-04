# Live co-announcer - plan

> **For HeatCaller 2.0, after the beta.** Asher, 1 Dec 2026: this is a 2.0 change and must not mingle with the beta. The plan lives on the `claude/2.0-co-announcer` branch and is not merged into `main` while the beta runs. Nothing here is built, and no beta release should ship any part of it. How 2.0 is kept apart from the beta while it is built is in section 19.

*1 Dec 2026. Plan only, nothing built. Asked for by Asher: "a live co-announcer that is reading out stats while the human announcer adds the colour. I should be able to ask the HeatCaller to comment or answer a question, but more importantly it should proactively give out little nudges to the human."*

*Revised four times the same day:*
- *After an AI-engineering review (section 15):* lookups instead of patterns, number and name checks, local speech to text, measuring, and a test with a person in the role.
- *After a seasoned announcer's review (section 16):*
  - The human owns the start and the finish.
  - Nudges are about what the human can't see.
  - Cards you can read at a glance.
  - Numbers in spoken words.
  - Names confirmed before the night.
  - A pre-race brief.
  - The throw by name.
  - "You take it".
  - Quiet and Correction.
  - Every driver named in every race.
  - The first nights ear-only.
- *After a loyal fan's review (section 17):*
  - No praise lines and no persona.
  - Calm unless it counts.
  - Lines short enough for a loud room.
  - Lines that don't repeat.
  - No "car seven" for a name.
  - The storyline reaches the room before the start.
  - Kids down the order get their moment after the flag.
  - Facts on the cards, not scripts.
  - "You take it" is for stepping away, not replacing the human.
- *After the announcer's second look (section 18):*
  - Questions asked off-air by talkback.
  - The storyline never automatic.
  - A time limit, not a word count.
  - Moments down the order must be earned.
  - Junior rules.
  - The brief a heat early.
  - Three controls under the hand.
  - No race-director calls.
  - A clean hand-back.
  - A voice that contrasts with the human's.

## 1. What is asked for, and the rules over all of it

| # | Part | Who hears it |
|---|---|---|
| 1 | **Stats reads**: the co-announcer adds the numbers to the room in its own voice, so the human doesn't have to | The room (and the stream and Listen) |
| 2 | **Ask and answer**: the human holds talkback and asks off-air ("what's the gap to third?", "what have you got on Jake?"), and gets an answer in a couple of seconds | Only the human by default, or the room when they ask for that |
| 3 | **Nudges**: the co-announcer hands the human a story they can't see or haven't used ("Mia has never beaten Jake", "Tom's first A-Main") quietly | **Only the human**, never the room |

Asher said part 3 matters most. A nudge said over the PA is the computer talking over its own announcer, so nudges and stats reads are **two separate streams** from top to bottom.

**The rules every part follows:**
1. **The human is in charge.**
   - The human calls the start, the finish and anything big.
   - The co-announcer is the spotter and the stats voice, not a second lead.
   - One press makes it silent; one press makes it carry the race when the human has to step away (section 8).
2. **Trust over chatter.** A wrong number or a wrong name said to the room is worse than nothing. Late counts as wrong on a 5-7 s track. When in doubt, it says nothing, or tells only the human.
3. **Every driver hears their name in every race.** The room at a club is parents and pit crews, and the drivers are on the stand driving. Names matter more than gaps.
4. **Earn trust before speaking to the room.** For the first nights the co-announcer speaks to the human only, by card and ear. The human switches room stats on when they trust it.
5. **It helps the human; it doesn't replace them.**
   - The person on the mic, their jokes and knowing everyone is why club nights are fun.
   - The cards give them **things to talk about, not lines to read**. An announcer reading a screen sounds flat, and the room can hear it.
   - "You take it" is for stepping away, not a way to run nights with nobody on the mic (section 8).
6. **A tool, not a character.**
   - No made-up person with a personality and introductions. A computer that acts like a person gets mocked at a club track.
   - It never praises the human ("Good spot, Dave").
   - When it speaks, it's useful.
7. **Calm unless it counts.**
   - Its room voice is level and plain most of the time. A 2-second gap for 7th isn't a battle, and not every lap is a record.
   - The room believes a voice that only gets loud when something actually happens.
   - The existing Energy settings (`AnnouncementService.Energy.cs`) give it a lower delivery than the main announcer's.
8. **Short enough for a loud room.** Spectators stand next to a track full of screaming motors.
   - The limit is time, not words, and it changes with the race phase: about **2.5 s mid-race**, more between races.
   - "Fastest lap of the night, by a tenth, for Mia Torres" is ten words and a good PA line.
   - When a line won't fit, **keep the context and drop the number**: "Mia's quickest of the night" beats "6.102 for Mia".
9. **Juniors are spoken about the junior way.** Juniors' heats follow these rules:
   - Encouraging, and a touch slower.
   - Never "lapped", "a lap down" or a gap to the leader for a child at the back.
   - Nothing about a child falling behind, crashing out or being slow.
   - Nothing about pressure or disappointment (the rule the junior interview already follows, `CommentaryService.cs:772`).

   This is a **new** rule set: the app today only makes the tone safe for juniors (`CommentaryTones.Effective` drops Sailor-mouth when juniors are around) and keeps junior names on the PC when the club asks (`AnnouncementService.Juniors.cs`, `OfflineVoicesForJuniors`). Both still apply. With the offline-voices switch on, any co-announcer line naming a junior is said by Kokoro, and junior names are left out of Scribe keyterms.
10. **The race director's calls are not the co-announcer's.** Penalties, protests, disqualifications and jump-start rulings are said by the race director, worded with care. The co-announcer never says or hints at one: no "looks like a jump start" and no "that'll be a penalty". The existing Jump start call (`VoiceModels.cs:2147`) stays with the main announcer voice and the club's settings.

## 2. What is already built (most of it)

| Already built | Where | What the co-announcer uses it for |
|---|---|---|
| A window for whoever is on the mic, with talking points, a running feed, the order and a Spotlight | `AnnouncerForm.cs:39`, `AnnouncerControl.cs` (`RefreshTalkingPoints`, `GenerateObservations` :1106) | Where on-screen nudges and the pre-race brief go |
| An LLM line on that window, shown and never spoken | `CommentaryService.BuildTalkingPointAsync` (:6956) | The writer for brief and nudge wording |
| Story detectors as plain classes | `BattleWatch`, `RaceHorizon` ("catches him in N laps"), `RecordWatch`, `PaceWatch`, `LeadTracker` | Live triggers for nudges |
| History, head-to-head, PBs, milestones | `AnnouncementService.DriverHistory.cs` (`CallTheLapAgainstHistory` :38, `CheckMilestones` :145), `RaceCoach.*.cs`, `CommentaryHistoryFacts`, `CommentaryStakesFacts` | **The nudges that matter most**: what the human can't see |
| Spoken stat calls | `CheckCloseBattles` (`LapCalls.cs:1954`), `CheckFinalLapsGap` (`FinalLapsGap.cs:49`), splits, records | Stats reads (part 1), re-voiced and paced |
| Gaps as pure functions, and gaps in car lengths | `RaceGaps` (`LeaderboardKpi.cs:82`), `RaceCoach.CarLengths` (`RaceCoach.cs:70`) | Answers, and gaps said the way the ear wants ("half a car length") |
| A check that drops any AI line with a number not in its facts | `CommentaryNumberCheck.cs`, used at `CommentaryDirector.cs:2555` | Every spoken answer |
| The name the voice says, and a window to hear every name | `DriverProfile.SpokenName` / Announcer name (`Models.cs:672`), `NameCheckForm.cs` | Names confirmed before the night (section 10) |
| A second voice | `SecondVoice` (`VoiceModels.cs:572`), the Co-host seat (Alicia's voice by default), `CommentaryExchange` | The co-announcer's voice: a voice that sounds unlike the human's, not a character |
| Delivery by stature | `AnnouncementService.Energy.cs` | A calmer delivery for the co-announcer than the main voice |
| A director that plans segments and keeps a "said tonight" list of themes | `CommentaryDirector.cs:84`, `SaidTonight` (`CommentaryFacts.cs:163`), `SegmentKind` (`CommentaryBudget.cs:34`) | Not repeating a theme; the night's story |
| A check that a line is still true when it's about to be heard | `RaceFactsStamp`, `WhyNoLongerTrue` (`AnnouncementService.Freshness.cs:33`, :305) | Every answer and nudge, plus a check per nudge |
| Hold, for when the human takes the mic | `AnnouncerStrip.Holding` (:149) | What the mic switches on automatically |
| Play Again: tonight's lines kept as audio | `AnnouncementService.PlayAgain.cs` | Replaying a co-announcer line; finding what to correct |
| Music and crowd duck under the announcer | `MusicPlayer.SetDucked` (:735), `AmbienceService.SetDucked` | Duck under the human too |
| The full AI race call HeatCaller already does | `AnnouncementService` and the voice queue | **"You take it"**: the co-announcer carries the race when the human steps away |
| The brain: Claude Haiku 4.5 on the relay, a small local model offline | `relay/src/brain.ts:87`, `BundledLlmClient.cs:34`, `FallbackCommentaryBrain.cs:30` | Picks lookups and phrases answers; never supplies the facts |
| ONNX Runtime and llama.cpp already ship in the app | `HeatCaller.csproj` (KokoroSharp.CPU, LLamaSharp) | Local talk detection and local speech to text |
| ElevenLabs text to speech, v4 Turbo by default, plus streaming | `ElevenLabsClient.cs` (`/stream` at :680), `AnnouncementService.Streaming.cs` | The co-announcer's voice |

**What is missing:**
- No microphone input (no NAudio capture, no speech to text).
- No question-and-answer loop.
- No private way to reach the human: `AudioBus` opens one default output.
- Nothing ducks or holds when the human talks.
- Nothing knows what the human said.
- No record of which names have been confirmed by ear.

## 3. Which services, and a verdict on each

Checked against ElevenLabs' docs and API pricing page, and Anthropic's model notes, on 1 Dec 2026. Anything marked *spike* still has to be proved on a real key.

### ElevenLabs

| Service | What it is | Verdict | Why |
|---|---|---|---|
| **Realtime speech to text** (Scribe v3 Live / v2 Realtime) | Live transcription over a websocket, about 150 ms. Partial and final transcripts, manual commit, turn prediction, up to 100 keyterms / 1000 characters | **Yes, for questions** | Accurate in noise, with keyterms for this heat's names. **$0.22 per hour** (keyterms +$0.05/hour), billed per second. Model name in doubt: the docs' code says `scribe_v3_live`, the overview says v2 (*spike*). Auth is a single-use token, valid 15 minutes. |
| **Text to speech, v4 Turbo** | Already used | **Yes, keep it** | Already the live model. For brain-written answers, use the **streaming-input websocket** so speech starts before the reply is finished (*spike*: v4 Turbo over the input websocket). |
| **Agents Platform** | ElevenLabs' voice agent: their STT, an LLM, TTS and turn-taking | **Not as the spine; not for the chat between races either (phase 4, 3 Dec 2026: built on HeatCaller's own chain instead)** | 1) No "say this" message: a text `user_message` can prompt a turn, but whether it's spoken isn't documented (*spike*), and its LLM picks the words. 2) Its built-in LLM would "know" the race from pushed text, breaking the facts-only rule; our own LLM plus client tools rebuilds our chain inside theirs. 3) Built for one-to-one calls; it would take the PA and its own voice for the user. 4) Price unconfirmed ("Speech Engine" $0.08/minute ≈ $19 for a 4-hour open mic). |
| **Realtime speech-to-speech models** | Voice in, voice out | **No** | "$0.08+ LLM usage" per minute; "a custom LLM can't be used with a Realtime model". |
| **Voice Isolator** | Noise removal | **No** | Files only, not live; $0.12/minute. A headset mic is better and free. |
| **Pronunciation dictionaries** | Alias/phoneme rules | **Not built (phase 4, 3 Dec 2026)** | They only repeat the respelling HeatCaller already does on every voice, and would keep names in the club's ElevenLabs account. Found only as an agent setting at first. Names are handled now by the Announcer name respelling and a confirmed-by-ear mark (section 10), which works on every voice engine. |
| **Voice design** | A new voice from a description | **Optional** | A club could design a stats voice unlike the human's. The Co-host voice already does this. |

### On the laptop (no cloud)

| Piece | What | Verdict | Why |
|---|---|---|---|
| **Talk detection** | Silero VAD (small ONNX model) | **Yes, phase 2** | A loudness check fails against constant motor whine. Runs on the ONNX Runtime the app ships. Tuned on track recordings. |
| **Local speech to text** | whisper.cpp, or Parakeet/Moonshine through ONNX, on the human's mic | **Yes, phase 2b, opt-in** | It's what lets nudges skip what the human just said. It also hears the throw by name and catches the human's own slips. Audio never leaves the PC and costs nothing. Only names and key words have to be right (*spike*: CPU load next to timing on a club laptop). |
| **Kokoro** for ear nudges | The local voice the app has | **Yes** | Only the human hears it: speed, privacy and cost beat sound. Works offline. |

### Anthropic (the relay brain)

| Item | Verdict | Why |
|---|---|---|
| **Move the brain from Haiku 4.5 to Haiku 5.5** (`claude-haiku-5-5`) | **Yes, before phase 3** | $0.10 / $0.50 per million tokens against $1 / $5. The cache minimum is 512 tokens against Haiku 4.5's 4096, so the fixed instructions will actually cache. Breaking changes:<br>- `budget_tokens`, sampling settings and prefill return 400.<br>- Thinking is on by default and effort defaults to `medium`; set effort `low` for answers.<br>- **`brain.ts` sends `temperature` today (:768)**, which Haiku 5.5 rejects (and every model rejects from API version 2026-10-21), so it has to go.<br>A migration of its own, with its own tests. |
| **Prompt caching** | **Yes** | `brain.ts` sends no cache markers. Cache the instructions, lookup definitions and tonight's entry list; check `cache_read_input_tokens` > 0. |
| **Tool use for questions** | **Yes** | The model picks a lookup; HeatCaller returns the numbers (section 7). |

**The pick: our own chain.** The steps:
1. The question is heard: talkback (off-air), or, rarely, the throw word on air.
2. Speech to text turns it into words.
3. The brain picks a lookup.
4. HeatCaller works out the facts.
5. The brain, or a fixed sentence, phrases them.
6. The number and name checks run.
7. v4 Turbo speaks it through the existing voice queue.

The facts-only rule holds, and HeatCaller decides when to speak.

## 4. Run of show: who talks when

A race has phases, and who talks changes with each one. This table drives the co-announcer's pacing, not a single density setting. It lives in a new pure static class, **`BoothRoles`**: it takes the race phase and returns what the co-announcer may do.

| Phase | The human | The co-announcer, to the room | The co-announcer, to the human |
|---|---|---|---|
| **Call-up and grid** | Introductions, using the brief | Nothing of its own. **The storyline only if the human presses Say it** on the brief card | The brief again, as a reminder (it arrived a heat earlier, below) |
| **Start and first lap** | Calls it | **Silent** | Silent |
| **Settling (laps 2-3)** | Who got away, who's in trouble | One stat if there's a gap | Far-side spotter only |
| **Mid-race** | Stories and names | Gaps and pace in the pauses, one number at a time | Nudges, the name guarantee, far-side spotter |
| **Last minute / last 2 laps** | Calls it | **Silent** | Gap updates in the ear only ("under half a second") |
| **Finish to the winner's name** | Calls it | **Silent** | Silent |
| **After the flag** | The winner, the reaction | **One framing line**, said once the human has named the winner, and not after every race (below). Then the **moment down the order**: "PB for Lily, by two tenths." | The after-the-flag card: the winner's story, PBs down the order, the night's leader |
| **Between races** (and the after-the-flag of the heat before) | Results, housekeeping | Existing between-race segments, if the club has them on | **The next heat's brief**: this is when it is read |

**Lay out at the big moments.** From the last minute (or the last two laps) until the human has named the winner, the co-announcer says nothing to the room, at any density and for any call. Section 6 takes the final-laps gap calls off it for this reason. The same silence covers a lead change in the last lap, a crash involving the leader, and a red flag. The human's voice, the crowd and the cars carry those moments.

**How it knows the human has named the winner.** With 2b, from hearing the winner's name. Without it, from 4 s of mic quiet after the finish. Without a mic, 5 s after the leader crosses the line.

**Getting the storyline to the room, without stealing it.** Fans want the brief too: it's a reason to care about a heat they'd otherwise half-watch. But an announcer who hasn't used a story has often held it back on purpose ("she's never beaten him", saved for when she pulls alongside). A partner who tells it first has used up the announcer's best line. So the co-announcer **never says the storyline on its own**. The brief card's **Say it** sends the top story to the room in one short line, at the moment the human chooses.

**After the flag: varied, and not only the winner.**
- **Change the shape.** The framing line ("first win of the season, from sixth") is great once. By the eighth heat, the same shape every race is a catchphrase the regulars will say along with the speaker. A new `LineShapes` ledger, next to `SaidTonight`, keeps which shape of line was used. No shape repeats within three races.
- **Sometimes say nothing.** If nothing stands out, there's no framing line; a plain "Jake Mason wins it" from the human is enough. Only something real gets a line: a first, a streak, a comeback, a PB that matters.
- **The moment down the order, earned.** After the winner, one line for a driver further back who did something real:
  - a PB;
  - a first finish;
  - two or more places gained;
  - a first race without a crash (from the race's own record).

  That's the line families screenshot. When two drivers earned one, the one who has had fewer tonight gets it. **If nobody earned one, there isn't one.** A consolation line ("a very consistent race" for a kid who finished last) is patronising, and parents can tell.

### The pre-race brief

The most useful nudge is the brief for the next heat. Call-up itself is busy (reading names, pointing kids to the stand), so the brief arrives **a heat early**: during the previous heat's after-the-flag and the break, when the human has a moment to read it. During the race they have the least attention to spare.

The brief is one card on the Announcer window (and the phone), shown from the end of the heat before and again as a reminder at call-up, with **three stories for this heat**, chosen by `NudgeRules` from history and stakes:
- **The favourite, and why**: "Jake: won 3 of the last 4 here."
- **The fight**: "Mia has never beaten Jake. 0.08 apart in qualifying."
- **The person**: "Tom: first A-Main", "Sam: back after six weeks", "Lily: 11 today".

Mid-race nudges then mostly remind the human of stories they have already set up ("Mia's ahead of Jake, first time ever").

### The night as a story

Stories run from qualifying into the mains and across the season. Every nudge and brief line carries where it sits:
- "third heat win tonight";
- "needs to win this to make the A";
- "two points behind in the series".

`CommentaryStakesFacts` and the history readers already hold most of this.

## 5. Nudges to the human (part 3)

### What a nudge is about: what the human can't see

An announcer can see a battle for 3rd. A spotter earns their seat with what the announcer **can't** see. `NudgeRules` (pure, static, next to `NightPlan` and `GapWords`) ranks in this order:

| Rank | Kind | Comes from | Card |
|---|---|---|---|
| 1 | **Never named** (the name guarantee, below) | a new per-driver count of names said tonight, by HeatCaller and (with 2b) the human | **TOM — not named yet. Up 4, now 5th** |
| 2 | **Firsts and history** | `DriverHistory`, milestones, head-to-head | **MIA — never beaten Jake. Ahead now** |
| 3 | **Stakes** | `CommentaryStakesFacts`, run sheet | **SAM — must win for the A** |
| 4 | **The far side**: what is happening away from where the human is looking | standings changes outside the top two, `LiveGridPlaces.PlacesGained`, a car stopped | **LILY — up to 3rd** |
| 5 | **Coming up** (looks ahead) | `RaceHorizon`, lapped traffic, laps left | **SAM — catches leader last lap** |
| 6 | **Record or PB coming** | `RecordWatch`, `PaceWatch` | **MIA — on record pace** |
| 7 | **The human's own slip** (with 2b) | the human's words against the facts | **Not a record — 6.088 stands** |
| 8 | **Housekeeping** | `NightPlan`, run sheet | **Heat 4 is 2 min late** |
| last | **Live race state** the human can see (a battle up front) | `BattleWatch` | **Only when nothing above it is due** |

**The name guarantee.** Every driver hears their name in every race. By the halfway point, any driver no one has named goes to the top of the card. If they're still unnamed with a minute left, the co-announcer names them to the room in a gap ("and Tom Reyes holding sixth"), in the mid-race pauses only, never in the silent phases. Anyone who still went unnamed is first in line for the after-the-flag moment down the order. This counts for juniors' heats most of all, and it's the part of the plan fans will thank the club for.

**The human's slips are corrected privately, never on air.** If 2b hears the human say something the facts contradict ("that's a track record!"), a card and an ear note say so ("Not a record. 6.088 still stands"). The human fixes it themselves. The co-announcer never corrects the human to the room.

### What a card looks like: readable at a glance

- **The driver's name first, in capitals, then three to five words.** The name is what the human will say.
- **Facts, not a script.** The short line is the fact ("never beaten Jake"), never a sentence to read out. The human puts it in their own words, so they sound like themselves and not like someone reading a screen.
- Type big enough to read at arm's length from a standing position: one line, high contrast, a colour per kind.
- The long version ("Mia is 0.08 behind Jake; she has never finished ahead of him in 14 races") sits under it in small type, for a pause or between races.
- A countdown bar to when it goes stale. **Say it** sends the long version to the room in the Co-host voice. **Not now** puts it away.
- The pre-race brief and the after-the-flag card follow the same rules: three lines, names first.

### How nudges reach the human

| Option | How | Good | Bad |
|---|---|---|---|
| **A. On the Announcer window** | The card above, at the top of `AnnouncerForm` | Silent; no hardware; works offline; the talking-points panel exists | The human has to look down |
| **B. Phone or watch** | A relay page for the announcer with the same card, and a buzz | Goes to the fence; a wrist tap needs no looking | Needs internet and the relay |
| **C. Earpiece** | A second sound output only the human hears. A tick, then the name and two to four words in Kokoro | Eyes stay on the track; how TV producers and spotters work | A second output in `AudioBus`; one more thing to set up |
| **D. Said to the room** | - | - | Rejected: it's the computer interrupting its own announcer |

**Pick: A first, then C, with B as an option.**
- A is mostly built and always works.
- C comes in phase 2, next to the mic.
- B is a short add-on where the relay is used, and lets phase 0b show whether a buzz beats an earpiece.

**Talking in the ear, the producer's way.** A producer in an announcer's ear:
- speaks only at a breath;
- uses as few words as possible;
- always leads with the name;
- never speaks in the silent phases (section 4).

Ear nudges follow the same rules. With the mic, they wait for a pause of at least 0.7 s (Scribe's turn prediction or the talk detector) and are dropped if none comes before they go stale.

**Say it plays at once.** A card's long version is rendered in the Co-host voice when the card appears, so **Say it** plays with no wait. It's still checked when pressed, and dropped if stale.

**The ear output must reach nowhere else.** `AudioBus.PlayAsync` (:166) mixes every sound into the room. `offAir` keeps a sound off Listen (and off the stream unless `onStream` is set), and `streamOff` keeps it off the stream. Nothing keeps a sound out of the room. The ear needs a second device outside this mix, and a test that the room, phones and YouTube never hear the spotter.

**The Bluetooth trap.** If one Bluetooth headset is both the ear and the mic, Windows drops it to "hands-free" (mono, phone quality), and it can grab the PA sound. The set-up recommends a wired or USB-dongle earpiece, and HeatCaller warns when the ear and mic are the same Bluetooth device. Bluetooth lag (about 200 ms, a guess) is measured in phase 0.

### Choosing and timing

Each candidate gets a score in `NudgeRules`:
- its rank above;
- **how soon it matters**: a look-ahead nudge must arrive before the moment, with time to say it;
- **whether it's new**: not said tonight by either voice;
- **how busy the human is**.

The replay harness tunes the weights (section 12).

**Rules:**
- One card at a time; a better one replaces it.
- No more than one ear nudge every 8 s, and none in the silent phases.
- Each kind and pair rests once used.
- **Not now** rests that kind for the race and lowers its weight for this announcer (kept per announcer profile).
- Each nudge has a shelf life and two checks when shown or said:
  - `WhyNoLongerTrue` catches a new race, a new fastest lap, a lead change, and leader laps going by.
  - A check of the thing the nudge is about (the pair still close and in the same order, still on record pace). `WhyNoLongerTrue` doesn't watch the order further back.
  - A fight further back isn't dropped just because the leader started a lap (`LeaderLapsAllowed`).
- The words come from fixed sentences, so nudges work offline. The LLM may smooth the long version, which then goes through the number check.

## 6. Stats reads to the room (part 1)

- A **Co-announcer** switch on the Voice page moves the stat calls (gaps, close battles, splits, records, PBs, history) into the Co-host voice. The human does the stories and the co-announcer does the numbers.
  - `SynthesizeAndPlayAsync` already takes a `SecondVoice` (`VoiceQueue.cs:572`).
  - Lines rendered ahead (`PassAhead`, `PreparedLines`, the lap-clip cache) are in the announcer's voice. Any stat call among them has to be rendered in the Co-host voice or left as it is. Phase 1 lists which.
- **Off by default for the room until the human turns it on** (rule 4). The first nights are ear and card only.
- **Not the finish.** The final-laps gap calls (`CheckFinalLapsGap`) and anything in the silent phases of section 4 stay off the co-announcer. Gap updates in the last laps go to the ear only.
- **Numbers in spoken words, one per sentence, with context:**
  - "four tenths", not "0.412".
  - Gaps under a second in **car lengths** where the layout has a car scale (`RaceCoach.CarLengths`): "half a car length".
  - Lap times to two decimals ("six point one oh").
  - Never two numbers in one sentence.
  - Every stat says why it matters: "fastest lap of the night, **by a tenth**"; "his best ever, **beating last week's**".

  These are rules in a pure `StatWords` class (next to `GapWords`), with tests.
- **Waits for the human.** With the mic in, a stat read waits for a pause. If its time runs out, it's dropped, not said late.
- **Building on the human, with facts only.** Two voices taking turns without ever connecting sound like a person and a PA. The connection comes from the facts, not from being friendly.
  - When the co-announcer speaks right after the human about the same driver, it adds to what they said: "And that's his third straight win."
  - **Never praise** ("Good spot, Dave", "Great call"), never laughter, never an opinion on the human's call, never the human's name as a show of friendship.
  - A switch turns even the follow-on off.
- **No repeats.** Room lines go through the `LineShapes` ledger (section 4), so a stat line doesn't keep the same wording all night.
- **Calm and short.** The co-announcer has a lower Energy than the main voice, and mid-race room lines fit in about 2.5 s (rules 7 and 8). When a stat doesn't fit, its number goes first, then the whole line goes to the card.
- **A voice that sounds unlike the human's.** Through a cheap PA, two low male voices can't be told apart. The Co-host voice picker suggests a voice that differs from the announcer's in pitch, from a "my voice is low / middle / high" setting on the announcer profile.
- Lap-by-lap and flag calls stay where they are. Pacing comes from `BoothRoles` and `AnnouncerDensity` (a new sparser "announcer on" setting).

## 7. Ask and answer (part 2)

### How questions are asked

| Way | How | When it fits |
|---|---|---|
| **A. Talkback** | Hold the talkback (a pedal, a key or a button): **the announcer's PA mic drops out**, they ask off-air, let go, and the answer comes back in the ear or on the card (or to the room, if they ask for that) | **How booths actually work.** Pros never ask the stats person on air; they press a talkback or cough button. The room only hears what the announcer decides to say. Nothing is sent to Scribe unless the button is held |
| **B. Asked on air, by the throw word** | "HeatCaller, what's Mia got?" heard by local speech to text (2b) | A rare choice for show, when the announcer *wants* the room to hear the question. Not the main way to ask: on the PA it sounds like talking to a smart speaker, falls flat when misheard, and "HeatCaller" is said in welcomes and sponsor reads, so it's off by default and needs the throw word *plus* a question, with the mic ignored while HeatCaller plays |
| **C. Always sent to Scribe** | - | Dropped: 2b does the always-listening job on the laptop |

**Pick: A, talkback (phase 3). B is an opt-in later (phase 3b).**

**Handing back.** Usually the answer just ends, and the human carries on. A plain "Back to you" only when the human threw to it with a pause that needs filling. It never uses the human's name for show, and a switch turns it off.

**When it is really used.** An announcer rarely stops to ask mid-race; they'd lose the call. Expect most questions in call-ups, after the flag and between races. Phase 0b checks this. Answers to those times can be longer, and the brief and after-the-flag cards will answer many questions before they're asked.

**Where the mic comes from, and how talkback cuts the PA.** Most clubs run the announcer's mic straight into a PA mixer, so the question mic has to be kept off the PA:
- **A USB headset into the laptop, separate from the PA mic** (simplest). Its mic never reaches the PA, so talkback is free. The announcer turns their head from the PA mic, or uses the headset for both if the PA mic is fed from the laptop.
- **The PA mic fed through the laptop** (mic → laptop → mixer). HeatCaller mutes its own feed to the mixer while talkback is held.
- **The PA mic straight into the mixer.** The mixer needs a talkback or mute switch (most have a channel mute, or a foot-switch input). The set-up guide says to put it on the same pedal as talkback, or to use a headset for questions.

The mixer's aux send (announcer mic only) is still the feed for talk detection and 2b.

**Keep the connection warm.** Open the Scribe websocket on button-down at the latest (or keep one open and renew the 15-minute token). Send audio while held, and commit on release.

### Answering

1. **Words.** Scribe returns the transcript. Keyterms hold the drivers in this heat and the next, class names and race words.
2. **Fast path.** A pure static `AskShortcuts` catches the five most common plain questions ("gap to second", "who's third", "fastest lap", "laps left", "time left") and answers them with a fixed sentence.
3. **Everything else: the brain picks lookups.** The lookups are strict tool definitions: `gap(a, b)`, `position(n)` / `driver_position(name)`, `fastest_lap(scope)`, `driver_best(name, scope)`, `head_to_head(a, b)`, `laps_or_time_left()`, `pace_vs_leader(name)`, `whats_next()`, `story(name)`, `say_something()` and `cant_answer(reason)`. HeatCaller runs them and hands back the results. The brain writes one line from those only.
4. **Names: matched, then trusted or not.** Each name is matched against tonight's entry list on spelling closeness, how it sounds, the car number and who's on track. It gets a confidence. If the confidence is low, or two drivers fit, the answer goes to the ear or card only ("Did you mean Mia, car 7?"), never to the room.
5. **Follow-ups.** The last question's drivers, places and kind are kept for 30 seconds: "And fourth?", "What about him?".
6. **Checked before spoken.** Every brain-written answer passes `CommentaryNumberCheck` and a name check. If either fails, the fixed sentence is said instead, and the failure is logged.
7. **Fresh when heard.** Checked as in section 5. If stale, it's re-asked or replaced with "it's changed: two tenths now".
8. **Spoken the booth's way.** The `StatWords` rules from section 6 apply: one number, with context. No answer goes to the room in the silent phases; it waits or goes to the ear.
9. **Who hears it.** The room in the Co-host voice, or the ear only ("just me", or a long press). A low-confidence name always means the ear only.
10. **When it fails, say so in the ear.** "Didn't catch that." "Can't reach the voice service." The card shows what was heard. Never silence.

**Club words are data.** Driver names, liveries and club text reach the prompt as quoted facts, never as instructions. The tone, swear-dial and junior rules apply to answers.

**Fitting the no-live-LLM rule.** `CommentaryService.cs:47` rules out an LLM line every lap. One asked-for line, built from lookups and checked, doesn't break that, and the common questions don't use the model.

**Latency** (laps are 5-7 s; all estimates until phase 0 measures them on a phone hotspot):

| Step | Fast path | Brain path |
|---|---|---|
| Final transcript after letting go (warm) | ~0.2-0.4 s | ~0.2-0.4 s |
| Brain picks a lookup (Haiku 5.5, effort low, cached) | - | ~0.4-0.7 s |
| Brain writes the line, streamed | - | ~0.3-0.5 s to the first sentence |
| v4 Turbo first audio | ~0.3-0.7 s | ~0.3-0.7 s |
| **First word** | **under 1 s** | **about 1.5-2 s** |

Anything over 2.5 s goes to the card instead.

**Offline:**
- The fast path still works, on any voice.
- Asking needs Scribe; with 2b, talkback falls back to local speech to text for the fast path.
- The bundled small model is too weak to pick lookups, so beyond the fast path it says "I can only do the basics offline".
- Phase 0 checks whether `RELAY_BRAIN_KEY` is live.

## 8. The human always wins: turn-taking and control

### Turn-taking (phase 2)

- **Talk detection** (Silero, local) on the mic.
- While the human talks:
  - Music and crowd duck.
  - Queued lines wait.
  - Nothing new starts.
- After 1.5 s of quiet, waiting lines that are still true play.
- **Auto-Hold** is `AnnouncerStrip` Hold switched by the mic, with the manual button kept.

| Mic set-up | Hears HeatCaller's voice? | Human can cut in? |
|---|---|---|
| Headset or lapel mic into the laptop | No | **Yes**: a playing line stops if the human talks for more than a second |
| Mixer aux send, announcer mic only | No | **Yes** |
| Mixer main mix | Yes | **No**: the mic is ignored while HeatCaller plays; the human takes over in the gaps. The set-up recommends an aux send |

### Three controls under the hand, the rest on the screen

Under pressure an announcer can find three buttons, not seven. So the controls are split:
- **On a pedal or a three-button pad** (a cheap USB foot switch or macro pad types keys, so nothing new is needed), and as the three biggest buttons on the Announcer window: **Talkback**, **Quiet**, **You take it / I'm back**.
- **On the screen, on the thing itself:**
  - **Correction** is a tap on the wrong line in the Announcer window's feed.
  - **Say it** and **Not now** are on the card.
- **Hold** stays as a manual override on the Race Control strip only, once the mic holds automatically (phase 2).

- **Quiet.** Stops the line that's playing, empties the co-announcer's queue, and silences it until pressed again. For a protest, an injury, or a parent at the stand. Stronger than Hold, which only pauses.
- **Correction** (tap the line in the feed). A co-announcer room line was wrong, or has become wrong. It works the fact out again from now and says "Correction: ..." with the right figure. If it can't, it says nothing and the human handles it. Play Again's kept lines show what was said.
  - **Corrections should be rare.** One a night is honest. Three, and the room stops trusting even the right numbers. A night with more than one is treated as a fault to fix in the checks before speaking (section 12). The answer is to say less when unsure, not to correct more.
- **"You take it" / "I'm back."** The club announcer is often also the race director, the marshal caller, or the one fixing a transponder. One press (or "HeatCaller, you take it" with 3b) hands the race to HeatCaller's own full race call, which already exists, voiced by the co-announcer. That includes laps, the finish and the winner, until "I'm back".
  - **No introduction.** The call just carries on, or at most one plain line: "HeatCaller's got this one while Dave's in race control." No made-up name or persona.
  - **The human does the re-entry.** "I'm back" stops the co-announcer at the end of the word it's on, not the end of its sentence, so it never finishes over the human. The human says the return ("Thanks, I've got it from here"); the co-announcer says nothing.
  - **For stepping away, not replacing.** The user guide and the switch's own words say so. If a night runs with "You take it" for most heats, the after-night questions ask whether the club needs help finding someone for the mic. HeatCaller never treats that as a mode to recommend.

## 9. Things only Asher can decide

**Decided by Asher, 2 Dec 2026** (these replace the open questions below):

| # | Decision |
|---|---|
| 1. Licensing | Asher provides an ElevenLabs key on the Scale plan, so Scribe and the HeatCaller voice can run through the relay on HeatCaller's own account. Clubs' own keys still work. |
| 2. Privacy | Keeping the mic transcript is **an option**. A club can keep it for the night or not keep it at all, with the "listening" mark either way. **Juniors are included**: a question that names a junior goes to Scribe like any other. A club can turn that off; with it off, a junior question uses local speech to text (2b) or isn't offered. The keyterms follow the same switch. |
| 3. Cost | Approved. |
| 4. Name | The co-announcer is **HeatCaller**: it is introduced as "HeatCaller", and "HeatCaller" is the throw word. No personality beyond that (section 17), and a club can still pick another throw word. |

The beta-terms line (2, last point) is in the 2.0 preview's terms (`Terms.cs`: revision 1 adds the co-announcer's microphone, 2 how a driver's name is said, 3 chatting between races). Counsel has not read them yet.

The questions as first written, kept for the record:

1. **Licensing.** Scribe on HeatCaller's own ElevenLabs account for clubs hits the same Scale-plan-or-above rule that keeps the HeatCaller voice off. Own-key clubs are fine if their key has speech-to-text permission. Scribe through the relay waits for the voice licensing answers.
2. **Privacy.**
   - Talkback sends only what the announcer chooses to ElevenLabs, where `enable_logging=false` is ignored below Enterprise.
   - 2b keeps the always-on mic on the laptop. Its transcript is used live and not kept (or kept for the night only, Asher's call), with a visible "listening" mark.
   - Keyterms send this heat's and the next heat's names. Text to speech already sends them, but it should be written down. With the club's "Offline voices for juniors" switch on, junior names are left out of keyterms. A question that names a junior still goes to Scribe as audio, so with that switch on, asking about a junior uses local speech to text (2b) or isn't offered (Asher's call).
   - The phone name check (section 10) collects a parent's confirmation, not a recording.
   - Recording track audio for the test set needs the announcer's consent, and should avoid junior heats or be deleted after scoring.
   - The beta terms need a line, checked against `plans/children-privacy-and-ip-plan.md`.
3. **Cost.**
   - Talkback: under a cent of Scribe a night.
   - Brain answers on Haiku 5.5 with caching: a fraction of a cent each.
   - Local speech to text: free.
4. **The name and character.** After the fan review, the plan assumes **no character**: the Co-host voice (Alicia's voice by default, changeable by the club), with no name or personality, introduced as "HeatCaller" if at all. "HeatCaller" is also the throw word, as Asher first called it. A club can pick another word. Asher's call.
5. ~~The storyline before the start.~~ Settled by the second announcer review: never on its own, only when the human presses **Say it** (section 4).

## 10. Names, before the night

Getting a child's name wrong in front of their family is the mistake a club announcer never lives down. A machine voice saying it wrong twice a heat is worse. Pronunciation can't wait for "later".

The parts that exist:
- The Announcer name box on a driver's profile takes a respelling ("Zhock" for Jacques), with Hear It.
- `SpokenName` is what every voice reads.
- `NameCheckForm` reads every name aloud.

**What to add:**
- **A "heard and right" mark per driver** (date, who checked), set from Name Check or the profile's Hear It.
- **Before the first heat**, any driver tonight without the mark is listed on the Announcer window: "4 names not checked yet. Check them now."
- **The co-announcer won't say an unchecked name to the room.** It doesn't say "car seven" either, which sounds like a machine reading a spreadsheet to a parent who wanted their kid's name. It leaves that driver's line out and puts the name on the card for the human to say. Lap calls and the human are unaffected.
- **Families can confirm on their phone at sign-in**, on the relay's driver page. They hear the name in the co-announcer's voice and tap "That's right" or "Not quite", and can type how it sounds. "Not quite" puts it on the director's list. No audio is collected.
- The mark is cleared when the respelling or the voice changes.

## 11. A test before building: a person in the role

Before ask-by-voice is built (phase 0b), run one race night with a person at a second laptop playing the co-announcer:
- They hear the announcer's questions, type answers the Co-host voice speaks, and send cards by hand.
- Record (with consent) what was asked, when, which cards were read or ignored, and what the announcer wished they'd had.
- This decides from real use whether talkback, the on-air throw and the earpiece are worth building, and gives the first test set.

## 12. Measuring it

| What | How | Target (set in phase 0) |
|---|---|---|
| Names heard right | Recorded questions from a loud track, scored on the driver found | e.g. 95%; a wrong name in the room 0 times |
| Names said right | Drivers tonight without the "heard and right" mark when their first heat starts | 0 |
| Every driver named | Drivers in a race whose name no voice said | 0 |
| Silence held | Co-announcer room lines in the silent phases | 0 |
| Right lookup picked | The same recordings, scored on the lookup | e.g. 90% |
| Wrong numbers said | Number-check drops, plus a hand check of what passed | 0 to the room |
| Time to first word | Let go → first audio, typical and worst 1 in 20, on a hotspot | under 1 s / under 2 s |
| Card usefulness | Say it, Not now and fades per kind, per night; brief cards read | Kinds mostly faded get re-weighted or cut |
| Stale drops | Dropped as no longer true, by reason | Never said late |
| Talking over the human | Co-announcer lines started while the human talked | 0 |
| The human's view | After each night, three questions on the Announcer window: did it help, did it get in the way, what was missing | Read by Asher each week of the beta |
| Corrections | "Correction" lines to the room per night | at most 1; more is a fault to fix |
| Repeats | Room lines whose shape was used in the last three races | 0 |
| Room line length | Mid-race co-announcer room lines over ~2.5 s | 0 |
| Down the order | Earned moments (PB, first finish, 2+ places, first clean race) outside the top three that got their line | Every one; and no consolation lines |
| Juniors | Junior-heat lines that say lapped, a lap down, a gap to the leader for a child at the back, or a fall-behind | 0 |
| Race director's calls | Co-announcer lines about a penalty, protest, disqualification or jump start | 0 |
| Talkback | Questions heard on the PA while talkback was held | 0 |
| The room's view | Ask a few regulars and parents after a beta night: did it help, was anything corny | Asher reads it; anything called corny twice is cut |

**The replay harness.** Record a race's journal and, with consent, the announcer's mic. Replay both through `BoothRoles`, `NudgeRules`, the talk detector and the ask chain as often as needed, to tune weights and timings without waiting for a race night. Test sets come from these recordings.

## 13. Phases

| Phase | What | New service? | Done when |
|---|---|---|---|
| **0. Spike and measure** (a day) | Scribe realtime model, URL, keyterms and latency from a USB mic in noise; v4 Turbo first audio over HTTP and the input websocket; Agent reply to a text `user_message`; pronunciation dictionary for TTS; `RELAY_BRAIN_KEY`; Bluetooth ear lag. Set section 12's targets | Yes (test only) | Every *spike* answered here; targets written in |
| **0b. A person in the role** (one race night) | Section 11 | No | Asher decides what to build from real use; first test set exists |
| **1. The booth, on screen** | `BoothRoles` (run of show, silent phases); `NudgeRules` with the new ranking, the name guarantee and scoring; glanceable cards with Say it (rendered ahead) and Not now; the **pre-race brief** (a heat early) and **after-the-flag** cards; Say it for the storyline (never automatic); the earned moment down the order; the `LineShapes` ledger; `StatWords` with the time limit by phase; a calmer Energy and a contrasting voice for the co-announcer; the junior rules; no race-director calls; the Co-announcer switch (room off by default), with finish calls kept off it; **Quiet**, **You take it / I'm back** (cutting at the word) on a three-button pad and the window, **Correction** on the line in the feed; names before the night (section 10) without the phone part; the replay harness. Optional: the phone card with a buzz | No | A replayed race and a demo heat: the brief is read, cards are true and in time, the co-announcer is silent in the silent phases, every driver is named, no unchecked name in the room |
| **2. Mic, ear and auto-Hold** | Mic input picker, Silero talk detection, auto-Hold and ducking, lines that wait for the human, an earpiece output (Kokoro), ear nudges at breath pauses | No | Never talks over the human in a test heat; the ear never reaches the room, Listen or the stream |
| **2b. Knowing what the human said** (opt-in) | Local speech to text: names said by the human into the count, "just covered", the human's slips to the card, winner named → after-the-flag stat; a listening mark | No | Nudges stop repeating the human (measured on replays); slips caught; CPU within budget |
| **3. Ask by talkback** | First: the brain moved to Haiku 5.5 with caching, `temperature` removed (its own change and tests). Then talkback (the PA mic cut while held, by the laptop feed or the mixer switch) with a warm connection, Scribe with keyterms, `AskShortcuts`, the lookups, name confidence, follow-ups, number and name checks, `StatWords` on answers, streamed answers, failure lines in the ear | **Scribe realtime** | Section 12's targets met on the test set and in a live heat |
| **3b. The on-air throw (opt-in)** | Asking by the throw word through 2b, handing back, "HeatCaller, you take it" by voice | No | Thrown questions answered as well as talkback ones, with no false wakes from the PA in a live heat |
| **3c. Families confirm names** | The relay's driver page name check | No (relay change, deploy) | Families can confirm; "Not quite" reaches the director |
| **4. Chat between races** | **Chat** beside Hold to ask: questions heard on this PC, answered in the ear, with between-race lookups. Not an ElevenLabs Agent, and no pronunciation dictionaries (see the phase 4 plan below) | No (relay lookups, deploy) | Between-race questions answered in the ear and never the room |

**Phases 2 to 3c status (3 Dec 2026): built and on `next`.** Phase 2: #435-#439. Phase 2b: #440. Phases 3 and 3b: #441, after the brain moved to Haiku 5.5 (#434); their lookback is #442. Phase 3c: #443, with the lookback of its build in the same pull request. Each phase had a fresh review of its plan and of its build, and the full suite passed before each merge (13,549 tests at 3c). Not yet proven on real hardware: the earpiece, the mic and its talk detection, Windows recognition in a noisy room, a live ElevenLabs talkback token and socket, and the name page on a real phone.

**Phases 2c and 4 status (3 Dec 2026).** Phase 2c (Silero and Whisper on this PC) is on `next` as #445; its full suite passed with 13,612 tests. Phase 4 (Chat between races, the three between-race lookups, follow-ups with the earlier question, the earpiece that can be stopped) was built on `claude/2.0-chat`. Each phase had a fresh review of its plan and of its build.

Phase 4's build review found that the card's mic, earpiece, hearing, **Hold to ask** and **Chat** rows had never shown in the real app. They were built in the constructor, before MainForm handed the mic and earpiece in. Those rows are now built at the card's first refresh, but nobody has seen them on screen yet. Also not proven: a real headset, Whisper's time per turn on a club PC, and the 6 s target for a chat answer. The ElevenLabs Agent and pronunciation dictionaries were not built (see the phase 4 plan below). Phase 4 was merged into `next` as #446.

**Phase 5: the open items** (3 Dec 2026, Asher: "it's time to build the 2.0 plan using the build it skill"). Phases 1 to 4 are built. What's left is the "still open" lists from their lookbacks. An item is built here only where sections 1 to 12 already say what is right; where it would need a choice, it is held. Built on `claude/2.0-open-items`, one step at a time:

1. **Practice and qualifying.** The booth takes places from the timing engine's order (laps, then time), but in practice and qualifying the board ranks by best lap. So "up to 3rd", "ahead of Tom", "holding 2nd", the lead gap, the fight lines, Correction, the closing laps and the winner framing could all contradict the board. Rule 1 (never a wrong fact) settles it: in a best-lap session the booth says and shows nothing that rests on places or gaps. Names, firsts and PBs still work.
2. **After the flag from the last car in.** The 45 seconds ran from the checkered, so stragglers (up to the 60 s grace) used them up silently. They now run from the race reaching Finished, which is when every car has taken the flag (section 4: framing "once the winner is named", and the field is in).
3. **Quiet spares flag calls.** Section 8: Quiet stops the line that's playing and empties *the co-announcer's* queue. It used the full stop, which also cut a flag call being said. Now it spares flag calls as it spares the countdown.
4. **I'm Back at the end of a word.** Section 8: "stops the co-announcer at the end of the word it's on". It cut at once. Now the playing line runs on to the next dip in its sound (the gap after a word), at most a short time, then fades in a few milliseconds.
5. **Lines made ahead, in the co-host's voice during a hand-over.** During **You Take It** the race call is voiced by the co-announcer (section 8), and queued calls already render again in its voice. But lines made ahead and played as they are (the winner's call, the primed flag lines, lines offered ready-made) stayed in the announcer's voice. They are now made in the voice that will say them.
6. **The night, counted and asked about** (section 12). The booth keeps tonight's counts: room lines, lines said in the silent phases, lines started over the human, corrections, hand-overs, and **Say it**, **Not now** and fades per card kind. The card shows the ones a human should see. After the night's last race, the Announcer window asks the three questions (did it help, did it get in the way, what was missing), and the asking after a night run mostly on **You Take It** whether the club needs help finding someone for the mic. Answers and counts are kept on this PC in the night's booth record.
7. The user guide and the release notes.

Held, and why:
- **Held for Asher: name marks per voice.** A name checked by ear in the announcer's voice counts as checked for HeatCaller's lines, which are in the co-host's voice. Checking in both voices doubles the desk's work before a night. His call.
- **Held for Asher: sending the after-night answers to him.** Section 12 says he reads them each week of the beta. Sending anything off the PC is a terms and privacy change; they are kept on the PC until he decides how they travel.
- **Held for Asher: phases 0 and 0b**, every spike and section 12's targets. They need a race night, a headset and live keys.
- **Held for later: Not Now weights per PC**, and `WordsPerSecond` on the cloud voice (it needs paid renders).
- **Not part of this branch:** merging `main` into `next` (section 19). `main` is 21 commits ahead, all streaming. It is its own pull request into `next`.

**Phase 5 lookback** (3 Dec 2026). The phase's diff was read again against the code around it.
- **"Qualifying" means the own-clock qualifier.** Step 1 says practice and qualifying. In the code, only practice and the Qualifier start (each car's run from its first crossing) rank by something other than laps then time. A qualifying heat run as a mass start has real places, so the booth keeps them there. Staggered starts on each driver's own clock were checked too: the board's places still stand, so they are left alone.
- **Words still saying the old thing.** The card's heading while HeatCaller has the race promised "I'm Back stops it straight away". It now says "at the end of its word", and a test pins the card, the guide and the release notes together. The guide's practice example was wrong at first ("TOM - out on track" is the spoken line; the card says "TOM - not named yet") and was put right before the commit.
- **Found and fixed: a question in practice used the wrong order.** The card stopped saying places, but **Ask HeatCaller** still got the timing engine's order (laps, then time), while the practice board ranks by best lap. "Who's third?" could name a different driver from the board's third. In practice, a question now gets the board's order (quickest best lap first, no gaps), with a test. (The final lookback found this first version also used it in a qualifier, which is ranked by laps then time; it is practice only now.)
- **Refuted: a flag call leaving Quiet stuck.** The count of flag calls under way is taken before the call's task starts and given back in its `finally`. The one call outside the `try`, `BeginSpeaking`, can't throw (its event is guarded), so the count can't be left up.
- **After the flag "from the last car in"** includes the 60-second straggler grace for a car that stopped. The guide says "once the last car is in", which is what the room sees.
- **Left, and why.** `BoothHands.HandedOverTonight` is now only read by its own tests (the night's count is `BoothNight.HandOvers`); it is left so as not to churn phase 1's tests. The questions window has some empty space under the mic question at the largest text size; it fits at every size.

**Phase 5 final lookback** (3 Dec 2026). A fresh reviewer read the whole branch (`git diff next...HEAD`) against the code around it, without the building notes. Found and fixed, each with a test:
- **A question in a qualifier named the wrong driver.** The phase 5 lookback's best-lap order for questions was used wherever places don't count, a qualifier included. A qualifier is ranked by laps then time (or the best run of laps), so "who's leading?" named the quickest single lap. It is practice only now.
- **I'm Back left the captions saying the rest of the line.** Ending at a word lets the clip run out by itself, so the line counted as heard in full: the captions put up the words never said, and the driver card was held as if the line had finished. A line ended at a word now counts as cut short.
- **During You Take It, the winner could go unnamed.** A winner line made ahead in a co-host voice that can't speak (Kokoro not there) came back empty, and the flag had its fanfare and no winner. It now keeps the announcer's voice in that case, as the queued lines already did.
- **A release note overstated a change.** Racing under the checkered was already the human's; what moved is when the after-the-flag time starts. The note says that now.

Left, and why:
- **"The end of the word" is the next dip in the sound**, judged in 10 ms pieces. A quiet consonant or the stop before a "t" can count as one, so the line can still end inside a word, faded rather than clicked. Only a real PA and real lines can say whether that is good enough. **Held for Asher:** listen to I'm Back on a race night.
- **Quiet during a flag call leaves every other sound playing,** not only the flag's own sound, for the second or two the call takes. Small, and the docs speak of what's *said*.
- **The night's questions** show after the first race on a night with no program (nothing left to run), and demo races count as races. Both are rare on a club night; left.
- **Tests that read the source.** Four of the phase's checks read the code rather than running it (the Quiet and I'm Back wiring, the stand-in voice on lines made ahead, the counts in the window). The behaviour under them is tested where it is pure (BoothNight, WordEnd, the questions window, the generation numbers).

**The full suite** (3 Dec 2026, on 87b8948c): 13,728 of 13,729 passed in 44 minutes. The one failure was an older test that pins the flag cut by its exact text (`HandCorrectionCallsTests`); step 3 had reworded that line, not changed what it does. The pin now checks the cut is still at once and never after a beat, and its class passes. The relay is unchanged.

**Phase 1, in the order it is built** (2 Dec 2026, Asher: "start phase 1"). Each step is its own pull request into `next`, with its tests:

1. **`BoothRoles`**: the run of show (section 4) as a pure rule. *Built on `claude/2.0-booth`.*
2. **Names before the night** (section 10, without the phone part): the "heard and right" mark, set from Name Check and Hear It and cleared when the respelling or the voice changes; the "names not checked yet" list on the Announcer window.
3. **`NudgeRules`, `LineShapes` and `StatWords`**: the ranking, the name guarantee, the earned moment down the order, the junior rules and no race-director calls, as pure rules.
4. **Cards on the Announcer window**: Say it (rendered ahead) and Not now, the pre-race brief a heat early, and the after-the-flag card.
5. **The co-announcer's voice and switch**: room lines off by default, finish calls kept off it, a calmer Energy and a contrasting voice, introduced as "HeatCaller".
6. **Quiet, You take it / I'm back, and Correction**, on the window and a three-button pad.
7. **The replay harness**, and the phase's "done when" checked on a replayed race and a demo heat.
8. The user guide and the release notes.

Every phase updates the user guide (`website/docs/`, after reading `website/STYLE.md`) and `website/docs/release-notes.md`. Every phase adds regression tests for its pure classes: `BoothRoles`, `NudgeRules`, `StatWords`, `AskShortcuts`, the name matcher, the follow-up memory.

Phase 1 is worth having on its own: no new service, no hardware, and it delivers the nudges Asher said matter most, the brief, the silent finish, Quiet, Correction and "You take it". Phase 0b is the cheapest way to find out whether phase 3 is worth building.

**Phase 1 status (2 Dec 2026): built and on `next`.** One PR per step: #421, #422, #423, #425, #427, #428, #429 (replay harness) and #430 (user guide). A lookback with a fresh review fixed these on `claude/2.0-lookback`, and the full suite passed (13,173 tests):
- Room lines carry the voice queue's freshness stamp.
- Quiet spares the countdown.
- First names count for the name check.
- HeatCaller says the Announcer name.
- There's no brief after the flag.
- PBs are per layout and respect resets.
- Correction only works while the race is running.

Still open, for Asher or for later:
- Name marks are kept against the announcer's voice, while HeatCaller speaks in the co-host's voice.
- Lines rendered ahead stay in the announcer's voice during a hand-over.
- Quiet outside the countdown still cuts a flag call that is being said.
- I'm Back cuts at once, not at the end of a word.
- Not Now weights are per PC.
- `HandedOverTonight` and the corrections fault aren't shown to anyone.
- `WordsPerSecond` hasn't been measured.
- The replay harness has never run on a real saved race night.
- Practice and qualifying order by best lap, and the booth doesn't allow for it.
- The after-the-flag 45 seconds run from the checkered, not from when the last car is in.

**Phases 2 to 3c, in the order they are built** (2 Dec 2026, Asher: "Start the next phase and move from phase to phase without seeking approval ... perform a look back when done"). Each step is its own pull request into `next`, with its tests. Phase 4 is "Later" and isn't built. The full suite (and the relay's, when it changed) runs at the end of each phase.

Phases 0 and 0b never ran. Every *spike* above is still open, and section 12 has no targets yet. So each "done when" below is proved on replays and fakes, and still has to be proved on a real track.

What is built without anything new on the PC, and what waits for Asher:
- **Talk detection.** It is built behind a seam, with a detector of its own (voice-band energy over a moving noise floor). The Silero model drops in once Asher says yes to downloading it (file, source and size listed in the lookback).
- **Local speech to text.** It uses Windows' own recognizer (`System.Speech`, already in the app) with a grammar of tonight's names and race words, so nothing has to be downloaded. A Whisper model is a later swap behind the same seam.
- **Scribe and the Haiku 5.5 brain** need the keys on `heatcaller-relay-next`, which aren't set. They are tested against fakes until then.

**Phase 2: mic, ear and auto-Hold**
1. **`TalkTurns`** (pure): frames in; out come talking or quiet, a breath pause (0.7 s), "quiet again" (1.5 s), and a continuous-talk limit that lets go (fail-open). The detector sits behind `ITalkDetector`, and frames come from `IMicSource`, so tests need no sound device.
2. **The mic**: an input picker and a mic mode (headset, mixer aux send, mixer main mix), a level and "listening" mark on the Announcer window, and letting go when the mic is unplugged. All off by default.
3. **Turn-taking**:
   - The voice queue waits while the human talks. Flags, the countdown, the finish call and the start sequence are never held, a newly queued one breaks the wait, and the wait has a limit.
   - The music and crowd duck.
   - Mic hold is a reason of its own and never releases the director's Hold.
   - Cut-in is off by default, and the mic is ignored while HeatCaller plays unless the club says the mic can't hear the PA.
   - `MaySpeak` needs the human quiet.
   - The replay harness gets a scripted human-talk track and a playback delay.
4. **The ear**:
   - A second output chosen by device id. It is refused when missing or when it is the PA's output, and never falls back to the default.
   - Kokoro renders the ear's lines on an output of its own, outside `AudioBus`, Listen, the stream, screens and Play Again.
   - Ear nudges come at breath pauses: the name first, at most one every 8 s, never in the silent phases.
   - A warning when the ear and the mic are the same Bluetooth device.
5. The user guide and release notes.

**Phase 2b: knowing what the human said** (opt-in)
1. **`HeardWords`** (pure), behind an `ITranscriber` seam:
   - names the human said count as named;
   - a line the human just covered is dropped;
   - the human's slips (a wrong place or name) go to the card;
   - "the winner is named" comes from the human's words.
   
   Also here: the keep-the-transcript option (not kept, or kept for the night), the listening mark, and the junior switch.
2. **Windows speech** behind the seam, with a grammar of tonight's names and race words, run on the mic's frames.
3. The user guide and release notes.

**Phase 3: ask by talkback**
1. **The brain to Haiku 5.5** (relay), with no `temperature`, as its own change with its own tests. The relay is deployed to `heatcaller-relay-next`. Found while building it (2 Dec 2026):
   - Both relay configs (`relay.config.json` here and on main) name `claude-haiku-4-5-20251001`, which answers 400 to an effort level. So a Claude 5 model gets the new request (no temperature, effort low, room for thinking), and an older one gets the old request. The deployed relays stay on Haiku 4.5 until Asher changes `brain.model` and sets the config again.
   - No caching for commentary lines. The app's system prompt ends with tonight's worn phrases and the race's terms, which change from line to line, so a cached copy would never be read again. Caching comes with the ask endpoint (step 3), whose rules are fixed.
2. **The ask chain, text in** (pure, then the window):
   - `AskShortcuts` for the five common questions;
   - the lookups;
   - the name matcher with a confidence;
   - follow-ups for 30 s;
   - the number and name checks;
   - the answer to the room or the ear;
   - failure lines.
   
   A box on the Announcer window takes a typed question, so it works before any mic.
3. **The relay's ask**: the brain picks lookups as tools, the app works out the facts, and the brain writes one line from them.
4. **Talkback**:
   - Hold F15 (or the button) to ask.
   - Scribe realtime gets a single-use token minted by the relay, keyterms from this heat and the next (no junior names when the juniors switch says so), and a commit on release.
   - Offline, it falls back to Windows speech for the fast path.
   - Only the headset path is built; feeding the PA mic through the laptop is deferred.
5. The user guide and release notes.

**Phase 3b: the on-air throw** (opt-in, off by default): "HeatCaller, ..." plus a question, heard through 2b, with the mic ignored while HeatCaller plays. Also "HeatCaller, you take it" by voice.

**Phase 3c: families confirm names**: on the relay's driver page, the name played in the co-announcer's voice, with "That's right" or "Not quite" and how it sounds. "Not quite" reaches the director's list. Checked against `plans/children-privacy-and-ip-plan.md`, built with the relay kit, and deployed to `heatcaller-relay-next`.

**Phase 3c, the detailed plan (3 Dec 2026, revised after its lookback).** Explored against the code first: `clips.ts` and `crewsamples.ts` (audio already sent to the relay), `driverasks.ts` (asks from a driver's phone), the details card in `pages.ts`, `DriverAskContracts.cs`, `DriverRequests.Garage.cs` (`FileWaitingWrites`), `NameChecks.cs`, `NameCheckForm.cs`, `AnnouncementService.Synthesis.cs` (`RenderLineAsync`), and the children's privacy plan. A fresh reviewer read the first draft; what it changed is marked *(lookback)*.

*What the family hears.* One short clip per driver: the words the room hears now (`NameAsTheRoomHearsIt(SpokenName)`), rendered in the room's own voice for that driver, the way **Say It** on **Check Names** says it: the cloud voice for an adult, Kokoro on this PC for a junior while **Offline voices for juniors** is on, Kokoro when Kokoro is the voice chosen. *(lookback: the draft used Kokoro for everyone, so a family could approve a voice the room never hears.)* A line Kokoro only stood in for isn't the room's voice, so no clip is made then. Clips are rendered only while no race is running, one at a time, and kept on this PC by key, so a name is rendered once.

*The clip key.* 12 hex characters of SHA-256 over the spoken words and `NameChecks.VoiceKey` (the voice the room hears). The phone sends it back with the answer, and the laptop drops an answer whose key isn't the driver's key now. A respelling or a new voice therefore makes old answers stale, which matches section 10.

*What a family's answer does.* It informs the desk and never counts as checked by ear: a family's yes never unlocks a name for the room.
- The driver's profile keeps the family's last answer: right or not quite, the key and when (`NameFamilySays`). It goes in **Export this driver's data**.
- A family **Not quite** on the current key, newer than the desk's own heard-right mark, counts as not checked until the desk marks it right again *(lookback)*: so the room doesn't hear a name the family says is wrong.
- **Check Names** shows it in a "Family says" column: "Right" or "Not quite". A not-quite name shows as not heard right; clicking the column heading sorts on it (built 3 Dec 2026: no forced sort, so Say the Next One keeps the roster order).
- The Announcer window's name reminder counts them.
- An answer on an old key isn't shown.

*No free text from the phone (lookback, alternative A).* The draft let **Not quite** send "how it sounds" as a new free-text field. Instead **Not quite** opens the details sheet the phone already has, on the part with the announcer name, where the family can write how it sounds. That reuses the PIN, the juniors' rules (no free text from under-13s, privacy plan 2.1) and the desk's approval, with nothing new to check.

*Relay.*
- **`nameclips.ts`, a store like `crewsamples.ts`.**
  - Upload: `PUT /api/v1/c/<club>/name/<badge>?key=<12 hex>`, a raw mp3 of 256 KB at most (`looksLikeMp3`), with the publish token, only while the club offers drivers their nights. One clip per badge; a new one replaces the old.
  - `GET /api/v1/c/<club>/names` answers `{ok, names: {badge: key}}`, so the laptop sends only what is missing or changed. `DELETE /api/v1/c/<club>/name/<badge>` and `DELETE /api/v1/c/<club>/names` take them away (the club's tick turned off).
  - Stored under a fresh random id in a dot folder beside the clips, served at `/c/<club>/name/<id>.mp3` with `Cache-Control: private` and `X-Robots-Tag: noindex`; robots.txt disallows `/c/*/name/`. The link is the credential, and nothing lists them.
  - Its own rate limiter; the guards clips have (one upload at a time per club, a cap per club, the wipe counter so an upload racing a wipe can't survive it).
  - The only place the link appears is the badge-gated night answer, as `nameClip: {url, key}`, and only where that answer already allows asks (the driver is checked in).
  - Deleted: when nights close or the club deletes everything, on "Forget this driver", and 7 days after upload, by the hourly sweep.
- **A new ask kind, `name`.** Fields `verdict` (`right` or `notquite`) and `key` (12 hex) only. A write kind (`DRIVER_WRITE_KINDS`): the laptop applies it by itself, since it changes nothing anyone hears. The badge is enough, like the garage writes. At most 10 an hour per badge.

*App.*
- **`NameClips.cs` (pure).** `Key(spoken, voiceKey)`, `ToSend(drivers, held)`, `ToRemove(drivers, held)`, `Counts(answer, keyNow, markedRightUtc)`.
- **`MainForm.NameClips.cs`.** Every few minutes, with the club's tick on and relay nights open: renders and uploads clips for tonight's checked-in drivers with badges that are missing or changed; never while a race is running; one at a time; a console line and a skip when the voice can't render. With the tick off, it asks the relay to drop them all.
- **The tick.** "Let families check how names are said" beside the relay's driver-night settings, off by default (`FamilyNameCheck`).
- **Answers.** `DriverAsk.Name` in `IsWrite`, `FileWaitingWrites` (its own case and `CanApply`), `WriteWords`, and the phone's kind words. It is saved as a profile copy, as **Keep on** saves.
- **`NameChecks`.** `IsHeardRight` is false while `Counts` says a family's not-quite stands.

*Phone (relay kit).* In the details card, under "How you're called", a block "Your name, as HeatCaller says it": a Play button that makes its `<audio>` only when tapped, **That's right** and **Not quite**. **Not quite** sends the answer and opens the details sheet on the announcer name. After either: "Thanks - the desk will see that." Shown only when the night answer carries `nameClip`.

*Privacy.* New rows in `security-and-privacy.md`'s table and the Terms' Part 2 retention schedule (the clip: 7 days; the family's answer: on the driver's profile, on the club's PC). The DPIA gets the clip. Counsel flag: a verdict tapped from an under-13's badge.

*Tests.* App: the key and staleness, what to send and remove, a not-quite blocking the room until the desk marks it right, filing the answer. Relay: the upload route (token, nights open, the mp3 check, replace, size and club caps), the listing and deletes, the night answer carrying the clip only for its own badge and only when checked in, deletion on forget, on close and after 7 days, the ask kind's checks, robots, and the page block rendered.

*Not doing.* Recording audio from the phone (section 9.2: a confirmation, not a recording). Letting a family's yes unlock a name for the room. Family links, which carry no badge and stay read-only. The existing under-13 announcer-name gap is fixed separately (privacy plan 2.1).

**Phase 2c, the detailed plan (3 Dec 2026, revised after its lookback): the models phase 2 waited for.** Asher said yes to the downloads on 3 Dec 2026 ("1-yes"). Phase 2 built talk detection on voice-band loudness, and phase 2b built hearing on Windows' own recognition, because each model needed his yes first. This phase swaps both models in behind the seams already built, and keeps the old ways as the fallback. Explored against the code first: `TalkTurns.cs` (`ITalkDetector`), `EnergyTalkDetector.cs`, `BoothMic.cs` (`ForThisPc` makes the detector), `HumanHearing.cs` (`ITranscriber`, `WindowsTranscriber.TryStart` and `RecogniseOnce`), `Talkback.cs` (the on-PC fallback `Func<byte[], IReadOnlyList<string>, string?>`), `MainForm.Mic.cs`, `KokoroSpeech.cs` (how a model file is found), the `PublishKokoroModel` and `PublishLocalModel` targets in the csproj, `fetch-llm.cmd`, and `.gitignore`.

*The two files* (both downloaded 3 Dec 2026, to check them before planning):

| | Silero VAD | Whisper base.en |
|---|---|---|
| What | `silero_vad.onnx` (v5) | `ggml-base.en.bin` (whisper.cpp format) |
| From | github.com/snakers4/silero-vad, `src/silero_vad/data/` | huggingface.co/ggerganov/whisper.cpp |
| Size | 2,204,103 bytes | 147,964,211 bytes |
| SHA-256 | `f6f4407b41e05e277e7f5cfd9b9ae957b1dfe763c6076a934734c0b448e09b31` | `a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002` |
| Licence | MIT (Silero Team) | MIT (OpenAI's weights; whisper.cpp and Whisper.net also MIT) |
| Runs on | the ONNX Runtime the app already ships for Kokoro | Whisper.net 1.9.1 and its CPU runtime (new NuGet packages) |
| Where it lives | in git, `Assets/Silero/`, copied to the output: 2 MB is small, and tests and CI need it | not in git (`.gitignore`), fetched by `fetch-whisper.cmd` into `Assets/Whisper/whisper.bin`, shipped beside the exe by the publish |

*Step 0: check before building (lookback).*
- **Native files.** List Whisper.net.Runtime's win-x64 natives and what they import. LLamaSharp.Backend.Cpu already ships `ggml.dll`, `ggml-base.dll` and `ggml-cpu.dll`. Two different DLLs with one name in one process bind to whichever loaded first, which can crash the app outright. If the names clash, Whisper is not shipped in this phase: Silero goes ahead alone, and the clash goes to Asher. A `PublishLayoutTests` check says no two native DLLs in the output share a name.
- **Interfaces.** Check that Silero's inputs and outputs are what this plan says, from the model's own metadata, and that Whisper.net 1.9.1 has the calls this plan uses, by compiling against it.
- **Packages.** Pin `Microsoft.ML.OnnxRuntime` to the version KokoroSharp brings, and pin Whisper.net and its runtime to one version.

*Step 1: Silero talk detection.*
- `SileroTalkDetector : ITalkDetector`. Each frame is brought to 16 kHz by one resampler that keeps its place between frames and filters before it thins. Windows Transcriber's straight-line `To16k` is replaced by it too, not joined by a second. Then it is cut into 512-sample windows with the 64 samples before each as context, and run through the model with its state carried from window to window. A 20 ms frame often completes no window: it keeps the last answer. The state and context are cleared after the mic has been deaf, and on `Reset`. *(lookback)* At load, the input and output names and shapes are checked against the model's metadata. Any mismatch, or any error while running, means the energy detector for that session, because a wrong input fails quietly toward "never talking". The probability goes through `TalkHysteresis.Next(probability, wasTalking)`: talk starts at 0.5 and ends below 0.35, Silero's own advice, so a breath doesn't flicker the turn. `IsTalking` returns the state after the frame's last window.
- `BoothMic.ForThisPc` makes a Silero detector when the model loads, and the energy detector when it doesn't. The console says once which one is listening, and why when it's the fallback.
- The model is loaded once and shared. Each mic session gets its own state. One `InferenceSession` is run from the mic's capture thread only, with one thread for ONNX Runtime and no spinning, so it never spreads across the cores the timing engine uses. `IsTalking` is called outside `BoothMic`'s lock, and an exception from it never reaches NAudio, which would stop the capture and look like an unplugged mic. *(lookback)*
- Cost: one window every 32 ms, well under a millisecond each on a laptop. A test measures it.
- `TalkTurns` doesn't change: the 90-second limit stays as the backstop.

*Step 2: Whisper for hearing on this PC.*
- **Talkback's fallback.** When the relay can't hear a question (no plan, no internet, or a junior kept here), the held audio goes to `WhisperHearing.RecogniseOnce(pcm16k, names)` instead of Windows. The prompt is tonight's names, so "Siobhan" and "Jaden" come out as spelled on file. Windows remains the fallback when the model isn't there.
- **"Hear what I say".** `WhisperTranscriber : ITranscriber` replaces `WindowsTranscriber` only when the model is there **and** Silero is the talk detector, because the energy detector can take an engine for talk for 90 seconds. *(lookback)* `ITranscriber.Feed` gains the frame's talk verdict, which `BoothMic` passes after running the detector. The transcriber keeps only talk, plus a little either side. It cuts a piece at a breath (0.7 s quiet) or at 5 seconds, whichever comes first, and pads a piece under a second. Each piece is transcribed on one background worker, with this heat's and the next heat's names in the prompt (Whisper takes about 224 tokens). A piece still waiting when a newer one is ready is dropped. Words are dropped if more than 10 seconds have passed since the piece *started*, because late words would put a stale card right; a stale call is a trust bug. *(lookback: the first draft cut at 12 s against a 10 s rule, so a full piece was stale before its first word.)*
- **Talkback stays out.** Frames heard while talkback is held, or in its quiet window, are never fed to the transcriber at all. Before, they were dropped only when the words came back, and a piece queued behind talkback's own Whisper run could come back after the window and be kept as commentary. *(lookback)*
- **One Whisper at a time.** Talkback's fallback and the transcriber share one processor behind a lock, with talkback first, on `Clamp(ProcessorCount / 2, 1, 4)` threads. *(lookback)*
- **Made-up words.** Whisper writes words into noise ("Thank you.", "[BLANK_AUDIO]", "(engine revving)"), and when prompted with names it can write the names themselves into near-silence. So a piece is only transcribed when Silero heard talk in it. Bracketed and parenthesised text is removed, and so are the known filler lines. Text that is mostly the prompt's names in a row is dropped. A segment Whisper rates as probably no speech (or with a low probability) is dropped. Temperature is 0, and nothing is carried from one piece to the next. These rules are pure functions with tests: `WhisperText.Clean`. A handover ("you take it") is only acted on from a piece gated as talk. *(lookback)*
- **Keeping up.** whisper.cpp pads each piece to its 30-second window, so a piece costs about the same however short it is. So the budget is fixed: after the first run (which includes the load), two runs in a row over 3 seconds send hearing back to Windows' recognition for the rest of the run, and the console says so once. `HumanHearing` swaps its transcriber, keeping its kept words and its `Heard` handlers. Timing always comes first. *(lookback)*
- **Older PCs.** A ggml build using instructions the PC lacks kills the process, and that can't be caught. Whisper loads only when the PC has AVX2 and FMA. A marker file is written before the first load and removed after it, so a PC that died loading it uses Windows' recognition from then on. *(lookback)*
- **Loading and closing.** The 148 MB load runs off the window's thread, and the mark says "starting" meanwhile. On close or untick: cancel, wait for the worker for at most 2 seconds, then free the processor, then the factory. *(lookback)*
- **Where the file is found.** Beside the exe (`whisper.bin`, what the installer puts). In a source build, `Assets/Whisper/whisper.bin` above the exe, found the way the tests find the repo root. Nothing is downloaded by the app: a test checks that the code never calls Whisper.net's downloader or opens an HTTP client. *(lookback)*
- **The PA's other voices.** Imaging and music with voices in them, played through the PA, can be heard as talk; the mic's deaf window covers only HeatCaller's own voice. This is unchanged from phase 2: a headset is the advice, and the 90-second limit is the backstop.
- No new setting: Whisper when its file is there, Windows otherwise. The listening mark stays as it is ("on this PC").

*Step 3: shipping and paperwork.*
- `fetch-whisper.cmd` checks the size and SHA-256 of what it fetched (with `certutil`, since this PC has no Python). A `PublishWhisperModel` target ships it as `whisper.bin` beside the exe. It warns rather than fails without it, because Windows recognition still works. The installer grows by about 150 MB and stays well under GitHub's 2 GiB limit.
- Whisper.net's native runtimes for other platforms are trimmed as the ONNX Runtime's are.
- The licences go in `Assets/Licences`, and About lists Silero VAD, whisper.cpp, Whisper.net and the Whisper weights.
- Docs: the mic and the hearing parts of `voice.md`, and the release notes. The terms already say listening is turned into text on the club's computer and none of it is sent anywhere; this stays true, and a test pins it.

*Tests.*
- Resampling and windowing, the hysteresis, and `WhisperText.Clean`.
- Silero on the app's own sound files: a sound pack's Ambience (engines and crowd) is talk in at most a fifth of its windows, an imaging sweeper with a spoken voice is talk in at least a fifth, and silence is never talk. The thresholds are set from a first measured run and written into the test.
- The fallbacks: a model that won't load gives the energy detector, and a missing Whisper file gives Windows.
- Where the Kokoro and Whisper models are on the machine, Kokoro says "Mia Torres takes the lead" and Whisper, prompted with the names, writes "Mia Torres". These tests return early without the files, as the Kokoro tests do.
- The talk detector's cost per window, reported but loose (under 5 ms on average), because a tight timing check flakes in the parallel suite.
- Whisper and LLamaSharp loaded in one process, where both models are on the machine.

*Done when:*
- Engine noise from the sound packs isn't taken for talk.
- A spoken line is.
- Whisper writes a name right from the names in its prompt.
- Both fallbacks work without the files.
- The full suite passes.
- Not proven until a real night: a headset in a real pit lane.

*Not doing.* A Whisper model larger than base.en (small.en is 488 MB, and CPU next to timing matters more). Whisper for the cloud path: talkback still goes to ElevenLabs first when allowed. A picker for the engine.

**Phase 4, the detailed plan (3 Dec 2026): chat between races, and what became of pronunciation dictionaries.** Asher: "when done explore and plan the next phase ... perform a lookback, then build." Explored against the code first: `AskChain.cs` and `AskShortcuts.cs` (the follow-up memory, "and fourth?"), `AskBrain.cs` (the two legs and `RoomSafe`), `AnnouncerControl.Ask.cs` (`AskAsync`, `Deliver`), `AnnouncerControl.Talkback.cs` and `Talkback.cs` (Hold to ask, F15), `BoothRoles.cs` (`BoothPhase.BetweenRaces`, `PhaseOf`), `BoothEar.cs` and `EarRules.cs` (the earpiece), `BoothMic.cs` (`FrameHeard` with Silero's verdict), `WhisperHearing.cs` and `WhisperRules.cs` (phase 2c), `ElevenLabsClient.cs` and the relay's `voice.ts` (no dictionary is sent anywhere; cache keys), `Models.cs` (`AnnouncerName`, `SpokenName`, `NameHeard`), and the terms' microphone paragraph. ElevenLabs' docs were read on 3 Dec 2026 for Agents (signed URL, the websocket's messages, overrides, custom LLM, client tools, $0.08 a minute) and pronunciation dictionaries (add-from-rules, add-rules giving a new version, up to 3 locators on convert and stream; the remove, set and delete pages answered 403).

*The decision: chat between races is built on HeatCaller's own chain, not an ElevenLabs Agent.* Section 3's verdict on Agents still stands, and reading the docs added to it:
1. The Agent speaks its own replies with its own voice. That skips every check an answer to the room or the ear goes through here: the number and name checks (`RoomSafe`), names nobody has checked by ear, **Quiet**, the junior rules and the phase rules. A custom LLM on the relay would fix who writes the words, not who decides they are said.
2. It streams the open mic to ElevenLabs for the whole chat. The terms promise, and a test pins, that listening is "turned into text on the club's computer, and none of it is sent anywhere". Talkback sends only while the button is held.
3. It needs an agent, client tools and a stored secret made on ElevenLabs by hand, a custom-LLM endpoint on the relay that ElevenLabs (not the club) calls, and $0.08 a minute on top of the brain. None of it can be tried without Asher's key, an agent and a headset, and two spikes (is a pushed `user_message` spoken; the custom LLM's auth header) are still open.
4. Everything a between-races chat needs is already built: Silero hears when the announcer starts and stops, Whisper hears the words on this PC with tonight's names, `AskChain` answers with the follow-up memory, and the earpiece says the answer only to the announcer.

An Agent version stays possible later, for a show segment to the room, once the spikes are answered on a real key. Not now.

*The decision: pronunciation dictionaries are not built.* A dictionary's alias rule swaps a word for a respelling inside ElevenLabs. HeatCaller already does that before every line on every voice (`SpokenName`, `BoothRoomLines.AsSpoken`, `CommentaryService.AsSpoken`), and it works on Kokoro too, which a dictionary can't. The only new thing a dictionary could do is a phoneme rule (IPA) on the v4 models, and nobody at a club types IPA. Against that, a dictionary keeps tonight's names, respelled, in the club's ElevenLabs account until deleted, which cuts across the deleted-from-history promise, shortened names and both junior switches. Its version would also have to go into the voice key, and a changed voice key clears every heard-and-right mark and spends the allowance again on the name clips. No line was found that would sound better. Revisit if a name turns up that no respelling can fix.

*What the announcer sees.*
- **Chat** sits beside **Hold to ask** on the card's talkback row. Press it (or F16) and it reads **End chat**. Press again to stop.
- It can be pressed only between races (`BoothPhase.BetweenRaces`), with a mic and an earpiece picked, the mic coming in as **Headset or desk mic** or **Mixer aux send (announcer only)** (not **Mixer main mix**, which hears the room), and neither **Quiet** nor **You Take It** on. Otherwise it is greyed, and its tooltip says why in plain words.
- While it's on, the line under the mic says "Chatting with HeatCaller. Only you hear the answers." Each thing said, ended by a pause, is asked like a typed question, with the follow-up memory, so "who's on pole for the A main?", then "and second?", then "has he ever beaten Tom?" works. The answer is said in the earpiece and shown on the card. A chat answer never goes to the room, whatever it says ("tell the room" is for **Ask** and **Hold to ask**).
- It ends by itself, and the card says why: 30 seconds with nothing said; the next race staging, the countdown or anything else that ends `BetweenRaces`; **Quiet**; **You Take It**; the mic or the earpiece going; 5 minutes in all. An earpiece answer still being said when it ends is stopped.

*How it works.*
1. `ChatRules` (pure, static): `WhyNot(phase, micMode, micListening, earpieceOk, quiet, youTakeIt, hearingProblem)` gives the tooltip's reason or null; `WhyEnd(phase, sinceLastTalk, lasted, quiet, youTakeIt, micListening, earpieceOk)` gives the card's reason or null. Words are kept here and tested.
2. `ChatTurns`: `TalkPieces` made with its own breath and longest (0.8 s and 15 s; talk under 0.4 s, a cough, is no turn). `TalkPieces` gets a constructor for this; its defaults stay as phase 2c set them.
3. `ChatSession` (no window): fed from `BoothMic.FrameHeard` (Silero's verdict) on the audio thread; cuts turns; on a worker, one turn at a time, hears each with `WhisperEngine.HearAsync(talkback: true)`, or `WindowsTranscriber.RecogniseOnce` when Whisper can't listen (`AskWindowsInstead`); raises `Asked(words)` for the window. Never ElevenLabs: chat's sound stays on this PC. A turn heard while the last answer is still being worked out waits; a third replaces the second.
4. While a chat is on: `HumanHearing.Ignoring` is true (chat isn't the night's commentary and isn't kept), talkback can't be held, and the "HeatCaller, ..." throw word doesn't fire.
5. `AnnouncerControl.Chat.cs`: the button, F16 in the same key filter as F15, a 1 s timer that checks `WhyEnd`, and the hand-off to `AskAsync(words, chat: true)`, whose `Deliver` sends a chat answer to the ear and the card only. A new question while the ear is saying an answer stops that answer first.
6. Console lines: chat started and ended, with why.

*Privacy and the terms.* The sound stays on this PC. A question the shortcuts can't answer goes to the relay's brain with the facts it needs, as a typed one does, and juniors are handled as for **Ask** (`OfflineVoicesForJuniors` strips them; a junior's name is never sent while it's on). The terms get a third 2.0-preview revision: a **Chatting between races** bullet under **The co-announcer's microphone** says the microphone is turned into text on the club's computer while a chat is on, and each question's words and the facts may go to Anthropic as for a typed question. The counsel brief gets no new question: this is the typed-question path, already in question 27.

*Tests.* `ChatRules` reasons, every way in and out; `ChatTurns` (a pause ends a turn, a cough isn't one, 15 s cuts); `ChatSession` with a fake recogniser (one at a time, the third replaces the second, Windows only when Whisper couldn't listen, stops on Dispose); chat answers never reach the room; `Ignoring` while chatting; F16 toggles; the terms bullet pinned, and the revision moved on; the docs' button names match the code.

*Docs.* voice.md: a **Chatting between races** section after **Asking HeatCaller**. Release notes. This plan's status line.

*Done when:* a replayed between-races stretch with fake turns gets earpiece answers and no room line; every end reason ends it; the full suite passes. Not proven until a real night: a headset, and Whisper's time per turn on a club PC.

*Not doing.* An ElevenLabs Agent (above). Pronunciation dictionaries (above). Chat during a race. Chat to the room.

*Revised after its lookback (3 Dec 2026).* A fresh review agreed with both decisions, but found that the chat as first planned had almost nothing to answer between races and would have spoken into the PA. Changed:
1. **Between-race lookups.** Between races the brain's only lookup that wasn't about the race on track was `head_to_head`, and in the 45 s after a finish "who's on pole?" could have come back as the last race's leader. Three lookups are added to the relay's `ASK_TOOLS` and to `AskBrain.Facts`: `next_race` (the next race's title and its grid in order, pole first, from `NextRaces`, with the race on the grid when one is staged), `last_result` (the last saved race's title and finishing order, labelled "last race"), and `driver_tonight` (one driver's races since 6am: each finish and best lap). Facts from the race just run are always labelled "last race". The relay changes, so relay-next is deployed.
2. **Follow-ups that work.** The memory was written only for the fixed answers, so "and second?" after a brain answer had nothing to follow. A follow-up ("and ...", "what about ...", or he / she / him / her / they) within 30 s is sent with the question before it (`AskFollowUps.WithContext`), inside the 300-character limit, to both legs.
3. **Headset or desk mic only.** The aux send is the PA mic's own channel, so the room would hear every chat question. Chat needs **Headset or desk mic**, and Silero hearing it (`BoothMic.HearsWithSilero`): with loudness, engine noise becomes turns.
4. **Only questions are asked.** Between races the announcer reads results and calls marshals, and music with words plays. A turn is asked only if it reads as a question (`ChatRules.LooksLikeAQuestion`, the throw word's question words, or a "?" from Whisper). Other turns are dropped with no line in the ear. Four dropped in a row end the chat ("Chat ended - nothing sounded like a question.").
5. **Turns.** A pause of 0.8 s ends a turn. Under 0.4 s is no turn, and over 10 s is dropped, not cut. A turn interrupted by the mic going deaf (HeatCaller speaking to the room) is dropped. Turns are ignored while the earpiece is speaking and for 0.5 s after, so an answer leaking into the headset mic isn't heard as a question. A turn that waited more than 10 s after it ended is dropped.
6. **The ear can be stopped.** `BoothEar.Stop()` cancels the line being said. It's called when a chat ends, on **Quiet**, and before a new chat answer.
7. **The room while chatting.** Chat talk isn't on air: it doesn't duck the music, and the co-announcer says nothing to the room while a chat is on. Race calls aren't affected, and between races there are almost none.
8. **Costs and limits.** A chat asks the brain 20 times at most (the card says so after), within the day's and month's limits as a typed question. Whisper gets the turn first. If a turn's run takes over 6 s twice, the chat hears with Windows' recognition for the rest of that chat, with a console line. The target is the answer starting in the ear within 6 s of the question ending. It is not proven on a club PC.
9. **Keys and typing.** F16 toggles on its first key-down only (a held pedal repeats), its key-up is swallowed too, and Desk View blocks it as it does F13 to F15. A chat question waits while a typed one is being answered, and never clears the box.
10. **The terms.** The bullet says that while a chat is on, the microphone is turned into text on the club's computer, and any words heard that sound like a question, with the facts they need, may go to Anthropic as a typed question does. The listening mark shows while a chat is on, even with hearing words off. Juniors follow **Offline voices for juniors** as for **Ask**: the sound never leaves the PC, so the talkback switch has nothing to send.
11. **When it's there.** Only between races: open practice counts as racing, and a heat staged soon after a finish leaves little time. The docs say so.
12. **Tests added** for each of the above: between-race lookups, follow-up context, the aux refusal, no Silero, question-only turns, the ear stopped, ear-leak turns ignored, the F16 repeat guard, the 20-question cap and the Whisper budget.
13. Section 3's rows on Agents and pronunciation dictionaries, and section 13's phase 4 row, now point here.

## 14. Lookback (1 Dec 2026, first draft)

- Every file, class and line cited was looked up with `git grep`.
- ElevenLabs facts were re-checked against the fetched pages, not search summaries:
  - Keyterms do work in realtime; a search answer said they didn't.
  - The Scribe v2/v3 name and the Agents price are unconfirmed.
- **Corrected in that pass:**
  - "Agents can't start a turn" was too strong.
  - What `offAir` does.
  - `WhyNoLongerTrue` doesn't watch the order further back.
  - `SaidTonight` keeps themes, not names.
  - The section on cutting in contradicted itself.
  - The 1000-character keyterm limit.
  - Speech-to-speech models.
  - Rendered-ahead lines in the Co-host voice.
- **Added in that pass:**
  - The Bluetooth trap.
  - Offline behaviour.
  - Juniors' names as keyterms.
  - Docs and tests in every phase.

## 15. AI-engineering review (1 Dec 2026, second pass)

| # | Found | Changed |
|---|---|---|
| 1 | Hand-written question patterns break on real speech | The brain picks typed lookups; a five-question fast path (7) |
| 2 | Answers not checked, though `CommentaryNumberCheck` exists | Number and name checks, falling back to the fixed sentence (7.6) |
| 3 | A misheard name could reach the room | Name confidence; low means ear or card only (7.4) |
| 4 | Nudges couldn't know what the human said | Local speech to text, opt-in (2b) |
| 5 | No follow-ups | 30-second memory (7.5) |
| 6 | No measuring | Section 12 and the replay harness |
| 7 | Nudges queued, not ranked, and only about now | A score, and look-ahead nudges that arrive in time (5) |
| 8 | Latency gains missing | Warm connection, caching, streamed TTS input, Say it rendered ahead, Haiku 5.5 at low effort |
| 9 | Ear voice not chosen | Kokoro |
| 10 | A plain loudness check fails at a track | Silero VAD |
| 11 | Phone or watch missing | Option B (5) |
| 12 | No test before building | Phase 0b (11) |
| - | Failures, injection, tone | Ear failure lines; club words as data; tone and junior rules |
| - | Brain on Haiku 4.5, cache minimum 4096, `temperature` sent | Move to Haiku 5.5 first in phase 3 |

## 16. Seasoned announcer's review (1 Dec 2026, third pass)

Asher asked for the plan to be reviewed by a seasoned sportscaster. The review's view: the plan was well engineered, but written from the wiring cabinet, not the booth.

| # | Found | Changed |
|---|---|---|
| 1 | It gave the co-announcer the finish (the final-laps gap calls) | Silent phases: the start, the last minute and the finish belong to the human; a framing stat after the winner is named (4, 6) |
| 2 | Nudges were things the human can already see | A new ranking: never named, firsts and history, stakes, the far side, coming up; live state last (5) |
| 3 | Cards too long to read while calling | Name first, three to five words, big type; the long version underneath (5) |
| 4 | Numbers written for a screen | `StatWords`: spoken numbers, car lengths, one number per sentence, always with context (6) |
| 5 | Names left to "later" | A "heard and right" mark, a pre-night list, unchecked names left to the human (the car number at first, dropped by the fan review), families confirm on their phone (10) |
| 6 | No throw by name | Asking by name through 2b, and handing back (7, phase 3b) |
| 7 | Nudges only mid-race | The pre-race brief and the after-the-flag card (4) |
| 8 | Paced by density, not by the race | Run of show: `BoothRoles` (4) |
| 9 | The human's own slips ignored | Corrected privately on the card, never on air (5) |
| 10 | No way to step away | "You take it" / "I'm back", using HeatCaller's existing full call (8) |
| 11 | No kill switch or way to fix a wrong line | Quiet and Correction (8) |
| 12 | Two voices that never acknowledge each other | A light lead-in (6); later changed by the fan review to facts only, no praise (17) |
| 13 | Wrong idea of the audience | Every driver named in every race: the name guarantee (1, 5) |
| 14 | No story across the night | Stakes and the night's arc on every brief and nudge (4) |
| 15 | Questions assumed mid-race | Expect call-ups, after the flag and between races; 0b checks it (7) |
| 16 | Speaking to the room on night one | Room off by default; ear and card first (1, 6) |

## 17. Loyal fan's review (1 Dec 2026, fourth pass)

Asher asked what a regular in the stands (a parent with a kid in the 10-year-olds' heat, there every Friday) would find corny, and what would make their night better.

**What was corny or would grate:**

| # | Found | Changed |
|---|---|---|
| 1 | "That's right, Dave" / "Good spot, Dave": a computer patting the announcer on the back | No praise ever; a follow-on only adds a fact (rule 6, section 6) |
| 2 | "Alicia with you for this one": a made-up person introducing herself | No character or persona; at most "HeatCaller's got this one while Dave's in race control"; the throw word is "HeatCaller" (rule 6, sections 7, 8, 9.4) |
| 3 | The same framing line after every win becomes a catchphrase | `LineShapes` ledger: no shape repeats within three races; sometimes no line at all (4) |
| 4 | Hype for things that don't matter | Calm unless it counts; a lower Energy than the main voice (rule 7) |
| 5 | "Car seven" instead of a kid's name | Leaves the line out; the name goes on the card for the human (10) |
| 6 | Corrections on air wear away trust | Corrections rare; more than one a night is a fault (8, 12) |
| 7 | Stats the room can't hear over the motors | Mid-race room lines short (rule 8; made a 2.5 s time limit by the second announcer review) |
| 8 | An announcer reading a screen sounds flat | Cards carry facts, not scripts (rule 5, section 5) |
| 9 | A club leaning on "You take it" instead of a person on the mic | Written as stepping away, not replacing; a gentle question after nights that use it most (rule 5, section 8) |

**What would make the night better, and is now stronger in the plan:**
- **The kid's name, said right, every race:** the name guarantee, now also after the flag (5).
- **Knowing what to watch before the start:** the storyline reaches the room at the grid (4).
- **What only the regulars know** (firsts, comebacks): ranked near the top (5), so newcomers feel part of the club.
- **A moment for kids down the order after the flag** ("PB for Lily, by two tenths"), spread across the field over the night (4).
- **No dead air when the announcer steps away:** "You take it", as the exception (8).
- **Asking the room:** a few regulars and parents asked after a beta night, and anything called corny twice is cut (12).

## 18. Seasoned announcer, second look (1 Dec 2026, fifth pass)

Asher had the announcer look again after the fan's changes. The verdict was that the plan was much closer to something they'd let into their booth. The fan was right about the praise, the persona and the catchphrases, but over-corrected in three places, and the throw had a new problem.

| # | Found | Changed |
|---|---|---|
| 1 | "HeatCaller, what have you got?" over the PA sounds like talking to a smart speaker, and "HeatCaller" is said in welcomes and sponsor reads | **Talkback** is the main way to ask: holding it cuts the PA mic, the question is off-air, the answer comes to the ear or card. How the PA mic is cut for each mic set-up. The on-air throw is opt-in, for show (7, phase 3b) |
| 2 | The automatic grid storyline steals stories the announcer is saving | Never automatic; only the brief card's **Say it** (4); section 9.5 settled |
| 3 | A hard 8-word cap fights "every stat needs its context" | A time limit by race phase (about 2.5 s mid-race); keep the context, drop the number (rule 8, section 6) |
| 4 | "Spread across the field" turns into box-ticking and consolation prizes | The moment down the order must be earned (PB, first finish, 2+ places, first clean race); if nobody earned one, nothing (4, 12) |
| 5 | No junior rules | New rule 9: encouraging, no "lapped" or gaps for a child at the back, nothing about falling behind. **The announcer thought this already existed; it doesn't.** `AnnouncementService.Juniors.cs` is about privacy (junior names stay on the PC), and the app only makes the tone safe (`CommentaryTones.Effective`). Offline-voices clubs keep junior names out of keyterms and Scribe (rule 9, 9.2) |
| 6 | The brief arrived at call-up, which is the busiest minute | Brief a heat early, during the previous after-the-flag and the break; call-up is a reminder (4) |
| 7 | Seven controls; under pressure you find three | Talkback, Quiet and You take it on a three-button pad and the window; Correction on the line in the feed; Say it and Not now on the card; Hold only as an override (8) |
| 8 | It mustn't announce penalties, protests or disqualifications | New rule 10: those are the race director's; the Jump start call stays with the main voice (1, 12) |
| 9 | The return from "You take it" | "I'm back" cuts it at the end of the word; the human does the re-entry (8) |
| 10 | Two similar voices can't be told apart through a cheap PA | The Co-host voice picker suggests a voice unlike the announcer's (6) |

**Still open after all five passes:**
- Latency figures are estimates until phase 0.
- Whether local speech to text fits next to timing on a club laptop is a 2b spike.
- Nudge weights, the silent-phase edges (last minute or last two laps), the 2.5 s room-line limit and "a heat early" for the brief are starting values for the replay harness and the room's feedback.
- Whether a fact-only follow-on sounds natural can only be judged by ear, in 0b and phase 1.
- Cutting the PA mic for talkback when the mic goes straight into the mixer depends on the club's mixer. Phase 0b should try it on a real one.

## 19. Keeping 2.0 apart from the beta while it is built (1 Dec 2026)

Asked for by Asher: "this would be a 2.0 change. I don't want it mingling with [main] during the beta." This is how 2.0 work starts and runs without touching the beta, its clubs or their data. Nothing below is set up yet.

### The branch: `next`

- Cut a long-lived `next` branch from `main`. It is 2.0's `main`.
- 2.0 work goes on `claude/2.0-<topic>` branches, with pull requests against `next`, never `main`. This plan's branch, `claude/2.0-co-announcer`, is the first.
- `main` stays the beta: bug hunts, fixes and 0.x releases carry on there as now.
- **One way only.** Merge `main` into `next` often (weekly, and after every bug hunt merge) so beta fixes reach 2.0. Never merge `next` into `main`. The cost is merge conflicts, kept small by merging often.
- CI needs no change: `.github/workflows/check.yml` runs `check.cmd` on every push and pull request, whatever the branch.
- `next`'s `CLAUDE.md` says that 2.0 sessions branch from `next`, and its release notes go in a 2.0 file of their own, not `website/docs/release-notes.md`.

### What has to differ on `next`, so a 2.0 build can't reach a beta club

| What | Today (shared) | On `next` | What goes wrong if it's left |
|---|---|---|---|
| Version | `<Version>` 0.65.0 in `HeatCaller.csproj` | `2.0.0-alpha.N` | Builds can't be told apart |
| Installer id | `vpk pack -u HeatCallerApp`, channel `beta` (`pack.cmd:140`) | e.g. `HeatCallerNext`, title "HeatCaller 2.0 Preview", channel `next` | A 2.0 install replaces the beta on that PC |
| Update feed | `heatcaller/HeatCaller-releases` (`AppUpdates.cs:60`) | A private releases repo of its own, or updates off | **Beta clubs auto-update into 2.0** |
| Data folder | `%AppData%\HeatCaller` (`AppDataMigration.cs:39`) | e.g. `HeatCaller-Next`, with a one-time "copy my beta data" that only reads the beta folder | 2.0 changes a file's shape, the beta opens it, and a club's data is lost or garbled |
| Relay | One Fly app, `heatcaller-relay`. The address is each club's own setting (`RelayBaseUrl`), kept in the data folder, so a preview with its own data folder starts with none | A second Fly app, e.g. `heatcaller-relay-next`, deployed from `next`'s `relay/` | 2.0 relay changes reach every beta club's phones |
| Keys and spend | The beta's ElevenLabs and Anthropic keys | Keys (or a workspace) of 2.0's own | 2.0 testing eats the beta's quota, and a night of co-announcing can't be costed |

The update feed and the data folder are the two that can hurt a club. Both are changed in the first commit on `next`, before any 2.0 feature lands.

### Day to day

- `next` lives in its own folder, `C:\Users\asher\Downloads\HeatCaller-2.0`: a git worktree of the same repo, moved out of the main checkout on 2 Dec 2026 and locked so the weekly worktree cleanup never removes it. The 2.0 preview's data is in `%AppData%\HeatCaller-Next` and the "HeatCaller Next ..." Documents folders (`Edition.cs`). 2.0 feature worktrees are cut from `next`; beta ones from `main`.
- The full app suite runs in each tree on its own. Green on `next` says nothing about the beta, and the other way round.
- Relay deploys: the beta's go out from a clean `main` worktree as now; 2.0's go out from `next` to the second Fly app only.

### Not chosen: a hidden switch on `main`

Building 2.0 on `main` behind a switch avoids merge conflicts, but it ships 2.0 code, switched off, inside every beta installer: the mingling Asher ruled out.

### The one thing that may belong on `main`

The relay brain's move to Haiku 5.5 (section 3), with `temperature` removed from `relay/src/brain.ts`, is a fix to the beta's relay as much as 2.0 work. If Asher wants it sooner, it is built on `main` and reaches `next` through the normal merge. A timing test of the app's real prompts on Haiku 4.5 against 5.5 (thinking off, effort low, and out of the box) was written on 1 Dec 2026 and run by Asher on 3 Dec 2026, with questions added. Questions: 5.5 at effort low picked the right lookup every time, typically in 0.65 s (one 8 s stall from the API in 30 calls), about 50 times cheaper than 4.5. Lines: at effort low, 5.5 thought before the long pieces (2.4-3.8 s); with thinking off every line came back in about a second, and the writing was no worse. So lines run with thinking off, and picking lookups keeps effort low.
