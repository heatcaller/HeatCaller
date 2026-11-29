import assert from "node:assert/strict";
import type { Server } from "node:http";
import { describe, it } from "node:test";
import { familyPage, homePage, livePage, nightPage, resultsPage, sharedAssetOf } from "../src/pages.js";
import { Relay } from "../src/server.js";
import { MemoryStore } from "../src/store.js";
import { liveOpenOnly, livePiece, raceVideo, streamFrom } from "../src/video.js";
import { ACME_TOKEN, call, tenants } from "./helpers.js";
import { SAM } from "./driverexp-r1-helpers.js";
import { FakePage, pageParts, type FakeNode } from "./driverexp-rp1-fakepage.js";

/**
 * OPEN IN YOUTUBE AT THIS RACE (28 Nov 2026, stream setup plan S4.3,
 * decision 5; Asher: "show it"). When YouTube won't let a video play on
 * other sites but the laptop knows it plays on YouTube's own (signed in:
 * Unlisted or Public, only embedding off), the piece says watchOnYouTube and
 * phones get a plain link to YouTube at the race instead of nothing.
 */

const API = "/api/v1/c/acme-rc";
const RACE = "11111111111111111111111111111111";
const VID = "AAAAAAAAAAA";
const settle = () => new Promise((resolve) => setTimeout(resolve, 30));

const piece = (extra: Record<string, unknown> = {}) => ({ videoId: VID, startedUtc: "2026-11-28T19:00:00.000Z", endedUtc: null, nudge: 0, hidden: false, ...extra });
const doc = (pieces: unknown[], extra: Record<string, unknown> = {}) => ({ on: true, publicResults: true, leadIn: 10, pieces, hidden: [], juniors: [], ...extra });
const race = { sid: RACE, startedUtc: "2026-11-28T19:05:00.000Z", endedUtc: "2026-11-28T19:09:00.000Z" };
const refused = new Set([VID]);

describe("the rule: open-only only when refused and known to play on YouTube (S4.3)", () => {
  it("keeps a refused video, open-only, at the race's moment, when the piece says watchOnYouTube", () => {
    const v = raceVideo(streamFrom(doc([piece({ watchOnYouTube: true })]), refused), race, false);
    assert.ok(v);
    assert.equal(v.id, VID);
    assert.equal(v.t, 290, "5 minutes in, less the 10 s lead-in");
    assert.equal(v.openOnly, true);
  });

  it("gives nothing for a refused video from a laptop that sends no such field, as before", () => {
    assert.equal(raceVideo(streamFrom(doc([piece()]), refused), race, false), undefined);
    assert.equal(raceVideo(streamFrom(doc([piece({ watchOnYouTube: "yes" })]), refused), race, false), undefined, "only true counts");
    assert.equal(livePiece(streamFrom(doc([piece()]), refused)), undefined);
  });

  it("plays embedded as before when YouTube hasn't refused it (a later 200 brings the player back)", () => {
    const v = raceVideo(streamFrom(doc([piece({ watchOnYouTube: true })])), race, false);
    assert.ok(v);
    assert.equal(v.openOnly, undefined);
  });

  it("never offers a taken-down video, not even as a link", () => {
    const stream = streamFrom(doc([piece({ watchOnYouTube: true })]), refused, 10, new Set([VID]));
    assert.equal(raceVideo(stream, race, false), undefined);
    assert.equal(livePiece(stream), undefined);
  });

  it("keeps hidden races, hidden and test pieces, juniors and the public-results setting exactly as before", () => {
    const open = (extra: Record<string, unknown>, top: Record<string, unknown> = {}, forPublic = false) =>
      raceVideo(streamFrom(doc([piece({ watchOnYouTube: true, ...extra })], top), refused), race, forPublic);
    assert.equal(open({}, { hidden: [RACE] }), undefined, "a hidden race");
    assert.equal(open({ hidden: true }), undefined, "a hidden piece");
    assert.equal(open({ test: true }), undefined, "the director's test piece");
    assert.equal(open({}, { juniors: [RACE] }, true), undefined, "a junior's race on public results");
    assert.ok(open({}, { juniors: [RACE] }, false), "but on their own night, as before");
    assert.equal(open({}, { publicResults: false }, true), undefined, "video on drivers' own nights only");
    assert.equal(open({}, { on: false }), undefined, "video off");
  });

  it("says the live piece is open-only, and only for a refused one", () => {
    const stream = streamFrom(doc([piece({ watchOnYouTube: true })]), refused);
    assert.equal(livePiece(stream)?.videoId, VID);
    assert.equal(liveOpenOnly(stream, livePiece(stream)), true);
    const fine = streamFrom(doc([piece({ watchOnYouTube: true })]));
    assert.equal(liveOpenOnly(fine, livePiece(fine)), false);
  });
});

