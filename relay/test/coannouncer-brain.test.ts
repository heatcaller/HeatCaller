import { describe, it } from "node:test";
import assert from "node:assert/strict";

import {
  anthropicRequest,
  anthropicWriter,
  BRAIN_DEFAULT_MODEL,
  BRAIN_THINKING_ROOM,
  BrainUpstreamError,
  isClaude5,
} from "../src/brain.js";

// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
// without seeking approval"; co-announcer plan phase 3 step 1): the brain
// moved to Claude Haiku 5.5, which answers 400 to a temperature and can
// decline a request with a 200, while a relay config written before today
// still names Haiku 4.5, which answers 400 to an effort level. These pin
// what the relay sends each and how it reads the answer.

const answering = (body: unknown, seen?: { body?: Record<string, unknown> }): typeof fetch =>
  (async (_url: unknown, init?: { body?: unknown }) => {
    if (seen && typeof init?.body === "string") {
      seen.body = JSON.parse(init.body) as Record<string, unknown>;
    }

    return new Response(JSON.stringify(body), { status: 200, headers: { "content-type": "application/json" } });
  }) as typeof fetch;

const withFetch = async <T>(fake: typeof fetch, run: () => Promise<T>): Promise<T> => {
  const real = globalThis.fetch;
  globalThis.fetch = fake;

  try {
    return await run();
  } finally {
    globalThis.fetch = real;
  }
};

describe("the brain on Haiku 5.5", () => {
  it("is pinned to Claude Haiku 5.5", () => {
    assert.equal(BRAIN_DEFAULT_MODEL, "claude-haiku-5-5");
    assert.equal(isClaude5(BRAIN_DEFAULT_MODEL), true);
  });

  it("tells the Claude 5 models from the older ones", () => {
    for (const model of ["claude-haiku-5-5", "claude-sonnet-5-5", "claude-opus-5", "claude-fable-5-2", "anthropic.claude-haiku-5-5"]) {
      assert.equal(isClaude5(model), true, model);
    }

    for (const model of ["claude-haiku-4-5-20251001", "claude-haiku-4-5", "claude-3-5-haiku-latest", "claude-sonnet-4-5", "m", ""]) {
      assert.equal(isClaude5(model), false, model);
    }
  });

  it("sends Haiku 5.5 no temperature and no thinking, with the line's own token cap", () => {
    const body = anthropicRequest("claude-haiku-5-5", "The announcer's rules.", "The facts.", 200, 0.7);

    assert.equal("temperature" in body, false);
    assert.equal("top_p" in body, false);
    assert.equal("top_k" in body, false);
    // WHY (3 Dec 2026, timing on Haiku 5.5): thinking made the long pieces 2.4-3.8 s; off, about 1 s.
    assert.deepEqual(body.thinking, { type: "disabled" });
    assert.equal("output_config" in body, false);
    assert.equal(body.max_tokens, 200);
    assert.notEqual(body.max_tokens, 200 + BRAIN_THINKING_ROOM);
    assert.equal(body.system, "The announcer's rules.");
    assert.deepEqual(body.messages, [{ role: "user", content: "The facts." }]);
  });

  it("sends a config's older model just what it was sent before, with no effort level", () => {
    const body = anthropicRequest("claude-haiku-4-5-20251001", "s", "u", 200, 0.7);

    assert.deepEqual(body, {
      model: "claude-haiku-4-5-20251001",
      max_tokens: 200,
      temperature: 0.7,
      system: "s",
      messages: [{ role: "user", content: "u" }],
    });
  });

  it("asks for no caching: the system prompt changes from line to line", () => {
    assert.equal(JSON.stringify(anthropicRequest("claude-haiku-5-5", "s", "u", 50, 0)).includes("cache_control"), false);
  });

  it("ends on the user's turn, with no prefill", () => {
    const messages = anthropicRequest("claude-haiku-5-5", "s", "u", 50, 0).messages as { role: string }[];

    assert.equal(messages.length, 1);
    assert.equal(messages.at(-1)?.role, "user");
  });

  it("sends that request, never the temperature it is handed", async () => {
    const seen: { body?: Record<string, unknown> } = {};

    await withFetch(answering({ content: [{ type: "text", text: "Hello." }] }, seen), () =>
      anthropicWriter("key", "claude-haiku-5-5")("s", "u", 50, 0.9),
    );

    assert.equal(seen.body?.model, "claude-haiku-5-5");
    assert.equal("temperature" in (seen.body ?? {}), false);
    assert.deepEqual(seen.body?.thinking, { type: "disabled" });
  });

  it("reads the line past any thinking block at the front", async () => {
    const line = await withFetch(
      answering({ content: [{ type: "thinking", thinking: "", signature: "x" }, { type: "text", text: "Mia leads by a second." }] }),
      () => anthropicWriter("key", "claude-haiku-5-5")("s", "u", 50, 0),
    );

    assert.deepEqual(line, { text: "Mia leads by a second." });
  });

  it("counts cached input as input in the usage log", async () => {
    const line = await withFetch(
      answering({
        content: [{ type: "text", text: "Hi." }],
        usage: { input_tokens: 40, cache_creation_input_tokens: 600, cache_read_input_tokens: 0, output_tokens: 9 },
      }),
      () => anthropicWriter("key", "claude-haiku-5-5")("s", "u", 50, 0),
    );

    assert.deepEqual(line, { text: "Hi.", inputTokens: 640, outputTokens: 9 });
  });

  it("takes a declined request as a failure not worth retrying", async () => {
    await assert.rejects(
      withFetch(answering({ stop_reason: "refusal", content: [] }), () => anthropicWriter("key", "claude-haiku-5-5")("s", "u", 50, 0)),
      (error: unknown) => error instanceof BrainUpstreamError && !error.retryable && /declined/.test(error.message),
    );
  });

  it("takes thinking with no line (the cap spent) as an answer with no text", async () => {
    await assert.rejects(
      withFetch(answering({ stop_reason: "max_tokens", content: [{ type: "thinking", thinking: "", signature: "x" }] }), () =>
        anthropicWriter("key", "claude-haiku-5-5")("s", "u", 50, 0),
      ),
      (error: unknown) => error instanceof BrainUpstreamError && /no text/.test(error.message),
    );
  });
});
