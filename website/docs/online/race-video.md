# Stream your race night

The **Stream** page puts the night on your club's YouTube channel and each race on the drivers' phones. A driver taps **Watch my race** on their night and the video opens at their grid, with a button for each lap and one for their best. Parents at home watch live on the **Live** page, with the timing board under the video.

Everything for the stream is on this one page: the camera and OBS, the sound, YouTube, tonight's stream and who sees video. Six lights say how far the picture gets, and when one isn't green, the page says what to do and gives you the button that does it.

The video stays on your club's own YouTube channel. The online relay never stores or sends video: it only knows where each race starts in your stream.

<!-- screenshot: Stream page with every light green, the tiles reading LIVE, and the signal path lit to the phones -->

## Before you start

- **OBS Studio 28 or later**, on the timing laptop or on a second PC. Both work. For the steadiest timing we recommend a second PC for streaming, because encoding video takes a lot of a laptop's power.
- **A YouTube channel the club owns**, with live streaming turned on. YouTube can take a day to turn it on for a new channel. Use a Brand Account with more than one manager, not one person's own channel.
- **Upload speed at the track.** HeatCaller measures it at the venue the first time you press **Go live** or **Set up OBS**, in about ten seconds. The stream uses about half the upload, so the club's pages still get through (see [Quality and upload](#quality-and-upload)).
- **Online publishing working.** See [Setting up the Club Website page](setup.md).
- **The phone pages server running** on the **Local Screens** page. OBS gets HeatCaller's graphics and sound from it.

## Turn it on

With OBS on the timing laptop and the club signed in to YouTube, there's one button to press:

1. Open the **Stream** page. It's in the sidebar after **Local Screens**.
2. On the **YouTube** card, press **Sign in with YouTube** (once; it stays signed in on this laptop).
3. Press **Go live**.

**Go live** turns on race video, starts the phone pages server, starts OBS, sets OBS up, picks the camera, makes tonight's YouTube broadcast, gives OBS the stream key and starts the stream, skipping anything already done. The **Tonight's stream: going live** card says each step as it goes. It stops only for something you have to do, says what in a box, and keeps what it's done: do it, then press **Go live** again. See [What Go live does](#what-go-live-does).

To set it up by hand, or with OBS on a second PC:

