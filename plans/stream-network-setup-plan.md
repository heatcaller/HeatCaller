# Stream network setup: the laptop's Windows changes, found and fixed by the stream workflow

From 1 Dec 2026, asked by Asher after the "Set up phone pages" dialog: "is this needed to stream from a second pc or only the local screens", then "if the firewall rule hasn't been completed, heatcaller should recognize that and fix it automatically".

Status: built on `claude/stream-network-setup` on 1 Dec 2026, with D1 to D4 as recommended (open the Settings page, no Public-profile rule, this-laptop-only server, keep the button name). The build's lookback is section 10.

## 1. What is true today (read from the code)

The Local Screens server listens with `HttpListener` on `http://+:PORT/`, every address the laptop has (`WebServerService.Start`). Two Windows changes decide who can reach it:

| Change | What it does | Who needs it | Without it |
|---|---|---|---|
| URL reservation (`netsh http add urlacl`) | lets an ordinary user listen on `+:PORT` | **everybody**: the server won't start without it unless HeatCaller runs as administrator | `Start` fails with error 5; **Start Server** shows "Server didn't start" with the netsh text |
| Firewall rule `HeatCaller web PORT` (private profile) | lets other devices in | phones on the Wi-Fi, and **OBS on a second PC** | the server says Running, OBS connects, and the graphics never load |

Checked on this PC on 1 Dec 2026:

- Both can be **read** without administrator: `netsh http show urlacl`, `netsh advfirewall firewall show rule`, and the firewall's own COM object (`HNetCfg.FwPolicy2`, which isn't translated).
- A listener on `http://localhost:PORT/` starts with **no** reservation, while `http://+:PORT/` is refused with error 5.

How the stream workflow meets them now:

- **Go live** (`StreamNightFlow`, the StartServer step) calls `StartServerFromElsewhere`. With no reservation that pops the "Server didn't start" dialog full of netsh commands in the middle of Go live, and Go live then stops with `ServerDidNotStart`.
- **OBS on a second PC** with the reservation but no firewall rule: everything looks fine. The OBS link is the laptop calling OBS (outbound), so it connects. The server runs. The Camera and OBS light is green. OBS shows the camera with no graphics, and nothing on the Stream page says why.
- **Public network**: the light already names it, but only when OBS isn't answering (`StreamChain.CameraAndObs`, NotAnswering). With OBS answering and the graphics blocked, it says nothing.
- **Auto-start** at app open fails silently with no reservation, so the status stays "Stopped".
- `NetworkProfile` says Public when **any** connected network is Public, not the one facing the OBS PC. A direct cable between two PCs is usually an "Unidentified network", which Windows puts on Public. So the private-only rule doesn't cover it, and neither do the dialog's Wi-Fi instructions.

## 2. What "fix it automatically" can and can't mean

Both changes need administrator, so HeatCaller can't make them silently: Windows always shows its own prompt, and that's right. "Automatic" means:

1. HeatCaller **finds** the missing piece by itself, without anyone pressing a check button.
2. HeatCaller **runs the fix itself** at the moment it's needed, so the only thing the director does is answer Windows' prompt with Yes.
3. Afterwards it **proves** the OBS PC really gets the graphics, not just that a rule exists.

