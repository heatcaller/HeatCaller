import assert from "node:assert/strict";
import { createContext, runInContext } from "node:vm";
import { afterEach, describe, it } from "node:test";
import { homePage } from "../src/pages.js";
import { MemoryStore } from "../src/store.js";
import { ACME_TOKEN, call, start, type Harness } from "./helpers.js";
import { FakeAudioWorld } from "./listen-fake-audio.js";
import { pageScriptMatch, withSharedInline } from "./pagescript.js";

/**
 * BUG HUNT 25 (29 Nov 2026), relay pages:
 *  - #10: Watch live and Watch this race muted any video still loading
 *    1.5 seconds after the player's frame loaded.
 *  - #33: once Listen said "Start the sound", the button could no longer
 *    turn Listen off.
 *  - #34: Home's "Live on YouTube now" button went and came back every
 *    20 seconds while a stream was open.
 */

function fn(source: string, name: string): string {
  const match = new RegExp(`function ${name}\\([^)]*\\) \\{[\\s\\S]*?\\n\\}`).exec(source);
  assert.ok(match, `the page has ${name}()`);
  return match[0];
}

async function settle(): Promise<void> {
  for (let i = 0; i < 20; i++) {
    await new Promise((done) => setImmediate(done));
  }
}

const HOME = withSharedInline(homePage("acme-rc", "Acme RC"));
const HC_YT = "https://www.youtube-nocookie.com";

// ---------------------------------------------------------------- #10

interface Posted { event?: string; func?: string; args?: unknown[] }

/** hcVideoAutoplay run against a stand-in for YouTube's frame, on a clock the test moves. */
function player() {
  let clock = 1_000_000;
  let handle = 0;
  const timers = new Map<number, { run: () => void; every: number; next: number; once: boolean }>();
  const posted: Posted[] = [];
  let onLoad: (() => void) | undefined;
  let onMessage: ((e: unknown) => void) | undefined;
  const made: { hidden: boolean; textContent: string; className: string }[] = [];

  const contentWindow = { postMessage: (text: string) => { posted.push(JSON.parse(text) as Posted); } };
  const frame = {
    isConnected: true,
    contentWindow,
    addEventListener: (type: string, run: () => void) => { if (type === "load") onLoad = run; },
  };
  const box = { appendChild() {} };

  const context = createContext({
    HC_YT,
    frame,
    box,
    JSON,
    Date: { now: () => clock },
    document: {
      createElement: () => {
        const e = { hidden: false, className: "", textContent: "", type: "", setAttribute() {}, addEventListener() {}, appendChild() {} };
        made.push(e);
        return e;
      },
    },
    addEventListener: (type: string, run: (e: unknown) => void) => { if (type === "message") onMessage = run; },
    removeEventListener() {},
    setInterval: (run: () => void, every: number) => { timers.set(++handle, { run, every, next: clock + every, once: false }); return handle; },
    clearInterval: (h: number) => { timers.delete(h); },
    // The old code's one timer, so that it fails here rather than throws.
    setTimeout: (run: () => void, ms: number) => { timers.set(++handle, { run, every: ms, next: clock + ms, once: true }); return handle; },
    clearTimeout: (h: number) => { timers.delete(h); },
  });

  const consts = [...new Set([...HOME.matchAll(/^const HC_VIDEO_[A-Z_]+ = \d+;$/gm)].map((m) => m[0]))];
  runInContext([...consts, ...["hcVideoRefused", "hcVel", "hcVideoAutoplay"].map((n) => fn(HOME, n)), "hcVideoAutoplay(frame, box);"].join("\n"), context);

  return {
    posted,
    frame,
    /** The Sound switch under the video (30 Nov 2026: Video, Off; "muted" in its class while the video has no sound). */
    get sound(): { hidden: boolean; textContent: string; className: string } { return made[0]!; },
    load(): void { assert.ok(onLoad, "the frame's load is listened for"); onLoad(); },
    /** YouTube's player saying something about itself. */
    says(info: Record<string, unknown>): void {
      assert.ok(onMessage, "messages are listened for");
      onMessage({ origin: HC_YT, source: contentWindow, data: JSON.stringify({ event: "infoDelivery", info }) });
    },
    /** Anything else YouTube's player sends, as it is. */
    sends(data: unknown): void {
      assert.ok(onMessage, "messages are listened for");
      onMessage({ origin: HC_YT, source: contentWindow, data });
    },
    /** What the player was asked to tell us about. */
    asked: () => posted.filter((p) => p.event === "command" && p.func === "addEventListener").map((p) => (p.args ?? [])[0]),
    advance(ms: number): void {
      const until = clock + ms;

      while (clock < until) {
        clock += 50;

        for (const [h, t] of [...timers]) {
          if (!timers.has(h) || t.next > clock) continue;
          if (t.once) timers.delete(h); else t.next += t.every;
          t.run();
        }
      }
    },
    funcs: () => posted.filter((p) => p.event === "command").map((p) => p.func),
    hellos: () => posted.filter((p) => p.event === "listening").length,
    refused: (answered: boolean, state: number, stillMs: number, waitedMs: number, blocked?: boolean) =>
      (context as unknown as { hcVideoRefused: (...a: unknown[]) => boolean }).hcVideoRefused(answered, state, stillMs, waitedMs, blocked),
  };
}

