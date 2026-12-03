import assert from "node:assert/strict";
import { createContext, runInContext } from "node:vm";
import { describe, it } from "node:test";
import { resultsPage } from "../src/pages.js";
import { withSharedInline } from "./pagescript.js";

/**
 * BUG HUNT 32 (1 Dec 2026), the relay's phone pages, fixer R:
 *  - R1: Results kept a failed Watch this race ask (no signal, or a busy or
 *    restarting relay's 429 or 5xx) as "no video" for five minutes, so the
 *    button stayed missing after the signal came back.
 */

const RESULTS = withSharedInline(resultsPage("acme-rc", "Acme RC"));
const SID = "fedcba9876543210fedcba9876543210";
const VIDEO = { id: "AAAAAAAAAAA", t: 120, end: 300 };

type Answer = { status: number; body?: unknown } | "no signal";

/** Results' raceVideoOf, run on its own with a fetch that gives the answers in turn. */
function results(answers: Answer[]) {
  const from = RESULTS.indexOf("const raceVideos = new Map();");
  const to = RESULTS.indexOf("\n}\n", RESULTS.indexOf("async function raceVideoOf(", from)) + 3;
  assert.ok(from > 0, "Results keeps what it was told about each race's video");
  let asked = 0;
  let clock = Date.parse("2026-12-01T20:00:00Z");
  const context = createContext({
    CLUB: "acme-rc",
    encodeURIComponent,
    Date: { now: () => clock },
    hcVideoOk: (v: { id?: unknown } | null) => !!v && typeof v.id === "string",
    fetch: async () => {
      const a = answers[Math.min(asked, answers.length - 1)]!;
      asked += 1;
      if (a === "no signal") throw new TypeError("Failed to fetch");
      return { ok: a.status >= 200 && a.status < 300, status: a.status, json: async () => a.body };
    },
  });
  runInContext(`${RESULTS.slice(from, to)}\nthis.raceVideoOf = raceVideoOf;`, context);
  const ask = context.raceVideoOf as (sid: string, name: string) => Promise<unknown>;
  return {
    ask: () => ask(SID, ""),
    asked: () => asked,
    later: (ms: number) => { clock += ms; },
  };
}

describe("bug hunt 32 R1: a failed Watch this race ask is not kept as 'no video'", () => {
  it("BugHunt32_R1_NoSignal_AsksAgainNextOpen_AndShowsTheVideo", async () => {
    const page = results(["no signal", { status: 200, body: { video: VIDEO } }]);
    assert.equal(await page.ask(), null, "no button while there is no signal");
    page.later(30000);
    assert.deepEqual(await page.ask(), VIDEO, "the next open asks again and finds the video");
    assert.equal(page.asked(), 2);
  });

  it("BugHunt32_R1_BusyOrRestartingRelay_AsksAgainNextOpen", async () => {
    for (const status of [429, 500, 502, 503]) {
      const page = results([{ status }, { status: 200, body: { video: VIDEO } }]);
      assert.equal(await page.ask(), null);
      assert.deepEqual(await page.ask(), VIDEO, `a ${status} is not remembered`);
    }
  });

  it("BugHunt32_R1_RealNoVideo404_StillKeptForFiveMinutes", async () => {
    const page = results([{ status: 404 }, { status: 200, body: { video: VIDEO } }]);
    assert.equal(await page.ask(), null);
    page.later(299000);
    assert.equal(await page.ask(), null, "a race with no video is not asked about again inside five minutes");
    assert.equal(page.asked(), 1);
    page.later(2000);
    assert.deepEqual(await page.ask(), VIDEO, "and is asked again after five minutes");
  });

  it("BugHunt32_R1_AVideo_StillKeptForFiveMinutes", async () => {
    const page = results([{ status: 200, body: { video: VIDEO } }, "no signal"]);
    assert.deepEqual(await page.ask(), VIDEO);
    page.later(60000);
    assert.deepEqual(await page.ask(), VIDEO, "served from what was kept, without asking");
    assert.equal(page.asked(), 1);
  });
});
