# Stream your race night

The **Stream** page puts the night on your club's YouTube channel and each race on the drivers' phones. A driver taps **Watch my race** on their night and the video opens at their grid, with a button for each lap and one for their best. Parents at home watch live on the **Live** page, with the timing board under the video.

Everything for the stream is on this one page. At the top you see what people watching see, and beside it the graphics and the camera. Under them, a short guide gets you set up the first time and, on a later night, says what to fix when something stops. Below that, one row for each part of the stream, which opens to its settings.

The video stays on your club's own YouTube channel. The online relay never stores or sends video: it only knows where each race starts in your stream.

<!-- screenshot: Stream page set up and live: What people see showing Racing, Graphics beside it, the camera, the folded guide and the line of six lights -->

## Before you start

- **OBS Studio 28 or later**, on the timing laptop or on a second PC. Both work. For the steadiest timing we recommend a second PC for streaming, because encoding video takes a lot of a laptop's power.
- **A YouTube channel the club owns**, with live streaming turned on. YouTube can take a day to turn it on for a new channel. Use a Brand Account with more than one manager, not one person's own channel.
- **Upload speed at the track.** HeatCaller measures it at the venue the first time you press **Go live** or **Set up OBS**, in about ten seconds. The stream uses about half the upload, so the club's pages still get through (see [Quality and upload](#quality-and-upload)).
- **Online publishing working.** See [Setting up the Club Website page](setup.md).
- **The phone pages server running** on the **Local Screens** page. OBS gets HeatCaller's graphics and sound from it.

## Turn it on

