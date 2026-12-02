import assert from "node:assert/strict";
import { createContext, runInContext } from "node:vm";
import { afterEach, describe, it } from "node:test";
import { DEFAULT_CONTEXT, appShellPage, dropWatchAsk, frameGoesWide, livePage } from "../src/pages.js";
import { MemoryStore } from "../src/store.js";
import { FakePage, pageParts, type FakeNode } from "./driverexp-rp1-fakepage.js";
import { ACME_TOKEN, call, start, type Harness } from "./helpers.js";
import { FakeAudioWorld } from "./listen-fake-audio.js";
import { pageScriptMatch, withSharedInline } from "./pagescript.js";

/**
 * BUG HUNT 28 (30 Nov 2026), the phones' pages:
 *  - the home-screen app's small video lost its "bigger" and "other corner"
 *    buttons with the phone upright (its own frame matched the sideways rule);
 *  - Back onto a fresh Live still obeyed ?watch=1 and docked a closed video;
 *  - Listen: two stretches with a skipped number between them, fetched
 *    together, played over each other;
 *  - Home's Watch tapped while the small video showed (muted, put back by
 *    itself) stopped Listen and left the video silent.
 */

const VID = "AAAAAAAAAAA";

// ------------------------------------------------- the small video, upright

describe("bug hunt 28: the small video keeps its buttons with the phone upright", () => {
  it("frameGoesWide: the small window is wide only when the phone is sideways", () => {
    assert.equal(frameGoesWide(true, true, false), false, "small, upright");
    assert.equal(frameGoesWide(true, true, true), true, "small, sideways");
    assert.equal(frameGoesWide(true, false, false), true, "Live on show: as before");
    assert.equal(frameGoesWide(false, true, true), false, "no video playing");
  });

  /** Live in the home-screen app's frame on a phone, the top page held upright or sideways. */
  async function framedLive() {
    const { html, script } = pageParts(livePage("acme-rc", "Acme RC"));
    const page = new FakePage(html, async (url) => (url.endsWith("/video/live")
      ? { status: 200, body: { ok: true, live: VID } }
      : { status: 404 }), {});
    page.eval(`(function (world) {
      const set = () => {
        const has = new Set();
        return { has, contains: (c) => has.has(c), add: (c) => { has.add(c); }, remove: (c) => { has.delete(c); },
          toggle: (c, on) => { if (on === undefined) on = !has.has(c); if (on) has.add(c); else has.delete(c); return on; } };
      };
      document.documentElement.classList = set();
      document.documentElement.style = { setProperty() {} };
      const top = set();
      top.add('hcshell');
      world.sideways = false;
      world.turned = [];
      world.topClasses = top.has;
      world.screen = { width: 390, height: 844 };
      navigator.maxTouchPoints = 5;
      world.parent = {
        document: { documentElement: { classList: top }, getElementById: () => null },
        matchMedia: () => ({ get matches() { return world.sideways; }, addEventListener: (k, f) => { if (k === 'change') world.turned.push(f); } }),
        hcKeptDocked() {},
      };
    })(this);`);
    page.run(script);
    await page.settle();
    assert.equal(page.eval("FRAMED"), true, "under the bar");
    const watch = page.get("hcwatch").find((n) => n.tagName === "BUTTON" && /Watch live/.test(n.textContent))[0];
    assert.ok(watch, "Watch live");
    watch.click();
    await page.settle();
    const mine = () => page.eval("document.documentElement.classList.contains('hcwide')") === true;
    const theirs = () => page.eval("topClasses.has('hcwide')") === true;
    return { page, mine, theirs };
  }

  it("upright, the small window's own page is not marked wide; turned sideways it is, and back again", async () => {
    const t = await framedLive();
    assert.equal(t.mine(), true, "Live on show, playing on a phone: as before");

    t.page.eval("window.hcMini(true);");
    assert.equal(t.mine(), false, "the small window, upright: its buttons stay");
    assert.equal(t.theirs(), true, "the page holding it is still marked, its rules checked against the real screen");

    t.page.eval("sideways = true; turned.forEach((f) => f());");
    assert.equal(t.mine(), true, "sideways: the small window fills the screen");

    t.page.eval("sideways = false; turned.forEach((f) => f());");
    assert.equal(t.mine(), false, "upright again");

    t.page.eval("window.hcMini(false);");
    assert.equal(t.mine(), true, "back on Live: as before");
  });
});

// ------------------------------------------------- Back and ?watch=1

