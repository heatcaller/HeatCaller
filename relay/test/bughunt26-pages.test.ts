import assert from "node:assert/strict";
import { createContext, runInContext } from "node:vm";
import { afterEach, describe, it } from "node:test";
import { DEFAULT_CONTEXT, appShellPage, livePage } from "../src/pages.js";
import { MemoryStore } from "../src/store.js";
import { FakePage, pageParts, type FakeNode } from "./driverexp-rp1-fakepage.js";
import { ACME_TOKEN, call, start, type Harness } from "./helpers.js";
import { FakeAudioWorld } from "./listen-fake-audio.js";
import { pageScriptMatch, withSharedInline } from "./pagescript.js";

/**
 * BUG HUNT 26 (30 Nov 2026, the streaming work), the phones' pages:
 *  - #9: a race video closed the small live video, and the Live page's own
 *    20-second look put it back, so two pictures showed (in the home-screen
 *    app with Listen on, inside a frame nobody could see).
 *  - #10: the page's own Listen live button, tapped while the docked video
 *    had its sound, started Listen over it: the announcer twice. Fixed on
 *    this branch by muting the video; main then took the Sound switch away
 *    (30 Nov 2026, Asher: "tapping one or the other should auto stop the
 *    other"), so a tap on Listen now closes the video and a tap on the video
 *    stops Listen. The tests here prove the announcer is still never heard
 *    twice, on the page as it now is.
 *  - #36: "Watch the last race" tapped in the small window of the
 *    home-screen app opened nothing.
 */

const HC_YT = "https://www.youtube-nocookie.com";
const RACE = { id: "BBBBBBBBBBB", t: 0, end: 300 };

function buttonIn(root: FakeNode, words: RegExp): FakeNode {
  const b = root.find((n) => n.tagName === "BUTTON" && words.test(n.textContent + " " + (n.getAttribute("aria-label") ?? "")))[0];
  assert.ok(b, `a button ${words}`);
  return b;
}

interface Answers { live: string | null; last?: { title: string; video: typeof RACE } }

/**
 * The Live page on a stand-in phone. framed: as a tab under the home-screen
 * app's bar, with a stand-in for the bar's page that writes down what it is
 * asked (this.asked) and answers "is a race video showing?" from
 * this.raceShown.
 */
async function live(answers: Answers, framed = false, listening = false): Promise<FakePage> {
  const { html, script } = pageParts(listening
    ? livePage("acme-rc", "Acme RC", { ...DEFAULT_CONTEXT, look: { ...DEFAULT_CONTEXT.look, listening: true } })
    : livePage("acme-rc", "Acme RC"));
  const page = new FakePage(html, async (url) => (url.endsWith("/video/live")
    ? { status: 200, body: { ok: true, live: answers.live, last: answers.last } }
    : { status: 404 }), {});

  // The page's <html> with a class list, as a phone's has (the stand-in has none).
  page.eval(`(function () {
    const has = new Set();
    document.documentElement.classList = {
      contains: (c) => has.has(c),
      add: (c) => { has.add(c); },
      remove: (c) => { has.delete(c); },
      toggle: (c, on) => { if (on) has.add(c); else has.delete(c); },
    };
  })();`);

  if (framed) {
    page.eval(`this.asked = [];
    this.raceShown = false;
    this.parent = {
      document: { documentElement: { classList: { contains: (c) => c === 'hcshell' } }, getElementById: () => null },
      // The tabs bringing the kept page back: it is a page again, not the small window.
      hcGo: (path) => { asked.push('go ' + path); window.hcMini(false); },
      hcMiniGone: () => { asked.push('gone'); },
      hcCloseKeptVideo: () => { asked.push('close kept'); },
      hcKeptVideoBack: () => { asked.push('back'); },
      hcKeptDocked: (w) => { asked.push(w === window ? 'docked' : 'docked by a stranger'); },
      hcRaceVideoShown: () => raceShown,
    };`);
  }

  page.run(script);
  await page.settle();
  assert.equal(page.eval("FRAMED"), framed, framed ? "under the bar's page" : "a page of its own");
  return page;
}

