import assert from "node:assert/strict";
import { mkdtemp, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { afterEach, describe, it } from "node:test";

import { BrainService, BrainUpstreamError, LISTENS_PER_CLUB_PER_DAY, type BrainConfig } from "../src/brain.js";
import { elevenLabsListenToken, LISTEN_MAX_SECONDS, LISTEN_MODEL, listenTokenUrl, readListenToken, type ListenTokenFn } from "../src/listen.js";
import { MemoryStore } from "../src/store.js";
import { ACME_TOKEN, start, tenants, type Harness } from "./helpers.js";

// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
// without seeking approval"; co-announcer plan phase 3 step 4): talkback
// streams straight to ElevenLabs on a single-use token the relay mints, so
// HeatCaller's key never leaves the relay. These pin that the token is only
// minted for a club whose plan includes the brain, that a session can't run
// on past its own limit, and that a failed mint is said plainly.

describe("talkback tokens", () => {
  it("asks ElevenLabs for a realtime token with the session's own time limit", () => {
    assert.equal(
      listenTokenUrl(),
      `https://api.elevenlabs.io/v1/single-use-token/realtime_scribe?max_session_duration_seconds=${LISTEN_MAX_SECONDS}`,
    );
    assert.ok(LISTEN_MAX_SECONDS <= 60);
  });

  it("takes only a token-shaped token from the answer", () => {
    assert.equal(readListenToken({ token: "sutkn_1234567890" }), "sutkn_1234567890");
    assert.equal(readListenToken({ token: "short" }), undefined);
    assert.equal(readListenToken({ token: "has space in it" }), undefined);
    assert.equal(readListenToken({ token: 7 }), undefined);
    assert.equal(readListenToken(null), undefined);
  });

  it("sends the key in the header and never in the address", async () => {
    const real = globalThis.fetch;
    let seen: { url: string; headers: Record<string, string> } | undefined;

    try {
      globalThis.fetch = (async (url: string, init: RequestInit) => {
        seen = { url, headers: init.headers as Record<string, string> };
        return new Response(JSON.stringify({ token: "sutkn_abcdefgh" }), { status: 200 });
      }) as typeof fetch;

      assert.equal(await elevenLabsListenToken("secret-key")(), "sutkn_abcdefgh");
      assert.equal(seen?.headers["xi-api-key"], "secret-key");
      assert.doesNotMatch(seen?.url ?? "", /secret-key/);

      globalThis.fetch = (async () => new Response("nope", { status: 401 })) as unknown as typeof fetch;
      await assert.rejects(elevenLabsListenToken("k")(), (e: unknown) => e instanceof BrainUpstreamError && !e.retryable);
    } finally {
      globalThis.fetch = real;
    }
  });
});

describe("the brain/listen route", () => {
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

  async function serve(listen: ListenTokenFn | undefined, brainOn = true): Promise<void> {
    dir = await mkdtemp(join(tmpdir(), "relay-listen-"));
    const brain = new BrainService({ config: BRAIN, dataDir: dir, write: async () => "x", listen });
    harness = await start(new MemoryStore(), tenants([{ brain: { enabled: brainOn, monthlyLines: 5 } }]), undefined, () => {}, undefined, { brain });
  }

  async function press(token = ACME_TOKEN): Promise<{ status: number; json: Record<string, unknown> }> {
    const response = await fetch(`${harness!.base}/api/v1/c/acme-rc/brain/listen`, {
      method: "POST",
      headers: { authorization: `Bearer ${token}` },
    });

    return { status: response.status, json: (await response.json()) as Record<string, unknown> };
  }

  it("gives a club on the plan a fresh token for each press, with the model to open", async () => {
    let n = 0;
    await serve(async () => `sutkn_press${++n}xx`);

    const first = await press();
    const second = await press();

    assert.equal(first.status, 200);
    assert.deepEqual(first.json, { ok: true, token: "sutkn_press1xx", model: LISTEN_MODEL, maxSeconds: LISTEN_MAX_SECONDS });
    assert.equal(second.json["token"], "sutkn_press2xx");
  });

  it("refuses a club whose plan doesn't include the brain, and a relay with no voice key, as asking does", async () => {
    await serve(async () => "sutkn_never_given", false);
    assert.equal((await press()).json["refusal"], "not-included");
    await harness!.close();
    harness = undefined;

    await serve(undefined);
    assert.equal((await press()).json["refusal"], "off");
  });

  it("refuses without the club's token", async () => {
    await serve(async () => "sutkn_never_given");
    assert.equal((await press("wrong")).status, 401);
  });

  it("stops minting for a club at the day's cap, and starts again the next day", async () => {
    let at = new Date("2026-12-02T20:00:00Z");
    const brain = new BrainService({
      config: BRAIN,
      dataDir: await mkdtemp(join(tmpdir(), "relay-listen-cap-")),
      write: async () => "x",
      listen: async () => "sutkn_abcdefgh",
      now: () => at,
    });
    const plan = { enabled: true, monthlyLines: 5 };

    for (let i = 0; i < LISTENS_PER_CLUB_PER_DAY; i++) {
      assert.equal((await brain.listen("acme-rc", plan)).ok, true);
    }

    const capped = await brain.listen("acme-rc", plan);
    assert.equal(capped.ok, false);
    assert.equal(capped.ok ? "" : capped.refusal, "allowance");
    assert.equal((await brain.listen("other-rc", plan)).ok, true);

    at = new Date("2026-12-03T20:00:00Z");
    assert.equal((await brain.listen("acme-rc", plan)).ok, true);
  });

  it("says a failed mint is a failure, not a token", async () => {
    await serve(async () => {
      throw new BrainUpstreamError("speech to text answered 500", true);
    });

    const { status, json } = await press();
    assert.equal(status, 429);
    assert.equal(json["refusal"], "busy");
    assert.equal("token" in json, false);
  });
});