1. Open the **Stream** page. It's in the sidebar after **Local Screens**.
2. Press **Turn it on**.
3. Follow **Set up streaming**, the guide under the buttons, above **What people see**. It has six steps: **Turn it on**, **YouTube**, **Graphics**, **Camera and OBS**, **Sound** and **Test the stream**. Each step says what to do, and its row opens under the guide with the settings it needs. A step ticks itself once it works; **Done, next step** marks one done by hand (a club that streams without HeatCaller's sound, say). **Back** and the step buttons move between them.
4. When all six are done, the guide folds to one line, "Set up · all six done", and the page's main button reads **Go live**.

With OBS on the timing laptop and the club signed in to YouTube, **Go live** does the rest by itself: it starts OBS, sets it up, picks the camera, makes tonight's YouTube broadcast, gives OBS the stream key and starts the stream, skipping anything already done. See [What Go live does](#what-go-live-does).

A club that was streaming before this page changed starts with every step that already works ticked. **Change the setup** opens the guide again at its first step. While the guide is open the button reads **Close the setup**, and pressing it folds the guide again. Going live folds it too.

The **Race video (YouTube)** settings used to be on the **Club Website** page. They are all on this page now.

## The page, top to bottom

**The top line** says where the night is, for example "Not live · 39.4 Mbps up · 1080p30" or "LIVE 1:24:05 · 37 watching". Under it is the page's one main button, with **Test the stream** (before going live), and **Be right back** and **Stop** (while live) beside it. What the main button is changes with the night:

| The main button | When |
|---|---|
| **Turn it on** | Race video is off. |
| **Go live** | Everything that's needed works. |
| A fix, for example **Start OBS** or **Find cameras** | Something needs fixing first. **Go live** stays beside it: it fixes what it can by itself too. |
| **Fix both** / **Fix all 3** | Two or more things need fixing, and HeatCaller can do every one itself. It does them in order and stops only at one that needs you. It doesn't go live. |
| **Be right back** | You're live and viewers are looking at a problem: the camera has gone black or frozen, or OBS has lost YouTube. |
| **Stop** | You're live. |

While you're setting up, the top line and the main button step aside: **Set up streaming** has the step's own button instead, for example **Turn it on** on step 1 and **Test the stream** on step 6. When the main button would read **Go live**, a smaller **Go live** stays at the top. **Be right back** under **What people see** is hidden until you're set up too.

Under the buttons are a thin line and the six lights, **Camera**, **Sound**, **Upload**, **YouTube**, **HeatCaller** and **Phones**, in the order the picture travels. They're always there. Each light is its row's light, and clicking one opens its row. While **Go live**, **Test the stream** or another long button is working, the line and the lights show what it's doing (see [While it works](#while-it-works)).

Under the lights, a strip says what **Go live** and **Test the stream** are doing as they go, with the stream key (behind **Show**) when OBS is on a second PC, and **Copy chapters** after the stream.

**The guide**, under the strip, is **Set up streaming** until each step has worked once on this laptop. After that it's one line, unless something stops working: then it's the fix guide (see [When something stops working](#when-something-stops-working)).

Under the guide, **What people see** is OBS's own picture, every few seconds: what YouTube gets, drawn on black, as viewers see it. The line under it says which scene OBS is showing, for example "OBS is showing: Starting soon (until the first heat is staged)". The buttons under it put a scene on: **Starting soon**, **Racing** or **Be right back**. While you're live, **Starting soon** asks first, since viewers see it straight away. HeatCaller switches the scenes with the race by itself, so you rarely need them.

**Graphics**, beside it, is where you pick the look of the stream and change it (see [Graphics](#graphics)).

**Camera** shows the camera on its own, whatever scene is on air. It's the place to check the shot before the first race.

**The rows** are the parts of the stream, in the order the picture travels. Each shows a light, one line about it, its fix when it needs one, and **Open**, which shows its settings. One row is open at a time. While you're live and everything works, the rows fold away and the six lights under the buttons stand for them. **Show each part** under the lights shows the rows again, and **Hide each part** folds them; a row you open and close again folds back by itself.

At the top of the page, a line reminds you: "This event is streamed: put the notice on the door, and keep the camera off the pits." **Print the notice** is under it.

On **Race Control**, the Next Up bar has a **STREAM** block with the worst light's words in its color, or "All good". Click it to open the **Stream** page. The **Ready to race** checklist has a line for the stream too: "test the stream (Stream page)" until **Test the stream** has passed tonight.

## The rows

Each row is green when it works, amber when something needs a look, red when the picture stops there, and gray when it isn't in use yet.

| Row | Green looks like | What it watches | Its settings |
|---|---|---|---|
| **Camera and OBS** | "OBS 31.0 on this laptop · HeatCaller scenes set up · Facecam 4K, picture moving" | HeatCaller can reach OBS, OBS is set up, the phone pages server is on, and the camera picture is moving. | See [The Camera and OBS row](#the-camera-and-obs-row). |
| **Graphics** | "Race night (auto) · follows the race by itself" | The look on the stream, and the phone pages server it comes from. | Pick and edit it in **Graphics** at the top. |
| **Sound** | "HeatCaller's stream sound" | The stream's sound comes from HeatCaller, and isn't silent while racing. | See [The Sound row](#the-sound-row). |
| **YouTube** | "Live, plays on other sites · video 6ZkW…" | Tonight's video is known, and YouTube lets it play on the club's pages. | See [The YouTube row](#the-youtube-row). |
| **Upload** | "Sending 9,000 kbps to YouTube" | OBS is streaming, and the upload keeps up. | See [Quality and upload](#quality-and-upload). |
| **Drivers' phones** | "Watch live is showing · checked 20 s ago" | HeatCaller knows when the stream started, so it can line each race up in the video, and the club's pages are showing it. When both say something, the row shows the one that matters more. | See [The Drivers' phones row](#the-drivers-phones-row). |

When a light is amber or red, its sentence says what's wrong. See [Troubleshooting](#troubleshooting) for each one.

## When something stops working

Once you're set up, a problem on a later night doesn't send you back to the six steps. The guide's line becomes the fix guide instead:

- It says how many things need you, for example "2 things need you before going live", with one step for each, in the order to fix them. A step that can't be checked until an earlier one is fixed says so.
- A line says what's still fine, for example "Still fine: Graphics · Sound · YouTube · Upload · Drivers' phones".
- Each step has its fix button, and the row with the problem opens with its settings. When HeatCaller can fix every step itself, the main button reads **Fix both** (or **Fix all 3**).
- Each step ticks off as its light turns green. When they're all done, it says "Fixed: everything's working again." for ten seconds, then folds again.
- A light has to be wrong for five seconds before the fix guide opens, so OBS starting up or a moment's Wi-Fi blip doesn't flash it.
- If the same part keeps dropping, three times in ten minutes, it says so, for example "The upload has dropped 3 times in 10 minutes. A cable instead of Wi-Fi would help."

While you're live, what viewers see comes first. If the camera goes black or freezes, or OBS loses YouTube, the guide says so and for how long ("The camera went black 20 seconds ago."), and the main button is **Be right back**. When HeatCaller put **Be right back** on by itself (see [Recording and the camera](#recording-and-the-camera)), it puts the race back on by itself once the picture's back. If you put it on, you take it off.

### What HeatCaller watches

From the moment OBS connects, live or not, HeatCaller checks every few seconds:

- **The camera.** Whether the camera is still plugged in, and whether its picture is moving, frozen or black. Pull the cord and the **Camera and OBS** light says "The camera (Elgato Facecam 4K) isn't plugged in, or Windows can't see it" within seconds. It also says when OBS stops giving HeatCaller a picture from the camera at all. When OBS gives no picture, the **Camera** card says "No picture from OBS" rather than keeping the last one, and if Windows says an app on this laptop is using a camera right now, the light names it. That is only with OBS on this laptop, and an app merely running in the tray is not named. Windows doesn't say which camera an app has, so only a camera maker's own app (Elgato Studio, Elgato Camera Hub, NVIDIA Broadcast, Logi Tune or Logi Capture) is named as holding the camera. Any other app, such as Microsoft Teams or Zoom on the laptop's own webcam, is named as one that "may be using it". HeatCaller's own finish camera page in your browser is never named as holding the stream camera. Plug the club's camera back in after HeatCaller put another one on the stream and, before you go live, it goes back by itself within seconds. While you're live or racing it isn't swapped in by itself, since the switch can show black: the page says "Your camera (Elgato Facecam 4K) is back. The stream stays on the camera it's on now: press Find cameras between races to put yours back." A laptop camera you pick in OBS yourself is left alone. When the light shows **Restart camera** (amber before you go live, red while you're live or racing), HeatCaller presses it for you, up to three times, half a minute apart, and says so ("HeatCaller restarted the camera by itself (try 1 of 3)."). While it restarts it, the **Camera and OBS** row's light is in the accent color and says "Restarting the camera (try 1 of 3)...", and the row's own **Restart camera** button is put away until it's done. After three tries it leaves it to you until the picture is back. It waits while a camera maker's app such as Elgato Studio is using the camera, and restarts it once that app is closed. An app that only "may be using it" doesn't hold the restarts back, and if you close it after the three tries, HeatCaller tries once more. It doesn't restart the camera while **Go live**, **Set up OBS** or **Fix all** is running. While you're live, a restart shows a second of black on the stream, which is better than a picture that stays frozen. If OBS opens on **That's it for tonight** or **Be right back** from last time, which have no camera, HeatCaller puts **Starting soon** up before you go live, so the camera can be checked, and says so. That's only while OBS isn't streaming or recording, and only with **Switch OBS scenes with the race (the scene names below; a blank one leaves OBS alone)** ticked under **Advanced**: without it, the words ask you to press **Starting soon** under **What people see**.
- **OBS and YouTube.** When OBS loses YouTube it says OBS is reconnecting; if OBS tries again and gives up, the stream stops and the **OBS to YouTube** light says so, with **Go live**, for half an hour.
- **The rest of the chain:** the sound, YouTube's own word on the broadcast, tonight's link and what drivers' phones are offered.

While you're live, a problem with any of these is red. Before you go live, a camera problem is amber, so setting up with the lens cap on doesn't shout at you. Each change in the camera is written to the log, for example "The camera (Elgato Facecam 4K) isn't in OBS's list of cameras: unplugged?".

**On every page.** While you're live, a red light shows as a strip across the top of HeatCaller, whichever page you're on, with **Open Stream** and **Dismiss**. The strip is in HeatCaller's own colors, with a red or amber stripe down its left edge. An amber light shows there only if it turned amber after the stream went live: a warning that was already there when you went live stays on the **Stream** page. The strip goes when the light is green again. When the stream stops by itself (OBS closed, or OBS giving up on YouTube), a red light keeps showing there. After your own **Stop**, the strip lets go once OBS has stopped sending: if OBS goes on sending, press **Stop Streaming** in OBS within five minutes. It also lets go at 6am, when the race night turns over. **Test the stream** doesn't count as being live, so a test doesn't leave a red light on the strip. If HeatCaller isn't the window in front when the strip goes red, its taskbar button flashes. **Dismiss** hides the problem the strip is showing, while you visit the **Stream** page too, and while a count in it ticks over (seconds without sound, frames skipped). A different problem, or the same one back after it cleared, shows again. With race video off, the strip never shows.

After **Stop**, the guide shows **Stream ended**: how long the stream ran, the most watching, where **Copy chapters** is, and the night's problems, for example "2 problems tonight: Camera and OBS 1:12 (Restart camera), Upload 0:20". It stays until you go live again.

## Go live, Test the stream, Stop

### Test the stream

Press **Test the stream** before doors open. It runs the whole chain for up to two minutes and ticks each check as it passes:

1. OBS is connected.
2. OBS is sending a picture. If **Start and stop OBS's stream with Go live** is ticked, the test starts OBS's stream itself; otherwise press **Start Streaming** in OBS.
3. The graphics page answers.
4. The stream sound answers (when **Stream sound** is on).
The last checks depend on how the club uses YouTube.

**Signed in with YouTube:**

5. YouTube is getting the picture. HeatCaller asks YouTube about the club's stream, so there's nothing to tick. If OBS sends for 40 seconds and YouTube still isn't getting it, the test says so: OBS most likely has another stream key, or a VPN is in the way. Before the test starts OBS, it puts the club's key in OBS (OBS on this PC only).
6. Online publishing is on. The test doesn't make a broadcast, so nothing goes on YouTube for anyone to see. **Go live** puts tonight's video on the club's pages.

**Pasting a link each night:**

5. YouTube Studio shows the picture. Look in YouTube Studio, then tick **YouTube Studio shows the picture**.
6. YouTube lets the video play on drivers' phones. This needs tonight's link in the piece (see [Paste the link](#paste-the-link)).
7. The club's pages are showing it. **Your phone:** gives a link with **Copy**: open it on your phone to watch it play.

The first check that fails says why, and the test stops there. A pass says "Stream tested at 6:40 PM", and the **Ready to race** line ticks itself. The guide's **Test the stream** step ticks only once a test has passed, or once a night has gone out on YouTube.

While the test runs, drivers' phones don't see the stream: only your own link does. If tonight's stream is already live with its link, HeatCaller asks first, because testing hides it from phones for up to two minutes. If the test started OBS, it stops OBS again at the end.

### Go live

Press **Go live** when you're ready. OBS switches to its **Starting soon** scene, and then:

- **Signed in to YouTube:** HeatCaller makes tonight's broadcast with your settings, gives OBS the club's stream key, and starts OBS's stream. YouTube goes live a few seconds after OBS starts sending, and the piece takes the video by itself. Nothing is pasted.
- **Not signed in:** HeatCaller starts OBS's stream. When YouTube Studio shows the stream, paste its link into tonight's piece in the **Drivers' phones** row.

With **Start and stop OBS's stream with Go live** unticked, the page says "Now press Start Streaming in OBS" instead.

Scene switching moves OBS to the race scenes as the first heat is staged.

### What Go live does

Before YouTube, **Go live** first says what it's about to do ("Go live will start OBS, set up OBS and pick the camera first."), then does each of these that isn't already done:

| Step | What happens |
|---|---|
| Race video | Turned on. |
| The internet | Signed in, HeatCaller checks the laptop reaches Google first. A venue Wi-Fi with a sign-in page, or no internet, stops it here, before anything is made. |
| Phone pages server | Started, since OBS's graphics and sound come from it. |
| OBS | Started on this laptop if it's closed. HeatCaller waits up to 45 seconds for it to answer. |
| The upload speed | Measured, in about ten seconds, when **Upload speed (Mbps):** is blank or was measured on an earlier night, and no quality is picked. A speed you typed is kept. If OBS was set up before, the new quality goes into it: only the picture size and bitrate, and only if OBS doesn't have them already. In Advanced output mode HeatCaller can't see or set OBS's bitrate, so the row says what bitrate to set in OBS every time. Scene switching and OBS's mutes stay as you left them. Not while OBS is streaming. |
| Set up OBS | Run without its usual question, when HeatCaller's scenes aren't in use yet. If the upload couldn't be measured and no quality is picked, it streams at 720p30 and says so. Not while OBS is already streaming or recording. |
| The camera | When OBS's **HeatCaller camera** has no camera in it, HeatCaller picks the one it's saved, or the only real camera (never a virtual one, and a plug-in camera before the laptop's own). |

It stops, and says why in a box, when:

- OBS isn't installed (press **Get OBS** in the **Camera and OBS** row).
- OBS opened but didn't answer: check **Tools → WebSocket Server Settings → Enable WebSocket server** in OBS, and answer Windows if it asks about OBS and the network.
- There's more than one camera and none picked yet: pick it in **Camera:** in the **Camera and OBS** row.
- OBS can't see a camera: plug it in, and close any app showing its picture (a camera usually sends its picture to one app at a time).
- YouTube says no (signed out, live streaming not turned on, or the day's allowance used up).

Pressing **Go live** again carries on from where it stopped. Nothing is made twice: there's one broadcast a night and one club stream key.

With OBS on a second PC, start OBS there yourself; **Go live** then shows the stream key to paste, as before.

### While it works

**Go live** can take a minute, mostly waiting on OBS to open and on YouTube. While it works, the page shows what it's doing and whose turn it is, so you can tell a slow step from a stuck one:

- **The button you pressed** fills from the left as the steps get done and names the step, for example "Start OBS...". Once this laptop has timed a step a few times, it also counts down: "About 24 s · Start OBS". If a step runs past its usual time, the countdown goes and the button just names the step again.
- **The line under the buttons** has a soft glow that travels along it while HeatCaller is working. While HeatCaller is waiting on OBS, YouTube or the internet, the glow sits at the right-hand end and fades in and out.
- **The light for the part being worked on** shows "…" with a ring around it, and dots move along the line into it: solid dots while HeatCaller works, hollow ones while it waits. The light is in the accent color while HeatCaller works, and gray while it waits.
- **The words under the lights** say who it's waiting on ("Waiting on OBS."). If a step runs well past its usual time, they say "Taking longer than usual." and why, and for a step with a limit, how long HeatCaller gives it, for example "HeatCaller gives it up to 45 s." for OBS to open.

When it's your turn, nothing moves: the line and the light turn amber. In the middle of **Test the stream**, ticking "YouTube Studio shows the picture" is your turn, and the button says "YouTube Studio: your turn" until you do. When **Go live** stops for you, for example to pick the camera or to press **Start Streaming** in OBS, the line stays amber for a minute and the buttons are back; when something stops it, the line is red for a minute. Either way the strip says why, and a stop says it in a box too.

After OBS starts sending, YouTube takes 10 to 30 seconds to show the stream. **Stop** and **Be right back** show beside the button straight away, and the button, the line and the **YouTube** light keep going until YouTube says the stream is live. Then the button is **Stop** again. While it waits, HeatCaller asks YouTube every few seconds whether it's getting the picture. If OBS has sent for 20 seconds and YouTube still isn't getting it, the **YouTube** light turns red and says why: "YouTube isn't getting the picture from OBS. OBS may have another stream key: press Go live again and HeatCaller puts the club's in. A VPN can also stop it." If YouTube is getting the picture but hasn't gone live after 30 seconds, HeatCaller moves the broadcast live itself. After a minute the words say what YouTube says, or "YouTube hasn't gone live yet. HeatCaller keeps asking, and moves it live itself once YouTube gets the picture."

If OBS on this laptop is already streaming when you press **Go live**, HeatCaller checks which stream key it's sending to. If it isn't the club's, HeatCaller stops OBS's stream for a few seconds, puts the club's key in and starts it again. If a piece of tonight's stream is already out on YouTube, it asks first.

**Stop trying**, beside the button while **Go live** or a **Fix both** works, stops it as its next step would start, never part-way through one, so OBS is never left half set up. The button says "Stopping after this step" until then. Everything done so far stays done: press **Go live** again to carry on. After **Fix both** or **Fix all**, the words say to press the Fix button again instead, since that doesn't go live.

While **Go live** works, the **Stream** page's name in the sidebar has a small still dot, so you can see it's still going from **Race Control** or any other page. The dot goes when it's done.

**Set up OBS**, **Measure**, **Lower the quality** and **Use the club's stream key instead** show the same while they work.

If **Animation effects** is off in Windows (**Settings → Accessibility → Visual effects**), nothing moves: the line and the light change color, and the words and the button still say each step.

### Be right back

**Be right back** puts OBS on its **Be right back** scene. The button then reads **Back to the race**; press it, or **Racing** under **What people see**, to go back to the race scene. It needs **Set up OBS** first.

### Stop

**Stop** asks "Stop tonight's stream?". OBS shows **That's it for tonight** for five seconds, then:

- signed in, HeatCaller ends tonight's broadcast on YouTube;
- with **Start and stop OBS's stream with Go live** ticked, it stops OBS's stream. Otherwise it tells you to press **Stop Streaming** in OBS (and, when you're not signed in, to end the stream in YouTube Studio).

Then come the chapters: a list of the night's races with their times in the video, and the club's results link. Signed in, HeatCaller writes them into the video's description on YouTube. Otherwise press **Copy chapters** in the strip under the main button and paste them into the video's description in YouTube Studio.

YouTube doesn't keep a live stream longer than 12 hours. On a long day, stop and start between sessions: each run becomes its own piece, with its own link.

## Graphics

**Graphics**, beside **What people see**, is the look of the stream: the leaderboard, the race timer and the rest of HeatCaller's graphics over the camera.

- **Look:** picks the layout. Picking one puts it on the stream at once, and **Set up OBS** keeps it. **Race night (auto)** changes by itself from the grid, to the race, to the result, to between races.
- **Edit the graphics** opens the overlay editor inside the **Stream** page, with **← Back to the stream** above it. The top line and the main button stay, so **Be right back** and **Stop** are still one click away. Its live picture shows the graphics over the camera's last picture, once the camera has one.
- **Make a copy** makes a copy of the look you can change ("(our copy)"), puts it on the stream and opens it in the editor.
- While you're live, a red line says "You're live: changes to the graphics show on the stream as you make them." The editor saves each change as you make it.

See [Stream overlays](../screens/stream-overlays.md) for what each graphic does and how to edit them. **Local Screens** still has each layout's address, for clubs that build their own OBS scenes; its **Edit** opens the editor here.

## The YouTube row

There are two ways to run YouTube, and both work fully.

### Sign in once

Press **Sign in with YouTube**. Your browser opens at Google's sign-in; come back to HeatCaller when it says so. While HeatCaller waits, the card says "Waiting for the browser...". If you closed that browser tab, or it never opened, press **Open it again**. The card then says which channel and which laptop, for example "Signed in as Thunder Valley RC on RACE-LAPTOP."

Signed in, **Go live** makes the broadcast, gives OBS the stream key and knows the moment YouTube went live, so races line up from YouTube's own start without a nudge. The sign-in stays on this laptop and is never sent to the relay.

- **Switch channel** signs in again, for a different channel or Brand Account.
- **Sign out** removes the sign-in from this laptop.
- **Schedule tonight's stream** puts tonight's broadcast on the channel as Upcoming, from the first race (or an hour from now). **Go live** then uses it. The button is hidden while tonight's stream is going out.
- Signing in on a second laptop may sign the first one out of YouTube. A new laptop needs its own sign-in.

These settings apply to the broadcasts HeatCaller makes:

| Setting | What it does | Default |
|---|---|---|
| **Latency:** | **Ultra-low** keeps the video a few seconds behind the timing. **Low** is steadier on a slow upload. Drivers' phones say how far behind the video is from it. | Ultra-low |
| **Who can watch:** | **Unlisted (only people with the link)** or **Public**. | Unlisted |
| **Start and stop OBS's stream with Go live** | Lets **Go live**, **Stop** and **Test the stream** press Start and Stop in OBS. Off: Go live makes the broadcast and you press **Start Streaming** in OBS; Stop ends the broadcast and leaves OBS streaming. | On |

**Advanced** has **Made for kids (YouTube's own setting; turns comments and some features off)** (off by default; the video still plays on the club's pages), and, only for a club with its own Google Cloud project, **Client id:**, **Client secret:** or **Client file:**, then **Save the sign-in details**. Leave those blank to use HeatCaller's own.

If the row says "Sign in with YouTube isn't set up on this laptop yet", paste tonight's link by hand instead.

### Paste one link, no sign-in

If you'd rather not sign in, press **Paste a link each night instead** on the guide's YouTube step, go live in YouTube Studio and paste one link a night. In YouTube Studio, on the stream's settings:

1. Turn on **Auto-start** and **Auto-stop**. The video's start is when YouTube goes live, so with Auto-start it matches when OBS starts sending. Without it, every race opens early.
2. Set **Stream latency** to **Ultra-low latency**, and pick **Ultra-low** in **Latency:** in the **YouTube** row, so phones say the video is a few seconds behind rather than about 20.
3. Keep **Allow embedding** on. Without it the video won't play on the club's pages.
4. Pick **Unlisted** or **Public**. HeatCaller only decides where it *shows* the link: anyone with a Public or Unlisted video's link can watch it. If you show video on drivers' own nights only, use Unlisted.
5. Copy the **Stream key** into OBS (**Settings → Stream**). If OBS is signed in to YouTube with its own account, see [Use the club's stream key instead](#obs-signed-in-to-youtube).

Then [paste the link](#paste-the-link) when the stream is live.

### Live chat

Turn live chat off for each stream in YouTube Studio. HeatCaller can't do that for you, and the **YouTube** row reminds you.

## The Camera and OBS row

The row's settings start with where HeatCaller looks for OBS, for example "OBS on: this laptop · OBS 31.0 connected · HeatCaller scenes set up".

### OBS on this laptop

Leave **Find OBS on this laptop by itself (the port and password from OBS's own settings)** ticked (the default; it's under **Advanced**). HeatCaller reads OBS's port and password from OBS's own settings, so there's nothing to type. If the password changes in OBS, HeatCaller reads it again.

If OBS isn't open, the **Camera and OBS** row says "OBS isn't open on this laptop." Press **Start OBS** (the main button, or in the row), or just press **Set up OBS**, which starts OBS first: HeatCaller starts it and connects as soon as it opens, usually within ten seconds. Tick **Start OBS with HeatCaller (when OBS is on this laptop)** to have OBS open whenever HeatCaller does, with race video on. It's off until you tick it. If OBS isn't installed, the light says so and **Get OBS** opens obsproject.com.

### OBS on a second PC

1. In OBS on the streaming PC, open **Tools → WebSocket Server Settings** and press **Show Connect Info**.
2. In the **Camera and OBS** row, under **Advanced** (it opens by itself when OBS isn't on this laptop), copy what it shows into **Paste OBS's connect info:**, or type its three fields into **Server IP:**, **Server Port:** and **Server Password:**.
3. Press **Use this OBS**. The row says "HeatCaller now looks for OBS at 192.168.1.40:4455."

Both PCs must be on the same network. Guest Wi-Fi often keeps devices apart: an Ethernet cable or a small travel router fixes that. If Windows treats the Wi-Fi as Public, it blocks the other PC; change it to Private in Windows **Settings → Network**.

OBS on the other PC loads HeatCaller's graphics and stream sound from this laptop, so Windows on this laptop has to let that PC in: the same one-off changes phones need (see [Set up phone pages](../screens/phone-and-web.md#set-up-phone-pages)). You don't have to remember them. **Go live**, **Fix both** or **Fix all**, **Set up OBS** and **Test the stream** check first, and if something is missing they say "Windows will ask once to let the OBS PC load HeatCaller's graphics and sound from this laptop. Allow it." Windows then asks for administrator permission once. Allow it and the run carries on. HeatCaller only makes the part that's missing.

If something still keeps the OBS PC out, the **Camera and OBS** row says what, and the **Graphics** row says the same:

| The row says | What to do |
|---|---|
| "Windows hasn't given HeatCaller permission ..." or "Windows' firewall has no rule letting the OBS PC in ..." | Press **Let the OBS PC in** and allow the Windows prompt. |
| "Windows treats the network to the OBS PC as Public ..." | Press **Open network settings**, open the network, and choose **Private**. It opens the Wi-Fi or Ethernet settings, whichever this laptop reaches the OBS PC over (Windows' network status page while HeatCaller can't reach OBS). |
| "Windows' firewall on this laptop is set to block all incoming connections ..." | In Windows Security, open **Firewall & network protection**, open the network, and untick **Blocks all incoming connections**. HeatCaller leaves it alone, because someone chose it. |
| "Windows took the change, but it still lets nothing in on port 8080 ..." | The firewall is managed by a policy (a club's or company's IT). Ask them to let the port in for this laptop. |
| "A Windows firewall rule blocks port 8080 ..." | The rule isn't HeatCaller's, so HeatCaller leaves it alone. Whoever looks after the laptop can remove it. |
| "The OBS PC hasn't loaded the graphics from this laptop for 30 seconds ..." | Windows on this laptop looks right, but something else is in the way: another firewall, or a Wi-Fi that keeps devices apart. Try a cable between the two PCs. |

HeatCaller can tell the OBS PC has the graphics because that PC asks this laptop for them every second. With OBS on a second PC, **Test the stream** passes its graphics check only once that PC has asked: "The graphics page answers, and the OBS PC is loading it."

#### The OBS PC's own firewall

The OBS PC needs one change too, in the other direction: HeatCaller connects to OBS on that PC's port (4455), so that PC's firewall has to let it in. The OBS PC loading the graphics from this laptop needs nothing there, because Windows lets a PC's own outgoing connections through.

Usually Windows asks on the OBS PC the first time OBS's WebSocket server is turned on. Allow it on private networks, and it's done. If someone pressed **Cancel** instead, Windows blocks it without a word, and the **Camera and OBS** row says "Nothing is answering at 192.168.1.40:4455. On the OBS PC, check OBS is open with Tools > WebSocket Server Settings > Enable WebSocket server ticked. If it is, that PC's firewall is keeping HeatCaller out ...".

HeatCaller can't change another PC, so it hands you the fix:

1. Press **Copy the command for the OBS PC**. HeatCaller copies the command and shows it.
2. On the OBS PC, press **Start**, type `cmd`, and choose **Run as administrator**.
3. Paste the command (right-click), press <kbd>Enter</kbd>, and allow the Windows prompt.

HeatCaller connects by itself once it's through. The command only lets OBS's port in on private and domain networks, so the OBS PC's network has to be **Private** too. Running it twice is safe. For port 4455 it is:

```text
netsh advfirewall firewall delete rule name="OBS WebSocket 4455" & netsh advfirewall firewall add rule name="OBS WebSocket 4455" dir=in action=allow protocol=TCP localport=4455 profile=private,domain
```

### Set up OBS

Press **Set up OBS**, and say yes to "Set up OBS for HeatCaller? This adds a HeatCaller scene collection; your own scenes stay as they are." The row lists each step as it goes. It adds:

- a scene collection called **HeatCaller**, so your own scenes are never touched;
- the scenes **Starting soon**, **Grid**, **Racing**, **Result**, **Between races**, **Be right back** and **That's it for tonight**;
- the camera you picked in **Camera:**, in the four race scenes and behind the card on **Starting soon** (the list follows what OBS can see within a few seconds; **Find cameras** fills it at once). **Be right back** and **That's it for tonight** have no camera, since **Be right back** is for when the camera is the problem;
- HeatCaller's graphics (the look picked in [Graphics](#graphics), **Race night (auto)** unless you pick another) over the camera, at 1920 × 1080, from this laptop's address. They follow the laptop if its network address changes;
- HeatCaller's sound, when **Stream sound** is on, with OBS's **Desktop Audio** and **Mic/Aux** muted in the HeatCaller scenes;
- the picture size and bitrate from **Quality:**, when one is known;
- OBS's **Automatically reconnect**.

It also ticks scene switching and fills in the four scene names (under **Advanced** in this row) with HeatCaller's own scenes. A name you typed stays only if the HeatCaller collection has a scene called that; one meant for a scene in your own collection is changed, since OBS is no longer on that collection. You can press it again at any time. If OBS is streaming something other than tonight's race on YouTube (a test, or a stream started in OBS), **Set up OBS** stops it and carries on. If tonight's stream is out on YouTube, it asks first, since setting up stops the stream for about a minute. It still won't run while OBS is recording. When it stops for any reason, the reason shows on the guide's line ("Stopped: ...") for a minute, as well as on the OBS card.

If OBS is in Advanced output mode, HeatCaller can't set the bitrate, and the row tells you what to set in OBS's **Settings → Output → Streaming**.

### Recording and the camera

**Camera**, at the top of the page, shows the camera's picture, refreshed every few seconds, whichever scene OBS is on. When OBS's **HeatCaller camera** has no camera picked, the **Camera and OBS** light says "OBS has no camera picked, so the stream would show no picture." with **Find cameras**. HeatCaller remembers the camera you pick. Plug a camera in while OBS shows the laptop's own camera, or none, and it goes on the stream by itself within a few seconds, unless you're live.

- **Keep a recording on OBS's PC while it streams** (on by default) records a copy on the streaming PC whenever the stream runs, so a night whose live video failed can still be uploaded later. The line under it says how much disk is free.
- **Switch OBS to Be right back by itself if the camera freezes or goes black while racing** (off by default, under **Advanced**). HeatCaller then puts the race back on by itself once the picture moves again. Either way, the Camera and OBS light goes red when the picture freezes or goes black while you're live, racing or not, with **Restart camera** beside it.

### OBS signed in to YouTube

When OBS is signed in to YouTube with its own account, it makes its own broadcast, so the YouTube Studio page you're looking at gets nothing. **Use the club's stream key instead** (under **Advanced**) opens **Use the club's stream key**: copy the **Stream URL** and **Stream key** from **Go live → Stream** in YouTube Studio and press **Give them to OBS**. HeatCaller keeps neither.

This works only with OBS on the timing laptop: HeatCaller never sends a stream key over the network. On a second PC, in OBS, open **Settings → Stream**, choose **Custom**, and paste them there. When you're signed in and OBS is on a second PC, **Go live** shows the **Server:** and **Stream Key:** in the strip under the main button instead, behind **Show**, with **Copy the server** and **Copy the key**. Paste them into OBS once, then press **Go live** again. OBS keeps them from night to night.

## The Upload row

### Quality and upload

Press **Measure** beside **Upload speed (Mbps):** to measure the venue's upload, or type it from a speed test, and leave **Quality:** on **From the upload speed**, or pick one yourself. You don't have to: when the box is blank, **Go live** and **Set up OBS** measure it first. A measured speed is measured again on a later night, since that may be another venue; a speed you typed stays until you change it. Measuring sends about ten seconds of made-up data to Cloudflare's speed test, and nothing about the club. The line under it says what you'll get, for example "1080p30 at 6000 Kbps (about 2.8 GB an hour)."

| Quality | Bitrate | Upload it needs |
|---|---|---|
| 1080p60 | 9,000 Kbps | about 16.4 Mbps |
| 1080p30 | 6,000 Kbps | about 11 Mbps |
| 720p30 | 3,000 Kbps | about 5.5 Mbps |
| 720p30 1500 | 1,500 Kbps | for a slow upload; expect it to stall |

**From the upload speed** goes up to 1080p30; pick 1080p60 yourself only when the streaming PC encodes on its graphics card. The stream uses about 55% of the upload, so the club's pages and Listen Only still get through. Spectators watching on the same Wi-Fi use some of it too. **Set up OBS** puts the quality into OBS. **Lower the quality** (beside a light that says the upload can't keep up) picks the next one down and puts it into OBS. While OBS is streaming it's only saved: press **Set up OBS** after the stream stops.

## The Sound row

Tick **Stream sound: HeatCaller makes the stream's sound - the announcer, the effects and music that's safe to stream**. HeatCaller then makes a sound of its own for the stream, leveled for YouTube, and **Set up OBS** adds it to OBS. Without it, OBS takes whatever it's set to, which is usually the laptop's whole sound and its microphone: every Windows ding, and an echo of the PA.

The row shows the level, for example "Level -14 LUFS · peak -3 dB · OBS is listening", and how many songs are left off, for example "2 songs won't go on the stream (not marked safe to stream)".

**Only music that's safe to stream goes on the stream.** Recorded music on a live stream sets off YouTube's copyright checks: the stream can be muted or stopped, and repeated strikes can take live streaming away from the channel. HeatCaller's own music is safe. A song you've added plays in the room but stays off the stream until you mark it **Yes** under **Safe to stream** on **Sounds → Music** (see [Music](../announcer/sounds-and-music.md#music)). Mark it Yes only if you have the right to stream it. Your own imaging pieces, effect files and crowd layers also stay off the stream; HeatCaller's own are on it.

### This event is streamed

The page reminds you, at its top, to put a notice on the door and to keep the camera off the pits. **Print the notice**, under that line, opens a page to print, "This event is streamed", saying the club streams tonight's racing and that anyone who'd rather not be on the stream should tell the race director.

## The Drivers' phones row

These are the race video settings that used to be the **Race video (YouTube)** card: **Race video: put each race's moment in the club's YouTube stream on the drivers' pages**, **Show it on the public results too (juniors' races stay on their own night)**, **Lead-in (seconds):**, tonight's stream and **Hide races**.

### Tonight's stream

When the stream starts, a piece appears in the list with the time it started, for example "Piece 1, 7:02 PM - live:". Until then the list says "Nothing streamed tonight yet." With no OBS link and no YouTube sign-in, press **Stream went live now** when the stream starts and **Stream stopped** when it ends.

### Paste the link

When you're not signed in, paste each piece's link into its **YouTube link** box. Any YouTube link works: watch, youtu.be, live or the video id. It saves as you paste. A link HeatCaller can't read says "That isn't a YouTube link HeatCaller can read. Paste the link from YouTube Studio or the watch page."

**Paste the link**, beside the YouTube light, puts the cursor in the box. Until the link is in, the light is amber with "Waiting for tonight's YouTube link.", and after two minutes it says "Paste tonight's YouTube link so drivers can watch live."

HeatCaller asks YouTube about the link at once. If YouTube won't let it play on other sites, the YouTube light says so; fix it in YouTube Studio, then press **Check again**. Phones show the video within about a minute. Drivers with alerts on get **Videos from tonight are up** once.

### When YouTube won't let the video play on other sites

When the video won't play on the club's pages, drivers' phones usually show nothing for it. There's one exception. When you're signed in with **Sign in with YouTube**, HeatCaller asks YouTube whether the video is Unlisted or Public with only **Allow embedding** off. If it is, the video still plays on YouTube itself, so drivers get **Open in YouTube at this race** (and **Open in YouTube** while you're live) in place of **Watch my race**. On a phone it opens the YouTube app at their race. Under the link is the line "This club's videos play on YouTube's own site." While the club's pages show the link, the YouTube light is amber, not red.

With a pasted link and no sign-in, HeatCaller can't tell a Private video from one with embedding off. A Private video's link would open a dead page, so the phones show nothing. Either way, turning on **Allow embedding** brings the player back on the club's pages. Hidden races, juniors' races and the public results setting work the same as with the player.

### When a race opens in the wrong place

Open any race from that piece on a phone and see where it lands. Then use the piece's **-30s / -5s / -1s / +1s / +5s / +30s** buttons. Every race in that piece moves together.

**Lead-in (seconds):** is how long before the green flag each video opens (0 to 30), so drivers see the grid. 10 seconds is the default.

Drivers can say **It opens too early** or **It opens too late** from under the player. It comes to the [Inbox](../race-control/inbox.md), with the [driver requests](driver-requests.md), as **Video in the wrong place**: nudge the piece, then click **Noted**.

### Switching OBS scenes with the race

**Set up OBS** fills this in for you. By hand, under **Advanced** in the **Camera and OBS** row: tick **Switch OBS scenes with the race (the scene names below; a blank one leaves OBS alone)** and type an OBS scene's name, exactly as OBS has it, in any of **Scene for the grid:**, **Scene while racing:**, **Scene for the result:** and **Scene between races:**. The grid scene goes up when a race is staged, the racing scene at the start, the result scene at the checkered flag, and the scene between races once the race is cleared away. Practice and demo races never switch scenes. If you use **Set up OBS**, make your own scenes in the **HeatCaller** scene collection, since that is the one OBS is on.

## Who sees video, and taking it down

- **One sound at a time on a phone.** Tapping **Watch live** or **Watch my race** turns **Listen** off, and tapping **Listen Only** closes the video, since the video's sound carries the announcer a few seconds behind **Listen**. When a phone won't start the video with its sound, it plays muted with **Tap for sound** over its corner; that tap turns **Listen** off too. A video that comes back by itself, when the driver returns to the **Live** tab, plays muted and leaves **Listen** on.

- **Show it on the public results too (juniors' races stay on their own night)** (on by default): every race with video shows it on Results as well as on each driver's night. Off: only on each driver's own night.
- **Juniors' races** (any race with a driver whose profile is marked junior, or with a club rental transponder in it) only ever show on each driver's own night, never on public results. On the stream itself, juniors' names are shortened: see [Junior drivers](../screens/stream-overlays.md#junior-drivers).
- **Hide one race:** click **Hide races**, tick it in **Hide race videos** ("Ticked races show no video on any driver's page. To remove the video itself, edit it on YouTube.") and click **Save**. **Hide a whole piece:** tick its **Hide** box. The link goes from every page at once.
- **Drivers can ask** from under the player: **Ask the club to hide this video**. It comes to the Inbox as **Hide a race video**; **Approve** hides it, after asking first.

Hiding only removes HeatCaller's link. To remove the video itself, edit or delete it in YouTube Studio. Demo races and practice aren't published, so they never get video.

## Troubleshooting

What each light says when it isn't green, and what to do.

**Camera and OBS**

| It says | Do this |
|---|---|
| "Getting ready to look for OBS on ..." | Nothing: it turns to "Connecting to OBS on ..." by itself in a moment. |
| "OBS refused the password." | In OBS, **Tools → WebSocket Server Settings → Show Connect Info**, copy the **Server Password**, and paste it into **Server Password:** under **Advanced** in the **Camera and OBS** row (**Paste the password** opens it with the keyboard there), then press **Use this OBS**. On this laptop, tick **Find OBS on this laptop by itself**. |
| "OBS isn't open on this laptop." | Press **Start OBS**. |
| "The stream goes out through ExpressVPN. If YouTube stutters or gets no picture, turn the VPN off for race night." | Said once, when you press **Go live** or **Test the stream** with a VPN connected. A VPN adds a stop on the way to YouTube and often slows the upload. Turn it off for race night if the stream has trouble. |
| "OBS isn't installed on this laptop." | Press **Get OBS**, install it, then press **Start OBS**. |
| "Nothing is answering at ... OBS normally uses 4455." | Press **Use 4455**, or check the port in OBS. |
| "Nothing is answering at ... Is OBS open ...?" | Open OBS, and tick **Enable WebSocket server** in **Tools → WebSocket Server Settings**. |
| "The PC at ... is there, but OBS's WebSocket server is off." | Tick **Enable WebSocket server** in OBS. |
| "HeatCaller can't reach ... at all." | Check the address, and that both PCs are on the same network (a cable or travel router helps). |
| "This OBS ... is too old." | Update OBS to version 28 or later. |
| "The phone pages server is off ..." | Press **Start it**. |
| "The camera ... isn't plugged in, or Windows can't see it." | Plug the camera back in. When OBS can see another camera, the light also offers **Find cameras**, which puts that camera on the stream until yours is back. |
| "The camera picture has frozen." or "The camera picture is black." | Check the camera's cable and cover, or press **Restart camera**. |
| "OBS isn't giving HeatCaller a picture from the camera." | Check the camera is plugged in, or press **Restart camera**. |
| "... Elgato Studio is using the camera: close it, then press Restart camera." | Most webcams work with one app at a time. Close the app it names, including from the tray, then press **Restart camera**. |
| "... Microsoft Teams may be using it: if the picture doesn't come back, close that app, then press Restart camera." | That app has a camera open, but maybe not this one. HeatCaller still restarts the camera by itself. If the picture stays black, close the app, then press **Restart camera**. |
| "Restarting the camera didn't finish: OBS may have the camera turned off. ..." | Press **Restart camera** again, or turn the camera on in OBS. |
| The **Camera** card says "No picture from OBS". | OBS has stopped giving a picture of the camera. The light beside it says why. |
| "This laptop is struggling to stream and time at once ..." | Press **Lower the quality**, or stream from a second PC. |
| "... is connected. Press Set up OBS ..." | Press **Set up OBS**. |

**Sound**

| It says | Do this |
|---|---|
| "OBS takes this laptop's whole sound ..." | Tick **Stream sound** in the **Sound** row and press **Set up OBS**. |
| "The stream has had no sound for ... seconds while racing." | Check the **Sound** row's level line and that OBS is listening. |
| "OBS isn't taking HeatCaller's sound, so the stream is going out without it. ..." | OBS is streaming but isn't asking the laptop for the sound. In OBS, check the **HeatCaller sound** source. Once the stream has stopped, press **Set up OBS**. |

**Upload**

| It says | Do this |
|---|---|
| "OBS makes its own broadcast when it's signed in to YouTube ..." | Press **Use the club's stream key instead**. |
| "OBS lost YouTube and is reconnecting." | Wait; OBS reconnects by itself. Check the venue's internet. |
| "OBS lost YouTube, tried again, and gave up ..." | Check the venue's internet, then press **Go live**. |
| "The upload can't keep up with the stream." | Press **Lower the quality**. |

**YouTube**

| It says | Do this |
|---|---|
| "YouTube won't let this video play on other sites, so drivers' phones show Open in YouTube at this race instead." | Drivers can still watch on YouTube. To get the player back on the club's pages, turn on **Allow embedding** in the stream's settings in YouTube Studio, then press **Check again**. |
| "YouTube won't let this video play on other sites." | In YouTube Studio, check the stream is Unlisted or Public and **Allow embedding** is on, then press **Check again**. If they already are, the channel may not be allowed to embed live video yet: see **YouTube Studio → Settings → Channel → Feature eligibility**. |
| "Paste tonight's YouTube link so drivers can watch live." | Press **Paste the link** and paste it. |
| "YouTube isn't getting anything from OBS." | OBS is sending to another stream key or broadcast. Check OBS's **Settings → Stream**, or look under **Content → Live** in YouTube Studio. |
| "YouTube is getting a poor picture." | Press **Lower the quality**. |
| "YouTube says HeatCaller has made too many requests today." | Once the stream has started, press **Paste the link** and paste tonight's link. If the light says the link is in already, there is nothing to do. After the stream has ended, a piece still without its link gets **Paste the link** in the **Drivers' phones** row. |
| "YouTube ended tonight's broadcast at ..., though OBS is still sending ..." | YouTube stopped the broadcast by itself (it does when it gets nothing for a while). Viewers and phones get the ended video, from its start. Press **Go live**: it makes a new broadcast while OBS keeps sending, and phones get the new one. HeatCaller asks YouTube about this once a minute while you're signed in. |
| "Live streaming isn't turned on for this channel yet." | Turn it on in YouTube Studio; it can take a day. |
| "Sign in to YouTube again." | Press **Sign in with YouTube**. |
| "HeatCaller couldn't ask YouTube about this video just now." | It tries again by itself, or press **Check again**. |

**Drivers' phones: races lined up with the video**

| It says | Do this |
|---|---|
| "The video is using all the upload ..." | Press **Lower the quality**. Timing on phones runs late while the upload is full. |
| "One piece of tonight's stream has no YouTube link." | Press **Paste the link**. |

**Drivers' phones**

| It says | Do this |
|---|---|
| "Online publishing is off ..." | Press **Open Club Website** and turn publishing on. |
| "Phones will see it within a minute ..." | Wait a minute: HeatCaller asks the club's pages again by itself. |
| "Phones show Open in YouTube, not the player ..." | YouTube won't let the video play on other sites. See the YouTube light. |

**Other things**

- **OBS keeps popping up "WebSocket Authentication Failure".** HeatCaller stops trying once OBS refuses the password, so this ends when the light goes red. Fix the password as above.
- **The race has no video button.** The race was outside the stream piece: the stream started after the green or stopped before the end.
- **Races open early or late.** Without sign-in, check YouTube Studio's Auto-start is on. Then nudge the piece.