describe("bug hunt 28: Back never carries Home's watch=1", () => {
  it("dropWatchAsk takes off watch=1 and keeps the rest", () => {
    assert.equal(dropWatchAsk("/c/acme-rc/live?watch=1"), "/c/acme-rc/live");
    assert.equal(dropWatchAsk("/c/acme-rc/live?a=2&watch=1&b=3#x"), "/c/acme-rc/live?a=2&b=3#x");
    assert.equal(dropWatchAsk("/c/acme-rc/live?watch=1#x"), "/c/acme-rc/live#x");
    assert.equal(dropWatchAsk("/c/acme-rc/live?watch=10"), "/c/acme-rc/live?watch=10");
    assert.equal(dropWatchAsk("/c/acme-rc/results"), "/c/acme-rc/results");
  });

  const shell = withSharedInline(appShellPage("acme-rc", "Acme RC"));
  const engine = /const HC_HOME = [\s\S]*?\nfunction hcHushListen\(\) \{[\s\S]*?\n\}\n/.exec(shell)?.[0] ?? "";

  function tabs() {
    assert.ok(engine.includes("const hcNoWatch = function dropWatchAsk("), "the tabs carry the rule");
    const frames: Array<{ src: string; onload: (() => void) | null; contentWindow: { location: URL }; contentDocument: unknown }> = [];
    const written: string[] = [];
    const make = (tag: string): unknown => {
      if (tag !== "iframe") return { className: "", appendChild: (f: never) => frames.push(f), setAttribute() {}, remove() {} };
      const f = {
        className: "", onload: null as (() => void) | null,
        contentWindow: { location: new URL("about:blank") },
        contentDocument: { title: "", querySelectorAll: () => [], querySelector: () => null },
        addEventListener(kind: string, fn: () => void) { if (kind === "load") f.onload = fn; },
        remove() {},
        get src() { return f.contentWindow.location.href; },
        set src(path: string) { f.contentWindow.location = new URL(path, "https://relay.test"); },
      };
      return f;
    };
    const context = createContext({
      CLUB: "acme-rc", CLUB_NAME: "Acme RC", SHELL: true, FRAMED: false, URL,
      window: {}, location: { origin: "https://relay.test", pathname: "/c/acme-rc/app", search: "", hash: "" },
      setTimeout: () => 0,
      requestAnimationFrame: () => 0,
      getComputedStyle: () => ({ position: "fixed" }),
      history: { replaceState: (_s: unknown, _t: string, path: string) => written.push(path) },
      localStorage: { getItem: () => null, setItem() {} },
      meTab: () => {},
      document: {
        title: "Acme RC", createElement: make, getElementById: () => null, querySelector: () => null, querySelectorAll: () => [],
        documentElement: { classList: { add() {}, remove() {} } }, body: { appendChild() {} },
      },
    });
    runInContext(engine, context);
    runInContext("hcStage = document.createElement('div');", context);
    return { run: (code: string) => runInContext(code, context), frames, written };
  }

  it("Back onto /live?watch=1, with Live not kept, loads Live without the ask", () => {
    const t = tabs();
    t.run("hcGo('/c/acme-rc/live?watch=1', true);");
    const f = t.frames.at(-1)!;
    assert.equal(new URL(f.src).search, "", "no watch=1 for the fresh Live to obey");
  });

  it("Home's Watch, a tap, still hands the ask to Live, but the tabs' own address never keeps it", () => {
    const t = tabs();
    t.run("hcGo('/c/acme-rc/live?watch=1');");
    const f = t.frames.at(-1)!;
    assert.equal(new URL(f.src).search, "?watch=1", "the tap is passed on");
    f.onload!();
    assert.ok(t.written.length > 0, "the bar followed the page");
    assert.ok(t.written.every((p) => !/watch=1/.test(p)), `written: ${t.written.join(", ")}`);
    assert.equal(t.written.at(-1), "/c/acme-rc/live");
  });
});

// ------------------------------------------------- Listen, skipped numbers

let harness: Harness | undefined;

afterEach(async () => {
  await harness?.close();
  harness = undefined;
});

const settle = async (): Promise<void> => {
  for (let i = 0; i < 20; i++) await new Promise((done) => setImmediate(done));
};
const MIX_FRAMES = Math.round((2 * 44100) / 1152);

