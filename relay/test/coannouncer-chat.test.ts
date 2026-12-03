import assert from "node:assert/strict";
import { describe, it } from "node:test";

import { ASK_RULES, ASK_TOOLS, readPicks } from "../src/ask.js";

// WHY (3 Dec 2026, co-announcer plan phase 4, revised after its lookback):
// chat between races asks about the race coming up and the one just run.
// These pin the three lookups added for it, checked like the others, and
// the rule that lets a follow-up's earlier question say who "him" means.

const NAMES = ["Mia Torres", "Jake Lee", "Lily Chen"];

const use = (name: string, input: Record<string, unknown>) => ({ type: "tool_use", id: `t_${name}`, name, input });

describe("co-announcer phase 4: lookups between races", () => {
  it("offers the next race, the last result and a driver's night", () => {
    const names = ASK_TOOLS.map((t) => t.name);
    for (const name of ["next_race", "last_result", "driver_tonight"]) {
      assert.ok(names.includes(name), name);
    }

    // cant_answer stays last, the way out.
    assert.equal(names[names.length - 1], "cant_answer");
  });

  it("takes the next race and the last result with no arguments", () => {
    const picked = readPicks([use("next_race", {}), use("last_result", {})], NAMES);
    assert.deepEqual(picked, {
      kind: "picks",
      picks: [
        { tool: "next_race", args: {} },
        { tool: "last_result", args: {} },
      ],
    });
  });

  it("takes a driver's night only for a driver it was sent", () => {
    assert.deepEqual(readPicks([use("driver_tonight", { driver: "mia torres" })], NAMES), {
      kind: "picks",
      picks: [{ tool: "driver_tonight", args: { driver: "Mia Torres" } }],
    });
    assert.equal(readPicks([use("driver_tonight", { driver: "Sam Kent" })], NAMES).kind, "cant-answer");
    assert.equal(readPicks([use("next_race", { driver: "Mia Torres" })], NAMES).kind, "cant-answer");
  });

  it("says when to use the earlier question, and only for who or what a follow-up means", () => {
    assert.match(ASK_RULES, /Earlier question:/);
    assert.match(ASK_RULES, /between races/);
    assert.match(ASK_RULES, /next_race\(\)/);
  });
});
