import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { DEFAULT_CONTEXT, livePage } from "../src/pages.js";
import { FakePage, pageParts, type FakeNode } from "./driverexp-rp1-fakepage.js";
import { FakeAudioWorld } from "./listen-fake-audio.js";
import { pageScriptOf } from "./pagescript.js";

/**
 * STREAM FOLLOW-UPS (30 Nov 2026, asked by Asher after bug hunt 26), the
 * phones' Live page: a tap on Listen live closed the live video, but nothing
 * remembered that, so the page's own 20-second look opened the video again
 * by itself, muted, with a note that Listen was still on. Tapping Listen
 * means "I'm done with the video": it is now kept closed for the night as
 * the driver's own Close is, until Watch live is tapped.
 *
 * The harness is test/bughunt26-pages.test.ts's (its live and
 * liveWithListen), copied here because a test file cannot be imported
 * without running its tests again.
 */

const RACE = { id: "BBBBBBBBBBB", t: 0, end: 300 };

function buttonIn(root: FakeNode, words: RegExp): FakeNode {
  const b = root.find((n) => n.tagName === "BUTTON" && words.test(n.textContent + " " + (n.getAttribute("aria-label") ?? "")))[0];
  assert.ok(b, `a button ${words}`);
  return b;
}

interface Answers { live: string | null }

/** The Live page on a stand-in phone; framed: as a tab under the home-screen app's bar, whose page writes down what it is asked. */
async function live(answers: Answers, framed = false, listening = false, search = ""): Promise<FakePage> {
  const { html, script } = pageParts(listening
    ? livePage("acme-rc", "Acme RC", { ...DEFAULT_CONTEXT, look: { ...DEFAULT_CONTEXT.look, listening: true } })
    : livePage("acme-rc", "Acme RC"));
  const page = new FakePage(html, async (url) => (url.endsWith("/video/live")
    ? { status: 200, body: { ok: true, live: answers.live } }
    : { status: 404 }), { search });

  // The page's <html> with a class list, as a phone's has (the stand-in has none).
  page.eval(`(function () {
    const has = new Set();
    document.documentElement.classList = {
      contains: (c) => has.has(c),
      add: (c) => { has.add(c); },
      remove: (c) => { has.delete(c); },
      toggle: (c, on) => { if (on) has.add(c); else has.delete(c); },
    };
  })();`);

  if (framed) {
    page.eval(`this.asked = [];
    this.parent = {
      document: { documentElement: { classList: { contains: (c) => c === 'hcshell' } }, getElementById: () => null },
      hcGo: (path) => { asked.push('go ' + path); window.hcMini(false); },
      hcMiniGone: () => { asked.push('gone'); },
      hcCloseKeptVideo: (byDriver) => { asked.push('close kept ' + byDriver); },
      hcKeptVideoBack: () => { asked.push('back'); },
      hcKeptDocked: () => { asked.push('docked'); },
      hcRaceVideoShown: () => false,
    };`);
  }

  page.run(script);
  await page.settle();
  assert.equal(page.eval("FRAMED"), framed, framed ? "under the bar's page" : "a page of its own");
  return page;
}

const watching = (page: FakePage): boolean => page.eval("window.hcWatching()") === true;
const nightMemory = (page: FakePage): string => (JSON.parse(page.store.get("hc-video-dock:acme-rc") ?? "{}") as { state?: string }).state ?? "";
const dockFrame = (page: FakePage): FakeNode | undefined => page.get("hcdock").find((n) => n.tagName === "IFRAME")[0];

async function settle(): Promise<void> {
  for (let i = 0; i < 20; i++) await new Promise((done) => setImmediate(done));
}

/** The Live page with its real Listen player, on a stand-in phone that can play sound - or, canPlay false, one that cannot. */
async function liveWithListen(answers: Answers, canPlay = true, search = "") {
  const page = await live(answers, false, true, search);
  const sound = new FakeAudioWorld();
  const { AudioContext, Audio, atob } = sound.globals();
  sound.bufferLength = 3 * 44100;
  const world = page.eval("this") as Record<string, unknown> & { window: Record<string, unknown> };
  Object.assign(world, { Audio, atob });
  Object.assign(world.window, {
    AudioContext: canPlay ? AudioContext : undefined,
    setInterval: world.setInterval,
    clearInterval: world.clearInterval,
  });

  return {
    page,
    listening: () => page.eval("window.hcListening()") === true,
    /** A tap on Listen live (or Stop listening). */
    async tapListen(): Promise<void> {
      sound.inPress = true;
      try { page.get("listenbtn").click(); } finally { sound.inPress = false; }
      await settle();
    },
  };
}

