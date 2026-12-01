import assert from "node:assert/strict";
import { createContext, runInContext } from "node:vm";
import { afterEach, describe, it } from "node:test";
import { DEFAULT_CONTEXT, SHARED_ASSETS, appShellPage, directoryPage, homePage, livePage, resultsPage } from "../src/pages.js";
import { MemoryStore } from "../src/store.js";
import { FakePage, pageParts, type FakeNode } from "./driverexp-rp1-fakepage.js";
import { call, start, type Harness } from "./helpers.js";
import { FakeAudioWorld } from "./listen-fake-audio.js";
import { withSharedInline } from "./pagescript.js";

/**
 * BUG HUNT 27 (30 Nov 2026), the phones' pages:
 *  - M3: "Turn your phone upright" could draw inside the small live video
 *    over the other tabs of the home-screen app (html.hcmini), a frame wider
 *    than it is tall, so a phone held upright matched the sideways rule.
 *  - L12: the clubs directory had no script, so nothing marked a phone and
 *    a phone held sideways there never got the notice.
 *  - L13: Home's Watch, tapped with Listen kept or held, brought Live back
 *    still listening and with no video.
 *  - L14: Open in YouTube left Listen playing.
 */

const VID = "AAAAAAAAAAA";

// ---------------------------------------------------------------- M3

describe("bug hunt 27 M3: the small video never draws Turn your phone upright", () => {
  const css = SHARED_ASSETS["app.css"]!.body;

  it("the notice's rule leaves out the small video's frame (html.hcmini)", () => {
    assert.ok(css.includes('html.hc-phone:not(.hcmini) body::after { content: "Turn your phone upright"'));
    assert.doesNotMatch(css, /html\.hc-phone body::after/, "no rule left that draws it in every frame");
  });

  it("the wide video still hides the notice: its rule ties and comes later", () => {
    const notice = css.indexOf("html.hc-phone:not(.hcmini) body::after {");
    const wide = css.indexOf("html.hc-phone.hcwide body::after { display: none; }");
    assert.ok(notice >= 0 && wide > notice);
  });

  it("the clubs directory, which inlines the style, has the same rule", () => {
    const page = directoryPage([]);
    assert.ok(page.includes("html.hc-phone:not(.hcmini) body::after"));
    assert.doesNotMatch(page, /html\.hc-phone body::after/);
  });
});

// ---------------------------------------------------------------- L12

let harness: Harness | undefined;

afterEach(async () => {
  await harness?.close();
  harness = undefined;
});

/** The directory's own script, run on a stand-in screen: the classes it puts on <html>. */
function markOn(script: string, w: number, h: number, touch: number, framed = false): string[] {
  const added: string[] = [];
  const win: { top?: unknown } = {};
  win.top = framed ? {} : win;
  runInContext(script, createContext({
    window: win,
    screen: { width: w, height: h },
    navigator: { maxTouchPoints: touch },
    document: { documentElement: { classList: { add: (c: string) => added.push(c) } } },
  }));
  return added;
}

describe("bug hunt 27 L12: the clubs directory marks a phone", () => {
  it("carries the phone check under the page's own nonce, the one its policy allows", async () => {
    harness = await start(new MemoryStore());
    const answer = await call(harness, "GET", "/clubs");
    assert.equal(answer.status, 200);
    const tag = /<script nonce="([^"]+)">([\s\S]*?)<\/script>/.exec(answer.text);
    assert.ok(tag, "a script on the page");
    assert.ok(tag[1]!.length > 0, "a nonce, not an empty one");
    const policy = answer.headers["content-security-policy"] ?? "";
    assert.ok(policy.includes(`'nonce-${tag[1]}'`), "the same nonce as the page's policy, or a phone would block it");
    assert.equal((answer.text.match(/<script/g) ?? []).length, 1, "and nothing else");

    assert.deepEqual(markOn(tag[2]!, 844, 390, 5), ["hc-phone"], "a phone held sideways gets the notice");
    assert.deepEqual(markOn(tag[2]!, 390, 844, 5), ["hc-phone"], "a phone upright (the style decides when)");
    assert.deepEqual(markOn(tag[2]!, 1920, 1080, 10), [], "a touch laptop, never");
    assert.deepEqual(markOn(tag[2]!, 390, 844, 5, true), [], "in a frame, never");
  });

  it("keeps nothing in the browser and asks nothing", () => {
    const page = directoryPage([], "abc");
    const script = /<script nonce="abc">([\s\S]*?)<\/script>/.exec(page)?.[1] ?? "";
    assert.ok(script.includes("hc-phone"));
    assert.doesNotMatch(script, /localStorage|sessionStorage|fetch\(|cookie/);
  });
});

