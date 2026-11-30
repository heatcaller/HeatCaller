import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { MemoryStore } from "../src/store.js";
import { raceVideo, STREAM_OPEN_PIECE_MAX_MS, streamFrom, streamNightId, streamNightReplaced } from "../src/video.js";
import { ACME_TOKEN, call, start, type Harness } from "./helpers.js";

/**
 * BUG HUNT 25 (29 Nov 2026), race video on the relay:
 *  - #37: a race video's "best lap" was the dash from the grid for a driver
 *    credited with the start lap.
 *  - #41: the relay kept two copies of every signed-in night, because the
 *    laptop moves the first piece's start after its first send.
 */

const SID = "0123456789abcdef0123456789abcdef";
const PIECE_AT = "2026-11-14T23:00:00.000Z";
const STREAM = {
  on: true,
  publicResults: true,
  leadIn: 10,
  pieces: [{ videoId: "AAAAAAAAAAA", startedUtc: PIECE_AT, endedUtc: null, nudge: 0 }],
  hidden: [] as string[],
  juniors: [] as string[],
};
const RACE = { sid: SID, startedUtc: "2026-11-14T23:12:00.000Z", endedUtc: "2026-11-14T23:16:00.000Z" };

describe("bug hunt 25 #37: the dash from the grid is never the best lap of a race video", () => {
  it("stars the real best lap for a driver credited with the start lap", () => {
    // The dash (2.1 s) first, as the laptop sends it, then three laps.
    const v = raceVideo(streamFrom(STREAM), RACE, false, { startMs: 0, lapsMs: [2100, 9000, 8500, 8800], startLaps: 1 })!;
    assert.deepEqual(v.laps, [720, 722.1, 731.1, 739.6], "the dash keeps its place in the list");
    assert.equal(v.best, 2, "8.5 s, not the 2.1 s dash");
  });

  it("is the same on public results, where the row comes from the race's own result", () => {
    const v = raceVideo(streamFrom(STREAM), RACE, true, { startMs: 0, lapsMs: [2100, 9000, 8500, 8800], startLaps: 1 })!;
    assert.equal(v.best, 2);
  });

  it("has no best at all when the dash is the only entry", () => {
    const v = raceVideo(streamFrom(STREAM), RACE, false, { startMs: 0, lapsMs: [2100], startLaps: 1 })!;
    assert.deepEqual(v.laps, [720]);
    assert.equal(v.best, undefined);
    assert.equal("best" in v, false);
  });

  it("leaves a plain row as it was, and takes a startLaps that is not a number above nothing as none", () => {
    assert.equal(raceVideo(streamFrom(STREAM), RACE, false, { startMs: 4000, lapsMs: [9000, 8500, 8800] })!.best, 1);
    assert.equal(raceVideo(streamFrom(STREAM), RACE, false, { startMs: 4000, lapsMs: [8000, 8500, 8800], startLaps: 0 })!.best, 0);
    assert.equal(raceVideo(streamFrom(STREAM), RACE, false, { startMs: 4000, lapsMs: [8000, 8500, 8800], startLaps: "1" })!.best, 0);
    assert.equal(raceVideo(streamFrom(STREAM), RACE, false, { startMs: 4000, lapsMs: [8000, 8500, 8800], startLaps: -2 })!.best, 0);
  });
});

const piece = (videoId: string, startedUtc: string, endedUtc: string | null = null) => ({ videoId, startedUtc, endedUtc, nudge: 0 });
const doc = (pieces: unknown[]) => ({ on: true, publicResults: true, leadIn: 10, pieces, hidden: [], juniors: [] });

