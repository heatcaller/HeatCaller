import assert from "node:assert/strict";
import { mkdtemp, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { afterEach, describe, it } from "node:test";

import {
  anthropicPicker,
  ASK_RULES,
  ASK_TOOLS,
  askPickRequest,
  readAskBody,
  readPicks,
  type AskPicked,
  type PickFn,
} from "../src/ask.js";
import { BrainService, type BrainConfig } from "../src/brain.js";
import { MemoryStore } from "../src/store.js";
import { ACME_TOKEN, start, tenants, type Harness } from "./helpers.js";

// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
// without seeking approval"; co-announcer plan phase 3 step 3): the
// announcer's question goes to the model only to pick lookups, which the
// app runs on its own timing. These pin that the relay sends the same
// cacheable tools and rules every time, checks every pick against the names
// it was sent, and never runs or logs anything else.

const NAMES = ["Mia Torres", "Jake Lee", "Lily Chen"];

const use = (name: string, input: Record<string, unknown>) => ({ type: "tool_use", id: `t_${name}`, name, input });

describe("asking, the first leg", () => {
  it("keeps the tools and rules the same for every question, with nothing about the race in them", () => {
    const a = askPickRequest("claude-haiku-5-5", "where's Zara", ["Zara Quillfeather"]);
    const b = askPickRequest("claude-haiku-5-5", "gap Jake to Lily", ["Somebody Else"]);

    assert.deepEqual(a["tools"], b["tools"]);
    assert.deepEqual(a["system"], b["system"]);
    assert.doesNotMatch(JSON.stringify(a["tools"]) + JSON.stringify(a["system"]), /Zara|Quillfeather/);
    assert.match(JSON.stringify(a["messages"]), /Zara Quillfeather/);
  });

  it("marks the fixed part for the cache on Claude 5, at low effort, with no forced tool", () => {
    const body = askPickRequest("claude-haiku-5-5", "where's Mia", NAMES);
    const system = body["system"] as { cache_control?: unknown }[];

    assert.deepEqual(system[0]?.cache_control, { type: "ephemeral" });
    assert.deepEqual(body["output_config"], { effort: "low" });
    assert.equal("tool_choice" in body, false);
    assert.equal("temperature" in body, false);
  });

  it("sends an older model no cache mark and no effort level", () => {
    const body = askPickRequest("claude-haiku-4-5-20251001", "where's Mia", NAMES);

    assert.equal(typeof body["system"], "string");
    assert.equal("output_config" in body, false);
  });

  it("is long enough to be cached on Haiku 5.5 (512 tokens, about 2,000 characters)", () => {
    assert.ok(JSON.stringify(ASK_TOOLS).length + ASK_RULES.length > 2_400);
  });

  it("reads checked picks, with names put back as they were sent", () => {
    const picked = readPicks([use("where_is", { driver: "mia torres" }), use("who_is_at", { place: 3 })], NAMES);

    assert.deepEqual(picked, {
      kind: "picks",
      picks: [
        { tool: "where_is", args: { driver: "Mia Torres" } },
        { tool: "who_is_at", args: { place: 3 } },
      ],
    });
  });

  for (const [why, content] of [
    ["no lookup at all", [{ type: "text", text: "Mia is second." }]],
    ["cant_answer", [use("cant_answer", {})]],
    ["a name that wasn't sent", [use("where_is", { driver: "Tom Hart" })]],
    ["a lookup that doesn't exist", [use("lap_record", { driver: "Mia Torres" })]],
    ["an argument the lookup doesn't take", [use("where_is", { driver: "Mia Torres", lap: 3 })]],
    ["a missing argument", [use("gap_between", { driver_a: "Mia Torres" })]],
    ["a place that isn't a whole number", [use("who_is_at", { place: 2.5 })]],
    ["a place as words", [use("who_is_at", { place: "third" })]],
  ] as const) {
    it(`answers "can't answer" for ${why}`, () => {
      assert.equal(readPicks(content, NAMES).kind, "cant-answer");
    });
  }

  it("runs three lookups at most", () => {
    const picked = readPicks(
      [use("race_state", {}), use("where_is", { driver: "Jake Lee" }), use("best_lap", { driver: "Lily Chen" }), use("where_is", { driver: "Mia Torres" })],
      NAMES,
    );

    assert.equal(picked.kind === "picks" ? picked.picks.length : 0, 3);
  });

  it("takes a declined question as can't answer, and counts cached tokens in", async () => {
    const real = globalThis.fetch;
    const answer = (body: unknown) =>
      (async () => new Response(JSON.stringify(body), { status: 200, headers: { "content-type": "application/json" } })) as typeof fetch;

    try {
      globalThis.fetch = answer({ stop_reason: "refusal", content: [] });
      assert.equal((await anthropicPicker("k", "claude-haiku-5-5")("q", NAMES)).kind, "cant-answer");

      globalThis.fetch = answer({
        stop_reason: "tool_use",
        content: [use("race_state", {})],
        usage: { input_tokens: 40, output_tokens: 20, cache_read_input_tokens: 700, cache_creation_input_tokens: 0 },
      });
      const picked = await anthropicPicker("k", "claude-haiku-5-5")("q", NAMES);
      assert.equal(picked.kind, "picks");
      assert.equal(picked.inputTokens, 740);
    } finally {
      globalThis.fetch = real;
    }
  });

  it("refuses an empty or overlong question and a question with no names", () => {
    assert.equal(typeof readAskBody({ question: "", names: NAMES }), "string");
    assert.equal(typeof readAskBody({ question: "x".repeat(301), names: NAMES }), "string");
    assert.equal(typeof readAskBody({ question: "where's Mia", names: [] }), "string");
    assert.deepEqual(readAskBody({ question: " where's Mia ", names: ["Mia", "Mia", " ", 7] }), { question: "where's Mia", names: ["Mia"] });
  });
});

describe("the brain/ask route", () => {
  const BRAIN: BrainConfig = { model: "claude-haiku-test", monthlyLines: 5, maxWords: 60, maxLongWords: 450 };
  let harness: Harness | undefined;
  let dir = "";

  afterEach(async () => {
    await harness?.close();
    harness = undefined;
    if (dir) {
      await rm(dir, { recursive: true, force: true });
    }
  });

  async function serve(pick: PickFn | undefined, brainOn = true): Promise<Harness> {
    dir = await mkdtemp(join(tmpdir(), "relay-ask-"));
    const brain = new BrainService({ config: BRAIN, dataDir: dir, write: async () => "x", pick });
    harness = await start(
      new MemoryStore(),
      tenants([{ brain: { enabled: brainOn, monthlyLines: 5 } }]),
      undefined,
      () => {},
      undefined,
      { brain },
    );
    return harness;
  }

  async function ask(body: unknown): Promise<{ status: number; json: Record<string, unknown> }> {
    const response = await fetch(`${harness!.base}/api/v1/c/acme-rc/brain/ask`, {
      method: "POST",
      headers: { authorization: `Bearer ${ACME_TOKEN}`, "content-type": "application/json" },
      body: JSON.stringify(body),
    });

    return { status: response.status, json: (await response.json()) as Record<string, unknown> };
  }

  it("answers the checked picks, and spends nothing off the month", async () => {
    const seen: string[] = [];
    await serve(async (question, names): Promise<AskPicked> => {
      seen.push(question, ...names);
      return { kind: "picks", picks: [{ tool: "where_is", args: { driver: "Mia Torres" } }] };
    });

    const { status, json } = await ask({ question: "where's Mia", names: NAMES });

    assert.equal(status, 200);
    assert.deepEqual(json["picks"], [{ tool: "where_is", args: { driver: "Mia Torres" } }]);
    assert.deepEqual(seen, ["where's Mia", ...NAMES]);
  });

  it("says can't answer plainly", async () => {
    await serve(async () => ({ kind: "cant-answer" }));

    const { status, json } = await ask({ question: "what's the lap record", names: NAMES });

    assert.equal(status, 200);
    assert.equal(json["cantAnswer"], true);
  });

  it("refuses a club whose plan doesn't include the brain, and a relay with no picker, as the line route does", async () => {
    await serve(async () => ({ kind: "cant-answer" }), false);
    assert.equal((await ask({ question: "where's Mia", names: NAMES })).json["refusal"], "not-included");
    await harness!.close();

    harness = undefined;
    await serve(undefined);
    assert.equal((await ask({ question: "where's Mia", names: NAMES })).json["refusal"], "off");
  });

  it("refuses a question it can't read", async () => {
    await serve(async () => ({ kind: "cant-answer" }));
    assert.equal((await ask({ question: "", names: NAMES })).status, 400);
  });
});