describe("stream follow-ups: a tap on Listen live keeps the live video closed", () => {
  it("closes the video as the driver's own Close, and the Live page's looks do not put it back", async () => {
    const p = await liveWithListen({ live: "AAAAAAAAAAA" });
    buttonIn(p.page.get("hcwatch"), /Watch live/).click();
    assert.equal(nightMemory(p.page), "open");

    await p.tapListen();

    assert.equal(p.listening(), true);
    assert.equal(watching(p.page), false, "closed by the tap");
    assert.equal(nightMemory(p.page), "closed", "kept for the night, as Close the player is");

    // Three of the page's own 20-second looks.
    await p.page.advance(61_000);

    assert.equal(watching(p.page), false, "not put back by itself");
    assert.equal(dockFrame(p.page), undefined, "no player");
    assert.doesNotMatch(p.page.get("hcdock").textContent, /Listen is still on/, "so no note about it either");
    assert.equal(p.page.get("hcwatch").hidden, false, "Watch live is there for when they want it");
    assert.equal(p.listening(), true);
  });

  it("stays closed when the stream stops and starts again", async () => {
    const answers: Answers = { live: "AAAAAAAAAAA" };
    const p = await liveWithListen(answers);
    buttonIn(p.page.get("hcwatch"), /Watch live/).click();
    await p.tapListen();

    answers.live = null;
    await p.page.advance(61_000);
    answers.live = "AAAAAAAAAAA";
    await p.page.advance(61_000);

    assert.equal(watching(p.page), false);
    assert.equal(dockFrame(p.page), undefined);
    assert.equal(p.page.get("hcwatch").hidden, false, "the stream is on again: Watch live is offered");
  });

  it("Watch live tapped afterwards opens the video with its sound and stops Listen", async () => {
    const p = await liveWithListen({ live: "AAAAAAAAAAA" });
    buttonIn(p.page.get("hcwatch"), /Watch live/).click();
    await p.tapListen();
    await p.page.advance(21_000);
    assert.equal(watching(p.page), false);

    buttonIn(p.page.get("hcwatch"), /Watch live/).click();

    assert.equal(watching(p.page), true);
    assert.doesNotMatch(dockFrame(p.page)!.src, /mute=1/, "tapped: with its sound");
    assert.equal(p.listening(), false, "Listen stopped on the tap");
    assert.equal(nightMemory(p.page), "open", "theirs again for the night");
    assert.match(p.page.get("hcdock").textContent, /Listen is off while you watch\./);
  });

  it("turning Listen off does not bring the video back", async () => {
    const p = await liveWithListen({ live: "AAAAAAAAAAA" });
    buttonIn(p.page.get("hcwatch"), /Watch live/).click();
    await p.tapListen();

    await p.tapListen();
    assert.equal(p.listening(), false);
    await p.page.advance(61_000);

    assert.equal(watching(p.page), false);
    assert.equal(nightMemory(p.page), "closed");
  });

  it("is kept even when a race video had already closed the live one, so nothing comes back when that shuts", async () => {
    const p = await liveWithListen({ live: "AAAAAAAAAAA" });
    buttonIn(p.page.get("hcwatch"), /Watch live/).click();
    p.page.eval(`hcVideoSheet(${JSON.stringify(RACE)}, { title: 'A Main' })`);
    assert.equal(watching(p.page), false);
    assert.equal(nightMemory(p.page), "open", "a race video's close is never remembered (bug hunt 26 #9)");

    await p.tapListen();

    assert.equal(nightMemory(p.page), "closed", "the tap on Listen is");
    await p.page.advance(61_000);
    assert.equal(watching(p.page), false, "no look puts it back");
    p.page.eval("window.hcVideoBack();");
    assert.equal(watching(p.page), false, "and neither does a race video shutting");
  });

  it("gives up a Watch link from Home that was still waiting for the stream", async () => {
    // Home's Watch sent them here (?watch=1) before the stream was on.
    const answers: Answers = { live: null };
    const p = await liveWithListen(answers, true, "?watch=1");
    assert.equal(watching(p.page), false, "nothing to dock yet");

    await p.tapListen();
    answers.live = "AAAAAAAAAAA";
    await p.page.advance(61_000);

    assert.equal(p.listening(), true);
    assert.equal(watching(p.page), false, "the stream coming on does not dock the player under Listen");
    assert.equal(p.page.get("hcwatch").hidden, false, "Watch live is offered instead");
  });

  it("a Watch link from Home still docks the player by itself when Listen was never tapped", async () => {
    const p = await liveWithListen({ live: "AAAAAAAAAAA" }, true, "?watch=1");
    assert.equal(watching(p.page), true);
    assert.match(dockFrame(p.page)!.src, /autoplay=1&mute=1/);
  });

  it("a phone that cannot play Listen keeps its video, untouched", async () => {
    const p = await liveWithListen({ live: "AAAAAAAAAAA" }, false);
    buttonIn(p.page.get("hcwatch"), /Watch live/).click();
    const playing = dockFrame(p.page);
    assert.ok(playing);

    await p.tapListen();

    assert.equal(p.page.get("listennote").textContent, "This browser cannot play it.");
    assert.equal(p.page.get("listenbtn").textContent, "Listen live");
    assert.equal(p.listening(), false);
    assert.equal(dockFrame(p.page), playing, "the same player: never left with neither");
    assert.equal(nightMemory(p.page), "open", "nothing kept as closed");
  });
});

