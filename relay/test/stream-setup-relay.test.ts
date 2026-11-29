import assert from "node:assert/strict";
import type { Server } from "node:http";
import { describe, it } from "node:test";
import { livePage, homePage } from "../src/pages.js";
import { PushService, type PushMessage } from "../src/push.js";
import { Relay } from "../src/server.js";
import { MemoryStore } from "../src/store.js";
import { isRefusal, stillSending, streamFrom, VIDEO_NO_ANSWER_RETRY_MS, VideoCheck } from "../src/video.js";
import { ACME_TOKEN, call, tenants } from "./helpers.js";
import { SAM } from "./driverexp-r1-helpers.js";
import { FakePage, pageParts } from "./driverexp-rp1-fakepage.js";

/**
 * STREAM SETUP PLAN, the relay's part (28 Nov 2026, plans/stream-setup-plan.md):
 * S4.7 the stream heartbeat (N13), S4.8 changes reach phones at once (N12),
 * S4.9 a bot check isn't a verdict (N11), S4.5 ask YouTube again now, L23 and
 * P18 the director's test piece, P11 the videos-are-up alert waits for YouTube.
 */

const API = "/api/v1/c/acme-rc";
const RACE = "11111111111111111111111111111111";
const TEST_RACE = "22222222222222222222222222222222";
const TOKEN = "TestTokenAbCdEf0123456789";
const settle = () => new Promise((resolve) => setTimeout(resolve, 30));

interface H { base: string; relay: Relay; store: MemoryStore; sent: [string, PushMessage][]; asked: string[]; later(ms: number): void; set(iso: string): void; close(): Promise<void> }

async function relay(youtube: (id: string) => number | undefined = () => 200): Promise<H> {
  let now = Date.parse("2026-11-28T19:00:00.000Z");
  const store = new MemoryStore();
  const sent: [string, PushMessage][] = [];
  const asked: string[] = [];
  const push = new PushService({ store, subject: "https://relay.example", now: () => new Date(now) });
  (push as unknown as { signedUp: () => Promise<Set<string>> }).signedUp = async () => new Set([SAM]);
  push.send = async (_club, id, message) => { sent.push([id, message]); return 1; };
  const r = new Relay({
    store, tenants: tenants(), now: () => new Date(now), log: () => {}, push,
    videoCheck: async (id) => { asked.push(id); return youtube(id); },
  });
  const server: Server = r.listen(0, "127.0.0.1");
  await new Promise<void>((resolve) => server.once("listening", resolve));
  const address = server.address() as { port: number };
  return {
    base: `http://127.0.0.1:${address.port}`, relay: r, store, sent, asked,
    later: (ms) => { now += ms; },
    set: (iso) => { now = Date.parse(iso); },
    close: () => new Promise<void>((resolve) => server.close(() => resolve())),
  };
}

let seq = 1;
const publish = (h: H, path: string, json: unknown) => call(h, "POST", `${API}/publish/${path}?seq=${seq++}`, { token: ACME_TOKEN, json });
const piece = (videoId: string, startedUtc: string, endedUtc: string | null = null, extra: Record<string, unknown> = {}) => ({ videoId, startedUtc, endedUtc, nudge: 0, hidden: false, ...extra });
const stream = (pieces: unknown[], extra: Record<string, unknown> = {}) => ({ on: true, publicResults: true, leadIn: 10, pieces, hidden: [], juniors: [], ...extra });
const result = (sid: string, green: string) => ({ id: sid, label: "Q1 Heat 2", startedUtc: green, endedUtc: new Date(Date.parse(green) + 240_000).toISOString(), results: [] });
const beat = (h: H, json: unknown = { pieceStartedUtc: "2026-11-28T19:00:00.000Z", obs: true }) => call(h, "POST", `${API}/video/beat`, { token: ACME_TOKEN, json });
const live = async (h: H, query = "") => (await call(h, "GET", `${API}/video/live${query}`)).body;