describe("bug hunt 28: Listen never plays two stretches at once after a skipped number", () => {
  it("n and n+2 fetched together: n+2 starts when n ends", async () => {
    harness = await start(new MemoryStore());
    const opened = await call(harness, "POST", "/api/v1/c/acme-rc/listen/open", { token: ACME_TOKEN, json: { open: true } });
    assert.equal(opened.status, 200);
    const script = pageScriptMatch((await call(harness, "GET", "/c/acme-rc/live")).text)![1] as string;
    const from = script.indexOf("(function () {\n  const btn = document.getElementById('listenbtn');");
    assert.notEqual(from, -1);

    const held: Array<{ id: string; publishedAt: string; n: number }> = [];
    const mix = (n: number) => ({ id: `LR1-${String(n).padStart(6, "0")}`, publishedAt: new Date(Date.UTC(2026, 10, 30, 19) + n * 3000).toISOString(), n });
    held.push(mix(1));
    const listeners: Array<() => void> = [];
    const intervals: Array<() => void> = [];
    const sound = new FakeAudioWorld();
    const { AudioContext, Audio, atob } = sound.globals();
    sound.bufferLength = 3 * 44100;
    const reply = (body: unknown) => ({ ok: true, json: async () => body });
    runInContext(script.slice(from), createContext({
      CLUB: "acme-rc", Audio, atob,
      document: {
        hidden: false,
        getElementById: (id: string) => (id === "listenbtn"
          ? { textContent: "", addEventListener: (_t: string, run: () => void) => listeners.push(run) }
          : id === "listennote" ? { textContent: "", parentNode: { insertBefore() {} }, nextSibling: null } : null),
        addEventListener() {},
        createElement: () => ({ textContent: "", className: "", style: { cssText: "" } }),
      },
      window: { AudioContext, setInterval: (run: () => void) => intervals.push(run), clearInterval: () => { intervals.length = 0; }, addEventListener() {} },
      setTimeout: (run: () => void, ms: number) => setTimeout(run, ms >= 5000 ? ms : 0),
      clearTimeout, Date,
      fetch: async (url: string) => {
        if (url.endsWith("/collection/listen?meta=1")) return reply({ items: held.map((o) => ({ id: o.id, publishedAt: o.publishedAt, bytes: 1 })), meta: true });
        const id = decodeURIComponent(url.slice(url.lastIndexOf("/") + 1));
        const one = held.find((o) => o.id === id);
        if (one === undefined) return { ok: false, status: 404, json: async () => ({}) };
        return reply({ id, body: { kind: "mix", audio: `mix-${one.n}`, said: "", lead: 4, frames: MIX_FRAMES, spf: 1152, rate: 44100, run: "R1", n: one.n, captions: [] } });
      },
    }));

    sound.inPress = true;
    try { listeners.forEach((run) => run()); } finally { sound.inPress = false; }
    await settle();

    // A hiccup: n=2 and n=4 (n=3 was a silence, never sent) land together.
    sound.now = 1.5;
    held.push(mix(2), mix(4));
    [...intervals].forEach((run) => run());
    await settle();

    const two = sound.starts.find((s) => s.tag === "mix-2");
    const four = sound.starts.find((s) => s.tag === "mix-4");
    assert.ok(two && four, `started: ${sound.starts.map((s) => s.tag).join(", ")}`);
    assert.ok(four.at >= two.at + two.length - 1e-9, `mix-4 at ${four.at}, mix-2 ends ${two.at + two.length}`);
  });
});

// ------------------------------------------------- Home's Watch, small video showing