describe("bug hunt 25 #10: a video that is only slow to load keeps its sound", () => {
  it("is not muted while YouTube says it is loading, well past the old second and a half", () => {
    const p = player();
    p.load();
    p.advance(300);
    p.says({ playerState: -1, muted: false });
    p.advance(200);
    p.says({ playerState: 3 });

    // Six seconds of venue Wi-Fi, the player saying "loading" as it goes.
    for (let i = 0; i < 12; i++) {
      p.advance(500);
      p.says({ playerState: 3 });
    }

    assert.equal(p.funcs().includes("mute"), false, "never muted");
    assert.ok(!p.sound.className.includes("muted"), "not muted");

    p.says({ playerState: 1 });
    p.advance(5000);
    assert.equal(p.funcs().includes("mute"), false);
    assert.ok(p.sound.className.startsWith("hcvsound video"), "playing with its sound");
  });

  it("is not muted on a slow load that says so only once", () => {
    const p = player();
    p.load();
    p.advance(250);
    p.says({ playerState: 3, muted: false });
    p.advance(12_000);
    assert.equal(p.funcs().includes("mute"), false);
    p.says({ playerState: 1 });
    p.advance(20_000);
    assert.equal(p.funcs().includes("mute"), false);
    assert.ok(!p.sound.className.includes("muted"));
  });

  it("plays muted, with Tap for sound, when it says it is loading but never plays", () => {
    const p = player();
    p.load();
    p.advance(250);
    p.says({ playerState: 3, muted: false });
    p.advance(14_000);
    assert.equal(p.funcs().includes("mute"), false, "14 s is still a slow connection");
    p.advance(1500);
    assert.equal(p.funcs().includes("mute"), true, "nobody is left with a frozen picture and no button");
    assert.ok(p.sound.className.includes("muted"));
  });

  it("still plays muted, with Tap for sound, when the phone refuses to start it", () => {
    const p = player();
    p.load();
    p.advance(300);
    p.says({ playerState: -1, muted: false });
    // Open items (30 Nov 2026): "not started" now gets 5 s, not 2.
    p.advance(4500);
    assert.equal(p.funcs().includes("mute"), false, "four and a half seconds is not yet a refusal");
    p.advance(1000);

    const funcs = p.funcs();
    assert.equal(funcs.includes("mute"), true);
    assert.equal(funcs.at(-1), "playVideo", "asked to play again once muted");
    assert.ok(p.sound.className.includes("muted"), "played muted");

    // And it is muted once, not on every check after.
    p.advance(5000);
    assert.equal(p.funcs().filter((f) => f === "mute").length, 1);
  });

  it("tells the player it is listening until the player answers, then asks it to play", () => {
    const p = player();
    p.load();
    assert.equal(p.hellos(), 1);
    p.advance(2000);
    assert.ok(p.hellos() >= 4, "said again while nothing came back");
    assert.equal(p.funcs().includes("mute"), false, "silence for two seconds is not a refusal");

    const before = p.funcs().length;
    p.says({ playerState: -1, muted: false });
    // Open items (30 Nov 2026): two asks now, to be told of a block and to play.
    assert.deepEqual(p.funcs().slice(before), ["addEventListener", "playVideo"], "asked again now it can hear");

    const hellos = p.hellos();
    p.says({ playerState: 3 });
    p.advance(3000);
    assert.equal(p.hellos(), hellos, "no more once it has answered");
    assert.equal(p.funcs().includes("mute"), false);
  });

  it("plays muted in the end when the player never answers at all", () => {
    const p = player();
    p.load();
    p.advance(7000);
    assert.equal(p.funcs().includes("mute"), false);
    p.advance(1500);
    assert.equal(p.funcs().includes("mute"), true);
    assert.ok(p.sound.className.includes("muted"));
  });

  it("stops checking once the player is closed", () => {
    const p = player();
    p.load();
    p.frame.isConnected = false;
    p.advance(10_000);
    assert.equal(p.funcs().includes("mute"), false);
  });

  it("the rule: playing or loading is never a refusal", () => {
    const p = player();
    assert.equal(p.refused(true, 1, 60_000, 60_000), false);
    assert.equal(p.refused(true, 3, 0, 14_999), false);
    assert.equal(p.refused(true, 3, 0, 15_000), true);
    // Open items (30 Nov 2026): "not started" waits 5 s, was 2.
    assert.equal(p.refused(true, -1, 4999, 60_000), false);
    assert.equal(p.refused(true, -1, 5000, 5500), true);
    assert.equal(p.refused(true, 5, 1999, 2500), false);
    assert.equal(p.refused(true, 5, 2000, 2500), true);
    assert.equal(p.refused(true, 2, 2000, 2500), true);
    assert.equal(p.refused(false, -1, 60_000, 7999), false);
    assert.equal(p.refused(false, -1, 0, 8000), true);
  });
});

