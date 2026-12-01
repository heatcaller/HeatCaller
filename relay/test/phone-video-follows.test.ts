import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { createContext, runInContext } from "node:vm";
import { appShellPage, livePage } from "../src/pages.js";
import { FakePage, pageParts, type FakeNode } from "./driverexp-rp1-fakepage.js";
import { withSharedInline } from "./pagescript.js";

/**
 * THE SMALL VIDEO FOLLOWS YOU FROM TAB TO TAB (30 Nov 2026, Asher: "the
 * minimized video window should follow the user from tab to tab";
 * plans/phone-sound-and-video-plan.md Part 2). A Live page playing the live
 * video is kept, like a listening one, and shown as the small window on the
 * other tabs; bigger takes you back to Live with the same video; closed, it
 * goes; one video at a time.
 */

const shell = withSharedInline(appShellPage("acme-rc", "Acme RC"));
const engine = /const HC_HOME = [\s\S]*?\nfunction hcHushListen\(\) \{[\s\S]*?\n\}\n/.exec(shell)?.[0] ?? "";

interface LiveWindow {
  location: URL;
  hcListening?: () => boolean;
  hcStopListen?: () => void;
  hcWatching?: () => boolean;
  hcMini?: (on: boolean) => void;
  hcCloseVideo?: () => void;
}

interface FakeFrame {
  className: string;
  src: string;
  removed: boolean;
  onload: (() => void) | null;
  contentWindow: LiveWindow;
  contentDocument: { title: string; querySelectorAll: () => unknown[]; querySelector: () => null };
  addEventListener: (kind: string, f: () => void) => void;
  remove: () => void;
}

/** The tabs' engine, as the listen-across-tabs tests run it. */
function world(here: { watching?: boolean; listening?: boolean } = {}) {
  const frames: FakeFrame[] = [];
  const rafs: Array<() => void> = [];
  const classes = new Set<string>();
  const make = (tag: string): unknown => {
    if (tag !== "iframe") return { className: "", id: "", appendChild: (f: FakeFrame) => frames.push(f), setAttribute() {}, remove() {} };
    const f: FakeFrame = {
      className: "",
      removed: false,
      onload: null,
      contentWindow: { location: new URL("about:blank") },
      contentDocument: { title: "", querySelectorAll: () => [], querySelector: () => null },
      addEventListener(kind, fn) { if (kind === "load") f.onload = fn; },
      remove() { f.removed = true; },
      get src() { return f.contentWindow.location.href; },
      set src(path: string) { f.contentWindow.location = new URL(path, "https://relay.test"); },
    } as FakeFrame;
    return f;
  };
  const window: Record<string, unknown> = {};
  if (here.watching !== undefined) window.hcWatching = () => here.watching === true;
  if (here.listening !== undefined) window.hcListening = () => here.listening === true;
  const context = createContext({
    CLUB: "acme-rc", CLUB_NAME: "Acme RC", SHELL: false, FRAMED: false, URL,
    window, location: { origin: "https://relay.test", pathname: "/c/acme-rc/live", search: "", hash: "" },
    setTimeout: () => 0,
    requestAnimationFrame: (f: () => void) => rafs.push(f),
    getComputedStyle: () => ({ position: "fixed" }),
    history: { replaceState() {} },
    meTab: () => {},
    document: {
      title: "Live",
      createElement: make,
      getElementById: () => null,
      querySelector: (q: string) => (q === "nav.tabs" ? {} : null),
      querySelectorAll: () => [],
      documentElement: { classList: { add: (c: string) => classes.add(c), remove: (c: string) => classes.delete(c) } },
      body: { appendChild() {} },
    },
  });
  runInContext(`${engine}\nthis.peek = () => ({ hcKept, hcHeld });`, context);
  const run = (code: string) => runInContext(code, context);
  const flush = () => { while (rafs.length > 0) rafs.shift()!(); };
  return { frames, classes, run, flush };
}

/** Live loaded and playing video, then another tab shown. */
function liveWatchingThenSchedule(listening = false) {
  const w = world();
  w.run("hcStage = document.createElement('div');");
  w.run("hcGo('/c/acme-rc/live');");
  const live = w.frames[0]!;
  live.onload!();
  const mini: boolean[] = [];
  let closed = 0;
  live.contentWindow.hcWatching = () => true;
  live.contentWindow.hcListening = () => listening;
  live.contentWindow.hcMini = (on) => { mini.push(on); };
  live.contentWindow.hcCloseVideo = () => { closed += 1; };
  w.run("hcGo('/c/acme-rc/schedule');");
  const schedule = w.frames[1]!;
  schedule.onload!();
  w.flush();
  return { w, live, schedule, mini, closed: () => closed };
}