// What the tap on Listen asks of the page, asked directly: the Live page
// without a Listen player, as test/bughunt26-pages.test.ts runs it for #9.
describe("stream follow-ups: the close a Listen tap asks for, on the other tabs", () => {
  it("the Listen button asks for the driver's close, and a race video opening does not", () => {
    const html = pageScriptOf(livePage("acme-rc", "Acme RC", { ...DEFAULT_CONTEXT, look: { ...DEFAULT_CONTEXT.look, listening: true } }));
    assert.match(html, /hcCloseLiveVideo\(true\); else if \(typeof window\.hcCloseVideo === 'function'\) window\.hcCloseVideo\(true\)/);
    assert.match(html, /if \(hcVideoShut\) hcVideoShut\(false, true\);[\s\S]{0,200}?\n\s*hcCloseLiveVideo\(\);/);
    // The tabs pass it on to the page they keep.
    assert.match(html, /hcKept\.contentWindow\.hcCloseVideo\(theirs\)/);
  });

  it("a race video shut after it does not bring the live video back", async () => {
    const page = await live({ live: "AAAAAAAAAAA" });
    buttonIn(page.get("hcwatch"), /Watch live/).click();
    page.eval("if (typeof asked !== 'undefined') asked.length = 0; hcCloseLiveVideo(true);");
    assert.equal(nightMemory(page), "closed");

    const sheet = page.eval(`hcVideoSheet(${JSON.stringify(RACE)}, { title: 'A Main' })`) as FakeNode;
    buttonIn(sheet, /Close/).click();
    await page.advance(21_000);

    assert.equal(watching(page), false);
  });

  it("under the home-screen app's bar, tells the bar's page, and never docks again as the small window", async () => {
    const page = await live({ live: "AAAAAAAAAAA" }, true);
    buttonIn(page.get("hcwatch"), /Watch live/).click();

    page.eval("if (typeof asked !== 'undefined') asked.length = 0; hcCloseLiveVideo(true);");

    assert.equal(nightMemory(page), "closed");
    assert.deepEqual([...(page.eval("asked") as string[])], ["close kept true"], "the kept page is told it is the driver's close");

    // On another tab now, kept for its Listen: its looks, and a race video shutting over there.
    await page.advance(61_000);
    page.eval("window.hcVideoBack();");

    assert.equal(watching(page), false);
    assert.ok(!(page.eval("asked") as string[]).includes("docked"), "nothing shown as the small window");
  });

  it("playing as the small window on another tab, closes for the night and the tabs let it go", async () => {
    const page = await live({ live: "AAAAAAAAAAA" }, true);
    buttonIn(page.get("hcwatch"), /Watch live/).click();
    page.eval("window.hcMini(true); asked.length = 0;");

    // What the bar's page passes on from a Listen tap.
    page.eval("window.hcCloseVideo(true);");

    assert.equal(nightMemory(page), "closed");
    assert.deepEqual([...(page.eval("asked") as string[])], ["gone"]);
    await page.advance(61_000);
    assert.equal(watching(page), false);
  });

  it("holding the bar in a phone's browser, stays closed under the other tab", async () => {
    const page = await live({ live: "AAAAAAAAAAA" });
    buttonIn(page.get("hcwatch"), /Watch live/).click();
    page.eval("hcHold();");
    assert.equal(page.eval("hcKept"), "self");

    page.eval("window.hcCloseKeptVideo(true);");

    assert.equal(nightMemory(page), "closed");
    await page.advance(41_000);
    page.eval("window.hcKeptVideoBack();");
    assert.equal(watching(page), false);
  });

  it("a close with nothing said is still not remembered, shown or not (bug hunt 26 #9)", async () => {
    const page = await live({ live: "AAAAAAAAAAA" });
    buttonIn(page.get("hcwatch"), /Watch live/).click();

    page.eval("window.hcCloseVideo();");
    assert.equal(nightMemory(page), "open");
    page.eval("window.hcCloseVideo();");
    assert.equal(nightMemory(page), "open");

    await page.advance(21_000);
    assert.equal(watching(page), true, "put back at the next look, as before");
  });
});