describe("bug hunt 25 #10, open items: a phone that says it blocked the video is muted at once, a slow one keeps its sound", () => {
  it("asks the player to say when the phone blocks it, with every hello and at its first answer", () => {
    const p = player();
    p.load();
    assert.deepEqual(p.asked(), ["onAutoplayBlocked"]);
    p.advance(500);
    assert.equal(p.asked().length, p.hellos(), "asked again with each hello");
    assert.ok(p.asked().every((a) => a === "onAutoplayBlocked"));

    const asks = p.asked().length;
    p.says({ playerState: -1, muted: false });
    assert.equal(p.asked().length, asks + 1, "and once more now it can hear");
    p.says({ playerState: 3 });
    p.advance(2000);
    assert.equal(p.asked().length, asks + 1, "no more once it has answered");
  });

  it("plays muted, with Tap for sound, the moment the player says the phone blocked it", () => {
    const p = player();
    p.load();
    p.advance(300);
    p.says({ playerState: -1, muted: false });
    p.advance(200);
    assert.equal(p.funcs().includes("mute"), false);

    // No clock moved after this: it is not the wait that mutes it.
    p.sends(JSON.stringify({ event: "onAutoplayBlocked", info: null, id: "hc", channel: "widget" }));

    assert.deepEqual(p.funcs().slice(-2), ["mute", "playVideo"]);
    assert.ok(p.sound.className.includes("muted"), "played muted");

    // Said again, or the wait running out after, does not mute it twice.
    p.sends(JSON.stringify({ event: "onAutoplayBlocked" }));
    p.advance(20_000);
    assert.equal(p.funcs().filter((f) => f === "mute").length, 1);
  });

  it("does so whatever comes with the word, and before the player has said anything else", () => {
    for (const data of [JSON.stringify({ event: "onAutoplayBlocked" }), { event: "onAutoplayBlocked", info: 1 }, JSON.stringify({ event: "onAutoplayBlocked", info: { reason: "x" } })]) {
      const p = player();
      p.load();
      p.advance(100);
      p.sends(data);
      assert.equal(p.funcs().includes("mute"), true);
      assert.ok(p.sound.className.includes("muted"));
    }
  });

  it("is not muted by the word once it is playing, or by one from somewhere else", () => {
    const p = player();
    p.load();
    p.advance(300);
    p.says({ playerState: 1, muted: false });
    p.sends(JSON.stringify({ event: "onAutoplayBlocked" }));
    assert.equal(p.funcs().includes("mute"), false);
    assert.ok(!p.sound.className.includes("muted"));

    const q = player();
    q.load();
    q.advance(300);
    q.sends(JSON.stringify({ event: "onStateChange", info: -1 }));
    q.sends(JSON.stringify({ event: "onReady", info: null }));
    assert.equal(q.funcs().includes("mute"), false, "another word is not a block");
  });

  it("keeps its sound when it says not started for four seconds before it first says loading", () => {
    const p = player();
    p.load();
    p.advance(300);
    p.says({ playerState: -1, muted: false });

    // A live stream on a weak signal: well past the old 2 s, nothing new said.
    p.advance(4000);
    assert.equal(p.funcs().includes("mute"), false, "not muted at the old two seconds");
    p.says({ playerState: 3 });
    p.advance(6000);
    assert.equal(p.funcs().includes("mute"), false, "loading has its own, longer, wait");
    p.says({ playerState: 1 });
    p.advance(20_000);
    assert.equal(p.funcs().includes("mute"), false);
    assert.ok(p.sound.className.startsWith("hcvsound video"), "playing with its sound");
  });

  it("is muted when it says not started past the wait and nothing else", () => {
    const p = player();
    p.load();
    p.advance(300);
    p.says({ playerState: -1, muted: false });
    p.advance(4700);
    assert.equal(p.funcs().includes("mute"), false);
    p.advance(600);
    assert.equal(p.funcs().includes("mute"), true);
    assert.ok(p.sound.className.includes("muted"));
  });

  it("still gives a player that has its video and is not playing it only two seconds", () => {
    for (const state of [5, 2]) {
      const p = player();
      p.load();
      p.advance(300);
      p.says({ playerState: state, muted: false });
      p.advance(1700);
      assert.equal(p.funcs().includes("mute"), false);
      p.advance(600);
      assert.equal(p.funcs().includes("mute"), true, "state " + state);
    }
  });

  it("the rule: blocked is a refusal at once, unless it is playing", () => {
    const p = player();
    assert.equal(p.refused(true, -1, 0, 0, true), true);
    assert.equal(p.refused(true, 3, 0, 0, true), true);
    assert.equal(p.refused(false, -1, 0, 0, true), true);
    assert.equal(p.refused(true, 1, 0, 0, true), false);
    assert.equal(p.refused(true, -1, 0, 0, false), false);
  });
});

