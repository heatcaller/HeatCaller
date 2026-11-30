import assert from "node:assert/strict";
import vm from "node:vm";
import { describe, it } from "node:test";
import { SHARED_ASSETS, isPhoneScreen } from "../src/pages.js";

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
    assert.equal(rule[1]!.trim(), "html.hc-phone body::after");
  });

  it("the page's own script marks a phone, and only a phone", () => {
    const html = SHARED_ASSETS["app.js"]!.body;
    const start = html.indexOf("if ((function isPhoneScreen");
    const endMark = "classList.add('hc-phone');";
    assert.ok(start >= 0, "the script that marks a phone");
    const line = html.slice(start, html.indexOf(endMark, start) + endMark.length);
    for (const [w, h, touch, phone] of [[390, 844, 5, true], [1920, 1080, 10, false]] as const) {
      const added: string[] = [];
      vm.runInNewContext(line, {
        screen: { width: w, height: h },
        navigator: { maxTouchPoints: touch },
        document: { documentElement: { classList: { add: (c: string) => added.push(c) } } },
      });
      assert.deepEqual(added, phone ? ["hc-phone"] : [], `${w}x${h}`);
    }
  });
});
