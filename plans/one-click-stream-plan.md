# One-click streaming plan

29 Nov 2026. Asher, after OBS showed no picture: "setting up the video, after signing into google, should be a one click experience. what will it take to do that?"

The one click is **Go live** on the **Stream** page. After **Sign in with YouTube**, pressing it once should get from "nothing open" to "live on YouTube, with the camera and graphics, and phones showing it", or stop at the first thing only a person can do, saying exactly what that is.

## 1. Where it stands (what happened on 29 Nov)

Asher's morning, in order:

| What he did | What happened | Why |
|---|---|---|
| Opened HeatCaller, OBS closed | Had to open OBS himself, then wait | The OBS link had backed off to 30 s. Fixed by #376 (Start OBS) and #379 (on the card). |
| Pressed **Set up OBS** | It worked, but the camera source was empty | The **Camera:** box was blank, and Set up OBS adds the camera source with no camera rather than picking one or saying so. |
| Light went green | "HeatCaller scenes set up" | The light never looks at whether the camera source has a camera. |
| Picked the Facecam | OBS still showed nothing | OBS was on **Starting soon**, which has no camera; only the race scenes do. Nothing on the Stream page shows what the camera sees. |
| **Go live** (not yet pressed) | Would push the key, make the broadcast, start OBS | Only once OBS is open, connected and set up; otherwise it says "Now press Start Streaming in OBS" or refuses. |

So the parts exist; what's missing is the joining up, and two blind spots (the camera, and seeing it).

## 2. What one click has to do

Go live, signed in, OBS on this laptop, runs these in order and skips any that are already true:

