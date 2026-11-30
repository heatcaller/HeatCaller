import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { schedulePage } from "../src/pages.js";
import { FOLLOW_RESULT_FRESH_MS, followResultAlerts, followResultIsFresh, isHeld, nightAlerts } from "../src/push.js";
import { FakePage, pageParts, type Answerer } from "./driverexp-rp1-fakepage.js";

/**
 * 29 Nov 2026, Asher: "results notification should only go out once the race
 * director has closed the provisional period ... and after the director signs
 * off on any changes". The laptop sends a provisional race marked "held" and
 * sends it again without the mark once it is final; the alert goes then, not
 * when the race is filed. A race with no mark - no window, or an older laptop
 * - alerts as it always did.
 */

const SID1 = "a".repeat(32);
const SID2 = "b".repeat(32);
const URL = "/c/club/mynight";

function race(sid: string, extra: Record<string, unknown> = {}): Record<string, unknown> {
  return { sid, label: "Q1 Heat 1", pos: 2, of: 6, ...extra };
}

function night(races: unknown[], name = "2026-11-29"): Record<string, unknown> {
  return { night: name, races };
}

describe("a driver's result alert waits for the result to be final", () => {
  it("says nothing for a race filed while it is held", () => {
    assert.deepEqual(nightAlerts(night([]), night([race(SID1, { held: true })]), URL), []);
  });

  it("says nothing for the first race of a new night while it is held", () => {
    assert.deepEqual(nightAlerts(night([race(SID2)], "2026-11-22"), night([race(SID1, { held: true })]), URL), []);
  });

  it("alerts once the held race comes again without its mark, with the final place", () => {
    const alerts = nightAlerts(night([race(SID1, { held: true })]), night([race(SID1, { pos: 1 })]), URL);

    assert.equal(alerts.length, 1);
    assert.equal(alerts[0]!.title, "Your result is in");
    assert.match(alerts[0]!.body, /1st of 6/);
    assert.equal(alerts[0]!.url, `/c/club/results/${SID1}`);
  });

  it("does not alert again when a final race is sent again (an Edit Result after it went final)", () => {
    assert.deepEqual(nightAlerts(night([race(SID1)]), night([race(SID1, { pos: 3 })]), URL), []);
  });

  it("alerts for an earlier race going final while a later one is still held", () => {
    const before = night([race(SID1, { held: true })]);
    const after = night([race(SID1), race(SID2, { held: true })]);
    const alerts = nightAlerts(before, after, URL);

    assert.equal(alerts.length, 1);
    assert.equal(alerts[0]!.url, `/c/club/results/${SID1}`);
  });

  it("alerts at once for a race with no mark, as an older laptop sends it", () => {
    assert.equal(nightAlerts(night([race(SID1)]), night([race(SID1), race(SID2)]), URL).length, 1);
    assert.equal(nightAlerts(undefined, night([race(SID1)]), URL).length, 1);
  });

  it("reads only held: true as held", () => {
    assert.equal(isHeld({ held: true }), true);
    assert.equal(isHeld({ held: "true" }), false);
    assert.equal(isHeld({}), false);
    assert.equal(isHeld(undefined), false);
  });
});

describe("a follower's result alert waits for the result to be final", () => {
  const now = Date.parse("2026-11-29T21:00:00Z");
  const result = (extra: Record<string, unknown> = {}) => ({
    label: "Q1 Heat 1",
    endedUtc: "2026-11-29T20:55:00Z",
    results: [{ name: "Sam P", pos: 2 }],
    ...extra,
  });

  it("says nothing for a result first sent held", () => {
    assert.deepEqual(followResultAlerts(undefined, result({ held: true }), "Sam P", "/r", now), []);
  });

  it("tells once the held result comes again final", () => {
    const alerts = followResultAlerts(result({ held: true }), result({ finalAt: "2026-11-29T20:59:00Z" }), "Sam P", "/r", now);

    assert.equal(alerts.length, 1);
    assert.equal(alerts[0]!.title, "Sam P finished 2nd");
  });

  it("says nothing for a final result sent again", () => {
    assert.deepEqual(followResultAlerts(result(), result(), "Sam P", "/r", now), []);
  });

  it("still tells a result with no mark the first time, as before", () => {
    assert.equal(followResultAlerts(undefined, result(), "Sam P", "/r", now).length, 1);
  });

  it("counts freshness from when it went final, so a long window or a late sign-off is still news", () => {
    const longAgo = new Date(now - 2 * FOLLOW_RESULT_FRESH_MS).toISOString();
    const late = result({ endedUtc: longAgo, finalAt: new Date(now - 60_000).toISOString() });

    assert.equal(followResultIsFresh(late, now), true);
    assert.equal(followResultAlerts(result({ endedUtc: longAgo, held: true }), late, "Sam P", "/r", now).length, 1);
    assert.equal(followResultIsFresh(result({ finalAt: longAgo }), now), false);
  });
});

describe("the Schedule's provisional line follows the round's state, not only the clock", () => {
  const MIN = 60_000;

  async function schedule(extra: Record<string, unknown>): Promise<FakePage> {
    const start = Date.parse("2026-11-29T19:00:00.000Z");
    const qual = {
      classes: [{
        name: "Stock",
        provisionalUntil: start + MIN,
        rows: [{ pos: 1, name: "Sam P.", main: "A", laps: 18, timeMs: 302103 }],
        ...extra,
      }],
    };
    const answer: Answerer = async (url) => url.endsWith("/snapshot/qualifying")
      ? { status: 200, body: { seq: 1, publishedAt: new Date(start).toISOString(), body: qual } }
      : { status: 404 };
    const { html, script } = pageParts(schedulePage("acme-rc", "Acme RC"));
    const page = new FakePage(html, answer);
    page.clock = start;
    page.run(script);
    await page.settle();
    return page;
  }

  it("keeps a held line up past the window's time - a query is still being checked", async () => {
    const page = await schedule({ provisional: "Provisional - a query is being checked", provisionalHeld: true });
    await page.advance(90_000);
    assert.match(page.get("qual").innerHTML, /a query is being checked/);
  });

  it("still takes an unheld line down at the time, as before", async () => {
    const page = await schedule({ provisional: "Provisional until 20:42" });
    await page.advance(90_000);
    assert.doesNotMatch(page.get("qual").innerHTML, /Provisional/);
  });
});

describe("a result that went final while the laptop was shut is old news", () => {
  const now = Date.parse("2026-11-29T23:00:00Z");

  it("sends no 'Your result is in' for a race dated final over an hour ago", () => {
    const before = night([race(SID1, { held: true })]);
    const old = night([race(SID1, { finalAt: "2026-11-29T20:05:00Z" })]);
    assert.deepEqual(nightAlerts(before, old, URL, now), []);
  });

  it("still sends one for a race final a minute ago", () => {
    const before = night([race(SID1, { held: true })]);
    const fresh = night([race(SID1, { finalAt: "2026-11-29T22:59:00Z" })]);
    assert.equal(nightAlerts(before, fresh, URL, now).length, 1);
  });
});