const watching = (page: FakePage): boolean => page.eval("window.hcWatching()") === true;
const nightMemory = (page: FakePage): string => (JSON.parse(page.store.get("hc-video-dock:acme-rc") ?? "{}") as { state?: string }).state ?? "";
const dockFrame = (page: FakePage): { src: string } | undefined => page.get("hcdock").find((n) => n.tagName === "IFRAME")[0] as unknown as { src: string } | undefined;

// ---------------------------------------------------------------- #9

describe("bug hunt 26 #9: the live video stays away while a race video is open", () => {
  it("is not put back by the Live page's own look while a race video is open, and is never written as closed", async () => {
    const page = await live({ live: "AAAAAAAAAAA" });
    buttonIn(page.get("hcwatch"), /Watch live/).click();
    assert.equal(nightMemory(page), "open");

    // A race video opens on this page: the live one closes.
    assert.ok(page.eval(`hcVideoSheet(${JSON.stringify(RACE)}, { title: 'A Main' })`), "the race video opened");
    assert.equal(watching(page), false, "one window, never two");

    await page.advance(61_000);

    assert.equal(watching(page), false, "three looks later the live video is still away");
    assert.equal(dockFrame(page), undefined, "no second player");
    assert.equal(nightMemory(page), "open", "not closed for the night");
  });

  it("comes back as soon as the race video is shut - by itself, so without sound", async () => {
    const page = await live({ live: "AAAAAAAAAAA" });
    buttonIn(page.get("hcwatch"), /Watch live/).click();
    const sheet = page.eval(`hcVideoSheet(${JSON.stringify(RACE)}, { title: 'A Main' })`) as FakeNode;
    await page.advance(21_000);
    assert.equal(watching(page), false);

    buttonIn(sheet, /Close/).click();

    assert.equal(watching(page), true, "back at once, not at the next look");
    assert.match(dockFrame(page)!.src, /\/embed\/AAAAAAAAAAA\?autoplay=1&mute=1/, "put back by itself: muted (S3)");
  });

  it("comes back at the next look when the race video went without being shut", async () => {
    const page = await live({ live: "AAAAAAAAAAA" });
    buttonIn(page.get("hcwatch"), /Watch live/).click();
    page.eval(`hcVideoSheet(${JSON.stringify(RACE)}, { title: 'A Main' })`);
    // Gone with its tab: nobody tapped Close, so nothing was told.
    page.eval("hcVideoShut = null;");
    assert.equal(watching(page), false);

    await page.advance(21_000);

    assert.equal(watching(page), true, "nothing is remembered that could keep it away for good");
  });

  it("does not put the live video back in between when one race video replaces another", async () => {
    const page = await live({ live: "AAAAAAAAAAA" });
    buttonIn(page.get("hcwatch"), /Watch live/).click();
    page.eval("this.backs = 0; (function () { const was = window.hcVideoBack; window.hcVideoBack = () => { backs += 1; was(); }; })();");
    page.eval(`hcVideoSheet(${JSON.stringify(RACE)}, { title: 'A Main' })`);
    const second = page.eval(`hcVideoSheet(${JSON.stringify({ ...RACE, id: "CCCCCCCCCCC" })}, { title: 'B Main' })`) as FakeNode;

    assert.equal(page.eval("backs"), 0);
    assert.equal(watching(page), false);

    buttonIn(second, /Close/).click();
    assert.equal(page.eval("backs"), 1);
    assert.equal(watching(page), true);
  });

  it("stays closed for the night when the driver closed it, race video or not", async () => {
    const page = await live({ live: "AAAAAAAAAAA" });
    buttonIn(page.get("hcwatch"), /Watch live/).click();
    buttonIn(page.get("hcdock"), /Close the player/).click();
    assert.equal(nightMemory(page), "closed");

    const sheet = page.eval(`hcVideoSheet(${JSON.stringify(RACE)}, { title: 'A Main' })`) as FakeNode;
    buttonIn(sheet, /Close/).click();
    await page.advance(21_000);

    assert.equal(watching(page), false, "their Close still stands");
  });

  it("kept by the home-screen app, asks the bar's page whether a race video is showing on the tab in front", async () => {
    const page = await live({ live: "AAAAAAAAAAA" }, true);
    buttonIn(page.get("hcwatch"), /Watch live/).click();

    // Watch this race on another tab: the bar's page closes the kept video.
    page.eval("raceShown = true; window.hcCloseVideo();");
    await page.advance(41_000);
    assert.equal(watching(page), false, "still away: the race video is on the tab in front");
    assert.equal(nightMemory(page), "open");

    // Shut over there: the bar's page passes it on.
    page.eval("raceShown = false; asked.length = 0; window.hcVideoBack();");
    assert.equal(watching(page), true);
    assert.deepEqual([...(page.eval("asked") as string[])], ["docked"], "and the bar's page is told, so a page kept out of sight is shown small");
  });

  // The finding's own case: a phone's browser, Live holding the bar, Watch this race on the tab over it.
  it("holding the bar in a phone's browser, stays away while the tab over it plays a race video, then comes back", async () => {
    const page = await live({ live: "AAAAAAAAAAA" });
    buttonIn(page.get("hcwatch"), /Watch live/).click();
    page.eval("hcHold(); this.raceOver = true; hcShown = { contentWindow: { hcRaceVideoHere: () => raceOver } };");
    assert.equal(page.eval("hcKept"), "self");

    // The tab over it opens a race video: its hcCloseLiveVideo asks this.
    page.eval("window.hcCloseKeptVideo();");
    assert.equal(watching(page), false);
    await page.advance(41_000);
    assert.equal(watching(page), false, "not put back over the race video");
    assert.equal(nightMemory(page), "open");

    // Shut there: that page's hcLiveVideoBack asks this.
    page.eval("raceOver = false; window.hcKeptVideoBack();");
    assert.equal(watching(page), true, "the small window is back");
    assert.match(dockFrame(page)!.src, /autoplay=1&mute=1/);
  });

  it("the race video's page tells the bar's page when it shuts", async () => {
    const page = await live({ live: null }, true);
    const sheet = page.eval(`hcVideoSheet(${JSON.stringify(RACE)}, { title: 'A Main' })`) as FakeNode;
    assert.deepEqual([...(page.eval("asked") as string[])], ["close kept"]);

    buttonIn(sheet, /Close/).click();

    assert.deepEqual([...(page.eval("asked") as string[])], ["close kept", "back"]);
  });
});

