import assert from "node:assert/strict";
import { mkdtemp, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { afterEach, describe, it } from "node:test";

import type { AskPicked } from "../src/ask.js";
import { ASKS_PER_CLUB_PER_DAY, BrainService, BrainUpstreamError, CAP_WINDOW_MS, LISTENS_PER_CLUB_PER_DAY, type BrainConfig } from "../src/brain.js";

// WHY (3 Dec 2026, review of phase 3): the ask leg shared the two in-flight
// slots with lines being written, ran with the month spent, had no cap, and
// talkback's cap was counted per UTC day (resetting mid race night for a US
// club) and counted failed mints. These pin each fix.

describe("asking and talkback caps, after the phase 3 review", () => {
  const BRAIN: BrainConfig = { model: "claude-haiku-test", monthlyLines: 2, maxWords: 60, maxLongWords: 450 };
  const PLAN = { enabled: true, monthlyLines: 2 };
  const PICKED: AskPicked = { kind: "cant-answer" };
  let dir = "";

  afterEach(async () => {
    if (dir) {
      await rm(dir, { recursive: true, force: true });
    }
  });

  async function service(options: {
    write?: () => Promise<string>;
    pick?: () => Promise<AskPicked>;
    listen?: () => Promise<string>;
    now?: () => Date;
  }): Promise<BrainService> {
    dir = await mkdtemp(join(tmpdir(), "relay-coreview-"));
    return new BrainService({
      config: BRAIN,
      dataDir: dir,
      write: options.write ?? (async () => "A line."),
      pick: options.pick ?? (async () => PICKED),
      listen: options.listen,
      now: options.now,
    });
  }

  it("answers a question while two lines are being written for the club", async () => {
    let finish: () => void = () => {};
    const held = new Promise<void>((resolve) => {
      finish = resolve;
    });
    const brain = await service({
      write: async () => {
        await held;
        return "A line.";
      },
    });

    const writing = [
      brain.write("acme-rc", PLAN, "sys", "facts", 40, 0.7),
      brain.write("acme-rc", PLAN, "sys", "facts", 40, 0.7),
    ];

    const asked = await brain.ask("acme-rc", PLAN, "has Tom ever beaten Sam", ["Tom", "Sam"]);
    assert.equal(asked.ok, true);

    finish();
    await Promise.all(writing);
  });

  it("refuses a question once the month's lines are used up, without calling the model", async () => {
    let picks = 0;
    const brain = await service({
      pick: async () => {
        picks++;
        return PICKED;
      },
    });

    for (let i = 0; i < BRAIN.monthlyLines; i++) {
      assert.equal((await brain.write("acme-rc", PLAN, "sys", "facts", 40, 0.7)).ok, true);
    }

    const asked = await brain.ask("acme-rc", PLAN, "where's Mia", ["Mia"]);
    assert.equal(asked.ok, false);
    assert.equal(asked.ok ? "" : asked.refusal, "allowance");
    assert.equal(picks, 0);
  });

  it("caps a club's questions over the last 20 hours", async () => {
    let at = new Date("2026-12-03T01:00:00Z");
    const brain = await service({ now: () => at });

    for (let i = 0; i < ASKS_PER_CLUB_PER_DAY; i++) {
      assert.equal((await brain.ask("acme-rc", PLAN, "q", ["Mia"])).ok, true);
    }

    const capped = await brain.ask("acme-rc", PLAN, "q", ["Mia"]);
    assert.equal(capped.ok ? "" : capped.refusal, "day-cap");

    at = new Date(at.getTime() + CAP_WINDOW_MS + 1000);
    assert.equal((await brain.ask("acme-rc", PLAN, "q", ["Mia"])).ok, true);
  });

  it("doesn't reset talkback's cap at UTC midnight in the middle of a race night", async () => {
    let at = new Date("2026-12-03T23:30:00Z");
    const brain = await service({ listen: async () => "sutkn_abcdefgh", now: () => at });

    for (let i = 0; i < LISTENS_PER_CLUB_PER_DAY; i++) {
      assert.equal((await brain.listen("acme-rc", PLAN)).ok, true);
    }

    at = new Date("2026-12-04T00:30:00Z");
    const after = await brain.listen("acme-rc", PLAN);
    assert.equal(after.ok ? "" : after.refusal, "day-cap");
  });

  it("doesn't count a failed talkback token against the cap", async () => {
    let fail = true;
    const brain = await service({
      listen: async () => {
        if (fail) {
          throw new BrainUpstreamError("down", true);
        }

        return "sutkn_abcdefgh";
      },
    });

    for (let i = 0; i < LISTENS_PER_CLUB_PER_DAY; i++) {
      assert.equal((await brain.listen("acme-rc", PLAN)).ok, false);
    }

    fail = false;
    assert.equal((await brain.listen("acme-rc", PLAN)).ok, true);
  });
});
