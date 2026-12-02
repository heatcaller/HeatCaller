import assert from "node:assert/strict";
import { createContext, runInContext } from "node:vm";
import { describe, it } from "node:test";
import { homePage, livePage } from "../src/pages.js";
import { FakePage, pageParts, type FakeNode } from "./driverexp-rp1-fakepage.js";
import { withSharedInline } from "./pagescript.js";

/**
 * BUG HUNT 30 (1 Dec 2026), the relay's phone pages, fixer R:
 *  - R1: Home's Watch went between the club's Coming up title card and its
 *    words, splitting the preview in two;
 *  - R2: the live player's memory (open, small or closed) was kept per
 *    calendar day, so it was lost at midnight, mid race night.
 */

const VID = "AAAAAAAAAAA";

// ------------------------------------------------- R1: Home's Watch and the preview

const HOME = withSharedInline(homePage("acme-rc", "Acme RC"));

class El {
  className = "";
  textContent = "";
  href = "";
  target = "";
  rel = "";
  holder: Now | undefined;
  private readonly attrs = new Map<string, string>();
  readonly classList = { add: (c: string) => { this.className += " " + c; } };

  setAttribute(name: string, value: string): void { this.attrs.set(name, String(value)); }
  getAttribute(name: string): string | null { return this.attrs.get(name) ?? null; }
  addEventListener(): void {}
  has(cls: string): boolean { return this.className.split(/\s+/).includes(cls); }
  remove(): void { if (this.holder !== undefined) this.holder.kids = this.holder.kids.filter((k) => k !== this); }
  get nextElementSibling(): El | null {
    if (this.holder === undefined) return null;
    return this.holder.kids[this.holder.kids.indexOf(this) + 1] ?? null;
  }

  insertAdjacentElement(where: string, e: El): void {
    assert.equal(where, "afterend");
    assert.ok(this.holder);
    e.holder = this.holder;
    this.holder.kids.splice(this.holder.kids.indexOf(this) + 1, 0, e);
  }
}

/** Home's #now, holding the blocks Home drew, in order. */
class Now {
  kids: El[] = [];

  private match(sel: string): El[] {
    const classes = sel.split(".").filter(Boolean);
    return this.kids.filter((k) => classes.every((c) => k.has(c)));
  }

  querySelector(sel: string): El | null { return this.match(sel)[0] ?? null; }
  querySelectorAll(sel: string): El[] { return this.match(sel); }
  appendChild(e: El): void { e.holder = this; this.kids.push(e); }

  /** Blocks by their class names, as Home's innerHTML would leave them. */
  of(...classes: string[]): Now {
    this.kids = classes.map((cls) => { const e = new El(); e.className = cls; e.holder = this; return e; });
    return this;
  }

  order(): string[] {
    return this.kids.map((k) => (k.has("hcvopen") ? "open" : k.has("hcvlive") && k.has("go") ? "watch" : k.has("hcvonyt") ? "note" : k.className));
  }
}

function draw(now: Now, openOnly = false): void {
  const from = HOME.indexOf("function homeLiveDraw() {");
  const to = HOME.indexOf("\n}\n", from) + 3;
  assert.ok(from > 0, "Home draws its live button");
  const context = createContext({
    now,
    homeLive: { id: VID, openOnly },
    homeLiveGoodAt: Date.now(),
    HOME_LIVE_KEPT_MS: 60000,
    BASE: "/c/acme-rc",
    Date, Array, encodeURIComponent,
    document: { createElement: () => new El() },
    hcCount() {},
    hcHushForYouTube() {},
    hcVideoOnYouTubeNote: () => { const p = new El(); p.className = "note hcvsrc hcvonyt"; return p; },
  });
  runInContext(`${HOME.slice(from, to)}\nhomeLiveDraw();`, context);
}

describe("bug hunt 30 R1: Home's Watch goes after the club's preview, not inside it", () => {
  it("BugHunt30_R1_PreviewTitleAndWords_StayTogether_WatchAfterThem", () => {
    const now = new Now().of("hero next", "card hcpreview");
    draw(now);
    assert.deepEqual(now.order(), ["hero next", "card hcpreview", "watch"]);
  });

  it("BugHunt30_R1_OpenOnlyStream_LinkThenNote_AfterThePreviewWords", () => {
    const now = new Now().of("hero next", "card hcpreview");
    draw(now, true);
    assert.deepEqual(now.order(), ["hero next", "card hcpreview", "open", "note"]);
  });

  it("BugHunt30_R1_OtherCards_WatchStraightUnderTheCard_AsBefore", () => {
    const between = new Now().of("hero next");
    draw(between);
    assert.deepEqual(between.order(), ["hero next", "watch"]);
    const racing = new Now().of("hero live", "card");
    draw(racing);
    assert.deepEqual(racing.order(), ["hero live", "watch", "card"], "a card that is not the preview's words is not jumped");
  });

  it("BugHunt30_R1_PreviewMarksItsWordsCard", () => {
    const from = HOME.indexOf("function previewHtml(answer) {");
    const to = HOME.indexOf("\n}\n", from);
    assert.ok(from > 0);
    assert.match(HOME.slice(from, to), /'<div class="card hcpreview">'/);
  });
});