// The tabs' own code, run by itself as test/phone-video-follows.test.ts runs it.
const shell = withSharedInline(appShellPage("acme-rc", "Acme RC"));
const engine = /const HC_HOME = [\s\S]*?\nfunction hcHushListen\(\) \{[\s\S]*?\n\}\n/.exec(shell)?.[0] ?? "";

interface TabWindow {
  location: URL;
  hcListening?: () => boolean;
  hcWatching?: () => boolean;
  hcMini?: (on: boolean) => void;
  hcCloseVideo?: () => void;
  hcVideoBack?: () => void;
  hcRaceVideoHere?: () => boolean;
}

interface TabFrame {
  className: string;
  src: string;
  removed: boolean;
  onload: (() => void) | null;
  contentWindow: TabWindow;
  contentDocument: { title: string; querySelectorAll: () => unknown[]; querySelector: () => null };
  addEventListener: (kind: string, f: () => void) => void;
  remove: () => void;
}

/** The home-screen app with Live kept (watching, and listening if asked) and Schedule in front. */
function liveKeptUnderSchedule(listening: boolean) {
  const frames: TabFrame[] = [];
  const rafs: Array<() => void> = [];
  const make = (tag: string): unknown => {
    if (tag !== "iframe") return { className: "", id: "", appendChild: (f: TabFrame) => frames.push(f), setAttribute() {}, remove() {} };
    const f: TabFrame = {
      className: "",
      removed: false,
      onload: null,
      contentWindow: { location: new URL("about:blank") },
      contentDocument: { title: "", querySelectorAll: () => [], querySelector: () => null },
      addEventListener(kind, fn) { if (kind === "load") f.onload = fn; },
      remove() { f.removed = true; },
      get src() { return f.contentWindow.location.href; },
      set src(path: string) { f.contentWindow.location = new URL(path, "https://relay.test"); },
    } as TabFrame;
    return f;
  };
  const context = createContext({
    CLUB: "acme-rc", CLUB_NAME: "Acme RC", SHELL: true, FRAMED: false, URL,
    window: {}, location: { origin: "https://relay.test", pathname: "/c/acme-rc/live", search: "", hash: "" },
    setTimeout: () => 0,
    requestAnimationFrame: (f: () => void) => rafs.push(f),
    getComputedStyle: () => ({ position: "fixed" }),
    history: { replaceState() {} },
    localStorage: { getItem: () => null, setItem() {} },
    meTab: () => {},
    document: {
      title: "Acme RC",
      createElement: make,
      getElementById: () => null,
      querySelector: () => null,
      querySelectorAll: () => [],
      documentElement: { classList: { add() {}, remove() {} } },
      body: { appendChild() {} },
    },
  });
  runInContext(`${engine}\nthis.peek = () => ({ hcKept });`, context);
  const run = (code: string) => runInContext(code, context);

  run("hcStage = document.createElement('div');");
  run("hcGo('/c/acme-rc/live');");
  const liveTab = frames[0]!;
  liveTab.onload!();
  const state = { watching: true, backs: 0 };
  const mini: boolean[] = [];
  liveTab.contentWindow.hcWatching = () => state.watching;
  liveTab.contentWindow.hcListening = () => listening;
  liveTab.contentWindow.hcMini = (on) => { mini.push(on); };
  liveTab.contentWindow.hcCloseVideo = () => { state.watching = false; };
  liveTab.contentWindow.hcVideoBack = () => { state.backs += 1; };
  run("hcGo('/c/acme-rc/schedule');");
  const schedule = frames[1]!;
  schedule.onload!();
  while (rafs.length > 0) rafs.shift()!();
  return { run, liveTab, schedule, state, mini };
}