describe("Watch live follows the stream, not the race (S4.7, N13)", () => {
  it("stays live on the heartbeat alone while the race state has gone quiet, for 90 s", async () => {
    const h = await relay();
    try {
      await publish(h, "state", { state: "Racing" });
      await publish(h, "stream", stream([piece("AAAAAAAAAAA", "2026-11-28T19:00:00.000Z")]));
      assert.equal((await beat(h)).status, 200);
      h.later(5 * 60_000);
      await beat(h);
      assert.equal((await live(h)).live, "AAAAAAAAAAA", "state is five minutes old; the heartbeat is fresh");
      h.later(89_000);
      assert.equal((await live(h)).live, "AAAAAAAAAAA");
      h.later(2_000);
      assert.equal((await live(h)).live, null, "three beats missed: not live");
    } finally {
      await h.close();
    }
  });

  it("keeps today's rule for a laptop that never sends a heartbeat", async () => {
    const h = await relay();
    try {
      await publish(h, "state", { state: "Racing" });
      await publish(h, "stream", stream([piece("AAAAAAAAAAA", "2026-11-28T19:00:00.000Z")]));
      assert.equal((await live(h)).live, "AAAAAAAAAAA", "race state under 2 minutes old");
      h.later(119_000);
      assert.equal((await live(h)).live, "AAAAAAAAAAA");
      h.later(2_000);
      assert.equal((await live(h)).live, null, "race state over 2 minutes old");
    } finally {
      await h.close();
    }
  });

  it("still needs an open piece: a heartbeat never makes an ended or hidden piece live", async () => {
    const h = await relay();
    try {
      await publish(h, "stream", stream([piece("AAAAAAAAAAA", "2026-11-28T19:00:00.000Z", "2026-11-28T19:30:00.000Z")]));
      await beat(h);
      assert.equal((await live(h)).live, null);
      await publish(h, "stream", stream([piece("AAAAAAAAAAA", "2026-11-28T19:00:00.000Z", null, { hidden: true })]));
      assert.equal((await live(h)).live, null);
      assert.equal((await live(h)).open, false);
    } finally {
      await h.close();
    }
  });

  it("takes a heartbeat only with the club's token, and only a well-formed one", async () => {
    const h = await relay();
    try {
      assert.equal((await call(h, "POST", `${API}/video/beat`, { json: { pieceStartedUtc: "2026-11-28T19:00:00.000Z" } })).status, 401);
      assert.equal((await call(h, "POST", `${API}/video/beat`, { token: "nope", json: { pieceStartedUtc: "2026-11-28T19:00:00.000Z" } })).status, 401);
      assert.equal((await beat(h, { obs: true })).status, 400);
      assert.equal((await beat(h, { pieceStartedUtc: "not a time" })).status, 400);
      assert.equal((await beat(h, { pieceStartedUtc: "2026-11-28T19:00:00.000Z", obs: null })).status, 200, "OBS not known is fine");
    } finally {
      await h.close();
    }
  });

  it("is a pure rule too: a fresh beat, else fresh race state", () => {
    const now = 1_000_000;
    assert.equal(stillSending(now, undefined, undefined), false);
    assert.equal(stillSending(now, undefined, now - 119_000), true);
    assert.equal(stillSending(now, { atMs: now - 89_000, pieceStartMs: 0, obs: undefined }, undefined), true);
    assert.equal(stillSending(now, { atMs: now - 91_000, pieceStartMs: 0, obs: false }, now - 200_000), false);
    assert.equal(stillSending(now, { atMs: now - 91_000, pieceStartMs: 0, obs: true }, now - 1_000), true, "an old beat doesn't stop fresh state counting");
  });
});