| # | Step | Done by | Today |
|---|---|---|---|
| G1 | Race video on | sets `VideoEnabled` | refuses: "Turn on Race video first" |
| G2 | Phone pages server running (OBS's graphics and sound come from it) | `StartServerFromElsewhere` | refuses in Set up OBS |
| G3 | OBS open and connected | Start OBS + wait, up to 45 s | refuses / "press Start Streaming in OBS" |
| G4 | OBS set up (HeatCaller's collection, current) | Set up OBS without its question | separate button, asks first |
| G5 | A camera in HeatCaller's camera source | the saved camera, or the only real one | blank: no picture, green light |
| G6 | YouTube's stream and key, key into OBS | existing (S5.2) | works |
| G7 | Tonight's broadcast | existing (S5.3) | works |
| G8 | OBS starts streaming | existing (decision 3) | works |
| G4a | OBS already streaming or recording: left alone (not set up, camera not touched, since either would drop the stream), and Go live carries on with YouTube | the flow | refused |
| G9 | OBS on the right scene | Starting soon (P8); the race's scene once a race is staged | works, but the director can't see the camera on Starting soon |

The question Set up OBS asks ("Set up OBS for HeatCaller? ...") isn't asked inside Go live: pressing Go live is the yes, and the Going live card says what it did. Set up OBS on its own still asks.

### Stops (things only a person can do)

Go live stops at the first of these, says it in the Going live card and in a box, and leaves every step already done in place, so pressing Go live again carries on from there:

- OBS isn't installed ("Get OBS").
- OBS opened but didn't answer in 45 s (WebSocket server off, or a Windows firewall question on screen).
- More than one real camera and none chosen yet ("Pick the camera on the OBS card").
- OBS can't see any camera.
- YouTube: signed out, live streaming not enabled on the channel, quota (existing words).
- OBS on a second PC: the key is shown, not sent (N4, unchanged).

## 3. The camera (G5, and what Asher hit)

- **C1 Pick it by itself.** A pure rule `CameraPick.Choose(cameras, saved)`: the saved camera when OBS still lists it; otherwise drop virtual cameras (OBS Virtual Camera, NDI, Snap, Elgato Virtual, "Virtual" in the name), then if one is left take it; if several, drop the laptop's own (Integrated, Built-in, "HD Webcam", "HP", "FaceTime", IR); if one is left take it; else none (ask).
- **C2 Remember it.** `AppSettings.StreamCameraDeviceId` and `StreamCameraName`, saved when picked (by hand or by C1); **Find cameras** selects it.
- **C3 Find cameras by itself** once OBS connects, so the box is never blank when it doesn't need to be.
- **C4 Fill an empty camera source.** Set up OBS and Go live read HeatCaller camera's settings; empty means fill it with C1's pick.
- **C5 The light knows.** With OBS set up but the camera source empty, **Camera and OBS** is amber: "OBS has no camera picked. Pick it on the OBS card." with **Find cameras**, not green.
- **C6 See it.** The OBS card shows "What OBS's camera sees", a small picture of the camera source refreshed every 5 s while the Stream page is open and OBS is connected and set up. It shows whatever scene OBS is on, so Starting soon no longer hides it.

## 4. Order of building

- **Phase 1** - the camera: C1, C2, C3, C4, C5.
- **Phase 2** - the one click: G1-G5 inside Go live, the plan of steps as a pure rule (`OneClick.StepsFor`), stops, progress lines.
- **Phase 3** - seeing it: C6.
- **Phase 4** - the network engineer's items (section 5).
- **Phase 5** - docs, release notes, tests, look-back.

## 5. Network engineer's review

What a network engineer finds missing or wrong in sections 1-4, and what's done about each.

| # | Finding | Change |
|---|---|---|
| NE1 | **No check that the venue's internet works before anything is made.** A captive portal (venue Wi-Fi with a "click to accept" page) answers DNS and returns its own page, so the first sign is a confusing YouTube error after OBS was set up. | Go live asks Google first (a 5 s request to YouTube's API host). A non-Google answer or no answer stops with "This laptop isn't reaching the internet. If the venue's Wi-Fi has a sign-in page, open a browser and accept it, then press Go live again." Built as a pure `NetCheck.Words(result)` plus one request. |
| NE2 | **RTMP on 1935 is often blocked at venues; RTMPS on 443 rarely is.** | Already RTMPS (`rtmps://a.rtmps.youtube.com/live2`). Kept, and the plan now says it; never fall back to rtmp://. A test pins the address. |
| NE3 | **Upload not known (0 Mbps typed) means the quality is a guess.** Asher's card says 0.0. A guess too high gives a stream that buffers for every viewer. | With no upload typed, Set up OBS inside Go live uses 720p30 (3000 Kbps, needs about 5.5 Mbps up), the conservative default, and the Going live card says "Upload speed not known: streaming at 720p30. Type the venue's upload on the OBS card for better." **Built after (29 Nov 2026, Asher: "Add the auto speed check"):** `UploadCheck` measures the upload by timing POSTs of random bytes to Cloudflare's speed test (`speed.cloudflare.com/__up`): 256 KB to open the connection (not counted), doubling while a send takes under 1.5 s, up to 8 MB, stopping after 8 s of sending or 10 sends; the middle of the timed sends, preferring sends of a second or more (a quick send is mostly round trip). Measured before Set up OBS when nothing is picked and the speed is blank or was measured more than 8 hours ago; a typed speed (`StreamUploadMeasuredUtc` null) is never measured over. **Measure** on the OBS card measures on demand. Only made-up bytes leave the laptop. The 720p30 guess stays for when it can't be measured. Network notes: one TCP stream under-reads a long, lossy path (fine, as the stream itself is one TCP stream); spectators on the same Wi-Fi share the uplink, which the 55% share covers; never run while OBS streams (Set up OBS isn't either). |
| NE4 | **The 45 s wait for OBS could be too short** on a slow laptop's first start (OBS loads plugins, the browser sources, and Windows may ask about the firewall). | 45 s, and the stop words name the firewall question. The OBS link keeps trying every second for a minute after Start OBS regardless, so the next Go live is quick. |
| NE5 | **Windows Firewall asks about OBS** the first time its WebSocket server listens. On the same PC, loopback is never blocked, so the answer doesn't matter; for a second PC it must be allowed on Private networks. | Docs say so. The stop words for "OBS opened but didn't answer" mention it. |
| NE6 | **Retrying must be safe.** One click that stops halfway is pressed again. Each step has to be idempotent: a second broadcast or a second stream key must not be made. | Already: the reusable stream is kept by id; the key is compared before pushing; the broadcast is the night's one (YouTubeNight's store). Set up OBS only adds what's missing. A flow test presses Go live twice after a stop and checks nothing is made twice. |
| NE7 | **Double-click.** | The button is disabled while it runs (StreamRun). Kept; tested. |
| NE8 | **Each network step bounded.** A hung step leaves the director watching "Getting ready..." forever. | OBS requests have StepWait; YouTube calls their own timeouts; the OBS wait 45 s; the internet check 5 s. The card says each step as it starts, so a hang shows where. |
| NE9 | **The stream key over the network.** Sending it to OBS on another PC over plain WebSocket would expose it on the venue's Wi-Fi. | Unchanged (N4): only over loopback. One click on a second PC stops at "paste the key". |
| NE10 | **The camera preview mustn't load the link.** A 1080p PNG every second over the OBS WebSocket would compete with the stream's own work on the same laptop. | 320 px wide, every 5 s, only while the Stream page is showing and OBS is connected and set up; never while streaming with the page hidden. |
| NE11 | **The phone pages server's port.** OBS's graphics and sound come from `http://localhost:8080`. If another program has the port, the server can't start and OBS shows nothing. | Go live's G2 checks the server answers its own page after starting it (PageAnswers), and stops with the server's own words if it doesn't. |
| NE12 | **Clock.** Races line up from YouTube's start; a laptop clock minutes out makes the race links wrong. | Already measured (GoogleClockOffset) and corrected. No change. |
| NE13 | **Token expiry.** In Google's Testing mode the sign-in lasts 7 days. One click mustn't start OBS streaming and then fail at YouTube. | Already ordered: YouTube's stream is fetched first (G6 before G8), so an expired sign-in stops before OBS sends anything. The order is pinned by a test. |

