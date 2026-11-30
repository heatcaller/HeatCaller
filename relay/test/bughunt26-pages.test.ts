import assert from "node:assert/strict";
import { createContext, runInContext } from "node:vm";
import { afterEach, describe, it } from "node:test";
import { appShellPage, homePage, livePage } from "../src/pages.js";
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
 *    had its sound, started Listen without muting the video.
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
async function live(answers: Answers, framed = false): Promise<FakePage> {
  const { html, script } = pageParts(livePage("acme-rc", "Acme RC"));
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

const HOME = withSharedInline(homePage("acme-rc", "Acme RC"));

function fn(source: string, name: string): string {
  const match = new RegExp(`function ${name}\\([^)]*\\) \\{[\\s\\S]*?\\n\\}`).exec(source);
  assert.ok(match, `the page has ${name}()`);
  return match[0];
}

interface Posted { event?: string; func?: string; args?: unknown[] }

/** hcVideoAutoplay against a stand-in for YouTube's frame, on a page with a Listen that can be on or off. */
function player(options: string, loaded = true) {
  const posted: Posted[] = [];
  let onMessage: ((e: unknown) => void) | undefined;
  let onLoad: (() => void) | undefined;
  const made: { className: string; textContent: string; click: (() => void) | undefined }[] = [];
  const listen = { on: false, stops: 0 };
  const contentWindow = { postMessage: (text: string) => { posted.push(JSON.parse(text) as Posted); } };
  const frame = {
    isConnected: true,
    contentWindow,
    addEventListener: (type: string, run: () => void) => { if (type === "load") onLoad = run; },
  };
  const window: { hcListening: () => boolean; hcStopListen: () => void; hcStartListen: () => void; hcVideoQuiet?: () => void } = {
    hcListening: () => listen.on,
    hcStopListen: () => { listen.on = false; listen.stops += 1; },
    hcStartListen: () => { listen.on = true; },
  };
  const context = createContext({
    HC_YT, frame, box: { appendChild() {} }, JSON, Date, window,
    document: {
      createElement: () => {
        const e = { hidden: false, className: "", textContent: "", type: "", click: undefined as (() => void) | undefined, setAttribute() {}, addEventListener(type: string, run: () => void) { if (type === "click") e.click = run; }, appendChild() {} };
        made.push(e);
        return e;
      },
    },
    addEventListener: (type: string, run: (e: unknown) => void) => { if (type === "message") onMessage = run; },
    removeEventListener() {},
    setInterval: () => 1,
    clearInterval() {},
  });
  const consts = [...new Set([...HOME.matchAll(/^const HC_VIDEO_[A-Z_]+ = \d+;$/gm)].map((m) => m[0]))];
  runInContext([...consts, ...["hcVideoRefused", "hcVel", "hcVideoAutoplay"].map((n) => fn(HOME, n)), `hcVideoAutoplay(frame, box, ${options});`].join("\n"), context);
  if (loaded) onLoad?.();

  return {
    window, frame, listen,
    /** YouTube's frame finishes loading (for a player made with loaded = false). */
    load(): void { onLoad!(); },
    /** A tap on one of the Sound switch's buttons: Video, Listen or Off. */
    pick(label: string): void { made.find((m) => m.textContent === label)!.click!(); },
    get sound(): string { return made[0]!.className; },
    says(info: Record<string, unknown>): void {
      onMessage!({ origin: HC_YT, source: contentWindow, data: JSON.stringify({ event: "infoDelivery", info }) });
    },
    commands: () => posted.filter((p) => p.event === "command").map((p) => p.func),
    forget(): void { posted.length = 0; },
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
  const quiet = { asked: 0 };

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
      // The docked live player's hook (hcVideoAutoplay).
      hcVideoQuiet: () => { quiet.asked += 1; },
    },
    setTimeout: (run: () => void, ms: number) => setTimeout(run, ms >= 5000 ? ms : 0),
    clearTimeout,
    Date,
    fetch: async () => ({ ok: true, json: async () => ({ items: [], meta: true }) }),
  });
  runInContext(script.slice(from), context);

  return {
    btn, note, quiet,
    listening: () => runInContext("window.hcListening()", context) === true,
    async press(): Promise<void> {
      sound.inPress = true;
      try { listeners.forEach((run) => run()); } finally { sound.inPress = false; }
      await settle();
    },
    async stopFromElsewhere(): Promise<void> { runInContext("window.hcStopListen()", context); await settle(); },
  };
}