// ---------------------------------------------------------------- #33

let harness: Harness | undefined;

afterEach(async () => {
  await harness?.close();
  harness = undefined;
});

async function liveScript(): Promise<string> {
  harness = await start(new MemoryStore());

  const opened = await call(harness, "POST", "/api/v1/c/acme-rc/listen/open", { token: ACME_TOKEN, json: { open: true } });
  assert.equal(opened.status, 200);

  const page = (await call(harness, "GET", "/c/acme-rc/live")).text;
  const match = pageScriptMatch(page);
  assert.ok(match, "the page carries a script");
  return match[1] as string;
}

interface Held { id: string; publishedAt: string; audio: string; n: number }

const mix = (n: number): Held => ({
  id: `LR1-${String(n).padStart(6, "0")}`,
  publishedAt: new Date(Date.UTC(2026, 10, 11, 19, 0, 0) + n * 3000).toISOString(),
  audio: `mix-${n}`,
  n,
});

/** The Listen player on a stand-in phone, as test/listen-smooth.test.ts runs it. */
function listenPage(script: string, held: Held[]) {
  const from = script.indexOf("(function () {\n  const btn = document.getElementById('listenbtn');");
  assert.notEqual(from, -1, "the live page carries the player");

  const listeners: (() => void)[] = [];
  const intervals: { run: () => void; ms: number }[] = [];
  const note = { textContent: "", parentNode: { insertBefore() {} }, nextSibling: null };
  const btn = { textContent: "", addEventListener: (_type: string, run: () => void) => listeners.push(run) };
  const sound = new FakeAudioWorld();
  const { AudioContext, Audio, atob } = sound.globals();
  sound.bufferLength = 3 * 44100;

  const reply = (body: unknown) => ({ ok: true, json: async () => body });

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
      AudioContext,
      setInterval: (run: () => void, ms: number) => intervals.push({ run, ms }),
      clearInterval: () => {
        intervals.length = 0;
      },
      addEventListener() {},
    },
    setTimeout: (run: () => void, ms: number) => setTimeout(run, ms >= 5000 ? ms : 0),
    clearTimeout,
    Date,
    fetch: async (url: string) => {
      if (url.endsWith("/collection/listen?meta=1")) {
        return reply({ items: held.map((one) => ({ id: one.id, publishedAt: one.publishedAt, bytes: 1 })), meta: true });
      }

      const id = decodeURIComponent(url.slice(url.lastIndexOf("/") + 1));
      const one = held.find((each) => each.id === id);

      if (one === undefined) {
        return { ok: false, status: 404, json: async () => ({}) };
      }

      return reply({
        id,
        body: { kind: "mix", audio: one.audio, said: "", lead: 4, frames: Math.round((2 * 44100) / 1152), spf: 1152, rate: 44100, run: "R1", n: one.n, captions: [] },
      });
    },
  });

  runInContext(script.slice(from), context);

  return {
    sound,
    intervals,
    btn,
    note,
    async press(): Promise<void> {
      sound.inPress = true;

      try {
        listeners.forEach((run) => run());
      } finally {
        sound.inPress = false;
      }

      await settle();
    },
    async poll(): Promise<void> {
      [...intervals].forEach((one) => one.run());
      await settle();
    },
  };
}