interface H { relay: Relay; base: string; store: MemoryStore; close(): Promise<void> }

async function relay(youtube: number): Promise<H> {
  const now = Date.parse("2026-11-28T19:10:00.000Z");
  const store = new MemoryStore();
  const r = new Relay({ store, tenants: tenants(), now: () => new Date(now), log: () => {}, videoCheck: async () => youtube });
  const server: Server = r.listen(0, "127.0.0.1");
  await new Promise<void>((resolve) => server.once("listening", resolve));
  const address = server.address() as { port: number };
  return { relay: r, store, base: `http://127.0.0.1:${address.port}`, close: () => new Promise<void>((resolve) => server.close(() => resolve())) };
}

let seq = 1;
const publish = (h: H, path: string, json: unknown) => call(h, "POST", `${API}/publish/${path}?seq=${seq++}`, { token: ACME_TOKEN, json });

async function night(h: H, extra: Record<string, unknown> = {}) {
  await call(h, "POST", `${API}/nights/open`, { token: ACME_TOKEN, json: { open: true } });
  await publish(h, "state", { state: "Racing" });
  await publish(h, `results/${RACE}`, { id: RACE, label: "Q1 Heat 2", startedUtc: race.startedUtc, endedUtc: race.endedUtc, results: [] });
  await publish(h, `nights/${SAM}`, { name: "Sam Parker", races: [{ sid: RACE, label: "Q1 Heat 2" }] });
  await publish(h, "stream", doc([piece(extra)]));
  // The relay's own check with YouTube runs on the first read.
  await call(h, "GET", `${API}/video/race/${RACE}`);
  await settle();
}

describe("the relay's answers (S4.3)", () => {
  it("video/race, video/night and video/live keep a refused video open-only when the piece says watchOnYouTube", async () => {
    const h = await relay(401);
    try {
      await night(h, { watchOnYouTube: true });
      const one = await call(h, "GET", `${API}/video/race/${RACE}`);
      assert.equal(one.status, 200);
      assert.equal(one.body.video.openOnly, true);
      const mine = await call(h, "POST", `${API}/video/night`, { json: { id: SAM } });
      assert.equal(mine.body.videos[RACE].openOnly, true);
      const live = (await call(h, "GET", `${API}/video/live`)).body;
      assert.equal(live.live, VID);
      assert.equal(live.openOnly, true);
    } finally {
      await h.close();
    }
  });

  it("gives nothing for a refused video from an old laptop, as before", async () => {
    const h = await relay(401);
    try {
      await night(h);
      assert.equal((await call(h, "GET", `${API}/video/race/${RACE}`)).status, 404);
      const live = (await call(h, "GET", `${API}/video/live`)).body;
      assert.equal(live.live, null);
      assert.equal(live.openOnly, undefined);
    } finally {
      await h.close();
    }
  });

  it("plays embedded when YouTube says it plays, even with the field still set", async () => {
    const h = await relay(200);
    try {
      await night(h, { watchOnYouTube: true });
      assert.equal((await call(h, "GET", `${API}/video/race/${RACE}`)).body.video.openOnly, undefined);
      assert.equal((await call(h, "GET", `${API}/video/live`)).body.openOnly, undefined);
    } finally {
      await h.close();
    }
  });
});

function linkIn(root: FakeNode, words: RegExp): FakeNode | undefined {
  return root.find((n) => n.tagName === "A" && words.test(n.textContent))[0];
}

async function livePageWith(answer: () => Record<string, unknown>, search = ""): Promise<FakePage> {
  const { html, script } = pageParts(livePage("acme-rc", "Acme RC"));
  const page = new FakePage(html, async (url) => (url.includes("/video/live") ? { status: 200, body: { ok: true, ...answer() } } : { status: 404 }), { search });
  page.run(script);
  await page.settle();
  return page;
}

