import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { DEFAULT_CONTEXT, livePage } from "../src/pages.js";
import { FakePage, pageParts, type FakeNode } from "./driverexp-rp1-fakepage.js";
import { FakeAudioWorld } from "./listen-fake-audio.js";

/**
 * BUG HUNT 29 (1 Dec 2026), the Live page's docked video:
 *  - R3: Home's Watch tapped before the Live page knew of the stream stopped
 *    Listen, and the next look docked the video muted, with no note;
 *  - R4: the "The stream has stopped." card was drawn again every look,
 *    jumping back from the left corner, and every Watch button drawn added
 *    online/offline listeners that were never taken off.
 */

const VID = "AAAAAAAAAAA";
const RACE = { id: "BBBBBBBBBBB", t: 0, end: 300 };

interface Answers { live: string | null; last?: { title: string; video: typeof RACE }; openOnly?: boolean }

/** The Live page on a stand-in phone; this.heard writes down each window listener added. */
async function live(answers: Answers, listening = false, before = ""): Promise<FakePage> {
  const { html, script } = pageParts(listening
    ? livePage("acme-rc", "Acme RC", { ...DEFAULT_CONTEXT, look: { ...DEFAULT_CONTEXT.look, listening: true } })
    : livePage("acme-rc", "Acme RC"));
  const page = new FakePage(html, async (url) => (url.endsWith("/video/live")
    ? { status: 200, body: { ok: true, live: answers.live, open: answers.live !== null, last: answers.last, openOnly: answers.openOnly === true } }
    : { status: 404 }), {});
  page.eval(`(function (world) {
    const has = new Set();
    document.documentElement.classList = {
      contains: (c) => has.has(c), add: (c) => { has.add(c); }, remove: (c) => { has.delete(c); },
      toggle: (c, on) => { if (on) has.add(c); else has.delete(c); },
    };
    world.heard = [];
    world.addEventListener = (k, f) => { world.heard.push({ k, f }); };
  })(this);`);
  if (before) page.eval(before);
  page.run(script);
  await page.settle();
  return page;
}

const frame = (page: FakePage): (FakeNode & { src?: string }) | undefined =>
  page.get("hcdock").find((n) => n.tagName === "IFRAME")[0];
const nightMemory = (page: FakePage): string =>
  (JSON.parse(page.store.get("hc-video-dock:acme-rc") ?? "{}") as { state?: string }).state ?? "";

describe("bug hunt 29 R3: Home's Watch before the stream is known docks the video with its sound", () => {
  it("BugHunt29_HomeWatchBeforeTheStream_DocksWithSoundAndRemembersIt", async () => {
    const answers: Answers = { live: null };
    const page = await live(answers, true);
    const sound = new FakeAudioWorld();
    const { AudioContext, Audio, atob } = sound.globals();
    sound.bufferLength = 3 * 44100;
    const world = page.eval("this") as Record<string, unknown> & { window: Record<string, unknown> };
    Object.assign(world, { Audio, atob });
    Object.assign(world.window, { AudioContext, setInterval: world.setInterval, clearInterval: world.clearInterval });
    sound.inPress = true;
    try { page.get("listenbtn").click(); } finally { sound.inPress = false; }
    for (let i = 0; i < 20; i++) await new Promise((done) => setImmediate(done));
    assert.equal(page.eval("window.hcListening()"), true);

    page.eval("window.hcWatchAsked();");
    assert.equal(page.eval("window.hcListening()"), false, "Listen stopped at the tap");
    assert.equal(frame(page), undefined, "nothing to dock yet");

    answers.live = VID;
    await page.advance(61_000);
    const f = frame(page);
    assert.ok(f, "docked once the stream is on");
    assert.doesNotMatch(f!.src ?? "", /mute=1/, "with its sound: the driver tapped Watch");
    assert.equal(nightMemory(page), "open", "remembered as a tap is");
  });

  it("BugHunt29_WatchOnTheAddress_StillDocksMuted", async () => {
    // ?watch=1 is not a tap on this page: it docks without playing, as before.
    const page = await live({ live: VID }, false, "location.search = '?watch=1';");
    const f = frame(page);
    assert.ok(f, "docked");
    assert.match(f!.src ?? "", /mute=1/);
  });
});