describe("bug hunt 28: Home's Watch gives a muted, put-back video its sound", () => {
  it("Listen stops, the player plays with sound, and the note says Listen is off", async () => {
    const { html, script } = pageParts(livePage("acme-rc", "Acme RC", { ...DEFAULT_CONTEXT, look: { ...DEFAULT_CONTEXT.look, listening: true } }));
    const page = new FakePage(html, async (url) => (url.endsWith("/video/live")
      ? { status: 200, body: { ok: true, live: VID } }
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
    const note = (): string => page.get("hcdock").find((n) => /hcdnote/.test(n.className))[0]?.textContent ?? "";
    const listening = () => page.eval("window.hcListening()") === true;

    // Watch live, then Listen (which closes the video for the night)...
    page.get("hcwatch").find((n) => n.tagName === "BUTTON" && /Watch live/.test(n.textContent))[0]!.click();
    sound.inPress = true;
    try { page.get("listenbtn").click(); } finally { sound.inPress = false; }
    for (let i = 0; i < 20; i++) await new Promise((done) => setImmediate(done));
    assert.equal(listening(), true);
    assert.equal(frame(), undefined);

    // ...then the night's memory says open again (another window of this
    // browser, say), and the player is put back by itself: muted.
    const key = "hc-video-dock:acme-rc";
    const memory = JSON.parse(page.store.get(key) ?? "{}") as { state?: string };
    page.store.set(key, JSON.stringify({ ...memory, state: "open" }));
    page.eval("window.hcVideoBack();");
    assert.match((frame() as unknown as { src: string }).src, /mute=1/, "put back muted");
    assert.match(note(), /Listen is still on/);

    page.eval("window.hcWatchAsked();");

    assert.equal(listening(), false, "Listen stopped");
    assert.doesNotMatch((frame() as unknown as { src: string }).src, /mute=1/, "the video plays with its sound");
    assert.doesNotMatch(note(), /Listen is still on/);
    assert.match(note(), /Listen is off while you watch\./);
  });
});

// ------------------------------------------------- lookback

describe("bug hunt 28 lookback: Home's Watch and the small video", () => {
  /** Live with a stream on, the player put back by itself (muted), Listen not on. */
  async function putBack(live: { id: string | null }) {
    const { html, script } = pageParts(livePage("acme-rc", "Acme RC"));
    const page = new FakePage(html, async (url) => (url.endsWith("/video/live")
      ? { status: 200, body: { ok: true, live: live.id, open: live.id !== null } }
      : { status: 404 }), {});
    page.eval(`(function () {
      const has = new Set();
      document.documentElement.classList = {
        contains: (c) => has.has(c), add: (c) => { has.add(c); }, remove: (c) => { has.delete(c); },
        toggle: (c, on) => { if (on) has.add(c); else has.delete(c); },
      };
    })();`);
    page.store.set("hc-video-dock:acme-rc", JSON.stringify({ day: new Date(page.clock - 6 * 3600000).toLocaleDateString("en-CA", { year: "numeric", month: "2-digit", day: "2-digit" }), state: "open" }));
    page.run(script);
    await page.settle();
    const frame = (): (FakeNode & { src?: string }) | undefined => page.get("hcdock").find((n) => n.tagName === "IFRAME")[0];
    assert.ok(frame(), "put back by itself");
    assert.match(frame()!.src ?? "", /mute=1/, "muted");
    return { page, frame };
  }

  it("Lookback_TapForSoundThenHomeWatch_LeavesThePlayingVideoAlone", async () => {
    const t = await putBack({ id: VID });
    const before = t.frame()!;
    const tap = t.page.get("hcdock").find((n) => n.tagName === "BUTTON" && /Tap for sound/.test(n.textContent))[0];
    assert.ok(tap, "Tap for sound");
    tap.click();

    t.page.eval("window.hcWatchAsked();");

    assert.equal(t.frame(), before, "the same player, not reloaded");
    assert.equal(t.frame()!.src, before.src);
  });

  it("Lookback_HomeWatch_StillGivesAMutedPutBackVideoItsSound", async () => {
    const t = await putBack({ id: VID });
    t.page.eval("window.hcWatchAsked();");
    assert.doesNotMatch(t.frame()!.src ?? "", /mute=1/, "opened again with its sound");
  });

  it("Lookback_HomeWatchOnAStoppedStream_KeepsTheStoppedCard", async () => {
    const live = { id: VID as string | null };
    const t = await putBack(live);
    live.id = null;
    await t.page.advance(60000);
    assert.equal(t.frame(), undefined, "the player is gone");
    assert.match(t.page.get("hcdock").textContent, /The stream has stopped\./);

    t.page.eval("window.hcWatchAsked();");

    assert.equal(t.frame(), undefined, "the dead stream is not opened as live");
    assert.match(t.page.get("hcdock").textContent, /The stream has stopped\./);
  });

  it("Lookback_LiveFrame_TakesItsTurnListenerOffAsItGoes", async () => {
    const { html, script } = pageParts(livePage("acme-rc", "Acme RC"));
    const page = new FakePage(html, async () => ({ status: 404 }), {});
    page.eval(`(function (world) {
      const has = new Set();
      document.documentElement.classList = { contains: (c) => has.has(c), add: (c) => { has.add(c); }, remove: (c) => { has.delete(c); }, toggle: (c, on) => { if (on) has.add(c); else has.delete(c); } };
      world.added = [];
      world.removed = [];
      world.pageEvents = {};
      world.window.addEventListener = (k, f) => { (world.pageEvents[k] = world.pageEvents[k] || []).push(f); };
      const q = {
        matches: false,
        addEventListener: (k, f) => { if (k === 'change') world.added.push(f); },
        removeEventListener: (k, f) => { if (k === 'change') world.removed.push(f); },
      };
      world.parent = {
        document: { documentElement: { classList: { toggle() {}, contains: (c) => c === 'hcshell' } }, getElementById: () => null },
        matchMedia: () => q,
      };
    })(this);`);
    page.run(script);
    await page.settle();
    assert.equal(page.eval("FRAMED"), true, "under the bar");
    assert.equal(page.eval("added.length"), 1, "one listener for this page");

    page.eval("pageEvents.pagehide.forEach((f) => f({ persisted: false }));");
    assert.equal(page.eval("removed.length"), 1, "taken off as the page goes");
    assert.equal(page.eval("removed[0] === added[0]"), true, "the same listener");

    page.eval("pageEvents.pageshow.forEach((f) => f({ persisted: true }));");
    assert.equal(page.eval("added.length"), 2, "back from the back-forward store: heard again");
  });
});