describe("bug hunt 26 #10: a tap on Listen live mutes the docked video", () => {
  it("the live player mutes on Listen's word, and the Sound switch shows Listen", () => {
    const p = player("{ listen: true }");
    p.says({ playerState: 1, muted: false });
    assert.ok(p.sound.startsWith("hcvsound video"), "the video has its sound");
    assert.equal(typeof p.window.hcVideoQuiet, "function", "the live player offers Listen a way to mute it");

    // The driver taps Listen live on the page: Listen is on, and says so.
    p.forget();
    p.listen.on = true;
    p.window.hcVideoQuiet!();

    assert.deepEqual(p.commands(), ["mute"], "the video goes quiet, still playing");
    assert.equal(p.sound, "hcvsound listen muted", "the switch shows Listen");
    assert.equal(p.listen.stops, 0, "Listen is never stopped by this");
  });

  it("drops a hand-over still waiting, so the video's sound starting does not stop the Listen just chosen", () => {
    const p = player("{ listen: true, handOver: true }");
    p.listen.on = true;
    p.window.hcVideoQuiet!();

    // The player's sound starts a moment later all the same.
    p.says({ playerState: 1, muted: false });

    assert.equal(p.listen.stops, 0);
    assert.equal(p.listen.on, true);
  });

  it("still hands over from Listen to the video when nobody taps Listen (S2)", () => {
    const p = player("{ listen: true, handOver: true }");
    p.listen.on = true;
    p.says({ playerState: 1, muted: false });
    assert.equal(p.listen.stops, 1);
  });

  it("lookback: Listen live tapped before the frame has loaded is said again once it loads", () => {
    const p = player("{ listen: true }", false);
    p.listen.on = true;
    p.window.hcVideoQuiet!();

    p.forget();
    p.load();
    const said = p.commands();
    assert.ok(said.includes("mute"), "the new player is told to mute");
    assert.ok(said.indexOf("mute") < said.indexOf("playVideo"), "before it is asked to play");
  });

  it("lookback: Listen live tapped before the player's first answer is said again at that answer, and its own 'not muted' does not light Video", () => {
    const p = player("{ listen: true }");
    p.listen.on = true;
    p.window.hcVideoQuiet!();

    // The player wakes: it never heard the mute, and starts with its sound.
    p.forget();
    p.says({ playerState: -1, muted: false });
    assert.deepEqual(p.commands().filter((c) => c === "mute" || c === "playVideo").slice(0, 2), ["mute", "playVideo"], "muted again, then asked to play");
    p.forget();
    p.says({ playerState: 1, muted: false });
    assert.deepEqual(p.commands(), ["mute"], "and told again each time it says it has its sound");
    assert.equal(p.sound, "hcvsound listen muted", "the switch still shows Listen");
    assert.equal(p.listen.stops, 0, "and Listen plays on");

    // Once it has said it is muted, a later 'not muted' is the driver's own doing.
    p.says({ playerState: 1, muted: true });
    p.says({ playerState: 1, muted: false });
    assert.ok(p.sound.startsWith("hcvsound video"), "the driver turned the video's sound on in the player");
    assert.equal(p.listen.stops, 0, "which never switches Listen off");
    p.forget();
    p.load();
    assert.ok(!p.commands().includes("mute"), "and a frame loaded again is not muted against that choice");
  });

  it("lookback: the switch's own Listen and Off, picked before the first answer, are said again too", () => {
    for (const label of ["Listen", "Off"]) {
      const p = player("{ listen: true }");
      p.pick(label);
      p.forget();
      p.says({ playerState: 1, muted: false });
      assert.ok(p.commands().includes("mute"), label + ": muted again at the first answer");
      assert.ok(p.sound.endsWith(" muted"), label + ": the video is not shown as having its sound");
    }
  });

  it("lookback: the Video pick clears it, so the player is not muted again and its sound counts", () => {
    const p = player("{ listen: true }", false);
    p.listen.on = true;
    p.window.hcVideoQuiet!();
    p.pick("Video");
    assert.equal(p.listen.on, false, "Video stops Listen, as before");

    p.forget();
    p.load();
    p.says({ playerState: 1, muted: false });
    assert.ok(!p.commands().includes("mute"), "no mute after the driver chose the video's sound");
    assert.equal(p.sound, "hcvsound video", "Video is lit");
  });

  it("lookback: a player put back by itself, muted, still never switches Listen off", () => {
    const p = player("{ listen: true, startMuted: true }");
    p.listen.on = true;
    p.window.hcVideoQuiet!();
    p.says({ playerState: 1, muted: false });
    p.says({ playerState: 1, muted: true });
    assert.equal(p.listen.stops, 0);
    assert.equal(p.sound, "hcvsound listen muted");
  });

  it("does nothing once the player has gone, and a race video's player offers no such thing", () => {
    const p = player("{ listen: true }");
    p.frame.isConnected = false;
    p.forget();
    p.window.hcVideoQuiet!();
    assert.deepEqual(p.commands(), []);

    assert.equal(player("{}").window.hcVideoQuiet, undefined, "Watch this race has Video and Off only");
  });

  it("Listen live asks the video to go quiet on the tap that turns Listen on, and only that tap", async () => {
    const page = await listenPage();

    await page.press();
    assert.equal(page.listening(), true);
    assert.equal(page.quiet.asked, 1, "muted inside the tap");

    await page.press();
    assert.equal(page.listening(), false);
    assert.equal(page.quiet.asked, 1, "turning Listen off leaves the video alone");

    // The Sound switch's own Listen pick comes through the same tap.
    await page.press();
    await page.stopFromElsewhere();
    assert.equal(page.quiet.asked, 2, "Listen stopped from elsewhere never touches the video");
  });

  it("leaves the video its sound when this phone cannot play Listen at all", async () => {
    const page = await listenPage(false);

    await page.press();

    assert.match(page.note.textContent, /This browser cannot play it\./);
    assert.equal(page.listening(), false);
    assert.equal(page.quiet.asked, 0);
  });
});