describe("bug hunt 29 R4: the stopped card keeps its corner and is not drawn again", () => {
  it("BugHunt29_StoppedCard_StaysInTheLeftCornerAndIsDrawnOnce", async () => {
    const answers: Answers = { live: VID, last: { title: "Heat 2", video: RACE } };
    const page = await live(answers);
    page.get("hcwatch").find((n) => n.tagName === "BUTTON" && /Watch live/.test(n.textContent))[0]!.click();
    assert.ok(frame(page), "watching");
    const move = page.get("hcdock").find((n) => n.tagName === "BUTTON" && /other corner/.test(n.getAttribute("aria-label") ?? ""))[0]!;
    move.click();
    assert.match(page.get("hcdock").className, /\bleft\b/, "moved to the left");

    answers.live = null;
    await page.advance(20_000);
    assert.match(page.get("hcdock").textContent, /The stream has stopped\./);
    assert.match(page.get("hcdock").className, /\bleft\b/, "the stopped card stays where it was put");
    const watchLast = page.get("hcdock").find((n) => n.tagName === "BUTTON" && /Watch the last race/.test(n.textContent))[0];
    assert.ok(watchLast);

    for (let i = 0; i < 5; i++) await page.advance(60_000);
    assert.match(page.get("hcdock").className, /\bleft\b/, "still left after more looks");
    const again = page.get("hcdock").find((n) => n.tagName === "BUTTON" && /Watch the last race/.test(n.textContent));
    assert.equal(again.length, 1);
    assert.equal(again[0], watchLast, "the same card, not drawn again");

    // The other corner still works on the stopped card.
    page.get("hcdock").find((n) => n.tagName === "BUTTON" && /other corner/.test(n.getAttribute("aria-label") ?? ""))[0]!.click();
    assert.doesNotMatch(page.get("hcdock").className, /\bleft\b/);
  });

  it("BugHunt29_StoppedCard_IsDrawnAgainWhenTheLastRaceChanges", async () => {
    const answers: Answers = { live: VID, last: { title: "Heat 2", video: RACE } };
    const page = await live(answers);
    page.get("hcwatch").find((n) => n.tagName === "BUTTON" && /Watch live/.test(n.textContent))[0]!.click();
    answers.live = null;
    await page.advance(20_000);
    assert.match(page.get("hcdock").textContent, /The stream has stopped\./);
    answers.last = { title: "Heat 3", video: { ...RACE, id: "CCCCCCCCCCC" } };
    await page.advance(60_000);
    const b = page.get("hcdock").find((n) => n.tagName === "BUTTON" && /Watch the last race/.test(n.textContent))[0]!;
    assert.match(b.getAttribute("aria-label") ?? "", /Heat 3/);
  });

  it("BugHunt29_WatchButtons_ShareOneOnlineOfflinePair", async () => {
    const answers: Answers = { live: VID };
    const page = await live(answers);
    const heard = (): { k: string; f: () => void }[] => (page.eval("this.heard") as { k: string; f: () => void }[])
      .filter((h) => h.k === "online" || h.k === "offline");
    const first = heard().length;
    // No player docked: Live draws Watch live again on every look.
    for (let i = 0; i < 10; i++) await page.advance(20_000);
    const online = heard();
    assert.equal(online.length, first, "no more listeners, however many buttons were drawn");

    // And the button on show still says so when the signal goes.
    page.eval("navigator.onLine = false;");
    for (const h of online.filter((o) => o.k === "offline")) h.f();
    const b = page.get("hcwatch").find((n) => n.tagName === "BUTTON")[0]!;
    assert.match(b.textContent, /Needs signal/);
    page.eval("navigator.onLine = true;");
    for (const h of online.filter((o) => o.k === "online")) h.f();
    assert.match(b.textContent, /Watch live/, "and says Watch live again when the signal is back");
  });
});

// ------------------------------------------------------------- lookback

