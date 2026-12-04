import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { mkdir, mkdtemp, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import { afterEach, beforeEach, describe, it } from "node:test";
import { hashToken } from "../src/tenancy.js";
import { USAGE_LOG_DIR } from "../src/usagelog.js";
import { ACME_TOKEN } from "./helpers.js";

// WHY (24 Nov 2026): through fly ssh console the relay's standard output is
// a pipe. Once the pipe's buffer (about 64 KB) was full, Node kept the rest
// of admin-snapshot's answer in memory, and process.exit threw it away, so
// the relay admin app got the first 64 KB of a snapshot that is megabytes
// with the usage log in it, and could not read it. index.ts now waits for
// standard output to drain before it exits.
//
// Run as its own process, as the app runs it: index.ts starts a relay when
// it is imported with no command. The reader here waits before it reads,
// as a slow ssh link does, so the pipe fills before the command finishes.

describe("relay admin: a large admin-snapshot through a pipe", () => {
  const index = fileURLToPath(new URL("../src/index.js", import.meta.url));
  let folder = "";

  beforeEach(async () => {
    folder = await mkdtemp(join(tmpdir(), "relay-snapshot-pipe-"));
  });

  afterEach(async () => {
    await rm(folder, { recursive: true, force: true });
  });

  async function writeUsageLog(events: number): Promise<void> {
    const lines: string[] = [];

    for (let i = 0; i < events; i += 1) {
      const at = new Date(Date.UTC(2026, 10, 1) + i * 1000).toISOString();
      lines.push(JSON.stringify({ id: `e${i}`, at, club: "acme-rc", meter: "voice", kind: "line", units: 42, outcome: "ok", ms: 310, voice: "clubhouse", model: "eleven_flash_v2_5", cached: false }));
    }

    await mkdir(join(folder, USAGE_LOG_DIR), { recursive: true });
    await writeFile(join(folder, USAGE_LOG_DIR, "2026-11.jsonl"), lines.join("\n") + "\n", "utf8");
  }

  function snapshot(): Promise<{ code: number | null; stdout: string; stderr: string }> {
    return new Promise((resolve, reject) => {
      // SystemRoot too: some of what node does at start needs it on Windows.
      const env = {
        PATH: process.env["PATH"],
        SystemRoot: process.env["SystemRoot"],
        RELAY_DATA: folder,
        RELAY_CONFIG_JSON: JSON.stringify({
          voice: { monthlyChars: 100, voices: [{ id: "clubhouse", voiceId: "el-voice-clubhouse" }] },
          clubs: [{ club: "acme-rc", name: "Acme RC", tokenSha256: hashToken(ACME_TOKEN), voice: { enabled: true, monthlyChars: 100 } }],
        }),
      };

      const child = spawn(process.execPath, [index, "admin-snapshot", "--json", "--usage-since", "all"], { env });
      const out: Buffer[] = [];
      const err: Buffer[] = [];

      child.stdout.pause();
      setTimeout(() => child.stdout.resume(), 500);
      child.stdout.on("data", (chunk: Buffer) => out.push(chunk));
      child.stderr.on("data", (chunk: Buffer) => err.push(chunk));
      child.on("error", reject);
      child.on("close", (code) => resolve({ code, stdout: Buffer.concat(out).toString("utf8"), stderr: Buffer.concat(err).toString("utf8") }));
    });
  }

  it("sends the whole answer, well past 64 KB, before the relay exits", async () => {
    await writeUsageLog(5000);

    const { code, stdout, stderr } = await snapshot();

    assert.equal(code, 0, stderr);
    assert.ok(stdout.length > 512 * 1024, `expected a snapshot over 512 KB, got ${stdout.length} bytes`);

    const answer = JSON.parse(stdout) as { usageLog: { events: { id: string }[] } };
    assert.equal(answer.usageLog.events.length, 5000);
    assert.equal(answer.usageLog.events.at(-1)?.id, "e4999");
  });
});