// ---------------------------------------------------------------- L13

// The tabs' own code, run by itself as test/bughunt26-pages.test.ts runs it.
const shell = withSharedInline(appShellPage("acme-rc", "Acme RC"));
const engine = /const HC_HOME = [\s\S]*?\nfunction hcHushListen\(\) \{[\s\S]*?\n\}\n/.exec(shell)?.[0] ?? "";

interface TabWindow {
  location: URL;
  hcListening?: () => boolean;
  hcWatching?: () => boolean;
  hcMini?: (on: boolean) => void;
  hcWatchAsked?: () => void;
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

/** The tabs with Live (listening) and Home: in the home-screen app (Live kept) or a phone's browser (Live holding the bar). */
function liveListeningUnderHome(held: boolean) {
  assert.ok(engine.length > 0, "the tabs' code");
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
  const self = { asked: 0 } as { asked: number; hcWatchAsked?: () => void };
  self.hcWatchAsked = () => { self.asked += 1; };
  const context = createContext({
    CLUB: "acme-rc", CLUB_NAME: "Acme RC", SHELL: !held, FRAMED: false, URL,
    window: self, location: { origin: "https://relay.test", pathname: "/c/acme-rc/live", search: "", hash: "" },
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
  runInContext(`${engine}\nthis.peek = () => ({ hcKept, hcShown, hcHeld });`, context);
  const run = (code: string) => runInContext(code, context);
  let asked = 0;
  let liveTab: TabFrame | undefined;
  if (held) {
    // A phone's browser: the Live page itself holds the bar while it listens.
    run("hcHold();");
  } else {
    run("hcStage = document.createElement('div');");
    run("hcGo('/c/acme-rc/live');");
    liveTab = frames[0]!;
    liveTab.onload!();
    liveTab.contentWindow.hcWatching = () => false;
    liveTab.contentWindow.hcListening = () => true;
    liveTab.contentWindow.hcMini = () => {};
    liveTab.contentWindow.hcWatchAsked = () => { asked += 1; };
  }
  run("hcGo('/c/acme-rc');");
  const home = frames.at(-1)!;
  home.onload!();
  while (rafs.length > 0) rafs.shift()!();
  return { run, liveTab, home, asked: () => (held ? self.asked : asked) };
}

describe("bug hunt 27 L13: Home's Watch reaches the Live page kept for its Listen", () => {
  it("in the home-screen app: Live comes back and is asked to watch", () => {
    const t = liveListeningUnderHome(false);
    assert.equal(t.liveTab!.className, "hckept", "kept out of sight, listening");

    t.run("hcGo('/c/acme-rc/live?watch=1');");

    assert.equal(t.liveTab!.className, "", "Live is on show");
    assert.equal(t.run("peek().hcShown") === t.liveTab, true);
    assert.equal(t.asked(), 1, "and told Watch was tapped");
  });

  it("in a phone's browser: the Live page holding the bar takes it back and is asked to watch", () => {
    const t = liveListeningUnderHome(true);
    assert.equal(t.run("peek().hcHeld"), true);

    t.run("hcGo('/c/acme-rc/live?watch=1');");

    assert.equal(t.run("peek().hcHeld"), false, "a page again");
    assert.equal(t.asked(), 1);
  });

  // Lookback (30 Nov 2026): Home's Watch leaves ?watch=1 in the bar's address,
  // so Back onto Live later went through hcGo with it and stopped Listen.
  it("Back onto a Live address that still says watch=1 brings Live back as it was, still listening", () => {
    const t = liveListeningUnderHome(false);
    t.run("hcGo('/c/acme-rc/live?watch=1', true);");
    assert.equal(t.liveTab!.className, "", "Live is on show");
    assert.equal(t.asked(), 0, "Back is not a tap on Watch");
  });

  it("Back is passed as Back by the tabs' own history handler", () => {
    assert.match(engine, /hcGo\(path, true\);\s*return;/);
    assert.match(engine, /hcCount\('back_used'\); hcGo\(path, true\);/);
  });

  it("the Live tab tapped on its own brings Live back as it was, still listening", () => {
    const t = liveListeningUnderHome(false);
    t.run("hcGo('/c/acme-rc/live');");
    assert.equal(t.liveTab!.className, "");
    assert.equal(t.asked(), 0, "nothing asked of it");
  });
});

interface Answers { live: string | null }

/** The Live page with its real Listen player, on a stand-in phone that can play sound. */
async function liveWithListen(answers: Answers) {
  const { html, script } = pageParts(livePage("acme-rc", "Acme RC", { ...DEFAULT_CONTEXT, look: { ...DEFAULT_CONTEXT.look, listening: true } }));
  const page = new FakePage(html, async (url) => (url.endsWith("/video/live")
    ? { status: 200, body: { ok: true, live: answers.live } }
    : { status: 404 }), {});
  page.eval(`(function () {
    const has = new Set();
    document.documentElement.classList = {
      contains: (c) => has.has(c), add: (c) => { has.add(c); }, remove: (c) => { has.delete(c); },
      toggle: (c, on) => { if (on) has.add(c); else has.delete(c); },
    };
  })();`);
  page.run(script);
  await page.settle();

  const sound = new FakeAudioWorld();
  const { AudioContext, Audio, atob } = sound.globals();
  sound.bufferLength = 3 * 44100;
  const world = page.eval("this") as Record<string, unknown> & { window: Record<string, unknown> };
  Object.assign(world, { Audio, atob });
  Object.assign(world.window, { AudioContext, setInterval: world.setInterval, clearInterval: world.clearInterval });

  const frame = (): FakeNode | undefined => page.get("hcdock").find((n) => n.tagName === "IFRAME")[0];
  return {
    page, frame,
    listening: () => page.eval("window.hcListening()") === true,
    async tapListen(): Promise<void> {
      sound.inPress = true;
      try { page.get("listenbtn").click(); } finally { sound.inPress = false; }
      for (let i = 0; i < 20; i++) await new Promise((done) => setImmediate(done));
    },
  };
}

const nightMemory = (page: FakePage): string => (JSON.parse(page.store.get("hc-video-dock:acme-rc") ?? "{}") as { state?: string }).state ?? "";

describe("bug hunt 27 L13: the Live page takes Home's Watch as a tap on Watch live", () => {
  it("Listen stops and the video docks with its sound", async () => {
    const p = await liveWithListen({ live: VID });
    await p.tapListen();
    assert.equal(p.listening(), true);
    assert.equal(p.frame(), undefined);

    p.page.eval("window.hcWatchAsked();");

    assert.equal(p.listening(), false, "one tap stops the other");
    const f = p.frame();
    assert.ok(f, "the video docked");
    assert.doesNotMatch((f as unknown as { src: string }).src, /mute=1/, "with its sound: the tap asked for it");
    assert.equal(nightMemory(p.page), "open");
  });

  it("overrules an earlier Listen tap that gave the video up", async () => {
    const p = await liveWithListen({ live: VID });
    p.page.get("hcwatch").find((n) => n.tagName === "BUTTON" && /Watch live/.test(n.textContent))[0]!.click();
    await p.tapListen();
    assert.equal(nightMemory(p.page), "closed", "kept closed for Listen");

    p.page.eval("window.hcWatchAsked();");

    assert.equal(p.listening(), false);
    assert.ok(p.frame(), "the video is back");
  });

  it("with no stream known yet, Listen stops and the next look docks the video", async () => {
    const answers: Answers = { live: null };
    const p = await liveWithListen(answers);
    await p.tapListen();

    p.page.eval("window.hcWatchAsked();");
    assert.equal(p.listening(), false);
    assert.equal(p.frame(), undefined, "nothing to dock yet");

    answers.live = VID;
    await p.page.advance(61_000);
    assert.ok(p.frame(), "docked once the stream is on");
  });
});

// ---------------------------------------------------------------- L14

async function resultsWith(framed: boolean): Promise<FakePage> {
  const { html, script } = pageParts(resultsPage("acme-rc", "Acme RC"));
  const page = new FakePage(html, async () => ({ status: 404 }));
  if (framed) {
    page.eval(`(function () {
      const has = new Set();
      document.documentElement.classList = {
        contains: (c) => has.has(c), add: (c) => { has.add(c); }, remove: (c) => { has.delete(c); },
        toggle: (c, on) => { if (on) has.add(c); else has.delete(c); },
      };
    })();
    this.drops = 0;
    this.parent = {
      document: { documentElement: { classList: { contains: (c) => c === 'hcshell' } }, getElementById: () => null },
      hcDropKept: () => { drops++; },
    };`);
  }
  page.run(script);
  await page.settle();
  assert.equal(page.eval("FRAMED"), framed);
  return page;
}

describe("bug hunt 27 L14: Open in YouTube stops Listen", () => {
  it("an open-only race video's link stops Listen on this page", async () => {
    const page = await resultsWith(false);
    page.eval("window.stops = 0; window.hcStopListen = () => { window.stops++; };");
    const link = page.eval(`hcVideoLink({ id: '${VID}', t: 61, end: 90, openOnly: true }, 'Open in YouTube at this race', 'Open it')`) as FakeNode;
    link.click();
    assert.equal(page.eval("window.stops"), 1);
  });

  it("and the Listen kept on Live, under the home-screen app's bar", async () => {
    const page = await resultsWith(true);
    const link = page.eval(`hcVideoLink({ id: '${VID}', t: 61, end: 90, openOnly: true }, 'Open in YouTube at this race', 'Open it')`) as FakeNode;
    link.click();
    assert.equal(page.eval("drops"), 1, "the bar's page was told to stop the kept Listen");
  });

  it("Live's own open-only Open in YouTube stops its Listen", async () => {
    const { html, script } = pageParts(livePage("acme-rc", "Acme RC"));
    const page = new FakePage(html, async (url) => (url.includes("/video/live") ? { status: 200, body: { ok: true, live: VID, openOnly: true } } : { status: 404 }), {});
    page.run(script);
    await page.settle();
    page.eval("window.stops = 0; window.hcStopListen = () => { window.stops++; };");
    const a = page.get("hcwatch").find((n) => n.tagName === "A" && /^Open in YouTube$/.test(n.textContent))[0];
    assert.ok(a, "the link");
    a.click();
    assert.equal(page.eval("window.stops"), 1);
  });

  it("the race video sheet's Open in YouTube stops it too", async () => {
    const page = await resultsWith(false);
    page.eval("window.stops = 0;");
    const sheet = page.eval(`hcVideoSheet({ id: '${VID}', t: 1, end: 200 }, { title: 'A Main' })`) as FakeNode;
    assert.ok(sheet);
    // Set after the sheet, which may have stopped Listen as it began playing.
    page.eval("window.stops = 0; window.hcStopListen = () => { window.stops++; };");
    const out = page.body.find((n) => n.tagName === "A" && /^Open in YouTube$/.test(n.textContent))[0];
    assert.ok(out, "the sheet's link");
    out.click();
    assert.equal(page.eval("window.stops"), 1);
  });

  it("Home's open-only Live on YouTube now link stops it", () => {
    const HOME = withSharedInline(homePage("acme-rc", "Acme RC"));
    const from = HOME.indexOf("function homeLiveDraw() {");
    const to = HOME.indexOf("\n}\n", from) + 3;
    assert.ok(from > 0, "Home's live link");
    const clicks: Array<() => void> = [];
    let hushed = 0;
    const el = (): Record<string, unknown> => {
      const e: Record<string, unknown> = {
        className: "", textContent: "", href: "", target: "", rel: "",
        classList: { add() {} },
        setAttribute() {}, getAttribute: () => null,
        addEventListener: (type: string, run: () => void) => { if (type === "click") clicks.push(run); },
        insertAdjacentElement() {},
      };
      return e;
    };
    const hero = el();
    const context = createContext({
      now: { querySelector: (s: string) => (s === ".hero.live" ? hero : null), querySelectorAll: () => [] },
      homeLive: { id: VID, openOnly: true },
      homeLiveGoodAt: Date.now(),
      HOME_LIVE_KEPT_MS: 60000,
      BASE: "/c/acme-rc",
      Date, Array, encodeURIComponent,
      document: { createElement: el },
      hcCount() {},
      hcVideoOnYouTubeNote: el,
      hcHushForYouTube: () => { hushed++; },
    });
    runInContext(`${HOME.slice(from, to)}\nhomeLiveDraw();`, context);
    assert.equal(clicks.length, 1, "the open-only link, drawn");
    assert.equal(hushed, 0);
    clicks[0]!();
    assert.equal(hushed, 1, "a tap on it stops Listen");
  });
});