describe("stream changes reach phones at once (S4.8, N12)", () => {
  it("says a piece is open before its link is in, so phones ask every 20 s", async () => {
    const h = await relay();
    try {
      await publish(h, "stream", stream([piece("", "2026-11-28T19:00:00.000Z")]));
      await beat(h);
      const answer = await live(h);
      assert.equal(answer.live, null);
      assert.equal(answer.open, true);
      h.later(5 * 60_000);
      assert.equal((await live(h)).open, false, "not while the laptop has stopped sending");
    } finally {
      await h.close();
    }
  });

  it("Live asks every 20 s while a piece is open, once a minute otherwise", async () => {
    for (const open of [true, false]) {
      let asks = 0;
      const { html, script } = pageParts(livePage("acme-rc", "Acme RC"));
      const page = new FakePage(html, async (url) => {
        if (url.includes("/video/live")) { asks++; return { status: 200, body: { ok: true, live: null, open } }; }
        return { status: 404 };
      });
      page.run(script);
      await page.settle();
      assert.equal(asks, 1);
      await page.advance(20_000);
      assert.equal(asks, open ? 2 : 1, open ? "20 s on, asked again" : "not yet");
      await page.advance(40_000);
      assert.equal(asks, open ? 4 : 2, "a minute on");
    }
  });

  it("Home asks every 20 s while a piece is open", () => {
    const html = homePage("acme-rc", "Acme RC");
    assert.match(html, /homeLive\.open \? 20000 : 60000/);
    assert.match(html, /'\/video\/live', \{ cache: 'no-store' \}/, "Home never sends a test token");
  });
});

describe("a bot check isn't a verdict (S4.9, N11)", () => {
  it("only 401 and 404 are refusals", () => {
    assert.equal(isRefusal(401), true);
    assert.equal(isRefusal(404), true);
    for (const s of [403, 429, 500, 502, 503, undefined]) assert.equal(isRefusal(s), false, String(s));
  });

  it("a 403, a 429 or a 5xx leaves the video playing and asks again soon", async () => {
    for (const status of [403, 429, 503]) {
      let now = Date.parse("2026-11-28T19:00:00Z");
      const asked: string[] = [];
      const check = new VideoCheck(async (id) => { asked.push(id); return status; }, () => new Date(now));
      await check.saw("acme-rc", ["AAAAAAAAAAA"]);
      assert.equal(check.dead("acme-rc").size, 0, `${status} is not refused`);
      now += VIDEO_NO_ANSWER_RETRY_MS;
      await check.saw("acme-rc", ["AAAAAAAAAAA"]);
      assert.equal(asked.length, 2, `${status} is asked again with the no-answer backoff`);
    }
  });

  it("a 403 doesn't undo a real refusal either", async () => {
    const answers = [401, 403];
    let now = Date.parse("2026-11-28T19:00:00Z");
    const check = new VideoCheck(async () => answers.shift() ?? 403, () => new Date(now));
    await check.saw("acme-rc", ["AAAAAAAAAAA"]);
    now += 2 * 60_000;
    await check.saw("acme-rc", ["AAAAAAAAAAA"]);
    assert.equal(check.dead("acme-rc").size, 1);
  });
});