describe("what phones show (S4.3)", () => {
  it("Live: Open in YouTube, a plain link to the stream on YouTube, never a docked player", async () => {
    const page = await livePageWith(() => ({ live: VID, openOnly: true }), "?watch=1");
    const watch = page.get("hcwatch");
    assert.equal(watch.hidden, false);
    const a = linkIn(watch, /^Open in YouTube$/);
    assert.ok(a, "the link");
    assert.equal(a.href, `https://www.youtube.com/watch?v=${VID}`);
    assert.match(a.className, /\bgo\b/);
    assert.equal((a as unknown as { target: string }).target, "_blank", "opens the YouTube app on a phone");
    assert.match(watch.textContent, /This club’s videos play on YouTube’s own site\./);
    assert.equal(watch.find((n) => n.tagName === "BUTTON").length, 0, "no Watch live button");
    assert.equal(page.get("hcdock").children.length, 0, "?watch=1 docks nothing");
    assert.equal(page.get("hcdock").find((n) => n.tagName === "IFRAME").length, 0);
  });

  it("Live: a docked player goes when the stream turns open-only, and the link takes its place", async () => {
    let answer: Record<string, unknown> = { live: VID };
    const page = await livePageWith(() => answer);
    page.get("hcwatch").find((n) => n.tagName === "BUTTON" && /Watch live/.test(n.textContent))[0]!.click();
    assert.equal(page.get("hcdock").find((n) => n.tagName === "IFRAME").length, 1);
    answer = { live: VID, openOnly: true, open: true };
    await page.advance(20_000);
    assert.equal(page.get("hcdock").hidden, true);
    assert.equal(page.get("hcdock").find((n) => n.tagName === "IFRAME").length, 0);
    assert.ok(linkIn(page.get("hcwatch"), /^Open in YouTube$/));
  });

  it("Me: Open in YouTube at this race and at my best lap, the line, and the club can still be asked; no player, no share", async () => {
    const { html, script } = pageParts(nightPage("acme-rc", "Acme RC"));
    const page = new FakePage(html, async (url) => {
      if (url.endsWith("/video/night")) {
        return { status: 200, body: { ok: true, videos: { [RACE]: { id: VID, t: 290, end: 540, laps: [300, 310.5, 320], best: 1, openOnly: true } }, missed: [] } };
      }
      if (url.endsWith("/night")) {
        return {
          status: 200,
          body: { ok: true, night: { driver: "Bill", title: "Club Night", when: "Thursday", night: "2026-10-22", races: [{ sid: RACE, label: "Q1 Heat 2", at: "2026-10-22T18:30:00Z", pos: 3, of: 8, laps: 7, bestMs: 8500 }] } },
        };
      }
      return { status: 404 };
    }, { hash: "#d=a1b2c3d4e5f60718293a" });
    page.run(script);
    await page.settle();
    const card = page.get("nx");
    const race = linkIn(card, /^Open in YouTube at this race$/);
    assert.ok(race);
    assert.equal(race.href, `https://www.youtube.com/watch?v=${VID}&t=290s`);
    const best = linkIn(card, /^Open in YouTube at my best lap$/);
    assert.ok(best);
    assert.equal(best.href, `https://www.youtube.com/watch?v=${VID}&t=310s`);
    assert.match(card.textContent, /This club’s videos play on YouTube’s own site\./);
    assert.match(card.textContent, /Ask the club to hide this video/);
    assert.doesNotMatch(card.textContent, /Watch my race|Share this race/);
    race.click();
    assert.equal(page.body.find((n) => n.tagName === "IFRAME").length, 0, "no embedded player");
  });

  it("the player sheet refuses an open-only video, wherever it's asked from", () => {
    const { html, script } = pageParts(resultsPage("acme-rc", "Acme RC"));
    const page = new FakePage(html, async () => ({ status: 404 }));
    page.run(script);
    assert.equal(page.eval(`hcVideoSheet({ id: '${VID}', t: 1, end: 2, openOnly: true }, {})`), null);
    const link = page.eval(`hcVideoLink({ id: '${VID}', t: 61.7, end: 90 }, 'Open in YouTube at this race', 'Open it')`) as FakeNode;
    assert.equal(link.href, `https://www.youtube.com/watch?v=${VID}&t=61s`);
    assert.equal((link as unknown as { target: string }).target, "_blank");
    assert.match(link.className, /go quiet hcvbtn hcvopen/);
  });

  it("Results, Home and the family page draw the link for an open-only video", () => {
    const results = resultsPage("acme-rc", "Acme RC");
    assert.match(results, /if \(hcVideoOpenOnly\(v\)\) \{\s*at\.appendChild\(hcVideoLink\(v, 'Open in YouTube at this race'/);
    assert.match(results, /'Open in YouTube at their best lap'/);
    const home = homePage("acme-rc", "Acme RC");
    assert.match(home, /openOnly = !!\(body && body\.openOnly === true\)/);
    assert.match(home, /Live on YouTube now \\u00b7 Open in YouTube/);
    assert.match(home, /'https:\/\/www\.youtube\.com\/watch\?v=' \+ encodeURIComponent\(live\)/);
    assert.match(familyPage("acme-rc", "Acme RC"), /if \(hcVideoOpenOnly\(v\)\) \{\s*row\.appendChild\(hcVideoLink\(v, 'Open in YouTube at this race'/);
  });

  it("the link has the kit's look and a 44 px target", () => {
    assert.match(sharedAssetOf("app.css")!.body, /a\.hcvopen \{[^}]*min-height: 44px/);
  });
});