## 6. Build look-back

Built 29 Nov 2026 on `claude/one-click-stream`. ✅ built and tested; 🧪 built, tested only through its pure rule or by hand (it's in the window); ⏳ left.

| Item | State | Where, and the test |
|---|---|---|
| G1 race video on | ✅ | `StreamNightFlow.GetReadyAsync`; `Go_live_with_race_video_off_turns_it_on_and_carries_on`, `One_click_from_nothing_open_...` |
| G2 phone pages server | ✅ | `StreamNightParts.StartServer`; `One_click_starts_the_phone_pages_server_when_it_is_off` |
| G3 OBS open and connected | ✅ | `MainForm.StartObsAndWaitAsync` (45 s); flow tested with the link started in its place; `One_click_stops_with_start_obss_own_words_when_obs_wont_start` |
| G4 Set up OBS without its question | ✅ | `SetUpObsAsync(askFirst: false)`, now returns whether it finished; `One_click_from_nothing_open_...` asserts no question |
| G4a streaming OBS left alone | ✅ | `One_click_leaves_an_obs_that_is_already_streaming_alone` |
| G5 a camera in the camera source | ✅ | `StreamNightFlow.FillCameraAsync`; both one-click flow tests and `Set_up_obs_on_its_own_fills_an_empty_camera_with_the_only_real_camera` |
| G6-G8 YouTube, key, OBS stream | ✅ | unchanged; order pinned in `One_click_from_nothing_open_...` |
| G9 scene | ✅ | unchanged (Starting soon, then the race's scenes); C6 answers "I can't see it" |
| Summary line first | ✅ | `OneClick.StepsFor` + `OneClick.Summary`, said by `GetReadyAsync`; `Go_live_says_first_what_it_is_about_to_do`, `From_nothing_go_live_does_every_step_in_order` |
| C1 pick by itself | ✅ | `CameraPick.Choose`; four rule tests |
| C2 remember it | ✅ | `AppSettings.StreamCameraDeviceId` / `StreamCameraName` (in SettingsTable); saved by `FillCameraAsync` and by picking in **Camera:** |
| C3 Find cameras by itself | 🧪 | the Stream tick, once a connection, when HeatCaller's scenes are in use; runs `FillCameraAsync`, which is tested |
| C4 fill an empty source | ✅ | `ObsSetup.CameraSourceDeviceAsync` (null when OBS says nothing, so an unknown never counts as empty) |
| C5 the light | ✅ | `StreamChain` `CameraMissing` → amber, **Find cameras**; `An_empty_camera_source_is_amber_with_find_cameras_not_green` |
| C6 what the camera sees | 🧪 | OBS card picture, `UpdateCameraPreviewAsync`; `ObsFrameCheck.ImageBytes` tested |
| NE1 internet first | ✅ | `NetCheck` (Google's generate_204); `Only_googles_own_no_content_answer_counts_as_online`, `One_click_offline_stops_before_obs_or_youtube_is_touched` |
| NE2 RTMPS only | ✅ | unchanged; the address is asserted in the Tier 2 flow tests |
| NE3 unknown upload | ✅ | `OneClick.QualityFor`; `With_no_upload_known_...`, and the note in the from-nothing flow test |
| NE3 measured upload | ✅ | `UploadCheck` (`StreamSetupUploadCheckTests`: sizes, estimate on pretend lines 2-200 Mbps, when to measure); flows: `Go_live_measures_a_blank_upload_...`, `A_typed_upload_is_never_measured_over`, `..._measured_again_on_a_later_night_...`, `A_quality_picked_by_name_needs_no_measure`, `A_measure_that_fails_...`, `Set_up_obs_by_hand_measures_...`, `Measure_on_the_obs_card_...`; the real send to Cloudflare 🧪 (not in tests) |
| NE4 45 s wait | ✅ | `OneClick.ObsWait`; `Go_live_waits_45_seconds_...` |
| NE5 firewall | ✅ | in `OneClick.ObsDidNotAnswer` and the docs |
| NE6 safe to press again | ✅ | `One_click_with_two_plug_in_cameras_stops_to_ask_and_the_second_press_carries_on_without_making_anything_twice` |
| NE7 double-click | ✅ | unchanged (`StreamRun` disables the button) |
| NE8 every step bounded | ✅ | OBS StepWait, the 45 s wait, NetCheck's 5 s, YouTube's own timeouts |
| NE9 key only over loopback | ✅ | unchanged; the second-PC Tier 2 test still passes |
| NE10 the preview's load | 🧪 | 320 px, every 5 s, only while the Stream page shows and OBS is connected and set up |
| NE11 the server answers | ✅ | after starting it, the overlay page is asked for; `One_click_stops_when_the_server_starts_but_its_pages_dont_answer` |
| NE12 clock | ✅ | unchanged |
| NE13 YouTube before OBS sends | ✅ | order asserted |
| Docs | ✅ | `online/race-video.md` (Turn it on, What Go live does, What the camera sees), release notes |

Look-back changes made while checking the build against this plan:

- NE11 was first built as "the server is running", not "its pages answer"; the page check and its test were added.
- Section 2's stop list had "OBS is streaming with some other collection" as a stop. The build carries on instead (G4a), as Go live always has with OBS already streaming; the plan now says so.

Left (⏳), needing a real night rather than code:

- One real press from nothing on Asher's laptop, with the Facecam and the laptop's own camera both plugged in, to see C1 pick the Facecam.
- Measuring the upload (still plan S3.5): with none typed, it's 720p30 and the card says so.
