import assert from "node:assert/strict";
import { createContext, runInContext } from "node:vm";
import { describe, it } from "node:test";
import { homePage } from "../src/pages.js";
import { withSharedInline } from "./pagescript.js";

// 1 Dec 2026, Asher ("between heats as well"): Home's "Live on YouTube now ·
// Watch" showed only under the On track card, so between heats, before the
// first race and after the last, Home gave no sign the stream was on.

const HOME = withSharedInline(homePage("acme-rc", "Acme RC"));
const VID = "AAAAAAAAAAA";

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
  remove(): void { if (this.holder !== undefined) this.holder.kids = this.holder.kids.filter((k) => k !== this); }

  insertAdjacentElement(where: string, e: El): void {
    assert.equal(where, "afterend");
    assert.ok(this.holder);
    e.holder = this.holder;
    this.holder.kids.splice(this.holder.kids.indexOf(this) + 1, 0, e);
  }
}

/** Home's #now: its children, the selectors the script uses, and appendChild. */
class Card {
  kids: El[] = [];

  private match(sel: string): El[] {
    const classes = sel.split(".").filter(Boolean);
    return this.kids.filter((k) => classes.every((c) => k.has(c)));
  }

  querySelector(sel: string): El | null { return this.match(sel)[0] ?? null; }
  querySelectorAll(sel: string): El[] { return this.match(sel); }

  appendChild(e: El): void {
    e.holder = this;
    this.kids.push(e);
  }

  withHero(cls: string): Card {
    const hero = new El();
    hero.className = cls;
    hero.holder = this;
    this.kids = [hero];
    return this;
  }

  buttons(): El[] { return this.kids.filter((k) => k.has("hcvlive") && k.has("go")); }
}

function draw(card: Card, openOnly = false): void {
  const from = HOME.indexOf("function homeLiveDraw() {");
  const to = HOME.indexOf("\n}\n", from) + 3;
  assert.ok(from > 0, "Home draws its live button");
  const context = createContext({
    now: card,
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

describe("Home's Watch shows between heats as well", () => {
  it("goes under the On track card while racing, as before", () => {
    const card = new Card().withHero("hero live");
    draw(card);
    assert.equal(card.buttons().length, 1);
    assert.equal(card.kids.indexOf(card.buttons()[0]!), 1, "straight under the card");
  });

  it("goes under the On now card between heats", () => {
    const card = new Card().withHero("hero next");
    draw(card);
    assert.equal(card.buttons().length, 1);
    assert.match(card.buttons()[0]!.textContent, /Live on YouTube now/);
    assert.equal(card.kids.indexOf(card.buttons()[0]!), 1);
  });

  it("goes under the racing-done card after the last race", () => {
    const card = new Card().withHero("hero");
    draw(card);
    assert.equal(card.buttons().length, 1);
  });

  it("shows on its own when Home has no card", () => {
    const card = new Card();
    draw(card);
    assert.equal(card.buttons().length, 1);
    assert.equal(card.kids.length, 1);
  });

  it("an open-only stream gets its link then its note, with or without a card", () => {
    const under = new Card().withHero("hero next");
    draw(under, true);
    assert.ok(under.kids[1]!.has("hcvopen"), "the link straight under the card");
    assert.ok(under.kids[2]!.has("hcvonyt"), "then the note");

    const alone = new Card();
    draw(alone, true);
    assert.ok(alone.kids[0]!.has("hcvopen"));
    assert.ok(alone.kids[1]!.has("hcvonyt"));
  });

  it("Home asks for the stream on every poll, not only while racing", () => {
    const from = HOME.indexOf("async function load() {");
    const to = HOME.indexOf("\n}\n", from);
    const load = HOME.slice(from, to);
    const live = load.indexOf("if (live) {");
    const asked = load.indexOf("void homeLiveVideo();");
    assert.ok(live > 0 && asked > 0);
    assert.equal(load.split("void homeLiveVideo();").length, 2, "asked once");
    assert.ok(asked > load.indexOf("now.innerHTML = '<div class=\"hero\">'"), "after every card is drawn");
  });
});
