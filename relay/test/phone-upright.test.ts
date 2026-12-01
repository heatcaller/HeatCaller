import assert from "node:assert/strict";
import vm from "node:vm";
import { describe, it } from "node:test";
import { SHARED_ASSETS, isPhoneScreen, livePage, videoGoesWide } from "../src/pages.js";
import { FakePage, pageParts } from "./driverexp-rp1-fakepage.js";

/**
 * TURN YOUR PHONE UPRIGHT ONLY ON A PHONE (30 Nov 2026, Asher: "when moving
 * from tab to tab while minimized the window says turn your phone upright").
 * The notice was the window's shape and pointer alone, so a small, squashed
 * window was taken for a phone on its side. It now also needs a phone-sized
 * screen, which the page marks with html.hc-phone.
 */
describe("Turn your phone upright: a phone's screen, not a small window", () => {
  it("a phone is a touch screen whose short side is a phone's", () => {
    assert.equal(isPhoneScreen(390, 844, 5), true, "iPhone 14, upright");
    assert.equal(isPhoneScreen(844, 390, 5), true, "the same phone on its side");
    assert.equal(isPhoneScreen(412, 915, 5), true, "an Android phone");
  });

  it("a laptop or desktop is never a phone, however small its window", () => {
    assert.equal(isPhoneScreen(1920, 1080, 0), false, "a desktop");
    assert.equal(isPhoneScreen(1920, 1080, 10), false, "a touch laptop");
    assert.equal(isPhoneScreen(1024, 768, 5), false, "a small tablet");
    assert.equal(isPhoneScreen(390, 844, 0), false, "no touch");
    assert.equal(isPhoneScreen(0, 0, 5), false, "no screen size (a minimized window can report none)");
  });

  it("the notice is drawn only under html.hc-phone", () => {
    const html = SHARED_ASSETS["app.css"]!.body;
    const rule = html.match(/@media \(orientation: landscape\)[^{]*\{\s*([^{]+)\{\s*content: "Turn your phone upright"/);
    assert.ok(rule, "the notice's rule");
    // Never inside the small video's frame (bug hunt 27 M3).
    assert.equal(rule[1]!.trim(), "html.hc-phone:not(.hcmini) body::after");
  });

  function markPhone(w: number, h: number, touch: number, framed: boolean): string[] {
    const js = SHARED_ASSETS["app.js"]!.body;
    const start = js.indexOf("const hcTop = ");
    const endMark = "classList.add('hc-phone');";
    assert.ok(start >= 0, "the script that marks a phone");
    const line = js.slice(start, js.indexOf(endMark, start) + endMark.length);
    const added: string[] = [];
    const win: { top?: unknown } = {};
    win.top = framed ? {} : win;
    vm.runInNewContext(line, {
      window: win,
      screen: { width: w, height: h },
      navigator: { maxTouchPoints: touch },
      document: { documentElement: { classList: { add: (c: string) => added.push(c) } } },
    });
    return added;
  }

  it("the page's own script marks a phone, and only a phone", () => {
    assert.deepEqual(markPhone(390, 844, 5, false), ["hc-phone"], "a phone");
    assert.deepEqual(markPhone(1920, 1080, 10, false), [], "a touch laptop");
  });

  // WHY (30 Nov 2026, Asher: "it still shows turn your phone upright unless
  // on the live tab"): the small video over the other tabs of the home-screen
  // app is the Live page in a small frame, wider than tall, so it covered
  // itself with the notice. A page in a frame never marks a phone.
  it("a page in a frame - the small video over the other tabs - never shows the notice", () => {
    assert.deepEqual(markPhone(390, 844, 5, true), [], "the Live page in the small frame, on a phone");
  });
});

/**
 * THE VIDEO GOES WIDE (30 Nov 2026, Asher: "I want the video to automatically
 * go into landscape when you turn the phone sideways on the live tab. it
 * should only do this on the live tab when the video is docked").
 */
describe("Live's docked video fills a phone turned sideways", () => {
  // WHY (30 Nov 2026, Asher: "changed my mind, when minimized and the phone
  // rotates to landscape the video should follow"): the small window over
  // another tab goes wide as well; it no longer has a say of its own.
  it("while it plays, on Live or as the small window over another tab, on a phone", () => {
    assert.equal(videoGoesWide(true, false, true), true, "docked and playing");
    assert.equal(videoGoesWide(false, false, true), false, "no video docked");
    assert.equal(videoGoesWide(true, true, true), false, "the stream has stopped");
    assert.equal(videoGoesWide(true, false, false), false, "not a phone");
  });

  it("sideways, the wide mark hides the notice and the tab bar and fills the screen with the player", () => {
    const css = SHARED_ASSETS["app.css"]!.body;
    const at = css.indexOf("html.hc-phone:not(.hcmini) body::after { content: \"Turn your phone upright\"");
    const block = css.slice(css.lastIndexOf("@media (orientation: landscape)", at), css.indexOf("\n}", at));
    assert.match(block, /html\.hc-phone\.hcwide body::after \{ display: none; \}/);
    assert.match(block, /html\.hcwide nav\.tabs \{ display: none; \}/);
    assert.match(block, /html\.hcwide body \.hcdock:not\(\[hidden\]\) \{ position: fixed; inset: 0;/);
    assert.match(block, /html\.hcwide body \.hcdock \.hcvplayer \{ width: 100%; height: 100%; aspect-ratio: auto;/);
    // The home-screen app's small window opens out to the whole screen.
    assert.match(block, /html\.hcwide \.hcstage iframe\.hckept\.hcmini \{ left: 0; top: 0; right: 0; bottom: 0; width: 100%; height: 100%;/);
  });

  it("the Live page marks itself and the page holding it, and lets the screen turn", () => {
    const js = pageParts(livePage("acme-rc", "Acme RC")).script;
    const at = js.indexOf("function drawWide(leaving)");
    assert.ok(at >= 0, "Live's wide mark");
    const fn = js.slice(at, js.indexOf("\n  }\n", at));
    assert.match(fn, /function videoGoesWide/);
    assert.match(fn, /parent\.document\.documentElement\.classList\.toggle\('hcwide', wide\)/);
    assert.match(fn, /top\.hcTurnFree\(wide\)/);
    // Every change of the player draws it again.
    for (const where of ["window.hcMini = ", "window.hcVideoAway = ", "function open(id, byTap, asked)", "function close(byUser)", "function stopped()"]) {
      const s = js.indexOf(where);
      assert.ok(s >= 0, where);
      const body = js.slice(s, js.indexOf("\n  }", s) + 4);
      assert.match(body, /drawWide\(\)/, where);
    }
  });
});

/**
 * The Live page itself, on a stand-in phone: the wide mark follows the
 * docked video, and the "runs behind" note sits above the player (30 Nov
 * 2026, Asher: "move the video runs a few seconds behind above the video.
 * keep it pretty tight to the top of the video").
 */
describe("Live's docked video on a phone", () => {
  async function livePhone(answers: { live: string | null }, opts: { framed?: boolean; phone?: boolean } = {}) {
    const { html, script } = pageParts(livePage("acme-rc", "Acme RC"));
    const page = new FakePage(html, async (url) => (url.endsWith("/video/live")
      ? { status: 200, body: { ok: true, live: answers.live } }
      : { status: 404 }), {});
    page.eval(`(function () {
      const has = new Set();
      document.documentElement.classList = {
        contains: (c) => has.has(c), add: (c) => { has.add(c); }, remove: (c) => { has.delete(c); },
        toggle: (c, on) => { if (on) has.add(c); else has.delete(c); },
      };
    })();`);
    if (opts.phone !== false) page.eval("this.screen = { width: 390, height: 844 }; navigator.maxTouchPoints = 5;");
    if (opts.framed) {
      page.eval(`this.turns = [];
      this.shellHas = new Set(['hcshell']);
      this.parent = {
        document: { documentElement: { classList: {
          contains: (c) => shellHas.has(c),
          toggle: (c, on) => { if (on) shellHas.add(c); else shellHas.delete(c); },
        } }, getElementById: () => null },
        hcTurnFree: (free) => { turns.push(free); },
        hcGo: () => {}, hcMiniGone: () => {}, hcKeptDocked: () => {}, hcRaceVideoShown: () => false,
        // The phone held sideways (bug hunt 28: the small window is marked
        // wide only then; upright, see bughunt28-pages.test.ts).
        matchMedia: () => ({ matches: true, addEventListener() {} }),
      };`);
    }
    page.run(script);
    await page.settle();
    return page;
  }
  const wide = (page: FakePage): boolean => page.eval("document.documentElement.classList.contains('hcwide')") === true;
  const watch = (page: FakePage): void => {
    const b = page.get("hcwatch").find((n) => n.tagName === "BUTTON" && /Watch live/.test(n.textContent))[0];
    assert.ok(b, "Watch live");
    b.click();
  };

  it("is marked wide while it plays, on Live and over another tab, and not once closed", async () => {
    const page = await livePhone({ live: "AAAAAAAAAAA" });
    assert.equal(wide(page), false, "nothing docked yet");
    watch(page);
    assert.equal(wide(page), true, "docked on Live");

    page.eval("document.documentElement.classList.add('hcheld'); window.hcVideoAway();");
    assert.equal(wide(page), true, "over another tab in a phone's browser: the video follows");
    page.eval("document.documentElement.classList.remove('hcheld'); window.hcVideoAway();");
    assert.equal(wide(page), true, "back on Live");

    page.eval("window.hcCloseVideo(true);");
    assert.equal(wide(page), false, "closed");
  });

  it("in the home-screen app it marks the page holding it and lets the screen turn, the small window too (held sideways)", async () => {
    const page = await livePhone({ live: "AAAAAAAAAAA" }, { framed: true });
    watch(page);
    assert.equal(page.eval("shellHas.has('hcwide')"), true, "the bar's page hides its notice and its tab bar");
    page.eval("window.hcMini(true);");
    assert.equal(wide(page), true, "the small window over another tab");
    assert.equal(page.eval("shellHas.has('hcwide')"), true, "the bar's page opens the small window out");
    assert.equal(page.eval("turns[turns.length - 1]"), true, "still free to turn");
    page.eval("window.hcCloseVideo(true);");
    assert.equal(page.eval("shellHas.has('hcwide')"), false, "closed");
    assert.equal(page.eval("turns[turns.length - 1]"), false, "held upright again");
  });

  it("not on a phone, and not once the stream has stopped", async () => {
    const desk = await livePhone({ live: "AAAAAAAAAAA" }, { phone: false });
    watch(desk);
    assert.equal(wide(desk), false, "not a phone");

    const answers: { live: string | null } = { live: "AAAAAAAAAAA" };
    const page = await livePhone(answers);
    watch(page);
    answers.live = null;
    await page.advance(61_000);
    assert.match(page.get("hcdock").textContent, /The stream has stopped\./);
    assert.equal(wide(page), false, "the stopped notice is not stretched over the screen");
  });

  it("says how far behind the video runs above the player, with the buttons on the video's corner", async () => {
    const page = await livePhone({ live: "AAAAAAAAAAA" });
    watch(page);
    const kids = page.get("hcdock").children;
    assert.match(kids[0]!.className, /hcdnote/, "the note comes first");
    assert.match(kids[0]!.textContent, /behind the timing/);
    assert.match(kids[1]!.className, /hcvplayer/, "then the player, straight under it");
    assert.ok(kids[1]!.find((n) => /hcdbar/.test(n.className)).length === 1, "the buttons sit on the player");
  });
});

// WHY (30 Nov 2026, Asher, with a screenshot: "get rid of the chin I have
// circled on all tabs"; then "reduce the spacing above and below the time
// warning above the video by 75%").
describe("The small video and the note above it", () => {
  const css = SHARED_ASSETS["app.css"]!.body;
  it("the home-screen app's small window is as tall as its video, with no strip under it", () => {
    assert.ok(css.includes("height: calc(min(46vw, 280px) * 0.5625); border-radius: 10px;"), "the video's own height");
    assert.ok(!css.includes("0.5625 + 46px"), "no room left for the old Sound row");
  });
  it("has a quarter of the old space above and below the note", () => {
    assert.ok(css.includes("background: var(--bg); padding: 1.5px 0 4px; }"), "1.5px above, was 6px");
    assert.ok(css.includes(".hcdock .hcdnote { font-size: 0.8rem; line-height: 1.3; margin: 0 0 0.75px; }"), "0.75px below, was 3px");
  });
});
