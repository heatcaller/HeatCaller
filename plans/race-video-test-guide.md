# Testing race video

*16 November 2026, rewritten 28 November 2026 for the Stream page.* The 13 hand steps this guide had (YouTube Studio, Camera Hub, OBS settings, the overlay source, the Race video card) are gone: the **Stream** page does them. The user guide's page is `website/docs/online/race-video.md` ("Stream your race night").

## The test

1. Open OBS and tick **Tools → WebSocket Server Settings → Enable WebSocket server**.
2. In HeatCaller, start the phone pages server on **Local Screens**.
3. Open the **Stream** page. On the **Race video (YouTube)** card at the bottom, tick **Race video**.
4. On the **OBS** card, pick the camera (**Find cameras**), type the upload speed, and press **Set up OBS**.
5. Press **Test the stream**. Tick **YouTube Studio shows the picture** when it does, and paste tonight's link into the piece if you aren't signed in to YouTube.
6. When the last check passes, open the **Your phone:** link on your phone and check the video plays.

## Then a real race, with the phone

Use a real heat with the simulated decoder (**Connection → Source: Simulated - rehearse without a decoder**), not Demo Mode or practice: demo races aren't published, so they never get a video button.

1. Press **Go live**. If you aren't signed in to YouTube, paste the link into the piece when YouTube Studio shows the stream. Wait for the **Drivers' phones** light to go green.
2. On the phone, open the club's **Live** page. **Watch live** should be on the flag bar. Tap it: the player docks at the top, **–** shrinks it, **✕** closes it, the note says the video is "a few seconds behind", and Listen turns itself off.
3. Run the heat to the checkered flag, with the camera on a screen showing the race clock so you can check the timing later.
4. Wait about 30 seconds, then press **Stop**. The docked player should say **The stream has stopped** and offer **Watch the last race**.
5. After YouTube has processed the video, open **Results**, pick the race and tap **▶ Watch this race**. It should open about 10 seconds before the green and stop just after the flag. Tap a few laps and **★ best**; each should jump there. **Open in YouTube** should open the YouTube app at the race.
6. If it opens in the wrong place, use the piece's **±1s / ±5s / ±30s** on the Race video card and check again.
7. Signed in as a driver who raced, **Watch my race** should be on **Me → my night**.

## Check before you trust it

- **Upload:** the **Quality:** line on the OBS card says what upload each quality needs (1080p60 at 9 Mbps needs about 16 Mbps up). If the OBS to YouTube light says the upload can't keep up, press **Lower the quality**.
- **Laptop load (same PC):** the Camera and OBS light turns amber if OBS skips frames. Also watch whether the race clock or the laps stutter while you stream. That's why a second PC is recommended.
- Drivers' phones mostly play YouTube at 480p–720p anyway. 1080p60 mainly helps people watching on a computer or TV.

## If something goes wrong

Each of the six lights says what's wrong and has the button that fixes it. A few things the lights can't see:

- **Error 153:** this only happens when you open the embed address directly in a browser. It isn't a bug; the player works on the relay pages.
- **The race has no button at all:** the race was outside the stream piece. The stream started after the green flag or stopped before the end.
- **The phone shows the old pages:** the relay needs a deploy.

## Afterwards

The test race goes onto your club's real results. Use **Hide races** on the Race video card to take its video off, or delete the race from Race History.