describe("bug hunt 26 #9: the tabs, for a Live page kept for its Listen", () => {
  it("say a race video is showing when the tab in front has one open", () => {
    const { run, schedule } = liveKeptUnderSchedule(true);
    assert.equal(run("window.hcRaceVideoShown()"), false);

    schedule.contentWindow.hcRaceVideoHere = () => true;
    assert.equal(run("window.hcRaceVideoShown()"), true);

    schedule.contentWindow.hcRaceVideoHere = () => false;
    assert.equal(run("window.hcRaceVideoShown()"), false, "asked each time, never remembered");
  });

  it("do not count the tab in front against the page about to take its place", () => {
    const { run, schedule } = liveKeptUnderSchedule(false);
    run("window.hcCloseKeptVideo();");
    schedule.contentWindow.hcRaceVideoHere = () => true;

    // Live tapped while Schedule still shows its race video: Live is on its way in.
    run("hcGo('/c/acme-rc/live');");

    assert.equal(run("window.hcRaceVideoShown(hcComing.contentWindow)"), false, "Live docks its video as it opens, not a look later");
    assert.equal(run("window.hcRaceVideoShown({})"), true, "anyone else is still told");
  });

  it("pass on that the race video was shut", () => {
    const { run, state } = liveKeptUnderSchedule(true);
    run("window.hcCloseKeptVideo();");
    run("window.hcKeptVideoBack();");
    assert.equal(state.backs, 1);
  });

  it("show a kept page small once it docks the live video again, never leave it playing out of sight", () => {
    const { run, liveTab, state, mini } = liveKeptUnderSchedule(true);
    run("window.hcCloseKeptVideo();");
    assert.equal(liveTab.className, "hckept", "out of sight, Listen carrying on");

    // A stranger's word changes nothing.
    state.watching = true;
    run("window.hcKeptDocked({});");
    assert.equal(liveTab.className, "hckept");

    run("window.hcKeptDocked(peek().hcKept.contentWindow);");
    assert.equal(liveTab.className, "hckept hcmini", "the small window");
    assert.equal(mini.at(-1), true, "told to show only its video");
    assert.equal(liveTab.removed, false);
  });

  it("still let a kept page go when it was only watching (plan T5)", () => {
    const { run, liveTab } = liveKeptUnderSchedule(false);
    run("window.hcCloseKeptVideo();");
    assert.equal(liveTab.removed, true);
    assert.equal(run("peek().hcKept"), null);
    // Nothing kept: being told the race video shut is no trouble.
    run("window.hcKeptVideoBack();");
  });
});