describe("ask YouTube again now (S4.5)", () => {
  const ask = (h: H, json: unknown) => call(h, "POST", `${API}/video/asknow`, { token: ACME_TOKEN, json });

  it("a 200 clears a refusal at once, without the backoff's wait", async () => {
    let status = 401;
    const h = await relay(() => status);
    try {
      await publish(h, "stream", stream([piece("AAAAAAAAAAA", "2026-11-28T19:00:00.000Z")]));
      await settle();
      assert.deepEqual((await call(h, "GET", `${API}/video/check`, { token: ACME_TOKEN })).body.dead, ["AAAAAAAAAAA"]);
      status = 200;
      const answer = await ask(h, { id: "AAAAAAAAAAA", laptop: 200 });
      assert.equal(answer.status, 200);
      assert.deepEqual(answer.body, { ok: true, id: "AAAAAAAAAAA", status: 200, refused: false });
      assert.deepEqual((await call(h, "GET", `${API}/video/check`, { token: ACME_TOKEN })).body.dead, []);
    } finally {
      await h.close();
    }
  });

  it("the laptop's 200 overrules a relay that couldn't ask, but not a 401 the relay heard itself", async () => {
    let status: number | undefined = 401;
    const h = await relay(() => status);
    try {
      await publish(h, "stream", stream([piece("AAAAAAAAAAA", "2026-11-28T19:00:00.000Z")]));
      await settle();
      assert.equal((await ask(h, { id: "AAAAAAAAAAA", laptop: 200 })).body.refused, true, "the relay's own 401 stands");
      h.later(20_000);
      status = 403;
      const answer = (await ask(h, { id: "AAAAAAAAAAA", laptop: 200 })).body;
      assert.equal(answer.status, 403);
      assert.equal(answer.refused, false, "a bot check, and the laptop says it plays");
      h.later(20_000);
      status = 401;
      await ask(h, { id: "AAAAAAAAAAA", laptop: 200 });
      h.later(20_000);
      status = undefined;
      assert.equal((await ask(h, { id: "AAAAAAAAAAA" })).body.refused, true, "no answer and no word from the laptop: as it was");
    } finally {
      await h.close();
    }
  });

  it("once per 20 s per video", async () => {
    const h = await relay();
    try {
      assert.equal((await ask(h, { id: "AAAAAAAAAAA" })).status, 200);
      const again = await ask(h, { id: "AAAAAAAAAAA" });
      assert.equal(again.status, 429);
      assert.equal(again.body.error, "Asked a moment ago. Try again in 20 seconds.");
      assert.equal((await ask(h, { id: "BBBBBBBBBBB" })).status, 200, "another video is its own");
      h.later(20_000);
      assert.equal((await ask(h, { id: "AAAAAAAAAAA" })).status, 200);
      assert.deepEqual(h.asked, ["AAAAAAAAAAA", "BBBBBBBBBBB", "AAAAAAAAAAA"]);
    } finally {
      await h.close();
    }
  });

  it("needs the club's token and a YouTube id", async () => {
    const h = await relay();
    try {
      assert.equal((await call(h, "POST", `${API}/video/asknow`, { json: { id: "AAAAAAAAAAA" } })).status, 401);
      assert.equal((await ask(h, { id: "not-an-id" })).status, 400);
      assert.equal((await ask(h, {})).status, 400);
      assert.deepEqual(h.asked, []);
    } finally {
      await h.close();
    }
  });
});