describe("bug hunt 25 #33: Listen can be turned off on a phone that will not start the sound", () => {
  /** Listening, stalled, and one tap on Start the sound already refused. */
  async function refusing() {
    const page = listenPage(await liveScript(), [mix(1)]);
    page.sound.refuseResume = () => true;

    await page.press();
    await page.poll();
    await page.poll();
    assert.equal(page.btn.textContent, "Start the sound");

    await page.press();
    assert.equal(page.btn.textContent, "Start the sound");
    assert.match(page.note.textContent, /Starting the sound/);
    assert.equal(page.intervals.length, 1, "still listening: that tap tried to start the sound");
    return page;
  }

  it("goes back to Stop listening when a tap could not start the sound, and the next tap stops", async () => {
    const page = await refusing();

    await page.poll();
    assert.equal(page.btn.textContent, "Start the sound", "the phone gets a moment to answer the tap");
    await page.poll();

    assert.equal(page.btn.textContent, "Stop listening");
    assert.match(page.note.textContent, /still has not started the sound/);
    assert.match(page.note.textContent, /Tap Stop listening to turn Listen off/);

    await page.press();

    assert.equal(page.btn.textContent, "Listen live");
    assert.equal(page.intervals.length, 0, "Listen is off: nothing is fetched any more");
    assert.match(page.note.textContent, /Press Listen Live/);
  });

  it("does not take a second quick tap as Stop", async () => {
    const page = await refusing();

    await page.press();

    assert.equal(page.intervals.length, 1, "still listening");
    assert.equal(page.btn.textContent, "Start the sound");
  });

  // Lookback (29 Nov 2026): every tap put the count back to nothing.
  it("gives Stop listening to a driver who taps Start the sound on every check", async () => {
    const page = await refusing();

    await page.poll();
    await page.press();
    assert.equal(page.btn.textContent, "Start the sound");
    assert.equal(page.intervals.length, 1, "still listening");
    await page.poll();

    assert.equal(page.btn.textContent, "Stop listening", "two checks after the first refused tap, taps in between or not");
    assert.match(page.note.textContent, /Tap Stop listening to turn Listen off/);

    await page.press();
    assert.equal(page.btn.textContent, "Listen live");
    assert.equal(page.intervals.length, 0);
  });

  it("still starts by itself if the phone lets it after all, and Stop then stops", async () => {
    const page = await refusing();
    await page.poll();
    await page.poll();
    assert.equal(page.btn.textContent, "Stop listening");

    page.sound.refuseResume = () => false;
    // One check asks the phone again and is let through; the next sees it running.
    await page.poll();
    await page.poll();

    assert.equal(page.sound.contexts[0]?.state, "running");
    assert.equal(page.btn.textContent, "Stop listening");
    assert.equal(page.intervals.length, 1);
    assert.doesNotMatch(page.note.textContent, /has not started the sound/);

    await page.press();
    assert.equal(page.btn.textContent, "Listen live");
    assert.equal(page.intervals.length, 0);
  });

  it("starts over cleanly after that stop: Listen live, stalled, and Start the sound works", async () => {
    const page = await refusing();
    await page.poll();
    await page.poll();
    await page.press();
    assert.equal(page.btn.textContent, "Listen live");

    // The call ends: a tap may start sound again, but not the page by itself.
    let tapsRefused = 1;
    page.sound.refuseResume = (inPress) => !inPress || tapsRefused-- > 0;
    await page.press();
    assert.equal(page.btn.textContent, "Stop listening");
    await page.poll();
    await page.poll();
    assert.equal(page.btn.textContent, "Start the sound");

    await page.press();
    assert.equal(page.sound.contexts[0]?.state, "running");
    assert.equal(page.btn.textContent, "Stop listening");
    assert.equal(page.intervals.length, 1);
  });
});