// ---------------------------------------------------------------- #36

describe("bug hunt 26 #36: Watch the last race in the small window", () => {
  /** Watching live as the small window on another tab, then the stream stops. */
  async function stoppedInSmallWindow(small: boolean): Promise<FakePage> {
    const answers: Answers = { live: "AAAAAAAAAAA" };
    const page = await live(answers, true);
    buttonIn(page.get("hcwatch"), /Watch live/).click();
    if (small) page.eval("window.hcMini(true);");
    answers.live = null;
    answers.last = { title: "A Main", video: RACE };
    await page.advance(61_000);
    assert.match(page.get("hcdock").textContent, /The stream has stopped\./);
    page.eval("asked.length = 0;");
    return page;
  }

  it("goes back to Live first, and opens the race video there, in view", async () => {
    const page = await stoppedInSmallWindow(true);

    buttonIn(page.get("hcdock"), /Watch the last race/).click();

    const asked = page.eval("asked") as string[];
    assert.equal(asked[0], "go /c/acme-rc/night", "back to its own tab, as Make the player bigger does");
    assert.ok(!asked.includes("gone"), "the frame it runs in is not taken away or hidden");
    assert.equal(page.eval("document.documentElement.classList.contains('hcmini')"), false, "a page again");
    const sheet = page.body.find((n) => n.className === "hcvideo")[0];
    assert.ok(sheet, "the race video is open on the page");
    assert.match((sheet.find((n) => n.tagName === "IFRAME")[0] as unknown as { src: string }).src, /\/embed\/BBBBBBBBBBB\?/);
  });

  it("on Live itself, opens where it is without moving anywhere", async () => {
    const page = await stoppedInSmallWindow(false);

    buttonIn(page.get("hcdock"), /Watch the last race/).click();

    const asked = page.eval("asked") as string[];
    assert.ok(!asked.some((a) => a.startsWith("go ")), "no tab change");
    assert.ok(page.body.find((n) => n.className === "hcvideo")[0], "the race video is open");
  });
});

// ---------------------------------------------------------------- #10

interface Posted { event?: string; func?: string; args?: unknown[] }

/**
 * The Live page with its real Listen player, on a stand-in phone that can
 * play sound, and with YouTube's frame stood in for: what the page says to
 * the player is written down, and the test speaks as the player.
 */
