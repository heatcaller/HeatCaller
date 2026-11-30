import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { DEFAULT_CONTEXT, livePage } from "../src/pages.js";
import { FakePage, pageParts, type FakeNode } from "./driverexp-rp1-fakepage.js";

/**
 * RACE VIDEO, V4 (14 Nov 2026, plans/race-video-access-plan.md; Asher:
 * "Dock it"): Watch live docks YouTube's player at the top of Live, with
 * the board scrolling under it.
 */

async function live(answers: { live: string | null }, search = "", listening = false): Promise<FakePage> {
  const { html, script } = pageParts(listening ? livePage("acme-rc", "Acme RC", { ...DEFAULT_CONTEXT, look: { ...DEFAULT_CONTEXT.look, listening: true } }) : livePage("acme-rc", "Acme RC"));
  const page = new FakePage(html, async (url) => {
    if (url.endsWith("/video/live")) return { status: 200, body: { ok: true, live: answers.live } };
    return { status: 404 };
  }, { search });
  page.run(script);
  await page.settle();
  return page;
}

function buttonIn(root: FakeNode, words: RegExp): FakeNode {
  const b = root.find((n) => n.tagName === "BUTTON" && words.test(n.textContent + " " + (n.getAttribute("aria-label") ?? "")))[0];
  assert.ok(b, `a button ${words}`);
  return b;
}

describe("the docked live player (V4)", () => {
  it("puts the dock above the flag bar and the board, and nothing in it until asked", async () => {
    const html = livePage("acme-rc", "Acme RC");
    assert.ok(html.indexOf('id="hcdock"') < html.indexOf('id="bar"'));
    assert.ok(html.indexOf('id="bar"') < html.indexOf('id="board"'));
    const page = await live({ live: null });
    assert.equal(page.get("hcwatch").hidden, true, "no Watch live while nothing streams");
    assert.equal(page.get("hcdock").children.length, 0, "an empty dock");
    assert.match(html, /<div id="hcdock" class="hcdock" hidden><\/div>/);
  });

  it("offers Watch live while the stream is on, and docks the player, playing, on a tap", async () => {
    const page = await live({ live: "AAAAAAAAAAA" });
    assert.equal(page.get("hcwatch").hidden, false);
    buttonIn(page.get("hcwatch"), /Watch live/).click();

    const dock = page.get("hcdock");
    assert.equal(dock.hidden, false);
    const frame = dock.find((n) => n.tagName === "IFRAME")[0]! as unknown as { src: string };
    assert.match(frame.src, /^https:\/\/www\.youtube-nocookie\.com\/embed\/AAAAAAAAAAA\?autoplay=1&playsinline=1/);
    assert.match(dock.textContent, /The video runs about 20 s behind the timing\./);
    assert.equal(page.get("hcwatch").hidden, true, "the button goes while it's docked");
    // 29-30 Nov 2026, Asher: no YouTube controls, it plays on the tap, and no Sound switch ("I want the listen and audio buttons we just created removed").
    assert.match(frame.src, /controls=0/);
    assert.match(frame.src, /enablejsapi=1/);
    assert.equal((frame as unknown as { getAttribute(n: string): string | null }).getAttribute("referrerpolicy"), "strict-origin-when-cross-origin");
    for (const pick of ["Video", "Listen", "Off"]) assert.equal(dock.find((n) => n.tagName === "BUTTON" && n.textContent === pick).length, 0, "no " + pick + " button");
    assert.equal(dock.find((n) => n.tagName === "BUTTON" && /Tap for sound/.test(n.textContent)).length, 1, "a Tap for sound button, for a phone that won't start it with sound");
    assert.doesNotMatch(frame.src, /mute=1/, "a tap plays it with its sound");
  });

  it("shrinks to a corner and closes", async () => {
    const page = await live({ live: "AAAAAAAAAAA" });
    buttonIn(page.get("hcwatch"), /Watch live/).click();
    buttonIn(page.get("hcdock"), /Make the player smaller/).click();
    assert.equal(page.get("hcdock").className, "hcdock small");
    buttonIn(page.get("hcdock"), /Close the player/).click();
    assert.equal(page.get("hcdock").hidden, true);
    assert.equal(page.get("hcwatch").hidden, false, "Watch live is back");
  });

  it("says the stream has stopped when it does, and never holds the board back", async () => {
    const answers = { live: "AAAAAAAAAAA" as string | null };
    const page = await live(answers);
    buttonIn(page.get("hcwatch"), /Watch live/).click();
    answers.live = null;
    await page.advance(60000);
    await page.settle();
    assert.match(page.get("hcdock").textContent, /The stream has stopped\./);
    assert.equal(page.get("hcdock").find((n) => n.tagName === "IFRAME").length, 0);
    assert.doesNotMatch(livePage("acme-rc", "Acme RC"), /hcdock[^]*setTimeout\([^)]*board/);
  });

  it("docks by itself playing, muted, when Home's Watch sent them (30 Nov 2026: no YouTube play button to press)", async () => {
    const page = await live({ live: "AAAAAAAAAAA" }, "?watch=1");
    const frame = page.get("hcdock").find((n) => n.tagName === "IFRAME")[0]! as unknown as { src: string };
    assert.match(frame.src, /autoplay=1&mute=1/);
  });

  it("turns Listen off while watching, and says so", async () => {
    const { html, script } = pageParts(livePage("acme-rc", "Acme RC"));
    const page = new FakePage(html, async (url) => (url.endsWith("/video/live") ? { status: 200, body: { ok: true, live: "AAAAAAAAAAA" } } : { status: 404 }), {});
    page.run(script);
    await page.settle();
    let stopped = 0;
    page.eval("window.hcListening = () => true; window.hcStopListen = () => { window.__stopped = (window.__stopped || 0) + 1; };");
    buttonIn(page.get("hcwatch"), /Watch live/).click();
    stopped = Number(page.eval("window.__stopped || 0"));
    // One tap, one sound (30 Nov 2026, Asher): Watch live stops Listen at once.
    assert.equal(stopped, 1, "Listen stops on the tap");
    assert.match(page.get("hcdock").textContent, /Listen is off while you watch\./);
  });
  it("closes the video when Listen live is tapped (30 Nov 2026, Asher: \"tapping one or the other should auto stop the other\")", async () => {
    const page = await live({ live: "AAAAAAAAAAA" }, "", true);
    buttonIn(page.get("hcwatch"), /Watch live/).click();
    assert.equal(page.get("hcdock").hidden, false, "watching");
    // The stand-in page has no sound to start: the close comes first in the tap, before any of that.
    try { page.get("listenbtn").click(); } catch (e) { assert.match(String(e), /Audio/, "only the missing sound stopped the tap"); }
    assert.equal(page.get("hcdock").hidden, true, "the video closed");
    assert.equal(page.get("hcdock").find((n) => n.tagName === "IFRAME").length, 0, "no player left playing");
    assert.equal(page.get("hcwatch").hidden, false, "Watch live is there to tap again");
  });

  it("has no Sound switch to pick from, and nothing puts Listen back on its own", () => {
    const html = livePage("acme-rc", "Acme RC");
    assert.doesNotMatch(html, /hcStartListen|listenBefore|Sound from Listen/);
  });
});