// ------------------------------------------------- R2: the player's memory is per race night

const KEY = "hc-video-dock:acme-rc";
/** A local time on the phone, as ms. */
const at = (day: number, h: number, m = 0): number => new Date(2026, 9, day, h, m, 0, 0).getTime();
/** yyyy-mm-dd as the page's hcYmd writes it on this machine. */
const ymd = (ms: number): string => new Date(ms).toLocaleDateString("en-CA", { year: "numeric", month: "2-digit", day: "2-digit" });

/** Live at the given phone time, with a stream on and the given memory saved. */
async function liveAt(clock: number, memory: { day: string; state: string } | null) {
  const { html, script } = pageParts(livePage("acme-rc", "Acme RC"));
  const page = new FakePage(html, async (url) => (url.endsWith("/video/live")
    ? { status: 200, body: { ok: true, live: VID, open: true } }
    : { status: 404 }), {});
  page.clock = clock;
  page.eval(`(function () {
    const has = new Set();
    document.documentElement.classList = {
      contains: (c) => has.has(c), add: (c) => { has.add(c); }, remove: (c) => { has.delete(c); },
      toggle: (c, on) => { if (on) has.add(c); else has.delete(c); },
    };
  })();`);
  if (memory !== null) page.store.set(KEY, JSON.stringify(memory));
  page.run(script);
  await page.settle();
  const frame = (): (FakeNode & { src?: string }) | undefined => page.get("hcdock").find((n) => n.tagName === "IFRAME")[0];
  return { page, frame };
}

describe("bug hunt 30 R2: the live player's memory lasts the race night, 6am to 6am", () => {
  it("BugHunt30_R2_OpenAt11pm_ReloadAt1230am_PlayerComesBack", async () => {
    // Saved at 11 PM on the 22nd: that race night is the 22nd's.
    assert.equal(ymd(at(22, 23) - 6 * 3600000), "2026-10-22");
    const t = await liveAt(at(23, 0, 30), { day: "2026-10-22", state: "open" });
    assert.ok(t.frame(), "past midnight, the same race night: the player is put back");
  });

  it("BugHunt30_R2_LastNightsOpen_DoesNotDockTonightsStream", async () => {
    const t = await liveAt(at(23, 19), { day: "2026-10-22", state: "open" });
    assert.equal(t.frame(), undefined, "last night's open is not tonight's");
  });

  it("BugHunt30_R2_PageLeftOpenIntoTheNextEvening_ReadsTheNightAfresh", async () => {
    const t = await liveAt(at(22, 23), null);
    assert.equal(t.frame(), undefined, "nothing kept yet");
    // A memory saying open for the 22nd's night, read the next evening by
    // the same page, never loaded again.
    t.page.store.set(KEY, JSON.stringify({ day: "2026-10-22", state: "open" }));
    t.page.clock = at(23, 19);
    t.page.eval("window.hcVideoBack();");
    assert.equal(t.frame(), undefined, "the page's load-time day is no longer what it compares with");
  });

  // WHY (1 Dec 2026, bug hunt 30 lookback RL1): the test above saves its
  // memory by hand as yyyy-mm-dd, which the old toDateString() day never
  // matched, so it passed on the old code too. Here the page writes "open"
  // itself, through a Watch live tap, so the old code's load-time day would
  // match it the next evening and dock the new night's stream by itself.
  it("BugHunt30_R2_OpenTappedTonight_PageLeftOpen_NextEveningDoesNotDockByItself", async () => {
    const t = await liveAt(at(22, 23), null);
    assert.equal(t.frame(), undefined, "nothing kept yet");
    const tap = t.page.get("hcwatch").find((n) => n.tagName === "BUTTON")[0];
    assert.ok(tap, "Watch live");
    tap.click();
    assert.ok(t.frame(), "Watch live docks the player");
    // A race video closes the player: closed is never written for that.
    t.page.eval("window.hcCloseVideo();");
    assert.equal(t.frame(), undefined);
    // Later the same race night, the player comes back as before.
    t.page.clock = at(23, 1);
    t.page.eval("window.hcVideoBack();");
    assert.ok(t.frame(), "1 AM is still the night it was opened");
    t.page.eval("window.hcCloseVideo();");
    // The next evening, the same page, never loaded again.
    t.page.clock = at(23, 19);
    t.page.eval("window.hcVideoBack();");
    assert.equal(t.frame(), undefined, "last night's Watch live tap does not dock tonight's stream");
  });

  it("BugHunt30_R2_TheMemoryIsWrittenUnderTheRaceNight", async () => {
    const t = await liveAt(at(23, 1), { day: "2026-10-22", state: "open" });
    assert.ok(t.frame());
    const close = t.page.get("hcdock").find((n) => n.tagName === "BUTTON" && n.getAttribute?.("aria-label") === "Close the player")[0];
    assert.ok(close, "Close the player");
    close.click();
    const kept = JSON.parse(t.page.store.get(KEY) ?? "{}") as { day?: string; state?: string };
    assert.deepEqual(kept, { day: "2026-10-22", state: "closed" }, "1 AM is still the 22nd's night");
  });
});