1. Open the **Stream** page.
2. On the **Race video (YouTube)** card at the bottom, tick **Race video: put each race's moment in the club's YouTube stream on the drivers' pages**.
3. Open OBS. In OBS, open **Tools → WebSocket Server Settings** and tick **Enable WebSocket server**.
4. Tell HeatCaller where OBS is, on the **OBS** card (see [The OBS card](#the-obs-card)).
5. On the **OBS** card, check **Camera:** shows the camera (HeatCaller picks it when there's only one; otherwise press **Find cameras** and pick it), leave **Upload speed (Mbps):** blank (HeatCaller measures it) or press **Measure**, and press **Set up OBS**.
6. Choose how you'll go live: sign in to YouTube once, or paste one link a night (see [The YouTube card](#the-youtube-card)).
7. Before doors open, press **Test the stream**.

The **Race video (YouTube)** card used to be on the **Club Website** page. That page now has a short card in its place with **Open the Stream page**.

## The page, top to bottom

**The tiles** sum up the night:

| Tile | What it shows |
|---|---|
| **On air** | **Off** (race video is off), **Not live**, **Testing**, **LIVE** or **Reconnecting**. |
| **Live for** | How long tonight's stream has been live. |
| **Upload** | What OBS is sending, for example "9,000 kbps". |
| **Drivers** | **On phones** once drivers' phones show the video. When you're signed in to YouTube it's called **Watching** and shows how many people are watching. |

**Tonight's stream** shows the signal path: six links from the camera to drivers' phones, lit as far as the signal gets. Under it is one line about the worst link, what to do, and a button that does it. When everything works it says "Everything's working", and before you go live, "Ready". Then come **Go live**, **Test the stream**, **Stop** and **Be right back**.

When OBS is on the timing laptop, a line says so: "OBS is on this laptop. That works; for the steadiest timing we recommend a second PC for streaming."

**Every link** lists the six links in words, each with its own button when it needs one.

Under those come the cards: **Tonight's stream: going live** (it appears when there's something to say), **YouTube**, **OBS**, **Sound** and **Race video (YouTube)**.

On **Race Control**, the Next Up bar has a **STREAM** block with the worst light's words in its color, or "All good". Click it to open the **Stream** page. The **Ready to race** checklist has a line for the stream too: "test the stream (Stream page)" until **Test the stream** has passed tonight.

## The six links

Each link is green when it works, amber when something needs a look, red when the picture stops there, and gray when it isn't in use yet.

| Link | Green looks like | What it watches |
|---|---|---|
| **Camera and OBS** | "OBS 31.0 on this laptop · HeatCaller scenes set up · Facecam 4K, picture moving" | HeatCaller can reach OBS, OBS is set up, the phone pages server is on, and the camera picture is moving. |
| **Sound** | "HeatCaller's stream sound" | The stream's sound comes from HeatCaller, and isn't silent while racing. |
| **OBS to YouTube** | "Sending 9,000 kbps to YouTube" | OBS is streaming, and the upload keeps up. |
| **YouTube** | "Live, plays on other sites · video 6ZkW…" | Tonight's video is known, and YouTube lets it play on the club's pages. |
| **HeatCaller** | "Tonight's stream since 7:23 PM" | HeatCaller knows when the stream started, so it can line each race up in the video. |
| **Drivers' phones** | "Watch live is showing · checked 20 s ago" | The club's pages are showing the video. HeatCaller asks them itself. |

When a light is amber or red, its sentence says what's wrong. See [Troubleshooting](#troubleshooting) for each one.

## Go live, Test the stream, Stop

### Test the stream

Press **Test the stream** before doors open. It runs the whole chain for up to two minutes and ticks each check as it passes:

1. OBS is connected.
2. OBS is sending a picture. If **Start and stop OBS's stream with Go live** is ticked, the test starts OBS's stream itself; otherwise press **Start Streaming** in OBS.
3. The graphics page answers.
4. The stream sound answers (when **Stream sound** is on).
5. YouTube Studio shows the picture. Look in YouTube Studio, then tick **YouTube Studio shows the picture**.
6. YouTube lets the video play on drivers' phones. This needs tonight's link in the piece (see [Paste the link](#paste-the-link)).
    <!-- TODO: confirm how the test's piece gets its video when signed in to YouTube without pressing Go live -->
7. The club's pages are showing it. **Your phone:** gives a link with **Copy**: open it on your phone to watch it play.

The first check that fails says why, and the test stops there. A pass says "Stream tested at 6:40 PM", and the **Ready to race** line ticks itself.

While the test runs, drivers' phones don't see the stream: only your own link does. If tonight's stream is already live with its link, HeatCaller asks first, because testing hides it from phones for up to two minutes. If the test started OBS, it stops OBS again at the end.

### Go live

Press **Go live** when you're ready. OBS switches to its **Starting soon** scene, and then:

- **Signed in to YouTube:** HeatCaller makes tonight's broadcast with your settings, gives OBS the club's stream key, and starts OBS's stream. YouTube goes live a few seconds after OBS starts sending, and the piece takes the video by itself. Nothing is pasted.
- **Not signed in:** HeatCaller starts OBS's stream. When YouTube Studio shows the stream, paste its link into tonight's piece on the **Race video (YouTube)** card.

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
| The upload speed | Measured, in about ten seconds, when **Upload speed (Mbps):** is blank or was measured on an earlier night, and no quality is picked. A speed you typed is kept. If OBS was set up before, the new quality goes into it. Not while OBS is streaming. |
| Set up OBS | Run without its usual question, when HeatCaller's scenes aren't in use yet. If the upload couldn't be measured and no quality is picked, it streams at 720p30 and says so. Not while OBS is already streaming or recording. |
| The camera | When OBS's **HeatCaller camera** has no camera in it, HeatCaller picks the one it's saved, or the only real camera (never a virtual one, and a plug-in camera before the laptop's own). |

It stops, and says why in a box, when:

- OBS isn't installed (press **Get OBS** on the **OBS** card).
- OBS opened but didn't answer: check **Tools → WebSocket Server Settings → Enable WebSocket server** in OBS, and answer Windows if it asks about OBS and the network.
- There's more than one camera and none picked yet: pick it in **Camera:** on the **OBS** card.
- OBS can't see a camera: plug it in, and close any app showing its picture (a camera usually sends its picture to one app at a time).
- YouTube says no (signed out, live streaming not turned on, or the day's allowance used up).

Pressing **Go live** again carries on from where it stopped. Nothing is made twice: there's one broadcast a night and one club stream key.

With OBS on a second PC, start OBS there yourself; **Go live** then shows the stream key to paste, as before.

### Be right back

**Be right back** puts OBS on its **Be right back** scene. The button then reads **Back to the race**; press it to go back to the race scene. It needs **Set up OBS** first.

### Stop

**Stop** asks "Stop tonight's stream?". OBS shows **That's it for tonight** for five seconds, then:

- signed in, HeatCaller ends tonight's broadcast on YouTube;
- with **Start and stop OBS's stream with Go live** ticked, it stops OBS's stream. Otherwise it tells you to press **Stop Streaming** in OBS (and, when you're not signed in, to end the stream in YouTube Studio).

Then come the chapters: a list of the night's races with their times in the video, and the club's results link. Signed in, HeatCaller writes them into the video's description on YouTube. Otherwise press **Copy chapters** on the **Tonight's stream: going live** card and paste them into the video's description in YouTube Studio.

YouTube doesn't keep a live stream longer than 12 hours. On a long day, stop and start between sessions: each run becomes its own piece, with its own link.

## The YouTube card

There are two ways to run YouTube, and both work fully.

### Sign in once

Press **Sign in with YouTube**. Your browser opens at Google's sign-in; come back to HeatCaller when it says so. The card then says which channel and which laptop, for example "Signed in as Thunder Valley RC on RACE-LAPTOP."

Signed in, **Go live** makes the broadcast, gives OBS the stream key and knows the moment YouTube went live, so races line up from YouTube's own start without a nudge. The sign-in stays on this laptop and is never sent to the relay.

- **Switch channel** signs in again, for a different channel or Brand Account.
- **Sign out** removes the sign-in from this laptop.
- **Schedule tonight's stream** puts tonight's broadcast on the channel as Upcoming, from the first race (or an hour from now). **Go live** then uses it.
- Signing in on a second laptop may sign the first one out of YouTube. A new laptop needs its own sign-in.

These settings apply to the broadcasts HeatCaller makes:

| Setting | What it does | Default |
|---|---|---|
| **Latency:** | **Ultra-low** keeps the video a few seconds behind the timing. **Low** is steadier on a slow upload. It's the same choice as the Ultra-low tick on the **Race video (YouTube)** card. | Ultra-low |
| **Who can watch:** | **Unlisted (only people with the link)** or **Public**. | Unlisted |
| **Made for kids (YouTube's own setting; turns comments and some features off)** | YouTube's own setting. The video still plays on the club's pages. | Off |
| **Start and stop OBS's stream with Go live** | Lets **Go live**, **Stop** and **Test the stream** press Start and Stop in OBS. Off: Go live makes the broadcast and you press **Start Streaming** in OBS; Stop ends the broadcast and leaves OBS streaming. | On |

**Advanced** is only for a club with its own Google Cloud project: **Client id:**, **Client secret:** or **Client file:**, then **Save the sign-in details**. Leave them blank to use HeatCaller's own.

If the card says "Sign in with YouTube isn't set up on this laptop yet", paste tonight's link by hand instead.

### Paste one link, no sign-in

If you'd rather not sign in, go live in YouTube Studio and paste one link a night. In YouTube Studio, on the stream's settings:

1. Turn on **Auto-start** and **Auto-stop**. The video's start is when YouTube goes live, so with Auto-start it matches when OBS starts sending. Without it, every race opens early.
2. Set **Stream latency** to **Ultra-low latency**, and tick **We stream with YouTube's Ultra-low latency (Live tells phones the video is a few seconds behind, not about 20)** on the **Race video (YouTube)** card.
3. Keep **Allow embedding** on. Without it the video won't play on the club's pages.
4. Pick **Unlisted** or **Public**. HeatCaller only decides where it *shows* the link: anyone with a Public or Unlisted video's link can watch it. If you show video on drivers' own nights only, use Unlisted.
5. Copy the **Stream key** into OBS (**Settings → Stream**). If OBS is signed in to YouTube with its own account, see [Use the club's stream key instead](#obs-signed-in-to-youtube).

Then [paste the link](#paste-the-link) when the stream is live.

### Live chat

Turn live chat off for each stream in YouTube Studio. HeatCaller can't do that for you, and the card reminds you.

## The OBS card

The card's first line says where HeatCaller looks for OBS, for example "OBS on: this laptop · OBS 31.0 connected · HeatCaller scenes set up".

### OBS on this laptop

Leave **Find OBS on this laptop by itself (the port and password from OBS's own settings)** ticked (the default). HeatCaller reads OBS's port and password from OBS's own settings, so there's nothing to type. If the password changes in OBS, HeatCaller reads it again.

If OBS isn't open, the **Camera and OBS** light and the **OBS** card say "OBS isn't open on this laptop." Press **Start OBS** (on the card, or beside the light), or just press **Set up OBS**, which starts OBS first: HeatCaller starts it and connects as soon as it opens, usually within ten seconds. Tick **Start OBS with HeatCaller (when OBS is on this laptop)** to have OBS open whenever HeatCaller does, with race video on. It's off until you tick it. If OBS isn't installed, the light says so and **Get OBS** opens obsproject.com.

### OBS on a second PC

1. In OBS on the streaming PC, open **Tools → WebSocket Server Settings** and press **Show Connect Info**.
2. Copy what it shows into **Paste OBS's connect info:**, or type its three fields into **Server IP:**, **Server Port:** and **Server Password:**.
3. Press **Use this OBS**. The card says "HeatCaller now looks for OBS at 192.168.1.40:4455."

Both PCs must be on the same network. Guest Wi-Fi often keeps devices apart: an Ethernet cable or a small travel router fixes that. If Windows treats the Wi-Fi as Public, it blocks the other PC; change it to Private in Windows **Settings → Network**.

The address, port and password are also on the **Race video (YouTube)** card, as **OBS on:**, **Port:** and **OBS password:**.

### Set up OBS

Press **Set up OBS**, and say yes to "Set up OBS for HeatCaller? This adds a HeatCaller scene collection; your own scenes stay as they are." The card lists each step as it goes. It adds:

- a scene collection called **HeatCaller**, so your own scenes are never touched;
- the scenes **Starting soon**, **Grid**, **Racing**, **Result**, **Between races**, **Be right back** and **That's it for tonight**;
- the camera you picked in **Camera:**, in the four race scenes and behind the card on **Starting soon** (press **Find cameras** to fill the list from what OBS can see). **Be right back** and **That's it for tonight** have no camera, since **Be right back** is for when the camera is the problem;
- HeatCaller's graphics (the **Race night (auto)** overlay) over the camera, at 1920 × 1080, from this laptop's address. They follow the laptop if its network address changes;
- HeatCaller's sound, when **Stream sound** is on, with OBS's **Desktop Audio** and **Mic/Aux** muted in the HeatCaller scenes;
- the picture size and bitrate from **Quality:**, when one is known;
- OBS's **Automatically reconnect**.

It also ticks scene switching on the **Race video (YouTube)** card and fills in the four scene names. You can press it again at any time, but not while OBS is streaming or recording.

If OBS is in Advanced output mode, HeatCaller can't set the bitrate, and the card tells you what to set in OBS's **Settings → Output → Streaming**.

### Quality and upload

Press **Measure** beside **Upload speed (Mbps):** to measure the venue's upload, or type it from a speed test, and leave **Quality:** on **From the upload speed**, or pick one yourself. You don't have to: when the box is blank, **Go live** and **Set up OBS** measure it first. A measured speed is measured again on a later night, since that may be another venue; a speed you typed stays until you change it. Measuring sends about ten seconds of made-up data to Cloudflare's speed test, and nothing about the club. The line under it says what you'll get, for example "1080p30 at 6000 Kbps (about 2.8 GB an hour)."

| Quality | Bitrate | Upload it needs |
|---|---|---|
| 1080p60 | 9,000 Kbps | about 16.4 Mbps |
| 1080p30 | 6,000 Kbps | about 11 Mbps |
| 720p30 | 3,000 Kbps | about 5.5 Mbps |
| 720p30 1500 | 1,500 Kbps | for a slow upload; expect it to stall |

**From the upload speed** goes up to 1080p30; pick 1080p60 yourself only when the streaming PC encodes on its graphics card. The stream uses about 55% of the upload, so the club's pages and Listen Live still get through. Spectators watching on the same Wi-Fi use some of it too. **Set up OBS** puts the quality into OBS. **Lower the quality** (beside a light that says the upload can't keep up) picks the next one down and puts it into OBS. While OBS is streaming it's only saved: press **Set up OBS** after the stream stops.

### Recording and the camera

**What the camera sees:** shows the camera's picture, refreshed every few seconds, whichever scene OBS is on. It's the place to check the shot before the first race. When OBS's **HeatCaller camera** has no camera picked, the **Camera and OBS** light says "OBS has no camera picked, so the stream would show no picture." with **Find cameras**. HeatCaller remembers the camera you pick.

- **Keep a recording on OBS's PC while it streams** (on by default) records a copy on the streaming PC whenever the stream runs, so a night whose live video failed can still be uploaded later. The line under it says how much disk is free.
- **Switch OBS to Be right back by itself if the camera freezes or goes black while racing** (off by default). Either way, the Camera and OBS light goes red when the picture freezes or goes black, with **Restart camera** beside it.

### OBS signed in to YouTube

When OBS is signed in to YouTube with its own account, it makes its own broadcast, so the YouTube Studio page you're looking at gets nothing. **Use the club's stream key instead** opens **Use the club's stream key**: copy the **Stream URL** and **Stream key** from **Go live → Stream** in YouTube Studio and press **Give them to OBS**. HeatCaller keeps neither.

This works only with OBS on the timing laptop: HeatCaller never sends a stream key over the network. On a second PC, in OBS, open **Settings → Stream**, choose **Custom**, and paste them there. When you're signed in and OBS is on a second PC, **Go live** shows the **Server:** and **Stream Key:** on the **Tonight's stream: going live** card instead, behind **Show**, with **Copy the server** and **Copy the key**. Paste them into OBS once, then press **Go live** again. OBS keeps them from night to night.

## The Sound card

Tick **Stream sound: HeatCaller makes the stream's sound - the announcer, the effects and music that's safe to stream**. HeatCaller then makes a sound of its own for the stream, levelled for YouTube, and **Set up OBS** adds it to OBS. Without it, OBS takes whatever it's set to, which is usually the laptop's whole sound and its microphone: every Windows ding, and an echo of the PA.

The card shows the level, for example "Level -14 LUFS · peak -3 dB · OBS is listening", and how many songs are left off, for example "2 songs won't go on the stream (not marked safe to stream)".

**Only music that's safe to stream goes on the stream.** Recorded music on a live stream sets off YouTube's copyright checks: the stream can be muted or stopped, and repeated strikes can take live streaming away from the channel. HeatCaller's own music is safe. A song you've added plays in the room but stays off the stream until you mark it **Yes** under **Safe to stream** on **Sounds → Music** (see [Music](../announcer/sounds-and-music.md#music)). Mark it Yes only if you have the right to stream it. Your own imaging pieces, effect files and crowd layers also stay off the stream; HeatCaller's own are on it.

### This event is streamed

The card reminds you to put a notice on the door and to keep the camera off the pits. **Print the notice** opens a page to print, "This event is streamed", saying the club streams tonight's racing and that anyone who'd rather not be on the stream should tell the race director.

## The Race video (YouTube) card

### Tonight's stream

When the stream starts, a piece appears in the list with the time it started, for example "Piece 1, 7:02 PM - live:". Until then the list says "Nothing streamed tonight yet." With no OBS link, press **Stream went live now** when the stream starts and **Stream stopped** when it ends.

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

**Set up OBS** fills this in for you. By hand: tick **Switch OBS scenes with the race (the scene names below; a blank one leaves OBS alone)** and type an OBS scene's name, exactly as OBS has it, in any of **Scene for the grid:**, **Scene while racing:**, **Scene for the result:** and **Scene between races:**. The grid scene goes up when a race is staged, the racing scene at the start, the result scene at the checkered flag, and the scene between races once the race is cleared away. Practice and demo races never switch scenes.

## Who sees video, and taking it down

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
| "HeatCaller isn't watching OBS." | Say where OBS is on the **OBS** card. |
| "OBS refused the password." | In OBS, **Tools → WebSocket Server Settings → Show Connect Info**, copy the **Server Password**, and paste it into **Server Password:** on the **OBS** card, then press **Use this OBS**. On this laptop, tick **Find OBS on this laptop by itself**. |
| "OBS isn't open on this laptop." | Press **Start OBS**. |
| "OBS isn't installed on this laptop." | Press **Get OBS**, install it, then press **Start OBS**. |
| "Nothing is answering at ... OBS normally uses 4455." | Press **Use 4455**, or check the port in OBS. |
| "Nothing is answering at ... Is OBS open ...?" | Open OBS, and tick **Enable WebSocket server** in **Tools → WebSocket Server Settings**. |
| "The PC at ... is there, but OBS's WebSocket server is off." | Tick **Enable WebSocket server** in OBS. |
| "HeatCaller can't reach ... at all." | Check the address, and that both PCs are on the same network (a cable or travel router helps). |
| "This OBS ... is too old." | Update OBS to version 28 or later. |
| "The phone pages server is off ..." | Press **Start it**. |
| "The camera picture has frozen." or "The camera picture is black." | Check the camera's cable and cover, or press **Restart camera**. |
| "This laptop is struggling to stream and time at once ..." | Press **Lower the quality**, or stream from a second PC. |
| "... is connected. Press Set up OBS ..." | Press **Set up OBS**. |

**Sound**

| It says | Do this |
|---|---|
| "OBS takes this laptop's whole sound ..." | Tick **Stream sound** on the **Sound** card and press **Set up OBS**. |
| "The stream has had no sound for ... seconds while racing." | Check the Sound card's level line and that OBS is listening. |

**OBS to YouTube**

| It says | Do this |
|---|---|
| "OBS makes its own broadcast when it's signed in to YouTube ..." | Press **Use the club's stream key instead**. |
| "OBS lost YouTube and is reconnecting." | Wait; OBS reconnects by itself. Check the venue's internet. |
| "The upload can't keep up with the stream." | Press **Lower the quality**. |

**YouTube**

| It says | Do this |
|---|---|
| "YouTube won't let this video play on other sites, so drivers' phones show Open in YouTube at this race instead." | Drivers can still watch on YouTube. To get the player back on the club's pages, turn on **Allow embedding** in the stream's settings in YouTube Studio, then press **Check again**. |
| "YouTube won't let this video play on other sites." | In YouTube Studio, check the stream is Unlisted or Public and **Allow embedding** is on, then press **Check again**. If they already are, the channel may not be allowed to embed live video yet: see **YouTube Studio → Settings → Channel → Feature eligibility**. |
| "Paste tonight's YouTube link so drivers can watch live." | Press **Paste the link** and paste it. |
| "YouTube isn't getting anything from OBS." | OBS is sending to another stream key or broadcast. Check OBS's **Settings → Stream**, or look under **Content → Live** in YouTube Studio. |
| "YouTube is getting a poor picture." | Press **Lower the quality**. |
| "YouTube says HeatCaller has made too many requests today." | Paste tonight's link by hand. |
| "Live streaming isn't turned on for this channel yet." | Turn it on in YouTube Studio; it can take a day. |
| "Sign in to YouTube again." | Press **Sign in with YouTube**. |
| "HeatCaller couldn't ask YouTube about this video just now." | It tries again by itself, or press **Check again**. |

**HeatCaller**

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