When HeatCaller may show the prompt (rule N1): only straight after a press that needs it (**Go live**, **Set up OBS**, **Test the stream**, **Start Server**, or the light's fix button). Never at app open or auto-start, and never while a race is running. A prompt nobody asked for is the one that gets answered No.

## 3. The check (pure)

`NetworkReach.Verdict(Snapshot)`, a pure static function. Its tests never read the real firewall, because the CI runner's differs from this PC's.

The snapshot holds:

- `ObsElsewhere`: OBS is set to another PC (`!ObsHost.IsThisPc`).
- `ServerRunning`, `ServerRefused` (the last start failed with error 5), `Elevated`.
- `FirewallOn` for the profile of the network facing the OBS PC (`INetFwPolicy2.FirewallEnabled`).
- `Allowing`: whether any enabled inbound **allow** rule covers TCP on the port for that profile. Matched by what it does, not by name, because a club's IT person may have added their own.
- `Blocking`: whether an enabled inbound **block** rule covers the port. Block rules win over allow rules in Windows.
- **Not confirmed: rules scoped to a program.** The remark at `WebServerService.cs:602` says Windows asks about HeatCaller once, and a click on the wrong button blocks it for good. That would be a block rule made for HeatCaller.exe. But `HttpListener` connections are taken by the Windows HTTP service (System), so a rule for HeatCaller.exe may not apply to this port at all. This PC has no rule for HeatCaller.exe to look at (checked 1 Dec 2026). Before building, test it: add a block rule for HeatCaller.exe on a spare PC and see whether a phone still gets in. Until then the verdict ignores program rules, and section 5 removes none.
- `FacingProfile`: Private, Public or Domain, for the adapter the laptop talks to OBS from (`ObsLink.LocalAddress` mapped to its interface, then that network's category), not "any network".
- `ObsPcSeen`: when the server last answered a request from the OBS PC's address (section 4).

Verdicts, worst first:

| Verdict | Means | Words (draft) |
|---|---|---|
| `NoReservation` | the server can't listen for other devices | "Windows hasn't given HeatCaller permission to accept connections from other devices yet." |
| `Blocked` | a block rule covers the port | "A Windows firewall rule blocks port 8080, so the OBS PC can't load the graphics." |
| `NoRule` | firewall on, nothing allows the port | "Windows' firewall has no rule letting the OBS PC in on port 8080, so OBS shows the camera with no graphics." |
| `PublicNetwork` | rule present but the facing network is Public | "Windows treats the network to the OBS PC as Public, which keeps it out." |
| `NotSeen` | all looks right, but the OBS PC hasn't loaded anything for 30 s while its graphics should be showing | "The OBS PC hasn't loaded the graphics from this laptop. Something between the two PCs is blocking port 8080." |
| `Fine` | | |

Firewall off for that profile counts as `Fine` for the rule rows. A third-party firewall can't be seen, which is what `NotSeen` is for.

## 4. The proof: has the OBS PC fetched anything?

The stream overlay page asks the laptop for `/api/state` every second (`setInterval(tick, 1000)` in `WebServerService.Camera.cs`; not on the phone preview). That is the page Set up OBS points OBS's graphics at (`overlay/` plus the layout's id; Go live checks the same address answers). To confirm before building: that OBS keeps a browser source running on scenes that don't show it (OBS's "Shutdown source when not visible", off by default, and how Set up OBS makes the source). If it doesn't, the 30 s rule only applies on scenes that show the graphics, as below. The server records, per remote address, when it last answered one of the stream pages (overlay, camera, state). With OBS on another PC, HeatCaller knows that PC's address (`_settings.VideoObsHost`, or the connected link's remote end).

- Seen within the last 30 s: the graphics are reaching OBS. The light can say so, which no rule check can.
- Not seen for 30 s while OBS is on a HeatCaller scene with graphics: `NotSeen`, unless an earlier verdict already explains it.

This is the one check that also catches a third-party firewall, a guest Wi-Fi that keeps devices apart, and a stale address in an OBS browser source.

## 5. The fix: one prompt, only the missing half

Today's script deletes and re-adds **both** entries. Mid-night with the server running, deleting the reservation is the wrong thing to do. Split it:

- `NetworkSetup.ScriptText(port, Parts)` with `Parts` = Reservation, FirewallRule, BlockRules, or a mix. The button on Local Screens keeps doing both, as now.
- **Block rules**: none are removed for now. A port block rule that isn't HeatCaller's own named rule belongs to somebody else (the club's IT person, another program), so the verdict names it and leaves it to them. Program rules wait on the test in section 3.
- **Public network** (open decision D1): either the same prompt also sets the facing network to Private (`Set-NetConnectionProfile -InterfaceIndex n -NetworkCategory Private`, admin), or HeatCaller keeps telling and opens Windows' page for that network (`ms-settings:network-ethernet` / `-wifi`).
- **Cable between PCs** (open decision D2): add a second rule for the Public profile scoped to the local subnet only (`remoteip=localsubnet`). That lets the OBS PC in on any network without opening the port to the internet at a hotspot.

After the prompt, HeatCaller reads the snapshot again rather than trusting the exit code. It reports what is still missing in one sentence, not netsh text. The netsh text goes to the console, as now.

## 6. Where it fits in the stream workflow

0. **Done**: the dialog and the Private note name phones **and an OBS PC**, and the cable (Ethernet). The guide's Set up phone pages section and the Stream page's OBS on a second PC section say the same.
1. **Same-PC streaming needs no prompt at all.** When the reservation is missing, start the server on `http://localhost:PORT/` instead of failing, and say "Running for this laptop only - phones and other PCs can't reach it yet. Set up phone pages fixes that." OBS on this laptop then works on a fresh install. (A localhost-only listener can't be reached from outside, so this weakens nothing.)
2. **Go live / Test the stream / Set up OBS, OBS on another PC.** A new step before the server step: "Letting the OBS PC reach this laptop". It reads the snapshot. If something is missing it says one line ("Windows will ask once to let the OBS PC load the graphics"), runs the fix (one prompt), reads the snapshot again and carries on. If the answer is No, Go live stops with a sentence and the light's fix button, never the netsh dialog. `StreamNightFlow`'s `StartServer` becomes async (`Func<CancellationToken, Task<bool>>`) so the fix-then-retry can sit in it.
3. **Go live / Test the stream, OBS on this laptop.** Step 1 covers it, so no prompt.
4. **The Camera and OBS light** gets the verdicts from section 3 between the OBS states and the camera checks, with a new `StreamChain.Fix.LetObsPcIn` ("Let the OBS PC in"), and, from section 4, a green "The OBS PC is loading the graphics" once it's seen.
5. **Start Server** on Local Screens: error 5 offers the fix (same one prompt) instead of the netsh dialog. The netsh commands stay in the console for a locked-down PC.
6. **Auto-start at app open**: never prompts. It starts localhost-only (step 1), and the Local Screens status and the run sheet say what's missing.
7. **Ready to race / run sheet**: one line when race video is on with OBS elsewhere and the verdict isn't Fine, so it's found the evening before and not at the flag.
8. **Port change**: the verdict is per port, so a new port reads as `NoRule` and the same fix covers it. The old port's rule is left alone; it's harmless.

## 7. Tests

- `NetworkReach.Verdict` over snapshots: every row above, firewall off, a block rule winning over an allow rule, a program-scoped rule not counting, a domain network, Fine.
- The script with each `Parts` mix: the firewall-only fix never touches `urlacl`. Block-rule removal names only HeatCaller's rules.
- The flow: Go live with OBS elsewhere and `NoRule` runs the fix once, then the server step. A No ends Go live with the sentence and no dialog. OBS on this laptop never asks.
- The server: an overlay request from 192.168.1.40 is recorded and a loopback one isn't; `NotSeen` after 30 s on a graphics scene, not on Be right back.
- Localhost fallback: with `+` refused, the server runs on localhost and says so; `UrlForAnotherPc` gives null then, so Set up OBS for another PC says why.

## 8. Lookback (1 Dec 2026, asked by Asher: "what did you miss or get wrong")

Checked against the code after the plan was written. Each item says what changes in the plan.

**Got wrong**

- **L1, "nothing on the Stream page says why".** Only half true. With Stream sound on, OBS on the other PC also takes HeatCaller's sound from the laptop's server (`ObsHost.HostForAnotherPc` hands over the address for "the overlay, the card and the sound"). A blocked port means it never takes it, and once OBS is streaming the Sound light goes amber, "nobody is taking the sound" (`StreamChain.Sound`, `SoundListeners is 0`). So there is a signal, but it names the wrong cause and only shows once live. Change: the proof in section 4 starts from the sound listener count that already exists, and the verdict's words replace that amber line when the verdict explains it.
- **L2, a blocked port costs the sound too, not just the graphics.** The plan and the new guide line said "the camera with no graphics". With Stream sound on, the stream also has no sound. Change: the words in section 3 and the guide say "no graphics or sound".
- **L3, Go live's own words blame the wrong thing.** `ServerDidNotStart` says "another program may be using its port", and `StreamRun`'s StartServer step says the same. With no permission, that isn't the reason. Change: section 6 step 2 gives the no-permission case its own words. This is worth fixing even if nothing else is built.
- **L4, rule N1 contradicts itself.** "Only straight after a press" and "never while a race is running" clash when the director presses Go live mid-race, which is allowed. Change: a press is the director asking, so it may prompt at any time. "Never during a race" applies only to prompts nobody pressed for, which N1 already rules out.
- **L5, D2's first recommendation was a security reversal.** The first draft said yes to a Public-profile rule. Corrected before this lookback (D2 is now no).
- **L6, section 3 stated program-scoped rules as fact.** Corrected before this lookback (now marked not confirmed).

**Missed**

- **L7, the localhost fallback (D3) touches far more than streaming.** `_webServer.IsRunning` is read in about 15 places: the Local Screens tiles and QR posters, Ready to race, the relay, Photo Finish, the standby PC's address (`MainForm.Standby.cs`) and the Stream page. A server running for this laptop only would read as "Running" in all of them, while phones, the posters and **a standby PC copying the night** silently get nothing. Change: D3 needs its own state ("this laptop only") that every reader is moved to, and the plan's cost for D3 goes up. Recommendation stays yes, but as its own step after the stream work, not as step 1.
- **L8, switching from this-laptop-only to all addresses mid-night.** After the fix, the server has to move from `localhost` to `+`. `WebServerService.Start` clears the roster ids and PIN lockouts ("a fresh start is a fresh slate"), so a restart during the night breaks check-in pages already open on phones. Change: try adding the `+` prefix to the running listener first. This couldn't be tested today without administrator, so it's still to confirm. If it can't be added, restart between races only and say so.
- **L9, the Stream page's own setup guide.** "Set up streaming" has six steps (`StreamPageLayout.Step`: TurnOn, YouTube, Graphics, CameraAndObs, Sound, Test), and each ticks itself once it works. The plan didn't place the check in it. Change: with OBS on another PC, the Graphics step doesn't tick until the OBS PC has loaded the graphics (section 4), and its line offers the fix.
- **L10, Test the stream is a separate flow.** It has its own server words (`StreamNightFlow.cs:758`). Change: section 6 step 2 names Go live, Test the stream and Set up OBS, and the test in section 7 covers all three.
- **L11, before OBS connects, the network facing the OBS PC isn't known.** It comes from `ObsLink.LocalAddress`. Go live with a second PC that isn't connected yet returns early ("a second PC is started there, by a person"). Change: with no link, the verdict falls back to any connected network (today's `NetworkProfile`), and says "may" rather than "is".
- **L12, the OBS PC's firewall is out of reach.** HeatCaller reaching OBS on port 4455 needs the *other* PC to let it in, and HeatCaller can't fix that from the laptop. The existing NotAnswering light covers it. The plan should say the fix only covers the laptop's side, so nobody expects the prompt to cure that too.
- **L13, matching the OBS PC's requests.** `VideoObsHost` can be a name, not an address, and an OBS PC with two network cards may fetch from a different address than the one it answers OBS on. Change: match the remote address against the link's remote end and anything the name resolves to. If OBS is live and nothing from any non-loopback address has asked, that also counts as not seen.
- **L14, the Stream page's sound address always says localhost.** `MainForm.StreamSetup.cs:1520` shows `http://localhost:PORT` even with OBS on another PC, where it is the wrong address to type in. Set up OBS uses the right one. A small, separate fix.
- **L15, wording I haven't proven.** The dialog and guide now point a cable user to Settings > Network & internet > Ethernet. A cable straight between two PCs is usually an unidentified network, and whether Windows offers Private for it there wasn't checked. To confirm on a real cable before release.
- **L16, release notes.** The reworded dialog needs a line in `website/docs/release-notes.md`, which the first pass left out. The getting-started guide's streaming step (`first-race-night.md`) also says nothing about an OBS PC. Change: both are added with the wording change.

**Checked and still right**

- With no permission, Go live pops the "Server didn't start" dialog mid-flow (`StartServerFromElsewhere` calls `StartServer(silent: false)`).
- Auto-start fails silently.
- The overlay polls `/api/state` every second, on the page Set up OBS points OBS at.
- A `localhost` listener starts without the permission, on a port nothing else holds. Port 8080 was taken on this PC during the check, which made it look refused.
- Both Windows changes can be read without administrator.

## 10. Build lookback (1 Dec 2026, asked by Asher: "when done perform a lookback for what was missed or gotten wrong")

**What the build does.** `NetworkReach` (pure verdict over a snapshot) and `NetworkReachReader` (Windows reads, off the window's thread). The server starts on localhost when refused for want of permission, and opens to other devices later without a restart. It notes who asks for what, so the OBS PC's requests are proof. `StreamNightFlow.LetObsPcInAsync` runs in Go live, Fix both / Fix all, Set up OBS and Test the stream, with one prompt for only the missing parts. There are new Camera and OBS / Sound / Graphics words, two fix buttons (Let the OBS PC in, Open network settings), the Graphics setup step waits for the OBS PC, and Test the stream's graphics line needs the OBS PC to have asked. Local Screens, the check-in poster, the standby address and Ready to race know about a server for this laptop only. The sound address shows what OBS on the other PC uses.

**Wrong in the plan, found while building**

- **B1, the Network List Manager can't be asked for an adapter's ID by late binding.** `GetAdapterId` returns a GUID, which IDispatch can't carry, so it threw (E_INVALIDARG) on the first real read. The reader's "never throws" catch list didn't name that exception either. Now the connection is asked through a declared `INetworkConnection` interface, and the reader catches everything as "not known".
- **B2, "any allow rule covering the port" was nearly always true.** On Asher's PC 51 enabled inbound rules read as letting port 8080 in: Store apps (Edge, Teams, Xbox, Game Bar) whose rules name no port and no program, only a package or an owner. A missing rule would never have shown. Rules with a package or an owner now count as one app's, like program rules. Three rules are left: HeatCaller's own and two old GridCaller ones.
- **B3, the plan's restart worry (L8) was unfounded, and its fix was simpler than planned.** Adding the every-address prefix to the running listener registers it at once (tested: without the permission it throws 5 and the listener keeps running). So no restart is needed and nothing on the phones is lost.
- **B4, Windows was read on the window's thread.** The flows read the rules fresh several times a press, and every two seconds through Test the stream. Now the flows' acting steps read off the thread (`ReadReach`), and words and plans use the last read.
- **B5, "to confirm: OBS keeps hidden sources running".** Confirmed: Set up OBS makes both browser sources with `shutdown = false`, so the OBS PC asks every second on every scene, and NotSeen can't be a false alarm from a hidden scene.

**Missed, and fixed in the build**

- **B6, Ready to race** said "The phone pages are up on the Wi-Fi" for a server running for this laptop only. It now says to press Set up phone pages.
- **B8, the OBS PC's own firewall** (asked by Asher mid-build: "does the firewall rule have to be setup on the streaming PC? how do we account for that?"). The plan said only that the laptop can't fix it (L12). That's true, but it left the director with "Is OBS open?" for a silent firewall drop. Now, with OBS on another PC on port 4455 and no answer at all (a timeout, which is what a Windows firewall drop looks like, unlike a refused port), the Camera and OBS row names that PC's firewall, and **Copy the command for the OBS PC** copies the one `netsh` command to run there as administrator (private networks only, safe to run twice). The OBS PC needs nothing for the graphics, because those are its own outgoing calls.
- **B7, a permission given after a this-laptop-only start** (Set up phone pages pressed, or an admin ran netsh) still asked for a second prompt from the Stream page. The server is now opened first with no prompt, and only what's still missing is asked for.

**Found by an independent review of the build, and fixed**

- **B9, an endless prompt loop on a domain network.** HeatCaller's rule was private only, so on a laptop joined to a club's or company's domain it never applied. The verdict stayed "no rule", and every press remade the same rule behind another administrator prompt. The rule now covers private and domain networks (never public), and so do the by-hand commands. A change Windows takes that still leaves the OBS PC out now says so ("Windows took the change, but it still lets nothing in ..."), instead of sending the director round to the same prompt again.
- **B10, rules for some remote addresses only were taken for every caller.** A VPN's or security suite's block for its own range stopped Go live for an OBS PC outside it. A block now counts only for every address; an allow counts for every address or the local subnet.
- **B11, "block all incoming connections" wasn't read.** The rules looked fine and the words blamed something between the PCs. It now has its own words, and HeatCaller leaves it alone. A firewall whose default lets everything in now needs no rule (no needless prompt). Group Policy turning off local rules is still not read (see below).
- **B12, a background read could put pre-fix facts back** for half a minute after a fix. Reads are numbered as they start, and an older one never replaces a newer one.
- **B13, any device asking for a stream page counted as the OBS PC.** A phone or standby PC opening an overlay could have passed Test the stream. With the OBS PC's address known, only that address counts.
- **B14, a localhost start that also failed** (port held by another program) gave the permission words. It now gives the real reason.
- **B15, the guide said Open network settings opens the OBS PC's kind of network.** It's this laptop's link to the OBS PC, or Windows' network status page while OBS can't be reached. The guide now says that.

**Still not covered (known, left on purpose)**

- **Group Policy that ignores local rules** (`AllowLocalPolicyMerge` off). HeatCaller's rule is made and ignored, and the verdict says Fine. "Windows took the change, but ..." can't show here, because the rule reads as present. Only NotSeen, 30 s later, catches it. Rare outside company laptops.
- **"This laptop only" is a name match, not an address limit.** HTTP.sys matches the `localhost` prefix by the Host header, so a device on the LAN sending `Host: localhost` is served when the firewall lets it in. A hand-typed `127.0.0.1` address gets HTTP.sys's own 400. HeatCaller itself always uses `localhost`.
- **Program-scoped block rules** (section 3) are still unconfirmed against a real one and ignored either way.
- **Never run on a real second PC.** The OBS PC flow, NotSeen, Test the stream's graphics line, and the copied command for the OBS PC are all tested against stand-ins. One night with OBS on another PC should check them, with the firewall rule deleted first.
- **The "Ethernet" Settings page for a direct cable** (L15) is still not checked on a real cable.
- **The Windows prompt's timing.** The prompt shows during Go live with the Stream page's run strip saying "OBS PC access: your turn". How long a director takes to notice it behind other windows hasn't been seen.

## 11. Decisions for Asher

- **D1, Public network**: set the network to Private in the same prompt (one fewer trip into Settings, but it changes how Windows treats that network for every program, file sharing included), or keep telling the director and open the right Settings page for that network. Recommended: open the Settings page, and say which network to change.
- **D2, cable between the PCs**: add a second rule for the Public profile limited to the local subnet. The cost is real: on a guest Wi-Fi or a hotspot set as Public, the "local subnet" is everybody on it, so anyone there could reach the phone pages. That undoes the private-only choice the current rule makes on purpose (and its test, `The_firewall_rule_is_inbound_TCP_on_the_port_and_private_only`). The PINs still guard the remote, check-in and manager, but live pages would be open to the room. Recommended: no. Instead, when the network facing the OBS PC is Public, the light names that network and opens its Settings page, as D1 does. A cable between two PCs is one network that needs setting to Private once.
- **D3, localhost fallback (step 1)**: recommended yes. It means a fresh install streams from this laptop with no admin prompt at all.
- **D4, the button's name**: "Set up phone pages" now covers an OBS PC too. Keep it (the guide and videos use it), or rename it to "Let phones and other PCs in". Recommended: keep it for now. The stream workflow runs it by itself, so directors who stream rarely meet the button.