/** The Live page listening, as a driver's phone is when they tap Watch on Home. */
async function listeningLive(answers: Answers, before = ""): Promise<FakePage> {
  const page = await live(answers, true, before);
  const sound = new FakeAudioWorld();
  const { AudioContext, Audio, atob } = sound.globals();
  sound.bufferLength = 3 * 44100;
  const world = page.eval("this") as Record<string, unknown> & { window: Record<string, unknown> };
  Object.assign(world, { Audio, atob });
  Object.assign(world.window, { AudioContext, setInterval: world.setInterval, clearInterval: world.clearInterval });
  sound.inPress = true;
  try { page.get("listenbtn").click(); } finally { sound.inPress = false; }
  for (let i = 0; i < 20; i++) await new Promise((done) => setImmediate(done));
  assert.equal(page.eval("window.hcListening()"), true);
  return page;
}

describe("bug hunt 29 lookback: Home's Watch waiting for the stream", () => {
  it("Lookback_WatchTapWaitingMoreThanTwoMinutes_DocksMutedAndIsNotRemembered", async () => {
    const answers: Answers = { live: null };
    const page = await listeningLive(answers);
    page.eval("window.hcWatchAsked();");

    // The stream starts long after the tap (5:30 tapped, on at 7:30, say).
    for (let i = 0; i < 3; i++) await page.advance(60_000);
    answers.live = VID;
    await page.advance(61_000);

    const f = frame(page);
    assert.ok(f, "docked, as a player put back by itself is");
    assert.match(f!.src ?? "", /mute=1/, "muted: the tap was too long ago to play sound now");
    assert.notEqual(nightMemory(page), "open", "not remembered as a tap");
  });

  it("Lookback_WatchTapWaiting_IsForgottenWhenThePageIsLeft", async () => {
    const answers: Answers = { live: null };
    const page = await listeningLive(answers, "window.addEventListener = (k, f) => { heard.push({ k, f, w: true }); };");
    page.eval("window.hcWatchAsked();");

    const hides = (page.eval("this.heard") as { k: string; f: () => void; w?: boolean }[]).filter((h) => h.w && h.k === "pagehide");
    assert.ok(hides.length > 0);
    for (const h of hides) h.f();

    answers.live = VID;
    await page.advance(61_000);
    assert.equal(frame(page), undefined, "nothing docked for a tap made before the page was left");
  });

  it("Lookback_WatchTapForAStreamThatOnlyOpensInYouTube_IsNotRememberedAsOpen", async () => {
    const answers: Answers = { live: null };
    const page = await listeningLive(answers);
    page.eval("window.hcWatchAsked();");

    answers.live = VID;
    answers.openOnly = true;
    await page.advance(61_000);

    assert.equal(frame(page), undefined, "no player docks for it");
    assert.notEqual(nightMemory(page), "open", "so no open player is remembered");
    assert.ok(page.get("hcwatch").find((n) => /Open in YouTube/.test(n.textContent))[0], "the YouTube link instead");
  });
});

describe("bug hunt 29 lookback: a player the phone kept silent", () => {
  it("Lookback_SoundRefused_TheNextHomeWatchOpensItAgainWithSound", async () => {
    const page = await live({ live: VID });
    page.get("hcwatch").find((n) => n.tagName === "BUTTON" && /Watch live/.test(n.textContent))[0]!.click();
    const f = frame(page)!;
    assert.ok(f, "watching");
    assert.doesNotMatch(f.src ?? "", /mute=1/, "opened with its sound");

    // The phone refuses the sound: the player never answers, and after its
    // wait it is played muted under Tap for sound.
    Object.defineProperty(f, "isConnected", { get: () => page.get("hcdock").all().includes(f) });
    Object.assign(f, { contentWindow: { postMessage: () => {} } });
    f.fire("load");
    await page.advance(9_000);
    const tapForSound = page.get("hcdock").find((n) => n.tagName === "BUTTON" && /Tap for sound/.test(n.textContent))[0];
    assert.ok(tapForSound && !tapForSound.hidden, "Tap for sound is showing");

    // Home's Watch tapped again: the silent player is opened again with its sound.
    page.eval("window.hcWatchAsked();");
    const again = frame(page);
    assert.ok(again);
    assert.notEqual(again, f, "a new player, not the silent one left as it was");
    assert.doesNotMatch(again!.src ?? "", /mute=1/);
  });
});