async function liveWithListen(answers: Answers) {
  const page = await live(answers, false, true);
  const sound = new FakeAudioWorld();
  const { AudioContext, Audio, atob } = sound.globals();
  sound.bufferLength = 3 * 44100;
  const world = page.eval("this") as Record<string, unknown> & { window: Record<string, unknown> };
  const heard: ((e: unknown) => void)[] = [];
  Object.assign(world, { Audio, atob });
  Object.assign(world.window, {
    AudioContext,
    setInterval: world.setInterval,
    clearInterval: world.clearInterval,
  });
  // Messages from YouTube's frame reach the page as they do on a phone.
  world.addEventListener = (type: string, run: (e: unknown) => void) => { if (type === "message") heard.push(run); };
  world.removeEventListener = (type: string, run: (e: unknown) => void) => { if (type === "message" && heard.includes(run)) heard.splice(heard.indexOf(run), 1); };

  const posted = new Map<FakeNode, Posted[]>();
  /** The docked player's frame, made to behave as a phone's does: in the page or not, and able to be spoken to. */
  const frame = (): FakeNode | undefined => {
    const f = page.get("hcdock").find((n) => n.tagName === "IFRAME")[0];
    if (f && !posted.has(f)) {
      const said: Posted[] = [];
      posted.set(f, said);
      Object.defineProperty(f, "isConnected", { get: () => page.get("hcdock").all().includes(f) });
      Object.assign(f, { contentWindow: { postMessage: (text: string) => { said.push(JSON.parse(text) as Posted); } } });
    }
    return f;
  };

  return {
    page, frame,
    listening: () => page.eval("window.hcListening()") === true,
    /** A tap on Listen live (or Stop listening). */
    async tapListen(): Promise<void> {
      sound.inPress = true;
      try { page.get("listenbtn").click(); } finally { sound.inPress = false; }
      await settle();
    },
    /** YouTube's frame finishes loading. */
    load(f: FakeNode): void { f.fire("load"); },
    /** YouTube's player saying something about itself. */
    says(f: FakeNode, info: Record<string, unknown>): void {
      const source = (f as unknown as { contentWindow: unknown }).contentWindow;
      for (const run of [...heard]) run({ origin: HC_YT, source, data: JSON.stringify({ event: "infoDelivery", info }) });
    },
    /** What this player has been told to do. */
    commands: (f: FakeNode) => (posted.get(f) ?? []).filter((x) => x.event === "command").map((x) => x.func),
  };
}

let harness: Harness | undefined;

afterEach(async () => {
  await harness?.close();
  harness = undefined;
});

async function settle(): Promise<void> {
  for (let i = 0; i < 20; i++) await new Promise((done) => setImmediate(done));
}

/** The Live page's Listen player on a stand-in phone, as test/bughunt25-pages.test.ts runs it. */
async function listenPage(canPlay = true) {
  harness = await start(new MemoryStore());
  const opened = await call(harness, "POST", "/api/v1/c/acme-rc/listen/open", { token: ACME_TOKEN, json: { open: true } });
  assert.equal(opened.status, 200);
  const script = pageScriptMatch((await call(harness, "GET", "/c/acme-rc/live")).text)?.[1] ?? "";
  const from = script.indexOf("(function () {\n  const btn = document.getElementById('listenbtn');");
  assert.notEqual(from, -1, "the live page carries the player");

  const listeners: (() => void)[] = [];
  const intervals: { run: () => void; ms: number }[] = [];
  const note = { textContent: "", parentNode: { insertBefore() {} }, nextSibling: null };
  const btn = { textContent: "", addEventListener: (_type: string, run: () => void) => listeners.push(run) };
  const sound = new FakeAudioWorld();
  const { AudioContext, Audio, atob } = sound.globals();
  sound.bufferLength = 3 * 44100;
  const video = { closed: 0, shut: [] as unknown[][] };

  const context = createContext({
    CLUB: "acme-rc",
    Audio,
    atob,
    document: {
      hidden: false,
      getElementById: (id: string) => (id === "listenbtn" ? btn : id === "listennote" ? note : null),
      addEventListener() {},
      createElement: () => ({ textContent: "", className: "", style: { cssText: "" } }),
    },
    window: {
      AudioContext: canPlay ? AudioContext : undefined,
      setInterval: (run: () => void, ms: number) => intervals.push({ run, ms }),
      clearInterval: () => { intervals.length = 0; },
      addEventListener() {},
    },
    // The page's own ways to close the live video and a race video's sheet.
    hcCloseLiveVideo: () => { video.closed += 1; },
    hcVideoShut: (...how: unknown[]) => { video.shut.push(how); },
    setTimeout: (run: () => void, ms: number) => setTimeout(run, ms >= 5000 ? ms : 0),
    clearTimeout,
    Date,
    fetch: async () => ({ ok: true, json: async () => ({ items: [], meta: true }) }),
  });
  runInContext(script.slice(from), context);

  return {
    btn, note, video,
    listening: () => runInContext("window.hcListening()", context) === true,
    async press(): Promise<void> {
      sound.inPress = true;
      try { listeners.forEach((run) => run()); } finally { sound.inPress = false; }
      await settle();
    },
    async stopFromElsewhere(): Promise<void> { runInContext("window.hcStopListen()", context); await settle(); },
  };
}

