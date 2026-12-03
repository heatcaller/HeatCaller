import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath } from "node:url";

/**
 * WHY (2 Dec 2026, Asher, setting up the 2.0 relay): mint-club.cmd made the
 * club, printed its token, then stopped at "Sending the new config to Fly..."
 * with "'fly-set-config.cmd' is not recognized". fly-set-config.cmd had been
 * saved with Unix line endings, and Windows' command prompt cannot reliably
 * run a script like that, so the live relay never got the new club - for the
 * beta relay as much as any other. Six more scripts were the same. The repo's
 * .gitattributes stores files as they are ("* -text") and says the .cmd files
 * must stay CRLF, but nothing held them to it until this.
 *
 * Compiled to relay/dist/test, so the repo root is three folders up.
 */
const repoRoot = fileURLToPath(new URL("../../../", import.meta.url));

function cmdFilesIn(folder: string): string[] {
  return readdirSync(join(repoRoot, folder))
    .filter((name) => /\.(cmd|bat)$/i.test(name))
    .map((name) => join(folder, name));
}

/**
 * WHY (2 Dec 2026, the real cause of the mint-club.cmd failure above):
 * mint-club.cmd ran `call fly-set-config.cmd` by bare name. Where the
 * command prompt has NoDefaultCurrentDirectoryInExePath=1 - as this PC's
 * terminals do - it does not look in the current folder for a bare name, so
 * the call failed "is not recognized" though the file sat beside it. A script
 * that runs another names it from its own folder: "%~dp0other.cmd".
 */
describe("Windows scripts call each other by full path", () => {
  const scripts = [...cmdFilesIn("."), ...cmdFilesIn("relay")];

  for (const script of scripts) {
    it(`${script} never calls a script by bare name`, () => {
      const bare = readFileSync(join(repoRoot, script), "latin1")
        .split(/\r?\n/)
        .filter((line) => !/^\s*(rem\b|::|echo\b)/i.test(line))
        .filter((line) => /^\s*call\s+"?[\w.-]+\.(cmd|bat)\b/i.test(line) || /^\s*[\w.-]+\.(cmd|bat)\b/i.test(line));

      assert.deepEqual(bare, [], `${script} calls a script by bare name: ${bare.join(" | ")}`);
    });
  }
});

describe("Windows scripts keep Windows line endings", () => {
  const scripts = [...cmdFilesIn("."), ...cmdFilesIn("relay")];

  it("finds the scripts it is meant to check", () => {
    assert.ok(scripts.some((s) => s.endsWith("fly-set-config.cmd")), "fly-set-config.cmd was not found");
    assert.ok(scripts.some((s) => s.endsWith("check.cmd")), "check.cmd was not found");
  });

  for (const script of scripts) {
    it(`${script} ends every line with CRLF`, () => {
      const text = readFileSync(join(repoRoot, script), "latin1");
      const bareLineFeeds = text.split("\n").length - text.split("\r\n").length;
      assert.equal(bareLineFeeds, 0, `${script} has ${bareLineFeeds} line(s) ending in a bare LF`);
    });
  }
});