// ---------------------------------------------------------------- #34

class El {
  className = "";
  textContent = "";
  href = "";
  target = "";
  rel = "";
  holder: Card | undefined;
  private readonly attrs = new Map<string, string>();
  readonly classList = { add: (c: string) => { this.className += " " + c; } };

  setAttribute(name: string, value: string): void { this.attrs.set(name, String(value)); }
  getAttribute(name: string): string | null { return this.attrs.get(name) ?? null; }
  addEventListener(): void {}
  has(cls: string): boolean { return this.className.split(/\s+/).includes(cls); }

  remove(): void {
    if (this.holder !== undefined) this.holder.kids = this.holder.kids.filter((k) => k !== this);
  }

  insertAdjacentElement(where: string, e: El): void {
    assert.equal(where, "afterend");
    assert.ok(this.holder);
    e.holder = this.holder;
    this.holder.kids.splice(this.holder.kids.indexOf(this) + 1, 0, e);
  }
}

/** Home's #now card: its children, and the two selectors the script uses. */
class Card {
  kids: El[] = [];

  private match(sel: string): El[] {
    const classes = sel.split(".").filter(Boolean);
    return this.kids.filter((k) => classes.every((c) => k.has(c)));
  }

  querySelector(sel: string): El | null { return this.match(sel)[0] ?? null; }
  querySelectorAll(sel: string): El[] { return this.match(sel); }

  /** As load() does on every poll while racing: the card rewritten, the hero alone in it. */
  redraw(): void {
    const hero = new El();
    hero.className = "hero live";
    hero.holder = this;
    this.kids = [hero];
  }

  buttons(): El[] { return this.kids.filter((k) => k.has("hcvlive") && k.has("go")); }
}