describe("the director's test piece (L23, P18)", () => {
  async function testNight(h: H) {
    await call(h, "POST", `${API}/nights/open`, { token: ACME_TOKEN, json: { open: true } });
    await publish(h, "state", { state: "Racing" });
    await publish(h, `results/${TEST_RACE}`, result(TEST_RACE, "2026-11-28T19:05:00.000Z"));
    await publish(h, `nights/${SAM}`, { name: "Sam Parker", races: [{ sid: TEST_RACE, label: "Q1 Heat 2" }] });
    await publish(h, "stream", stream([piece("TTTTTTTTTTT", "2026-11-28T19:00:00.000Z", null, { test: true })], { testToken: TOKEN }));
    await beat(h);
    await settle();
  }

  it("never shows to drivers, only on the director's link, and says it's a test", async () => {
    const h = await relay();
    try {
      await testNight(h);
      const drivers = await live(h);
      assert.equal(drivers.live, null);
      assert.equal(drivers.open, false, "a driver's phone doesn't even ask faster");
      assert.equal(drivers.test, undefined);
      assert.equal((await live(h, "?test=WrongTokenAbCdEf01234567")).live, null);
      assert.equal((await live(h, "?test=" + TOKEN.slice(0, -1))).live, null, "a shorter guess");
      const director = await live(h, "?test=" + TOKEN);
      assert.equal(director.live, "TTTTTTTTTTT");
      assert.equal(director.test, true);
    } finally {
      await h.close();
    }
  });

  it("gives its races no video, no last race, and no alert, even once it has ended and plays", async () => {
    const h = await relay();
    try {
      await testNight(h);
      await publish(h, "stream", stream([piece("TTTTTTTTTTT", "2026-11-28T19:00:00.000Z", "2026-11-28T19:20:00.000Z", { test: true })], { testToken: TOKEN }));
      await settle();
      assert.equal((await call(h, "GET", `${API}/video/race/${TEST_RACE}`)).status, 404);
      assert.equal((await live(h)).last, null);
      const night = await call(h, "POST", `${API}/video/night`, { json: { id: SAM } });
      assert.deepEqual(night.body.videos, {});
      assert.deepEqual(night.body.missed, [], "a test isn't a stream that missed the race");
      assert.equal(h.sent.filter(([, m]) => m.tag === "hc-video").length, 0);
    } finally {
      await h.close();
    }
  });

  it("says test only for the test piece, not a real piece that shares its link", async () => {
    const h = await relay();
    try {
      await publish(h, "stream", stream([
        piece("AAAAAAAAAAA", "2026-11-28T18:00:00.000Z", "2026-11-28T18:10:00.000Z", { test: true }),
        piece("AAAAAAAAAAA", "2026-11-28T19:00:00.000Z"),
      ], { testToken: TOKEN }));
      await beat(h);
      const director = await live(h, "?test=" + TOKEN);
      assert.equal(director.live, "AAAAAAAAAAA");
      assert.equal(director.test, undefined, "the live piece is the real one");
    } finally {
      await h.close();
    }
  });

  it("is a real piece from a laptop that sends no test field, and a bad token is no token", () => {
    const s = streamFrom(stream([piece("AAAAAAAAAAA", "2026-11-28T19:00:00.000Z")], { testToken: "short" }))!;
    assert.equal(s.pieces[0]!.test, false);
    assert.equal(s.testToken, "");
  });
});