describe("the small video follows you from tab to tab (Part 2)", () => {
  it("in the home-screen app, a Live page playing video is kept and shown small on the next tab", () => {
    const { live, mini } = liveWatchingThenSchedule();
    assert.equal(live.removed, false, "still playing");
    assert.equal(live.className, "hckept hcmini", "the small window, not hidden");
    assert.deepEqual(mini, [true], "told to show only its video");
  });

  it("back on Live, the same page, big again", () => {
    const { w, live, mini } = liveWatchingThenSchedule();
    w.run("hcGo('/c/acme-rc/live');");
    assert.equal(w.frames.length, 2, "no second player loaded");
    assert.equal(live.className, "");
    assert.deepEqual(mini, [true, false]);
  });

  it("closed in the small window, it goes - unless it is listening too, then it's kept out of sight", () => {
    const watching = liveWatchingThenSchedule();
    watching.w.run("hcMiniGone();");
    assert.equal(watching.live.removed, true);
    assert.equal(watching.w.run("peek().hcKept"), null);

    const both = liveWatchingThenSchedule(true);
    both.w.run("hcMiniGone();");
    assert.equal(both.live.removed, false, "Listen carries on");
    assert.equal(both.live.className, "hckept");
  });

  it("one video at a time: a race video elsewhere closes the small live one", () => {
    const { w, live, closed } = liveWatchingThenSchedule();
    w.run("window.hcCloseKeptVideo();");
    assert.equal(closed(), 1);
    assert.equal(live.removed, true);
  });

  it("lap times stop its Listen but leave the video playing", () => {
    const { w, live } = liveWatchingThenSchedule(true);
    let stopped = 0;
    live.contentWindow.hcStopListen = () => { stopped += 1; };
    w.run("hcDropKept();");
    assert.equal(stopped, 1);
    assert.equal(live.removed, false, "the video stays");
  });

  it("in a phone's browser, a Live page playing video holds the bar like a listening one", () => {
    assert.equal(world({ watching: true }).run("hcWouldHold()"), true);
    assert.equal(world({ watching: false, listening: false }).run("hcWouldHold()"), false);
  });

  it("never covers the tab bar, and is never hidden (an iPhone pauses a video it can't see)", () => {
    // The small window's own rule, at the start of a line: the one that opens
    // it out on a phone held sideways (html.hcwide) comes first in the sheet.
    const rule = /\n\.hcstage iframe\.hckept\.hcmini \{([^}]*)\}/.exec(shell)?.[1] ?? "";
    assert.match(rule, /visibility: visible/);
    assert.match(rule, /bottom: calc\(70px \+ var\(--sa-b\)\)/, "sits above the tab bar");
    assert.match(rule, /z-index: 16/, "over the tab's page");
    assert.match(shell, /html\.hcheld \.hcdock:not\(\[hidden\]\) \{[^}]*position: fixed[^}]*z-index: 16/);

    // No Sound switch under the video (30 Nov 2026, removed): Tap for sound sits over the player's corner, so the small window stays small.
    assert.doesNotMatch(shell, /hcvslabel|hcvsoundrow/);
    assert.match(shell, /\.hcvplayer \.hcvsound \{[^}]*position: absolute/);
  });
});

async function live(answers: { live: string | null }): Promise<FakePage> {
  const { html, script } = pageParts(livePage("acme-rc", "Acme RC"));
  const page = new FakePage(html, async (url) => (url.endsWith("/video/live") ? { status: 200, body: { ok: true, live: answers.live } } : { status: 404 }), {});
  page.run(script);
  await page.settle();
  return page;
}

function buttonIn(root: FakeNode, words: RegExp): FakeNode {
  const b = root.find((n) => n.tagName === "BUTTON" && words.test(n.textContent + " " + (n.getAttribute("aria-label") ?? "")))[0];
  assert.ok(b, `a button ${words}`);
  return b;
}

describe("the Live page, for the tabs (Part 2)", () => {
  it("says whether its video is playing, and closes it when asked", async () => {
    const page = await live({ live: "AAAAAAAAAAA" });
    assert.equal(page.eval("window.hcWatching()"), false, "nothing docked yet");
    buttonIn(page.get("hcwatch"), /Watch live/).click();
    assert.equal(page.eval("window.hcWatching()"), true);

    page.eval("window.hcCloseVideo()");
    assert.equal(page.eval("window.hcWatching()"), false);
    assert.equal(page.get("hcdock").hidden, true);
  });

  it("has a button to move the small window to the other corner", async () => {
    const page = await live({ live: "AAAAAAAAAAA" });
    buttonIn(page.get("hcwatch"), /Watch live/).click();
    buttonIn(page.get("hcdock"), /Move the player to the other corner/);
    buttonIn(page.get("hcdock"), /Make the player smaller/).click();
    assert.match(page.get("hcdock").className, /hcdock small/);
  });
});