function home(timed = false) {
  const from = HOME.indexOf("let homeLive = {");
  const to = HOME.indexOf("async function load() {", from);
  assert.ok(from !== -1 && to > from, "Home has its live video button");

  let clock = Date.parse("2026-11-29T19:00:00Z");
  let asks = 0;
  let pending: { answer: (body: unknown) => void; fail: () => void } | undefined;
  const card = new Card();
  // A phone with a time limit to give (timed): timers the test fires itself.
  const timers = new Map<number, { run: () => void; ms: number }>();
  let timerId = 0;

  class Stopper {
    readonly signal = { aborted: false, onabort: undefined as (() => void) | undefined };
    abort(): void {
      this.signal.aborted = true;
      this.signal.onabort?.();
    }
  }

  const context = createContext({
    now: card,
    CLUB: "acme-rc",
    BASE: "/c/acme-rc",
    Date: { now: () => clock },
    document: { createElement: () => new El() },
    hcCount() {},
    hcVideoOnYouTubeNote: () => { const p = new El(); p.className = "note hcvsrc hcvonyt"; return p; },
    encodeURIComponent,
    Array,
    ...(timed
      ? {
          AbortController: Stopper,
          setTimeout: (run: () => void, ms: number) => { timers.set(++timerId, { run, ms }); return timerId; },
          clearTimeout: (id: number) => { timers.delete(id); },
        }
      : {}),
    fetch: (_url: string, how?: { signal?: Stopper["signal"] }) => {
      asks++;
      return new Promise((resolve, reject) => {
        pending = {
          answer: (body) => resolve({ ok: true, json: async () => body }),
          fail: () => reject(new Error("no signal")),
        };
        if (how?.signal !== undefined) how.signal.onabort = () => { pending = undefined; reject(new Error("given up")); };
      });
    },
  });

  runInContext(HOME.slice(from, to), context);
  const run = () => (context as unknown as { homeLiveVideo: () => Promise<void> }).homeLiveVideo();

  return {
    card,
    asks: () => asks,
    later: (ms: number) => { clock += ms; },
    /** One poll of Home while racing: the card rewritten, then the button asked for. Not waited for, as load() does not. */
    poll(): void {
      card.redraw();
      void run();
    },
    async answer(body: unknown): Promise<void> {
      assert.ok(pending, "the relay was asked");
      const p = pending;
      pending = undefined;
      p.answer(body);
      await settle();
    },
    async fail(): Promise<void> {
      assert.ok(pending, "the relay was asked");
      const p = pending;
      pending = undefined;
      p.fail();
      await settle();
    },
    waiting: () => pending !== undefined,
    /** The time limits now running, in ms. */
    limits: () => [...timers.values()].map((t) => t.ms),
    /** Every time limit running comes up. */
    async timeUp(): Promise<void> {
      const due = [...timers.values()];
      timers.clear();
      due.forEach((t) => t.run());
      await settle();
    },
  };
}