describe("the videos-are-up alert waits for YouTube (P11)", () => {
  async function night(h: H) {
    await call(h, "POST", `${API}/nights/open`, { token: ACME_TOKEN, json: { open: true } });
    await publish(h, `results/${RACE}`, result(RACE, "2026-11-28T19:05:00.000Z"));
    await publish(h, `nights/${SAM}`, { name: "Sam Parker", races: [{ sid: RACE, label: "Q1 Heat 2" }] });
  }
  const alerts = (h: H) => h.sent.filter(([, m]) => m.tag === "hc-video");

  it("not while the piece is still streaming, then once its first check after the end answers 200", async () => {
    const h = await relay();
    try {
      await night(h);
      await publish(h, "stream", stream([piece("AAAAAAAAAAA", "2026-11-28T19:00:00.000Z")]));
      await settle();
      assert.equal(alerts(h).length, 0, "still streaming");
      const before = h.asked.length;
      h.later(40 * 60_000);
      await publish(h, "stream", stream([piece("AAAAAAAAAAA", "2026-11-28T19:00:00.000Z", "2026-11-28T19:40:00.000Z")]));
      await settle();
      assert.equal(h.asked.length, before + 1, "asked once more after the end, though it played before");
      assert.equal(alerts(h).length, 1);
      assert.equal(alerts(h)[0]![1].title, "Videos from tonight are up");
    } finally {
      await h.close();
    }
  });

  it("holds while YouTube is still processing, and goes when a later check answers 200", async () => {
    let status = 200;
    const h = await relay(() => status);
    try {
      await night(h);
      await publish(h, "stream", stream([piece("AAAAAAAAAAA", "2026-11-28T19:00:00.000Z")]));
      await settle();
      h.later(40 * 60_000);
      status = 404;
      await publish(h, "stream", stream([piece("AAAAAAAAAAA", "2026-11-28T19:00:00.000Z", "2026-11-28T19:40:00.000Z")]));
      await settle();
      assert.equal(alerts(h).length, 0, "not playable yet");
      status = 200;
      h.later(2 * 60_000);
      // Any read of the stream sets off the checks that are due (V7).
      await call(h, "GET", `${API}/video/check`, { token: ACME_TOKEN });
      await settle();
      assert.equal(alerts(h).length, 1);
      await publish(h, "stream", stream([piece("AAAAAAAAAAA", "2026-11-28T19:00:00.000Z", "2026-11-28T19:40:00.000Z")], { leadIn: 12 }));
      await settle();
      assert.equal(alerts(h).length, 1, "once a night still");
    } finally {
      await h.close();
    }
  });

  it("no answer after the end is asked again on the backoff, not on every send", async () => {
    let status: number | undefined = 200;
    const h = await relay(() => status);
    try {
      await night(h);
      await publish(h, "stream", stream([piece("AAAAAAAAAAA", "2026-11-28T19:00:00.000Z")]));
      await settle();
      h.later(40 * 60_000);
      status = 429;
      const ended = stream([piece("AAAAAAAAAAA", "2026-11-28T19:00:00.000Z", "2026-11-28T19:40:00.000Z")]);
      await publish(h, "stream", ended);
      await settle();
      const after = h.asked.length;
      h.later(10_000);
      await publish(h, "stream", { ...ended, leadIn: 11 });
      h.later(10_000);
      await publish(h, "stream", { ...ended, leadIn: 12 });
      await settle();
      assert.equal(h.asked.length, after, "two more sends, no more asks");
      assert.equal(alerts(h).length, 0);
    } finally {
      await h.close();
    }
  });

  it("one video on two pieces (the same broadcast, reconnected) waits for the last piece to end", async () => {
    const h = await relay();
    try {
      await night(h);
      await publish(h, "stream", stream([
        piece("AAAAAAAAAAA", "2026-11-28T19:00:00.000Z", "2026-11-28T19:02:00.000Z"),
        piece("AAAAAAAAAAA", "2026-11-28T19:03:00.000Z"),
      ]));
      await settle();
      assert.equal(alerts(h).length, 0, "still streaming in piece 2");
      h.later(40 * 60_000);
      const before = h.asked.length;
      await publish(h, "stream", stream([
        piece("AAAAAAAAAAA", "2026-11-28T19:00:00.000Z", "2026-11-28T19:02:00.000Z"),
        piece("AAAAAAAAAAA", "2026-11-28T19:03:00.000Z", "2026-11-28T19:40:00.000Z"),
      ]));
      await settle();
      assert.equal(h.asked.length, before + 1, "asked after piece 2's end");
      assert.equal(alerts(h).length, 1);
    } finally {
      await h.close();
    }
  });

  it("writes nothing over kept checks it couldn't read", async () => {
    const saved: unknown[] = [];
    let now = Date.parse("2026-11-28T19:00:00Z");
    const check = new VideoCheck(async () => 200, () => new Date(now), {
      load: async () => { throw new Error("disk busy"); },
      save: async (_club, checks) => { saved.push(checks); },
    });
    await check.ended("acme-rc", "AAAAAAAAAAA", now);
    const answer = await check.askNow("acme-rc", "AAAAAAAAAAA", true);
    assert.equal(answer.status, 200, "YouTube's answer still comes back");
    assert.deepEqual(saved, []);
    now += 1000;
    assert.equal(check.playableAfterEnd("acme-rc", "AAAAAAAAAAA"), false);
  });

  it("a video that plays and ends in one send goes straight away", async () => {
    const h = await relay();
    try {
      await night(h);
      await publish(h, "stream", stream([piece("AAAAAAAAAAA", "2026-11-28T19:00:00.000Z", "2026-11-28T19:40:00.000Z")]));
      await settle();
      assert.equal(alerts(h).length, 1);
      assert.equal(h.asked.length, 1, "the arrival check counts as the one after the end");
    } finally {
      await h.close();
    }
  });
});