describe("bug hunt 25 #41: a night whose first piece's start has moved is still one night", () => {
  const OBS = "2026-11-14T23:00:00.000Z";
  const YOUTUBE = "2026-11-14T23:00:07.000Z";
  const first = doc([piece("", OBS)]);
  const moved = doc([piece("AAAAAAAAAAA", YOUTUBE)]);

  it("names the old copy when the first piece's start moves, later or earlier", () => {
    assert.equal(streamNightReplaced(first, moved), `n${Date.parse(OBS)}`);
    // YouTube's start the earlier one: OBS's piece, no video yet, moves back to it.
    const obsLate = doc([piece("", YOUTUBE)]);
    const movedBack = doc([piece("AAAAAAAAAAA", OBS)]);
    assert.equal(streamNightReplaced(obsLate, movedBack), `n${Date.parse(YOUTUBE)}`);
    // The same video's start put right a second time.
    assert.equal(streamNightReplaced(moved, movedBack), `n${Date.parse(YOUTUBE)}`);
    assert.equal(streamNightReplaced(movedBack, moved), `n${Date.parse(OBS)}`);
  });

  // Lookback (29 Nov 2026): this was "names the old copy", which is what let
  // a laptop that lost the night delete the relay's only copy of its videos.
  it("names nothing when a piece with a video is replaced by a fresh one: the laptop lost tonight's pieces", () => {
    const RESTART = "2026-11-15T01:30:00.000Z";
    assert.equal(streamNightReplaced(moved, first), undefined, "a video replaced by none");
    assert.equal(streamNightReplaced(moved, doc([piece("", RESTART)])), undefined);
    assert.equal(streamNightReplaced(moved, doc([piece("BBBBBBBBBBB", RESTART)])), undefined, "or by another video");

    const night = doc([piece("", OBS, "2026-11-15T00:00:00.000Z"), piece("AAAAAAAAAAA", "2026-11-15T00:05:00.000Z")]);
    assert.equal(streamNightReplaced(night, doc([piece("", RESTART)])), undefined, "fewer pieces than the night had");
    const whole = doc([piece("AAAAAAAAAAA", YOUTUBE, "2026-11-15T00:00:00.000Z"), piece("AAAAAAAAAAA", "2026-11-15T00:05:00.000Z")]);
    assert.equal(streamNightReplaced(whole, doc([piece("AAAAAAAAAAA", RESTART)])), undefined, "the same video, but one piece where there were two");
  });

  it("names nothing when the night keeps its name", () => {
    assert.equal(streamNightReplaced(moved, moved), undefined);
    const second = doc([piece("AAAAAAAAAAA", YOUTUBE, "2026-11-15T00:00:00.000Z"), piece("", "2026-11-15T00:05:00.000Z")]);
    assert.equal(streamNightReplaced(moved, second), undefined, "a second piece, the first where it was");
    assert.equal(streamNightId(second), streamNightId(moved));
  });

  it("names nothing for a new night, or with no night on either side", () => {
    const nextWeek = doc([piece("BBBBBBBBBBB", "2026-11-21T23:00:00.000Z")]);
    assert.equal(streamNightReplaced(moved, nextWeek), undefined);
    const twentyHoursOn = doc([piece("BBBBBBBBBBB", new Date(Date.parse(YOUTUBE) + STREAM_OPEN_PIECE_MAX_MS).toISOString())]);
    assert.equal(streamNightReplaced(moved, twentyHoursOn), undefined, "the laptop lets a night go at 20 hours");
    assert.equal(streamNightReplaced(undefined, moved), undefined);
    assert.equal(streamNightReplaced(doc([]), moved), undefined);
    assert.equal(streamNightReplaced(moved, doc([])), undefined);
    assert.equal(streamNightReplaced("nonsense", null), undefined);
  });

  it("keeps the old copy when its first piece is still in the new document", () => {
    const both = doc([piece("", "2026-11-14T22:50:00.000Z", OBS), piece("AAAAAAAAAAA", OBS)]);
    assert.equal(streamNightReplaced(first, both), undefined);
  });

  describe("on the relay", () => {
    const API = "/api/v1/c/acme-rc";
    let seq = 1;
    const publish = (h: Harness, json: unknown) => call(h, "POST", `${API}/publish/stream?seq=${seq++}`, { token: ACME_TOKEN, json });
    const kept = async (store: MemoryStore) => (await store.listItems("acme-rc", "streamnights")).map((k) => k.id).sort();

    it("keeps one copy of the night after the start moves", async () => {
      const store = new MemoryStore();
      const h = await start(store);
      try {
        assert.equal((await publish(h, first)).status, 200);
        assert.deepEqual(await kept(store), [`n${Date.parse(OBS)}`]);
        assert.equal((await publish(h, moved)).status, 200);
        assert.deepEqual(await kept(store), [`n${Date.parse(YOUTUBE)}`], "the copy under the old start is gone");
        // The night carries on under the one name.
        assert.equal((await publish(h, doc([piece("AAAAAAAAAAA", YOUTUBE, "2026-11-15T00:00:00.000Z")]))).status, 200);
        assert.deepEqual(await kept(store), [`n${Date.parse(YOUTUBE)}`]);
      } finally {
        await h.close();
      }
    });

    it("keeps the night's real videos when the laptop comes back mid-night with nothing but a fresh piece", async () => {
      const store = new MemoryStore();
      const h = await start(store);
      try {
        const real = doc([piece("AAAAAAAAAAA", YOUTUBE, "2026-11-15T00:00:00.000Z"), piece("AAAAAAAAAAA", "2026-11-15T00:05:00.000Z")]);
        assert.equal((await publish(h, real)).status, 200);
        const RESTART = "2026-11-15T01:30:00.000Z";
        assert.equal((await publish(h, doc([piece("", RESTART)]))).status, 200);
        assert.deepEqual(await kept(store), [`n${Date.parse(YOUTUBE)}`, `n${Date.parse(RESTART)}`], "the earlier copy stays");
        const copy = (await store.getItem("acme-rc", "streamnights", `n${Date.parse(YOUTUBE)}`))?.body as { pieces: unknown[] };
        assert.equal(copy.pieces.length, 2, "with both of its pieces");
      } finally {
        await h.close();
      }
    });

    it("still keeps last week's night when a new one starts", async () => {
      const store = new MemoryStore();
      const h = await start(store);
      try {
        await publish(h, moved);
        await publish(h, doc([piece("BBBBBBBBBBB", "2026-11-21T23:00:00.000Z")]));
        assert.deepEqual(await kept(store), [`n${Date.parse(YOUTUBE)}`, `n${Date.parse("2026-11-21T23:00:00.000Z")}`]);
      } finally {
        await h.close();
      }
    });
  });
});