describe("bug hunt 25 #34: Home's Live on YouTube now button does not blink", () => {
  const LIVE = { live: "AAAAAAAAAAA", open: true };

  it("is back in the same turn as the card when it is time to ask the relay again", async () => {
    const h = home();
    h.poll();
    assert.equal(h.card.buttons().length, 0, "nothing known yet");
    await h.answer(LIVE);
    assert.equal(h.card.buttons().length, 1);
    assert.match(h.card.buttons()[0]!.textContent, /Live on YouTube now/);
    assert.equal(h.card.buttons()[0]!.href, "/c/acme-rc/live?watch=1");

    // A poll inside the 20 s: no ask, and the button is there.
    h.later(5000);
    h.poll();
    assert.equal(h.asks(), 1);
    assert.equal(h.card.buttons().length, 1);

    // 20 s on: asked again, and the button is there while the relay answers.
    h.later(20_000);
    h.poll();
    assert.equal(h.asks(), 2);
    assert.equal(h.waiting(), true);
    assert.equal(h.card.buttons().length, 1, "there before the answer, not after it");

    const shown = h.card.buttons()[0];
    await h.answer(LIVE);
    assert.equal(h.card.buttons().length, 1);
    assert.equal(h.card.buttons()[0], shown, "the same button, not a new one");
  });

  it("does not ask twice when a poll comes while the relay is still answering", async () => {
    const h = home();
    h.poll();
    h.poll();
    h.poll();
    assert.equal(h.asks(), 1);
    await h.answer(LIVE);
    assert.equal(h.card.buttons().length, 1);
  });

  it("goes when the relay says the stream is over", async () => {
    const h = home();
    h.poll();
    await h.answer(LIVE);
    h.later(21_000);
    h.poll();
    assert.equal(h.card.buttons().length, 1);
    await h.answer({ live: null, open: false });
    assert.equal(h.card.buttons().length, 0);

    // And stays gone on the polls after.
    h.later(5000);
    h.poll();
    assert.equal(h.card.buttons().length, 0);
  });

  it("swaps to Open in YouTube, with its note, when the stream becomes open-only", async () => {
    const h = home();
    h.poll();
    await h.answer(LIVE);
    h.later(21_000);
    h.poll();
    await h.answer({ live: "AAAAAAAAAAA", open: true, openOnly: true });

    assert.equal(h.card.buttons().length, 1);
    assert.equal(h.card.buttons()[0]!.has("hcvopen"), true);
    assert.equal(h.card.buttons()[0]!.href, "https://www.youtube.com/watch?v=AAAAAAAAAAA");
    assert.equal(h.card.kids.filter((k) => k.has("hcvlive")).length, 2, "the link and the note under it");
    assert.equal(h.card.kids[0]!.has("hero"), true);
    assert.equal(h.card.kids[1]!.has("go"), true, "the link first, the note under it");

    // Redrawn on the next poll as it was, not doubled.
    h.later(5000);
    h.poll();
    assert.equal(h.card.kids.filter((k) => k.has("hcvlive")).length, 2);
  });

  // Lookback (29 Nov 2026): the minute was only counted when a request came back.
  it("takes the button away a minute after the last answer even while a request is still out", async () => {
    const h = home();
    h.poll();
    await h.answer(LIVE);

    h.later(21_000);
    h.poll();
    assert.equal(h.waiting(), true, "this request hangs");
    assert.equal(h.card.buttons().length, 1);

    h.later(30_000);
    h.poll();
    assert.equal(h.card.buttons().length, 1, "51 s: the last answer still stands");

    h.later(10_000);
    h.poll();
    assert.equal(h.waiting(), true);
    assert.equal(h.asks(), 2);
    assert.equal(h.card.buttons().length, 0, "61 s without a word from the relay, request out or not");

    // The answer, when it does come, puts it back.
    await h.answer(LIVE);
    assert.equal(h.card.buttons().length, 1);
  });

  it("gives a hanging request up after 8 seconds and asks again 20 s on", async () => {
    const h = home(true);
    h.poll();
    assert.deepEqual(h.limits(), [8000]);
    await h.answer(LIVE);
    assert.deepEqual(h.limits(), [], "an answer in time stops the clock on it");

    h.later(21_000);
    h.poll();
    assert.equal(h.asks(), 2);
    assert.deepEqual(h.limits(), [8000]);
    h.later(8000);
    await h.timeUp();
    assert.equal(h.waiting(), false, "given up");
    assert.equal(h.card.buttons().length, 1, "one lost request does not take the button away");

    h.later(19_000);
    h.poll();
    assert.equal(h.asks(), 2, "not before 20 s");
    h.later(2000);
    h.poll();
    assert.equal(h.asks(), 3, "asked again, where it used to wait on the hung request for ever");
    await h.answer({ live: null, open: false });
    assert.equal(h.card.buttons().length, 0);
  });

  it("keeps the button through one failed request and asks again 20 s on, but not for more than a minute", async () => {
    const h = home();
    h.poll();
    await h.answer(LIVE);

    h.later(21_000);
    h.poll();
    await h.fail();
    assert.equal(h.card.buttons().length, 1, "one failed request does not take it away");

    h.later(5000);
    h.poll();
    assert.equal(h.asks(), 2, "not asked on every poll");
    assert.equal(h.card.buttons().length, 1);

    h.later(16_000);
    h.poll();
    assert.equal(h.asks(), 3, "asked again 20 s after the failure, not a minute");
    await h.fail();
    assert.equal(h.card.buttons().length, 1);

    // Still failing a minute after the last good answer: no longer "live".
    h.later(21_000);
    h.poll();
    assert.equal(h.asks(), 4);
    await h.fail();
    assert.equal(h.card.buttons().length, 0, "63 s without a word from the relay");

    // And it comes straight back with the signal.
    h.later(61_000);
    h.poll();
    await h.answer(LIVE);
    assert.equal(h.card.buttons().length, 1);
  });
});
