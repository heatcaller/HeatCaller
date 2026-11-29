# Car livery - plan

28 Nov 2026. Asked for by Asher: "add a new field for a car in the system, livery. Driver introductions should reference this and other race calls."

Not built yet. This plan maps what the field touches and what has to be decided first.

## What it is

A short description of how the car is painted, typed by whoever adds the car: "red and gold", "matte black with green flames", "the Gulf blue and orange". It goes on the **Garage car** (`Car` in `GarageModels.cs`), next to `Bodyshell` and `RaceNumber`, not on the driver profile. A driver with two cars has two liveries, and a club car lent for the night brings its own paint with it.

Why the car and not the driver: the Garage already decides which car a driver is in tonight (`GarageSync.FittedCar` for a transponder fitted to a car, otherwise the active `CarModel`, plus loans through `Car.DriverFor`). The livery has to follow the same answer, or the announcer describes a car the driver isn't in.

## The one rule that shapes everything: a livery is a description, never a name

`CommentaryRaceFacts.cs:237` already explains why the race facts never give a car's Garage name: a 3B model handed two names for one car invents a second driver. The livery must not be a third name. It is always handed over and said as a **description of the car the driver is in**:

- facts: `car livery: red and gold` (labelled, on the driver's own line, like `racing number` and `from`)
- spoken: "Sam Parker, in the red and gold car, on pole", never "the Red and Gold" as if it were the car's name.

The prompt rule that goes with it: use the livery only for the driver it is listed against, as written, and never call it the car's name.

## What it touches

### 1. The data (app)

| Where | Change |
|---|---|
| `GarageModels.cs` `Car` | `public string Livery { get; set; } = string.Empty;` with a WHY comment |
| `GarageModels.cs` `Car.CloneForUndo` | copy `Livery`, or Undo loses it |
| `GarageModels.cs` `CarStore.Load` | `car.Livery ??= string.Empty;` (a hand-edited or restored file) |
| `GarageForms.cs:131, 219` | a **Livery** box on the car form, beside Bodyshell |
| `GarageForms.cs:1368` | a `Livery:` line in the car's facts list |
| `GarageForms.cs:1617` (three-way merge) and `:1762` (copy) | `Livery` merged and copied like `Bodyshell` |
| `DriverDataExport.cs:215` | a Livery column in the driver's data export (privacy: it is their data) |
| Length cap | 60 characters, the same as the bodyshell on the phone (`ASK_MAX_CAR_BODY`) |

Nothing changes in `garage.json`'s shape beyond one new field, so an older file loads fine and a newer file opened by an older build just drops the field. Backups and support bundles already carry `garage.json` whole.

### 2. One answer to "what car is this row in" (new pure function)

Today `ProfileStore.CarModelFor` returns a **string**, the car's name. A livery needs the `Car` itself. Add one pure resolver, for example `GarageSync.CarFor(rowTransponder, eventId, profiles, cars)`:

1. the car the transponder is fitted to (`FittedCar`), then
2. a car the driver is in tonight (`CarStore.DrivenBy(transponder, eventId)`, which includes loans) whose `DisplayName` matches their `CarModel`, then
3. nothing. A `CarModel` typed with no Garage car behind it has no livery, and nothing is guessed.

`LiveryFor(row)` is then `CarFor(...)?.Livery`. This must be safe from the voice queue's thread (`CarStore` locks; use `GetForAnyThread` for profiles), the same as `CarModelFor`. Unit-test the three steps, a loan for tonight vs. a loan for last week, and a retired car.

### 3. Driver introductions (the main ask)

| Where | Change |
|---|---|
| `DriverIntros.cs` `IntroDriver` | new `Livery = ""` parameter |
| `DriverIntros.FactLine` | `car livery: ...` part, only when there is one |
| `RaceControlControl.Intros.cs:399` | fill it from `LiveryFor(transponder)` when the grid is built |
| `RaceControlControl.Intros.cs:449` `IntroductionsFingerprint` | **add the livery**, or intros written ahead keep saying the old paint after a desk edit (the exact bug hunt 24 fix for names and numbers) |
| `CommentaryService.cs:2735` prompt | add the livery to "use only where listed, exactly as written, only for that driver", plus "it describes the car, it is not the car's name" |
| `extraWords` (`CommentaryService.cs:2712`) | maybe +4 words a driver who has a livery, so it doesn't crowd out the form line |
| `CommentaryNumberCheck` | check a livery like "#7 blue" or "Gulf 917" doesn't make the figure check cut the sentence; the figure is in the facts, so it should pass, but test it |
| `IntroCards.DetailLine` / `IntroCardView` | optional: the Big Screen card shows the livery under the name ("#7 · Riverside · red and gold") |

Also the one-driver written-ahead interview (`CommentaryService.cs:6107`), which already hands the model `CarModel`; add the livery beside it, labelled.

### 4. Race calls (the template lines)

The lines on **Voice → Announcements** already take `{car}`, filled from `CarModelFor` in four files (`AnnouncementService.LapCalls.cs`, `.RaceEvents.cs`, `.DriverRelease.cs`, `.VoiceQueue.cs:263`) and a few more that read `{car}` (`AnnouncementService.Winner.cs`, `HeatSheetRenderer.cs`, `DriverStats.cs`).

- Add a **`{livery}`** placeholder, filled through `AnnouncementText.OrMissing` so a car with no livery has its clause taken out by `TidyTemplate` rather than saying "in the  car".
- Add it to every placeholder list in `VoiceModels.cs` (~25 descriptions around line 2136) and the help line at `VoiceSettingsControl.Announcements.cs:378`, and give it a sample value in the preview at `VoiceSettingsControl.cs:5057` ("red and gold").
- **Default lines**: add `{livery}` variants to a few calls where describing the car helps the room find it, not to lap-by-lap chatter: staggered start release ("Go Sam, the red and gold car!"), close battle and rivals side by side, last-lap leader, winner. Every default line with `{livery}` needs a twin without it, because most cars won't have one for months.
- The phone's in-ear lap clips are pre-recorded mp3s (Finley) and don't take placeholders, so nothing changes there. A `{livery}` line is spoken live by the announcer voice like `{car}` lines are today.

### 5. AI race commentary (recap and live chatter)

`CommentaryRaceFacts.cs` `RaceCar` already holds what the Garage knows about each finisher's car (loaned, club-owned, in the garage since). Add `Livery` there and one fact block: "{name}'s car is painted {livery}." That gives the recap and between-races chatter a way to say "the red and gold car" without a second car name (see the rule above). Its key goes under `car:` so the fact budget treats it like the loan fact, and it ranks below the class-switch story.

### 6. Phones (relay)

Drivers keep their own cars from the phone Garage, so the livery has to be editable there too, or a driver fills it in and the desk overwrites it.

| Where | Change |
|---|---|
| `DriverGarage.cs:208` | send `["livery"]` with each car |
| `DriverRequests.Garage.cs:558` | take `request.Text("livery")` when a phone saves a car |
| `relay/src/driverasks.ts:619` | allow a `livery` field, capped (`ASK_MAX_CAR_LIVERY = 60`) |
| `relay/src/garagepage.ts:1353, 1368, 1439` | a **Livery** box on the car sheet, sent on save, shown on the car's card |
| relay tests | `test/` cases for the cap and the round trip |
| deploy | relay changes need `fly deploy` from `relay/` and an app restart, or phones show the old page |

New relay UI uses the existing kit (Pit Wall look), per the Relay Refresh picks.

### 7. Words the room hears: safety

A livery is free text that the announcer reads aloud to a room with juniors in it.

- Through `CommentaryService.Field` (strips control characters, caps the length) like every other typed fact.
- **Sailor-mouth / juniors**: a livery is said in the clean voice around a junior the same as the rest. Typed swearing in a livery should be cleaned by the same pass that cleans names.
- **Brand names**: "Monster Energy livery" is a non-sponsor brand said over the PA at a club with paying sponsors. Decision 3 below.
- **Pronunciation**: liveries will have "#", "/", "&" and model numbers. Check they go through the same spoken-form tidy as `{car}` (the voice preview at Voice → Announcements will show it).

### 8. Docs and release notes

- `website/docs/`: the Garage page (the new box, copied character for character from the form), the Voice → Announcements placeholder list (`{livery}`), the driver intros page (that intros mention the paint when it's filled in), the phone Garage page. Read `website/STYLE.md` first.
- `website/docs/release-notes.md`: one entry.
- User-guide screenshots of the car form and the phone car sheet go stale; retake them on the scrubbed copy (Thunder Valley RC), never real data.

### 9. Tests (app, xUnit; relay, node)

- `Car` round trip: save, load, undo, merge, copy, an old file with no `Livery`.
- `GarageSync.CarFor`: fitted, active, loaned tonight, loaned last week, retired, typed name with no Garage car.
- `DriverIntros.FactLine` with and without a livery; the intros fingerprint changes when only the livery changes.
- Template: `{livery}` empty takes its clause out ("Go Sam!" not "Go Sam, the  car!").
- `CommentaryRaceFacts`: the livery fact appears, ranks below a class switch, and never puts a second car name in the facts.
- Relay: cap, save from phone, shown on card.

## Status (28 Nov 2026)

Built on `claude/car-livery`: steps 1 to 6 below, with the decisions as answered. What's in:

- `Car.Livery` and `Car.LiveryColours`, kept clean on load; the rules in `CarLivery` (palette, words, brand check, spoken and screen forms).
- **Livery:** and **Colours:** on the car form, a line on the car's details, the merge with a phone's edit, and the driver data export.
- `GarageSync.CarFor` (fitted, then lent tonight, then active, then only car) and `ProfileStore.LiveryFor`.
- Driver introductions: `car painted in ...` in each driver's facts, a prompt rule, and the livery in the written-ahead fingerprint.
- The Big Screen intro card's swatches and words, behind **Show their car's livery on the card** (on by default).
- `{livery}` in every call that fills `{car}`, and the winner's line; five new default lines.
- The recap's car fact, and "car painted in" in the winner's interviews and the one-driver interview.
- Rude words (the relay's crew-name list): a phone can't send one, and one typed at the desk is said and shown as the colours.
- The phone Garage: livery box, three colour drop-downs (only when the laptop sends its palette), and the swatches on the car's picture.
- Docs and release notes.

The brand check is a built-in list of about a hundred brands, so an unknown brand is still read out. On a loan night `{car}` (the profile's active car) and `{livery}` (the lent car) can describe different cars.

Not done: tinting the timing board and OBS overlay rows in a car's colours.

## Decisions (answered by Asher, 28 Nov 2026)

1. **Both**: free text and colours. Colours are picked from a fixed list of named colours (red, gold, light blue...), up to three, not typed hex. A named colour can be said ("red and gold") and drawn (each has a fixed hex). Built now: the Garage form, phone Garage, the Big Screen intro card's colour stripe and the spoken fallback. Tinting the timing board and OBS overlay rows comes later.
2. **Default lines**: as recommended. Driver release, close battle, rivals side by side, last lap, winner, each with a twin line that doesn't use it.
3. **No brand names said.** When the livery text names a brand that isn't one of the club's sponsors, the announcer doesn't read the text. It says the colours instead ("the red and gold car"), or nothing about the paint if no colours are picked. Brands are checked against a built-in list of common motorsport, drinks and RC brands. Screens still show the text as typed.
4. **Big Screen intro card**: shows the livery, as a setting that can be switched off.
5. **Phone**: drivers can set the text and colours from the phone Garage.

## Decisions as first asked

1. **Free text only, or text plus colours?** Free text is enough for the voice. Adding one or two colour swatches as well would let the Big Screen card, timing board and OBS overlay tint a driver's row in their car's colours. That's a much bigger job (picker, contrast rules, every screen). Recommend free text now, colours as a later step.
2. **Which default lines get `{livery}`?** Proposed: driver release, close battle, rivals side by side, last lap, winner. Lap-by-lap calls stay as they are.
3. **Brand names in a livery.** Read them out as typed, or have the announcer leave a livery out when it names a brand that isn't one of the club's sponsors? Recommend reading it as typed for now, and the club edits anything it doesn't want said.
4. **Big Screen intro card**: show the livery under the name, or voice only?
5. **Can a driver set it from the phone?** Recommend yes. It's their car, and the phone already edits bodyshell and number.

## Suggested order

1. Data + Garage form + `CarFor` resolver + tests.
2. Driver introductions (facts, prompt, fingerprint, card if chosen).
3. `{livery}` placeholder and default lines.
4. Recap/commentary fact.
5. Phone Garage + relay deploy.
6. Docs, release notes, screenshots.

Steps 1-4 are app-only and can ship as one pull request. Step 5 needs a relay deploy, so it's worth its own.
