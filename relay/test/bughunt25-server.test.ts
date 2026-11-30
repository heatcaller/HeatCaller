import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { MemoryStore, StoreReadError } from "../src/store.js";
import type { StoredDocument } from "../src/types.js";
import { BROOK_TOKEN, call, start, tenants, type Harness } from "./helpers.js";

/**
 * BUG HUNT 25 (29 Nov 2026): the relay server.
 *  - #36: every ten minutes the laptop resends its unchanged privacy
 *    document, and each send re-read the club's whole results archive
 *    inside that club's publish lock.
 */

const wait = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));

/** A memory store that counts each read of a club's whole results archive, and can fail one item's read. */
class CountingStore extends MemoryStore {
  sweeps = 0;
  failItem: { channel: string; id: string } | undefined;

  override async listItems(club: string, channel: string): Promise<readonly { id: string; doc: StoredDocument }[]> {
    if (channel === "results") this.sweeps++;
    return super.listItems(club, channel);
  }

  override async getItem(club: string, channel: string, id: string): Promise<StoredDocument | undefined> {
    const fail = this.failItem;

    if (fail !== undefined && fail.channel === channel && fail.id === id) {
      throw new StoreReadError(`${club}/${channel}/${id}.json`, false, new Error("could not read"));
    }

    return super.getItem(club, channel, id);
  }
}

describe("bug hunt 25 #36: the unchanged privacy rules, sent again, do not re-read the whole archive", () => {
  const OLD = "11111111111111111111111111111111";
  const RECENT = "22222222222222222222222222222222";
  const CLUB = "brookside";
  const PUB = "/api/v1/c/brookside/publish";
  const RULES = { juniors: [], keepYears: 2, fromYear: 2025 };
  let seq = 1;
  const publish = (h: Harness, path: string, json: unknown) =>
    call(h, "POST", `${PUB}/${path}?seq=${seq++}`, { token: BROOK_TOKEN, json });

  async function withOldYear(store: CountingStore, now?: () => Date): Promise<Harness> {
    const h = await start(store, tenants(), now);
    await publish(h, `results/${OLD}`, { label: "Heat 1", startedUtc: "2023-06-01T19:00:00Z", results: [] });
    await publish(h, `results/${RECENT}`, { label: "Heat 1", startedUtc: "2026-06-01T19:00:00Z", results: [] });
    await publish(h, "resultsindex/2023", { year: "2023", sessions: [{ id: OLD }] });
    await publish(h, "resultsindex/2026", { year: "2026", sessions: [{ id: RECENT }] });
    return h;
  }

  it("sweeps once for the rules, and not again when the laptop resends them unchanged", async () => {
    const store = new CountingStore();
    const h = await withOldYear(store);
    try {
      store.sweeps = 0;
      assert.equal((await publish(h, "privacy", RULES)).status, 200);
      await wait(60);
      const first = store.sweeps;
      assert.ok(first >= 1, "the first send sweeps");
      assert.equal(await store.getItem(CLUB, "results", OLD), undefined, "and takes the old result down");
      assert.ok(await store.getItem(CLUB, "results", RECENT));

      // The ten-minute resend, three times over.
      for (let i = 0; i < 3; i++) {
        assert.equal((await publish(h, "privacy", RULES)).status, 200);
        await wait(40);
      }

      assert.equal(store.sweeps, first, "the same rules again read nothing");
    } finally {
      await h.close();
    }
  });

  it("sweeps again when the club changes the year it keeps from", async () => {
    const store = new CountingStore();
    const h = await withOldYear(store);
    try {
      await publish(h, "privacy", RULES);
      await wait(60);
      const first = store.sweeps;
      await publish(h, "privacy", { juniors: [], keepYears: 1, fromYear: 2027 });
      await wait(60);

      assert.ok(store.sweeps > first, "new rules sweep");
      assert.equal(await store.getItem(CLUB, "results", RECENT), undefined, "2026 is now older than the club keeps");
    } finally {
      await h.close();
    }
  });

  it("still tries again on the resend when a year's index would not read", async () => {
    const store = new CountingStore();
    const h = await withOldYear(store);
    try {
      store.failItem = { channel: "resultsindex", id: "2023" };
      await publish(h, "privacy", RULES);
      await wait(60);
      store.failItem = undefined;
      const first = store.sweeps;
      assert.ok(await store.getItem(CLUB, "resultsindex", "2023"), "left for the next try");

      await publish(h, "privacy", RULES);
      await wait(60);

      assert.ok(store.sweeps > first, "the resend is the next try");
      assert.equal(await store.getItem(CLUB, "resultsindex", "2023"), undefined, "and this time the index goes");

      // Now it is clean, the next resend reads nothing.
      const second = store.sweeps;
      await publish(h, "privacy", RULES);
      await wait(60);
      assert.equal(store.sweeps, second);
    } finally {
      await h.close();
    }
  });

  it("sweeps the same rules again a day on", async () => {
    const store = new CountingStore();
    let now = Date.parse("2026-09-20T12:00:00.000Z");
    const h = await withOldYear(store, () => new Date(now));
    try {
      await publish(h, "privacy", RULES);
      await wait(60);
      const first = store.sweeps;

      now += 23 * 60 * 60 * 1000;
      await publish(h, "privacy", RULES);
      await wait(60);
      assert.equal(store.sweeps, first, "not yet");

      now += 2 * 60 * 60 * 1000;
      await publish(h, "privacy", RULES);
      await wait(60);
      assert.ok(store.sweeps > first, "a day on, once more");
    } finally {
      await h.close();
    }
  });
});
