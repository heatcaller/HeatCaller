# HeatCaller against Slot.it's oXigen RMS, and a plan for slot cars (26 Nov 2026)

Plan only. No code changed. It started from a screenshot Asher shared of a 6-hour slot car team race run on Slot.it's oXigen Race Management Software (RMS-v. 4.13.4, Dongle v. 4.14).

What RMS can do comes from general knowledge of the oXigen system, not from running it or reading its manual. Check each RMS item against Slot.it's own documentation before relying on it. What HeatCaller can do was checked against the user guide (`website/docs`) and `plans/decoder-support-plan.md`.

## 1. They solve different problems

- **oXigen RMS is a control system that also keeps time.** Slot.it's USB dongle talks to every car's chip over 2.4 GHz radio. That lets RMS stop every car on a track call, cap a car's speed, set its brakes and power, and run fuel and pit-stop simulations.
- **HeatCaller only listens.** It reads a lap decoder and builds everything around it: running the night, announcing it, publishing it to phones and handling the club's admin. It never touches the cars.

So the two only really compete on timing and race management. RMS has nothing like HeatCaller's announcer, phone pages or club tools.

## 2. Feature by feature

| Area | oXigen RMS | HeatCaller (0.63 beta) |
|---|---|---|
| **Hardware** | Slot.it oXigen only, through its dongle | RC decoders: EasyLap and I-Lap proven; MyLaps P3, ZRound/RiCino, Cano/RCHourglass, OpenStint and EasyLap serial in beta. **No slot car system.** Carrera Digital is on the Future list in `decoder-support-plan.md`. |
| **Control of the cars** | Yes: track call stops everything, speed and brake limits, lane changes | No. A red flag pauses the clock, but the cars keep running. |
| **Race length** | Timed races of 6 hours and more (the screenshot shows 6:02:00) | Timed or lap-limited, **1 to 180 minutes per class** |
| **Teams** | Team races, with team names on the board | Team is just a profile field. There are no team entries or driver changes. |
| **Pits and fuel** | Pit lane, fuel simulation and pit stops (to confirm) | None |
| **Lanes** | Digital, so there's no lane rotation | No lane-based formats |
| **Live board** | One dense table: laps, gap, last lap, best lap, status colors | Race Control, big screen, stream overlays, phone and web pages |
| **Qualifying to mains** | Basic qualifying and practice modes | Strong: heats, auto start with countdowns, one-button mains, bump-ups, championships, pole shootout |
| **Corrections** | Basic | Full: corrections and recovery, the race journal, a standby PC |
| **Announcing** | Little or none | Voice, AI commentary, sounds and music, the On Air sequence |
| **Online** | None built in | Check-in, sign-up, driver requests, race video, email, through the relay |
| **Price** | Free, but you need the dongle and chipped cars | Beta, with club plans through the relay |

**Where HeatCaller is ahead:** running a whole race night, announcing, the online side, results and championships, and recovering from mistakes.

**Where RMS is ahead:** controlling the cars, long endurance races, team races with pits and fuel, and the fact that it works with slot cars at all.

## 3. The plan

### Step 1. Decide whether slot cars are a market
Slot car racers are a separate audience from RC. Endurance clubs like the one in the screenshot are a good niche, because they want a spectator board, announcing and online results, which is what HeatCaller does well. Decide this before step 2. Step 3 is worth doing either way.

### Step 2. Read a slot car system
- **Carrera Digital 124/132 Control Unit first**, as `decoder-support-plan.md` already says. The protocol is documented by the community, and open-source readers exist (carreralib, OpenLap). Check their licenses before reading their code.
- **oXigen next.** Find out whether Slot.it publishes the dongle protocol for other software. If it doesn't, oXigen goes on the "needs hardware" list.
- **Read-only lap counters** (analog lane counters, IR gantries) are the cheapest way in. Treat each lane as a transponder.
- Each one gets a simulated mode and a raw capture, and stays "(Beta)" until it has timed a real evening, like the RC decoders.

### Step 3. Endurance and teams
This is useful for RC endurance races too, not just slot cars, and it needs no new hardware.
- **Longer races.** Raise the 180-minute cap to 24 hours, and make sure the journal, recovery and standby PC hold up over a race that long. Remember that a race night runs from 6am to 6am.
- **Team entries.** A team owns one car or transponder and has a list of drivers. Count driver changes and the length of each stint.
- **Pit stops.** Count them with a pit-lane loop (a second decoder line, or a split). Add rules for a minimum number of stops and the longest a stint can be.
- **The announcer.** Teach it about stints, pit stops, driver changes, and gaps measured in laps over hours.
- **The board.** Add a team endurance view: laps, gap, last lap and best lap like RMS, plus the driver now on track, the stint time and the number of stops.

### Step 4. Lane formats for analog slot clubs
Every driver races every lane, so heat sheets need lane rotation and results need a lane column (laps per lane, best lap per lane).

### Step 5. Control of the cars, last and only if the hardware allows it
This means passing HeatCaller's track call and red flag through to a power cut on oXigen or Carrera. It needs the write side of a published protocol, and it raises safety and liability questions. Until then, HeatCaller can run beside RMS as the board and announcer while RMS controls the cars, if RMS's results can be read live.

## 4. Recommendation
Start with step 3. It doesn't depend on slot car hardware, RC endurance clubs would use it straight away, and it closes the biggest gap the screenshot shows.