describe("bug hunt 26 #10: the announcer is never heard twice (one tap, one sound)", () => {
  it("a tap on Listen live while the docked video has its sound closes the video, and Listen plays", async () => {
    const p = await liveWithListen({ live: "AAAAAAAAAAA" });
    buttonIn(p.page.get("hcwatch"), /Watch live/).click();
    const f = p.frame()!;
    assert.doesNotMatch(f.src, /mute=1/, "tapped: the video has its sound");
    p.load(f);
    p.says(f, { playerState: 1, muted: false });
    assert.equal(p.listening(), false);

    await p.tapListen();

    assert.equal(p.listening(), true, "Listen is on");
    assert.equal(watching(p.page), false, "the video closed");
    assert.equal(p.frame(), undefined, "no player left to be heard under Listen");
    assert.equal(p.page.get("hcwatch").hidden, false, "Watch live is there to tap again");
  });

  // The lookback's hole: Listen tapped in the second or two after Watch live,
  // before YouTube's player has loaded and answered. A mute said then was
  // said to nobody, and the player started with its sound. Now there is no
  // player: it is taken away, loaded or not.
  it("Listen live tapped before the player has loaded or answered leaves no player to start with sound", async () => {
    const p = await liveWithListen({ live: "AAAAAAAAAAA" });
    buttonIn(p.page.get("hcwatch"), /Watch live/).click();
    const f = p.frame()!;

    // Not loaded, not answered: the tap comes first.
    await p.tapListen();
    assert.equal(p.listening(), true);
    assert.equal(p.frame(), undefined, "the frame is out of the page before it ever loads");
    assert.equal((f as unknown as { isConnected: boolean }).isConnected, false);

    // Whatever the frame taken away might still say changes nothing.
    p.says(f, { playerState: 1, muted: false });
    assert.equal(p.listening(), true, "Listen plays on");
    assert.ok(!p.commands(f).includes("unMute"), "and it is never given its sound");
    assert.equal(p.frame(), undefined);
  });

  it("the same early tap after the frame loaded but before the player's first answer", async () => {
    const p = await liveWithListen({ live: "AAAAAAAAAAA" });
    buttonIn(p.page.get("hcwatch"), /Watch live/).click();
    const f = p.frame()!;
    p.load(f);

    await p.tapListen();
    const before = p.commands(f).length;
    // The player wakes a moment later and says it is playing with its sound.
    p.says(f, { playerState: -1, muted: false });
    p.says(f, { playerState: 1, muted: false });

    assert.equal(p.frame(), undefined, "it is not in the page to be heard");
    assert.equal(p.commands(f).length, before, "a player that has gone is told nothing more");
    assert.equal(p.listening(), true);
  });

  // WHY (30 Nov 2026, stream follow-ups, asked by Asher): this test used to
  // allow the Live page's own look to dock the video again, muted, after a
  // tap on Listen ("main's choice"). The choice is now made: tapping Listen
  // means done with the video, so it is kept closed as the driver's own
  // Close is, and nothing comes back by itself. More in
  // test/stream-follow-ups.test.ts.
  it("the live video does not come back by itself after a tap on Listen, and Listen is left alone", async () => {
    const p = await liveWithListen({ live: "AAAAAAAAAAA" });
    buttonIn(p.page.get("hcwatch"), /Watch live/).click();
    await p.tapListen();
    assert.equal(p.frame(), undefined);
    assert.equal(nightMemory(p.page), "closed", "kept as the driver's own Close");

    // The Live page's own looks, for a minute.
    await p.page.advance(61_000);

    assert.equal(p.frame(), undefined, "no player put back");
    assert.equal(watching(p.page), false);
    assert.equal(p.listening(), true, "Listen plays on");
  });

  it("a tap on Watch live while Listen is on stops Listen at once", async () => {
    const p = await liveWithListen({ live: "AAAAAAAAAAA" });
    await p.tapListen();
    assert.equal(p.listening(), true);

    buttonIn(p.page.get("hcwatch"), /Watch live/).click();

    assert.equal(p.listening(), false, "the video's sound is this tap's sound");
    assert.doesNotMatch(p.frame()!.src, /mute=1/);
  });

  it("a video put back by itself plays under Listen without sound, and its Tap for sound stops Listen", async () => {
    const p = await liveWithListen({ live: "AAAAAAAAAAA" });
    await p.tapListen();
    assert.equal(p.listening(), true);
    // The safety net (30 Nov 2026, stream follow-ups): a tap on Listen no
    // longer leads here, since it keeps the video closed. The night's memory
    // is set to open by hand, as another window of the same browser could,
    // and the live video is put back by itself as when a race video shuts (#9).
    p.page.store.set("hc-video-dock:acme-rc", JSON.stringify({ day: p.page.eval("hcYmd(new Date(Date.now() - 6 * 3600000))"), state: "open" }));
    p.page.eval("window.hcVideoBack();");
    const f = p.frame()!;
    assert.ok(f, "docked by itself");
    assert.match(f.src, /autoplay=1&mute=1/, "muted");
    p.load(f);
    p.says(f, { playerState: 1, muted: true });
    assert.equal(p.listening(), true, "Listen is never stopped by a player nobody tapped");
    assert.match(p.page.get("hcdock").textContent, /Listen is still on\. The video plays without sound/);

    buttonIn(p.page.get("hcdock"), /Tap for sound/).click();

    assert.equal(p.listening(), false, "Listen stops as the video gets its sound");
    assert.ok(p.commands(f).includes("unMute"));
  });

  it("a tap on Listen live shuts a race video too, and does not put the live video back in the same tap (#9)", async () => {
    const p = await liveWithListen({ live: "AAAAAAAAAAA" });
    buttonIn(p.page.get("hcwatch"), /Watch live/).click();
    assert.equal(nightMemory(p.page), "open");
    p.page.eval(`hcVideoSheet(${JSON.stringify(RACE)}, { title: 'A Main' })`);
    assert.equal(p.page.body.find((n) => n.className === "hcvideo").length, 1, "the race video is open");

    await p.tapListen();

    assert.equal(p.listening(), true);
    assert.equal(p.page.body.find((n) => n.className === "hcvideo").length, 0, "the race video's sheet shut");
    assert.equal(watching(p.page), false, "and no live video docked by the tap that asked for Listen");
    assert.equal(p.page.eval("hcRaceVideoHere()"), false);
  });

  it("the page has no way left to mute the video under Listen, and no Sound switch", () => {
    const html = livePage("acme-rc", "Acme RC", { ...DEFAULT_CONTEXT, look: { ...DEFAULT_CONTEXT.look, listening: true } });
    assert.doesNotMatch(html, /hcVideoQuiet|wantQuiet|quietHeard|Sound from Listen|hcvslabel/);
  });

  it("Listen live closes the videos on the tap that turns Listen on, and only that tap", async () => {
    const page = await listenPage();

    await page.press();
    assert.equal(page.listening(), true);
    assert.equal(page.video.closed, 1, "the live video closed inside the tap");
    assert.deepEqual(page.video.shut, [[false, true]], "a race video shut as replaced, so the live one is not put back by this tap");

    await page.press();
    assert.equal(page.listening(), false);
    assert.equal(page.video.closed, 1, "turning Listen off leaves the video alone");

    await page.press();
    await page.stopFromElsewhere();
    assert.equal(page.video.closed, 2, "Listen stopped from elsewhere never touches the video");
    assert.equal(page.video.shut.length, 2);
  });
});
