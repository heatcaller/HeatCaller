/**
 * The public pages.
 *
 * These render NOTHING on the server. Each page is a fixed asset with the
 * club's id baked into it; the browser fetches the same public JSON
 * anybody else can and draws it. That is not laziness - it is the one
 * design rule this relay has, kept:
 *
 *   The relay does not understand what a club publishes.
 *
 * A server-rendered leaderboard would have to know what a KPI column is,
 * which means every column a club adds in the desktop app becomes a relay
 * deploy. Rendering in the browser means the shape of a race is still
 * entirely the app's business, and the relay stays a place that holds
 * bytes.
 */

import type { PagePreview } from "./preview.js";
import { DEFAULT_LOOK, type Look, type SocialLink } from "./site.js";
import { SUN_ICON_SIZE, SUN_SMALL_ICON_SIZE } from "./sun.js";
import { GARAGE_CSS, GARAGE_EMBED_BODY, garageEmbedScript } from "./garagepage.js";
import { ME_BODY_END, ME_BODY_TOP, ME_COMING, ME_CSS, ME_JS, OWE_CSS } from "./mespaces.js";
import { CLOCK_JS, clockAttr, tzAttr } from "./clock.js";
import { createHash } from "node:crypto";
import { PAGES_BUILD } from "./pagebuild.js";
import { COOKIE_POLICY_HTML } from "./cookies.js";
import type { DirectoryEntry } from "./directory.js";

/** What a page needs to know beyond its club: how the club looks, and where it is being served from. */
export interface PageContext {
  readonly look: Look;
  /** "https://host" for absolute links in shared-link previews, or empty if the request did not say. */
  readonly origin: string;
  /** Names the page's one script to the content policy. Fresh per response. */
  readonly nonce: string;
  /**
   * One session's own preview tags, when the page was asked for by the
   * address of a session. Absent for every other page and for a session
   * the club's index does not name, which both get the club's generic
   * card - a link that has gone stale is still a link to the results.
   */
  readonly preview?: PagePreview;
  /** The phone's driver theme from its hg-theme cookie ("pitlane", "night:teal"), or undefined. Checked again where it is used. */
  readonly theme?: string;
  /**
   * What this page shows names a junior (15 Nov 2026, children's privacy
   * 4.3): search engines are asked to leave it out. Worked out by the
   * server from the club's documents (Relay.namesAJuniorOn).
   */
  readonly noindex?: boolean;
}

export const DEFAULT_CONTEXT: PageContext = Object.freeze({ look: DEFAULT_LOOK, origin: "", nonce: "" });

// --------------------------------------------------------------- HeatCaller

/**
 * HeatCaller on the club's pages (30 Oct 2026, relay branding: Asher
 * picked the footer sign-off, the byline, Live's broadcast bug, the sun
 * on shared cards, the "What's HeatCaller?" sheet, HeatCaller's own
 * pages and the sun as every club's icon; the mark is always on, with
 * no switch for a club to turn it off).
 *
 * HC_SUN is the logo's sun over its grid in one colour, drawn in
 * currentColor so it takes whatever the club's look is. HC_LOGO is the
 * logo itself in HeatCaller's own colours, for the places that are
 * HeatCaller talking rather than the club: the sheet and the relay's own
 * notice pages. The same drawing as HeatCaller/Assets/HeatCaller.svg,
 * with the floor's grid thinned to the lines that read at this size.
 */
const HC_SUN = '<svg class="hcsun" viewBox="0 0 24 24" aria-hidden="true"><path d="M4 11a8 8 0 0 1 16 0z"/>'
  + '<path d="M4.5 12.4h15v1.3h-15zM5.4 15h13.2v1.1H5.4z"/>'
  + '<path d="M2 18.5h20M12 18.5l-7 4M12 18.5l7 4M12 18.5v4" fill="none" stroke="currentColor" stroke-width="1.1"/></svg>';

/**
 * The sun on Synthwave (1 Nov 2026, Asher: "when classic theme is selected
 * the sun should be yellow and orange not pink"). Classic wears the
 * Synthwave look, whose primary is pink, so HC_SUN came out pink. On that
 * look the sun itself is a yellow-to-orange sunset, the logo's own yellow
 * and orange, and only the horizon and floor keep the pink, as the logo
 * draws them.
 *
 * The relay is sent a look's colours, never its name, so Synthwave is told
 * by its primary - and no look at all is the default look, which is
 * Synthwave too. The app makes the same call (HeatCallerMark.IsSunset).
 * HC_SUNSET is the gradient, once a page, in an SVG of no size rather than
 * one that is hidden: a gradient inside display:none is not drawn.
 */
const SYNTHWAVE_PRIMARY = "#FF2E9A";

const HC_SUNSET = '<svg class="hcdefs" aria-hidden="true" focusable="false">'
  + '<linearGradient id="hcsunset" gradientUnits="userSpaceOnUse" x1="0" y1="3" x2="0" y2="16.1">'
  + '<stop offset="0" stop-color="#FFE9A0"/><stop offset=".55" stop-color="#FFB347"/><stop offset="1" stop-color="#FF8A2A"/>'
  + '</linearGradient></svg>';

const HC_SUNSET_STYLE = "<style>.hcsun{fill:url(#hcsunset) #FFB347}</style>";

/** Whether a look is Synthwave's, whose sun is the sunset rather than its primary. */
export function sunsetLook(look: Look): boolean {
  const primary = look.vars["--primary"];
  return primary === undefined || primary === SYNTHWAVE_PRIMARY;
}

const HC_LOGO = '<svg class="logo" viewBox="0 0 256 256" aria-hidden="true">'
  + '<rect width="256" height="256" rx="56" fill="#140829"/>'
  + '<circle cx="128" cy="118" r="72" fill="#FF5FA2"/>'
  + '<path d="M56 118A72 72 0 0 1 200 118Z" fill="#FFB347"/>'
  + '<path d="M68.1 78A72 72 0 0 1 187.9 78Z" fill="#FFE9A0"/>'
  + '<path d="M40 130h176v6H40zM40 146h176v8H40zM40 163h176v10H40z" fill="#140829"/>'
  + '<path d="M0 176H256V200A56 56 0 0 1 200 256H56A56 56 0 0 1 0 200Z" fill="#3B1063"/>'
  + '<path d="M128 176L0 214M128 176L20 256M128 176L74 256M128 176V256M128 176L182 256M128 176L236 256M128 176L256 214'
  + 'M0 190H256M0 206H256M0 228H256" fill="none" stroke="#FF2E9A" stroke-width="3"/>'
  + '<path d="M0 176H256" stroke="#FFD9F0" stroke-width="4"/></svg>';

const HC_WORD = '<span class="hcword">Heat<span class="hcc">Caller</span></span>';

/** The grid floor under the sheet's sky, stretched to any width. */
const HC_FLOOR = '<svg class="floor" viewBox="0 0 390 60" preserveAspectRatio="none" aria-hidden="true">'
  + '<g fill="none" stroke="#FF2E9A" opacity="0.55"><path d="M0 1H390" stroke="#FFD9F0" stroke-width="2"/>'
  + '<path d="M0 10H390M0 24H390M0 46H390"/>'
  + '<path d="M195 1L-120 60M195 1L-10 60M195 1L90 60M195 1V60M195 1L300 60M195 1L400 60M195 1L510 60"/></g></svg>';

/**
 * "What's HeatCaller?" - what the footer's mark and the first-night
 * guide's line open: who runs the timing, in HeatCaller's own look, and
 * the way to it for anybody who runs a track of their own. Hidden until
 * asked for; without the page's script the mark is a plain link to
 * heatcaller.com instead. name is already escaped.
 */
function aboutSheet(name: string): string {
  return `<div class="hcabout" id="hcabout" role="dialog" aria-modal="true" aria-labelledby="hcabout-title" hidden>
<div class="sheet">
  <div class="sky"></div>${HC_FLOOR}
  ${HC_LOGO}
  <p class="wordmark hcword" id="hcabout-title">Heat<span class="hcc">Caller</span></p>
  <p class="tag">Club nights, produced like a broadcast</p>
  <p>${name} times its races, calls them out loud and puts every lap on your phone with HeatCaller.</p>
  <a class="go" href="https://heatcaller.com" target="_blank" rel="noopener">Bring HeatCaller to your track</a>
  <button type="button" class="close" data-hc-close>Close</button>
</div>
</div>`;
}

/* The Lap times in my ear chip for every tick box (15 Nov 2026): outlined
   and quiet when off, filled in the club's colour with a tick when on. The
   box itself is still there, see-through over the whole chip, so a tap,
   the keyboard and a screen reader work as they always did. In the club
   pages' STYLE and the manager page's own sheet. */
const TICK_CHIP_CSS = `
label:has(> input[type=checkbox]) { position: relative; display: inline-flex; align-items: center; gap: 8px;
  min-height: 40px; padding: 8px 14px 8px 10px; border-radius: 999px; border: 1px solid var(--border);
  background: var(--bg); color: var(--muted); font-size: 0.9rem; font-weight: 400; text-align: left;
  cursor: pointer; user-select: none; transition: background 0.15s, border-color 0.15s, color 0.15s; }
label.chk:has(> input[type=checkbox]) { border-radius: 14px; max-width: 100%; }
label:has(> input[type=checkbox]) > input[type=checkbox] { position: absolute; inset: 0; width: 100%; height: 100%;
  margin: 0; opacity: 0; cursor: pointer; }
label:has(> input[type=checkbox])::before { content: ""; flex: none; display: grid; place-items: center;
  width: 18px; height: 18px; border-radius: 50%; border: 1.5px solid var(--muted); font-size: 11px;
  font-weight: 800; line-height: 1; color: var(--on-primary, #FFFFFF); }
label:has(> input[type=checkbox]:checked) { border-color: var(--primary); color: var(--text);
  background: color-mix(in srgb, var(--primary) 20%, var(--bg)); }
label:has(> input[type=checkbox]:checked)::before { content: "\\2713"; background: var(--primary); border-color: var(--primary); }
label:has(> input[type=checkbox]:focus-visible) { outline: 2px solid var(--accent); outline-offset: 2px; }
label:has(> input[type=checkbox]:disabled) { opacity: 0.55; cursor: default; }
label:has(> input[type=checkbox]:disabled) > input[type=checkbox] { cursor: default; }
@media (prefers-reduced-motion: reduce) { label:has(> input[type=checkbox]) { transition: none; } }
`;

/**
 * DRIVER THEMES (15 Nov 2026, Asher: "plan the ability for the driver to
 * theme the relay. add a button on the bottom of the screens next to the
 * high contrast", then "theme doesn't follow"). A driver picks a look for
 * the club's pages on their own phone - kept on that phone like text size
 * and High contrast, never following them to another one. "Club" is the
 * club's own colours and is what every phone starts with.
 *
 * Each theme is a class on <html> (th-<id>) setting the same colour names
 * the club's look sets on :root, so nothing is redrawn. Written after the
 * club's own light/dark rules and before High contrast's, so High contrast
 * still wins for a driver who needs it. Every pair a page reads as text is
 * checked at 4.5:1 or more by test/driver-themes.test.ts.
 */
export interface DriverTheme {
  readonly id: string;
  readonly name: string;
  readonly light: boolean;
  readonly vars: Readonly<Record<string, string>>;
}

export const DRIVER_THEMES: readonly DriverTheme[] = [
  {
    id: "night", name: "Night", light: false,
    vars: { "--bg": "#12141C", "--surface": "#1B1F2A", "--row-alt": "#171A24", "--text": "#E8EAF0", "--muted": "#A3A9B8",
      "--border": "#2C3242", "--primary": "#7C9CFF", "--on-primary": "#0B0E16", "--accent": "#5ED6C8",
      "--good": "#4CD38A", "--bad": "#FF7A85", "--warn": "#F2C14E" },
  },
  {
    id: "daylight", name: "Daylight", light: true,
    vars: { "--bg": "#F7F7F4", "--surface": "#FFFFFF", "--row-alt": "#F0F0EC", "--text": "#15171C", "--muted": "#4F5560",
      "--border": "#CDD0D6", "--primary": "#B0124F", "--on-primary": "#FFFFFF", "--accent": "#00695C",
      "--good": "#1B7339", "--bad": "#B3261E", "--warn": "#7F5300" },
  },
  {
    id: "pitlane", name: "Pit Lane", light: false,
    vars: { "--bg": "#17181A", "--surface": "#222326", "--row-alt": "#1C1D20", "--text": "#F2F2F2", "--muted": "#ABABB0",
      "--border": "#393B40", "--primary": "#FF7A1A", "--on-primary": "#000000", "--accent": "#FFC14D",
      "--good": "#4CD38A", "--bad": "#FF6B6B", "--warn": "#FFC14D" },
  },
  {
    id: "paddock", name: "Paddock", light: false,
    vars: { "--bg": "#0F1A14", "--surface": "#16261D", "--row-alt": "#132119", "--text": "#EEF3EC", "--muted": "#A6B8AA",
      "--border": "#2A4636", "--primary": "#E0B341", "--on-primary": "#000000", "--accent": "#7FD3A0",
      "--good": "#7FD3A0", "--bad": "#FF8078", "--warn": "#E0B341" },
  },
  {
    id: "carbon", name: "Carbon", light: false,
    vars: { "--bg": "#000000", "--surface": "#111111", "--row-alt": "#0A0A0A", "--text": "#FFFFFF", "--muted": "#B3B3B3",
      "--border": "#3A3A3A", "--primary": "#FFFFFF", "--on-primary": "#000000", "--accent": "#FF5A5A",
      "--good": "#5CE08A", "--bad": "#FF5A5A", "--warn": "#FFD15C" },
  },
];

/**
 * Team colour: Night or Daylight with the driver's own colour as the
 * primary. On Night each is bright enough to read on the dark and to take
 * black text (hex); on Daylight each is a deeper shade of the same colour,
 * dark enough to read on the light and to take white text (onLight).
 */
export const TEAM_SWATCHES: readonly { readonly id: string; readonly name: string; readonly hex: string; readonly onLight: string }[] = [
  { id: "red", name: "Red", hex: "#FF5A5A", onLight: "#B3261E" },
  { id: "orange", name: "Orange", hex: "#FF8A3D", onLight: "#A84300" },
  { id: "yellow", name: "Yellow", hex: "#FFD23F", onLight: "#7A5A00" },
  { id: "green", name: "Green", hex: "#4CD38A", onLight: "#1B7339" },
  { id: "teal", name: "Teal", hex: "#2ED3C6", onLight: "#00695C" },
  { id: "blue", name: "Blue", hex: "#5AA9FF", onLight: "#0B57D0" },
  { id: "purple", name: "Purple", hex: "#B28CFF", onLight: "#6A3DB8" },
  { id: "pink", name: "Pink", hex: "#FF6EC7", onLight: "#B0124F" },
];

/** The themes a team colour goes on. */
export const TEAM_BASES: readonly string[] = ["night", "daylight"];

/**
 * A theme as a phone keeps it ("pitlane", "daylight:teal"), checked against
 * the themes there are - or null for the club's own colours. The relay reads
 * the same words from the hg-theme cookie to draw the page in it.
 */
export function driverThemeOf(value: unknown): { readonly id: string; readonly team: string } | null {
  const m = typeof value === "string" ? /^([a-z]+)(?::([a-z]+))?$/.exec(value) : null;
  if (m === null || !DRIVER_THEMES.some((t) => t.id === m[1])) return null;
  const team = m[2] !== undefined && TEAM_BASES.includes(m[1]!) && TEAM_SWATCHES.some((t) => t.id === m[2]) ? m[2] : "";
  return { id: m[1]!, team };
}

const DRIVER_THEME_CSS = DRIVER_THEMES
  .map((t) => `html.th-${t.id} { ${Object.entries(t.vars).map(([k, v]) => `${k}: ${v};`).join(" ")} }`)
  .concat(TEAM_SWATCHES.map((s) => `html.th-night.tc-${s.id} { --primary: ${s.hex}; --on-primary: #000000; --accent: ${s.hex}; }`))
  .concat(TEAM_SWATCHES.map((s) => `html.th-daylight.tc-${s.id} { --primary: ${s.onLight}; --on-primary: #FFFFFF; --accent: ${s.onLight}; }`))
  .join("\n");

/** What the theme picker draws from, handed to the page as data. */
const DRIVER_THEME_LIST = JSON.stringify({
  themes: DRIVER_THEMES.map((t) => ({ id: t.id, name: t.name, light: t.light, bg: t.vars["--bg"], fg: t.vars["--text"], primary: t.vars["--primary"] })),
  team: TEAM_SWATCHES,
});

const STYLE = `
.pinask{position:fixed;inset:0;z-index:50;display:flex;align-items:center;justify-content:center;padding:16px;background:rgba(0,0,0,.65)}
.pinask-card{width:100%;max-width:360px;background:var(--surface);color:var(--text);border-radius:14px;padding:18px}
.pinask-card input{display:block;width:100%;box-sizing:border-box;font-size:22px;letter-spacing:.2em;padding:12px;margin:10px 0;border-radius:10px;border:1px solid var(--muted);background:var(--bg);color:var(--text)}

:root {
  --bg: #0F0722;
  --surface: #1A0F3A;
  --row-alt: #150B2E;
  --primary: #FF2E9A;
  --accent: #2EE6FF;
  --text: #F7F2FF;
  --muted: #9E8AC7;
  --border: #33215C;
  --good: #3DD68C;
  --bad: #FF5C7A;
  /* The screen's safe-area insets, by name (1 Nov 2026), so that a page
     shown inside the home-screen icon's one bar (see ONE BAR below) can be
     handed the insets of the screen it is really on. */
  --sa-t: env(safe-area-inset-top, 0px);
  --sa-r: env(safe-area-inset-right, 0px);
  --sa-b: env(safe-area-inset-bottom, 0px);
  --sa-l: env(safe-area-inset-left, 0px);
  /* Where a bar that sticks as the page scrolls stops: clear of the clock.
     On a phone the page scrolls inside the body (A BAR THAT STAYS PUT), and
     the body's own top padding already keeps a sticky bar that far down, so
     there it is 0 - adding the inset again left a gap above the bar with the
     page scrolling through it (15 Nov 2026). */
  --stick-t: var(--sa-t);
}
/* CLEAR OF THE FADE (15 Nov 2026, Asher: "all the pages are a little to high
   on my iphone 14 pro chrome. the very top is slightly faded like it's about
   to disappear"). A phone's browser fades the page out along its top edge,
   and where it reports no safe-area inset the page's top - and whatever
   sticks there as it scrolls - sat right in that fade. On a phone the top is
   at least 20px down, and a strip of the page's own colour covers it, so the
   fade only ever falls on that. */
@media (hover: none) and (pointer: coarse) and (max-width: 640px) {
  :root { --sa-t: max(env(safe-area-inset-top, 0px), 20px); }
  body::before { content: ""; position: fixed; left: 0; right: 0; top: 0; height: var(--sa-t);
                 background: var(--bg); z-index: 13; pointer-events: none; }
}
* { box-sizing: border-box; }
/* PORTRAIT ONLY (7 Nov 2026, Asher: "disable landscape mode web app
   wide"). A page cannot stop a phone turning - iPhones ignore the
   manifest's orientation and the screen lock PORTRAIT_JS asks for - so a
   phone held sideways is asked to turn back instead, over the whole page.
   Touch screens no taller than a phone on its side only: a laptop window
   or a tablet is left alone. */
@media (orientation: landscape) and (max-height: 500px) and (hover: none) and (pointer: coarse) {
  body::after { content: "Turn your phone upright"; position: fixed; inset: 0; z-index: 9999;
                display: flex; align-items: center; justify-content: center; padding: 24px; text-align: center;
                background: var(--bg); color: var(--text); font-size: 1.2rem; font-weight: 600; }
}
/* CLEAR OF THE CLOCK (30 Oct 2026, Asher: "all the pages on the relay load
   scrolled down a bit... hides the title of page"). viewport-fit=cover lets
   a phone draw the page under its status bar - always on a home-screen
   icon (black-translucent), and in some browsers too - and nothing here
   moved the page out from under it, so the title sat behind the clock with
   no way to scroll further up than the top. The safe-area insets are 0
   wherever there is nothing to clear, so this changes nothing elsewhere. */
body {
  margin: 0;
  padding: var(--sa-t) max(16px, var(--sa-r)) 64px max(16px, var(--sa-l));
  background: var(--bg);
  color: var(--text);
  font: 16px/1.5 system-ui, -apple-system, "Segoe UI", Roboto, sans-serif;
  -webkit-text-size-adjust: 100%;
}
.wrap { max-width: 860px; margin: 0 auto; }
header { padding: 28px 0 0; }
/* The club's name with the page's summary under it on the left, and
   HeatCaller's byline (under Live's broadcast bug) on the right of the
   name's line. */
.hchead { display: grid; grid-template-columns: minmax(0, 1fr) auto; column-gap: 12px; align-items: start; }
.hchead > .hcside { grid-column: 2; grid-row: 1 / span 2; }
.hchead > .sub { grid-column: 1; }
/* Room between the name and what the page is about (3 Nov 2026, Asher:
   "a little more space between the top of the page and where the actual
   content starts"). */
.hcname { padding-bottom: 14px; }
h1 { margin: 0; font-size: 1.6rem; letter-spacing: -0.01em; }
h1 span { color: var(--primary); }
.sub { color: var(--muted); font-size: 0.85rem; margin-top: 6px; }
nav { display: flex; gap: 4px; margin: 18px 0 20px; border-bottom: 1px solid var(--border);
      overflow-x: auto; scrollbar-width: none; }
nav::-webkit-scrollbar { display: none; }
nav a { white-space: nowrap; flex: none;
  color: var(--muted); text-decoration: none; padding: 9px 14px; font-size: 0.9rem;
  border-bottom: 2px solid transparent; margin-bottom: -1px; border-radius: 6px 6px 0 0;
}
/* Only with a real mouse (1 Nov 2026, Asher: "nav tabs still flicker when
   clicking"). An iPhone counts a tap as hovering, so the tapped tab lit up
   grey until the next page loaded and then went dark again. */
@media (hover: hover) { nav a:hover { color: var(--text); background: var(--surface); } }
nav a[aria-current] { color: var(--text); border-bottom-color: var(--primary); font-weight: 600; }
/* THE CLUB'S TABS (29 Oct 2026, relay navigation round 1). On a laptop or
   a tablet, one row across the top as before. On a phone, a bar fixed
   along the bottom with the five a driver uses on the night - Home, Live,
   Schedule, Results, Me - in thumb reach and never scrolled out of sight.
   The icons only show on the phone bar. Since 30 Oct 2026 (round 5) the
   same five on every screen: Standings, Tracks and Achievements are tabs
   under Results (nav.subtabs). */
nav.tabs svg { display: none; }
/* No grey flash of the phone's own under a tapped tab either. */
nav a { -webkit-tap-highlight-color: transparent; }
nav.tabs .lv { position: relative; }
nav.tabs .dot { display: none; width: 7px; height: 7px; border-radius: 50%; background: var(--bad);
                margin-left: 6px; vertical-align: middle; }
nav.tabs.racing .dot { display: inline-block; }
/* RESULTS' OWN TABS AS BUTTONS (30 Oct 2026, round 6, Asher: "give them
   more space and make them look more like a button"). Full-width, thumb
   sized, the page's own one filled in. Me's race tabs and jump bar share
   the shape (.rtab, .jump .jb), so a tab looks the same wherever it is. */
nav.subtabs { display: flex; gap: 8px; margin: 14px 0 22px; border-bottom: 0; overflow: visible; flex-wrap: wrap; }
nav.subtabs a { flex: 1 1 auto; display: flex; align-items: center; justify-content: center; min-height: 46px;
                margin: 0; padding: 10px 14px; font-size: 0.95rem; font-weight: 600; color: var(--text);
                background: var(--surface); border: 1px solid var(--border); border-radius: 12px; }
@media (hover: hover) { nav.subtabs a:hover { border-color: var(--primary); background: var(--surface); } }
nav.subtabs a[aria-current] { color: var(--on-primary, #FFFFFF); background: var(--primary); border-color: var(--primary); }
@media (max-width: 640px) {
  /* A BAR THAT STAYS PUT (31 Oct 2026, Asher on iPhone Chrome: "the
     buttons at the bottom of the relay jump up and down when selecting
     them"). On an iPhone, Safari and Chrome tuck their toolbars away once
     the page scrolls, and the first tap near the bottom of the screen
     brings them back - lifting this bar about half an inch and swallowing
     the tap - then the next page drops it again. So on a phone the page
     scrolls inside the body rather than the window: the browser has nothing
     of its own to scroll, keeps its toolbars where they are, and the bar
     never moves. */
  html { height: 100%; overflow: hidden; overscroll-behavior: none; }
  :root { --stick-t: 0px; }
  body { height: 100%; overflow-y: auto; overscroll-behavior-y: contain; -webkit-overflow-scrolling: touch;
         padding-bottom: calc(76px + var(--sa-b)); }
  nav.tabs { position: fixed; left: 0; right: 0; bottom: 0; z-index: 15; margin: 0; gap: 0;
             overflow: visible; border-bottom: 0; border-top: 1px solid var(--border); background: var(--bg);
             padding: 0 max(4px, var(--sa-r)) var(--sa-b) max(4px, var(--sa-l)); }
  nav.tabs a { flex: 1 1 0; min-width: 0; display: flex; flex-direction: column; align-items: center; gap: 3px;
               min-height: 56px; padding: 8px 2px 6px; font-size: 0.72rem; border-radius: 0;
               border-bottom: 0; border-top: 2px solid transparent; margin: -1px 0 0; }
  nav.tabs a[aria-current] { border-top-color: var(--primary); background: none; }
  nav.tabs svg { display: block; width: 22px; height: 22px; fill: none; stroke: currentColor; stroke-width: 1.8;
                 stroke-linecap: round; stroke-linejoin: round; }
  nav.tabs .dot { position: absolute; top: 6px; left: calc(50% + 8px); margin: 0; }
  /* "Following Sam" sits just above the bar instead of under it. */
  body .follow { bottom: calc(68px + var(--sa-b)); }
}
/* FLUSH AND STEADY ON A HOME-SCREEN ICON (1 Nov 2026, Asher, added to the
   home screen from Chrome on his iPhone: "It now has a chin under the tabs",
   then with the window scrolling again: "band is gone but the jumping is
   back"). Opened from its own icon, an iPhone reports the page as tall as the
   screen less the status bar (100%, innerHeight, dvh), while the screen it
   draws on is the full height (vh, lvh). So the page keeps scrolling inside
   the body, which keeps the bar still, and the page, the bar, the "Following"
   pill and the About sheet are measured from the top of the full screen
   instead of the bottom of the short one. Where the two heights agree this
   lands in exactly the same place as the phone rules above. */
@media (max-width: 640px) and (display-mode: standalone), (max-width: 640px) and (display-mode: fullscreen) {
  html { height: 100vh; height: 100lvh; }
  nav.tabs { bottom: auto; top: 100vh; top: 100lvh; transform: translateY(-100%); }
  body .follow { bottom: auto; top: calc(100vh - 68px - var(--sa-b));
                 top: calc(100lvh - 68px - var(--sa-b)); transform: translate(-50%, -100%); }
  .hcabout { bottom: auto; height: 100vh; height: 100lvh; }
}
/* A STEADY SWITCH BETWEEN PAGES (1 Nov 2026, Asher on his iPhone's
   home-screen icon: "it flickers when hitting each tab and the content above
   it flashes into place. can we make it more stable when navigating?").
   Each tab is its own page, so the phone blanked the screen while the next
   one loaded. Now the page being left stays on screen until the next one is
   ready, the bar is carried across as it is, and the new page takes the
   old one's place at once (a fade, tried first, only blended the old page
   into an empty one). A phone or browser too old for this simply loads
   pages as before. */
@view-transition { navigation: auto; }
nav.tabs { view-transition-name: hc-tabs; }
::view-transition-group(hc-tabs), ::view-transition-old(hc-tabs), ::view-transition-new(hc-tabs) { animation: none; }
::view-transition-old(root) { animation: none; }
::view-transition-new(root) { animation: none; }
/* ONE BAR ON THE HOME-SCREEN ICON (1 Nov 2026, Asher on his iPhone, after
   the pages above the bar stopped flashing: "the nav buttons continue to
   flicker when navigating to different pages"). Every tab is its own page,
   and the phone throws the whole screen away on each tap, bar included, and
   draws the next page's bar from scratch. However alike the two bars are,
   that hand-over is a redraw, and no rule on the bar can stop it. So opened
   from its icon, the club's pages run inside one page that holds the bar
   (appShellPage below): the bar is drawn once and stays, and only the page
   above it changes. Each page inside it (html.framed) hides its own bar and
   keeps room for the real one. In a browser tab nothing changes. */
html.framed nav.tabs { display: none; }
html.framed body { padding-bottom: calc(76px + var(--sa-b)); }
html.framed .hcabout .sheet { padding-bottom: calc(28px + 58px + var(--sa-b)); }
/* The Look sheet sits on the shell's bar, not under it (15 Nov 2026: its
   Done button was half hidden behind the bar). */
html.framed .hcthemes { padding-bottom: calc(58px + var(--sa-b)); }
html.hcleaving body { visibility: hidden; }
html.hcshell { height: 100vh; height: 100lvh; overflow: hidden; overscroll-behavior: none; }
html.hcshell body { height: 100%; margin: 0; padding: 0; overflow: hidden; }
.hcstage { position: fixed; left: 0; top: 0; width: 100%; height: 100vh; height: 100lvh; }
.hcstage iframe { position: absolute; left: 0; top: 0; width: 100%; height: 100%; border: 0; display: block;
                  background: var(--bg); z-index: 1; }
.hcstage iframe.hcnext { z-index: 0; }
/* LISTEN CARRIES ON ACROSS THE TABS (11 Nov 2026, Asher: "make the audio of
   the listen now on the relay continue if you move from tab to tab"). A Live
   page that is listening is kept, out of sight, while another tab is shown
   (hckept), and comes back when Live is tapped. In a phone's browser, where
   every tab is a page of its own, the Live page holds the bar itself while
   it listens (html.hcheld) and shows the other tabs in a frame over itself,
   as the home-screen icon's page does. */
.hcstage iframe.hckept { visibility: hidden; pointer-events: none; z-index: -1; }
html.hcheld body { overflow: hidden; }
html.hcheld .hcstage { height: 100%; z-index: 14; }
.hcprobe { position: fixed; left: 0; top: 0; width: 0; height: 0; visibility: hidden; pointer-events: none;
           padding: var(--sa-t) var(--sa-r) var(--sa-b) var(--sa-l); }
html.hcshell nav.tabs { position: fixed; left: 0; right: 0; bottom: auto; top: 100vh; top: 100lvh; transform: translateY(-100%);
                        z-index: 15; margin: 0; gap: 0; overflow: visible; border-bottom: 0; border-top: 1px solid var(--border);
                        background: var(--bg); padding: 0 max(4px, var(--sa-r)) var(--sa-b) max(4px, var(--sa-l)); }
html.hcshell nav.tabs a { flex: 1 1 0; min-width: 0; display: flex; flex-direction: column; align-items: center; gap: 3px;
                          min-height: 56px; padding: 8px 2px 6px; font-size: 0.72rem; border-radius: 0;
                          border-bottom: 0; border-top: 2px solid transparent; margin: -1px 0 0; }
html.hcshell nav.tabs a[aria-current] { border-top-color: var(--primary); background: none; }
html.hcshell nav.tabs svg { display: block; width: 22px; height: 22px; fill: none; stroke: currentColor; stroke-width: 1.8;
                            stroke-linecap: round; stroke-linejoin: round; }
html.hcshell nav.tabs .dot { position: absolute; top: 6px; left: calc(50% + 8px); margin: 0; }
html.hcshell nav.tabs a.lv[aria-current] .dot { display: none; }
.day { color: var(--accent); font-size: 0.78rem; letter-spacing: 0.08em; text-transform: uppercase;
       margin: 26px 0 10px; font-weight: 600; }
details {
  background: var(--surface); border: 1px solid var(--border); border-radius: 10px;
  margin-bottom: 10px; overflow: hidden;
}
details[open] { border-color: var(--primary); }
summary { padding: 14px 16px; cursor: pointer; list-style: none; display: flex;
          flex-wrap: wrap; gap: 4px 12px; align-items: baseline; }
summary::-webkit-details-marker { display: none; }
summary:hover { background: var(--row-alt); }
.title { font-weight: 600; }
.when, .winner { color: var(--muted); font-size: 0.85rem; }
.winner { margin-left: auto; }
/* Scrolls sideways rather than clipping: the live board carries whatever
   columns the club picked in the app, and six of them do not fit across a
   phone - the last one used to be cut off at the card's edge. */
.card { background: var(--surface); border: 1px solid var(--border); border-radius: 10px;
        overflow-x: auto; overflow-y: hidden; -webkit-overflow-scrolling: touch; margin-bottom: 14px; }
table { width: 100%; border-collapse: collapse; font-variant-numeric: tabular-nums; }
th, td { padding: 9px 16px; text-align: left; white-space: nowrap; }
thead th { color: var(--muted); font-size: 0.72rem; letter-spacing: 0.06em;
           text-transform: uppercase; font-weight: 600; border-top: 1px solid var(--border); }
.card thead th { border-top: none; }
tbody tr:nth-child(odd) { background: var(--row-alt); }
td.n, th.n { text-align: right; }
.sec { display: block; font-size: 0.75em; color: var(--muted); white-space: nowrap; }
td.pos { color: var(--muted); width: 2.5rem; }
tbody tr:first-child td.pos { color: var(--primary); font-weight: 700; }
td.e-good { color: var(--good); }
td.e-bad { color: var(--bad); }
td.e-highlight { color: var(--accent); font-weight: 600; }
.note { color: var(--muted); padding: 32px 0; text-align: center; }
.note.bad { color: var(--primary); }
footer { color: var(--muted); font-size: 0.78rem; margin-top: 32px; display: flex; flex-wrap: wrap;
         justify-content: space-between; gap: 6px 16px; border-top: 1px solid var(--border); padding-top: 14px; }
/* The club's links elsewhere, in the footer: quiet, in the accent colour
   the pages already use for "go somewhere else", and spaced to be tapped
   one at a time on a phone. */
footer .links { display: flex; flex-wrap: wrap; gap: 4px 16px; }
footer .links a { color: var(--accent); text-decoration: none; padding: 4px 0; }
footer .links a:hover { text-decoration: underline; }
/* The same links on the home page, as a row of pills - the one place a
   visitor is looking for "where else is this club". A finger tall. */
.social { display: flex; flex-wrap: wrap; gap: 8px; margin-bottom: 8px; }
.social a { display: inline-flex; align-items: center; min-height: 44px; padding: 10px 18px; border-radius: 999px;
            background: var(--surface); border: 1px solid var(--border); color: var(--text); text-decoration: none;
            font-size: 0.9rem; font-weight: 600; }
.social a:hover { border-color: var(--primary); color: var(--accent); }
/* The club's logo: a block of its own beside the club's name rather than
   an icon in the heading, big enough to recognise from across the pits and
   bigger again on a laptop or a TV. The file is a 384px (sometimes 256px)
   square, so at its largest it is still drawn from real pixels. */
.brand .logo { width: 96px; height: 96px; width: clamp(72px, 22vw, 180px); height: clamp(72px, 22vw, 180px);
               flex: none; object-fit: contain; border-radius: 14px; }
/* A plate only when the laptop says the logo would vanish on this page's
   background - a black logo on a black page. */
.brand .logo.plate { background: var(--logo-plate, #FFFFFF); padding: 8px; padding: clamp(6px, 1.8vw, 14px); }
.brand-text { flex: 1 1 220px; min-width: 0; }
/* With a logo (4 Nov 2026, Asher: "the logo should be upper left as far as
   it will look good. the club name and page title extends from just right
   of the logo all the way to the right with the byline below it right
   justified"). The logo sits in the top-left corner; the name takes all the
   width beside it, the byline under the name on the right, level with the
   logo's foot; and the page's summary runs the full width underneath both
   rather than in a narrow column. */
header:has(.brand) { padding-top: 8px; }
.brand { display: grid; grid-template-columns: auto minmax(0, 1fr); grid-template-rows: auto 1fr;
         column-gap: 14px; align-items: start; }
.brand .logo { grid-column: 1; grid-row: 1 / span 2; }
.brand .brand-text, .brand .hchead { display: contents; }
/* A little below the logo's top edge (4 Nov 2026, Asher: "bring the club
   name down a bit"). */
.brand h1 { grid-column: 2; grid-row: 1; line-height: 1.15; margin-top: clamp(8px, 3vw, 22px); }
/* The bug above the byline, both against the right edge (4 Nov 2026, Asher:
   "move byline below the live bug when race is going and right justify the
   bug"). They used to sit side by side, the bug to the byline's left. */
.brand .hcside { grid-column: 2; grid-row: 2; align-self: end; justify-self: end; flex-direction: column;
                 align-items: flex-end; gap: 4px; }
.brand .hcby { min-height: 0; }
.brand .sub { grid-column: 1 / -1; grid-row: 3; margin-top: 12px; }

/* Following a driver */
.nm { cursor: pointer; text-decoration: underline dotted transparent; text-underline-offset: 3px; }
.nm:hover { text-decoration-color: var(--muted); }
.follow { position: fixed; left: 50%; bottom: max(14px, var(--sa-b)); transform: translateX(-50%);
          display: flex; gap: 6px; align-items: center; max-width: calc(100% - 32px);
          background: var(--surface); color: var(--text); border: 1px solid var(--accent); border-radius: 999px;
          padding: 6px 6px 6px 16px; font-size: 0.85rem; box-shadow: 0 8px 28px rgba(0, 0, 0, 0.35); z-index: 10; }
.follow[hidden] { display: none; }
.follow b { color: var(--accent); }
.follow span { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.follow button { background: none; border: 0; color: var(--muted); font: inherit; font-size: 1.2rem;
                 line-height: 1; cursor: pointer; padding: 4px 10px; }
/* Share, beside Stop: a link that follows this driver (overlay plan 7.1). */
.fol-share { margin-top: 10px; }
/* Family links (overlay plan 7.1). */
.famlinks { padding: 14px 16px; }
.famlinks h3 { margin: 0 0 6px; }
.famrow { display: flex; gap: 8px; align-items: center; margin: 8px 0; flex-wrap: wrap; }
.famrow b { flex: 1 1 8rem; }
.famrow input { flex: 1 1 10rem; min-height: 44px; font: inherit; padding: 8px 10px; border-radius: 8px;
                border: 1px solid var(--border); background: var(--bg); color: var(--text); }
.famrace { padding: 12px 0; border-top: 1px solid var(--border); }
.famrace:first-child { border-top: 0; }
.famrace .big { font-size: 1.25rem; font-weight: 700; }
.famrace .sub { color: var(--muted); font-size: 0.9rem; }
.folbox { position: fixed; z-index: 40; left: 16px; right: 16px; top: calc(var(--sa-t) + 16px); margin: 0 auto; max-width: 30rem;
          background: var(--surface); color: var(--text); border: 1px solid var(--accent); border-radius: 14px; padding: 14px;
          box-shadow: 0 8px 28px rgba(0, 0, 0, 0.35); }
.folbox[hidden] { display: none; }
.folbox p { margin: 0 0 8px; }
.folbox input { display: block; width: 100%; font: inherit; font-size: 0.9rem; padding: 10px; border-radius: 8px;
                border: 1px solid var(--border); background: var(--bg); color: var(--text); }
.folbox button { margin-top: 10px; width: 100%; min-height: 44px; font: inherit; font-weight: 700; color: var(--text);
                 background: none; border: 1px solid var(--border); border-radius: 10px; cursor: pointer; }
.fol-share .fshare { background: none; font-family: inherit; cursor: pointer; width: 100%; min-height: 44px; }
.follow .fshare, .you .fshare, .fol-share .fshare { font-size: 0.8rem; font-weight: 700; letter-spacing: 0.04em; color: var(--accent);
                               border: 1px solid var(--accent); border-radius: 999px; padding: 6px 12px; min-height: 32px; }
.you .fshare { margin-left: auto; background: none; font-family: inherit; cursor: pointer; }
/* In-app alerts as a banner (12 Nov 2026): the club's colours, dropping in
   from the top like the phone's own notifications - see alertNow. */
.hc-banner { position: fixed; z-index: 30; left: max(10px, env(safe-area-inset-left, 0px)); right: max(10px, env(safe-area-inset-right, 0px));
  top: max(10px, var(--sa-t, 0px)); margin: 0 auto; max-width: 34rem; display: grid; gap: 2px; cursor: pointer;
  padding: 12px 16px 12px 14px; border-radius: 16px; color: var(--text);
  background: color-mix(in srgb, var(--primary) 18%, var(--surface));
  border: 1px solid color-mix(in srgb, var(--primary) 45%, transparent); border-left: 5px solid var(--accent);
  box-shadow: 0 10px 30px rgba(0, 0, 0, 0.4); transform: translateY(calc(-100% - 40px)); transition: transform 0.28s ease; }
.hc-banner.on { transform: none; }
.hc-banner b { font-size: 1rem; }
.hc-banner span { font-size: 0.9rem; color: var(--muted); }
.hc-banner span:first-of-type { color: var(--text); }
@media (prefers-reduced-motion: reduce) { .hc-banner { transition: none; } }
.toast { position: fixed; left: 50%; top: max(14px, var(--sa-t)); transform: translateX(-50%);
         border-radius: 10px; padding: 10px 16px; font-size: 0.9rem;
         font-weight: 600; z-index: 20; max-width: calc(100% - 32px); box-shadow: 0 8px 28px rgba(0, 0, 0, 0.35);
         /* In the club's colours like the alert banner (12 Nov 2026), not
            inverted: the page's surface tinted by its primary, an accent edge. */
         color: var(--text); background: color-mix(in srgb, var(--primary) 18%, var(--surface));
         border: 1px solid color-mix(in srgb, var(--primary) 45%, transparent); border-left: 4px solid var(--accent); }

/* Check-in */
.solo { text-align: center; background: var(--surface); border: 1px solid var(--border); border-radius: 16px;
        padding: 28px 20px; }
.solo h2 { margin: 14px 0 4px; font-size: 1.6rem; }
/* The driver's own entry on their check-in card (12 Nov 2026, setup plan step 8). */
.solo .fee { margin: 10px 0 0; font-weight: 700; color: var(--warn); }
.solo .fee.ok { color: var(--good); }
.av { width: 44px; height: 44px; border-radius: 50%; object-fit: cover; flex: none; }
.av.big { width: 128px; height: 128px; font-size: 2.8rem; }
.av.ini { display: inline-flex; align-items: center; justify-content: center; background: var(--primary);
          color: var(--on-primary, #FFFFFF); font-weight: 700; }
.go { display: block; width: 100%; max-width: 360px; margin: 22px auto 8px; padding: 16px; font: inherit;
      font-size: 1.15rem; font-weight: 700; border-radius: 12px; border: 0; background: var(--primary);
      color: var(--on-primary, #FFFFFF); cursor: pointer; }
.go.on { background: var(--good); color: var(--bg); }
.go:disabled { opacity: 0.6; }
/* A second button under the first: the same size to tap, visibly not the
   main thing to do. */
.go.quiet { background: var(--surface); color: var(--text); border: 1px solid var(--border);
            font-size: 1rem; font-weight: 600; margin-top: 10px; }
.pin { display: grid; gap: 12px; max-width: 360px; margin: 8px auto; text-align: center; }
.pin label { font-weight: 600; }
.pin input { font: inherit; font-size: 1.6rem; letter-spacing: 0.3em; text-align: center; padding: 12px;
             border-radius: 12px; border: 1px solid var(--border); background: var(--surface); color: var(--text); }
.pin .go { margin: 0 auto; }
.tally { display: flex; align-items: baseline; gap: 10px; margin: 0 0 12px; }
.tally b { font-size: 1.6rem; font-variant-numeric: tabular-nums; }
.bar { height: 6px; background: var(--border); border-radius: 999px; overflow: hidden; margin-bottom: 16px; }
.bar i { display: block; height: 100%; background: var(--good); transition: width 0.4s; }
.ci-row { display: flex; gap: 12px; align-items: center; width: 100%; text-align: left; background: var(--surface);
          color: var(--text); border: 1px solid var(--border); border-radius: 12px; padding: 10px 14px;
          margin-bottom: 8px; font: inherit; cursor: pointer; }
.ci-row.on { border-color: var(--good); }
.ci-row .who { flex: 1; min-width: 0; }
.ci-row .who b { display: block; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.ci-row .who span { color: var(--muted); font-size: 0.85rem; }
.tick { font-size: 0.78rem; font-weight: 700; color: var(--muted); white-space: nowrap; text-transform: uppercase;
        letter-spacing: 0.05em; }
.ci-row.on .tick { color: var(--good); }

/* Sign-up. The check-in page's card and big button, with a form a finger
   can fill in: every field full width and at least 48px tall, and 16px text
   so a phone does not zoom in on the one being typed in. */
.su { display: grid; gap: 16px; max-width: 460px; margin: 0 auto; }
.su .f { display: grid; gap: 6px; font-weight: 600; }
/* 17 Oct 2026, Bug Hunt 8, A21-3: the display above beats the browser's own
   [hidden] rule, so the transponder row showed whatever was picked. */
.su .f[hidden] { display: none; }
.su input:not([type=radio]):not([type=checkbox]), .su select {
  width: 100%; min-height: 48px; margin: 0; padding: 12px; font: inherit; font-size: 1rem; font-weight: 400;
  border-radius: 10px; border: 1px solid var(--border); background: var(--surface); color: var(--text); }
.su fieldset { display: grid; gap: 10px; margin: 0; padding: 10px 14px 14px; border: 1px solid var(--border);
               border-radius: 10px; }
.su legend { font-weight: 600; padding: 0 6px; }
.su .opt, .su .chk { display: flex; gap: 10px; align-items: flex-start; font-weight: 400; cursor: pointer; }
.su .opt input, .su .chk input { flex: none; width: 20px; height: 20px; margin: 2px 0 0; accent-color: var(--primary); }
.su .hint { color: var(--muted); font-size: 0.85rem; font-weight: 400; }
.su .go { margin: 4px auto 0; }
.su .note { padding: 0; }
a.go { text-align: center; text-decoration: none; }
.facts { max-width: 360px; margin: 18px auto 0; text-align: left; }
.facts li { padding: 8px 0; }
.facts .when { flex: 0 0 5.5rem; }
/* A driver's own night: their evening as the timing desk recorded it, one
   fact to a line, ruled rather than bulleted. Held to a reading width
   rather than the page's, because these are sentences and a line of prose
   the width of a laptop is a line nobody finishes. */
.night { list-style: none; max-width: 42rem; margin: 18px auto 0; padding: 0; text-align: left; }
.night li { padding: 11px 2px; border-top: 1px solid var(--border); }
.night li:first-child { border-top: 0; }
#nt h2, #nh h2 { margin: 0 0 2px; font-size: 1.3rem; }
#nt .sub, #nh .sub { margin-bottom: 4px; }
#nh:not(:empty) { margin: 0 auto 8px; max-width: 42rem; }
/* A driver's evening as it happens (22 Oct 2026, driver experience): the
   live card on top of their night page - next race, marshal duty, check-in
   and their transponder - and, under the night's facts, one card per race
   with its lap chart. Held to the same reading width as the facts. */
.lc, .rc, .pg, .rch, .guide { max-width: 42rem; margin: 0 auto 14px; text-align: left; }
.lc { background: var(--surface); border: 1px solid var(--border); border-left: 6px solid var(--muted);
      border-radius: 12px; padding: 16px 18px; }
.lc.next { border-left-color: var(--accent); }
.lc.staged { border-left-color: var(--good); }
.lc h3, #nx h3 { margin: 0 0 6px; font-size: 1rem; }
.lc-big { font-size: 1.35rem; font-weight: 700; }
.lc.staged .lc-big { color: var(--good); }
.lc.next .lc-big { color: var(--accent); }
.lc-eta { font-variant-numeric: tabular-nums; color: var(--accent); font-weight: 600; }
.lc-part { border-top: 1px solid var(--border); margin-top: 14px; padding-top: 12px; }
.lc-go { display: flex; flex-wrap: wrap; gap: 6px 18px; margin: 10px 0 0; }
.lc .go { margin: 12px 0 4px; max-width: none; }
/* Lap times in my ear on their own night (29 Oct 2026). */
.nt-short { display: inline-flex; align-items: center; gap: 8px; margin: 4px 0; font-size: 0.95rem; }
.lc-check { margin-top: 8px; font-weight: 600; }
.lc-check.seen { color: var(--good); }
.lc-check.missed { color: var(--bad); }
/* Marshals from their phones and the entry fee (12 Nov 2026, setup plan step 8). */
.lc-check.ok, .lc-askedcover.ok, .lc-entry.ok { color: var(--good); }
.lc-askedcover.no, .lc-entry.owing { color: var(--warn); }
.lc-marshal { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; margin-top: 8px; }
.lc-cover summary { cursor: pointer; min-height: 44px; display: flex; align-items: center; font-weight: 600; }
.lc-cover select { min-height: 44px; margin: 0 8px 8px 0; max-width: 100%; }
.lc-coverask { border: 2px solid var(--primary); border-radius: 12px; padding: 10px 12px; }
.lc-coverask .acts { display: flex; flex-wrap: wrap; gap: 8px; margin-top: 8px; }
.lc-entry { font-weight: 700; }
#nx { max-width: 42rem; margin: 18px auto 0; text-align: left; }
#nx h3 { margin: 22px 0 8px; }
.rc { background: var(--surface); border: 1px solid var(--border); border-radius: 12px; padding: 12px 14px; }
.rc-top { display: flex; flex-wrap: wrap; gap: 4px 12px; align-items: baseline; }
.rc-facts { color: var(--muted); font-size: 0.9rem; }
.rc-pen { list-style: none; margin: 8px 0 0; padding: 0; font-size: 0.9rem; color: var(--bad); }
.rc-pen li { padding: 2px 0; }
/* A race's own lines (11 Nov 2026): good news, in the good colour. */
.rc-lines { list-style: none; margin: 6px 0 0; padding: 0; font-size: 0.9rem; color: var(--good); }
.rc-lines li { padding: 2px 0; }
.rc-lines li::before { content: "\\2605  "; }
/* Heat results as LiveRC lays them out (28 Oct 2026): one tbody per
   driver, so View laps opens under its own row and the stripes and the
   winner's colour still go by driver, not by table row. */
.tw { overflow-x: auto; -webkit-overflow-scrolling: touch; }
.len { color: var(--muted); font-size: 0.85rem; margin: 0; padding: 0 16px 6px; }
table.res tbody.drv tr { background: none; }
table.res tbody.drv:nth-of-type(odd) tr { background: var(--row-alt); }
table.res tbody.drv td.pos { color: var(--muted); font-weight: 400; }
table.res tbody.drv:first-of-type tr:first-child td.pos { color: var(--primary); font-weight: 700; }
table.res tr.lxr td { padding-top: 0; white-space: normal; }
table.res tbody.dns td { color: var(--muted); }
details.lx { background: none; border: none; border-radius: 0; margin: 0; overflow: visible; }
details.lx > summary { padding: 0 0 6px; color: var(--accent); font-size: 0.85rem; display: inline-block; }
details.lx[open] > summary { color: var(--text); }
.lxp, .nlx { padding: 4px 0 10px; }
.lxs { display: grid; grid-template-columns: repeat(auto-fill, minmax(8.5rem, 1fr)); gap: 8px 14px; margin: 4px 0 12px; }
.lxs div { margin: 0; }
.lxs dt { color: var(--muted); font-size: 0.75rem; }
.lxs dd { margin: 0; font-variant-numeric: tabular-nums; font-weight: 600; }
table.lxt { width: auto; min-width: 16rem; }
table.lxt th, table.lxt td { padding: 4px 12px; }
table.lxt tbody tr { background: none; }
table.lxt tbody tr:nth-child(odd) { background: var(--row-alt); }
table.lxt tr.best td { background: var(--good); color: var(--bg); font-weight: 700; }
/* An open race's Lap times fill the card (4 Nov 2026, Asher: "Lap times
   should fill the width of the page"). */
.rc table.lxt { width: 100%; }
.posfig { margin: 8px 16px 16px; }
.posfig figcaption { color: var(--muted); font-size: 0.78rem; letter-spacing: 0.06em; text-transform: uppercase; font-weight: 600; margin-bottom: 4px; }
.posg { display: block; width: 100%; height: auto; }
.posg .grid { stroke: var(--border); stroke-width: 1; }
.posg .ax { fill: var(--muted); font-size: 12px; }
.posg polyline { stroke: var(--c); stroke-width: 2.5; fill: none; stroke-linejoin: round; }
.posg circle { fill: var(--surface); stroke: var(--c); stroke-width: 2; }
.posk { list-style: none; margin: 6px 0 0; padding: 0; display: flex; flex-wrap: wrap; gap: 4px 14px; font-size: 0.85rem; }
.posk .sw { display: inline-block; width: 0.8em; height: 0.8em; border-radius: 2px; background: var(--c); margin-right: 6px; vertical-align: -1px; }
/* The race card's charts, as LiveRC's lap-by-lap position graph (4 Nov
   2026, Asher): each in a panel with its title in a band across the top, a
   framed plot with a grid both ways, the axes numbered and titled, and a
   ringed dot on every lap - the best lap filled green. */
.lapfig { margin: 10px 0 0; border: 1px solid var(--border); border-radius: 10px; overflow: hidden; background: var(--bg); }
.lapfig > .ttl { padding: 8px 12px; border-bottom: 1px solid var(--border); background: var(--surface);
                 font-weight: 600; font-size: 0.9rem; }
.lapfig > .cap { margin: 0; padding: 0 12px 10px; }
.pgchart { display: block; width: 100%; height: auto; margin: 8px 0 2px; }
.cap { color: var(--muted); font-size: 0.78rem; }
.pgchart rect { fill: var(--border); }
.pgchart rect.tonight { fill: var(--primary); }
.pgchart text { fill: var(--muted); font-size: 11px; text-anchor: middle; }
.pgchart text.t { fill: var(--text); }
.pg-since { font-weight: 600; margin: 4px 0 0; }
/* A second transponder raced as a car of its own (22 Oct 2026): each car
   gets a section of its own on the one night, headed with which car it was,
   and nothing is added up across them. */
.car { border-top: 2px solid var(--border); margin-top: 22px; padding-top: 2px; }
#nx .car-h { margin: 14px 0 6px; font-size: 1.1rem; }
.car h4 { margin: 16px 0 8px; font-size: 0.95rem; }
.clip { margin: 10px 0 4px; }
.clip audio { display: block; width: 100%; margin: 6px 0; }
.clip a { color: var(--accent); font-size: 0.9rem; }
.guide { overflow: hidden; }
.guide summary { font-weight: 600; }
.guide dl { margin: 0; padding: 4px 16px 14px; }
.guide dt { font-weight: 600; margin-top: 10px; }
.guide dd { margin: 2px 0 0; color: var(--muted); }
/* The club's own line breaks, as typed in the app (7 Nov 2026) - the guide
   and Club updates alike. */
.guide dd { white-space: pre-line; overflow-wrap: anywhere; }
/* A part with no heading starts apart from the one before it. */
.guide dd + dd { margin-top: 10px; }
.guide .gdone { display: block; margin: 0 auto 4px; }
/* Home's slim banner (6 Nov 2026): flag, two lines, a chevron that turns. */
.guide summary.gbar { flex-wrap: nowrap; align-items: center; gap: 12px; min-height: 44px; padding: 10px 16px; font-weight: 400; }
.gbar .gico, .gbar .gchev { flex: none; display: flex; }
.gbar svg { width: 22px; height: 22px; fill: none; stroke: currentColor; stroke-width: 1.8; stroke-linecap: round; stroke-linejoin: round; }
.gbar .gico { color: var(--primary); }
.gbar .gtx { flex: 1; min-width: 0; display: flex; flex-direction: column; }
.gbar .gtx b { font-weight: 600; }
.gbar .gsub { color: var(--muted); font-size: 0.85rem; }
.gbar .gchev { color: var(--muted); transition: transform 0.2s; }
.guide[open] .gbar .gchev { transform: rotate(180deg); }
.guide[open] .gbar { border-bottom: 1px solid var(--border); }
@media (prefers-reduced-motion: reduce) { .gbar .gchev { transition: none; } }
/* Club updates (4 Nov 2026): the guide's look - and since 7 Nov 2026
   folded as Home's guide is, a slim strip that opens to the news. */
.guide.updates .gdone { margin: 0 auto 14px; }
/* The results page's penalty chip: numbers only, never the reason. */
.chip { display: inline-block; margin-left: 6px; padding: 0 6px; border-radius: 999px; font-size: 0.72rem;
        font-weight: 700; color: var(--bad); border: 1px solid var(--bad); vertical-align: 1px; }
#nextup .row b { color: var(--accent); }
/* Asking the desk from the night page (22 Oct 2026, driver experience,
   RP2): their details, their pack, "Something wrong?" under each race and
   how each request is getting on. The sign-up form's fields, in a card. */
.yd { max-width: 42rem; margin: 18px auto 14px; text-align: left; background: var(--surface);
      border: 1px solid var(--border); border-radius: 12px; padding: 16px 18px; }
.yd h3 { margin: 0 0 6px; font-size: 1rem; }
.yd h4 { margin: 22px 0 8px; font-size: 0.95rem; }
.yd .su { max-width: none; }
/* Your details as a profile (6 Nov 2026), in the sheet's four groups
   since 15 Nov 2026: what is on file, a line each. */
.yd-top { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 8px; margin-bottom: 2px; }
.yd-top h3 { margin: 0; }
.yd-pin { display: inline-flex; align-items: center; min-height: 36px; padding: 0 4px 0 12px; border-radius: 999px; font-size: 0.85rem;
  font-weight: 600; border: 1px solid var(--border); color: var(--muted); }
.yd-pin.on { background: var(--tonal); color: var(--on-tonal); border-color: transparent; }
.yd-pin-b { font: inherit; font-weight: 700; color: inherit; background: none; border: 0; min-height: 44px; padding: 0 10px 0 2px; cursor: pointer; text-decoration: underline; text-underline-offset: 3px; }
.yd-pin:not(.on) .yd-pin-b { padding-left: 0; text-decoration: none; color: var(--accent); }
.yd-pin-b:focus-visible { outline: 3px solid var(--ring); outline-offset: 2px; border-radius: 8px; }
.yd-sum { margin: 4px 0 0; display: grid; }
.yd-grp { border-top: 1px solid var(--border); padding: 10px 0 6px; }
.yd-grp:first-child { border-top: 0; }
.yd .yd-grp h4 { margin: 0 0 4px; font-size: 0.75rem; font-weight: 700; letter-spacing: 0.06em; text-transform: uppercase; color: var(--muted); }
.yd-sum dl { margin: 0; display: grid; }
.yd-sum dl div { display: grid; grid-template-columns: 6.5rem minmax(0, 1fr); gap: 10px; padding: 5px 0; align-items: baseline; }
.yd-sum dt { color: var(--muted); font-size: 0.85rem; }
.yd-sum dd { margin: 0; font-weight: 600; overflow-wrap: anywhere; }
.yd-sum dd.none { color: var(--muted); font-weight: 400; }
.yd .tag, .yd-sheet .tag { display: inline-block; margin-left: 6px; padding: 1px 7px; border-radius: 6px; font-size: 0.72rem; font-weight: 700;
  vertical-align: 1px; }
.tag.wait { background: color-mix(in srgb, var(--warn) 20%, transparent); color: var(--warn); }
.tag.desk { background: var(--row-alt); color: var(--muted); border: 1px solid var(--border); }
.yd .go.yd-ask { margin: 14px auto 6px; }
.yd .yd-foot { text-align: center; margin: 0; }
/* The tabbed sheet (15 Nov 2026, B of plans/me-details-mockups.html). */
.yd-sheet { display: grid; gap: 12px; }
.yd-sheet .su { max-width: none; margin: 0; }
.yd-head { display: flex; align-items: center; justify-content: space-between; gap: 8px; }
.yd-x { width: 44px; height: 44px; flex: none; border: 0; border-radius: 12px; background: none; color: var(--muted); font: inherit;
  font-size: 1.7rem; line-height: 1; cursor: pointer; }
.yd-x:focus-visible, .yd-tab:focus-visible, .yd-play:focus-visible { outline: 3px solid var(--ring); outline-offset: 2px; }
.yd-lead { margin: 0; }
.yd-tabs { display: grid; grid-auto-flow: column; grid-auto-columns: 1fr; gap: 3px; padding: 3px; border-radius: 13px;
  background: var(--row-alt); border: 1px solid var(--border); position: sticky; top: -10px; z-index: 1; }
.yd-tab { position: relative; min-height: 44px; border: 0; border-radius: 10px; background: none; color: var(--muted); font: inherit;
  font-size: 0.9rem; font-weight: 600; cursor: pointer; padding: 0 4px; }
.yd-tab.on { background: var(--tonal); color: var(--text); font-weight: 700; }
.yd-tab.dirty::after { content: ""; position: absolute; top: 7px; right: 8px; width: 7px; height: 7px; border-radius: 50%; background: var(--primary); }
.yd-pane { gap: 14px; }
.yd-pane[hidden] { display: none !important; }
.yd-pane p.when { margin: 0; }
.yd-sheet .f .lr { display: flex; justify-content: space-between; align-items: baseline; gap: 8px; }
.yd-sheet .f .c { color: var(--muted); font-size: 0.8rem; font-weight: 400; font-variant-numeric: tabular-nums; white-space: nowrap; }
.yd-sheet textarea { width: 100%; min-height: 76px; margin: 0; padding: 12px; font: inherit; font-size: 1rem; font-weight: 400; resize: vertical;
  border-radius: 10px; border: 1px solid var(--border); background: var(--surface); color: var(--text); }
.yd-sheet input:not([type=radio]):not([type=checkbox]), .yd-sheet select, .yd-sheet textarea { background: var(--bg); }
.yd-sheet .f .hint { margin-top: -2px; }
.yd-pinbox { letter-spacing: 0.4em; text-align: center; font-size: 1.2rem !important; }
.vh { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); white-space: nowrap; }
.yd-lock { display: flex; flex-wrap: wrap; align-items: center; gap: 4px 10px; padding: 11px 12px; border-radius: 12px;
  background: var(--row-alt); border: 1px dashed var(--border); }
.yd-lock .k { color: var(--muted); font-size: 0.85rem; min-width: 4.5rem; }
.yd-lock .v { font-weight: 600; flex: 1; min-width: 0; overflow-wrap: anywhere; }
.yd-lock .tag { margin-left: 0; }
.yd-sw { display: flex; align-items: center; gap: 12px; min-height: 56px; padding: 10px 12px; border-radius: 14px;
  background: var(--tonal); color: var(--text); cursor: pointer; font-weight: 400; }
.yd-sw .w { flex: 1; min-width: 0; }
.yd-sw small { display: block; color: var(--muted); font-size: 0.8rem; margin-top: 1px; }
.yd-sw .tog input { appearance: none; -webkit-appearance: none; flex: none; width: 48px; height: 28px; margin: 0; border-radius: 999px;
  background: var(--border); position: relative; cursor: pointer; transition: background 0.15s; }
.yd-sw .tog input::after { content: ""; position: absolute; top: 3px; left: 3px; width: 22px; height: 22px; border-radius: 50%;
  background: var(--text); transition: left 0.15s; }
.yd-sw .tog input:checked { background: var(--primary); }
.yd-sw .tog input:checked::after { left: 23px; background: var(--on-primary); }
.yd-sw .tog input:focus-visible { outline: 3px solid var(--ring); outline-offset: 2px; }
.yd-sw .tog input:disabled { cursor: default; }
.yd-sw:has(.tog input:disabled:not(:checked)) { opacity: 0.6; cursor: default; }
.yd-sw.fixed { background: var(--row-alt); border: 1px dashed var(--border); cursor: default; }
.yd-sw .tog { display: flex; flex: none; }
.yd-sw.fixed .tog input:checked { background: color-mix(in srgb, var(--primary) 45%, var(--border)); }
@media (prefers-reduced-motion: reduce) { .yd-sw .tog input, .yd-sw .tog input::after { transition: none; } }
.yd-role { display: grid; gap: 12px; padding: 12px; border-radius: 14px; border: 1px solid var(--border); background: var(--row-alt); }
.yd .yd-role h4, .yd-sheet .yd-role h4 { margin: 0; font-size: 1rem; }
.yd-vrow { display: flex; gap: 8px; align-items: flex-end; }
.yd-vrow .f { flex: 1; min-width: 0; }
.yd-play { flex: none; width: 48px; height: 48px; border: 0; border-radius: 12px; background: var(--tonal); color: var(--on-tonal);
  font-size: 0; cursor: pointer; display: grid; place-items: center; }
.yd-play::before { content: ""; width: 0; height: 0; border-style: solid; border-width: 8px 0 8px 13px;
  border-color: transparent transparent transparent currentColor; margin-left: 3px; }
.yd-play[hidden] { display: none; }
.yd-sheet h4.yd-sub { margin: 6px 0 0; font-size: 0.75rem; font-weight: 700; letter-spacing: 0.06em; text-transform: uppercase; color: var(--muted); }
.yd-note, .yd-consent { margin: 0; padding: 10px 12px; border-radius: 12px; background: var(--row-alt); color: var(--muted); font-size: 0.85rem; }
.yd-note { border: 1px dashed var(--border); }
.yd-bar { display: grid; gap: 8px; padding: 12px 0 4px; border-top: 1px solid var(--border); background: var(--surface); }
.yd-bar .chk { min-height: 44px; align-items: center; }
.yd-bar .yd-said { margin: 0; text-align: center; font-size: 0.95rem; font-weight: 600; min-height: 1.3em; }
/* Sent, and nothing new to send: Send says so and rests until the next change. */
.yd-bar .go.sent, .yd-bar .go.sent:disabled { background: var(--good); color: var(--bg); opacity: 1; cursor: default; }
/* Held at the foot of Me's sheet as it scrolls, clear of the one bar when
   Me runs inside it. The sheet's own foot padding is 22px. */
.me-sheet .yd-bar { position: sticky; bottom: calc(-22px - env(safe-area-inset-bottom, 0px)); z-index: 1; margin: 0 -16px;
  padding: 12px 16px calc(12px + env(safe-area-inset-bottom, 0px)); }
html.framed .me-sheet .yd-bar { bottom: -22px; padding-bottom: 12px; }
/* The same height on every tab, Send at its foot even on a short one. */
.me-sheet .in:has(#yd-sheet) { height: 84%; grid-template-rows: auto 1fr; }
#me-sheet-body:has(#yd-sheet) { display: flex; flex-direction: column; gap: 6px; }
#yd-sheet { flex: 1 0 auto; display: flex; flex-direction: column; gap: 12px; }
#yd-sheet > .yd-bar { margin-top: auto; }
.yd-change { margin-top: 18px; background: none; border: none; }
.yd-change > summary { color: var(--accent); padding: 6px 0; }
/* My Night laid out to be found (28 Oct 2026, asked for by Asher): a jump
   bar that stays at the top, the night at a glance, the races as a short
   list with one open at a time and its lap stats, lap times and lap chart
   on tabs, and the driver score beside the report card. Thumb-sized rows
   for a phone in the pits; the lap table scrolls in its own box. */
#nj { position: sticky; top: calc(var(--stick-t) + var(--owe-h, 0px)); z-index: 3; background: var(--bg); margin: 8px -16px 0; padding: 0 16px; }
.jump { display: flex; gap: 6px; overflow-x: auto; padding: 8px 0; max-width: 42rem; margin: 0 auto;
        scrollbar-width: none; }
.jump::-webkit-scrollbar { display: none; }
.jump .jb { flex: none; font: inherit; font-size: 0.95rem; font-weight: 600; color: var(--text); background: var(--surface);
            border: 1px solid var(--border); border-radius: 12px; padding: 10px 14px; min-height: 46px; cursor: pointer; }
.glance { display: grid; grid-template-columns: repeat(auto-fit, minmax(7.5rem, 1fr)); gap: 8px; max-width: 42rem;
          margin: 14px auto 0; text-align: left; }
.gl { background: var(--surface); border: 1px solid var(--border); border-radius: 12px; padding: 10px 12px; }
.gl-k { display: block; color: var(--muted); font-size: 0.75rem; }
.gl b { display: block; font-size: 1.35rem; font-variant-numeric: tabular-nums; }
.gl-s { display: block; color: var(--muted); font-size: 0.8rem; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.car .glance { margin-top: 6px; }
.nsec { scroll-margin-top: 60px; }
.car, #n-prog { scroll-margin-top: 60px; }
/* Rearrange cards (4 Nov 2026, asked for by Asher): each card gets an Up
   and Down bar, outlined so it is plain which card the buttons move. */
.moving { outline: 2px dashed var(--accent); outline-offset: 6px; border-radius: 12px; margin: 0 0 10px; }
.mv { display: flex; align-items: center; gap: 8px; margin: 26px 0 12px; }
.mv-n { flex: 1; font-weight: 700; color: var(--accent); }
.jump .jb-mv { color: var(--accent); border-color: var(--accent); }
.jump .jb-mv.on { color: var(--bg); background: var(--accent); }
#lv, #ea { scroll-margin-top: 60px; }
.mvb, .mvgo { font: inherit; font-size: 0.95rem; font-weight: 600; color: var(--text); background: var(--surface);
              border: 1px solid var(--border); border-radius: 12px; padding: 8px 14px; min-height: 44px; cursor: pointer; }
.mvb:disabled { opacity: 0.4; cursor: default; }
.mvfoot { display: flex; flex-wrap: wrap; gap: 8px; justify-content: center; margin: 22px 0 0; }
.pick { display: flex; flex-wrap: wrap; gap: 6px; margin: 0 0 10px; }
.pick .pk { font: inherit; font-size: 0.8rem; color: var(--muted); background: none; border: 1px solid var(--border);
            border-radius: 999px; padding: 4px 12px; min-height: 40px; cursor: pointer; }
.pick .pk.on { color: var(--bg); background: var(--accent); border-color: var(--accent); font-weight: 600; }
.rlist { list-style: none; margin: 0; padding: 0; }
/* Demo races and practice runs on the night (3 Nov 2026, asked for by
   Asher): a quiet chip on the row, and one tick box to hide them all. */
.chip.kind { color: var(--muted); border-color: var(--border); }
.hidek { display: flex; align-items: center; gap: 10px; min-height: 44px; margin: 0 0 8px; color: var(--muted);
         font-size: 0.9rem; cursor: pointer; }
.hidek input { width: 22px; height: 22px; margin: 0; accent-color: var(--accent); }
.rrow { border: 1px solid var(--border); border-radius: 12px; margin: 0 0 8px; background: var(--surface); overflow: hidden; }
.rbtn { display: grid; grid-template-columns: 1fr auto; grid-template-areas: "name val" "fin val"; gap: 0 12px;
        width: 100%; min-height: 56px; padding: 10px 14px; font: inherit; color: var(--text); background: none;
        border: 0; text-align: left; cursor: pointer; }
.rname { grid-area: name; }
.rname .when { margin-left: 8px; }
.rfin { grid-area: fin; color: var(--muted); font-size: 0.9rem; }
.rval { grid-area: val; align-self: center; font-variant-numeric: tabular-nums; font-weight: 600; }
.rval.top { color: var(--good); }
.rrow.open { border-color: var(--accent); }
.rrow .rc { border: 0; border-top: 1px solid var(--border); border-radius: 0; margin: 0; }
.rtabs { display: flex; gap: 8px; margin: 12px 0 10px; flex-wrap: wrap; }
.rtab { flex: 1 1 auto; font: inherit; font-size: 0.95rem; font-weight: 600; color: var(--text); background: var(--bg);
        border: 1px solid var(--border); border-radius: 12px; padding: 10px 14px; min-height: 46px; cursor: pointer; }
.rtab.on { color: var(--on-primary, #FFFFFF); background: var(--primary); border-color: var(--primary); }
.sc-big b { font-size: 2rem; font-variant-numeric: tabular-nums; }
.sc-big span { color: var(--muted); }
.scbars { list-style: none; margin: 10px 0 6px; padding: 0; }
.scbars li { display: grid; grid-template-columns: minmax(5rem, 9rem) 1fr 3rem; gap: 10px; align-items: center; padding: 3px 0; }
.sc-n { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; font-size: 0.9rem; }
.sc-bar { height: 10px; background: var(--border); border-radius: 5px; overflow: hidden; }
.sc-fill { display: block; height: 100%; background: var(--primary); }
.sc-v { text-align: right; font-variant-numeric: tabular-nums; font-size: 0.9rem; }
.you-l { margin: 8px 0 0; }
.you-l b { display: block; }
.newbie { border-left-color: var(--primary); }
.newbie-join { margin: 10px 0 0; }
.trk { display: flex; gap: 12px; align-items: center; padding: 10px 12px; margin: 0 0 8px; color: var(--text);
       text-decoration: none; background: var(--surface); border: 1px solid var(--border); border-radius: 12px; }
.trk:hover { border-color: var(--primary); }
.trk-img { width: 64px; height: 48px; object-fit: cover; border-radius: 8px; flex: none; }
.trk-t { min-width: 0; }
.trk-s { display: block; color: var(--muted); font-size: 0.85rem; }
#tracks-h { scroll-margin-top: calc(16px + var(--sa-t)); }
/* Our tracks on Home as a card (5 Nov 2026, Asher: "do something with our
   tracks and lap records. it looks off"): each layout a row - picture or
   track mark, name, and the lap record on the right in big figures. */
.trkcard[hidden] { display: none; }
.trkcard .trk { margin: 0; padding: 10px 2px; background: none; border: 0; border-radius: 0; border-top: 1px solid var(--border); }
.trkcard .trk:first-child { border-top: 0; padding-top: 2px; }
.trkcard .trk-img { width: 56px; height: 56px; border-radius: 12px; }
.trk-mark { display: grid; place-items: center; background: var(--tonal, var(--row-alt)); color: var(--on-tonal, var(--primary)); }
.trk-mark svg { width: 28px; height: 28px; fill: none; stroke: currentColor; stroke-width: 1.8; stroke-linecap: round; stroke-linejoin: round; }
.trkcard .trk-t { flex: 1; display: flex; flex-direction: column; align-items: flex-start; gap: 3px; }
.trkcard .trk-t b { font-size: 1.05rem; overflow-wrap: anywhere; }
.trkcard .pill { font-size: 0.65rem; }
.trk-rec { display: flex; flex-direction: column; align-items: flex-end; text-align: right; flex: none; max-width: 45%; }
.trk-k { color: var(--muted); font-size: 0.68rem; font-weight: 700; letter-spacing: 0.1em; text-transform: uppercase; }
.trk-rec b { font-family: "Barlow Condensed", "Arial Narrow", "Roboto Condensed", sans-serif; font-stretch: condensed;
             font-size: 1.6rem; font-weight: 800; line-height: 1.05; font-variant-numeric: tabular-nums; color: var(--accent); }
.trk-who { color: var(--muted); font-size: 0.82rem; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; max-width: 100%; }
.trk-rec.none .trk-who { font-style: italic; }
/* Home's onward links as outline buttons (11 Nov 2026, Asher: "change link on
   home tab relay to a themed pit button"), the look of Lap records below. */
.trk-all, .hp-go { display: flex; align-items: center; justify-content: center; margin-top: 12px; text-decoration: none; }
/* CHART LINES. Every chart - Live's position and lap charts, a race's
   charts, Me's, the Garage's pack charts and the track map's dots - takes
   its lines from --ln0 to --ln11. Every look keeps the original twelve...
   */
:root { --ln0: #F5C342; --ln1: #8EC5FF; --ln2: #E5484D; --ln3: #46A758; --ln4: #A77BEB; --ln5: #FF8B3E;
        --ln6: #2EE6FF; --ln7: #FF2E9A; --ln8: #A0E85B; --ln9: #C9A04E; --ln10: #D9C2FF; --ln11: #7FD6C2; }
/* ...except Synthwave (5 Nov 2026, Asher: "make the charts lines match the
   synthwave look but still readable", then "confirm synthwave colors are
   just for that theme. the original ones are fine for other themes").
   Neon, ordered so places next to each other never share a family (pink,
   cyan, sun yellow, violet, sunset orange, mint...), with a soft glow under
   each line, kept faint so the line itself stays crisp. html.synthwave is
   set by the page for the Synthwave look only (sunsetLook). */
html.synthwave { --ln0: #FF2E9A; --ln1: #2EE6FF; --ln2: #FFD23F; --ln3: #B967FF; --ln4: #FF8A3D; --ln5: #3DF5B0;
                 --ln6: #6C8CFF; --ln7: #FF5C5C; --ln8: #A0E85B; --ln9: #FF9DE2; --ln10: #00C2A8; --ln11: #E0C3FF; }
@supports (color: color-mix(in srgb, red 50%, blue)) {
  html.synthwave .posg polyline, html.synthwave .gchart polyline {
    filter: drop-shadow(0 0 3px color-mix(in srgb, var(--c) 55%, transparent)); }
}
.lc-row { display: grid; grid-template-columns: repeat(auto-fit, minmax(14rem, 1fr)); gap: 0 18px; }
.lc-pack { max-width: none; margin: 14px 0 0; gap: 8px; }
.lc-pack h4 { margin: 0; font-size: 1rem; }
.lc-duty .when { display: inline; }
.lc-asks { background: none; border-left: 0; border-right: 0; border-bottom: 0; border-radius: 0; }
.lc-asks > summary { font-weight: 600; padding: 0; }
.nshare { display: flex; flex-wrap: wrap; gap: 8px; max-width: 42rem; margin: 22px auto 8px; }
.nshare .go { flex: 1 1 12rem; margin: 0; }
#picview { position: fixed; inset: 0; z-index: 60; background: rgba(0,0,0,.82); display: flex; flex-direction: column; align-items: center; justify-content: center; padding: 16px; overflow: auto; }
#picview img { max-width: 100%; max-height: 70vh; border-radius: 8px; box-shadow: 0 8px 30px rgba(0,0,0,.5); }
#picview p { color: #fff; margin: 14px 0 0; text-align: center; }
#picview .nshare { width: 100%; }
.su textarea, .rc-ask textarea {
  width: 100%; min-height: 88px; margin: 0; padding: 12px; font: inherit; font-size: 1rem; font-weight: 400;
  border-radius: 10px; border: 1px solid var(--border); background: var(--bg); color: var(--text); resize: vertical; }
.yd-said { margin: 6px 0 0; font-weight: 600; }
.yd-said:empty { display: none; }
.rc-ask { margin-top: 10px; display: grid; gap: 8px; }
.rc-ask .go { margin: 0; max-width: none; }
.linkish { background: none; border: 0; padding: 6px 0; font: inherit; font-size: 0.9rem; color: var(--accent);
           text-decoration: underline; cursor: pointer; justify-self: start; }
.yd-asks { list-style: none; margin: 6px 0 0; padding: 0; font-size: 0.9rem; }
.yd-asks li { padding: 3px 0; }
.yd-asks .ask-approved, .yd-asks .ask-noted { color: var(--good); }
.yd-asks .ask-declined { color: var(--bad); }
/* The live page's captions view (22 Oct 2026, driver experience, RP2). */
.caps { padding: 14px 18px; }
.caps .note { padding: 8px 0 0; text-align: left; }
.caps .lines p { margin: 8px 0 0; font-size: 1.15rem; line-height: 1.4; }
.caps .lines p:last-child { font-weight: 600; }
.caps button[aria-pressed=true] { background: var(--primary); color: var(--on-primary, #FFFFFF); }
/* Lap times in my ear (29 Oct 2026): the live page's spoken laps. */
.ears { padding: 14px 18px; }
.ears .note { padding: 8px 0 0; text-align: left; }
.ears label { display: inline-flex; align-items: center; gap: 8px; margin-left: 10px; font-size: 0.95rem; }
.ears label[hidden], .ears button[hidden] { display: none; }
.ears button[aria-pressed=true] { background: var(--primary); color: var(--on-primary, #FFFFFF); }
/* What to say (3 Nov 2026): a box per part of a lap's call. */
/* Since 4 Nov 2026 (Asher: "the check boxes for read out my laps need to be
   themed"), each part is a chip in the club's colours rather than the
   phone's own blue box: outlined and quiet when off, filled with a tick
   when on. The box itself is still there, see-through over the whole chip,
   so a tap, the keyboard and a screen reader work as they did. */
.lvsay { display: flex; flex-wrap: wrap; gap: 8px; margin: 12px 0 0; }
.lvsay > span { flex-basis: 100%; color: var(--muted); font-size: 0.72rem; font-weight: 700;
                letter-spacing: 0.12em; text-transform: uppercase; margin-bottom: 0; }
.lvsay label, .ears .lvsay label { margin: 0; }
/* Every tick box on the relay wears that same chip (15 Nov 2026, Asher:
   "make all check boxes themed like lap time in my ear on me relay"): any
   label holding a checkbox - alerts, I'm coming, Just me, Hide demo, the
   garage and the sign-up form - not only What to say. A browser without
   :has() skips the lot and shows its own plain box, which still works. */
${TICK_CHIP_CSS}
/* Message the announcer and Who wins? (2 Nov 2026): the live page's two
   ways into the room from outside it, when the club has them switched on.
   Every field full width and 16px text, as sign-up's are, so a phone does
   not zoom in on the one being typed in. */
.shout, .vote { padding: 14px 18px; }
.shout[hidden], .vote[hidden] { display: none; }
.shout h3, .vote h3 { margin: 0 0 6px; font-size: 1.05rem; }
.shout .note, .vote .note { padding: 8px 0 0; text-align: left; }
.shout textarea, .shout input {
  display: block; width: 100%; margin: 8px 0 0; padding: 12px; font: inherit; font-size: 1rem; font-weight: 400;
  border-radius: 10px; border: 1px solid var(--border); background: var(--bg); color: var(--text); }
.shout textarea { min-height: 88px; resize: vertical; }
.shout .left { text-align: right; color: var(--muted); font-size: 0.8rem; margin: 4px 0 0; }
.shout .go, .vote .go { margin: 12px auto 0; }
.shout .said, .vote .said { margin: 10px 0 0; font-weight: 600; text-align: center; min-height: 1.3em; }
.vote .race { font-weight: 700; margin: 0 0 8px; }
.vote .pick { display: block; width: 100%; margin: 0 0 8px; padding: 14px 16px; font: inherit; font-size: 1.05rem;
              text-align: left; border-radius: 10px; border: 1px solid var(--border); background: var(--bg);
              color: var(--text); cursor: pointer; }
.vote .pick.mine { background: var(--primary); border-color: var(--primary); color: var(--on-primary, #FFFFFF);
                   font-weight: 700; }
.vote .pick:disabled { opacity: 0.6; cursor: default; }

/* Light themes: the few colours chosen for a dark page that vanish on a pale one */
html.light .tier-gold { color: #9A6B00; }
html.light .tier-silver { color: #5B6475; }
html.light .tier-bronze { color: #9A5A2A; }
html.light .flagbar.f-white { border-left-color: #C9CED8; }
html.light .pill.running, html.light .pill.next { color: #FFFFFF; }
html.light .follow, html.light .toast { box-shadow: 0 8px 28px rgba(17, 21, 28, 0.18); }

/* Live */
/* The flag card as a lap progress track (4 Nov 2026, Asher picked
   direction 5 of ten: "build 5 lap progress"). What the race is doing in
   big condensed capitals under the flag's name, the lap against the
   race's length on the right, and a bar of the race's laps filling in the
   flag's colour towards a chequered finish block; under it the laps to
   go, the leader and what is on next. Once the race is over the bar is
   full, the finish block lit, and the board's last update sits where the
   lap was. --flag is the one colour each flag sets. */
.flagbar { --flag: var(--muted); display: flex; flex-direction: column; gap: 14px;
           background: var(--surface); border: 1px solid var(--border);
           border-left: 1px solid var(--border); border-radius: 16px;
           padding: 18px 22px; margin-bottom: 14px; }
.flagbar.f-green { border-left-color: var(--good); --flag: var(--good); }
.flagbar.f-yellow { border-left-color: #FFD34D; --flag: #FFD34D; }
.flagbar.f-red { border-left-color: var(--bad); --flag: var(--bad); }
.flagbar.f-white { border-left-color: #FFFFFF; --flag: #FFFFFF; }
/* WHY (23 Oct 2026, bug hunt 10): the app sends FlagState "Checkered", so the
   class is f-checkered; only f-chequered had a rule and the finish bar stayed grey. */
.flagbar.f-checkered, .flagbar.f-chequered { border-left-color: var(--accent); --flag: var(--accent); }
html.light .flagbar.f-white { --flag: #8A90A0; }
/* The warm-up flag (14 Nov 2026): the app's WarmUp, in the laptop's warm-up blue. */
.flagbar.f-warmup { border-left-color: #4F8EF7; --flag: #4F8EF7; }
.flagbar .lp-top { display: flex; align-items: flex-end; justify-content: space-between; gap: 16px; }
.flagbar .lp-id { min-width: 0; }
.flagbar .kick { display: flex; align-items: center; gap: 8px; color: var(--flag); font-size: 0.75rem; font-weight: 800;
                 letter-spacing: 0.16em; text-transform: uppercase; }
.flagbar .kick i { width: 10px; height: 10px; border-radius: 2px; background: var(--flag); flex: none; }
.flagbar.f-none .kick { color: var(--muted); }
.flagbar.f-none .kick i { display: none; }
.state { font-weight: 700; font-size: 1.1rem; }
.flagbar .state, .flagbar .lp-lap, .flagbar .lp-time b { font-family: "Barlow Condensed", "Arial Narrow", "Roboto Condensed", sans-serif;
  font-stretch: condensed; font-weight: 800; line-height: 1; }
.flagbar .state { display: block; font-size: 2.5rem; text-transform: uppercase; overflow-wrap: anywhere; }
.flagbar .lp-lap { font-size: 2.5rem; white-space: nowrap; font-variant-numeric: tabular-nums; }
.flagbar .lp-lap span { color: var(--muted); }
.flagbar .lp-time { display: flex; flex-direction: column; align-items: flex-end; }
.flagbar .lp-time b { font-size: 2rem; white-space: nowrap; }
.flagbar .lp-time span { color: var(--muted); font-size: 0.7rem; font-weight: 700; letter-spacing: 0.14em; text-transform: uppercase; }
/* The race's laps, one segment each; a long race is one track instead. */
.flagbar .lp-bar { display: flex; align-items: center; gap: 6px; }
.flagbar .lp-bar > i { flex: 1; height: 14px; border-radius: 4px; background: var(--border); }
.flagbar .lp-bar > i.on { background: var(--flag); }
.flagbar .lp-bar > i.now { background: var(--flag); box-shadow: 0 0 12px var(--flag); }
.flagbar .lp-bar > i.done { background: var(--muted); }
.flagbar .lp-track { flex: 1; height: 14px; border-radius: 4px; background: var(--border); overflow: hidden; }
.flagbar .lp-track b { display: block; height: 100%; border-radius: 4px; background: var(--flag); }.flagbar.over .lp-track b { background: var(--muted); }
.flagbar .lp-fin { width: 26px; height: 26px; flex: none; margin-left: 4px; border-radius: 4px; opacity: 0.45;
  background: repeating-conic-gradient(#111 0 25%, #FFF 0 50%) 0 0 / 13px 13px; }
.flagbar.over .lp-fin { opacity: 1; box-shadow: 0 0 14px rgba(255, 255, 255, 0.45); }
.flagbar .lp-foot { display: flex; flex-wrap: wrap; justify-content: space-between; gap: 4px 16px; color: var(--muted); font-size: 0.9rem; }
.flagbar .lp-foot b { color: var(--text); font-weight: 700; }
/* The driver this phone follows (4 Nov 2026): their place and gaps, under the bar. */
.flagbar .lp-me { padding: 8px 12px; border-radius: 10px; background: var(--bg); border: 1px solid var(--border); font-size: 0.9rem; color: var(--muted); }
.flagbar .lp-me b { color: var(--text); font-weight: 700; }
.flagbar .lp-foot .ondeck b { font-weight: 600; }
.ondeck { color: var(--muted); font-size: 0.85rem; margin-left: auto; }
/* The next race's countdown on Schedule (12 Nov 2026, setup plan step 8). */
.nextstart { font-weight: 800; font-size: 1.15rem; text-align: center; font-variant-numeric: tabular-nums; }
.nextstart[hidden] { display: none; }
.flagbar .ondeck { font-size: 0.9rem; margin-left: auto; }
@media (max-width: 420px) {
  .flagbar { padding: 14px 16px; gap: 12px; }
  .flagbar .state, .flagbar .lp-lap { font-size: 2rem; }
  .flagbar .lp-time b { font-size: 1.5rem; }
  .flagbar .lp-bar { gap: 4px; }
  .flagbar .ondeck { margin-left: 0; }
}
/* The live position chart, under the board. */
.livepos { padding: 14px 16px 16px; }
.livepos[hidden] { display: none; }
.livepos h3 { margin: 0 0 2px; font-size: 1.05rem; }
.livepos .note { padding: 6px 0 0; text-align: left; }
.livepos .posg .ax { font-size: 13px; }
.livepos .posg .axt { fill: var(--muted); font-size: 12px; font-weight: 700; letter-spacing: 0.12em; text-transform: uppercase; }
.livepos .posg .axl { stroke: var(--muted); stroke-width: 1.5; }
.livepos .posg circle.now { fill: var(--c); }
.livepos .posk li b { font-variant-numeric: tabular-nums; margin-right: 4px; }
/* The live track map (4 Nov 2026): the road, the line, the split loops and a numbered dot per car. */
.lmap { display: block; width: 100%; height: auto; margin: 6px 0 0; }
.lmap .lm-edge { fill: none; stroke: var(--border); stroke-width: 22; stroke-linecap: round; stroke-linejoin: round; }
.lmap .lm-road { fill: none; stroke: var(--surface); stroke-width: 16; stroke-linecap: round; stroke-linejoin: round; }
.lmap .lm-split { fill: var(--accent); }
.lmap .lm-line { fill: var(--text); }
.lmap .lm-car circle { fill: var(--c); stroke: var(--bg); stroke-width: 2; }
.lmap .lm-car.me circle { stroke: var(--text); stroke-width: 3; }
.lmap .lm-car.stop circle { stroke: var(--bad); stroke-width: 3; }
.lmap .lm-car text { fill: #0B0618; font-size: 12px; font-weight: 800; }
/* The same two charts on a driver's race card (4 Nov 2026), each its own
   figure under the Just me tick; their own line drawn heavier on top. */
.lpfig { margin: 14px 0 0; padding: 0; }
.lpfig + .lpfig { margin-top: 22px; }
.lpfig .posg g.me polyline { stroke-width: 4; }
.lpfig .posg circle.slow { fill: var(--surface); stroke-dasharray: 2 2; }
.lpfig .posk li.me { font-weight: 700; }
.lpfig .posk li b.kv { margin: 0 0 0 5px; }
.mecharts .jm { margin-top: 4px; }
.lvsay[hidden] { display: none; }
/* Home, reimagined (5 Nov 2026). */
.hp { padding: 14px 16px 16px; }
.hp[hidden] { display: none; }
.hp h3 { margin: 0 0 8px; font-size: 1.05rem; }
.tn-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(110px, 1fr)); gap: 8px; }
.tn { display: flex; flex-direction: column; padding: 10px 12px; border-radius: 12px; background: var(--surface); border: 1px solid var(--border); }
.tn b { font-size: 1.3rem; font-variant-numeric: tabular-nums; }
.tn span { color: var(--muted); font-size: 0.8rem; }
.sg-name { margin: 8px 0 4px; font-weight: 600; }
.sg { list-style: none; margin: 0 0 6px; padding: 0; }
.sg li { display: flex; gap: 10px; padding: 4px 0; }
.sg-pos { width: 2.5em; color: var(--muted); }
.sg-who { flex: 1; }
.sg-pts { font-variant-numeric: tabular-nums; }
#spnight .sp { display: flex; flex-direction: column; align-items: center; gap: 6px; padding: 14px; border-radius: 12px; background: var(--surface); border: 1px solid var(--border); color: inherit; text-decoration: none; text-align: center; }
#spnight .sp img { max-width: 100%; max-height: 80px; object-fit: contain; }
#spnight .spline { color: var(--muted); font-size: 0.85rem; }
/* Our sponsors, at the foot of Live (5 Nov 2026). */
.sponsors .spgrid { display: grid; grid-template-columns: repeat(auto-fill, minmax(140px, 1fr)); gap: 10px; margin-top: 10px; }
.sponsors .sp { display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 6px; min-height: 84px; padding: 12px; border-radius: 12px; background: var(--surface); border: 1px solid var(--border); color: inherit; text-decoration: none; text-align: center; }
.sponsors a.sp:hover { border-color: var(--accent); }
.sponsors .sp img { max-width: 100%; max-height: 64px; object-fit: contain; }
.sponsors .spname { font-size: 1.05rem; }
.sponsors .spline { color: var(--muted); font-size: 0.8rem; }
/* SPONSOR SLIDES FILL THE WIDTH (5 Nov 2026, Asher: "sponsor slides on
   relay should fill the width while maintaining aspect ratio"). A sponsor
   with a picture is that picture edge to edge across its card, as tall as
   its own shape makes it - never cropped, never squashed - with the
   tagline under it. On Live they stack one to a row so each gets the
   page's width; a sponsor with only a name keeps its plain tile. */
.sponsors .spgrid { grid-template-columns: minmax(0, 1fr); }
.sponsors .sp:has(> img) { padding: 0; gap: 0; min-height: 0; overflow: hidden; align-items: stretch; }
.sponsors .sp > img, #spnight .sp > img { display: block; width: 100%; height: auto; max-width: none; max-height: none; object-fit: fill; }
.sponsors .sp:has(> img) .spline { padding: 8px 12px 10px; }
/* Club health on the results page (4 Nov 2026). */
.clubhealth { padding: 12px 16px; margin-bottom: 14px; }
.clubhealth h3 { margin: 0 0 6px; font-size: 1.05rem; }
.ch-bars { display: flex; align-items: flex-end; gap: 3px; height: 52px; margin-top: 8px; }
.ch-bar { flex: 1; max-width: 24px; background: var(--primary); border-radius: 3px 3px 0 0; opacity: 0.8; }
/* The race control log under a corrected result (4 Nov 2026). */
.rclog { margin: 8px 16px 14px; padding: 10px 14px; border-radius: 12px; border: 1px solid var(--warn); }
.rclog h4 { margin: 0 0 2px; font-size: 0.95rem; color: var(--warn); }
.rclog ul { list-style: none; margin: 6px 0 0; padding: 0; }
.rclog li { padding: 3px 0; font-size: 0.9rem; }
.fstand { margin: 8px 16px 14px; }
.fstand h4 { margin: 0 0 2px; font-size: 0.95rem; }
.fstand p.when { margin: 0 0 6px; }
/* Head to head on a driver's history (4 Nov 2026). */
.rivals { padding: 12px 16px; margin-bottom: 12px; }
.rivals h3 { margin: 0 0 4px; font-size: 1.05rem; }
.rivals ul { list-style: none; margin: 6px 0 0; padding: 0; }
.rivals li { display: flex; justify-content: space-between; gap: 12px; padding: 5px 0; border-top: 1px solid var(--border); }
/* Qualifying on the Schedule (4 Nov 2026): a line where each main ends. */
.qual { padding: 0 0 6px; margin-bottom: 12px; }
.qual h3 { margin: 0; padding: 12px 16px 6px; font-size: 1.05rem; }
.qual p.prov { margin: 0; padding: 0 16px 6px; font-size: .9rem; color: var(--muted, inherit); }
.qual tr.cut td { border-top: 2px dashed var(--accent); }
/* How far behind the night is running, on the Schedule (4 Nov 2026). */
.late { margin: 0 0 10px; padding: 10px 14px; border-radius: 12px; background: var(--surface); border: 1px solid var(--border); font-weight: 700; }
.late.behind { border-color: var(--warn); color: var(--warn); }
details .eta { display: block; color: var(--muted); font-size: 0.8rem; font-weight: 400; }
/* What it takes, under the standings (4 Nov 2026). */
.wt { padding: 14px 18px; margin-top: 14px; }
.wt h3 { margin: 0 0 6px; font-size: 1.05rem; }
.wt p { margin: 0 0 8px; }
.wt ul { list-style: none; margin: 0; padding: 0; }
.wt li { padding: 4px 0; border-top: 1px solid var(--border); }
.wt .wt-gap { color: var(--muted); margin: 0 6px; }
.wt .wt-in { color: var(--good); }
.wt .wt-out { color: var(--muted); }
.wt .wt-crown { font-weight: 700; color: var(--accent); }
.setuplog textarea { display: block; width: 100%; min-height: 72px; margin: 6px 0 0; padding: 10px; font: inherit; font-size: 1rem; border-radius: 10px; border: 1px solid var(--border); background: var(--bg); color: var(--text); resize: vertical; }
/* Just me and Compare with, side by side over the charts (4 Nov 2026). */
.mesay { display: flex; flex-wrap: wrap; align-items: center; gap: 10px 16px; margin: 4px 0 0; }
.mesay .lvsay { margin: 0; }
.mevs { display: inline-flex; align-items: center; gap: 8px; color: var(--muted); font-size: 0.9rem; }
.mevs select { margin: 0; min-height: 40px; border-radius: 999px; padding: 6px 14px; }
.mevs select:disabled { opacity: 0.5; }
.story .note { padding: 8px 0 0; text-align: left; }

/* Standings */
select {
  background: var(--surface); color: var(--text); border: 1px solid var(--border);
  border-radius: 8px; padding: 8px 12px; font: inherit; font-size: 0.9rem; margin-bottom: 14px;
}

/* Home */
.hero { display: block; text-decoration: none; color: var(--text); background: var(--surface);
        border: 1px solid var(--border); border-left: 6px solid var(--muted); border-radius: 12px;
        padding: 18px 20px; margin-bottom: 16px; }
.hero:hover { border-color: var(--primary); }
.hero.live { border-left-color: var(--good); }
.hero.next { border-left-color: var(--accent); }
/* "Coming? Put yourself down" on a night taking entries (12 Nov 2026), a
   button like See the running order since 13 Nov 2026. */
.hero .nn-go { margin-top: 12px; }
.hero .nn-gone { width: 100%; font: inherit; cursor: pointer; }
.hero:has(.nn-go):hover { border-color: var(--border); }
/* The next race night called off (12 Nov 2026, setup plan D13). */
.hero.off { border-left-color: var(--bad); }
.hero.off .note { padding: 6px 0 0; text-align: left; }
.kicker { display: block; color: var(--muted); font-size: 0.75rem; letter-spacing: 0.08em;
          text-transform: uppercase; font-weight: 600; }
.big { display: block; font-size: 1.45rem; font-weight: 700; margin: 4px 0 2px; }
.hero .when { display: block; }
.tiles { display: grid; grid-template-columns: repeat(auto-fill, minmax(150px, 1fr)); gap: 10px;
         margin-bottom: 8px; }
.tile { display: block; text-decoration: none; color: var(--text); background: var(--surface);
        border: 1px solid var(--border); border-radius: 10px; padding: 14px 16px; }
.tile:hover { border-color: var(--primary); }
.tile b { display: block; font-size: 1rem; }
.tile span { color: var(--muted); font-size: 0.8rem; }
.list { list-style: none; margin: 0; padding: 0; }
.list li { display: flex; flex-wrap: wrap; gap: 2px 12px; align-items: baseline; padding: 11px 16px;
           border-top: 1px solid var(--border); }
.list li:first-child { border-top: none; }
.list .right { margin-left: auto; color: var(--muted); font-size: 0.85rem; }
a.more { color: var(--accent); text-decoration: none; font-size: 0.9rem; }

/* Schedule */
.pill { display: inline-block; font-size: 0.7rem; letter-spacing: 0.06em; text-transform: uppercase;
        font-weight: 700; padding: 2px 8px; border-radius: 999px; border: 1px solid var(--border);
        color: var(--muted); }
.pill.running { color: var(--bg); background: var(--good); border-color: var(--good); }
.pill.next { color: var(--bg); background: var(--accent); border-color: var(--accent); }
details.done summary .title { color: var(--muted); }
details.running { border-color: var(--good); }
.lineup { padding: 4px 16px 14px; color: var(--muted); font-size: 0.9rem; }
/* A race's grid, opened from the running order (6 Nov 2026): slot, driver,
   car. The car wraps rather than pushing the card wider than a phone. */
.sgrid-wrap { padding: 0 0 8px; border-top: 1px solid var(--border); }
table.sgrid td { padding: 8px 16px; }
table.sgrid td.scar { white-space: normal; color: var(--muted); }
table.sgrid tr.me td { background: var(--row-alt); }
.tm { font-variant-numeric: tabular-nums; color: var(--accent); min-width: 3.5rem; }
.tools { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; margin-bottom: 4px; }
.tools select, .tools input { margin-bottom: 0; }
input[type=search] {
  background: var(--surface); color: var(--text); border: 1px solid var(--border);
  border-radius: 8px; padding: 8px 12px; font: inherit; font-size: 0.9rem; min-width: 0; flex: 1 1 160px;
}
mark { background: var(--primary); color: var(--on-primary, #FFFFFF); border-radius: 3px; padding: 0 2px; }

/* Results archive */
/* The four ways into years of racing - a year, a season, a driver, a
   search box - share the schedule's toolbar, with one difference: they
   are the whole of how a phone gets at an archive, so they are a finger
   tall rather than the compact height a mouse is happy with. */
#tools select, #tools input { min-height: 44px; }
.pager { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; margin: 20px 0 4px; }
.pager .when { flex: 1 1 auto; text-align: center; margin: 0; }
/* Older and Newer stay on the page when there is nowhere to go, dimmed
   rather than removed: a control that vanishes moves the other one under
   a thumb already on its way down. */
.page { flex: 0 0 auto; min-height: 44px; padding: 10px 18px; font: inherit; font-size: 0.9rem;
        background: var(--surface); color: var(--text); border: 1px solid var(--border);
        border-radius: 999px; cursor: pointer; }
.page:hover { border-color: var(--primary); }
.page:disabled { opacity: 0.45; cursor: default; }
.page.wide { flex: 1 1 100%; }
/* A race night's pace, under its heading (12 Nov 2026). */
#feed .pace { color: var(--muted); font-size: 0.85rem; margin: -4px 0 10px; }
/* A race day's heading has a share of its own, so the whole day is one
   link and not only the heat somebody happened to open. */
#feed .day { display: flex; align-items: center; gap: 10px; }
/* Sharing one session or one day. Quiet until it is wanted - it sits on
   every card - and a finger tall without making every row taller, which
   is what the negative margin buys: the summary is already 44px of
   tappable row and this borrows the same height rather than adding to it. */
.share { flex: 0 0 auto; margin: -8px 0; padding: 11px 12px; font: inherit; font-size: 0.72rem;
         letter-spacing: 0.06em; text-transform: uppercase; font-weight: 600; background: none;
         color: var(--muted); border: 0; border-radius: 8px; cursor: pointer; }
.share:hover { color: var(--accent); background: var(--row-alt); }
/* The link itself, for a browser with no share sheet and no clipboard to
   put it on - a relay reached over plain http, most often. */
.copy { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; margin-bottom: 14px;
        background: var(--surface); border: 1px solid var(--accent); border-radius: 10px; padding: 12px 14px; }
.copy label { color: var(--muted); font-size: 0.85rem; }
.copy input { flex: 1 1 220px; min-width: 0; min-height: 44px; font: inherit; font-size: 0.9rem;
              background: var(--row-alt); color: var(--text); border: 1px solid var(--border);
              border-radius: 8px; padding: 8px 12px; }

/* Badges */
.art { width: 56px; height: 56px; flex: none; }
.art.small { width: 36px; height: 36px; }
.feed { display: grid; gap: 8px; margin-bottom: 8px; }
.feed .row { display: flex; gap: 12px; align-items: center; background: var(--surface);
             border: 1px solid var(--border); border-radius: 10px; padding: 10px 14px; }
.feed .row div { min-width: 0; }
.feed .row b { display: block; }
.feed .row span { color: var(--muted); font-size: 0.85rem; }
/* Just earned, each one opening to how it was won (13 Nov 2026). */
.earned summary.row { cursor: pointer; list-style: none; }
.earned summary.row::-webkit-details-marker { display: none; }
.earned summary.row::after { content: ""; flex: none; margin-left: auto; width: 7px; height: 7px;
  border-right: 2px solid var(--muted); border-bottom: 2px solid var(--muted); transform: rotate(45deg); }
.earned[open] summary.row { border-bottom-left-radius: 0; border-bottom-right-radius: 0; border-color: var(--primary); }
.earned[open] summary.row::after { transform: rotate(-135deg); }
.earned summary.row:focus-visible { outline: 3px solid var(--ring, var(--accent)); outline-offset: 2px; }
.earned .how { background: var(--surface); border: 1px solid var(--primary); border-top: 0;
  border-radius: 0 0 10px 10px; padding: 4px 14px 14px; }
.earned .how p { margin: 8px 0 0; }
.earned .how p span { display: block; color: var(--muted); font-size: 0.75rem; letter-spacing: 0.06em;
  text-transform: uppercase; font-weight: 600; }
.grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(230px, 1fr)); gap: 10px; }
.badge { display: flex; gap: 12px; background: var(--surface); border: 1px solid var(--border);
         border-radius: 10px; padding: 12px 14px; }
.badge.none { opacity: 0.55; }
.badge b { display: block; }
.badge p { margin: 2px 0 4px; color: var(--muted); font-size: 0.82rem; line-height: 1.35; }
.badge small { color: var(--accent); font-size: 0.78rem; }
.tier-gold { color: #FFD34D; } .tier-silver { color: #D6DCE8; }
.tier-bronze { color: #E0A070; } .tier-legend { color: var(--primary); }

/* Tracks */
.track { background: var(--surface); border: 1px solid var(--border); border-radius: 12px;
         overflow: hidden; margin-bottom: 16px; }
.track.current { border-color: var(--good); }
.track img { display: block; width: 100%; height: auto; background: #fff; }
.track .body { padding: 14px 16px 4px; }
.track h2 { margin: 0; font-size: 1.2rem; }
.stats { display: flex; flex-wrap: wrap; gap: 6px 22px; margin: 10px 0 12px; }
/* Direct children only: the value can hold a driver's name, which is a
   span too, and it was being drawn as a small grey label. */
.stats div > span { display: block; color: var(--muted); font-size: 0.72rem; letter-spacing: 0.06em;
                  text-transform: uppercase; }
.stats div b { font-variant-numeric: tabular-nums; }
.track table { border-top: 1px solid var(--border); }

@media (max-width: 520px) {
  th, td { padding: 8px 10px; font-size: 0.92rem; }
  .winner, .ondeck { margin-left: 0; width: 100%; }
  /* On the results page the winner shares that line with the session's
     share button rather than taking it whole, so a night of twenty heats
     does not grow a line per card on a phone. */
  #feed summary .winner { width: auto; }
  td.car, th.car, td.opt, th.opt { display: none; }
  nav a { padding: 9px 10px; }
  /* The live board's columns are the club's choice, so it gets tighter
     cells than the fixed tables: six fit across a phone this way, and
     the card only has to scroll for a club that picked more. */
  #board th, #board td { padding: 8px 6px; font-size: 0.86rem; }
  #board th:first-child, #board td:first-child { padding-left: 12px; }
  #board th:last-child, #board td:last-child { padding-right: 12px; }
  #board thead th { letter-spacing: 0.02em; }
}
/* HEATCALLER ON THE CLUB'S PAGES (30 Oct 2026, relay branding, Asher's
   pick of 1, 2, 3, 6, 7, 8 and 9, mark always on). Small, at the edges,
   and in the club's own colours: the sun takes the primary, the words
   the muted text. The one place HeatCaller's own synthwave colours show
   is the "What's HeatCaller?" sheet, which is HeatCaller talking, not
   the club. */
.hcsun { width: 18px; height: 18px; flex: none; fill: currentColor; color: var(--primary); }
.hcdefs { position: absolute; width: 0; height: 0; overflow: hidden; }
.hcword { font-family: "Barlow Condensed", "Arial Narrow", "Roboto Condensed", sans-serif; font-stretch: condensed;
          font-weight: 700; letter-spacing: 0.05em; text-transform: uppercase; }
.hcword .hcc { color: var(--primary); }
/* The footer's sign-off, on every page. A link to heatcaller.com that the
   page's script turns into the sheet. */
footer .hcmark { display: inline-flex; align-items: center; gap: 7px; color: var(--muted); text-decoration: none;
                 padding: 6px 0; margin-left: auto; font-size: 0.95rem; }
footer .hcmark:hover { color: var(--text); }
/* The cookie policy, linked from every page's footer (15 Nov 2026): quiet,
   beside the sign-off, a finger tall. */
footer .hcpolicy { color: var(--muted); text-decoration: underline; text-underline-offset: 3px;
                   display: inline-flex; align-items: center; min-height: 44px; padding: 0 4px; }
footer .hcpolicy:hover { color: var(--text); }
footer .hcpolicy:focus-visible { outline: 2px solid var(--ring); outline-offset: 2px; border-radius: 6px; }
/* The cookie policy page: sentences, so held to a reading width. */
.policy { max-width: 42rem; margin: 0 auto; text-align: left; line-height: 1.55; }
.policy h2 { font-size: 1.1rem; margin: 26px 0 8px; }
.policy ul { padding-left: 20px; margin: 8px 0; }
.policy li { padding: 5px 0; }
.policy a { color: var(--accent); }
/* The byline, on every page: right-justified beside the club's name, under
   Live's broadcast bug (3 Nov 2026, Asher). Under the name it was a third
   line between the name and the page's one-line summary. */
/* As tall as one line of the name (h1: 1.6rem at 1.5), so the byline sits
   level with the name rather than above it (3 Nov 2026, Asher: "move the
   heatcaller branding... down to the same line the club name is on"). */
.hcside { display: flex; flex-direction: column; align-items: flex-end; gap: 4px; }
.hcby { display: flex; align-items: center; gap: 5px; min-height: 2.4rem; white-space: nowrap;
        color: var(--muted); font-size: 0.78rem; }
.hcby .hcsun { width: 14px; height: 14px; }
/* Live's broadcast bug: a TV channel's corner logo, shown while a race
   is staged, counting down or running. Room is kept for it on Live
   whether it shows or not, so neither the name nor the byline under it
   jumps when a race starts. */
/* Room above and below it (4 Nov 2026, Asher: "add some space above and
   below the live bug"), so its glow clears the top of the page and the
   byline under it. */
.onair { display: flex; visibility: hidden; align-items: center; gap: 6px; margin: 10px 0 8px;
         padding: 5px 10px; border-radius: 8px; border: 1px solid var(--primary); color: var(--primary);
         box-shadow: 0 0 14px color-mix(in srgb, var(--primary) 55%, transparent); }
.onair b { font-family: "Barlow Condensed", "Arial Narrow", "Roboto Condensed", sans-serif; font-stretch: condensed;
           font-weight: 700; font-size: 0.95rem; letter-spacing: 0.08em; }
body.on-air .onair { visibility: visible; animation: onair 2.4s ease-in-out infinite; }
@keyframes onair { 50% { box-shadow: 0 0 4px color-mix(in srgb, var(--primary) 35%, transparent); } }
@media (prefers-reduced-motion: reduce) { body.on-air .onair { animation: none; } }
/* The first-night guide's line about who runs the timing. */
.guide .hcline { display: flex; align-items: center; gap: 8px; margin: 12px 16px 14px; padding-top: 10px;
                 border-top: 1px dashed var(--border); color: var(--muted); font-size: 0.85rem; }
.guide .hcline button { background: none; border: 0; padding: 0; font: inherit; color: var(--accent); cursor: pointer; }
/* "What's HeatCaller?": HeatCaller's own look over any club's. */
.hcabout { position: fixed; inset: 0; z-index: 60; display: flex; align-items: flex-end; justify-content: center;
           background: rgba(0, 0, 0, 0.6); }
.hcabout[hidden] { display: none; }
.hcabout .sheet { position: relative; width: 100%; max-width: 440px; overflow: hidden; border-radius: 22px 22px 0 0;
                  background: #0D0820; color: #F4EDFF; text-align: center;
                  padding: 26px 24px calc(28px + var(--sa-b)); }
@media (min-width: 641px) { .hcabout { align-items: center; } .hcabout .sheet { border-radius: 22px; } }
.hcabout .sky { position: absolute; left: 0; right: 0; top: 0; height: 118px; background: linear-gradient(#140829, #3B1063); }
.hcabout .floor { position: absolute; left: 0; right: 0; top: 118px; width: 100%; height: 44px; }
.hcabout .sheet > :not(.sky):not(.floor) { position: relative; }
.hcabout .logo { display: block; width: 116px; height: 116px; margin: 0 auto; filter: drop-shadow(0 0 24px rgba(255, 46, 154, 0.45)); }
.hcabout .wordmark { margin: 22px 0 0; font-size: 2.4rem; line-height: 1; text-shadow: 0 0 18px rgba(255, 46, 136, 0.55); }
.hcabout .wordmark .hcc { color: #FF2E88; }
.hcabout .tag { margin: 8px 0 14px; color: #2BE4F0; font-size: 0.75rem; letter-spacing: 0.14em; text-transform: uppercase; }
.hcabout p { margin: 0 0 10px; color: #C9B8F0; font-size: 0.95rem; }
.hcabout .go { display: block; margin: 18px 0 12px; padding: 14px; border-radius: 12px; background: #FF2E88; color: #FFFFFF;
               font-weight: 700; text-decoration: none; box-shadow: 0 0 22px rgba(255, 46, 136, 0.45); }
.hcabout .close { background: none; border: 0; padding: 8px 16px; font: inherit; font-size: 0.9rem; color: #8E7BB8; cursor: pointer; }
/* Race video's player sheet (14 Nov 2026, race video plan V3): the club's
   own look, a 16:9 player, the lap list and Open in YouTube under it. */
.hcvideo { position: fixed; inset: 0; z-index: 60; display: flex; align-items: flex-end; justify-content: center;
           background: rgba(0, 0, 0, 0.6); }
.hcvideo .sheet { width: 100%; max-width: 640px; max-height: 100%; overflow-y: auto; box-sizing: border-box;
                  border-radius: 18px 18px 0 0; background: var(--surface); color: var(--text);
                  padding: 14px 14px calc(18px + var(--sa-b)); }
html.framed .hcvideo .sheet { padding-bottom: calc(18px + 58px + var(--sa-b)); }
@media (min-width: 641px) { .hcvideo { align-items: center; } .hcvideo .sheet { border-radius: 18px; } }
.hcvhead { display: flex; align-items: center; gap: 10px; }
.hcvhead h2 { flex: 1; margin: 0; font-size: 1.1rem; }
.hcvideo .when { margin: 4px 0 10px; }
.hcvplayer { position: relative; width: 100%; aspect-ratio: 16 / 9; background: #000; border-radius: 10px; overflow: hidden;
             display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 8px; }
.hcvplayer iframe { position: absolute; inset: 0; width: 100%; height: 100%; border: 0; }
.hcvplayer .note { color: #FFFFFF; margin: 0; }
.hcvplayer .hcvsound { position: absolute; z-index: 2; right: 10px; bottom: 10px; margin: 0; }
.hcvplayer .hcvsound[hidden] { display: none; }
.hcvlaps { display: flex; flex-wrap: wrap; gap: 6px; margin: 12px 0 4px; }
.hcvlaps .best { border-color: var(--primary); color: var(--primary); font-weight: 700; }
.hcvideo .hcvyt { display: block; margin: 12px 0 6px; text-align: center; }
.hcvideo .hcvsrc { font-size: 0.8rem; margin: 6px 0 0; }
.hcvbtn { margin: 8px 8px 0 0; }
/* Open in YouTube at this race (28 Nov 2026, stream setup plan S4.3): the
   kit's own button look on a link, 44 px to tap at the least. */
a.hcvopen { display: flex; align-items: center; justify-content: center; min-height: 44px; box-sizing: border-box; }
.hcvonyt { color: var(--muted); }
.hcvmiss { color: var(--muted); font-size: 0.85rem; margin: 8px 0 0; }
/* Live's docked player (race video V4): sticky at the top, the board
   scrolling under it; small, a corner player over the page. */
.hcdock { position: sticky; top: calc(var(--stick-t) + var(--owe-h, 0px)); z-index: 20; background: var(--bg); padding: 6px 0 4px; }
.hcdock[hidden] { display: none; }
.hcdock .hcdbar { position: absolute; top: 12px; right: 6px; display: flex; gap: 6px; }
.hcdock .hcdbar .page { min-width: 44px; min-height: 44px; padding: 0; background: rgba(0, 0, 0, 0.6); color: #FFFFFF; border-color: transparent; }
.hcdock .hcdnote { font-size: 0.8rem; margin: 4px 0 0; }
.hcdock.small { position: fixed; top: auto; right: 10px; bottom: calc(70px + var(--sa-b)); width: 46vw; max-width: 280px; padding: 0;
                border-radius: 10px; box-shadow: 0 4px 18px rgba(0, 0, 0, 0.5); }
.hcdock.small .hcdnote { display: none; }
.hcdock.small .hcdbar { top: 4px; right: 4px; }
.hcwatch { margin: 8px 0; }
.hcwatch .hcvbtn { margin: 0; width: 100%; }
.hcvmore { margin: 12px 0 0; }
.hcvmore summary { cursor: pointer; color: var(--accent); min-height: 44px; display: flex; align-items: center; }
.hcvmore .page, .hcvmore select { margin: 6px 6px 0 0; min-height: 44px; }

/* PIT WALL (3 Nov 2026, Asher picked direction A of the relay refresh:
   "build a pit wall"). One kit for every control on the club's pages, each
   colour taken from the club's look so a control follows whatever look the
   club picked. Written last so it wins over the older rules above without
   rewriting them; it changes how a control looks, never where it sits.

     Primary  .go - the one thing to do on a screen.
     Tonal    .go.quiet - a second choice, tinted from the primary.
     Outline  .page, .share, the live page's .btn toggles - neutral actions;
              a toggle fills with the primary when it is on.
     Segmented  Results' own tabs and a night's race tabs.

   Every control at least 44px to tap, a focus ring for a keyboard, and a
   small press when tapped. The phone's tab bar lights its page's icon in a
   tonal pill. */
:root { --on-primary: #FFFFFF; --warn: #F5B83D; --tonal: var(--surface); --on-tonal: var(--text); --ring: var(--accent); }
html.light { --warn: #D99400; }
/* color-mix is Safari 16.2 and later: before that, the plain colours above. */
@supports (color: color-mix(in srgb, red 50%, blue)) {
  :root { --tonal: color-mix(in srgb, var(--primary) 16%, var(--surface));
          --on-tonal: color-mix(in srgb, var(--primary) 45%, var(--text));
          --ring: color-mix(in srgb, var(--accent) 70%, transparent); }
}
.go, .page, .share, .btn, .rtab, .jump .jb, .pick .pk, .vote .pick, nav.subtabs a {
  transition: transform 0.08s ease, filter 0.15s ease, background-color 0.15s ease, border-color 0.15s ease;
  -webkit-tap-highlight-color: transparent; }
.go:active:not(:disabled), .page:active:not(:disabled), .share:active, .btn:active:not(:disabled),
.rtab:active, .jump .jb:active, .vote .pick:active:not(:disabled) { transform: scale(0.97); }
.go:focus-visible, .page:focus-visible, .share:focus-visible, .btn:focus-visible, .rtab:focus-visible,
.jump .jb:focus-visible, .pick .pk:focus-visible, .vote .pick:focus-visible, .rbtn:focus-visible,
.ci-row:focus-visible, .linkish:focus-visible, nav a:focus-visible, summary:focus-visible {
  outline: 3px solid var(--ring); outline-offset: 2px; }
@media (prefers-reduced-motion: reduce) {
  .go, .page, .share, .btn, .rtab, .jump .jb, .pick .pk, .vote .pick, nav.subtabs a { transition: none; }
  .go:active, .page:active, .share:active, .btn:active, .rtab:active, .jump .jb:active, .vote .pick:active { transform: none; }
}
/* Primary and tonal. */
.go { border-radius: 14px; }
@media (hover: hover) { .go:hover:not(:disabled) { filter: brightness(1.08); } }
.go.quiet { background: var(--tonal); color: var(--on-tonal); border: 1px solid transparent; }
/* Outline: Newer, Older, Show more, Done. */
.page { background: transparent; border-radius: 14px; font-weight: 600; padding: 10px 20px; }
@media (hover: hover) { .page:hover:not(:disabled) { background: var(--surface); } }
/* Share: an outlined button now rather than a grey word, still a finger
   tall without making the row it sits on any taller. */
.share { margin: -6px 0; padding: 8px 14px; min-height: 36px; font-size: 0.8rem; letter-spacing: 0;
         text-transform: none; color: var(--text); border: 1px solid var(--border); border-radius: 10px; }
.share:hover { color: var(--text); background: var(--surface); border-color: var(--primary); }
/* The live page's Listen, Captions and Lap times in my ear. They had no
   style of their own, so a phone drew its own grey buttons. Listen is the
   room's sound and so the primary; the other two are toggles. */
.btn { display: inline-flex; align-items: center; justify-content: center; gap: 8px; min-height: 48px; padding: 0 18px;
       font: inherit; font-size: 0.95rem; font-weight: 700; color: var(--text); background: transparent;
       border: 1px solid var(--border); border-radius: 14px; cursor: pointer; }
.btn[hidden] { display: none; }
@media (hover: hover) { .btn:hover { border-color: var(--primary); } }
#listen .btn { background: var(--primary); color: var(--on-primary); border-color: transparent; }
#listennote.cap { color: #fff; font-weight: 700; font-size: 1.5em; line-height: 1.25; padding: 16px 0; overflow-wrap: anywhere; }
.btn[aria-pressed=true] { background: var(--primary); color: var(--on-primary); border-color: transparent; }
/* Segmented: Results' own tabs, and a night's race tabs. One track, the
   chosen part filled. */
nav.subtabs { gap: 4px; padding: 4px; background: var(--surface); border: 1px solid var(--border); border-radius: 16px;
              flex-wrap: nowrap; }
nav.subtabs a { min-height: 44px; padding: 8px 10px; color: var(--muted); background: transparent;
                border: 0; border-radius: 12px; }
@media (hover: hover) { nav.subtabs a:hover { color: var(--text); background: var(--row-alt); } }
nav.subtabs a[aria-current] { color: var(--on-primary); background: var(--primary); }
.rtabs { gap: 4px; padding: 4px; background: var(--bg); border: 1px solid var(--border); border-radius: 16px; }
.rtab { min-height: 44px; color: var(--muted); background: transparent; border: 0; border-radius: 12px; }
.rtab.on { color: var(--on-primary); background: var(--primary); }
.jump .jb { border-radius: 12px; }
@media (hover: hover) { .jump .jb:hover { border-color: var(--primary); } }
.vote .pick { border-radius: 14px; }
/* Soft cards. */
.card, details, .rrow, .trk, .gl { border-radius: 14px; }
.lc, .solo { border-radius: 16px; }
/* The top row of tabs on a laptop: the page's own one in a tonal pill. */
@media (min-width: 641px) {
  nav.tabs a { border-radius: 10px 10px 0 0; }
  nav.tabs a[aria-current] { background: var(--tonal); color: var(--on-tonal); }
}
/* The phone's bar: no line over the page's tab, its icon lit in a pill. */
@media (max-width: 640px) {
  nav.tabs { background: var(--surface); }
  nav.tabs a { border-top: 0; margin: 0; padding: 6px 2px; }
  nav.tabs a[aria-current] { color: var(--text); font-weight: 600; }
  nav.tabs svg { width: 56px; height: 30px; padding: 4px 17px; border-radius: 999px; }
  nav.tabs a[aria-current] svg { background: var(--tonal); color: var(--on-tonal); }
  nav.tabs .dot { top: 5px; left: calc(50% + 12px); }
}
html.hcshell nav.tabs { background: var(--surface); }
html.hcshell nav.tabs a { border-top: 0; margin: 0; padding: 6px 2px; }
html.hcshell nav.tabs a[aria-current] { color: var(--text); font-weight: 600; background: none; }
html.hcshell nav.tabs svg { width: 56px; height: 30px; padding: 4px 17px; border-radius: 999px; }
html.hcshell nav.tabs a[aria-current] svg { background: var(--tonal); color: var(--on-tonal); }
html.hcshell nav.tabs .dot { top: 5px; left: calc(50% + 12px); }
/* PIT WALL, SECOND PASS (5 Nov 2026, Asher: "pit wall for all"): what
   came after the kit - Home reimagined, its sponsor of the night, Live's
   sponsors, a night's Rearrange buttons - onto the same soft cards and
   outline buttons. Look only, as above. */
.hero { border-radius: 16px; }
.tile, .tn, #spnight .sp, .sponsors .sp, .late, .rclog { border-radius: 14px; }
@media (hover: hover) { #spnight a.sp:hover { border-color: var(--primary); } .sponsors a.sp:hover { border-color: var(--primary); } }
/* The club's links as outline buttons, as the Pit Wall mockup's Home has them. */
.social a { border-radius: 14px; background: transparent; }
/* The club's links as icons (5 Nov 2026): square buttons on Home, a row of
   small marks in the footer, each a finger wide. */
a.soc svg { display: block; width: 22px; height: 22px; fill: none; stroke: currentColor; stroke-width: 1.8;
            stroke-linecap: round; stroke-linejoin: round; }
a.soc svg .f { fill: currentColor; stroke: none; }
.social a.soc { width: 48px; min-height: 48px; padding: 0; justify-content: center; }
footer .links a.soc { display: inline-flex; align-items: center; justify-content: center; min-width: 40px; min-height: 40px; padding: 0; }
footer .links:has(a.soc) { gap: 4px 8px; }
@media (hover: hover) { .social a:hover { color: var(--text); background: var(--surface); } }
/* Up, Down, Rearrange cards, Put back the usual order: outline. */
.mvb, .mvgo { background: transparent; border-radius: 14px; font-weight: 700;
  -webkit-tap-highlight-color: transparent; transition: transform 0.08s ease, border-color 0.15s ease; }
@media (hover: hover) { .mvb:hover:not(:disabled), .mvgo:hover { border-color: var(--primary); } }
.mvb:active:not(:disabled), .mvgo:active { transform: scale(0.97); }
.hero:focus-visible, .tile:focus-visible, .social a:focus-visible, .sp:focus-visible, .trk:focus-visible,
.mvb:focus-visible, .mvgo:focus-visible, a.more:focus-visible { outline: 3px solid var(--ring); outline-offset: 2px; }
@media (prefers-reduced-motion: reduce) {
  .mvb, .mvgo { transition: none; } .mvb:active, .mvgo:active { transform: none; }
}
/* NO SIGNAL (14 Nov 2026, driver phone plan item 1): one strip under the
   header saying how old what's shown is, and everything below it dimmed so
   an old copy never looks live. Colours from the look's tokens only. */
.hcoff { display: flex; gap: 8px; align-items: flex-start; margin: 0 0 14px; padding: 10px 14px; border-radius: 14px;
         font-size: 0.9rem; color: var(--text); background: var(--surface); border: 1px solid var(--warn); }
.hcoff[hidden] { display: none; }
.hcoff > span:first-child { color: var(--warn); }
@supports (color: color-mix(in srgb, red 50%, blue)) {
  .hcoff { background: color-mix(in srgb, var(--warn) 14%, var(--surface)); }
}
html.hcoffline .wrap > :not(header):not(.hcoff):not(footer) { opacity: 0.55; filter: saturate(0.4); transition: opacity 0.2s ease; }
/* HOW OLD THE BOARD IS (item 3): a board the track stopped updating is
   dimmed, and twelve hours after the last race it folds away. */
.stale { opacity: 0.55; filter: saturate(0.4); }
.flagbar.lost { border-left-color: var(--muted); }
details.lastrace > summary { display: flex; align-items: center; min-height: 48px; padding: 0 16px; cursor: pointer;
  font-weight: 700; color: var(--text); background: var(--surface); border: 1px solid var(--border); border-radius: 14px; }
details.lastrace[open] > summary { margin-bottom: 10px; }
/* READABLE OUTDOORS (14 Nov 2026, driver phone plan item 6). Text size per
   phone - A, A+ (115%), A++ (130%) - and High contrast, in the dark or the
   light, on any club's look: pure white on black (or black on white), solid
   borders, and the club's colours swapped for ones that pass 4.5:1 or more.
   html.hc is more particular than the club's own :root colours, so it wins
   over them without touching them. */
html { font-size: calc(100% * var(--ts, 1)); }
body { font-size: calc(16px * var(--ts, 1)); }
html[data-ts="115"] { --ts: 1.15; }
html[data-ts="130"] { --ts: 1.3; }
/* Driver themes (15 Nov 2026): after the club's own rules, before High contrast's. */
${DRIVER_THEME_CSS}
${OWE_CSS}
html.hc { --bg: #000000; --surface: #000000; --row-alt: #000000; --text: #FFFFFF; --muted: #E6E6E6; --border: #FFFFFF;
  --primary: #FF66C4; --on-primary: #000000; --accent: #5CF0FF; --good: #5CFF9E; --bad: #FF8095; --warn: #FFD15C;
  --tonal: #000000; --on-tonal: #FFFFFF; --ring: #FFFFFF; }
html.hc.light, html.hc.hcl { --bg: #FFFFFF; --surface: #FFFFFF; --row-alt: #FFFFFF; --text: #000000; --muted: #222222; --border: #000000;
  --primary: #A3005A; --on-primary: #FFFFFF; --accent: #005F6B; --good: #006B2E; --bad: #A0001A; --warn: #7A5200;
  --tonal: #FFFFFF; --on-tonal: #000000; --ring: #000000; }
/* WHY (23 Nov 2026, bug hunt 24): a team colour is two classes
   (html.th-daylight.tc-blue), so it outranked the one-class html.hc above
   whatever the order, and High contrast in the dark drew links and accents
   in the deep Daylight blue on black - about 3:1. The colours a team rule
   sets are said again here at more classes, so High contrast always wins. */
html.hc.hc { --primary: #FF66C4; --on-primary: #000000; --accent: #5CF0FF; }
html.hc.hc.light, html.hc.hc.hcl { --primary: #A3005A; --on-primary: #FFFFFF; --accent: #005F6B; }
html.hc .card, html.hc .lc, html.hc .flagbar, html.hc .you, html.hc details, html.hc .hero { border: 2px solid var(--border); }
html.hc .you { border-color: var(--primary); }
html.hc #board tr.me td { outline: 2px solid var(--primary); outline-offset: -2px; }
html.hc .stale, html.hc.hcoffline .wrap > :not(header):not(.hcoff):not(footer) { opacity: 0.8; filter: none; }
/* One row (15 Nov 2026, Asher: "make the text size, contrast, and look
   buttons all fit on one row"): no wrapping; the A buttons keep their size,
   and Contrast and Look give way, cut short with "...", when a phone is
   narrow or the text is large. "Text" is for screen readers only now - the
   A buttons say what they are. */
.hcread { display: flex; flex-wrap: nowrap; align-items: center; gap: 5px; width: 100%; max-width: 100%; margin: 10px 0 0;
  font-size: 0.85rem; color: var(--muted); }
.hcread > span { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); white-space: nowrap; }
.hcread button { flex: none; min-height: 44px; min-width: 44px; padding: 0 9px; font: inherit; font-weight: 700; color: var(--text);
  background: transparent; border: 1px solid var(--border); border-radius: 12px; cursor: pointer; white-space: nowrap; }
.hcread button[data-hc], .hcread button[data-look] { flex: 0 1 auto; min-width: 0; overflow: hidden; text-overflow: ellipsis; }
.hcread button[aria-pressed="true"] { background: var(--primary); color: var(--on-primary); border-color: transparent; }
/* The Look sheet (driver themes, 15 Nov 2026). */
.hcthemes { position: fixed; inset: 0; z-index: 60; display: flex; align-items: flex-end; justify-content: center;
  background: rgba(0, 0, 0, 0.6); padding: 0 0 var(--sa-b); }
/* Done was half under the phone's own bottom bar (15 Nov 2026): 88vh counts
   the screen behind the browser's toolbar, so the sheet's bottom ran off the
   visible page. 88dvh is the page you can actually see, and Done sticks to
   the bottom of the sheet so it is always in full view, however long the
   list of looks. */
.hcthemes .sheet { width: 100%; max-width: 520px; max-height: 88vh; max-height: min(88dvh, calc(100% - 12px)); overflow-y: auto;
  background: var(--surface);
  color: var(--text); border: 1px solid var(--border); border-radius: 18px 18px 0 0;
  padding: 18px 16px 16px; }
.hcthemes h2 { margin: 0 0 4px; font-size: 1.25rem; }
.hcthemes h3 { margin: 16px 0 8px; font-size: 1rem; }
.hcthemes .note { margin: 0 0 12px; color: var(--muted); font-size: 0.9rem; }
.hcthemes .thgrid { display: grid; grid-template-columns: repeat(auto-fill, minmax(130px, 1fr)); gap: 8px; }
.hcthemes .thnote { margin: 0 0 12px; color: var(--muted); font-size: 0.9rem; }
.hcthemes .thbase { margin: 12px 0 6px; padding: 0; text-align: left; color: var(--muted); font-size: 0.9rem; font-weight: 600; }
.hcthemes .thgrid.team { grid-template-columns: repeat(auto-fill, minmax(104px, 1fr)); }
.hcthemes .thpick { display: flex; align-items: center; gap: 10px; min-height: 52px; padding: 6px 10px; font: inherit; font-weight: 600;
  text-align: left; color: var(--text); background: var(--bg); border: 1px solid var(--border); border-radius: 12px; cursor: pointer; }
.hcthemes .thpick[aria-pressed="true"] { border: 2px solid var(--primary); }
.hcthemes .thpick[aria-pressed="true"]::after { content: "\\2713"; margin-left: auto; color: var(--primary); font-weight: 800; }
.hcthemes .sw { position: relative; flex: none; display: inline-flex; align-items: center; justify-content: center; width: 38px; height: 38px;
  border-radius: 10px; border: 1px solid var(--border); font-weight: 800; font-size: 0.85rem; }
.hcthemes .sw .dot { position: absolute; right: -3px; bottom: -3px; width: 14px; height: 14px; border-radius: 50%; border: 2px solid var(--surface); }
.hcthemes .go { position: sticky; bottom: 0; width: 100%; margin-top: 16px; box-shadow: 0 10px 0 var(--surface), 0 -10px 16px var(--surface); }
/* A BOARD MADE FOR A PHONE (item 4): four columns under 480 px, the rest a
   tap away, the driver's own row stuck to the edge it scrolls off. */
.sr { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); white-space: nowrap; }
.ballc { margin: 6px 2px 0; }
.ballc .linkish { min-height: 44px; }
#board tr[data-row] { cursor: pointer; }
#board tr.me td { background: var(--tonal); }
#board tr.me td:first-child { box-shadow: inset 4px 0 0 var(--primary); }
#board tr.bmore td { padding: 4px 10px 12px 40px; background: var(--bg); }
#board .bm { display: flex; flex-wrap: wrap; gap: 6px; }
#board .bm span { display: flex; flex-direction: column; min-width: 72px; padding: 6px 10px; border: 1px solid var(--border); border-radius: 10px; background: var(--surface); }
#board .bm b { font-variant-numeric: tabular-nums; }
#board .bm i { font-style: normal; font-size: 0.62rem; font-weight: 700; letter-spacing: 0.1em; text-transform: uppercase; color: var(--muted); }
@media (min-width: 481px) { .ballc, #board tr.bmore { display: none; } #board tr[data-row] { cursor: default; } }
/* All columns on the board's own card (27 Nov 2026): the whole table scrolls sideways inside it. */
.ballc .bswipe { margin: 0 0 4px; font-size: 0.8rem; color: var(--muted); }
@media (max-width: 480px) {
  #board .card:not(.all) th:not(.k), #board .card:not(.all) td:not(.k):not(.bmc) { display: none; }
  #board .card:not(.all) { overflow: visible; }
  #board .card:not(.all) table { width: 100%; min-width: 0; }
  #board .card:not(.all) tr.me td { position: sticky; top: calc(var(--stick-t) + var(--owe-h, 0px)); bottom: calc(68px + var(--sa-b)); z-index: 2; }
  /* AT 115% AND 130% TEXT (19 Nov 2026, item 6): the four columns grew past
     the card and the last one touched its edge. The driver's name gives way
     (cut with "..."), the cells come in, and the last column keeps a margin. */
  #board .card:not(.all) td.kd { max-width: 0; width: 100%; overflow: hidden; text-overflow: ellipsis; }
  #board .card:not(.all) .kl { padding-right: 14px; }
  html[data-ts] #board .card:not(.all) th, html[data-ts] #board .card:not(.all) td:not(.bmc) { padding-left: 8px; padding-right: 8px; }
  html[data-ts] #board .card:not(.all) .kl { padding-right: 14px; }
}
/* YOUR CARD ON LIVE (item 4). The Following chip is the card's job on Live. */
body.has-you #follow { display: none; }
.you { margin: 0 0 12px; padding: 12px 14px; border-radius: 16px; background: var(--tonal); border: 1px solid var(--primary); }
.you[hidden] { display: none; }
.you .yw { display: flex; align-items: center; gap: 8px; font-size: 0.85rem; color: var(--on-tonal); }
.you .yw b { color: var(--text); font-size: 1rem; }
.you .chip { margin: 0; padding: 2px 9px; font-weight: 800; letter-spacing: 0.08em; text-transform: uppercase; background: var(--primary); color: var(--on-primary); border-color: transparent; }
.you .chip.ghost { background: transparent; color: var(--muted); border: 1px solid var(--border); }
.you .ym { display: grid; grid-template-columns: auto minmax(0, 1fr); gap: 4px 14px; align-items: center; margin-top: 6px; }
.you .yp { font-family: "Barlow Condensed", "Arial Narrow", "Roboto Condensed", sans-serif; font-stretch: condensed; font-weight: 800;
  font-size: 3.6rem; line-height: 0.9; font-variant-numeric: tabular-nums; }
.you .yp small { display: block; margin-top: 6px; font: 700 0.7rem/1.2 system-ui, sans-serif; letter-spacing: 0.06em; text-transform: uppercase; color: var(--muted); }
.you .ygs { display: grid; gap: 6px; min-width: 0; }
.you .yg { display: grid; grid-template-columns: 16px minmax(0, 1fr) auto; align-items: baseline; gap: 6px; }
.you .yg .ar { color: var(--muted); }
.you .yg .n { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; font-size: 0.9rem; }
.you .yg .t { font-family: "Barlow Condensed", "Arial Narrow", "Roboto Condensed", sans-serif; font-weight: 800; font-size: 1.35rem; font-variant-numeric: tabular-nums; }
.you .yg .t em { margin-left: 3px; font: 600 0.66rem system-ui, sans-serif; font-style: normal; color: var(--muted); }
.you .yg.ahead .t { color: var(--warn); }
.you .yg.behind .t { color: var(--good); }
.you .yl { position: relative; height: 16px; margin: 10px 4px 2px; }
.you .yl::before { content: ""; position: absolute; left: 0; right: 0; top: 7px; height: 2px; border-radius: 2px; background: var(--border); }
.you .ydot { position: absolute; top: 3px; width: 10px; height: 10px; margin-left: -5px; border-radius: 50%; background: var(--muted); }
.you .ydot.me { top: 1px; width: 14px; height: 14px; margin-left: -7px; background: var(--primary); }
.you .ys { display: grid; grid-template-columns: repeat(4, 1fr); margin-top: 8px; padding-top: 8px; border-top: 1px solid var(--border); text-align: center; }
.you .ys b { display: block; font-family: "Barlow Condensed", "Arial Narrow", "Roboto Condensed", sans-serif; font-weight: 800; font-size: 1.1rem; font-variant-numeric: tabular-nums; }
.you .ys b.best { color: var(--accent); }
.you .ys span { font-size: 0.6rem; font-weight: 700; letter-spacing: 0.1em; text-transform: uppercase; color: var(--muted); }
.you .yx { margin-top: 8px; font-size: 0.85rem; color: var(--muted); }
/* ONTO THE HOME SCREEN (item 7), INSIDE ANOTHER APP'S BROWSER (item 16),
   and WHICH ALERTS (item 9). */
.hcinst { margin: 0 0 14px; }
.hcinst-acts { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; margin-top: 10px; }
.hcinst-acts .go { min-height: 44px; padding: 0 18px; }
/* Every race night in the calendar, and Add my races (item 10). */
.nn-feed, .myraces-cal { display: inline-flex; align-items: center; min-height: 44px; }
.hcinapp { margin: 10px 0; padding: 10px 12px; border-radius: 12px; border: 1px solid var(--warn); background: var(--surface); }
.hcinapp .hcinapp-chrome { display: flex; align-items: center; justify-content: center; min-height: 44px; margin-top: 8px; text-decoration: none; }
.hcinapp .linkish { min-height: 36px; }
.akinds { display: grid; gap: 4px; margin-top: 8px; }
.akinds .chk { min-height: 40px; display: flex; align-items: center; gap: 10px; }
/* RACING TONIGHT? on Home (item 22), and Me's email link (item 17). */
.rtw-steps { margin: 8px 0 0; padding-left: 22px; }
.rtw-steps li { margin: 10px 0; }
.rtw-steps .more { display: inline-flex; align-items: center; min-height: 44px; margin-left: 4px; }
.rtw .more { display: inline-flex; align-items: center; min-height: 44px; }
/* Who this phone follows, under the driver's own name on Me (item 2). */
.me-following { display: flex; flex-wrap: wrap; align-items: center; gap: 0 8px; font-size: 0.85rem; color: var(--muted); }
.me-following b { color: var(--text); font-weight: 600; }
.me-following .linkish { min-height: 44px; font-size: 0.85rem; }
.rtw-steps li.done b::after { content: " \\2713"; color: var(--good); }
.rtw-set { margin: 0 0 12px; padding: 12px 14px; border-radius: 14px; background: var(--surface); border: 1px solid var(--border); color: var(--good); font-weight: 700; }
.mn-mail { margin-top: 14px; }
.mn-mail > summary { min-height: 44px; display: flex; align-items: center; cursor: pointer; font-weight: 600; color: var(--accent); }
.mn-mail input { font-size: 16px; }
/* THE PAGES AFTER A DEPLOY (item 21): the kit's primary, above the bar. */
.hcnew { position: fixed; left: 50%; transform: translateX(-50%); bottom: calc(84px + var(--sa-b)); z-index: 40;
         min-height: 44px; padding: 0 18px; border: 0; border-radius: 999px; font: inherit; font-weight: 700;
         background: var(--primary); color: var(--on-primary); box-shadow: 0 8px 24px rgba(0, 0, 0, 0.35); cursor: pointer; }
@media (min-width: 641px) { .hcnew { bottom: 24px; } }
`;

/**
 * PINCH-ZOOM IS BACK (14 Nov 2026, driver phone plan item 6, Asher: "you
 * can add pinch to zoom and high contrast"). From 6 Nov to 14 Nov the pages
 * turned zoom off ("don't allow for pinch and zoom on relay"), because a
 * pinch at the track left drivers stuck half-zoomed on a board meant to
 * fit - and that shut out everybody who needs bigger text. The viewport
 * tag allows zoom again, and the old problems are fixed where they were:
 *  - Safari zooming into a box with small text the moment it is tapped:
 *    every text box and picker is at least 16px (VIEWPORT_JS);
 *  - a fast double tap on a button zooming: buttons, tabs and board rows
 *    are touch-action: manipulation, while a pinch anywhere still works;
 *  - stuck half-zoomed: a pinch back out. (A "Fit to screen" button did
 *    this from 14 Nov; it came up on its own, and went on 15 Nov 2026.)
 * The names stay (NO_ZOOM_HEAD, NO_ZOOM_JS) so every page that used them
 * gets the change.
 */
const NO_ZOOM_HEAD = `<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">
<style>.go, .btn, .page, .rtab, .share, nav a, nav button, #board tr, .me-chip, summary { touch-action: manipulation; }</style>`;

const NO_ZOOM_JS = `
// No box smaller than 16px when it is tapped (see PINCH-ZOOM IS BACK):
// bumped before it takes focus, so Safari has nothing to zoom into. A box
// already bigger (the PIN box) is left as it is.
function hcTypeable(el) {
  if (!el || !el.tagName) return false;
  const tag = String(el.tagName).toLowerCase();
  if (tag === 'select' || tag === 'textarea') return true;
  if (tag !== 'input') return false;
  const type = String(el.type || 'text').toLowerCase();
  return ['checkbox', 'radio', 'range', 'button', 'submit', 'reset', 'file', 'color', 'hidden', 'image'].indexOf(type) < 0;
}
function hcBigEnough(el) {
  try {
    if (hcTypeable(el) && parseFloat(getComputedStyle(el).fontSize) < 16) el.style.fontSize = '16px';
  } catch (e) { /* left as it is */ }
}
try {
  document.addEventListener('pointerdown', (e) => hcBigEnough(e.target), true);
  document.addEventListener('focusin', (e) => hcBigEnough(e.target), true);
} catch (e) { /* no events here */ }

// NO FIT TO SCREEN BUTTON (15 Nov 2026, Asher: "fit to screen keeps
// poping up at top of relay. get rid of it"): the button that offered to
// undo a zoom came up on its own on phones that were not zoomed in by the
// driver. Gone; pinch-zoom itself stays (14 Nov 2026).
`;

// Portrait only (7 Nov 2026, Asher: "disable landscape mode web app wide"):
// ask the screen to stay upright. Only an installed app on Android grants
// it; everywhere else it is refused, quietly, and the style's "Turn your
// phone upright" covers a phone held sideways.
const PORTRAIT_JS = `${CLOCK_JS}
try {
  if (screen.orientation && typeof screen.orientation.lock === 'function') {
    const asked = screen.orientation.lock('portrait');
    if (asked && typeof asked.catch === 'function') asked.catch(() => {});
  }
} catch (e) { /* not allowed here */ }
`;

/** Shared by every page: escaping, time formatting, and polling that stops when nobody is looking. */
const COMMON_JS = NO_ZOOM_JS + PORTRAIT_JS + `
const CLUB = document.body.dataset.club;
// What a person reads, where CLUB is what addresses are built from. Only
// the night's card draws it so far; it is here rather than in that page's
// own script because the shell is what knows it.
const CLUB_NAME = document.body.dataset.clubName || '';
const stamp = document.getElementById('stamp');
// THE HOME-SCREEN ICON'S ONE BAR (1 Nov 2026, see ONE BAR in the style).
// SHELL: this is the page holding the bar. FRAMED: this page is shown under
// it, so it takes the screen's insets from the bar's page (a page in a
// frame may be told none). Neither, on a phone, opened from the icon: go
// to the bar's page, which shows this one under it - before this page is
// first drawn, since this runs as its markup finishes.
const SHELL = (function () { try { return document.documentElement.classList.contains('hcshell'); } catch (e) { return false; } })();
const FRAMED = (function () {
  const d = document.documentElement;
  if (SHELL) return false;
  try {
    if (window.top !== window) {
      // Under the bar's page, or under a Live page holding the bar while it
      // listens (hcHold).
      const pc = parent.document.documentElement.classList;
      if (!pc.contains('hcshell') && !pc.contains('hcheld')) return false;
      d.classList.add('framed');
      const probe = parent.document.getElementById('hcprobe');
      if (probe) {
        const cs = parent.getComputedStyle(probe);
        d.style.setProperty('--sa-t', cs.paddingTop);
        d.style.setProperty('--sa-r', cs.paddingRight);
        d.style.setProperty('--sa-b', cs.paddingBottom);
        d.style.setProperty('--sa-l', cs.paddingLeft);
      }
      return true;
    }
    const m = (q) => typeof window.matchMedia === 'function' && window.matchMedia(q).matches;
    const app = m('(display-mode: standalone)') || m('(display-mode: fullscreen)') || navigator.standalone === true;
    if (app && m('(max-width: 640px)') && CLUB) {
      d.classList.add('hcleaving');
      setTimeout(() => d.classList.remove('hcleaving'), 3000);
      location.replace('/c/' + encodeURIComponent(CLUB) + '/app#' + encodeURIComponent(location.pathname + location.search + location.hash));
    }
  } catch (e) { /* the page as it is */ }
  return false;
})();

const esc = (v) => String(v ?? '').replace(/[&<>"']/g, (c) => (
  { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]
));

// A lap's sector times from a split loop, "S1 3.41 · S2 6.02" - or
// nothing, for a club without one or a document from before them.
function sectors(list) {
  if (!Array.isArray(list) || list.length < 2 || !list.every((ms) => typeof ms === 'number' && ms > 0)) return '';
  return list.map((ms, i) => 'S' + (i + 1) + ' ' + hcHundredths(ms)).join(' \u00b7 ');
}

// WHY (23 Nov 2026, bug hunt 24): a sector time in seconds to two places,
// rounded half up from whole ms as the announcer and the laptop round it
// (12315 ms is 12.32). toFixed(2) rounds the binary double, so 12.315 came
// out 12.31 on the phone while the PC said 12.32.
function hcHundredths(ms) {
  const c = Math.floor((Math.round(Number(ms)) + 5) / 10);
  return Math.floor(c / 100) + '.' + String(c % 100).padStart(2, '0');
}

function lap(ms) {
  if (typeof ms !== 'number' || ms <= 0) return '-';
  if (ms < 60000) return (ms / 1000).toFixed(3);
  const m = Math.floor(ms / 60000);
  return m + ':' + (ms % 60000 / 1000).toFixed(3).padStart(6, '0');
}

function clock(ms) {
  if (typeof ms !== 'number' || ms <= 0) return '-';
  const m = Math.floor(ms / 60000);
  const s = Math.floor(ms % 60000 / 1000);
  return m + ':' + String(s).padStart(2, '0');
}

// LAST SEEN, DRAWN AT ONCE (1 Nov 2026, Asher on his iPhone: "nav tabs still
// flicker when clicking", "the content above it flashes into place"). Every
// tab is its own page, and every page used to open as an empty frame saying
// Loading... until its first read of the club's data came back. Now each
// read that comes back is kept on the phone (sessionStorage: this window
// only, gone when it is closed), and a page that opens answers its first
// reads from those copies, so it is drawn before it is first shown. A fresh
// read follows at once (readFirst() below), as it always did. Copies over ten
// minutes old are not used, the race state's not over thirty seconds, the
// captions' never, and nothing over a megabyte is kept. "Nothing published
// yet" (404) is kept as such; a busy or broken relay is not.
const SEEN = 'hc-seen-' + CLUB + ':';
const SEEN_FOR_MS = 600000;
const STATE_FOR_MS = 30000;
const SEEN_FRESH_MS = 2000;
const SEEN_MAX_CHARS = 1000000;
// True only while the page is first being drawn: the script and the reads
// that answer from copies, which all finish before the timer fires.
let warm = true;
let warmed = 0;
let warmAt = 0;
setTimeout(() => { warm = false; }, 0);

function seenFor(path) {
  if (path.indexOf('/snapshot/captions') === 0) return 0;
  return path === '/snapshot/state' ? STATE_FOR_MS : SEEN_FOR_MS;
}

function seenRead(path) {
  const forMs = seenFor(path);
  if (forMs === 0) return null;
  try {
    const kept = JSON.parse(sessionStorage.getItem(SEEN + path) || 'null');
    if (!kept || typeof kept.at !== 'number' || kept.at > Date.now() || Date.now() - kept.at > forMs) return null;
    return kept;
  } catch (e) { return null; }
}

function seenKeep(path, body, missing) {
  if (seenFor(path) === 0) return;
  let raw = '';
  try { raw = JSON.stringify(missing ? { at: Date.now(), missing: true } : { at: Date.now(), body: body }); } catch (e) { return; }
  try {
    if (raw.length > SEEN_MAX_CHARS) { sessionStorage.removeItem(SEEN + path); return; }
    sessionStorage.setItem(SEEN + path, raw);
  } catch (e) {
    // Full: start again with only this one rather than keep stale copies.
    try {
      for (let i = sessionStorage.length - 1; i >= 0; i--) {
        const key = sessionStorage.key(i);
        if (key && key.indexOf(SEEN) === 0) sessionStorage.removeItem(key);
      }
      sessionStorage.setItem(SEEN + path, raw);
    } catch (again) { /* the page still works, it just draws after its read */ }
  }
}

// Which reads a page makes, kept per page so that touching its tab can make
// them ahead (see the tab bar below).
const READS = 'hc-reads-' + CLUB + ':';
function readsOf(page) {
  try {
    const list = JSON.parse(sessionStorage.getItem(READS + page) || '[]');
    return Array.isArray(list) ? list.filter((p) => typeof p === 'string').slice(0, 8) : [];
  } catch (e) { return []; }
}
// page: whose read it is, when not this page's own - a read made ahead for
// the tab being touched is that tab's, and filed here it had every page's
// list filling with the others' reads.
function noteRead(path, page) {
  if (seenFor(path) === 0) return;
  const whose = page || hcNorm(location.pathname);
  const list = readsOf(whose);
  if (list.indexOf(path) >= 0) return;
  list.push(path);
  try { sessionStorage.setItem(READS + whose, JSON.stringify(list.slice(-8))); } catch (e) { /* no reading ahead */ }
}

// Runs a page's first read, and once more straight after if it was drawn
// from a copy, so the copy is on screen only as long as one read takes.
function readFirst(load) {
  const before = warmed;
  const done = load();
  if (warmed > before) setTimeout(load, 0);
  return done;
}

// THE RELAY'S CLOCK (8 Nov 2026, timing review): a snapshot's answer
// carries the relay's time to the millisecond (x-relay-now), so a page can
// tell how long ago something the relay stamped happened - a lap's lapAt -
// whatever this phone's own clock says. relayAhead is the relay's clock
// minus this phone's, taken at the middle of the read; null until an
// answer has said.
let relayAhead = null;
function learnRelayClock(response, asked, answered) {
  try {
    const raw = response && response.headers && typeof response.headers.get === 'function' ? response.headers.get('x-relay-now') : null;
    const at = raw === null || raw === undefined || raw === '' ? NaN : Number(raw);
    if (Number.isFinite(at) && at > 0) relayAhead = at - (asked + answered) / 2;
  } catch (e) { /* not told: what is known stays */ }
}
// The relay's time now, or null when no answer has said what it is.
function relayClock() {
  return relayAhead === null ? null : Date.now() + relayAhead;
}
// WHY (23 Nov 2026, bug hunt 24): how old a time the relay stamped is, on
// the relay's clock (this phone's own until an answer has said). Home's
// "On track now", Live's on-air mark and the Live tab's red dot used to take
// the phone's clock from the relay's stamp, so a phone two minutes fast
// never showed a running race on Home, and a slow one kept a laptop that had
// gone quiet "On track now" while Live already said it had lost touch.
// NaN for a time it can't read, which is never fresh.
function hcRelayAge(at) {
  if (!(at > 0)) return NaN;
  const now = relayClock();
  return (now === null ? Date.now() : now) - at;
}

// WHEN SAID, IN WORDS A DRIVER READS (14 Nov 2026, driver phone plan
// items 1 and 3). A time today is just the time; any other day says which,
// so "7:14 PM" from last night never reads as this evening.
// A day as YYYY-MM-DD, in the club's zone when the laptop said it (item 15).
function hcYmd(d) {
  try { return d.toLocaleDateString('en-CA', { year: 'numeric', month: '2-digit', day: '2-digit' }); } catch (e) { return ''; }
}
function hcSameDay(a, b) {
  const x = hcYmd(a);
  return x !== '' && x === hcYmd(b);
}
function whenSaid(at) {
  const d = new Date(at);
  if (!(at > 0) || isNaN(d)) return '';
  const time = d.toLocaleTimeString([], { hour12: HC_H12, hour: 'numeric', minute: '2-digit' }) + (typeof hcZoneWord === 'function' ? hcZoneWord(d) : '');
  if (hcSameDay(d, new Date())) return time;
  return d.toLocaleDateString([], { weekday: 'short', day: 'numeric', month: 'short' }) + ', ' + time;
}
// IS IT TONIGHT? (14 Nov 2026, driver phone plan item 3). A night's own day
// ("2026-11-06", or any time that day) against today - with the small hours
// still counting as the night before, so a race at 11 PM is tonight's at
// 1 AM. On 14 Nov a night from 6 Nov still said "Tonight" and Schedule said
// "Today" for a race day a week old.
function hcIsTonight(dayOrTime) {
  if (typeof dayOrTime !== 'string' || dayOrTime === '') return false;
  // A day as the club writes it is already the club's day; a time becomes one.
  // WHY (23 Nov 2026, bug hunt 24): a time is read as the race night it
  // falls in, six hours back, on both sides. The old code only moved the
  // reader's clock, so a race started at 00:20 on Saturday - Friday's night -
  // was "today" all of Saturday, and Schedule said "Today" for a finished night.
  if (!/^\\d{4}-\\d{2}-\\d{2}$/.test(dayOrTime)) {
    const at = new Date(dayOrTime).getTime();
    if (isNaN(at)) return false;
    const SIX_H = 6 * 3600 * 1000;
    const night = hcYmd(new Date(at - SIX_H));
    // Now as new Date() reads it, as the written-day branch below does, so
    // the whole function asks one clock (23 Nov 2026, bug hunt 24).
    return night !== '' && night === hcYmd(new Date(new Date().getTime() - SIX_H));
  }
  const day = dayOrTime;
  const now = new Date();
  if (day === hcYmd(now)) return true;
  let hour = now.getHours();
  try { hour = Number(now.toLocaleTimeString('en-GB', { hour: '2-digit', hour12: false }).slice(0, 2)); } catch (e) { /* the phone's */ }
  return hour < 6 && day === hcYmd(new Date(now.getTime() - 24 * 3600 * 1000));
}
// IS THIS RACE DAY TONIGHT? (15 Nov 2026, bug hunt 21 #6) A day's own
// startedUtc is when it was made on the laptop - often the night before, or
// on day one of a two-day meeting - so on its own a day opened yesterday read
// "Last race day" all through today's racing. Any sign of the day being in
// use tonight counts: when it was made, when the laptop last sent the
// running order (it sends it while it is open with the day current), or a
// race in it started tonight. A week-old day nobody has opened since has
// none of them.
// A send today only counts for a day made in the last four days (20 Nov
// 2026): a laptop left open on last week's day sends it again every evening,
// and Home said "Race Day 13 Nov 2026 is on today" on the 20th. Four days
// still covers a weekend, or a three-day meeting, before its first race.
function hcDayIsTonight(doc, publishedAt) {
  const HC_DAY_KEPT_MS = 4 * 24 * 3600 * 1000;
  const ev = doc && doc.event ? doc.event : {};
  const made = typeof ev.startedUtc === 'string' ? new Date(ev.startedUtc).getTime() : NaN;
  const sent = typeof publishedAt === 'string' ? new Date(publishedAt).getTime() : NaN;
  const sendCounts = !(made > 0) || !(sent > 0) || sent - made <= HC_DAY_KEPT_MS;
  const seen = [ev.startedUtc, sendCounts ? publishedAt : ''];
  for (const l of (doc && Array.isArray(doc.lines) ? doc.lines : [])) seen.push(l && l.startedUtc);
  return seen.some((t) => typeof t === 'string' && t !== '' && hcIsTonight(t));
}
// The short form, for a big number in a small space: the time today, else
// the day and the time ("Thu 7:14 PM").
function whenShort(at) {
  const d = new Date(at);
  if (!(at > 0) || isNaN(d)) return '';
  const time = d.toLocaleTimeString([], { hour12: HC_H12, hour: 'numeric', minute: '2-digit' });
  return hcSameDay(d, new Date()) ? time : d.toLocaleDateString([], { weekday: 'short' }) + ' ' + time;
}
// "40 s ago", "3 min ago", "2 h ago".
function agoShort(at) {
  const s = Math.max(0, Math.round((Date.now() - at) / 1000));
  if (s < 60) return s + ' s ago';
  if (s < 3600) return Math.round(s / 60) + ' min ago';
  return Math.round(s / 3600) + ' h ago';
}

// NO SIGNAL (14 Nov 2026, driver phone plan item 1). A track is a metal
// building full of phones, and the worst signal comes exactly when most
// people are checking. A page that loses the relay keeps drawing what it
// last had - kept on this phone (localStorage, up to twelve hours, never a
// driver's own night: those are read with their badge code and stay out of
// it) - dimmed, under one strip that says how old it is. It never passes the
// old copy off as live: the strip stays until a read comes back.
//
// While it can't reach the relay a page asks less often (2, 4, 8, then every
// 15 seconds) and at once when the phone says it is back online or the page
// is looked at again, rather than hammering a network that isn't there.
//
// The words are plain: drivers think of the club, not of a relay.
const HC_LAST = 'hc-last-' + CLUB + ':';
const HC_LAST_FOR_MS = 12 * 3600 * 1000;
const HC_LAST_MAX_CHARS = 300000;
const HC_LAST_EVERY_MS = 5000;
const HC_LAST_MOST = 40;
const hcNet = { since: 0, fails: 0, nextTry: 0, why: '', shownAt: 0, lastWrite: {} };

// The copies are only ever a fallback, and every club on this address
// shares one storage (Bug hunt 18): left alone they filled it over weeks,
// and then nothing on the phone could be remembered - not even who is
// signed in. So each page drops the ones too old to be shown and all but
// this club's newest HC_LAST_MOST, and a full storage drops them all.
function hcLastSweep(everything) {
  try {
    const keys = [];
    for (let i = 0; i < localStorage.length; i++) {
      const k = localStorage.key(i);
      if (k && k.indexOf('hc-last-') === 0) keys.push(k);
    }
    const now = Date.now();
    const mine = [];
    for (const k of keys) {
      const m = everything ? null : /^[{]"at":([0-9]+)[,}]/.exec(String(localStorage.getItem(k) || '').slice(0, 40));
      const at = m ? Number(m[1]) : NaN;
      if (!(at <= now) || now - at > HC_LAST_FOR_MS) localStorage.removeItem(k);
      else if (k.indexOf(HC_LAST) === 0) mine.push([at, k]);
    }
    mine.sort((a, b) => b[0] - a[0]);
    for (const old of mine.slice(HC_LAST_MOST)) localStorage.removeItem(old[1]);
  } catch (e) { /* nothing kept to sweep */ }
}
hcLastSweep(false);

function hcLastKeep(path, body) {
  if (seenFor(path) === 0) return;
  const now = Date.now();
  if (hcNet.lastWrite[path] && now - hcNet.lastWrite[path] < HC_LAST_EVERY_MS) return;
  hcNet.lastWrite[path] = now;
  let raw;
  try { raw = JSON.stringify({ at: now, body: body }); } catch (e) { return; }
  try {
    if (raw.length > HC_LAST_MAX_CHARS) { localStorage.removeItem(HC_LAST + path); return; }
    localStorage.setItem(HC_LAST + path, raw);
  } catch (e) {
    hcLastSweep(true);
    try { localStorage.setItem(HC_LAST + path, raw); } catch (e2) { /* no copy for next time */ }
  }
}
function hcLastRead(path) {
  try {
    const kept = JSON.parse(localStorage.getItem(HC_LAST + path) || 'null');
    if (!kept || typeof kept.at !== 'number' || kept.at > Date.now() || Date.now() - kept.at > HC_LAST_FOR_MS) return null;
    return kept;
  } catch (e) { return null; }
}
function hcBackoffMs() {
  return Math.min(15000, 2000 * Math.pow(2, Math.max(0, hcNet.fails - 1)));
}
// The words for the strip, and for a page with nothing to show.
function offlineNote(at, why) {
  const first = why === 'busy' ? 'The club\\u2019s live pages didn\\u2019t answer.' : 'No signal.';
  const what = at > 0 ? ' Showing what we had at ' + whenSaid(at) + ' (' + agoShort(at) + ').' : '';
  return first + what + ' Trying again\\u2026';
}
function hcStrip() {
  let el = document.getElementById('hcoff');
  if (!el) {
    el = document.createElement('div');
    el.id = 'hcoff';
    el.className = 'hcoff';
    el.setAttribute('role', 'status');
    const header = document.querySelector('.wrap > header');
    if (header && header.parentNode) header.parentNode.insertBefore(el, header.nextSibling);
    else document.body.insertBefore(el, document.body.firstChild);
  }
  return el;
}
function hcPaintNet() {
  const off = hcNet.since > 0;
  try { document.documentElement.classList.toggle('hcoffline', off && hcNet.shownAt > 0); } catch (e) { /* no page to dim */ }
  try {
    const el = off ? hcStrip() : document.getElementById('hcoff');
    if (!el) return;
    el.hidden = !off;
    if (off) el.innerHTML = '<span aria-hidden="true">\\u26A0</span><span>' + esc(offlineNote(hcNet.shownAt, hcNet.why)) + '</span>';
  } catch (e) { /* no page to show it on */ }
}
function hcNetOk() {
  if (hcNet.since === 0) return;
  hcNet.since = 0;
  hcNet.fails = 0;
  hcNet.nextTry = 0;
  hcNet.shownAt = 0;
  hcCount('offline_recovered');
  hcPaintNet();
}
function hcNetFail(why) {
  if (hcNet.since === 0) { hcNet.since = Date.now(); hcCount('offline_shown'); }
  hcNet.why = why;
  // Only a phone with no network waits between tries: a relay that answered
  // busy is there, and the next redraw asks it again as it always did.
  if (why === 'net') {
    hcNet.fails += 1;
    hcNet.nextTry = Date.now() + hcBackoffMs();
  }
}
// Back online, or looked at again: try now rather than at the next step.
try { addEventListener('online', () => { hcNet.nextTry = 0; }); } catch (e) { /* no window events here */ }
document.addEventListener('visibilitychange', () => { if (!document.hidden) hcNet.nextTry = 0; });
setInterval(() => { if (hcNet.since > 0) hcPaintNet(); }, 5000);

// HOW DRIVERS USE THE PAGES (14 Nov 2026, driver phone plan item 20):
// a count per club per day of a few fixed events - nothing about who, no
// badge, no phone, no page address. At most one of each per page load,
// sent together once a minute and when the page is hidden; lost if the
// send fails, never retried.
const hcCounted = {};
let hcCounts = [];
function hcCount(event) {
  if (typeof event !== 'string' || hcCounted[event]) return;
  hcCounted[event] = true;
  hcCounts.push(event);
}
// WHICH PAGES, AND HOW LONG (19 Nov 2026, app usage plan round 5): one
// view_<page> a page load, by the page's name from a fixed list - never the
// address, so no race, night or driver in it - and, for the window the
// phone opened (not a page inside it), one visit_<band> the first time it
// goes out of sight, from the time it was on screen. Nothing kept on the
// phone: the time is a number in this page's memory.
const HC_VIEW_PAGES = ['home', 'live', 'schedule', 'results', 'standings', 'badges', 'tracks', 'checkin', 'mynight', 'cookies', 'night', 'garage', 'family', 'app', 'signup', 'manage', 'card'];
function hcViewName(path) {
  const parts = String(path || '').split('/').filter((p) => p.length > 0);
  if (parts.length < 2 || parts[0] !== 'c') return 'other';
  if (parts.length === 2) return 'home';
  return HC_VIEW_PAGES.indexOf(parts[2]) >= 0 ? parts[2] : 'other';
}
function hcVisitBand(ms) {
  return ms < 30000 ? 'lt30s' : ms < 300000 ? '30sto5m' : 'gt5m';
}
try { hcCount('view_' + hcViewName(location.pathname)); } catch (e) { /* never worth an error */ }
let hcSeenFrom = document.hidden ? 0 : Date.now();
let hcSeenMs = 0;
let hcVisitCounted = false;
document.addEventListener('visibilitychange', () => {
  try {
    if (window.top !== window) return;
    if (!document.hidden) { hcSeenFrom = Date.now(); return; }
    if (hcSeenFrom > 0) { hcSeenMs += Date.now() - hcSeenFrom; hcSeenFrom = 0; }
    if (hcSeenMs > 0 && !hcVisitCounted) { hcVisitCounted = true; hcCount('visit_' + hcVisitBand(hcSeenMs)); }
  } catch (e) { /* never worth an error */ }
});
function hcSendCounts() {
  if (hcCounts.length === 0 || !CLUB) return;
  const events = hcCounts.slice(0, 20);
  hcCounts = [];
  try {
    const url = '/api/v1/c/' + encodeURIComponent(CLUB) + '/count';
    const body = JSON.stringify({ events: events });
    if (navigator.sendBeacon && navigator.sendBeacon(url, new Blob([body], { type: 'application/json' }))) return;
    fetch(url, { method: 'POST', headers: { 'content-type': 'application/json' }, body: body, keepalive: true }).catch(() => {});
  } catch (e) { /* not counted */ }
}
setInterval(hcSendCounts, 60000);
document.addEventListener('visibilitychange', () => { if (document.hidden) hcSendCounts(); });

// RACE VIDEO (14 Nov 2026, race video plan V3, V7, V8): a race's moment in
// the club's YouTube stream, played in a sheet over the page. The relay
// works the moment out (video.ts) and hands the page {id, t, end, laps?,
// best?}. Nothing comes from YouTube until a tap: the button is plain kit,
// with no thumbnail. The player is YouTube's privacy-enhanced one, and the
// lap list seeks it by postMessage, so no YouTube script runs in our page.
const HC_YT = 'https://www.youtube-nocookie.com';
function hcVideoOk(v) {
  return !!v && typeof v === 'object' && typeof v.id === 'string' && /^[A-Za-z0-9_-]{11}$/.test(v.id)
    && typeof v.t === 'number' && typeof v.end === 'number';
}
// The player's address, opening at "from" (the race's start unless a lap was asked for).
function hcVideoSrc(v, from) {
  return HC_YT + '/embed/' + encodeURIComponent(v.id) + '?start=' + Math.max(0, Math.floor(from)) + '&end=' + Math.ceil(v.end)
    + '&playsinline=1&rel=0&enablejsapi=1&autoplay=1&controls=0&origin=' + encodeURIComponent(location.origin);
}
function hcVideoYouTube(v, t) {
  return 'https://www.youtube.com/watch?v=' + encodeURIComponent(v.id) + '&t=' + Math.max(0, Math.floor(t)) + 's';
}
// OPEN IN YOUTUBE AT THIS RACE (28 Nov 2026, stream setup plan S4.3,
// decision 5; Asher: "show it"). WHY: when YouTube wouldn't let a video play
// on other sites, the relay dropped it and drivers got nothing at all. Now,
// when the laptop knows the video plays on YouTube's own site (Unlisted or
// Public, only embedding off), the relay marks it openOnly, and every Watch
// button becomes a plain link to YouTube at that moment - on a phone it
// opens the YouTube app. Never the embedded player, which can't play it,
// and no Share: shares never carry YouTube's link from here.
function hcVideoOpenOnly(v) {
  return hcVideoOk(v) && v.openOnly === true;
}
function hcVideoLink(v, label, spoken, from, primary) {
  const a = hcVel('a', (primary ? 'go' : 'go quiet') + ' hcvbtn hcvopen', label);
  a.href = hcVideoYouTube(v, typeof from === 'number' ? from : v.t);
  a.target = '_blank';
  a.rel = 'noopener';
  a.setAttribute('aria-label', spoken);
  a.addEventListener('click', () => hcCount('video_youtube_app'));
  return a;
}
// Said once under the link(s), so the jump to YouTube is no surprise.
function hcVideoOnYouTubeNote() {
  return hcVel('p', 'note hcvsrc hcvonyt', 'This club\\u2019s videos play on YouTube\\u2019s own site.');
}
function hcVideoSeek(frame, t) {
  try {
    frame.contentWindow.postMessage(JSON.stringify({ event: 'command', func: 'seekTo', args: [t, true] }), HC_YT);
  } catch (e) { /* the player isn't there yet */ }
}
// PLAYS ON THE TAP (29 Nov 2026, Asher: "I don't want click play on the
// video or see the youtube controls. can we make it auto play after
// clicking the watch button?"). WHY: the player opened with YouTube's own
// controls and, on most phones, waiting for a second tap on its play
// button - a phone won't let a video start with sound inside another site's
// frame. Now it's asked to play as it loads; if it hasn't started a moment
// later it plays muted (which every phone allows) and a "Tap for sound"
// button turns the sound on. Spoken to by postMessage, as the lap list is,
// so still no YouTube script runs in our page.
function hcVideoAutoplay(frame, box) {
  const say = (func, args) => {
    try { frame.contentWindow.postMessage(JSON.stringify({ event: 'command', func: func, args: args || [] }), HC_YT); } catch (e) { /* not there yet */ }
  };
  let playing = false, muted = false;
  const sound = hcVel('button', 'go quiet hcvsound', 'Tap for sound');
  sound.type = 'button';
  sound.hidden = true;
  sound.setAttribute('aria-label', 'Turn the video\u2019s sound on');
  sound.addEventListener('click', () => { say('unMute'); say('setVolume', [100]); say('playVideo'); });
  box.appendChild(sound);
  const heard = (e) => {
    if (!frame.isConnected) { try { removeEventListener('message', heard); } catch (x) { /* gone */ } return; }
    if (e.origin !== HC_YT || e.source !== frame.contentWindow) return;
    let d = null;
    try { d = typeof e.data === 'string' ? JSON.parse(e.data) : e.data; } catch (x) { return; }
    const info = d && d.info;
    if (!info || typeof info !== 'object') return;
    if (info.playerState === 1) playing = true;
    if (typeof info.muted === 'boolean') muted = info.muted;
    sound.hidden = !(playing && muted);
  };
  try { addEventListener('message', heard); } catch (e) { /* no messages: YouTube's own player is all there is */ }
  frame.addEventListener('load', () => {
    try { frame.contentWindow.postMessage(JSON.stringify({ event: 'listening', id: 'hc', channel: 'widget' }), HC_YT); } catch (e) { /* not there */ }
    say('playVideo');
    setTimeout(() => {
      if (playing || !frame.isConnected) return;
      say('mute');
      say('playVideo');
      sound.hidden = false;
    }, 1500);
  });
}
function hcVel(tag, cls, text) {
  const e = document.createElement(tag);
  if (cls) e.className = cls;
  if (text) e.textContent = text;
  return e;
}
// A Watch button, drawn the same everywhere (V2): the kit's quiet button
// with a play mark, or the primary one for Watch live. With no signal it
// says so and waits (V7) - checked as it is tapped too.
function hcVideoButton(label, spoken, onTap, primary) {
  const b = hcVel('button', (primary ? 'go' : 'go quiet') + ' hcvbtn');
  b.type = 'button';
  const show = () => {
    const off = typeof navigator === 'object' && navigator.onLine === false;
    b.disabled = off;
    b.textContent = off ? 'Needs signal' : '\\u25B6 ' + label;
    b.setAttribute('aria-label', off ? spoken + ' (needs signal)' : spoken);
  };
  show();
  try { addEventListener('online', show); addEventListener('offline', show); } catch (e) { /* stays as drawn */ }
  b.addEventListener('click', () => { show(); if (!b.disabled) onTap(b); });
  return b;
}
let hcVideoShut = null;
// The sheet. o: title (the race), when, finish ("You finished P3"), from
// (seconds, for Jump to my best lap), where (for the count).
function hcVideoSheet(v, o) {
  // An open-only video (S4.3) never gets the embedded player.
  if (!hcVideoOk(v) || hcVideoOpenOnly(v)) return null;
  if (hcVideoShut) hcVideoShut(false);
  o = o || {};
  const back = document.activeElement;
  const wrap = hcVel('div', 'hcvideo');
  wrap.setAttribute('role', 'dialog');
  wrap.setAttribute('aria-modal', 'true');
  wrap.setAttribute('aria-labelledby', 'hcvideo-title');
  const sheet = hcVel('div', 'sheet');
  wrap.appendChild(sheet);
  const head = hcVel('div', 'hcvhead');
  const title = hcVel('h2', '', o.title || 'Race video');
  title.id = 'hcvideo-title';
  head.appendChild(title);
  const shut = hcVel('button', 'page hcvclose', 'Close');
  shut.type = 'button';
  head.appendChild(shut);
  sheet.appendChild(head);
  if (o.when || o.finish) sheet.appendChild(hcVel('p', 'when', [o.when, o.finish].filter(Boolean).join(' \\u00b7 ')));

  const box = hcVel('div', 'hcvplayer');
  sheet.appendChild(box);
  let frame = null;
  const from = typeof o.from === 'number' ? o.from : v.t;
  const play = (at) => {
    box.textContent = '';
    frame = document.createElement('iframe');
    frame.src = hcVideoSrc(v, at);
    frame.title = (o.title || 'Race video') + ', ' + CLUB_NAME;
    frame.setAttribute('allow', 'autoplay; encrypted-media; picture-in-picture; fullscreen');
    frame.setAttribute('referrerpolicy', 'strict-origin-when-cross-origin');
    box.appendChild(frame);
    hcVideoAutoplay(frame, box);
  };
  // Saving data (V8): say what it costs, and wait for a second tap.
  const saving = typeof navigator === 'object' && navigator.connection && navigator.connection.saveData === true;
  if (saving) {
    box.appendChild(hcVel('p', 'note', 'Uses about 25 MB.'));
    const go = hcVel('button', 'go', '\\u25B6 Play');
    go.type = 'button';
    go.addEventListener('click', () => play(from));
    box.appendChild(go);
  } else {
    play(from);
  }

  // The lap list (V3): a tap seeks the player to that lap.
  const laps = Array.isArray(v.laps) ? v.laps.filter((x) => typeof x === 'number') : [];
  if (laps.length > 0) {
    const list = hcVel('div', 'hcvlaps');
    list.setAttribute('role', 'group');
    list.setAttribute('aria-label', 'Jump to a lap');
    laps.forEach((t, i) => {
      const best = i === v.best;
      const b = hcVel('button', 'page' + (best ? ' best' : ''), (best ? '\\u2605 ' : '') + 'Lap ' + (i + 1));
      b.type = 'button';
      b.setAttribute('aria-label', 'Lap ' + (i + 1) + (best ? ', your best' : ''));
      b.addEventListener('click', () => {
        hcCount('video_lap_jump');
        if (frame) hcVideoSeek(frame, t); else play(t);
      });
      list.appendChild(b);
    });
    sheet.appendChild(list);
  }

  const out = hcVel('a', 'page hcvyt', 'Open in YouTube');
  out.href = hcVideoYouTube(v, from);
  out.target = '_blank';
  out.rel = 'noopener';
  out.addEventListener('click', () => hcCount('video_youtube_app'));
  sheet.appendChild(out);

  // SHARE THIS RACE (14 Nov 2026, stream overlay plan 7.4): the family's
  // "send it to the aunties" - YouTube's own link, starting at this race
  // (or the lap asked for). Offered only where this sheet already is: the
  // driver's own night, or the public results when the club shows video
  // there, so a junior's race is only ever shared by their own family.
  const share = hcVel('button', 'page hcvyt', 'Share this race');
  share.type = 'button';
  share.addEventListener('click', () => {
    hcCount('video_share');
    hcShareLink(hcVideoYouTube(v, from), 'Watch this race' + (CLUB_NAME ? ' at ' + CLUB_NAME : ''));
  });
  sheet.appendChild(share);
  sheet.appendChild(hcVel('p', 'note hcvsrc', inAppBrowser() !== ''
    ? 'Plays from YouTube. Open in YouTube opens YouTube\\u2019s website here. If it doesn\\u2019t play, the club may have made it private.'
    : 'Plays from YouTube. If it doesn\\u2019t play, the club may have made it private.'));

  // A driver's own race (V5, V6): tell the club the video starts in the
  // wrong place, or ask it to hide the video. Buttons only, no typing, so
  // nothing needs moderating. o.report(kind, fields) sends it and answers
  // {ok, words}.
  if (typeof o.report === 'function') sheet.appendChild(hcVideoReportPart(o.report));

  let pushed = false;
  const close = (byBack) => {
    if (hcVideoShut !== close) return;
    hcVideoShut = null;
    wrap.remove();
    if (pushed && !byBack) { try { history.back(); } catch (e) { /* stays */ } }
    if (back && typeof back.focus === 'function') back.focus();
  };
  hcVideoShut = close;
  shut.addEventListener('click', () => close(false));
  wrap.addEventListener('click', (e) => { if (e.target === wrap) close(false); });
  wrap.addEventListener('keydown', (e) => { if (e.key === 'Escape') close(false); });
  // Back closes the sheet, not the page (driver phone plan item 18).
  try { history.pushState({ hcvideo: 1 }, ''); pushed = true; } catch (e) { /* Back leaves, as before */ }
  document.body.appendChild(wrap);
  try { shut.focus(); } catch (e) { /* no focus here */ }
  hcCount('video_race_opened_' + (o.where || 'night'));
  return wrap;
}
// "Something wrong with this video?" (V5, V6), in the sheet - and, for an
// open-only video (28 Nov 2026, stream setup plan S4.3), under its link on
// the driver's own night, so asking to hide it still works with no sheet.
function hcVideoReportPart(report) {
  const more = hcVel('details', 'hcvmore');
  more.appendChild(hcVel('summary', '', 'Something wrong with this video?'));
  const said = hcVel('p', 'note');
  said.setAttribute('role', 'status');
  const send = async (kind, f, counted) => {
    hcCount(counted);
    said.textContent = 'Sending\\u2026';
    const a = await report(kind, f);
    said.textContent = a && a.words ? a.words : 'Could not send that. Try again in a minute.';
  };
  more.appendChild(hcVel('p', 'note', 'Starts in the wrong place? Say which way, and the club lines the whole stream up.'));
  const secs = document.createElement('select');
  secs.setAttribute('aria-label', 'About how many seconds');
  [['', 'About how far?'], ['5', 'about 5 s'], ['10', 'about 10 s'], ['30', 'about 30 s'], ['60', 'about a minute'], ['120', 'more than a minute']].forEach((x) => {
    const opt = document.createElement('option');
    opt.value = x[0];
    opt.textContent = x[1];
    secs.appendChild(opt);
  });
  more.appendChild(secs);
  for (const way of [['early', 'It opens too early'], ['late', 'It opens too late']]) {
    const b = hcVel('button', 'page', way[1]);
    b.type = 'button';
    b.addEventListener('click', () => {
      const f = { d: way[0] };
      if (secs.value) f.s = Number(secs.value);
      void send('videooff', f, 'video_off_reported');
    });
    more.appendChild(b);
  }
  const hide = hcVel('button', 'page', 'Ask the club to hide this video');
  hide.type = 'button';
  hide.addEventListener('click', () => { void send('videohide', {}, 'video_hide_asked'); });
  more.appendChild(hide);
  more.appendChild(hcVel('p', 'note', 'Hiding here removes HeatCaller\\u2019s link. To remove the video itself, the club edits it on YouTube.'));
  more.appendChild(said);
  return more;
}
try {
  addEventListener('popstate', () => { if (hcVideoShut) hcVideoShut(true); });
} catch (e) { /* no Back to listen for */ }

// BACK CLOSES A SHEET (19 Nov 2026, driver phone plan item 18 step 3): Me's
// sheets. Opening one adds a history step at the same
// address (the address bar still says the page); Back closes the sheet
// rather than leaving the tab, and a sheet closed by its own button takes
// its step back off. A sheet opened as another closes keeps the one step.
// Ahead of the bar's own Back below, which it stops from seeing the step.
let hcSheetClose = null;
let hcSheetEntry = false;
let hcSheetGoingBack = false;
function hcSheetPush() {
  try { history.pushState({ hcsheet: 1 }, '', location.href); hcSheetEntry = true; } catch (e) { /* Back leaves, as before */ }
}
function hcSheetOpened(close) {
  hcSheetClose = close;
  if (!hcSheetEntry && !hcSheetGoingBack) hcSheetPush();
}
function hcSheetClosed() {
  hcSheetClose = null;
  if (!hcSheetEntry) return;
  hcSheetEntry = false;
  hcSheetGoingBack = true;
  try { history.back(); } catch (e) { hcSheetGoingBack = false; }
}
try {
  addEventListener('popstate', (e) => {
    if (hcSheetGoingBack) {
      hcSheetGoingBack = false;
      if (e && e.stopImmediatePropagation) e.stopImmediatePropagation();
      // Another sheet opened while its step was being taken off: one again.
      if (hcSheetClose) hcSheetPush();
      return;
    }
    if (hcSheetEntry && hcSheetClose) {
      hcSheetEntry = false;
      const close = hcSheetClose;
      hcSheetClose = null;
      if (e && e.stopImmediatePropagation) e.stopImmediatePropagation();
      if (typeof hcCount === 'function') hcCount('back_used');
      close();
    }
  });
} catch (e) { /* no Back to listen for */ }

// THE PAGES AFTER A DEPLOY (14 Nov 2026, driver phone plan item 21). A
// phone keeps the club's pages for when it has no signal, so it can also
// keep an old page after the relay is updated. Every page knows its build
// (data-build) and every snapshot answer says the relay's (x-hc-build);
// when they differ the page offers "Updated - tap to reload", but never
// while a race is running or Listen is on (hcBusy, which Live sets). It
// never reloads by itself.
const HC_BUILD = (document.body && document.body.dataset && document.body.dataset.build) || '';
let hcNewer = false;
function hcBuildSeen(response) {
  try {
    const b = response && response.headers && typeof response.headers.get === 'function' ? response.headers.get('x-hc-build') : null;
    if (b && HC_BUILD && b !== HC_BUILD && !hcNewer) { hcNewer = true; hcOfferReload(); }
  } catch (e) { /* not told */ }
}
// THE OLD PAGE'S SAFETY NET (19 Nov 2026, item 21 step 5): a route an old
// page asks for that a newer relay no longer has answers a plain 404, with
// no build on it. Once a page, that asks the relay which build it is (a
// snapshot answer says so), and a different one offers the reload above
// rather than leaving an error on screen.
let hcRouteChecked = false;
function hcRouteGone(response) {
  if (hcRouteChecked || hcNewer || !HC_BUILD || typeof CLUB !== 'string' || !CLUB) return;
  try { if (!response || response.status !== 404 || response.headers.get('x-hc-build')) return; } catch (e) { return; }
  hcRouteChecked = true;
  try {
    fetch('/api/v1/c/' + encodeURIComponent(CLUB) + '/snapshot/state', { cache: 'no-store' }).then(hcBuildSeen).catch(() => {});
  } catch (e) { /* asked again on the next page */ }
}
function hcOfferReload() {
  if (!hcNewer || document.getElementById('hcnew')) return;
  let busy = false;
  try { busy = typeof window.hcBusy === 'function' && window.hcBusy() === true; } catch (e) { busy = false; }
  if (busy) { setTimeout(hcOfferReload, 5000); return; }
  const b = document.createElement('button');
  b.type = 'button';
  b.id = 'hcnew';
  b.className = 'go hcnew';
  b.textContent = 'Updated \\u2013 tap to reload';
  b.addEventListener('click', () => {
    try { if (FRAMED) { parent.location.reload(); return; } } catch (e) { /* this page, then */ }
    location.reload();
  });
  document.body.appendChild(b);
}

// READABLE OUTDOORS (14 Nov 2026, driver phone plan item 6): text size and
// High contrast, per phone (they stay through a sign-out - they are the
// phone's, not a driver's). High contrast follows the phone's own "Increase
// contrast" until it is chosen here. In a club's dark look, High contrast
// is light-on-dark; tapping it again gives the light version for bright
// sun; a third tap goes back to the club's own look.
const HC_TS_KEY = 'hg-textsize';
const HC_HC_KEY = 'hg-contrast';
function hcReading() {
  let ts = '100';
  let hc = '';
  try { ts = localStorage.getItem(HC_TS_KEY) || '100'; hc = localStorage.getItem(HC_HC_KEY) || ''; } catch (e) { /* the club's look */ }
  if (hc === '') {
    try { if (window.matchMedia && window.matchMedia('(prefers-contrast: more)').matches) hc = 'high'; } catch (e) { /* not asked */ }
  }
  return { ts: ['100', '115', '130'].indexOf(ts) >= 0 ? ts : '100', hc: hc };
}
// DRIVER THEMES (15 Nov 2026, Asher: "the ability for the driver to theme
// the relay", "theme doesn't follow"): per phone, in hg-theme as "night",
// "daylight"... or "night:<team colour>"; empty or unknown is the club's own
// colours. Put on <html> by hcApplyReading as the page's script starts, as
// High contrast is, and again after a change here or in any other page this
// phone has open.
const HC_TH_KEY = 'hg-theme';
const HC_THEMES = ${DRIVER_THEME_LIST};
function hcThemesOn() { return !document.documentElement.hasAttribute('data-nothemes'); }
// The club's own light or dark, as the page was drawn - read before anything here changes it.
let HC_CLUB_LIGHT = false;
// A page drawn in the phone's theme by the relay says the club's own in data-club-scheme.
try {
  const drawn = document.documentElement.getAttribute('data-club-scheme');
  HC_CLUB_LIGHT = drawn ? drawn === 'light' : document.documentElement.classList.contains('light');
} catch (e) { /* dark */ }
function hcTheme() {
  let t = '';
  try { t = localStorage.getItem(HC_TH_KEY) || ''; } catch (e) { /* the club's */ }
  const m = /^([a-z]+)(?::([a-z]+))?$/.exec(t);
  if (!m || !HC_THEMES.themes.some((x) => x.id === m[1])) return { id: '', team: '' };
  const team = (m[1] === 'night' || m[1] === 'daylight') && m[2] && HC_THEMES.team.some((s) => s.id === m[2]) ? m[2] : '';
  return { id: m[1], team: team };
}
// The same words in a cookie, so the relay draws the next page in the theme
// from the start rather than in the club's colours first. Only the theme -
// never anything about a driver. Left alone where themes are off (the family
// page), so a page that shows the club's look does not forget the phone's.
function hcThemeCookie(t) {
  if (!hcThemesOn()) return;
  try {
    const want = t.id ? (t.team ? t.id + ':' + t.team : t.id) : '';
    const had = (/(?:^|; *)hg-theme=([^;]*)/.exec(document.cookie) || [])[1] || '';
    if (want === had) return;
    document.cookie = want
      ? 'hg-theme=' + want + '; path=/; max-age=31536000; SameSite=Lax'
      : 'hg-theme=; path=/; max-age=0; SameSite=Lax';
  } catch (e) { /* the next page draws in the club's colours first */ }
}
function hcApplyTheme(hc) {
  const d = document.documentElement;
  const t = hcThemesOn() ? hcTheme() : { id: '', team: '' };
  hcThemeCookie(t);
  for (const x of HC_THEMES.themes) d.classList.toggle('th-' + x.id, x.id === t.id);
  for (const s of HC_THEMES.team) d.classList.toggle('tc-' + s.id, s.id === t.team);
  const th = HC_THEMES.themes.find((x) => x.id === t.id) || null;
  const club = HC_CLUB_LIGHT;
  // High contrast keeps the club's own light or dark: it has a light version of its own.
  const light = th && !hc ? th.light : club;
  d.classList.toggle('light', light);
  d.classList.toggle('dark', !light);
  const tc = document.querySelector('meta[name="theme-color"]');
  if (tc) {
    if (!tc.hasAttribute('data-club')) tc.setAttribute('data-club', tc.getAttribute('content') || '');
    tc.setAttribute('content', th && !hc ? th.bg : tc.getAttribute('data-club'));
  }
  const cs = document.querySelector('meta[name="color-scheme"]');
  if (cs) cs.setAttribute('content', light ? 'light' : 'dark');
  const lb = document.querySelector('#hcread [data-look]');
  if (lb) {
    const team = t.team ? HC_THEMES.team.find((s) => s.id === t.team) : null;
    lb.setAttribute('aria-pressed', String(!!th));
    lb.textContent = th ? 'Look: ' + (team ? team.name + ' on ' + th.name : th.name) : 'Look';
  }
}
function hcCloseThemes() {
  const s = document.getElementById('hcthemes');
  if (s) s.remove();
  const lb = document.querySelector('#hcread [data-look]');
  if (lb) lb.focus();
}
function hcOpenThemes() {
  const old = document.getElementById('hcthemes');
  if (old) old.remove();
  const cur = hcTheme();
  const wrap = document.createElement('div');
  wrap.id = 'hcthemes';
  wrap.className = 'hcthemes';
  wrap.setAttribute('role', 'dialog');
  wrap.setAttribute('aria-modal', 'true');
  wrap.setAttribute('aria-labelledby', 'hcthemes-h');
  const sheet = document.createElement('div');
  sheet.className = 'sheet';
  const h = document.createElement('h2');
  h.id = 'hcthemes-h';
  h.textContent = 'Look';
  const note = document.createElement('p');
  note.className = 'thnote';
  note.textContent = 'Just on this phone. High contrast still wins when it is on.';
  sheet.appendChild(h);
  sheet.appendChild(note);
  const pick = (id, team, name, bg, fg, primary, grid) => {
    const b = document.createElement('button');
    b.type = 'button';
    b.className = 'thpick';
    b.setAttribute('data-th', team ? id + ':' + team : id);
    b.setAttribute('aria-pressed', String(cur.id === id && cur.team === team));
    const sw = document.createElement('span');
    sw.className = 'sw';
    sw.setAttribute('aria-hidden', 'true');
    sw.style.background = bg;
    sw.style.color = fg;
    const dot = document.createElement('span');
    dot.className = 'dot';
    dot.style.background = primary;
    sw.appendChild(dot);
    sw.appendChild(document.createTextNode('Aa'));
    const words = document.createElement('span');
    words.textContent = name;
    b.appendChild(sw);
    b.appendChild(words);
    b.addEventListener('click', () => {
      try {
        if (id === '') localStorage.removeItem(HC_TH_KEY);
        else localStorage.setItem(HC_TH_KEY, team ? id + ':' + team : id);
      } catch (e) { /* this page only */ }
      hcCount('theme_' + (team ? 'team' : id || 'club'));
      hcApplyReading();
      sheet.querySelectorAll('.thpick').forEach((x) => x.setAttribute('aria-pressed', String(x === b)));
    });
    grid.appendChild(b);
  };
  const grid = document.createElement('div');
  grid.className = 'thgrid';
  sheet.appendChild(grid);
  const tc = document.querySelector('meta[name="theme-color"]');
  const clubBg = tc ? tc.getAttribute('data-club') || tc.getAttribute('content') || '#0F0722' : '#0F0722';
  const clubLight = HC_CLUB_LIGHT;
  pick('', '', 'Club colours', clubBg, clubLight ? '#000000' : '#FFFFFF', '#FF2E9A', grid);
  for (const x of HC_THEMES.themes) pick(x.id, '', x.name, x.bg, x.fg, x.primary, grid);
  const h3 = document.createElement('h3');
  h3.textContent = 'Team colour';
  sheet.appendChild(h3);
  // On Night and on Daylight (15 Nov 2026): a deeper shade of each on the light.
  for (const base of ['night', 'daylight']) {
    const bt = HC_THEMES.themes.find((x) => x.id === base);
    if (!bt) continue;
    const sub = document.createElement('p');
    sub.className = 'thbase';
    sub.textContent = 'On ' + bt.name;
    sheet.appendChild(sub);
    const teams = document.createElement('div');
    teams.className = 'thgrid team';
    sheet.appendChild(teams);
    for (const s of HC_THEMES.team) pick(base, s.id, s.name, bt.bg, bt.fg, base === 'daylight' ? s.onLight : s.hex, teams);
  }
  const close = document.createElement('button');
  close.type = 'button';
  close.className = 'go';
  close.textContent = 'Done';
  close.addEventListener('click', hcCloseThemes);
  sheet.appendChild(close);
  wrap.appendChild(sheet);
  wrap.addEventListener('click', (e) => { if (e.target === wrap) hcCloseThemes(); });
  // Escape closes it; Tab and Shift+Tab go round the sheet and never out to
  // the page behind it (15 Nov 2026), as a modal dialog should.
  wrap.addEventListener('keydown', (e) => {
    if (e.key === 'Escape') { hcCloseThemes(); return; }
    if (e.key !== 'Tab') return;
    const all = Array.from(sheet.querySelectorAll('button'));
    if (all.length === 0) return;
    const first = all[0];
    const last = all[all.length - 1];
    if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
    else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
    else if (!sheet.contains(document.activeElement)) { e.preventDefault(); first.focus(); }
  });
  document.body.appendChild(wrap);
  const on = sheet.querySelector('.thpick[aria-pressed="true"]') || sheet.querySelector('.thpick');
  if (on) on.focus();
}
// Another page this phone has open (a frame under the one bar, another tab)
// changed the theme or the reading: follow it.
try {
  window.addEventListener('storage', (e) => {
    if (!e.key || e.key === HC_TH_KEY || e.key === 'hg-contrast' || e.key === 'hg-textsize') hcApplyReading();
  });
} catch (e) { /* this page only */ }
function hcApplyReading() {
  try {
    const r = hcReading();
    const d = document.documentElement;
    if (r.ts === '100') d.removeAttribute('data-ts'); else d.setAttribute('data-ts', r.ts);
    d.classList.toggle('hc', r.hc === 'high' || r.hc === 'light');
    d.classList.toggle('hcl', r.hc === 'light');
    // The driver's theme on its own, so nothing in it can stop text size or contrast.
    try { hcApplyTheme(r.hc === 'high' || r.hc === 'light'); } catch (e) { /* the club's look */ }
    const box = document.getElementById('hcread');
    if (!box) return;
    box.querySelectorAll('[data-ts]').forEach((b) => b.setAttribute('aria-pressed', String(b.getAttribute('data-ts') === r.ts)));
    const hcb = box.querySelector('[data-hc]');
    if (hcb) {
      hcb.setAttribute('aria-pressed', String(r.hc === 'high' || r.hc === 'light'));
      // "Contrast" on the button, to fit the one row; "High contrast" to a screen reader.
      hcb.textContent = r.hc === 'high' ? 'Contrast: dark' : r.hc === 'light' ? 'Contrast: light' : 'Contrast';
      hcb.setAttribute('aria-label', r.hc === 'high' ? 'High contrast: dark' : r.hc === 'light' ? 'High contrast: light' : 'High contrast');
    }
  } catch (e) { /* the club's look */ }
}
try {
  document.addEventListener('click', (e) => {
    const t = e.target && typeof e.target.closest === 'function' ? e.target.closest('#hcread button') : null;
    if (!t) return;
    if (t.hasAttribute('data-look')) { hcOpenThemes(); return; }
    const r = hcReading();
    try {
      if (t.hasAttribute('data-ts')) {
        localStorage.setItem(HC_TS_KEY, t.getAttribute('data-ts'));
        if (t.getAttribute('data-ts') !== '100') hcCount('text_size_' + t.getAttribute('data-ts'));
      } else {
        const next = r.hc === '' || r.hc === 'club' ? 'high' : r.hc === 'high' ? 'light' : 'club';
        localStorage.setItem(HC_HC_KEY, next);
        if (next !== 'club') hcCount('contrast_high');
      }
    } catch (err) { /* this page only */ }
    hcApplyReading();
  });
} catch (e) { /* no events here */ }
hcApplyReading();

// YOUR CLUBS ON THIS PHONE (14 Nov 2026, driver phone plan item 5). Every
// club on a relay shares its address, so each club's pages note themselves
// in one list (hc-clubs: id and name, newest first, up to eight), and Me
// links to the others. Only the club, never anything about a driver.
//
// ONLY WHERE A DRIVER SIGNED IN (15 Nov 2026, cookie policy review): a club
// is noted only once a driver on this phone has opened their night there
// (hg-me-<club>), so the list is part of the Me sign-in the person asked
// for rather than a record of every club page they looked at. Signing the
// last driver out takes the club off it again (meSignOut).
const HC_CLUBS_KEY = 'hc-clubs';
function hcClubs() {
  try {
    const list = JSON.parse(localStorage.getItem(HC_CLUBS_KEY) || '[]');
    return (Array.isArray(list) ? list : []).filter((c) => c && typeof c.c === 'string' && /^[a-z0-9-]{3,32}$/.test(c.c) && typeof c.n === 'string').slice(0, 8);
  } catch (e) { return []; }
}
(function () {
  try {
    if (!CLUB || !localStorage.getItem('hg-me-' + CLUB)) return;
    const others = hcClubs().filter((c) => c.c !== CLUB);
    localStorage.setItem(HC_CLUBS_KEY, JSON.stringify([{ c: CLUB, n: String(CLUB_NAME || CLUB).slice(0, 60) }].concat(others).slice(0, 8)));
  } catch (e) { /* this phone keeps no list */ }
})();
// This club off the list, when the last driver signs out here.
function hcClubsForget() {
  try {
    const others = hcClubs().filter((c) => c.c !== CLUB);
    if (others.length > 0) localStorage.setItem(HC_CLUBS_KEY, JSON.stringify(others));
    else localStorage.removeItem(HC_CLUBS_KEY);
  } catch (e) { /* nothing was kept */ }
}
function hcOtherClubs() {
  const others = hcClubs().filter((c) => c.c !== CLUB);
  if (others.length === 0) return null;
  const p = document.createElement('p');
  p.className = 'when hcclubs';
  p.innerHTML = 'Your other clubs on this phone: ' + others.map((c) => '<a href="/c/' + encodeURIComponent(c.c) + '/mynight">' + esc(c.n) + '</a>').join(' \u00b7 ');
  return p;
}

// INSIDE ANOTHER APP'S BROWSER (14 Nov 2026, driver phone plan item 16).
// Clubs share their links on Facebook, and tapping one opens these pages
// inside that app's own browser, where storage can be wiped on close, and
// alerts and Add to Home Screen don't work. Which app, or '' for a real
// browser. Help is shown only where it matters (signing in, alerts,
// installing), never just for looking.
function inAppBrowser() {
  const ua = (typeof navigator === 'object' && navigator.userAgent) || '';
  if (/FBAN|FBAV|FB_IAB|Messenger/i.test(ua)) return 'facebook';
  if (/Instagram/i.test(ua)) return 'instagram';
  if (/\\bLine\\/|TikTok|musical_ly|Snapchat|Twitter for/i.test(ua)) return 'other';
  if (/Android/.test(ua) && /; wv\\)/.test(ua)) return 'other';
  return '';
}
function inAppHelp() {
  const app = inAppBrowser();
  if (app === '') return null;
  hcCount('inapp_card_shown_' + app);
  const box = document.createElement('div');
  box.className = 'note hcinapp';
  const name = app === 'facebook' ? 'Facebook\\u2019s' : app === 'instagram' ? 'Instagram\\u2019s' : 'this app\\u2019s';
  const how = app === 'facebook' ? 'Tap \\u2022\\u2022\\u2022 and choose Open in browser.' : app === 'instagram' ? 'Tap \\u2022\\u2022\\u2022 and choose Open in external browser.' : 'Use the menu to open this page in your browser.';
  box.innerHTML = '<b>You\\u2019re in ' + name + ' browser.</b> To stay signed in and get race alerts, open this page in Safari or Chrome. ' + how + ' ';
  const copy = document.createElement('button');
  copy.type = 'button';
  copy.className = 'linkish';
  copy.textContent = 'Copy link';
  copy.addEventListener('click', () => {
    try { navigator.clipboard.writeText(location.href).then(() => toast('Link copied - paste it into your browser.')); } catch (e) { toast(location.href); }
  });
  box.appendChild(copy);
  // OPEN IN CHROME, ON ANDROID (19 Nov 2026, item 16 step 3): an intent:
  // address hands the page to Chrome. Without its fragment - an intent
  // address has no room for one - so a driver's code never rides along,
  // and they sign in once there, which is where it sticks.
  const chrome = hcChromeIntent();
  if (chrome) {
    const open = document.createElement('a');
    open.className = 'go quiet hcinapp-chrome';
    open.href = chrome;
    open.textContent = 'Open in Chrome';
    box.appendChild(open);
  }
  return box;
}

// The intent: address that opens this page in Chrome, on Android only; ''
// elsewhere. Path and query only, never the fragment.
function hcChromeIntent() {
  try {
    const ua = (typeof navigator === 'object' && navigator.userAgent) || '';
    if (!/Android/i.test(ua) || location.protocol !== 'https:' || !location.host) return '';
    return 'intent://' + location.host + location.pathname + location.search + '#Intent;scheme=https;package=com.android.chrome;end';
  } catch (e) { return ''; }
}

// AN ALERT TAPPED (14 Nov 2026, item 9): the relay adds ?from=alert-<kind>
// to where an alert goes, so it can be counted (item 20) - then taken off
// the address, which stays as the page's own.
// Which kind of alert opened this page, or '' - Me scrolls to its card
// (19 Nov 2026, item 9 step 2; see the redirect in MYNIGHT_JS).
let HC_ALERT_FROM = '';
(function () {
  try {
    const m = /[?&]from=alert-([a-z]{3,12})(&|$)/.exec(location.search);
    if (!m) return;
    HC_ALERT_FROM = m[1];
    hcCount('alert_opened_' + m[1]);
    const rest = location.search.replace(/[?&]from=alert-[a-z]{3,12}/, '').replace(/^&/, '?');
    history.replaceState(history.state, '', location.pathname + (rest === '?' ? '' : rest) + location.hash);
  } catch (e) { /* counted or not, the page is the same */ }
})();

// ONTO THE HOME SCREEN (14 Nov 2026, driver phone plan item 7). On an
// iPhone alerts only work from the club's page on the Home Screen, and
// that was only said inside the alerts text. Now one card, at a good
// moment: once the page has been open 45 seconds, never
// while a race is on (hcBusy), never once installed, and never inside
// another app's browser (which can't install - see inAppBrowser). Android
// gets the browser's own prompt behind the button; an iPhone in Safari
// gets the three steps. "Not now" hides it for 14 days, "Don't ask again"
// for good.
//
// NO VISIT COUNT (15 Nov 2026, cookie policy review): it used to wait for a
// phone's second visit, counted in storage (hg-visits-<club>). Storage that
// only serves a prompt is not something the person asked for, so the wait
// is now 45 seconds on the page, kept in memory, and an old count is
// removed. Only "Not now" and "Don't ask again", which the person chose,
// are kept.
const HC_INSTALL_KEY = 'hg-install-' + CLUB;
const HC_INSTALL_WAIT_MS = 45000;
let hcInstallFrom = Date.now() + HC_INSTALL_WAIT_MS;
let hcInstallPrompt = null;
try {
  addEventListener('beforeinstallprompt', (e) => { e.preventDefault(); hcInstallPrompt = e; hcInstallCard(); });
} catch (e) { /* no window events here */ }
function hcInstalled() {
  try {
    const m = (q) => typeof window.matchMedia === 'function' && window.matchMedia(q).matches;
    return m('(display-mode: standalone)') || m('(display-mode: fullscreen)') || navigator.standalone === true || SHELL || FRAMED;
  } catch (e) { return false; }
}
function hcIPhoneSafari() {
  const ua = (typeof navigator === 'object' && navigator.userAgent) || '';
  return /iPhone|iPad|iPod/.test(ua) && /Safari/.test(ua) && !/CriOS|FxiOS|EdgiOS/.test(ua) && inAppBrowser() === '';
}
function hcInstallCard() {
  try {
    if (hcInstalled() || inAppBrowser() !== '' || document.getElementById('hcinst')) return;
    const said = localStorage.getItem(HC_INSTALL_KEY) || '';
    if (said === 'never' || (Number(said) > Date.now())) return;
    if (Date.now() < hcInstallFrom) return;
    if (typeof window.hcBusy === 'function' && window.hcBusy() === true) return;
    const android = hcInstallPrompt !== null;
    if (!android && !hcIPhoneSafari()) return;
    hcCount('install_card_shown');
    const card = document.createElement('section');
    card.id = 'hcinst';
    card.className = 'lc hcinst';
    card.innerHTML = '<h3>Add ' + esc(CLUB_NAME || 'the club') + ' to your Home Screen</h3>'
      + (android
        ? '<p class="note">Race alerts with the page closed, and a quicker app that opens with no signal.</p>'
        : '<p class="note">On an iPhone, race alerts only work from the Home Screen. It takes three taps:</p>'
          + '<ol class="rtw-steps"><li>Tap <b>Share</b> (the square with an arrow) at the bottom of Safari.</li>'
          + '<li>Choose <b>Add to Home Screen</b>.</li><li>Open it from your Home Screen and turn on alerts.</li></ol>');
    const row = document.createElement('div');
    row.className = 'hcinst-acts';
    const later = (forever) => {
      try { localStorage.setItem(HC_INSTALL_KEY, forever ? 'never' : String(Date.now() + 14 * 24 * 3600 * 1000)); } catch (e) { /* asked again */ }
      hcCount('install_dismissed');
      card.remove();
    };
    if (android) {
      const go = document.createElement('button');
      go.type = 'button';
      go.className = 'go';
      go.textContent = 'Add to Home Screen';
      go.addEventListener('click', async () => {
        const p = hcInstallPrompt;
        hcInstallPrompt = null;
        if (!p) { card.remove(); return; }
        try {
          p.prompt();
          const choice = await p.userChoice;
          if (choice && choice.outcome === 'accepted') hcCount('install_accepted');
        } catch (e) { /* the browser said no */ }
        card.remove();
      });
      row.appendChild(go);
    }
    const not = document.createElement('button');
    not.type = 'button';
    not.className = 'go quiet';
    not.textContent = 'Not now';
    not.addEventListener('click', () => later(false));
    const never = document.createElement('button');
    never.type = 'button';
    never.className = 'linkish';
    never.textContent = 'Don\\u2019t ask again';
    never.addEventListener('click', () => later(true));
    row.appendChild(not);
    row.appendChild(never);
    card.appendChild(row);
    const header = document.querySelector('.wrap > header');
    if (header && header.parentNode) header.parentNode.insertBefore(card, header.nextSibling);
  } catch (e) { /* no card */ }
}
(function () {
  try {
    localStorage.removeItem('hg-visits-' + CLUB);
    // A battery-charge timer only pages from before 6 Nov 2026 kept (see ME_LEFTOVERS).
    localStorage.removeItem('hg-charge-' + CLUB);
  } catch (e) { /* nothing was kept */ }
  setTimeout(hcInstallCard, HC_INSTALL_WAIT_MS + 500);
})();

// THE CLUB'S PAGES ON THIS PHONE (14 Nov 2026, driver phone plan item 1):
// the service worker that keeps them for when there is no signal - the same
// one that shows race alerts (push.ts). Asked for from every page; asking
// again is harmless.
(function () {
  try {
    if (!CLUB || !('serviceWorker' in navigator) || !window.isSecureContext) return;
    navigator.serviceWorker.register('/c/' + encodeURIComponent(CLUB) + '/sw.js').catch(() => {});
  } catch (e) { /* the pages still work, just not with no signal */ }
})();

// waitMs (26 Oct 2026): give up after that long, for a view that waits
// for one read to answer before it asks again (the live page's captions).
// A read that never came back - a phone moving between networks, venue
// Wi-Fi dropping - left that view waiting on it for good, so it stopped
// updating. Without waitMs, or AbortController, a read is as it was.
async function grab(path, waitMs, page) {
  if (warm) {
    const kept = seenRead(path);
    if (kept) {
      // A copy read ahead a moment ago is as good as a new read.
      if (Date.now() - kept.at > SEEN_FRESH_MS) warmed += 1;
      if (warmAt === 0 || kept.at < warmAt) warmAt = kept.at;
      noteRead(path, page);
      return kept.missing ? { missing: true, status: 404, seen: true } : { body: kept.body, seen: true };
    }
  }
  // No signal: between tries, the last copy at once (see NO SIGNAL).
  if (hcNet.since > 0 && Date.now() < hcNet.nextTry) return hcOffline(path, null);
  const stop = waitMs && typeof AbortController === 'function' ? new AbortController() : null;
  const timer = stop ? setTimeout(() => stop.abort(), waitMs) : 0;
  let response;
  try {
    const asked = Date.now();
    try {
      response = await fetch('/api/v1/c/' + encodeURIComponent(CLUB) + path,
        stop ? { cache: 'no-store', signal: stop.signal } : { cache: 'no-store' });
    } catch (e) {
      hcNetFail('net');
      return hcOffline(path, e);
    }
    learnRelayClock(response, asked, Date.now());
    hcBuildSeen(response);
    if (!response.ok) {
      // Nothing published yet is an answer worth keeping too; busy or
      // broken is not - and a relay that is busy or being deployed (5xx)
      // is drawn like no signal, from the last copy, rather than as an
      // empty page.
      if (response.status === 404) { hcNetOk(); seenKeep(path, undefined, true); noteRead(path, page); hcRouteGone(response); }
      else if (response.status >= 500) { hcNetFail('busy'); const kept = hcLastRead(path); if (kept) return hcFromCopy(kept); }
      return { missing: true, status: response.status };
    }
    const body = await response.json();
    hcNetOk();
    seenKeep(path, body);
    hcLastKeep(path, body);
    noteRead(path, page);
    return { body: body };
  } finally {
    if (stop) clearTimeout(timer);
  }
}

// The last copy of a read, as an answer that says it is one - or the
// failure as it was, when this phone has no copy.
function hcFromCopy(kept) {
  if (!(hcNet.shownAt > 0) || kept.at < hcNet.shownAt) hcNet.shownAt = kept.at;
  hcPaintNet();
  return { body: kept.body, seen: true, stale: true, at: kept.at };
}
function hcOffline(path, error) {
  const kept = hcLastRead(path);
  if (kept) return hcFromCopy(kept);
  hcPaintNet();
  throw error || new TypeError('No signal');
}

// Only a string that is already a data: image may become an src. The
// relay stores whatever the laptop sent, and an attribute that accepted
// any string would be one javascript: URL away from running code.
function img(src, cls, alt) {
  return typeof src === 'string' && /^data:image\\/(png|jpeg);base64,[A-Za-z0-9+\\/=]+$/.test(src)
    ? '<img class="' + cls + '" src="' + src + '" alt="' + esc(alt || '') + '">'
    : '';
}

function day(raw) {
  const d = raw ? new Date(raw) : null;
  return d && !isNaN(d) ? d.toLocaleDateString([], { day: 'numeric', month: 'short', year: 'numeric' }) : '';
}

function ago(raw) {
  const d = raw ? new Date(raw) : null;
  if (!d || isNaN(d)) return '';
  const mins = Math.round((Date.now() - d.getTime()) / 60000);
  if (mins < 1) return 'just now';
  if (mins < 60) return mins + ' min ago';
  const hours = Math.round(mins / 60);
  if (hours < 24) return hours + (hours === 1 ? ' hour ago' : ' hours ago');
  return day(raw);
}

// A driver's name, tappable to follow them. Every page draws names
// through this, so following somebody on the live board carries on to
// results, standings, the schedule, badges and tracks.
function nm(name) {
  const n = String(name ?? '');
  return n === '' ? '' : '<span class="nm" data-n="' + esc(n) + '">' + esc(n) + '</span>';
}

const FOLLOW_KEY = 'hg-follow-' + CLUB;

// Per phone, in its own storage - nothing about who follows whom ever
// leaves the browser. Wrapped, because private browsing and locked-down
// phones can refuse storage outright, and following is not worth an error.
function followed() {
  try { return localStorage.getItem(FOLLOW_KEY) || ''; } catch (e) { return ''; }
}

function setFollowed(name) {
  try {
    if (name) localStorage.setItem(FOLLOW_KEY, name); else localStorage.removeItem(FOLLOW_KEY);
  } catch (e) { /* the highlight still works until the page is left */ }
  memory = name;
  paintFollow();
}

let memory = followed();

// A LINK THAT FOLLOWS A DRIVER (14 Nov 2026, overlay plan 7.1, Asher: "Build
// those first"). ?follow=Mia on any page sets who this phone follows, so a
// driver can text their family one link and Grandma lands on Mia without
// knowing to find and tap the name. The link that is shared opens Home,
// which says when Mia races next and, while she is on track, Watch live -
// Live alone would show nothing about her between her races. Nothing private rides on it: a name the
// public board already shows. Taken off the address once read, so a reload
// or a bookmark never undoes somebody choosing a different driver later;
// the choice itself is kept on this phone, as a tap would keep it.
const FOLLOW_LINK_MAX = 60;
function followAsked(search) {
  let asked = '';
  try { asked = new URLSearchParams(search || '').get('follow') || ''; } catch (e) { return ''; }
  asked = asked.trim().replace(/\\s+/g, ' ');
  return asked.length > FOLLOW_LINK_MAX ? '' : asked;
}
(function followFromLink() {
  let search = '';
  try { search = location.search || ''; } catch (e) { return; }
  const asked = followAsked(search);
  if (asked === '') return;
  memory = asked;
  try { localStorage.setItem(FOLLOW_KEY, asked); } catch (e) { /* followed until the page is left */ }
  // Said, so whoever opened the link knows what it did - once the page's
  // own drawing has had its turn.
  setTimeout(() => toast('Following ' + asked + '. Tap their name to stop.'), 0);
  setTimeout(() => { try { hcCount('follow_link_opened'); } catch (e) { /* never worth an error */ } }, 0);
  try {
    const rest = new URLSearchParams(search);
    rest.delete('follow');
    const s = rest.toString();
    history.replaceState(null, '', location.pathname + (s ? '?' + s : '') + (location.hash || ''));
  } catch (e) { /* the address keeps it - harmless, it says the same */ }
})();

// The link that follows a driver, whole, for the share sheet.
function followLink(name) {
  let origin = '';
  try { origin = location.origin || ''; } catch (e) { /* a relative link still works pasted into this site */ }
  return origin + '/c/' + encodeURIComponent(CLUB) + '?follow=' + encodeURIComponent(name);
}

// The phone's own share sheet first, as the results page does: it reaches
// the app the family actually uses. Then the clipboard, then the link on
// screen. Closing the sheet is a change of mind, not a failure.
async function shareFollow(name) {
  if (!name) return;
  try { hcCount('follow_link_shared'); } catch (e) { /* counting is never worth an error */ }
  return hcShareLink(followLink(name), 'Watch ' + name + ' race live' + (CLUB_NAME ? ' at ' + CLUB_NAME : ''));
}

// A link through the phone's own share sheet, then the clipboard, then a
// box on the page (follow links, a race's video - overlay plan 7.1, 7.4).
async function hcShareLink(url, text) {
  if (!url) return;
  if (typeof navigator.share === 'function') {
    try { await navigator.share({ title: text, text: text, url: url }); return; }
    catch (e) { if (e && e.name === 'AbortError') return; }
  }
  if (navigator.clipboard && typeof navigator.clipboard.writeText === 'function') {
    try { await navigator.clipboard.writeText(url); toast('Link copied. Paste it into a message.'); return; }
    catch (e) { /* refused, so show it instead */ }
  }
  // Last of all, the link in a box on the page that stays until it is
  // closed, selected ready to copy - a toast is gone before anybody could,
  // and these pages never use the browser's own dialogs.
  showFollowLink(url);
}

function showFollowLink(url) {
  let box = document.getElementById('folbox');
  if (!box) {
    box = document.createElement('div');
    box.id = 'folbox';
    box.className = 'folbox';
    box.setAttribute('role', 'dialog');
    box.setAttribute('aria-label', 'A link to send');
    document.body.appendChild(box);
  }
  box.innerHTML = '<p>Copy this link and send it:</p><input readonly id="folurl" value="' + esc(url) + '">' +
    '<button type="button" class="fstop" id="folclose">Done</button>';
  box.hidden = false;
  const input = document.getElementById('folurl');
  try { input.focus(); input.select(); } catch (e) { /* selected by hand */ }
  const close = document.getElementById('folclose');
  if (close) close.addEventListener('click', () => { box.hidden = true; });
}

// The Share button for a driver, wherever their name is drawn as followed.
function followShareButton(name, words) {
  return '<button type="button" class="fshare" data-follow-share="' + esc(name) + '" aria-label="Send a link that follows ' +
    esc(name) + '">' + esc(words || 'Share') + '</button>';
}

// One stylesheet, rewritten, rather than classes added row by row: the
// pages redraw on every poll, and a rule survives a redraw where a class
// on an element does not.
function paintFollow() {
  const who = memory;
  let css = document.getElementById('followcss');

  if (!css) {
    css = document.createElement('style');
    css.id = 'followcss';
    document.head.appendChild(css);
  }

  const q = who && window.CSS && CSS.escape ? '[data-n="' + CSS.escape(who) + '"]' : '';

  // Two rules, not one: a browser without :has() drops a whole rule it
  // cannot read, and the name should still light up in that browser.
  css.textContent = q === '' ? '' :
    q + '{color:var(--accent);font-weight:700}' +
    'tr:has(' + q + ') td:first-child,li:has(' + q + '),.row:has(' + q + '),details:has(' + q + '),.badge:has(' + q + ')' +
    '{box-shadow:inset 4px 0 0 var(--accent)}';

  const chip = document.getElementById('follow');

  if (chip) {
    chip.hidden = !who;
    chip.innerHTML = who
      ? '<span>Following <b>' + esc(who) + '</b></span>' + followShareButton(who) +
        '<button type="button" class="fstop" aria-label="Stop following">&times;</button>'
      : '';
  }
}

document.addEventListener('click', (e) => {
  const t = e.target;
  if (!(t instanceof Element)) return;

  const sharing = t.closest('[data-follow-share]');
  if (sharing) {
    e.preventDefault();
    shareFollow(sharing.getAttribute('data-follow-share') || '');
    return;
  }

  if (t.closest('#follow .fstop')) {
    setFollowed('');
    return;
  }

  const el = t.closest('.nm');
  if (!el) return;

  // A name inside a collapsible row should follow the driver, not open
  // or close the row as well.
  e.preventDefault();
  const n = el.getAttribute('data-n') || '';
  setFollowed(memory === n ? '' : n);
  toast(memory ? 'Following ' + n + '. Tap the name again to stop.' : 'Stopped following ' + n + '.');
});

function toast(text) {
  let el = document.getElementById('toast');

  if (!el) {
    el = document.createElement('div');
    el.id = 'toast';
    el.className = 'toast';
    el.setAttribute('role', 'status');
    document.body.appendChild(el);
  }

  el.textContent = text;
  el.hidden = false;
  clearTimeout(toast.timer);
  toast.timer = setTimeout(() => { el.hidden = true; }, 2600);
}

paintFollow();

function touched() {
  if (stamp) {
    // While a page is drawn from copies, the time they were read.
    // WHY (23 Nov 2026, bug hunt 24): with no signal the page is drawn from
    // the phone's last copy, so the stamp says when that copy was read - the
    // same time the No signal strip gives. It used to say "Updated" with the
    // time of every poll, telling a driver the old board was current.
    const at = warm && warmAt > 0 ? new Date(warmAt)
      : (hcNet.since > 0 && hcNet.shownAt > 0 ? new Date(hcNet.shownAt) : new Date());
    stamp.textContent = 'Updated ' + at.toLocaleTimeString([], { hour12: HC_H12, hour: HC_HOUR, minute: '2-digit' }) + (typeof hcZoneWord === 'function' ? hcZoneWord(at) : '');
  }
}

// Every page polls. A phone left on one of these in a pocket should not,
// so the interval checks whether anybody is actually looking, and a
// return to the tab refreshes at once rather than waiting out the gap.
// Seven tabs do not fit across a phone, so the row scrolls - which left
// the page you were on out of sight whenever it was one of the later ones.
// On a phone the tabs are a bar fixed to the bottom with nothing to
// scroll, and scrolling a fixed bar into view can move the page instead.
const current = document.querySelector('nav a[aria-current]');
if (current && !(current.parentElement && getComputedStyle(current.parentElement).position === 'fixed')) {
  current.scrollIntoView({ block: 'nearest', inline: 'center' });
}

function poll(load, everyMs) {
  readFirst(load);
  setInterval(() => { if (!document.hidden) load(); }, everyMs);
  document.addEventListener('visibilitychange', () => { if (!document.hidden) load(); });
}

// ME, REMEMBERED ON THIS PHONE (29 Oct 2026, relay navigation round 2,
// Asher's pick: "phone remembers the driver until they sign out"). The
// code from their badge - what opens their night - kept in this phone's
// own storage once their night has opened with it, so Me goes straight
// there next time instead of asking for the PIN or the email again. Only
// ever a code the relay has just answered with a night; never the PIN,
// never the pass "Your details" earns (that stays in this tab only). Sign
// out on this phone (on the night page) forgets it.
const ME_KEY = 'hg-me-' + CLUB;

function meCode() {
  try {
    const v = localStorage.getItem(ME_KEY) || '';
    return /^[0-9a-f]{20}$/.test(v) ? v : '';
  } catch (e) { return ''; }
}

// SEVERAL DRIVERS ON ONE PHONE (14 Nov 2026, driver phone plan item 8). A
// parent with two kids racing, or a driver with a second car under another
// name, had to sign out and back in each time. ME_KEY is still the driver
// shown now, so everything that reads meCode() works as it did; beside it,
// the drivers this phone has signed in (up to five), each with the name
// their night gave, newest first. Only ever badge codes the relay has
// answered with a night, as ME_KEY always was.
const ME_LIST_KEY = 'hg-me-list-' + CLUB;
const ME_MAX = 5;

function meDrivers() {
  try {
    const list = JSON.parse(localStorage.getItem(ME_LIST_KEY) || '[]');
    const seen = {};
    return (Array.isArray(list) ? list : [])
      .filter((d) => d && typeof d.c === 'string' && /^[0-9a-f]{20}$/.test(d.c) && !seen[d.c] && (seen[d.c] = true))
      .map((d) => ({ c: d.c, n: typeof d.n === 'string' ? d.n.slice(0, 60) : '' }))
      .slice(0, ME_MAX);
  } catch (e) { return []; }
}

function meKeepDrivers(list) {
  try {
    if (list.length > 0) localStorage.setItem(ME_LIST_KEY, JSON.stringify(list.slice(0, ME_MAX)));
    else localStorage.removeItem(ME_LIST_KEY);
  } catch (e) { /* this phone keeps only the one */ }
}

// STAYING SIGNED IN (14 Nov 2026, driver phone plan item 17). Safari clears
// a site's storage after a week without a visit unless it is on the Home
// Screen, and club nights are often weekly - so a remembered driver could
// be gone by the next race night with no word why. After a sign-in this
// phone asks the browser to keep its storage (Chrome usually agrees; on an
// iPhone the Home Screen is what really keeps it), and keeps a marker that
// is not the code, so Me can say "this phone forgot you" when the code went
// but the marker didn't. Signing out takes both.
const ME_WAS_KEY = 'hg-me-was-' + CLUB;
let mePersistAsked = false;

function meKeepStorage() {
  try { localStorage.setItem(ME_WAS_KEY, '1'); } catch (e) { /* not noted */ }
  if (mePersistAsked) return;
  mePersistAsked = true;
  try { if (navigator.storage && typeof navigator.storage.persist === 'function') navigator.storage.persist().catch(() => {}); } catch (e) { /* the browser decides */ }
}

// Whether this phone signed a driver in once and has since forgotten them
// by itself (storage cleared), rather than by a sign-out.
function meForgotten() {
  try { return meCode() === '' && localStorage.getItem(ME_WAS_KEY) === '1'; } catch (e) { return false; }
}

function meRemember(code, name, junior) {
  if (!/^[0-9a-f]{20}$/.test(String(code))) return;
  try { localStorage.setItem(ME_KEY, String(code)); } catch (e) { /* asked again next time */ }
  meKeepStorage();
  const list = meDrivers();
  const was = list.find((d) => d.c === code);
  const one = { c: String(code), n: typeof name === 'string' && name.trim() !== '' ? name.trim().slice(0, 60) : (was ? was.n : '') };
  meNoteSignIn(String(code), junior);
  const rest = list.filter((d) => d.c !== code);
  // A sixth driver pushes out the one signed in longest ago, alerts and all.
  while (rest.length >= ME_MAX) { const old = rest.pop(); meStopPush(old.c); }
  meKeepDrivers([one].concat(rest));
}

// A driver's first name, for an alert's title on a phone with more than one.
function meFirstName(name) {
  return String(name || '').trim().split(/\\s+/)[0].slice(0, 20);
}

function meForget() {
  try { localStorage.removeItem(ME_KEY); } catch (e) { /* nothing was kept */ }
}

// OWING, ON EVERY PAGE (15 Nov 2026, Asher: "the notification should be a
// banner across all pages with the scroll thing you just built"). While the
// driver signed in on this phone owes tonight's entry, every club page shows
// Me's fee banner under its header, stuck at the top as it scrolls, and a tap
// opens Me. From their own live entry - the night's live poll, the one Me
// makes - once a minute while the page is looked at; kept for this tab only,
// so the next page draws it at once rather than jumping down when it
// arrives. Me itself has its own banner (#me-fee) and is left to it.
const OWE_KEY = 'hc-owe-' + CLUB;
let hcOweWatch = null;

function hcOweHeight() {
  const bar = document.getElementById('hc-owe-bar');
  if (!bar || !document.body) return;
  const h = bar.hidden ? 0 : (bar.offsetHeight || 0);
  try {
    document.body.classList.toggle('hc-owing', h > 0);
    document.body.style.setProperty('--owe-h', h + 'px');
  } catch (e) { /* the page's own bars stick at the top as before */ }
  if (!hcOweWatch && typeof ResizeObserver === 'function') {
    hcOweWatch = new ResizeObserver(() => hcOweHeight());
    hcOweWatch.observe(bar);
  }
}

function hcOweShow(words) {
  const bar = document.getElementById('hc-owe-bar');
  const at = document.getElementById('hc-owe');
  if (!bar || !at) return;
  const w = typeof words === 'string' ? words.trim().slice(0, 140) : '';
  at.textContent = w;
  bar.hidden = w === '';
  hcOweHeight();
}

function hcOweKeep(code, words) {
  try {
    if (code && words) sessionStorage.setItem(OWE_KEY, code + '\\n' + words);
    else sessionStorage.removeItem(OWE_KEY);
  } catch (e) { /* drawn when the answer comes */ }
}

// What the night's live poll answered for code: 404 is nothing tonight, so
// nothing owed; anything else that isn't an answer keeps what the bar shows
// until the next try. A page that makes that poll itself (Home's Your next
// race) hands its answers here and sets hcOweFed, so the relay is asked once.
let hcOweFed = false;
function hcOweFrom(code, status, answer) {
  if (status === 404) answer = { ok: true };
  else if (status !== 200) return;
  if (!answer || answer.ok !== true || !code || meCode() !== code) return;
  const entry = answer.live && answer.live.entry && typeof answer.live.entry === 'object' ? answer.live.entry : null;
  const words = entry && entry.paid !== true && typeof entry.words === 'string' ? entry.words : '';
  hcOweKeep(code, words);
  hcOweShow(words);
}

async function hcOweCheck() {
  const code = meCode();
  if (!code) { hcOweKeep('', ''); hcOweShow(''); return; }
  let status = 0;
  let answer = null;
  try {
    const r = await fetch('/api/v1/c/' + encodeURIComponent(CLUB) + '/night', {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ id: code, part: 'live' }),
      cache: 'no-store',
    });
    status = r.status;
    if (status === 200) answer = await r.json();
  } catch (e) { return; }
  hcOweFrom(code, status, answer);
}

function hcOweStart() {
  if (!document.getElementById('hc-owe-bar')) return;
  try {
    const kept = sessionStorage.getItem(OWE_KEY) || '';
    const cut = kept.indexOf('\\n');
    if (cut > 0 && kept.slice(0, cut) === meCode()) hcOweShow(kept.slice(cut + 1));
  } catch (e) { /* drawn when the answer comes */ }
  if (hcOweFed || !meCode()) return;
  poll(hcOweCheck, 60000);
}

// After the page's own script, which may feed it (hcOweFed).
setTimeout(hcOweStart, 0);

// SIGNING OUT FORGETS THE DRIVER (6 Nov 2026, Asher: "If you then sign out
// the app should forget the pin and require a pin entry to sign back in to
// anyone's me tab. if signed out the app should forget all of the info for
// that driver that populated in the app when they signed in for privacy").
// Everything this phone kept because a driver was on Me goes: the code,
// the pass their PIN earned (Your details and the Garage), a racer's PIN on
// the check-in page (never a desk's staff PIN), Me's own leftovers - which
// space was open, what was seen, the card order and chart picks, the pack
// on charge, lap times in their ear - and every page's kept copies of what
// the relay answered, their night among them. The code they signed out of
// is noted for this tab only, so Back or a reload onto their night goes to
// the PIN instead of opening it again (meSignedOut).
const ME_OUT_KEY = 'hg-me-out-' + CLUB;
const ME_LEFTOVERS = ['hg-me-seen-' + CLUB, 'hg-charge-' + CLUB, 'hg-me-space', 'hg-night-order', 'hg-night-just-me',
  'hg-night-hide-runs', 'hg-coming-' + CLUB, 'hg-nn-gone-' + CLUB, 'hg-nighttalk-' + CLUB, 'hg-nighttalk-short-' + CLUB, 'hg-nighttalk-say-' + CLUB, 'hc-alerts:' + CLUB];

// Signing out stops this phone's push alerts too (6 Nov 2026): the relay
// forgets it for that driver, and the phone drops its push address - only
// when no other driver is left on it (bug hunt 19 #11): the phone has one
// push address, and every driver signed in on it shares it.
function meStopPush(code, last) {
  try {
    if (!/^[0-9a-f]{20}$/.test(String(code)) || !('serviceWorker' in navigator)) return;
    navigator.serviceWorker.getRegistration('/c/' + encodeURIComponent(CLUB) + '/sw.js').then((reg) => reg ? reg.pushManager.getSubscription() : null).then((sub) => {
      if (!sub) return;
      fetch('/api/v1/c/' + encodeURIComponent(CLUB) + '/push/unsubscribe', {
        method: 'POST',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify({ id: String(code), sub: { endpoint: sub.endpoint } }),
      }).catch(() => {}).then(() => { if (last) return sub.unsubscribe(); });
    }).catch(() => {});
  } catch (e) { /* the relay drops a phone the push service says is gone */ }
}

// Signs one driver out of this phone. With another driver still on it, that
// one becomes the driver shown, and their code is answered (''  when none).
function meSignOut(code) {
  const others = meDrivers().filter((d) => d.c !== code);
  meStopPush(code, others.length === 0);
  meKeepDrivers(others);
  if (others.length > 0) {
    try { localStorage.setItem(ME_KEY, others[0].c); } catch (e) { /* asked again */ }
  } else {
    meForget();
    try { localStorage.removeItem(ME_WAS_KEY); } catch (e) { /* nothing was kept */ }
    // With nobody left, their sign-in times too (ME_JUNIOR_DAYS).
    try { localStorage.removeItem('hg-me-at-' + CLUB); } catch (e) { /* nothing was kept */ }
    if (typeof hcClubsForget === 'function') hcClubsForget();
  }
  hcOweKeep('', '');
  for (const k of ME_LEFTOVERS) {
    // The phone's alerts stay on for the drivers still on it.
    if (k === 'hc-alerts:' + CLUB && others.length > 0) continue;
    try { localStorage.removeItem(k); } catch (e) { /* nothing was kept */ }
  }
  // The pages' own copies of what the relay answered, for when there is no
  // signal (14 Nov 2026): forgotten with the rest.
  try {
    for (let i = localStorage.length - 1; i >= 0; i--) {
      const k = localStorage.key(i);
      if (k && k.indexOf(HC_LAST) === 0) localStorage.removeItem(k);
    }
  } catch (e) { /* they age out by themselves */ }
  try { sessionStorage.removeItem('hg-night-pass-' + CLUB); } catch (e) { /* nothing was kept */ }
  try {
    const pin = 'hg-pin-' + CLUB;
    if (sessionStorage.getItem(pin + '-racer') === '1') {
      sessionStorage.removeItem(pin);
      sessionStorage.removeItem(pin + '-pass');
      sessionStorage.removeItem(pin + '-racer');
    }
  } catch (e) { /* nothing was kept */ }
  try {
    for (let i = sessionStorage.length - 1; i >= 0; i--) {
      const k = sessionStorage.key(i);
      if (k && (k.indexOf(SEEN) === 0 || k.indexOf(READS) === 0)) sessionStorage.removeItem(k);
    }
  } catch (e) { /* the copies age out by themselves */ }
  try { if (/^[0-9a-f]{20}$/.test(String(code))) sessionStorage.setItem(ME_OUT_KEY, String(code)); } catch (e) { /* not noted */ }
  return others.length > 0 ? others[0].c : '';
}

// Everyone off this phone: each driver's alerts stopped, then the lot forgotten.
function meSignOutAll() {
  const list = meDrivers();
  const current = meCode();
  for (const d of list) if (d.c !== current) meStopPush(d.c);
  meKeepDrivers([]);
  meSignOut(current || (list[0] ? list[0].c : ''));
  meForget();
}

// A JUNIOR'S SIGN-IN EXPIRES (15 Nov 2026, children's privacy 2.6). A
// phone remembered a driver until they signed out, which for a child's
// badge on a shared or handed-down phone could be for good. A junior's
// sign-in is now forgotten 30 days after it was made - the relay says
// which drivers are juniors when their night opens (junior: true) - and
// they sign in again with their PIN or badge. Adults' are kept as before.
// The time and the junior mark are kept beside the list, by code, in
// ME_AT_KEY ({ code: { t: ms, j: true } }), so the list itself is what it
// was. A driver remembered before this has no time: their 30 days start
// from the first visit since.
const ME_JUNIOR_DAYS = 30;
const ME_AT_KEY = 'hg-me-at-' + CLUB;

function meSignIns() {
  try {
    const at = JSON.parse(localStorage.getItem(ME_AT_KEY) || '{}');
    return at && typeof at === 'object' && !Array.isArray(at) ? at : {};
  } catch (e) { return {}; }
}

function meKeepSignIns(at) {
  try {
    if (Object.keys(at).length > 0) localStorage.setItem(ME_AT_KEY, JSON.stringify(at));
    else localStorage.removeItem(ME_AT_KEY);
  } catch (e) { /* the next visit stamps it again */ }
}

// Noted when a driver is remembered: the time of the sign-in (kept, not
// moved, on later visits) and whether the relay says they are a junior.
function meNoteSignIn(code, junior) {
  const at = meSignIns();
  const was = at[code] && typeof at[code] === 'object' ? at[code] : {};
  const one = { t: typeof was.t === 'number' && isFinite(was.t) ? was.t : Date.now() };
  if (junior === true || (junior === undefined && was.j === true)) one.j = true;
  at[code] = one;
  meKeepSignIns(at);
}

function meExpireJuniors() {
  const codes = meDrivers().map((d) => d.c);
  const shown = meCode();
  if (shown && codes.indexOf(shown) < 0) codes.push(shown);
  const at = meSignIns();
  const now = Date.now();
  const kept = {};
  for (const c of codes) {
    const one = at[c] && typeof at[c] === 'object' ? at[c] : {};
    kept[c] = { t: typeof one.t === 'number' && isFinite(one.t) ? one.t : now };
    if (one.j === true) kept[c].j = true;
  }
  meKeepSignIns(kept);
  for (const c of codes) {
    if (kept[c].j === true && now - kept[c].t > ME_JUNIOR_DAYS * 24 * 3600 * 1000) {
      // Signed out as a sign-out does it: alerts stopped, the night's copies forgotten.
      meSignOut(c);
      if (meCode() === c) meForget();
      const left = meSignIns();
      delete left[c];
      meKeepSignIns(left);
    }
  }
}
try { meExpireJuniors(); } catch (e) { /* kept until the next page */ }

// Whether this tab signed out of this code and is being taken back to it -
// Back, Forward, a reload, or a page the browser kept (restored). A badge
// link opened afresh is the driver's own way in, so it clears the note.
function meSignedOut(code, restored) {
  let out = '';
  try { out = sessionStorage.getItem(ME_OUT_KEY) || ''; } catch (e) { return false; }
  if (!code || out !== code) return false;
  if (restored) return true;
  let how = '';
  try {
    const n = performance.getEntriesByType('navigation');
    how = n && n[0] ? String(n[0].type) : '';
  } catch (e) { /* not known: treated as going back */ }
  if (how === 'navigate') {
    try { sessionStorage.removeItem(ME_OUT_KEY); } catch (e) { /* stays noted */ }
    return false;
  }
  return true;
}

function meToPin() {
  const to = '/c/' + encodeURIComponent(CLUB) + '/mynight';
  try { location.replace(to); } catch (e) { location.href = to; }
}

// THE PAGES UNDER ONE BAR (1 Nov 2026, see ONE BAR in the style): a tap on
// a tab, or on a link to another of the club's pages, loads that page in a
// frame behind the one on screen and swaps the two once it has loaded, so
// the screen never goes blank and the bar is never redrawn. Run by the
// home-screen icon's page (appShellPage), and by a Live page holding the
// bar while it listens (hcHold).
//
// LISTEN CARRIES ON ACROSS THE TABS (11 Nov 2026, Asher: "make the audio of
// the listen now on the relay continue if you move from tab to tab. if you
// turn on listen to my laps then it would stop of course."). A page left
// while it is listening (hcListening) is kept out of sight instead of
// thrown away, and is the one shown again when its tab is tapped. Lap times
// turned on anywhere stop it (hcHushListen).
const HC_HOME = '/c/' + encodeURIComponent(CLUB);
let hcStage = null;
let hcShown = null;
let hcComing = null;
// The page kept playing out of sight: a frame, or 'self' for a Live page
// holding the bar (hcHold).
let hcKept = null;
let hcHeld = false;
let hcHeldPath = '';
// This page's own address once it has held the bar, kept after it lets go.
let hcHeldOnce = '';
let hcHeldTitle = '';
let hcHeldLit = null;
// Only the club's own pages are ever shown under the bar.
// Bug hunt 11 (2026-11-05): and as the browser will load it - a path like
// /c/club/../other resolves to another club's page - so the resolved
// pathname must still be the club's own.
function hcInside(path) {
  if (!(typeof path === 'string' && (path === HC_HOME || ['/', '?', '#'].indexOf(path.charAt(HC_HOME.length)) >= 0)
    && path.indexOf(HC_HOME) === 0 && path.indexOf('//') < 0 && path.indexOf('\\\\') < 0)) return false;
  try {
    const u = new URL(path, location.origin);
    return u.origin === location.origin && (u.pathname === HC_HOME || u.pathname.indexOf(HC_HOME + '/') === 0);
  } catch (e) { return false; }
}
// One page whether or not its address ends in a slash: the Home tab is
// /c/<club>/ since 14 Nov 2026 (inside the service worker's scope, so it
// opens with no signal), and a phone may still have /c/<club> open.
function hcNorm(path) {
  return typeof path === 'string' && path.length > 1 ? path.replace(/[/]+$/, '') : path;
}
function hcPathOf(path) {
  try { return hcNorm(new URL(path, location.origin).pathname); } catch (e) { return ''; }
}
function hcFrameFor(path) {
  const f = document.createElement('iframe');
  f.className = 'hcnext';
  f.title = CLUB_NAME;
  // Race video (V3): a player nested in a page here can only go fullscreen,
  // or picture-in-picture, if every frame above it allows it.
  f.allow = 'fullscreen; picture-in-picture; autoplay; encrypted-media';
  f.addEventListener('load', () => hcLanded(f));
  f.src = path;
  hcStage.appendChild(f);
  // A page slow to load is shown as it is rather than never.
  setTimeout(() => { if (hcComing === f) hcLanded(f); }, 4000);
  return f;
}
// Whether this window, or the page in a frame, is listening right now.
function hcListeningIn(w) {
  try { return !!w && typeof w.hcListening === 'function' && w.hcListening() === true; } catch (e) { return false; }
}
// Out of sight, still playing. Only one page is ever kept.
function hcKeep(f) {
  if (hcKept && hcKept !== 'self' && hcKept !== f) hcKept.remove();
  hcKept = f;
  f.className = 'hckept';
}
// The old page stays underneath for two more frames, so there is never a
// frame with neither.
function hcLetGo(old) {
  old.className = 'hcnext';
  requestAnimationFrame(() => requestAnimationFrame(() => old.remove()));
}
function hcLanded(f) {
  if (f === hcComing) {
    hcComing = null;
    const old = hcShown;
    hcShown = f;
    f.className = '';
    if (old) {
      if (hcListeningIn(old.contentWindow)) hcKeep(old); else hcLetGo(old);
    }
  } else if (f !== hcShown) {
    return;
  }
  hcSync();
}
// The page under the bar loads another page itself (signing in on Me, say):
// the bar follows it, marking its tab and showing its address.
function hcSync() {
  if (!hcShown) return;
  let doc = null;
  let path = '';
  try { doc = hcShown.contentDocument; path = hcShown.contentWindow.location.pathname + hcShown.contentWindow.location.search + hcShown.contentWindow.location.hash; } catch (e) { return; }
  if (!doc) return;
  if (hcInside(path)) history.replaceState(null, '', path);
  if (doc.title) document.title = doc.title;
  const theirs = Array.from(doc.querySelectorAll('nav.tabs a'));
  const lit = doc.querySelector('nav.tabs a[aria-current]');
  const at = lit ? theirs.indexOf(lit) : -1;
  document.querySelectorAll('nav.tabs a').forEach((a, i) => {
    if (i === at) a.setAttribute('aria-current', 'page'); else a.removeAttribute('aria-current');
  });
  meTab();
}
// The kept page back on screen, just as it was - still playing.
function hcBringBack() {
  if (hcComing) { hcComing.remove(); hcComing = null; }
  if (hcKept === 'self') { hcUnhold(); return; }
  const f = hcKept;
  const old = hcShown;
  hcKept = null;
  hcShown = f;
  f.className = '';
  if (old) hcLetGo(old);
  hcSync();
}
function hcGo(path) {
  if (!hcInside(path)) return;
  if (hcKept) {
    let keptPath = hcHeldPath;
    if (hcKept !== 'self') { try { keptPath = hcKept.contentWindow.location.pathname; } catch (e) { keptPath = ''; } }
    if (keptPath !== '' && hcPathOf(keptPath) === hcPathOf(path)) { hcBringBack(); return; }
  }
  if (hcComing) hcComing.remove();
  hcComing = hcFrameFor(path);
}
window.hcGo = hcGo;
// BACK THROUGH THE TABS (14 Nov 2026, driver phone plan item 18): the bar's
// page shows whichever page its history now says - a kept page playing out
// of sight comes back as it was (hcGo), the Live page holding the bar takes
// it back (hcUnhold). Home with nothing behind it leaves the app.
try {
  addEventListener('popstate', () => {
    const path = location.pathname + location.search + location.hash;
    // A Live page that held the bar and took it back (bug hunt 20 #4) still
    // has the other tabs' entries in its history: Back onto one of them
    // changed the address and left Live on screen. It holds the bar again
    // and shows that page.
    if (!SHELL && !hcHeld) {
      if (hcHeldOnce === '' || hcPathOf(path) === hcPathOf(hcHeldOnce) || !hcInside(path)) return;
      hcHold(hcHeldOnce);
      if (typeof hcCount === 'function') hcCount('back_used');
      hcGo(path);
      return;
    }
    if (hcHeld && hcPathOf(path) === hcPathOf(hcHeldPath)) { hcUnhold(); return; }
    if (hcInside(path)) { if (typeof hcCount === 'function') hcCount('back_used'); hcGo(path); }
  });
} catch (e) { /* no window events here */ }
function hcTop() {
  try {
    const doc = hcShown ? hcShown.contentDocument : document;
    doc.body.scrollTo({ top: 0, behavior: 'smooth' });
    doc.documentElement.scrollTo({ top: 0, behavior: 'smooth' });
  } catch (e) { /* nothing to scroll */ }
}
// A page in a phone's browser that is listening, with the bar along the
// bottom of the screen, holds the bar rather than being left (hcHold). A
// wider screen, whose tabs scroll with the page, leaves as it always did.
function hcWouldHold() {
  if (SHELL || FRAMED || hcHeld || !hcListeningIn(window)) return false;
  const nav = document.querySelector('nav.tabs');
  try { return !!nav && getComputedStyle(nav).position === 'fixed'; } catch (e) { return false; }
}
// This page becomes the bar's page for as long as the other tabs are shown:
// it stays where it is, playing, under a stage of frames.
function hcHold(own) {
  if (hcHeld) return;
  hcHeld = true;
  // Held again from Back (own), the address is already the other page's.
  hcHeldPath = typeof own === 'string' && own !== '' ? own : location.pathname + location.search + location.hash;
  hcHeldOnce = hcHeldPath;
  hcHeldTitle = document.title;
  // This page's own tab, by its address: the tab just tapped is already lit.
  hcHeldLit = Array.from(document.querySelectorAll('nav.tabs a')).find((a) => hcPathOf(a.href) === hcPathOf(hcHeldPath))
    || document.querySelector('nav.tabs a[aria-current]');
  hcKept = 'self';
  if (!document.getElementById('hcprobe')) {
    const probe = document.createElement('div');
    probe.className = 'hcprobe';
    probe.id = 'hcprobe';
    probe.setAttribute('aria-hidden', 'true');
    document.body.appendChild(probe);
  }
  hcStage = document.createElement('div');
  hcStage.className = 'hcstage';
  document.body.appendChild(hcStage);
  document.documentElement.classList.add('hcheld');
}
// Back to this page's own tab: the frames go, and it is a page again.
function hcUnhold() {
  if (!hcHeld) return;
  hcHeld = false;
  hcKept = null;
  hcShown = null;
  hcComing = null;
  if (hcStage) hcStage.remove();
  hcStage = null;
  document.documentElement.classList.remove('hcheld');
  try { history.replaceState(null, '', hcHeldPath); } catch (e) { /* the address stays */ }
  if (hcHeldTitle) document.title = hcHeldTitle;
  document.querySelectorAll('nav.tabs a').forEach((a) => {
    if (a === hcHeldLit) a.setAttribute('aria-current', 'page'); else a.removeAttribute('aria-current');
  });
  meTab();
}
// Lap times turned on stop Listen: here, and in the page kept out of sight.
function hcDropKept() {
  if (!hcKept) return;
  if (hcKept === 'self') {
    try { if (typeof window.hcStopListen === 'function') window.hcStopListen(); } catch (e) { /* not listening */ }
    return;
  }
  try { if (typeof hcKept.contentWindow.hcStopListen === 'function') hcKept.contentWindow.hcStopListen(); } catch (e) { /* going anyway */ }
  hcKept.remove();
  hcKept = null;
}
window.hcDropKept = hcDropKept;
function hcHushListen() {
  try { if (typeof window.hcStopListen === 'function') window.hcStopListen(); } catch (e) { /* not listening */ }
  hcDropKept();
  try { if (FRAMED && typeof parent.hcDropKept === 'function') parent.hcDropKept(); } catch (e) { /* no bar's page */ }
}

// THE TAPPED TAB LIGHTS AT ONCE, AND ITS PAGE IS READ AHEAD (1 Nov 2026,
// Asher: "nav tabs still flicker when clicking"). The line over the current
// tab used to stay on the old tab until the next page arrived and then jump,
// so the tap shows where it is going straight away. A finger landing on a
// tab starts that page's reads (the ones it made last time on this phone),
// and the tap waits for them, a third of a second at most, so the next page
// opens drawn with what is new rather than what was last seen. Back to the
// page's own tab if the phone brings this page back from its history.
(function () {
  const tabs = document.querySelector('nav.tabs');
  if (!tabs) return;
  const own = tabs.querySelector('a[aria-current]');
  const light = (a) => {
    tabs.querySelectorAll('a[aria-current]').forEach((x) => { if (x !== a) x.removeAttribute('aria-current'); });
    if (a) a.setAttribute('aria-current', 'page');
  };
  const pageOf = (a) => { try { return hcNorm(new URL(a.href, location.href).pathname); } catch (e) { return ''; } };
  const here = () => hcNorm(location.pathname);
  let ahead = null;
  let aheadFor = '';
  tabs.addEventListener('pointerdown', (e) => {
    const a = e.target instanceof Element ? e.target.closest('a') : null;
    if (!a || e.button !== 0) return;
    const page = pageOf(a);
    if (page === '' || page === here()) return;
    const list = readsOf(page);
    aheadFor = page;
    ahead = list.length === 0 ? null : Promise.all(list.map((p) => grab(p, 0, page).catch(() => null)));
  });
  tabs.addEventListener('click', (e) => {
    const a = e.target instanceof Element ? e.target.closest('a') : null;
    if (!a || e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return;
    light(a);
    const page = pageOf(a);
    // Listening in a phone's browser: this page holds the bar and stays,
    // playing, under the other tabs (hcHold) - or, tapped on its own tab,
    // goes back to its top rather than loading again.
    if (hcWouldHold()) {
      e.preventDefault();
      ahead = null;
      if (page === here()) { hcTop(); return; }
      hcHold();
    }
    if (SHELL || hcHeld) {
      // The bar stays; only the page under it changes. The page already
      // showing goes back to its top instead.
      e.preventDefault();
      if (page === here()) { ahead = null; hcTop(); return; }
      const u = new URL(a.href, location.href);
      const waiting = ahead && page === aheadFor ? ahead : null;
      ahead = null;
      let sent = false;
      // A step in the phone's history for each tab (14 Nov 2026, driver
      // phone plan item 18): the frames never made one, so Android's Back
      // left the app from any tab. Back now walks the tabs, to Home and out.
      const send = () => {
        if (sent) return;
        sent = true;
        const to = u.pathname + u.search + u.hash;
        try { history.pushState({ hc: 1 }, '', to); } catch (e2) { /* Back leaves, as before */ }
        hcGo(to);
      };
      if (waiting) { waiting.then(send, send); setTimeout(send, 300); } else send();
      return;
    }
    if (!ahead || page !== aheadFor || page === here()) return;
    e.preventDefault();
    const waiting = ahead;
    ahead = null;
    let gone = false;
    const go = () => { if (!gone) { gone = true; location.assign(a.href); } };
    waiting.then(go, go);
    setTimeout(go, 300);
  });
  addEventListener('pageshow', (e) => { if (e.persisted && !SHELL && !hcHeld) { ahead = null; light(own); } });

  // A SWIPE ALONG THE BAR (5 Nov 2026, Asher: "add ability to swipe left
  // and right on the bottom tabs to change screens", then "the swiping is
  // backwards"). The bar follows the finger: a swipe to the right goes to
  // the tab on the right, to the left the one on the left, no wrapping -
  // exactly a tap on that tab, so it lights, reads ahead and swaps the page
  // as a tap does. Only on the bar: the page above has sideways swipes of
  // its own (Me's spaces, the Garage's cars). A finger that moved is never
  // also a tap on the tab it lifted from.
  let sx = 0, sy = 0, st = 0, swiped = 0;
  tabs.addEventListener('touchstart', (e) => {
    if (e.touches.length !== 1) { st = 0; return; }
    sx = e.touches[0].clientX; sy = e.touches[0].clientY; st = Date.now();
  }, { passive: true });
  tabs.addEventListener('touchend', (e) => {
    if (!st || e.changedTouches.length !== 1) return;
    const dx = e.changedTouches[0].clientX - sx;
    const dy = e.changedTouches[0].clientY - sy;
    const quick = Date.now() - st < 700;
    st = 0;
    if (!quick || Math.abs(dx) < 40 || Math.abs(dx) < Math.abs(dy) * 1.5) return;
    const all = Array.from(tabs.querySelectorAll('a'));
    const at = all.indexOf(tabs.querySelector('a[aria-current]'));
    if (at < 0) return;
    const to = all[at + (dx > 0 ? 1 : -1)];
    if (!to) return;
    swiped = Date.now();
    // The read-ahead a finger landing on the tab would have started.
    try { to.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true, button: 0 })); } catch (err) { /* no read-ahead */ }
    to.click();
  }, { passive: true });
  tabs.addEventListener('click', (e) => {
    if (e.isTrusted && swiped && Date.now() - swiped < 500) { e.preventDefault(); e.stopImmediatePropagation(); }
  }, true);
})();

// The Me tab goes straight to a remembered night. Again whenever the
// home-screen icon's bar changes page, since signing in or out happens on
// the page under it.
function meTab() {
  const me = document.querySelector('nav.tabs a[href$="/mynight"], nav.tabs a[href*="/night#d="]');
  if (!me) return;
  const code = meCode();
  if (code) me.setAttribute('href', '/c/' + encodeURIComponent(CLUB) + '/night#d=' + code);
  else me.setAttribute('href', '/c/' + encodeURIComponent(CLUB) + '/mynight');
}
meTab();

// A page under the home-screen icon's bar hands its links to the club's
// other pages up to the bar's page, which loads them the same way as a tab
// (behind the page on screen, swapped in once drawn), so the bar stays put
// for those too. Last in line, so a link some other script has already
// dealt with is left alone; a link elsewhere, a file, or the same page
// again is the browser's as before. A Live page listening in a phone's
// browser does the same with its own links (hcHold), so following one does
// not stop the sound.
if (!SHELL && typeof window.addEventListener === 'function') {
  window.addEventListener('click', (e) => {
    if (e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return;
    const a = e.target instanceof Element ? e.target.closest('a[href]') : null;
    if (!a || (a.target !== '' && a.target !== '_self') || a.hasAttribute('download')) return;
    let url = null;
    try { url = new URL(a.href, location.href); } catch (err) { return; }
    const home = '/c/' + encodeURIComponent(CLUB);
    if (url.origin !== location.origin || (url.pathname !== home && url.pathname.indexOf(home + '/') !== 0)) return;
    // WHY (2026-11-05, Bug hunt 11: a doubled backslash): this sits in a
    // template literal, where a lone backslash-dot cooks to a bare dot, so
    // "looks like a file" matched every club page and no link reached hcGo.
    if (/\\.[A-Za-z0-9]+$/.test(url.pathname) || url.pathname.indexOf(home + '/clip/') === 0) return;
    if (url.pathname === location.pathname && url.search === location.search) return;
    let go = null;
    if (FRAMED) {
      try { go = parent.hcGo; } catch (err) { return; }
    } else if (hcWouldHold()) {
      go = (to) => { hcHold(); hcGo(to); };
    }
    if (typeof go !== 'function') return;
    e.preventDefault();
    go(url.pathname + url.search + url.hash);
  });
}

// The red dot on the Live tab while a car is on track (29 Oct 2026, relay
// navigation round 1), so a driver on Results or their own night can see a
// race has started without opening Live. The same reading Home's "On track
// now" makes, and the same two minutes before a laptop that went quiet
// stops counting. Not on Live itself, which says so in big letters.
(function () {
  const tabs = document.querySelector('nav.tabs');
  const live = tabs ? tabs.querySelector('a.lv') : null;
  if (!tabs || !live || live.hasAttribute('aria-current')) return;
  const RACING = ['Staging', 'Countdown', 'Racing'];
  poll(async () => {
    const answer = await grab('/snapshot/state').catch(() => null);
    const frame = answer && !answer.missing && answer.body ? answer.body : null;
    const s = frame && frame.body ? frame.body : null;
    // On the relay's clock (bug hunt 24) - see hcRelayAge.
    const fresh = frame !== null && hcRelayAge(Date.parse(frame.publishedAt)) < 120000;
    tabs.classList.toggle('racing', !!(s && fresh && RACING.includes(String(s.state))));
  }, 30000);
})();

// "What's HeatCaller?" (30 Oct 2026, relay branding): the footer's mark,
// and anything else marked data-hc-about, opens the sheet instead of
// leaving for heatcaller.com. Closed by its Close button, a tap outside
// it, or Escape, and focus goes back where it was.
(function () {
  const sheet = document.getElementById('hcabout');
  if (!sheet) return;
  let back = null;
  const close = () => {
    sheet.hidden = true;
    if (back && typeof back.focus === 'function') back.focus();
  };
  document.addEventListener('click', (e) => {
    const t = e.target instanceof Element ? e.target : null;
    if (!t) return;
    if (t.closest('[data-hc-about]')) {
      e.preventDefault();
      back = document.activeElement;
      sheet.hidden = false;
      const shut = sheet.querySelector('[data-hc-close]');
      if (shut) shut.focus();
      return;
    }
    if (!sheet.hidden && (t === sheet || t.closest('[data-hc-close]'))) close();
  });
  document.addEventListener('keydown', (e) => {
    if (e.key === 'Escape' && !sheet.hidden) close();
  });
})();
`;

/**
 * ONE CACHED SCRIPT AND STYLE FOR EVERY PAGE (19 Nov 2026, driver phone plan
 * item 1 step 6). Every club page used to carry the whole of STYLE and
 * COMMON_JS inline - the same couple of hundred KB on every tab, fetched
 * again on every visit because a page is no-store. Now the identical part
 * is two files, /c/<club>/app.css and /c/<club>/app.js, each named by a
 * fingerprint of its own words (?v=), which the browser keeps for a year
 * (immutable) and the club's service worker keeps for the build
 * (push.ts, cache first). A change to either is a new fingerprint, so a
 * deploy never leaves a phone on an old copy.
 *
 * What stays in each page: the club's own colours (the :root overrides,
 * which differ per club and come after app.css so they win), the sunset
 * look, and the page's own script, which runs after app.js because both
 * are plain scripts at the end of the body, in that order - the same order
 * as when they were one script, and top-level names are shared between
 * classic scripts, so the page's script sees every helper app.js declares.
 *
 * Under the club's own address (not one for the whole relay) so the club's
 * service worker, whose scope is /c/<club>/, can keep them for no signal.
 * The words are the same for every club.
 */
export interface SharedAsset {
  readonly body: string;
  /** Twelve hex characters of the body's sha256: the ?v= in its address. */
  readonly version: string;
  readonly type: string;
}

function sharedAsset(body: string, type: string): SharedAsset {
  return Object.freeze({ body, type, version: createHash("sha256").update(body).digest("hex").slice(0, 12) });
}

// hcShared and --hc-app say each file arrived (see HC_SHARED_CHECK_JS).
export const SHARED_ASSETS: Readonly<Record<string, SharedAsset>> = Object.freeze({
  "app.js": sharedAsset(COMMON_JS + "\nvar hcShared = true;\n", "text/javascript; charset=utf-8"),
  "app.css": sharedAsset(STYLE + "\n:root { --hc-app: 1; }\n", "text/css; charset=utf-8"),
});

/** The shared file of that name, or undefined: app.js and app.css only. */
export function sharedAssetOf(name: string): SharedAsset | undefined {
  return Object.prototype.hasOwnProperty.call(SHARED_ASSETS, name) ? SHARED_ASSETS[name] : undefined;
}

/** A shared file's address under the club, with its fingerprint. club is already escaped. */
function sharedAssetHref(club: string, name: "app.js" | "app.css"): string {
  return `/c/${club}/${name}?v=${(SHARED_ASSETS[name] as SharedAsset).version}`;
}

/** The two tags that bring the shared files into a page: the style in the head, the script at the end of the body. */
function sharedStyleTag(club: string): string {
  return `<link rel="stylesheet" href="${sharedAssetHref(club, "app.css")}">`;
}

function sharedScriptTag(club: string, nonce: string): string {
  return `<script src="${sharedAssetHref(club, "app.js")}" nonce="${escapeHtml(nonce)}"></script>`;
}

/**
 * The first lines of every page's own script: when app.js or app.css did
 * not arrive (a page the phone kept, opened with no signal before the
 * files were ever kept), say so in plain words with a way to try again,
 * and size the icons, which are drawn huge without the style. The page's
 * own script still runs after it and draws what it can.
 */
const HC_SHARED_CHECK_JS = `
(function () {
  var js = typeof hcShared !== 'undefined' && hcShared === true;
  var css = true;
  try { css = getComputedStyle(document.documentElement).getPropertyValue('--hc-app').trim() !== ''; } catch (e) { css = true; }
  if (js && css) return;
  try {
    if (!css) {
      var st = document.createElement('style');
      st.textContent = 'svg{width:24px;height:24px}body{margin:0;padding:12px;font:16px/1.45 system-ui,sans-serif}';
      document.head.appendChild(st);
    }
    var bar = document.createElement('div');
    bar.setAttribute('role', 'status');
    bar.style.cssText = 'position:sticky;top:0;z-index:60;padding:12px 16px;background:#FFD23F;color:#111;font:600 16px/1.4 system-ui,sans-serif';
    bar.textContent = 'This page didn\u2019t load fully. ';
    var again = document.createElement('button');
    again.type = 'button';
    again.textContent = 'Tap to try again';
    again.style.cssText = 'font:inherit;min-height:44px;margin-left:4px';
    again.addEventListener('click', function () { location.reload(); });
    bar.appendChild(again);
    document.body.insertBefore(bar, document.body.firstChild);
  } catch (e) { /* nothing more to do */ }
})();
`;

interface Shell {
  readonly club: string;
  readonly clubName: string;
  readonly active: "home" | "live" | "schedule" | "results" | "standings" | "badges" | "tracks" | "checkin" | "signup" | "night" | "mynight" | "missing" | "cookies";
  readonly heading: string;
  readonly sub: string;
  readonly body: string;
  readonly script: string;
  /** Asks search engines to leave the page out - for a page reached only by a link somebody was sent, like sign-up. */
  readonly noindex?: boolean;
  /** No driver themes here - the page keeps the club's own look and has no Look button (the family page). */
  readonly noThemes?: boolean;
  /**
   * The page's own address when it is not /c/<club>/<active> (the podium
   * videos page used it until 28 Oct 2026). Already a relay path; escaped
   * in shell().
   */
  readonly path?: string;
}

function escapeHtml(value: string): string {
  return value.replace(/[&<>"']/g, (c) =>
    ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c] ?? c,
  );
}

/**
 * The club's links elsewhere - Facebook, Instagram, its own website - as
 * anchors, or "" when it has none.
 *
 * Every address has already been through site.ts's safeLink: absolute http
 * or https, parsed and re-written by the URL parser, no user name or
 * password in it. It is escaped here all the same, since it goes into an
 * attribute. The words are site.ts's own labels, never text the laptop
 * sent. A new tab, with no opener and no referrer: the club's page should
 * not be reachable from a social site's script, and which page somebody
 * came from is nobody else's business. "me" says the club owns the page
 * it links to, which some of those sites use to show a verified link back.
 */
function socialAnchors(links: readonly SocialLink[], clubName = ""): string {
  return links
    .map((link) => {
      const label = escapeHtml(link.label);
      // THE CLUB IN EACH ICON'S NAME (19 Nov 2026, driver phone plan item
      // 23 step 3): "Upstate Mini Z on Instagram", so a screen reader says
      // whose page it opens, not only which service. The tooltip stays the
      // service's own short word.
      const named = clubName.trim() === "" ? label : `${escapeHtml(clubName.trim())} on ${label}`;
      const icon = SOCIAL_ICONS[link.kind];
      // ICONS, NOT WORDS (5 Nov 2026, Asher: "replace the socials labels
      // with icons"). The platform's name stays as the link's accessible
      // name and its tooltip, so a screen reader still says "Facebook".
      return icon === undefined
        ? `<a href="${escapeHtml(link.url)}" target="_blank" rel="noopener noreferrer me">${label}</a>`
        : `<a class="soc" href="${escapeHtml(link.url)}" target="_blank" rel="noopener noreferrer me" aria-label="${named}" title="${label}">`
          + `<svg viewBox="0 0 24 24" aria-hidden="true" focusable="false">${icon}</svg></a>`;
    })
    .join("");
}

/**
 * One small mark per platform SOCIAL_LABELS knows, drawn in the club's own
 * colours (currentColor) on a 24px grid - a plain line drawing of each, not
 * the platforms' own artwork. Fixed markup, nothing from the laptop.
 */
const SOCIAL_ICONS: Readonly<Record<string, string>> = Object.freeze({
  website: '<circle cx="12" cy="12" r="9"/><path d="M3 12h18M12 3a14 14 0 0 1 0 18M12 3a14 14 0 0 0 0 18"/>',
  facebook: '<path d="M14 21v-8h3l.5-3.5H14V7.6c0-1 .4-1.6 1.7-1.6H18V3.1A22 22 0 0 0 15.3 3C12.7 3 11 4.6 11 7.4v2.1H8V13h3v8"/>',
  instagram: '<rect x="3" y="3" width="18" height="18" rx="5"/><circle cx="12" cy="12" r="4"/><circle class="f" cx="17.5" cy="6.5" r="1.1"/>',
  youtube: '<rect x="2.5" y="5.5" width="19" height="13" rx="4"/><path class="f" d="M10 9.2v5.6l4.8-2.8z"/>',
  tiktok: '<path d="M14 3v11.5a3.5 3.5 0 1 1-3.5-3.5M14 3c.4 2.6 2.2 4.4 5 4.6"/>',
  x: '<path d="M4 4h4.5L20 20h-4.5zM20 4l-6.6 7.4M4 20l6.6-7.4"/>',
  discord: '<path d="M8.5 7.5a13 13 0 0 1 7 0M7 17c3 1.4 7 1.4 10 0M6.5 6.5C5 8.8 4 11.6 4 15c1.6 1.6 3.3 2.4 4.5 2.6l1-1.8M17.5 6.5C19 8.8 20 11.6 20 15c-1.6 1.6-3.3 2.4-4.5 2.6l-1-1.8"/>'
    + '<circle class="f" cx="9.5" cy="12.5" r="1.2"/><circle class="f" cx="14.5" cy="12.5" r="1.2"/>',
  whatsapp: '<path d="M4 20l1.3-4.2A8.5 8.5 0 1 1 8.4 19z"/><path d="M9 8.5c0 3.5 2.5 6.5 6.5 6.5l1-1.5-2-1-1 1c-1.2-.5-2.5-1.8-3-3l1-1-1-2z"/>',
});

/**
 * The club's five tabs. club and name are already escaped; lit is the key
 * of the tab to mark as the page's own, or "" for none (the home-screen
 * icon's bar, which marks one once it knows the page under it). icon is an
 * SVG path, drawn only on the phone bar.
 */
function tabsNav(club: string, name: string, lit: string): string {
  const tab = (href: string, label: string, key: string, icon: string, cls = "") =>
    `<a href="/c/${club}/${href}"${cls === "" ? "" : ` class="${cls}"`}${lit === key ? ' aria-current="page"' : ""}>`
    + (icon === "" ? "" : `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="${icon}"/></svg>`)
    + `<span>${label}</span>${key === "live" ? '<i class="dot" aria-hidden="true"></i>' : ""}</a>`;

  return `<nav class="tabs" aria-label="${name}">
      ${tab("", "Home", "home", "M3 11l9-7 9 7M5 10v10h5v-6h4v6h5V10")}
      ${tab("live", "Live", "live", "M12 12h.01M8.5 8.5a5 5 0 0 0 0 7M15.5 8.5a5 5 0 0 1 0 7M5.6 5.6a9 9 0 0 0 0 12.8M18.4 5.6a9 9 0 0 1 0 12.8", "lv")}
      ${tab("schedule", "Schedule", "schedule", "M12 7v5l3 2M21 12a9 9 0 1 1-18 0 9 9 0 0 1 18 0")}
      ${tab("results", "Results", "results", "M5 21V4M5 4h11l-2 4 2 4H5")}
      ${tab("mynight", "Me", "me", "M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8M4 21a8 8 0 0 1 16 0")}
    </nav>`;
}

/**
 * The <html> classes for the phone's theme, when the request carried one
 * (the hg-theme cookie the page keeps beside localStorage): the theme's
 * light or dark in place of the club's, its th-/tc- classes, and the club's
 * own scheme in data-club-scheme so the page's script can put it back.
 * Nothing extra without one, so a page with no theme is drawn as it always was.
 */
function themeHtmlClasses(look: Look, theme: string | undefined): { scheme: string; extra: string; clubScheme: string } {
  const club = look.light ? "light" : "dark";
  const picked = driverThemeOf(theme);
  const t = picked === null ? undefined : DRIVER_THEMES.find((x) => x.id === picked.id);
  if (picked === null || t === undefined) return { scheme: club, extra: "", clubScheme: "" };
  return {
    scheme: t.light ? "light" : "dark",
    extra: ` th-${t.id}${picked.team ? ` tc-${picked.team}` : ""}`,
    clubScheme: ` data-club-scheme="${club}"`,
  };
}

export function shell(page: Shell, context: PageContext): string {
  const club = escapeHtml(page.club);
  const name = escapeHtml(page.clubName);
  const look = context.look;
  const sub = escapeHtml(page.sub);
  const themesOn = look.driverThemes && page.noThemes !== true;
  const themeClasses = themeHtmlClasses(look, themesOn ? context.theme : undefined);

  // One session's card, when this page was asked for by that session's
  // address. Every string on it is a club's own text out of its index -
  // a label somebody typed at the timing desk - and every one of them
  // lands in a meta attribute, which is the one place in this file where
  // a weak escape would be an injection rather than a stray character.
  // So it is escaped here, once, on the way in, and nothing below uses
  // the raw values.
  const card = context.preview;
  const title = card === undefined ? `${name} &mdash; ${escapeHtml(page.heading)}` : escapeHtml(card.title);
  const description = card === undefined ? sub : escapeHtml(card.description);

  // The whole path this page answers to, which for a session is the
  // session's own address rather than the results tab it is drawn on.
  // WHY (22 Oct 2026): a page can say its own address (path), so og:url
  // never names a route that is not there - first needed by the podium
  // videos page, which went on 28 Oct 2026.
  const path: string = card !== undefined
    ? escapeHtml(card.path)
    : page.path !== undefined
      ? escapeHtml(page.path)
      : `/c/${club}${page.active === "home" ? "" : `/${page.active}`}`;

  // A driver's own pages - check in, the PIN box, their night, sign-up -
  // are all "Me" (29 Oct 2026, relay navigation round 1), so none of them
  // looks like a page outside the club's site.
  // Standings and Achievements are part of Results (30 Oct 2026, relay
  // navigation round 5, Asher's pick: "tabs on results"), so all three
  // light up Results and carry its row of tabs. Tracks was the fourth
  // until round 6 the same night, when it moved onto Home (Asher: "move
  // track there as well"), so the Tracks page lights Home.
  const ofResults = page.active === "results" || page.active === "standings" || page.active === "badges";
  const lit = page.active === "checkin" || page.active === "signup" || page.active === "night" || page.active === "mynight"
    ? "me"
    : ofResults ? "results" : page.active === "tracks" ? "home" : page.active;

  // One of Results' own tabs, marked when it is the page itself.
  const subTab = (href: string, label: string) =>
    `<a href="/c/${club}/${href}"${page.active === href ? ' aria-current="page"' : ""}>${label}</a>`;

  // Only hex colours reach here (site.ts refuses anything else, the logo
  // plate included), under variable names this file chose - never a name
  // the laptop sent.
  const variables = Object.entries(look.vars);

  if (look.logo !== undefined && look.logoPlate !== undefined) {
    variables.push(["--logo-plate", look.logoPlate]);
  }

  const overrides = variables.length === 0
    ? ""
    : `<style>:root{${variables.map(([k, v]) => `${k}:${v}`).join(";")}}</style>`;

  const sunset = sunsetLook(look);

  // HeatCaller's byline (under Live's broadcast bug) sits in the name's own
  // block, so it stays beside the name even where a logo pushes the name
  // onto a row of its own.
  const heading = `<div class="hchead">
    <h1>${name} <span>${escapeHtml(page.heading)}</span></h1>
    <div class="hcside">${page.active === "live" ? `
      <span class="onair" aria-hidden="true"><b>LIVE</b></span>` : ""}${page.active === "night" ? `
      <div class="me-si" id="mesi" hidden></div>` : ""}
      <div class="hcby">${HC_SUN}<span>on HeatCaller</span></div>
    </div>
    </div>`;
  // No line under the name saying what the page is for (5 Nov 2026, Asher:
  // "remove all top of page tool tips from relay pages"). The words still
  // describe the page to search engines and link previews (description).

  // The logo's address carries a fingerprint of the logo itself (hex only),
  // so a newly uploaded logo shows at once instead of the cached old one.
  // alt is empty because the club's name is right beside it.
  const brand = look.logo === undefined
    ? heading
    : `<div class="brand">
    <img class="logo${look.logoPlate !== undefined ? " plate" : ""}" src="/c/${club}/logo.png?v=${look.logoVersion ?? ""}" alt="" width="180" height="180">
    <div class="brand-text">${heading}</div>
    </div>`;

  // Absolute, because a link preview is fetched by somebody else's server,
  // which has no idea what a relative address is relative to.
  // The club's logo when it has one, and the home-screen icon (HeatCaller's
  // sun since 30 Oct 2026) when it has not: a link to the club's pages
  // still shows the club's own picture first.
  const origin = escapeHtml(context.origin);
  const icon = look.logo === undefined
    ? `${origin}/c/${club}/icon.png?v=${look.iconVersion}`
    : `${origin}/c/${club}/logo.png?v=${look.logoVersion ?? ""}`;

  // A session's own drawn card when there is one, and the club's square
  // icon for every other page. The difference is not decoration: a
  // 1200x630 picture is what makes a chat app draw a banner instead of a
  // thumbnail, and the width and height below are how it knows to
  // without fetching the image first. The path is a relay path built
  // beside the card itself (preview.ts), never anything a club sent, so
  // escaping it is belt and braces rather than the only guard.
  const banner = card?.image === undefined ? undefined : `${origin}${escapeHtml(card.image)}`;
  const image = banner ?? icon;

  const preview = context.origin === ""
    ? ""
    : `<meta property="og:url" content="${origin}${path}">
<meta property="og:image" content="${image}">${banner === undefined ? "" : `
<meta property="og:image:type" content="image/png">
<meta property="og:image:width" content="1200">
<meta property="og:image:height" content="630">
<meta property="og:image:alt" content="${title}">`}`;

  // Twitter's tags only for a session, which is the only page anybody
  // shares one of. The club's own pages have said what they need to say
  // in the og: tags above for as long as they have existed, and every
  // reader that draws a card falls back to those.
  //
  // summary_large_image only when there really is a large image: asking
  // for the big layout and then handing over a 512-pixel square gets a
  // card with the icon stretched across it, which is worse than the
  // small one it replaced.
  const twitter = card === undefined
    ? ""
    : `
<meta name="twitter:card" content="${banner === undefined ? "summary" : "summary_large_image"}">
<meta name="twitter:title" content="${title}">
<meta name="twitter:description" content="${description}">${context.origin === "" ? "" : `
<meta name="twitter:image" content="${image}">`}`;

  // The club's links, quietly, in every footer - except the home page's,
  // which shows them as a row of buttons of its own (see homePage) and
  // would otherwise say the same thing twice. Nothing at all for a club
  // that has set none.
  const anchors = page.active === "home" ? "" : socialAnchors(look.social, page.clubName);
  const links = anchors === "" ? "" : `<span class="links">${anchors}</span>`;

  return `<!doctype html>
<html lang="en" class="${themeClasses.scheme}${sunset ? " synthwave" : ""}${themeClasses.extra}"${clockAttr(look.clock24)}${tzAttr(look.timeZone)}${themesOn ? "" : " data-nothemes"}${themeClasses.clubScheme}>
<head>
<meta charset="utf-8">
${NO_ZOOM_HEAD}
<meta name="color-scheme" content="${look.light ? "light" : "dark"}">
<meta name="theme-color" content="${look.themeColor}">${page.noindex === true ? `
<meta name="robots" content="noindex, nofollow">` : context.noindex === true ? `
<meta name="robots" content="noindex">` : ""}
<meta name="description" content="${description}">
<meta property="og:type" content="website">
<meta property="og:site_name" content="${name}">
<meta property="og:title" content="${title}">
<meta property="og:description" content="${description}">
${preview}${twitter}
<meta name="apple-mobile-web-app-capable" content="yes">
<meta name="apple-mobile-web-app-status-bar-style" content="${look.light ? "default" : "black-translucent"}">
<meta name="apple-mobile-web-app-title" content="${name}">
<link rel="manifest" href="/c/${club}/manifest.webmanifest">
<link rel="icon" type="image/png" href="/c/${club}/icon.png?v=${look.iconVersion}">
<link rel="apple-touch-icon" href="/c/${club}/icon.png?v=${look.iconVersion}">
<title>${title}</title>
${sharedStyleTag(club)}
${overrides}${sunset ? HC_SUNSET_STYLE : ""}
</head>
<body data-club="${club}" data-club-name="${name}" data-build="${PAGES_BUILD}"${look.emailLink ? ' data-email-link="1"' : ""}${look.signupOpen === true ? ' data-signup="1"' : ""}${look.guide.length > 0 ? ` data-guide="${escapeHtml(JSON.stringify(look.guide))}"` : ""}${look.updates.length > 0 ? ` data-updates="${escapeHtml(JSON.stringify(look.updates))}"` : ""}>${sunset ? HC_SUNSET : ""}
<div class="wrap">
  <header${page.active === "live" ? ' class="onair-room"' : ""}>
    <div class="hcname">${brand}</div>
    ${tabsNav(club, name, lit)}
  </header>${page.active === "night" || page.active === "mynight" ? "" : `
  <div class="hc-owe-bar" id="hc-owe-bar" hidden><a class="me-fee hc-owe" id="hc-owe" href="/c/${club}/mynight"></a></div>`}${ofResults ? `
  <nav class="subtabs" aria-label="Results">
    ${subTab("results", "Sessions")}
    ${subTab("standings", "Standings")}
    ${subTab("badges", "Achievements")}
  </nav>` : ""}
  ${page.body}
  <footer><span id="stamp">&nbsp;</span>${links}<span class="tip">Tap any driver's name to follow them on every page.</span><span class="hcread" id="hcread" role="group" aria-label="Reading"><span>Text</span><button type="button" data-ts="100" aria-label="Text size normal">A</button><button type="button" data-ts="115" aria-label="Text size larger">A+</button><button type="button" data-ts="130" aria-label="Text size largest">A++</button><button type="button" data-hc="1" aria-label="High contrast">Contrast</button>${themesOn ? '<button type="button" data-look="1" aria-haspopup="dialog">Look</button>' : ""}</span><a class="hcpolicy" href="/c/${club}/cookies">Cookies</a><a class="hcmark" href="https://heatcaller.com" aria-label="What's HeatCaller?" data-hc-about>${HC_SUN}${HC_WORD}</a></footer>
</div>
${aboutSheet(name)}
<div id="follow" class="follow" hidden></div>
${sharedScriptTag(club, context.nonce)}
<script nonce="${escapeHtml(context.nonce)}">${HC_SHARED_CHECK_JS}${page.script}</script>
</body>
</html>
`;
}

// ------------------------------------------------------------ lap by lap

/**
 * THE LAP-BY-LAP NUMBERS (28 Oct 2026, asked for by Asher: "We need to make
 * sure that all of the data points, including the graph, are available in
 * the relay. Need feature parity here" - with LiveRC).
 *
 * Arithmetic only, shared by the results page (View laps, the position
 * graph) and a driver's night (their lap stats and lap list), so the two
 * can never disagree about a driver's average or their pace. Each page
 * draws the answers its own way: the results page writes markup, the night
 * page builds elements.
 *
 * What the laptop sends, per driver (MainForm.PublishSessionToRelay,
 * DriverNightExtras): lapsMs - every lap after the start-lap slot; startMs -
 * that slot, green flag to the line; startLaps - for a driver credited the
 * start lap, how many entries at the head of lapsMs are still the start
 * (their dash from the grid, kept in the list as lap 2 since bug hunt 24,
 * 23 Nov 2026 - DriverNightExtras no longer drops it); posAt - their position
 * after each of those laps, worked out on the laptop over the whole field
 * (LapByLap). And per race, its time limit in seconds. Any of them may be
 * missing - a result from before this, a practice, a race with no time
 * limit - and every function here answers null for what it cannot know
 * rather than a number made up to fill the gap.
 *
 * The definitions are LiveRC's, so a club comparing the two sees the same
 * figures: the average of the N quickest laps; the quickest run of 2 or 3
 * laps in a row; the standard deviation of every lap; consistency as 100
 * less the deviation as a percentage of the average lap; and pace as the
 * laps the race would come to at their average so far - the first whole
 * lap past the time limit - with the time that many laps would take.
 */
export const LAPS_JS = `
// Only real lap times: a number above nothing. Anything else in the list
// is left out rather than counted as a zero-second lap.
function lxLaps(list) {
  return Array.isArray(list) ? list.filter((ms) => typeof ms === 'number' && isFinite(ms) && ms > 0) : [];
}

// Whether a start lap was sent: any number in startMs, zero included
// (bug hunt 15). A qualifier's first crossing zeroes their clock and is
// counted as a lap of 0, and a car credited with the start lap at the green
// has 0 there too - both are lap 1 on the card, so their flying laps are
// lap 2 on. Only no startMs at all means no start lap.
function lxHasStart(startMs) {
  return typeof startMs === 'number' && isFinite(startMs) && startMs >= 0;
}

// The lap to mark best: the laptop's own best (the row's fastLapMs, or a
// night's bestMs) when it is one of the laps, else the quickest of them.
// The laptop keeps some laps out of the best - a credited jump-starter's
// run from before the green, the lap through a crash stoppage - so its
// figure is the one the result shows (bug hunt 15).
function lxBest(good, bestMs) {
  if (typeof bestMs === 'number' && isFinite(bestMs) && bestMs > 0 && good.indexOf(bestMs) >= 0) return bestMs;
  return good.length > 0 ? Math.min.apply(null, good) : 0;
}

// THE THEORETICAL BEST (4 Nov 2026, from the relay roadmap): their best
// time in every sector of the split loop, added up - the lap they would
// have done had their best sectors all come on one lap. The laptop sends a
// driver's best sectors with each result (Sectors.Bests); null without a
// split loop, or with a sector missing.
function lxTheoretical(sectors) {
  if (!Array.isArray(sectors) || sectors.length < 2 || !sectors.every((ms) => typeof ms === 'number' && isFinite(ms) && ms > 0)) return null;
  return sectors.reduce((a, ms) => a + ms, 0);
}

function lxMean(list) {
  return list.length === 0 ? null : list.reduce((a, b) => a + b, 0) / list.length;
}

// The quickest k laps in a row, added up; null on fewer than k laps.
function lxConsecutive(list, k) {
  if (list.length < k) return null;
  let run = 0;
  for (let i = 0; i < k; i++) run += list[i];
  let best = run;
  for (let i = k; i < list.length; i++) {
    run += list[i] - list[i - k];
    if (run < best) best = run;
  }
  return best;
}

// WHY (23 Nov 2026, bug hunt 24): a driver credited with the start lap has
// their dash from the grid sent as the first entry of lapsMs, marked by the
// row's startLaps (MainForm.StartLapsInLapsMs, DriverNightExtras.StartLapsOf).
// It stays in the lap list, in step with posAt, but it is not a lap of the
// track: the old pages counted those few seconds in the average, the top 5,
// the best run of laps in a row and the pace. How many entries to leave out
// of the figures: a whole number above nothing, else none.
function lxStartLaps(n) {
  return typeof n === 'number' && isFinite(n) && n > 0 ? Math.floor(n) : 0;
}

// The laps that count for the figures: lapsMs without its start entries.
function lxFlying(list, startLaps) {
  return Array.isArray(list) ? list.slice(lxStartLaps(startLaps)) : list;
}

// LiveRC's lap stats, in ms (consistency in percent), or null with no laps.
// A figure that needs more laps than they did (the top 15 of a 12-lap race)
// is null rather than the average of fewer. startLaps - see lxStartLaps.
function lapStats(raw, bestMs, startLaps) {
  const laps = lxLaps(lxFlying(raw, startLaps));
  if (laps.length === 0) return null;

  const sorted = laps.slice().sort((a, b) => a - b);
  const avg = lxMean(laps);
  const top = (n) => (sorted.length >= n ? lxMean(sorted.slice(0, n)) : null);
  const sd = Math.sqrt(laps.reduce((a, ms) => a + (ms - avg) * (ms - avg), 0) / laps.length);

  return {
    fast: lxBest(sorted, bestMs),
    avg,
    top5: top(5),
    top10: top(10),
    top15: top(15),
    consec2: lxConsecutive(laps, 2),
    consec3: lxConsecutive(laps, 3),
    sd: laps.length >= 2 ? sd : null,
    consistency: laps.length >= 2 && avg > 0 ? Math.max(0, 100 - sd / avg * 100) : null,
  };
}

// The figures in the order LiveRC lists them, as [label, text], leaving out
// any that could not be worked out.
function lapStatLines(stats) {
  if (!stats) return [];
  const ms = (v) => (typeof v === 'number' ? lap(Math.round(v)) : '');
  const lines = [
    ['Fast lap', ms(stats.fast)],
    ['Avg. lap', ms(stats.avg)],
    ['Avg. top 5', ms(stats.top5)],
    ['Avg. top 10', ms(stats.top10)],
    ['Avg. top 15', ms(stats.top15)],
    ['Top 2 consec.', ms(stats.consec2)],
    ['Top 3 consec.', ms(stats.consec3)],
    ['Std. deviation', typeof stats.sd === 'number' ? (stats.sd / 1000).toFixed(3) : ''],
    ['Consistency', typeof stats.consistency === 'number' ? stats.consistency.toFixed(3) + '%' : ''],
  ];
  return lines.filter((line) => line[1] !== '' && line[1] !== '-');
}

// One row per flying lap: {n, ms, best, pace, pos}. pace is "18/3:02.034"
// with a time limit to project over, otherwise ''; pos is the place after
// that lap, or 0 when it is not known. The laps are taken as sent, in
// step with posAt, so a lap's position stays on its own row.
function lapRows(raw, posAt, startMs, lengthS, bestMs, startLaps) {
  const list = Array.isArray(raw) ? raw : [];
  const places = Array.isArray(posAt) && posAt.length === list.length ? posAt : null;
  const limitMs = typeof lengthS === 'number' && lengthS > 0 ? lengthS * 1000 : 0;
  // A credited start's dash (startLaps, bug hunt 24) is listed but is never
  // the best lap and takes no part in the pace - see lxStartLaps.
  const dash = lxStartLaps(startLaps);
  const good = lxLaps(list.slice(dash));
  const quickest = lxBest(good, bestMs);
  const hasStart = lxHasStart(startMs);
  const start = hasStart ? startMs : 0;
  let total = start;
  let counted = 0;
  let shown = 0;
  let marked = false;
  const rows = [];

  // THE START LAP IS LAP 1 (8 Nov 2026, Asher: the race card said "10
  // laps" while the lap list said "Lap times (9)" and the chart stopped at
  // lap 9). The laptop counts green-flag-to-the-line as a driver's first
  // lap and sends it apart as startMs, with lapsMs holding only the flying
  // laps. Numbering those from 1 put every lap one behind the count the
  // card, the result and the announcer all use. So the start lap is the
  // first row, and the flying laps are numbered from 2. It is never the
  // best lap and takes no part in the stats or the pace: it is shorter
  // than a lap and starts from the grid. A start lap of 0 (a qualifier's
  // first crossing, a jump-starter credited at the green) is lap 1 all the
  // same, shown as '-'.
  if (hasStart) rows.push({ n: 1, ms: start, best: false, pace: '', pos: 0, start: true });
  const first = hasStart ? 2 : 1;

  list.forEach((ms, i) => {
    const real = typeof ms === 'number' && isFinite(ms) && ms > 0;
    if (!real) return;
    shown++;
    if (i < dash) {
      const at = places !== null && typeof places[i] === 'number' && places[i] > 0 ? places[i] : 0;
      rows.push({ n: shown - 1 + first, ms, best: false, pace: '', pos: at });
      return;
    }
    total += ms;
    counted++;

    let pace = '';
    if (limitMs > 0) {
      const each = total / counted;
      const laps = Math.max(1, Math.ceil(limitMs / each - 1e-9));
      pace = laps + '/' + lap(Math.round(laps * each));
    }

    const best = !marked && ms === quickest;
    if (best) marked = true;

    const pos = places !== null && typeof places[i] === 'number' && places[i] > 0 ? places[i] : 0;
    rows.push({ n: shown - 1 + first, ms, best, pace, pos });
  });

  return rows;
}

// What sits between a driver and the car in front: whole laps, or the gap
// in seconds on the same lap. Empty for the winner, and for a row either
// side of which did not finish normally - a gap to a DNF means nothing.
function behindWords(row, ahead) {
  if (!row || !ahead || row.status || ahead.status) return '';
  const laps = Number(row.laps);
  const theirs = Number(ahead.laps);
  if (!isFinite(laps) || !isFinite(theirs)) return '';
  if (theirs > laps) {
    const down = theirs - laps;
    return down + (down === 1 ? ' Lap' : ' Laps');
  }
  const gap = Number(row.elapsedMs) - Number(ahead.elapsedMs);
  return isFinite(gap) && gap > 0 && theirs === laps ? lap(gap) : '';
}

// "3:00 Timed" or "20 Laps", from the race's limits; '' without either.
function lengthWords(body) {
  const s = body ? Number(body.lengthS) : 0;
  const laps = body ? Number(body.lapLimit) : 0;
  if (isFinite(s) && s > 0) return clock(s * 1000) + ' Timed';
  if (isFinite(laps) && laps > 0) return laps + ' Laps';
  return '';
}

function ordinalOf(n) {
  const tail = n % 100;
  return n + (tail >= 11 && tail <= 13 ? 'th' : (['th', 'st', 'nd', 'rd'][n % 10] || 'th'));
}
`;

// ---------------------------------------------------------------- results

/**
 * A club's whole archive, four ways into it.
 *
 * Results are kept until the club's quota says otherwise - years of them -
 * so the flat listing this page used to fetch is the wrong thing to ask
 * for: megabytes to a phone on club wi-fi, and one list nobody can find
 * last winter's B final in. What it reads instead is the index the laptop
 * publishes beside the results: one small document per calendar year
 * saying what was run, when, what it was called and who was in it. A year
 * costs one read of tens of kilobytes, and only the screenful somebody is
 * actually looking at is fetched as results, by id.
 *
 * The index is the club's app talking, not the relay's. The relay still
 * has no idea what a result is - that is the rule this whole file exists
 * to keep - and a page that asked it to group results by day would be the
 * end of it. Which also means a club whose app has not been updated
 * publishes no index at all, so every path through here ends at the flat
 * listing drawn exactly as it was before rather than at an empty page.
 *
 * The page is also served at one session's own address,
 * /c/<club>/results/<id>, so that a link to a result can carry a card of
 * its own into a group chat - see preview.ts, and the link helpers below.
 * It is the same page either way: it reads the id off its own path and
 * opens that session, exactly as it does for the older "#s=" links.
 */
const RESULTS_JS = `${CLOCK_JS}
const feed = document.getElementById('feed');
const tools = document.getElementById('tools');
const pager = document.getElementById('pager');
const copy = document.getElementById('copy');
const shortnames = document.getElementById('shortnames');
const yearPick = document.getElementById('year');
const seasonPick = document.getElementById('season');
const driverPick = document.getElementById('driver');
const find = document.getElementById('find');

// The club's name, baked in beside the club's id because a shared link
// has to arrive in somebody's chat saying whose racing it is. The page
// is built with it already; nothing is fetched to find it out.
const NAME = tools.dataset.clubName || '';

// This page's own address. Built from the club rather than read off the
// location, because the location may already have a session on the end
// of it - that is how a shared link arrives.
const HOME = '/c/' + encodeURIComponent(CLUB) + '/results';

// Fifty is the relay's own cap on one ?ids= read, so everything here that
// fetches results asks in fifties: a club night with sixty heats in it is
// two reads rather than one refused one.
const CHUNK = 50;

// A screen of the archive: up to three race days, and never more sessions
// than a single read can carry. A club that runs a dozen heats a night
// gets a night at a time; a club that runs three gets three nights, which
// is a page worth turning.
const DAYS = 3;

// How much of a driver's year, or of a search, is fetched before the page
// offers the rest. Result bodies are the only heavy thing this page ever
// reads, and nobody reads forty races at once.
const STEP = 20;

// How many years back a link that names only a session is chased. A link
// somebody has just been sent is almost always this season or the one
// before it, and reading a decade of indexes to find one heat costs more
// than the link is worth - past this the page opens the newest racing and
// says it could not find that session.
const LOOK = 4;

const OFFLINE = 'Can’t reach the club’s live pages right now. This page keeps trying.';

// Every year the club has published, newest first, and the one on screen.
let years = [];
let year = '';

// That year's index, as the club's app published it, or null until one
// has been read. flat is what a club with no index at all gets, and
// behind is the narrower case of an index this page is too old to read.
let idx = null;
let flat = false;
let behind = false;

// Which screen of that year's race days is on, and how much of a long
// driver history or search has been asked for so far.
let pageAt = 0;
let shown = STEP;

// What a shared link asked for and this page has not shown yet, and what
// the address bar is saying now: the session somebody has open, and the
// race day at the top of the screen.
let wantSession = '';
let wantDay = '';
let marked = '';
let dayOnScreen = '';

// Which draw is the current one. Every view here fetches before it can
// draw, so a year picked while a search is still in the air would be
// painted over by the search's answer landing second.
let turn = 0;
let asked = '';
let booting = false;
// True only while the thirty-second refresh is working, so that a draw
// nobody asked for can fail without saying so. See fail().
let quiet = false;
// WHY (20 Oct 2026): the turn that was current when the refresh began.
// Only draws the refresh itself starts (a later turn) are hushed; a draw
// the reader started just before the refresh fired still says when it
// fails. See fail().
let quietFrom = 0;
let typing = 0;
let lastHtml = '';
let lastIndex = '';

const byYear = new Map();
const bodyOf = new Map();
const dated = new Map();
const opened = new Set();

function when(session, fallback) {
  const raw = session.endedUtc || session.startedUtc || fallback;
  const d = raw ? new Date(raw) : null;
  return d && !isNaN(d) ? d : null;
}

// One body per driver, so a driver's View laps can open under their own
// row and the stripes and the winner's colour still go by driver (see
// .res in the styles).
//
// WHY (28 Oct 2026, asked for by Asher, matching LiveRC's heat results):
// Qual, Laps/Time and Behind, and every driver's laps behind View laps.
// The car moved under the driver's name to make the room on a phone. A
// result from before lap data simply has no View laps; the columns it
// cannot fill are a dash or nothing.
function rows(results, sid) {
  if (!Array.isArray(results) || results.length === 0) {
    return '<tbody><tr><td colspan="6" class="note">No finishers recorded.</td></tr></tbody>';
  }

  return results.map((r, i) => {
    const laps = lxLaps(r.lapsMs);
    const key = String(sid ?? '') + ':' + i;
    const lapsAndTime = r.status
      ? esc(r.status)
      : esc(r.laps ?? '-') + '/' + lap(r.elapsedMs);

    return '<tbody class="drv"><tr>' +
      '<td class="pos">' + esc(r.pos) + '</td>' +
      '<td>' + nm(r.name) + (clsPlace(r) ? '<span class="sec">' + esc(clsPlace(r)) + '</span>' : '') + (r.car ? '<span class="sec">' + esc(r.car) + '</span>' : '') + '</td>' +
      '<td class="n">' + (Number(r.qual) > 0 ? esc(r.qual) : '') + '</td>' +
      '<td class="n">' + lapsAndTime + penChip(r) + '</td>' +
      '<td class="n">' + esc(i === 0 ? '' : behindWords(r, results[i - 1])) + '</td>' +
      '<td class="n">' + lap(r.fastLapMs) + (sectors(r.sectorsMs) ? '<span class="sec">' + esc(sectors(r.sectorsMs)) + '</span>' : '') + '</td>' +
      '</tr>' +
      (laps.length === 0 ? '' :
        '<tr class="lxr"><td colspan="6"><details class="lx" data-lx="' + esc(key) + '"' + (lapsOpen.has(key) ? ' open' : '') + '>' +
        '<summary>View laps</summary>' + (lapsOpen.has(key) ? lapPanel(r, lengthOf) : '') +
        '</details></td></tr>') +
      '</tbody>';
  }).join('');
}

// A shared heat (13 Nov 2026, mixed classes): "2nd in Stock" - the driver's
// place in their own class, which is what their championship scores. The
// laptop sends cls and clsPos only for a race classes shared; any other
// row has neither, and gets nothing.
function clsPlace(r) {
  const at = r ? Math.round(Number(r.clsPos)) : 0;
  const cls = r && typeof r.cls === 'string' ? r.cls.trim() : '';
  return Number.isFinite(at) && at > 0 && cls !== '' ? ordinal(at) + ' in ' + cls : '';
}

// 12 Nov 2026: who was skipped and scored DNS (did not start), under the
// finishers and greyed - the laptop sends their public names as body.dns,
// in the same name pass as the rows. No position, laps or times: they never
// ran. Nothing at all for a result without them (and from an older laptop).
function dnsRows(body) {
  const list = body && Array.isArray(body.dns) ? body.dns.filter((n) => typeof n === 'string' && n.trim() !== '') : [];
  if (list.length === 0) return '';
  return '<tbody class="dns">' + list.map((n) =>
    '<tr><td class="pos">DNS</td><td>' + nm(n) + '</td><td class="n"></td>' +
    '<td class="n">Did not start</td><td class="n"></td><td class="n"></td></tr>').join('') + '</tbody>';
}

// Which drivers' View laps are open, by session and row, so a refresh puts
// them back as they were. The panel is only written while open: a club
// night of sixty heats is not sixty times every driver's lap list.
const lapsOpen = new Set();

// The race's time limit, in seconds, as the session being drawn says -
// set by card() just before its rows are, since a lap list's pace needs it.
let lengthOf = 0;

// One driver's lap stats and lap list, as LiveRC's View Laps shows them.
// Their lap chart is on their own night - see raceDetail there.
function lapPanel(r, lengthS) {
  // r.startLaps: a credited start's dash, listed but left out of the figures (bug hunt 24).
  const stats = lapStatLines(lapStats(r.lapsMs, r.fastLapMs, r.startLaps));
  const theory = lxTheoretical(r.sectorsMs);
  if (theory !== null) stats.push(['Theoretical best', lap(theory)]);
  const list = lapRows(r.lapsMs, r.posAt, r.startMs, lengthS, r.fastLapMs, r.startLaps);
  const pace = list.some((x) => x.pace !== '');
  const pos = list.some((x) => x.pos > 0);

  return '<div class="lxp">' +
    (stats.length === 0 ? '' : '<dl class="lxs">' + stats.map((line) =>
      '<div><dt>' + esc(line[0]) + '</dt><dd>' + esc(line[1]) + '</dd></div>').join('') + '</dl>') +
    '<table class="lxt"><thead><tr><th class="n">#</th><th class="n">Time</th>' +
    (pace ? '<th class="n">Pace</th>' : '') + (pos ? '<th class="n">Pos</th>' : '') + '</tr></thead><tbody>' +
    list.map((x) => '<tr' + (x.best ? ' class="best"' : '') + '><td class="n">' + x.n + '</td><td class="n">' + lap(x.ms) + '</td>' +
      (pace ? '<td class="n">' + esc(x.pace) + '</td>' : '') +
      (pos ? '<td class="n">' + (x.pos > 0 ? esc(ordinalOf(x.pos)) : '') + '</td>' : '') + '</tr>').join('') +
    '</tbody></table></div>';
}

// The lap-by-lap position graph, as LiveRC draws it under a heat: a line
// per driver from where they started (lap 0, their grid slot when it is
// known) through their place after every lap, first at the top. Only for a
// race whose laptop sent the places; a result without them has no graph.
//
// Built as markup like the rest of this page. Every number in it is one
// this function made, and every name goes through esc().
const LINE_COLOURS = ['var(--ln0)', 'var(--ln1)', 'var(--ln2)', 'var(--ln3)', 'var(--ln4)', 'var(--ln5)',
  'var(--ln6)', 'var(--ln7)', 'var(--ln8)', 'var(--ln9)', 'var(--ln10)', 'var(--ln11)'];

function positionGraph(results) {
  const drivers = (Array.isArray(results) ? results : [])
    .filter((r) => r && Array.isArray(r.posAt) && r.posAt.length > 0 && r.posAt.every((p) => typeof p === 'number' && p > 0));

  if (drivers.length < 2) return '';

  // WHY (23 Nov 2026, bug hunt 24): the chart is as deep as the grid slots
  // too. It was sized from the lap places alone, so with a no-show ahead the
  // last starter's slot (6 of 5 cars that ran) was drawn below the chart and
  // their line came up from under the bottom edge. A slot past 40 is no grid
  // slot and gets no lap 0 point.
  const startOf = (r) => { const q = Math.round(Number(r.qual)); return Number.isFinite(q) && q > 0 && q <= 40 ? q : 0; };
  const field = Math.max(drivers.length, ...drivers.map((r) => Math.max(startOf(r), Math.max.apply(null, r.posAt))));
  // posAt is one place per FLYING lap (LapByLap), so with a start lap sent
  // the first of them is the place after lap 2, not lap 1 - see lapRows.
  const first = (r) => lxHasStart(r.startMs) ? 2 : 1;
  const most = Math.max(...drivers.map((r) => r.posAt.length - 1 + first(r)));
  const W = 600;
  const H = 40 + field * 34;
  const L = 34;
  const R = 12;
  const T = 14;
  const B = 28;
  const x = (k) => L + k * (W - L - R) / Math.max(1, most);
  const y = (p) => T + (p - 1) * (H - T - B) / Math.max(1, field - 1);
  let svg = '<svg class="posg" viewBox="0 0 ' + W + ' ' + H + '" role="img" aria-label="Lap-by-lap position graph">';

  for (let p = 1; p <= field; p++) {
    svg += '<line class="grid" x1="' + L + '" x2="' + (W - R) + '" y1="' + y(p).toFixed(1) + '" y2="' + y(p).toFixed(1) + '"/>' +
      '<text class="ax" x="' + (L - 8) + '" y="' + (y(p) + 4).toFixed(1) + '" text-anchor="end">' + p + '</text>';
  }

  const step = most > 30 ? 10 : 5;
  for (let k = 0; k <= most; k += step) {
    svg += '<text class="ax" x="' + x(k).toFixed(1) + '" y="' + (H - 8) + '" text-anchor="middle">' + k + '</text>';
  }

  drivers.forEach((r, i) => {
    const colour = LINE_COLOURS[i % LINE_COLOURS.length];
    const points = [];
    if (startOf(r) > 0) points.push([0, startOf(r)]);
    r.posAt.forEach((p, k) => points.push([k + first(r), p]));
    const path = points.map((pt) => x(pt[0]).toFixed(1) + ',' + y(pt[1]).toFixed(1)).join(' ');
    svg += '<g style="--c:' + colour + '"><polyline points="' + path + '"/>' +
      points.map((pt) => '<circle cx="' + x(pt[0]).toFixed(1) + '" cy="' + y(pt[1]).toFixed(1) + '" r="3"/>').join('') + '</g>';
  });

  svg += '</svg>';

  const key = '<ul class="posk">' + drivers.map((r, i) =>
    '<li><span class="sw" style="--c:' + LINE_COLOURS[i % LINE_COLOURS.length] + '"></span>' + esc(r.name) + '</li>').join('') + '</ul>';

  return '<figure class="posfig"><figcaption>Lap-by-lap position graph</figcaption>' + svg + key + '</figure>';
}

// A small "+5s" or "1 warning" beside a row's time (22 Oct 2026, driver
// experience). Numbers only: the public results document carries penS and
// warn and never the reason, which goes only to the driver's own night.
// Each is whole and positive or it is not drawn, so nothing but digits a
// page made itself reaches the markup; a row from before them has neither.
function penChip(r) {
  const pen = r ? Math.round(Number(r.penS)) : 0;
  const warn = r ? Math.round(Number(r.warn)) : 0;
  const parts = [];

  if (Number.isFinite(pen) && pen > 0) parts.push('+' + pen + 's');
  if (Number.isFinite(warn) && warn > 0) parts.push(warn + (warn === 1 ? ' warning' : ' warnings'));

  return parts.length === 0 ? '' : '<span class="chip" title="Time added or warnings from race control">' + parts.join(' · ') + '</span>';
}

// 1 becomes 1st. Only ever given a finishing position, and the teens are
// worth the line they cost: "11st" in somebody's own history is the sort
// of thing that makes a whole page look made up.
function ordinal(value) {
  const n = Number(value);

  if (!Number.isFinite(n)) return String(value ?? '');

  const tail = Math.abs(n) % 100;
  const suffix = tail >= 11 && tail <= 13 ? 'th' : (['th', 'st', 'nd', 'rd'][Math.abs(n) % 10] || 'th');

  return n + suffix;
}

// Whether two names can be the same driver.
//
// The same string, nearly always. But a club that shortens names has them
// shortened more than once: across the whole year for the index, across
// one heat for the result itself, and across whatever a different year
// happened to contain. So the index's "Alex Ke" is "Alex K" in a heat
// Alex Kemp did not race, and "Alex Kent" in a year Alex Kemp never
// turned up at all. Every one of them is the same name cut short at the
// last word, which is what makes one of any pair the start of the other.
function alike(a, b) {
  const x = String(a ?? '').toLowerCase();
  const y = String(b ?? '').toLowerCase();

  return x !== '' && y !== '' && (x.startsWith(y) || y.startsWith(x));
}

// Which row of a result belongs to the driver the year's index calls
// this. A tie is left alone rather than guessed at: showing somebody
// another driver's finishing position is worse than showing them none.
function myRow(results, name) {
  const want = String(name).toLowerCase();
  const exact = results.filter((r) => String(r.name ?? '').toLowerCase() === want);

  if (exact.length === 1) return exact[0];

  const close = results.filter((r) => alike(r.name, name));

  return close.length === 1 ? close[0] : null;
}

// One session: what the index says about it in the summary, the result
// itself inside. A body of null is a session the index names and the
// relay no longer has - deleted between the two reads - and mine names a
// driver whose own finish goes where the winner usually does.
function card(line, body, mine) {
  const results = body !== null && Array.isArray(body.results) ? body.results : [];
  const facts = [hcHm(line.at), line.track, line.season].filter(Boolean).map(esc).join(' &middot; ');
  const me = mine === '' || results.length === 0 ? null : myRow(results, mine);
  const field = Number(line.drivers) || 0;
  const what = line.label || line.type || 'Session';
  let right = '';

  if (me !== null) {
    // In a shared heat, their place in their own class first - the one
    // their championship counts - then overall.
    right = '<span class="winner">' + (clsPlace(me) ? esc(clsPlace(me)) + ' &middot; ' : '') + esc(ordinal(me.pos)) + ' of ' + results.length + '</span>';
  } else if (results.length > 0) {
    right = '<span class="winner">1st &nbsp;' + nm(results[0].name) + '</span>';
  } else if (body === null && field > 0) {
    right = '<span class="winner">' + field + (field === 1 ? ' driver' : ' drivers') + '</span>';
  }

  return '<details data-id="' + esc(line.id) + '"' + (opened.has(line.id) ? ' open' : '') + '>' +
    '<summary>' +
      '<span class="title">' + esc(what) + '</span>' +
      '<span class="when">' + facts + '</span>' + right +
      shareFor(linkToSession(line.id), what, String(line.day ?? ''), 'Share ' + what) +
    '</summary>' +
    (body === null
      ? '<p class="note">That result isn’t online any more.</p>'
      : '<div class="rvid" data-rv="' + esc(line.id) + '"></div>' +
        (lengthWords(body) === '' ? '' : '<p class="len">Length: ' + esc(lengthWords(body)) + '</p>') +
        '<div class="tw"><table class="res"><thead><tr>' +
        '<th class="pos">Pos</th><th>Driver</th><th class="n">Qual</th>' +
        '<th class="n">Laps/Time</th><th class="n">Behind</th><th class="n">Best</th>' +
        '</tr></thead>' + withLength(body, () => rows(results, line.id)) + dnsRows(body) + '</table></div>' +
        positionGraph(results) + finalsStandings(body) + raceControlLog(body)) +
    '</details>';
}

// THE POLE SHOOTOUT AND THE INVITATIONAL (19 Nov 2026): under a shootout
// run, the shootout order so far (and the pole once every run is in); under
// an Invitational main, the standings on points with it in. The laptop sends
// body.standings for those races only, names already made public; any other
// result - and one from an older laptop - has none, and gets nothing.
function finalsStandings(body) {
  const s = body && body.standings && typeof body.standings === 'object' ? body.standings : null;
  const rows = s && Array.isArray(s.rows) ? s.rows.filter((r) => r && typeof r.name === 'string') : [];
  if (rows.length === 0) return '';
  return '<div class="fstand"><h4>' + esc(String(s.title || 'Standings')) + '</h4>' +
    (s.note ? '<p class="when">' + esc(String(s.note)) + '</p>' : '') +
    '<div class="tw"><table class="res"><thead><tr><th class="pos">Pos</th><th>Driver</th><th class="n">Score</th></tr></thead><tbody>' +
    rows.slice(0, 60).map((r) =>
      '<tr><td class="pos">' + esc(r.pos) + '</td><td>' + nm(r.name) +
      (r.detail ? '<span class="sec">' + esc(String(r.detail)) + '</span>' : '') + '</td>' +
      '<td class="n">' + esc(String(r.value || '')) + '</td></tr>').join('') +
    '</tbody></table></div></div>';
}

// THE RACE CONTROL LOG (4 Nov 2026, from the relay roadmap Asher asked to
// have built): the corrections made to this result since the race - when,
// whose, and what changed - so a result that moved says it moved. Never
// why: the laptop does not send the reasons, which stay on the driver's
// own night.
function raceControlLog(body) {
  const list = body && Array.isArray(body.corrections) ? body.corrections.filter((c) => c && typeof c.change === 'string' && c.change !== '') : [];
  if (list.length === 0) return '';
  const when = (at) => {
    const t = Date.parse(String(at || ''));
    if (!Number.isFinite(t)) return '';
    try { return new Date(t).toLocaleString([], { weekday: 'short', hour12: HC_H12, hour: 'numeric', minute: '2-digit' }); } catch (e) { return ''; }
  };
  return '<div class="rclog"><h4>Race control</h4><p class="when">This result was corrected after the race.</p><ul>' +
    list.slice(0, 20).map((c) => '<li><span class="when">' + esc(when(c.at)) + '</span> ' + nm(String(c.name || 'A driver')) + ': ' + esc(c.change) + '</li>').join('') +
    '</ul></div>';
}

// The rows of one session, drawn with its time limit in hand for pace.
function withLength(body, draw) {
  const was = lengthOf;
  lengthOf = body && Number(body.lengthS) > 0 ? Number(body.lengthS) : 0;
  try { return draw(); } finally { lengthOf = was; }
}

// "2026-09-16" is a calendar day, not an instant. Handed to Date it is
// read as midnight UTC, which anywhere west of London is the day before -
// so a night's racing would file itself under yesterday's heading. Built
// out of its three numbers it is the day the club actually raced, which
// is the day the index means and the day a reader remembers. It is noon,
// not midnight: the labels are drawn in the club's time zone (CLOCK_JS),
// and the phone's midnight is the evening before for a phone ahead of the
// club - noon stays on the same day either side (bug hunt 18).
// WHY (23 Nov 2026, bug hunt 24): the phone's noon only held for a phone
// under 12 hours from the club - a US club's archive read in Sydney still
// headed every night with the day before. The day is now noon UTC, and
// dayLabel, daySay and dayForms draw it in UTC, so no zone can move it.
function dayDate(iso) {
  const parts = /^(\\d{4})-(\\d{2})-(\\d{2})$/.exec(String(iso ?? ''));

  if (parts === null) return null;

  const d = new Date(Date.UTC(Number(parts[1]), Number(parts[2]) - 1, Number(parts[3]), 12));

  return isNaN(d) ? null : d;
}

function dayLabel(iso) {
  const d = dayDate(iso);

  return d === null
    ? (String(iso ?? '') || 'Undated')
    : d.toLocaleDateString([], { weekday: 'long', day: 'numeric', month: 'long', timeZone: 'UTC' });
}

// The same day with its year on it, for a shared link: the headings on
// the page can leave the year to the picker above them, but a line of
// text landing in somebody's chat is read out of all of that - and read
// again months later.
function daySay(iso) {
  const d = dayDate(iso);

  return d === null
    ? ''
    : d.toLocaleDateString([], { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric', timeZone: 'UTC' });
}

// A Date back to the day the index would have filed it under, so that the
// flat list's links look exactly like the archive's.
function isoOf(d) {
  return d.getFullYear() + '-' +
    String(d.getMonth() + 1).padStart(2, '0') + '-' +
    String(d.getDate()).padStart(2, '0');
}

// WHY (23 Nov 2026, bug hunt 24): the race night a session belongs to, as
// the index files it - by when it started, six hours back (a night runs 6am
// to 6am), in the club's zone (CLOCK_JS). The flat list used isoOf on the
// end time, the phone's midnight, so a main that ended at 00:10 got a second
// day heading and a link naming the next day.
function nightIsoOf(session, fallback) {
  const raw = session.startedUtc || session.endedUtc || fallback;
  const t = raw ? new Date(raw).getTime() : NaN;
  if (isNaN(t)) return '';
  try {
    const day = new Date(t - 6 * 3600 * 1000).toLocaleDateString('en-CA', { year: 'numeric', month: '2-digit', day: '2-digit' });
    return /^\\d{4}-\\d{2}-\\d{2}$/.test(day) ? day : '';
  } catch (e) { return ''; }
}

// Every way somebody might type one day into the search box, built once
// per day and kept. A visitor types the order their own country writes
// dates in and the phone's locale is no guide to which, so both orders
// are here, padded and not, with the month's name on either side of the
// day and the weekday for anyone looking up "every Saturday". Matching a
// substring of any of them is what lets "Sep 16", "16/9" and "2026-09"
// all land on the same night's racing.
function dayForms(iso) {
  const known = dated.get(iso);

  if (known !== undefined) return known;

  const d = dayDate(iso);
  const parts = [String(iso ?? '')];

  if (d !== null) {
    const short = d.toLocaleDateString([], { month: 'short', timeZone: 'UTC' });
    const long = d.toLocaleDateString([], { month: 'long', timeZone: 'UTC' });
    const y = d.getUTCFullYear();
    const month = d.getUTCMonth() + 1;

    for (const a of [String(d.getUTCDate()), String(d.getUTCDate()).padStart(2, '0')]) {
      for (const b of [String(month), String(month).padStart(2, '0')]) {
        parts.push(a + '/' + b + '/' + y, b + '/' + a + '/' + y, a + '/' + b, b + '/' + a);
      }

      parts.push(short + ' ' + a, a + ' ' + short, long + ' ' + a, a + ' ' + long);
    }

    parts.push(d.toLocaleDateString([], { timeZone: 'UTC' }), d.toLocaleDateString([], { weekday: 'long', timeZone: 'UTC' }));
  }

  const text = parts.join('|').toLowerCase();

  dated.set(iso, text);

  return text;
}

// ---- links somebody can send -------------------------------------------
//
// A session has an address of its own - /c/<club>/results/<id> - and a
// race day has a fragment - "#d=2026-09-16". The difference is who can
// read it: a card in WhatsApp or Slack is drawn by somebody else's server
// fetching the link and reading the tags in its head, and a fragment
// never reaches a server at all. So the thing worth a card got a path,
// and the relay builds those tags from the club's index (see preview.ts).
//
// A day keeps its fragment. There is no document behind a whole race day
// for the relay to describe, and every "#s=" link shared before any of
// this still opens the session it always named.

function tag(kind, value) {
  return kind + '=' + encodeURIComponent(value);
}

function linkToSession(id) {
  return HOME + '/' + encodeURIComponent(id);
}

function linkToDay(iso) {
  return HOME + '#' + tag('d', iso);
}

// A browser is within its rights to refuse a broken escape, and a link
// somebody retyped by hand is exactly where one turns up.
function undo(value) {
  try {
    return decodeURIComponent(value);
  } catch (e) {
    return '';
  }
}

// What this address is asking for, if it is asking for anything this page
// knows how to find: the session on the end of the path, or the older
// "#s=" that means the same thing. Both are checked against the shapes
// the relay itself allows, so nothing a stranger puts in a link is ever
// asked of it.
function readLink() {
  const path = String(location.pathname ?? '');
  const tail = path.startsWith(HOME + '/') ? undo(path.slice(HOME.length + 1)) : '';
  const asked = new URLSearchParams(String(location.hash ?? '').replace(/^#/, ''));
  const session = tail !== '' ? tail : String(asked.get('s') ?? '');
  const day = String(asked.get('d') ?? '');

  wantSession = /^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$/.test(session) ? session : '';
  wantDay = /^\\d{4}-\\d{2}-\\d{2}$/.test(day) ? day : '';

  return wantSession !== '' || wantDay !== '';
}

// replaceState, never pushState: the address bar should always hold a
// link worth sending somebody, but a back button stacked with every heat
// they opened on the way is a back button that no longer leaves the page.
// Replacing a path rather than a fragment is still no reload - the page
// carries on exactly as it was, with a better address on it.
function writeLink(url) {
  if (url === location.pathname + location.hash) return;

  try {
    history.replaceState(null, '', url);
  } catch (e) { /* a browser that will not rewrite its own address bar still draws the page */ }
}

// Walked rather than queried, because an id is the club's own text and a
// selector built out of it would need escaping this does not otherwise
// need.
function elementFor(kind, value) {
  const found = kind === 's' ? feed.querySelectorAll('details[data-id]') : feed.querySelectorAll('.day[data-day]');

  for (const el of found) {
    if (el.getAttribute(kind === 's' ? 'data-id' : 'data-day') === value) return el;
  }

  return null;
}

// The address bar, kept saying what is actually on screen: the session
// somebody has open if they still have one - as its own address, the one
// that arrives in a chat with a card on it - the race day they are
// reading if not, and the plain results page behind a driver's history or
// a search, which are not places a link can point at.
//
// Called after every draw, which is what keeps the thirty-second refresh
// from quietly replacing an open session's link with its day's.
function syncLink(day) {
  dayOnScreen = day;

  if (marked !== '' && elementFor('s', marked) !== null) {
    writeLink(linkToSession(marked));
    return;
  }

  marked = '';
  writeLink(day === '' ? HOME : linkToDay(day));
}

function shareFor(link, what, when, label) {
  return '<button type="button" class="share" data-share="' + esc(link) + '"' +
    ' data-what="' + esc(what) + '" data-when="' + esc(when) + '"' +
    ' aria-label="' + esc(label) + '">Share</button>';
}

// Neither a share sheet nor a clipboard to put the link on - or a
// clipboard that refused, which is what a relay reached over plain http
// gets - so the link goes on the page instead, in a box that opens
// already selected.
function showLink(url) {
  copy.innerHTML = '<label for="copylink">Copy this link</label>' +
    '<input id="copylink" type="text" readonly value="' + esc(url) + '">' +
    '<button type="button" class="page" id="copyshut">Done</button>';
  copy.style.display = '';

  const box = document.getElementById('copylink');

  box.focus();
  box.select();
}

// One session or one race day, handed to whatever this phone shares with.
//
// The native sheet first, because that is the button somebody expects to
// see on iOS and Android and it reaches the app they actually want. A
// browser without one gets the link on the clipboard and a word to say
// so, and a browser that will not do that either gets it on the page.
async function share(link, what, when) {
  if (link === '') return;

  const url = location.origin + link;
  const club = NAME === '' ? 'the club' : NAME;
  const said = daySay(when);

  // What it was, whose it is and when - and no positions: the result is
  // what the link is for, and a chat full of finishing orders spoils it
  // for whoever has not looked yet.
  const text = (what === '' ? 'Every result from ' + club : what + ' at ' + club) +
    (said === '' ? '' : ', ' + said);

  if (typeof navigator.share === 'function') {
    try {
      await navigator.share({ title: (NAME === '' ? 'Race' : NAME) + ' results', text, url });
      return;
    } catch (e) {
      // Closing the sheet is not a failure. Telling somebody the share
      // did not work because they changed their mind is worse than
      // saying nothing at all.
      if (e && e.name === 'AbortError') return;
    }
  }

  if (navigator.clipboard && typeof navigator.clipboard.writeText === 'function') {
    try {
      await navigator.clipboard.writeText(url);
      toast('Link copied.');
      return;
    } catch (e) { /* refused - no https, or no permission - so show it instead */ }
  }

  showLink(url);
}

// A session out of the year on screen, or null: days and drivers both
// carry indexes into one list, and an index that is not in it belongs to
// a document this page should draw nothing for rather than guess at.
function lineAt(i) {
  const list = Array.isArray(idx.sessions) ? idx.sessions : [];
  const line = list[i];

  return line !== null && typeof line === 'object' ? line : null;
}

function driverName(number) {
  const list = Array.isArray(idx.drivers) ? idx.drivers : [];
  const driver = list[number];

  return driver !== null && typeof driver === 'object' ? String(driver.n ?? '') : '';
}

// The days the year and season leave to look at, newest first - and
// newest first inside each day too, because the heat everybody is after
// is the one that finished last. The index keeps both the other way
// round, oldest first, so that an unchanged year builds the same bytes
// twice; turning it over is this page's job.
function visibleDays() {
  const days = Array.isArray(idx.days) ? idx.days : [];
  const season = seasonPick.value;
  const out = [];

  for (const entry of days) {
    const inside = entry !== null && typeof entry === 'object' && Array.isArray(entry.sessions) ? entry.sessions : [];
    const lines = [];

    for (let i = inside.length - 1; i >= 0; i--) {
      const line = lineAt(inside[i]);

      if (line !== null && (season === '' || String(line.season ?? '') === season)) lines.push(line);
    }

    // The night's pace (12 Nov 2026, setup plan step 8), when the laptop
    // sent one - only for the whole night, not a season's slice of it.
    const pace = season === '' && typeof entry.pace === 'string' ? entry.pace : '';

    if (lines.length > 0) out.push({ day: String(entry.day ?? ''), lines, pace });
  }

  return out;
}

// The days cut into screens, always the same way for the same year, so
// that Newer lands back on the screen Older came from rather than
// drifting a day every time somebody changes their mind.
function pagesOf(days) {
  const out = [];
  let screen = [];
  let count = 0;

  for (const entry of days) {
    if (screen.length > 0 && (screen.length >= DAYS || count + entry.lines.length > CHUNK)) {
      out.push(screen);
      screen = [];
      count = 0;
    }

    screen.push(entry);
    count += entry.lines.length;
  }

  if (screen.length > 0) out.push(screen);

  return out;
}

// A driver's history and a search both come out as a run of sessions
// rather than a day at a time, and both read better under the same day
// headings as everything else. Fed a list that is already newest first.
function groupByDay(lines) {
  const out = [];

  for (const line of lines) {
    const last = out.length > 0 ? out[out.length - 1] : null;

    if (last !== null && last.day === line.day) last.lines.push(line);
    else out.push({ day: String(line.day ?? ''), lines: [line] });
  }

  return out;
}

// The results themselves, in fifties, and never a whole year of them.
// What has already been read this visit is not read again - paging back
// to the night before should cost nothing - except on the live view,
// where a corrected result republished under the same id has to be able
// to replace the one on screen.
//
// A read that fails fails the whole draw rather than quietly drawing the
// half that arrived: a race day missing three heats looks exactly like a
// club that did not run them.
async function bodies(ids, fresh) {
  // Emptied before the reading starts rather than during it: a long visit
  // walking a decade would otherwise hold every result it ever drew, and
  // a cache cleared between two chunks of one day would lose half of it.
  if (bodyOf.size + ids.length > 400) bodyOf.clear();

  const want = fresh ? ids.slice() : ids.filter((id) => !bodyOf.has(id));

  // The relay also caps one answer at a megabyte, and says how many it
  // left out when a chunk's results are bigger than that. It always stops
  // at one place in the list and always sends at least one, so the rest
  // is everything after the last result it did send - asked for again
  // until none is left out.
  for (let i = 0; i < want.length;) {
    const ids = want.slice(i, i + CHUNK);
    const answer = await grab('/collection/results?ids=' + ids.map(encodeURIComponent).join(',')).catch(() => null);

    if (answer === null || answer.missing || !Array.isArray(answer.body.items)) return null;

    let last = -1;

    for (const item of answer.body.items) {
      bodyOf.set(item.id, item.body ?? {});
      last = Math.max(last, ids.indexOf(String(item.id)));
    }

    if (Number(answer.body.omitted) > 0) {
      if (last < 0) return null;
      i += last + 1;
    } else {
      i += ids.length;
    }
  }

  const got = new Map();

  for (const id of ids) {
    if (bodyOf.has(id)) got.set(id, bodyOf.get(id));
  }

  return got;
}

// Nothing is written that is already on screen. The live view redraws
// every thirty seconds, and innerHTML with the same string in it would
// still snap shut whatever session somebody had opened to read.
function paint(mine, html, controls) {
  if (mine !== turn) return true;

  if (html !== lastHtml) {
    feed.innerHTML = html;
    lastHtml = html;
  }

  pager.innerHTML = controls;
  pager.style.display = controls === '' ? 'none' : '';
  touched();

  return true;
}

// A draw that could not be made, said without taking anything away.
//
// Whatever is on screen stays and the reason goes over it in a toast: the
// race day somebody is already reading is better company than an error
// where it used to be, and leaving the paging alone is what lets the same
// tap try again - see the pager, which puts the page back where it was
// whenever this returns false. Only a page with nothing on it yet gets
// the note in place of the results.
//
// The thirty-second refresh says nothing at all. A phone carried behind
// the clubhouse for a moment should come back to its race day, and the
// stamp in the footer no longer moving is the honest way to say the relay
// has gone quiet.
function fail(mine, text) {
  if (mine !== turn || (quiet && mine > quietFrom)) return false;

  if (lastHtml === '') {
    feed.innerHTML = '<p class="note bad">' + esc(text) + '</p>';
    pager.innerHTML = '';
    pager.style.display = 'none';
  } else {
    toast(text);
  }

  return false;
}

function drawGroups(groups, got, mine) {
  return groups.map((entry) =>
    dayHeading(entry.day) + paceLine(entry.pace) +
    entry.lines.map((line) => card(line, got.has(line.id) ? got.get(line.id) : null, mine)).join('')).join('');
}

// How the night ran, under its heading (12 Nov 2026, setup plan step 8):
// "Night pace: Green to green 6:10 · 31% on track". The numbers only - the
// laptop never sends the causes to a public page.
function paceLine(pace) {
  return typeof pace === 'string' && pace !== '' ? '<p class="pace">Night pace: ' + esc(pace) + '</p>' : '';
}

// The day's own heading, and the link to the whole of it. data-day is
// what a shared link is matched against, and what the flat list below
// carries too, so both pages answer the same addresses.
function dayHeading(iso) {
  const label = dayLabel(iso);

  return '<div class="day" data-day="' + esc(iso) + '"><span>' + esc(label) + '</span>' +
    (iso === '' ? '' : shareFor(linkToDay(iso), '', iso, 'Share ' + label)) + '</div>';
}

function pagerFor(before, count, total) {
  const first = before + 1;
  const last = before + count;
  const label = (count === 1 ? 'Race day ' + first : 'Race days ' + first + '-' + last) + ' of ' + total;

  return '<button type="button" class="page" id="newer"' + (before === 0 ? ' disabled' : '') + '>&larr; Newer</button>' +
    '<span class="when">' + esc(label) + '</span>' +
    '<button type="button" class="page" id="older"' + (last >= total ? ' disabled' : '') + '>Older &rarr;</button>';
}

function moreFor(left) {
  return '<button type="button" class="page wide" id="more">Show ' + Math.min(left, STEP) + ' more</button>';
}

// CLUB HEALTH (4 Nov 2026, from the relay roadmap Asher asked to have
// built): the year so far in a few numbers a club runs on - race days, how
// many drivers came and how many a night, first-timers and how many of them
// came back - and a bar for each night. Counted from the results index the
// page already has, by driver as the index lists them; no names shown.
//
// WHY (2026-11-05, Bug hunt 11: oldest night first): the laptop's index
// lists days newest first (RelayResultsIndex), but everything below reads
// index 0 as the oldest night - first-timers were each driver's newest
// night and the bars ran backwards under "oldest first". Put in date
// order here, whichever way round they arrive.
function clubHealth() {
  const days = (Array.isArray(idx.days) ? idx.days : []).slice()
    .sort((a, b) => {
      const x = String(a && a.day ? a.day : '');
      const y = String(b && b.day ? b.day : '');
      return x < y ? -1 : x > y ? 1 : 0;
    });
  const raced = Array.isArray(idx.raced) ? idx.raced : [];
  if (days.length < 2) return '';
  const dayOf = new Map();
  days.forEach((entry, d) => {
    const inside = entry && Array.isArray(entry.sessions) ? entry.sessions : [];
    for (const i of inside) dayOf.set(i, d);
  });
  const perDay = days.map(() => new Set());
  const first = [];
  const last = [];
  raced.forEach((list, who) => {
    const ds = (Array.isArray(list) ? list : []).map((i) => dayOf.get(i)).filter((d) => typeof d === 'number');
    if (ds.length === 0) return;
    for (const d of ds) perDay[d].add(who);
    first.push(Math.min.apply(null, ds));
    last.push(Math.max.apply(null, ds));
  });
  const drivers = first.length;
  if (drivers === 0) return '';
  const counts = perDay.map((set) => set.size);
  const avg = counts.reduce((a, n) => a + n, 0) / counts.length;
  const lastDay = days.length - 1;
  const newcomers = first.filter((d) => d < lastDay).length;
  const back = first.filter((d, i) => d < lastDay && last[i] > d).length;
  const most = Math.max.apply(null, counts);
  const bars = counts.map((n, d) => '<span class="ch-bar" style="height:' + Math.max(4, Math.round(n / Math.max(1, most) * 48)) + 'px" title="' + esc(String(days[d].day || '')) + ': ' + n + '"></span>').join('');
  return '<div class="card clubhealth"><h3>The club in ' + esc(year) + '</h3>' +
    '<dl class="lxs">' +
    '<div><dt>Race days</dt><dd>' + days.length + '</dd></div>' +
    '<div><dt>Drivers</dt><dd>' + drivers + '</dd></div>' +
    '<div><dt>A night, on average</dt><dd>' + avg.toFixed(1) + '</dd></div>' +
    (newcomers > 0 ? '<div><dt>First-timers who came back</dt><dd>' + back + ' of ' + newcomers + '</dd></div>' : '') +
    '</dl><div class="ch-bars" aria-label="Drivers each race day, oldest first" role="img">' + bars + '</div>' +
    '<p class="when">Drivers each race day, oldest first.</p></div>';
}

// A race day at a time, newest first. One read of the index says which
// sessions were run that day; one read of the results draws them.
async function drawDays() {
  const mine = ++turn;
  const days = visibleDays();
  const screens = pagesOf(days);

  if (screens.length === 0) {
    const empty = paint(mine, '<p class="note">' + esc(seasonPick.value === ''
      ? 'Nothing has been published for ' + year + ' yet. Results appear here as each session is saved.'
      : 'Nothing was run in ' + seasonPick.value + ' that year.') + '</p>', '');

    if (empty && mine === turn) syncLink('');

    return empty;
  }

  pageAt = Math.max(0, Math.min(pageAt, screens.length - 1));

  const screen = screens[pageAt];
  const ids = [];
  let before = 0;

  for (let i = 0; i < pageAt; i++) before += screens[i].length;

  for (const entry of screen) {
    for (const line of entry.lines) ids.push(line.id);
  }

  const got = await bodies(ids, live());

  if (got === null) {
    return fail(mine, 'Couldn’t load that race day. Try again in a moment.');
  }

  const drawn = paint(mine, (pageAt === 0 && seasonPick.value === '' ? clubHealth() : '') + drawGroups(screen, got, ''), pagerFor(before, screen.length, days.length));

  // The newest day on the screen names it, so the address bar holds a
  // link to what is being read. Only the draw that actually reached the
  // screen gets to say that.
  if (drawn && mine === turn) syncLink(screen[0].day);

  return drawn;
}

// RIVALS (4 Nov 2026, from the relay roadmap Asher asked to have built):
// the drivers this one has raced most in the races on the screen, and who
// finished ahead how often - the head-to-head a driver checks after a
// night. Only drivers met at least twice, the five met most; a race whose
// result does not have them (by the name on it) counts for nobody.
//
// WHY (2026-11-05, Bug hunt 11: rivals by the index's name): the driver's
// own row was found by exact name, but each heat shortens names among its
// own drivers only, so the index's "Alex Ken" is "Alex K" in a heat Alex
// Kemp did not race - that race was skipped. Found with myRow() now, as
// the cards below are, and each rival tallied under the index's name for
// them (the one the alike() rule picks out, when only one does), so a
// rival shortened two ways in two heats is still one rival.
function rivalKey(name) {
  const list = idx && Array.isArray(idx.drivers)
    ? idx.drivers.map((d) => (d !== null && typeof d === 'object' ? String(d.n ?? '') : '')).filter((n) => n !== '')
    : [];
  const exact = list.filter((n) => n.toLowerCase() === name.toLowerCase());
  if (exact.length === 1) return exact[0];
  const close = list.filter((n) => alike(n, name));
  return close.length === 1 ? close[0] : name;
}

function rivalsOf(lines, got, who) {
  const met = new Map();
  for (const line of lines) {
    const body = got.get(line.id);
    const rows = body && Array.isArray(body.results) ? body.results.filter((r) => r !== null && typeof r === 'object') : [];
    const me = myRow(rows, who);
    if (!me || !(Number(me.pos) > 0)) continue;
    for (const r of rows) {
      if (!r || r === me || !(Number(r.pos) > 0) || typeof r.name !== 'string' || r.name === '' || r.name === 'Unnamed driver') continue;
      const key = rivalKey(r.name);
      const tally = met.get(key) || { name: key, ahead: 0, behind: 0 };
      if (Number(me.pos) < Number(r.pos)) tally.ahead++; else tally.behind++;
      met.set(key, tally);
    }
  }
  const top = [...met.values()].filter((t) => t.ahead + t.behind >= 2)
    .sort((a, b) => (b.ahead + b.behind) - (a.ahead + a.behind) || a.name.localeCompare(b.name)).slice(0, 5);
  if (top.length === 0) return '';
  return '<div class="card rivals"><h3>Head to head</h3><p class="when">In the races below: who finished ahead.</p><ul>' +
    top.map((t) => '<li>' + nm(t.name) + ' <b>' + esc(who) + ' ' + t.ahead + ' - ' + t.behind + '</b></li>').join('') + '</ul></div>';
}

// One driver's year, newest first, each session showing where they
// finished in it. Which sessions they were in is in the index already -
// the results are fetched only to find their row, a screenful at a time.
async function drawDriver(number) {
  const mine = ++turn;
  const raced = Array.isArray(idx.raced) ? idx.raced : [];
  const was = Array.isArray(raced[number]) ? raced[number] : [];
  const season = seasonPick.value;
  const who = driverName(number);
  const lines = [];

  for (let i = was.length - 1; i >= 0; i--) {
    const line = lineAt(was[i]);

    if (line !== null && (season === '' || String(line.season ?? '') === season)) lines.push(line);
  }

  if (lines.length === 0) {
    const empty = paint(mine, '<p class="note">' + esc(who + ' did not race in ' + (season || year) + '.') + '</p>', '');

    if (empty && mine === turn) syncLink('');

    return empty;
  }

  const take = lines.slice(0, shown);
  const got = await bodies(take.map((line) => line.id), false);

  if (got === null) {
    return fail(mine, 'Couldn’t load those results. Try again in a moment.');
  }

  const lead = '<p class="when">' + esc(who) + ' raced ' + lines.length + (lines.length === 1 ? ' time' : ' times') +
    ' in ' + esc(season || year) + '.</p>';

  const drawn = paint(mine, lead + rivalsOf(take, got, who) + drawGroups(groupByDay(take), got, who),
    lines.length > take.length ? moreFor(lines.length - take.length) : '');

  // No day names a driver's history, so the address bar holds nothing
  // until a session on it is opened.
  if (drawn && mine === turn) syncLink('');

  return drawn;
}

// A date or an event, in one box. Dates are matched against every way the
// day could be written (see dayForms); everything else is a plain
// case-insensitive substring of what the session was called, where it was
// run and which championship it counted for. Nothing here opens a result:
// the index knows all of it, which is why searching five years of racing
// costs one read of one small document.
function matches(want) {
  const q = want.toLowerCase().replace(/\\s+/g, ' ').trim();
  const season = seasonPick.value;
  const list = Array.isArray(idx.sessions) ? idx.sessions : [];
  const out = [];

  for (let i = list.length - 1; i >= 0; i--) {
    const line = lineAt(i);

    if (line === null || (season !== '' && String(line.season ?? '') !== season)) continue;

    const event = [line.label, line.track, line.season].map((v) => String(v ?? '')).join('|').toLowerCase();

    if (event.includes(q) || dayForms(line.day).includes(q)) out.push(line);
  }

  return out;
}

async function drawSearch(q) {
  const mine = ++turn;
  const lines = matches(q);

  if (lines.length === 0) {
    const empty = paint(mine, '<p class="note">Nothing matches.</p>', '');

    if (empty && mine === turn) syncLink('');

    return empty;
  }

  const take = lines.slice(0, shown);
  const got = await bodies(take.map((line) => line.id), false);

  if (got === null) {
    return fail(mine, 'Couldn’t load those results. Try again in a moment.');
  }

  const lead = '<p class="when">' + lines.length + (lines.length === 1 ? ' session' : ' sessions') +
    ' in ' + esc(year) + ' match &ldquo;' + esc(q) + '&rdquo;.</p>';

  const drawn = paint(mine, lead + drawGroups(groupByDay(take), got, ''),
    lines.length > take.length ? moreFor(lines.length - take.length) : '');

  if (drawn && mine === turn) syncLink('');

  return drawn;
}

// A session by the id a link names, out of any year's index.
function lineIn(doc, id) {
  const list = Array.isArray(doc.sessions) ? doc.sessions : [];

  for (const line of list) {
    if (line !== null && typeof line === 'object' && String(line.id ?? '') === id) return line;
  }

  return null;
}

// Which screen of this year's paging holds a day, or -1.
function pageOf(days, iso) {
  const screens = pagesOf(days);

  for (let i = 0; i < screens.length; i++) {
    for (const entry of screens[i]) {
      if (entry.day === iso) return i;
    }
  }

  return -1;
}

// Points the page at whatever a shared link asked for, before the draw
// that will show it, and answers with what the draw should then scroll
// to. Nothing pending means nothing changes.
//
// Anything the year turns out not to hold is said plainly and left
// behind: a link to a session the club has since deleted should land on
// the latest racing, not on an empty day that looks like a broken page.
function aim() {
  if (wantSession === '' && wantDay === '') return '';

  const session = wantSession;
  const day = wantDay;

  wantSession = '';
  wantDay = '';

  // A link names one session or one day, so whatever was narrowing the
  // page is cleared first: a season or a search left over from an
  // earlier look would hide the very thing the link was sent for.
  seasonPick.value = '';
  driverPick.value = '';
  find.value = '';
  pageAt = 0;
  shown = STEP;

  let iso = day;

  if (session !== '') {
    const line = lineIn(idx, session);

    if (line === null) {
      toast('That session is not published any more. Here is the latest racing instead.');
      return '';
    }

    iso = String(line.day ?? '');

    // The link named it, so it is what the address bar goes on naming
    // once the day it belongs to has been drawn around it.
    opened.add(session);
    marked = session;
  }

  const at = pageOf(visibleDays(), iso);

  if (at < 0) {
    toast('That race day is not published any more. Here is the latest racing instead.');
    return '';
  }

  pageAt = at;

  return session !== '' ? tag('s', session) : tag('d', iso);
}

// Takes the reader to it once it has been drawn.
function land(target) {
  if (target === '') return;

  const kind = target.slice(0, 1);
  const el = elementFor(kind, decodeURIComponent(target.slice(2)));

  if (el === null) return;

  if (kind === 's' && !el.open) el.open = true;

  el.scrollIntoView({ block: 'start' });
}

// The flat list has every result on screen already, so a link only has to
// be found and opened - there is no year to pick and no day to page to.
function landFlat() {
  if (wantSession === '' && wantDay === '') return;

  const kind = wantSession !== '' ? 's' : 'd';
  const value = wantSession !== '' ? wantSession : wantDay;

  wantSession = '';
  wantDay = '';

  const el = elementFor(kind, value);

  if (el === null) {
    toast('That result is not published any more. Here is everything the club has instead.');
    return;
  }

  if (kind === 's') {
    marked = value;
    el.open = true;
  }

  el.scrollIntoView({ block: 'start' });
}

// Searching beats a driver beats the day paging, because that is the
// order somebody narrows things down in. The season picker is not a view
// of its own - it filters whichever of the three is on screen.
//
// Answers whether it managed to draw, which is what lets a tap that could
// not be answered put the page back the way it was.
function draw() {
  if (flat || idx === null) return Promise.resolve(true);

  const q = find.value.trim();

  if (q !== '') return drawSearch(q);
  if (driverPick.value !== '') return drawDriver(Number(driverPick.value));

  return drawDays();
}

// The newest race day of the newest year with nothing filtered: the one
// view here that can go out of date while somebody is looking at it,
// because the club is racing as they look. Everything older is finished
// history, and a phone reading last winter should be fetching nothing at
// all until its reader asks for something.
function live() {
  return !flat && idx !== null && years.length > 0 && year === years[0] && pageAt === 0 &&
    seasonPick.value === '' && driverPick.value === '' && find.value.trim() === '';
}

// What this page knows how to draw. A club's app can be newer than the
// page it is publishing for, and drawing half of a shape this does not
// know would be worse than saying so plainly: the flat list below is
// every result either way.
function usable(doc) {
  return doc !== null && typeof doc === 'object' && !(Number(doc.shape) > 1) &&
    Array.isArray(doc.sessions) && Array.isArray(doc.days);
}

// Built from the year on screen, and left pointing at the same choices
// wherever the new year has them: flipping from 2026 to 2025 to see the
// same driver's season should land on that driver, not on whoever else
// happens to be that far down the list.
function fillPickers(wasDriver) {
  const season = seasonPick.value;
  const seasons = [];
  const drivers = Array.isArray(idx.drivers) ? idx.drivers : [];

  for (const line of Array.isArray(idx.sessions) ? idx.sessions : []) {
    const name = line !== null && typeof line === 'object' ? String(line.season ?? '') : '';

    if (name !== '' && !seasons.includes(name)) seasons.push(name);
  }

  // Always shown, even for a club with one year of racing: it is the only
  // place the page says which year these results are from, since the day
  // headings do not carry it.
  yearPick.innerHTML = years.map((y) => '<option value="' + esc(y) + '">' + esc(y) + '</option>').join('');
  yearPick.value = year;

  seasonPick.innerHTML = '<option value="">Every session</option>' +
    seasons.map((s) => '<option value="' + esc(s) + '">' + esc(s) + '</option>').join('');
  seasonPick.value = seasons.includes(season) ? season : '';
  // A club that runs no championship at all has nothing to pick between.
  seasonPick.style.display = seasons.length > 0 ? '' : 'none';

  driverPick.innerHTML = '<option value="">Every driver</option>' +
    drivers.map((d, i) => '<option value="' + i + '">' +
      esc(d !== null && typeof d === 'object' ? d.n ?? '' : '') + '</option>').join('');
  driverPick.value = '';
  driverPick.style.display = drivers.length > 0 ? '' : 'none';

  // The same driver across a change of year, by name - and by the same
  // rule as myRow, since the year being left may shorten names further
  // than the year being opened, or not shorten them at all. One clear
  // match only: landing on whoever else is that far down the list would
  // be worse than landing back on the whole club.
  if (wasDriver !== '') {
    const close = [];
    let exact = -1;

    for (let i = 0; i < drivers.length; i++) {
      if (driverName(i) === wasDriver) exact = i;
      else if (alike(driverName(i), wasDriver)) close.push(i);
    }

    if (exact >= 0) driverPick.value = String(exact);
    else if (close.length === 1) driverPick.value = String(close[0]);
  }

  // Said once, and only when the club has chosen it: somebody looking up
  // their own racing and finding it under "Alex K" deserves to know that
  // is the club's doing and not a page that lost half their name.
  shortnames.textContent = idx.abbreviated === true
    ? "Driver names are shortened on this club's public pages, so some show only an initial."
    : '';
  shortnames.style.display = idx.abbreviated === true ? '' : 'none';
  tools.style.display = '';
}

// Everything that reads an index comes through here, so there is one
// place that decides whether the shape can be drawn, one place that
// rebuilds the pickers, and one place that remembers which driver the
// reader was following across a change of year.
function install(y, doc) {
  const was = idx === null || driverPick.value === '' ? '' : driverName(Number(driverPick.value));
  const text = JSON.stringify(doc);
  const same = y === year && text === lastIndex;

  year = y;
  idx = doc;
  lastIndex = text;
  byYear.set(y, doc);

  // Rebuilt only when the year really changed under them. A select
  // rewritten every thirty seconds is one that closes itself in the hand
  // of whoever was scrolling it.
  if (!same) fillPickers(was);
}

// One year's index, from this visit's memory or from the relay, in
// grab()'s own shape. Reading a year is not the same as opening it: the
// search a shared link starts reads years it may never draw, and holding
// what it read is what stops it being read twice.
//
// The thirty-second refresh deliberately does NOT come through here - it
// has to see a year that has changed, which is the one thing a cache
// cannot show it.
async function yearDoc(wanted) {
  const held = byYear.get(wanted);

  if (held !== undefined) return { body: held };

  const answer = await grab('/collection/resultsindex/' + encodeURIComponent(wanted)).catch(() => null);

  if (answer === null) return null;
  // The status goes with it (23 Oct 2026, bug hunt 10): only a 404 is a
  // year the relay no longer has - see openYear.
  if (answer.missing) return { missing: true, status: answer.status };

  const doc = answer.body.body;

  if (usable(doc)) byYear.set(wanted, doc);

  return { body: doc };
}

// Which year holds what a link asked for.
//
// A day says so itself - the first four characters are its year. A bare
// session id says nothing, so the years are tried newest first, which is
// where a link somebody has just been sent almost always points, and only
// as far as LOOK before the page gives up and opens the newest racing.
async function yearFor() {
  if (wantDay !== '' && years.includes(wantDay.slice(0, 4))) return wantDay.slice(0, 4);

  if (wantSession !== '') {
    for (const candidate of years.slice(0, LOOK)) {
      const got = await yearDoc(candidate);

      if (got !== null && got.missing !== true && usable(got.body) && lineIn(got.body, wantSession) !== null) {
        return candidate;
      }
    }
  }

  return years[0];
}

// Reads one year's index and puts it on screen. A year the listing named
// and the relay no longer has is dropped and the next one tried, which is
// what deleting a season looks like from in here.
async function openYear(wanted) {
  asked = wanted;

  const got = await yearDoc(wanted);

  // Somebody has picked another year in the meantime; this one answers a
  // question nobody is asking any more.
  if (asked !== wanted) return;

  if (got === null) {
    // The year on screen has not changed, so neither does the picker.
    yearPick.value = year;
    fail(++turn, OFFLINE);
    return;
  }

  // WHY (23 Oct 2026, bug hunt 10): every non-OK answer used to read as a
  // deleted season, so a 429 (one venue address, every phone) or a 503
  // (a store read error) dropped the year - and with one season left,
  // dropped to the flat listing for the rest of the visit. Anything but a
  // 404 is now handled like no answer at all: the year is kept, and the
  // next poll tries again.
  if (got.missing === true && got.status !== 404) {
    yearPick.value = year;
    fail(++turn, OFFLINE);
    return;
  }

  if (got.missing === true) {
    years = years.filter((other) => other !== wanted);

    if (years.length === 0) {
      flat = true;
      await loadFlat();
      return;
    }

    await openYear(years[0]);
    return;
  }

  if (!usable(got.body)) {
    behind = Number(got.body !== null && typeof got.body === 'object' ? got.body.shape : 0) > 1;
    flat = true;
    await loadFlat();
    return;
  }

  install(wanted, got.body);
  pageAt = 0;
  shown = STEP;

  // The year is in hand, so a link asking for a day or a session inside
  // it can now say which screen to draw - and, once drawn, where to go.
  const target = aim();

  await draw();
  land(target);
}

// A shared link, from the fragment to the screen it names.
async function jump() {
  await openYear(await yearFor());
}

// What is in the archive at all: one document per year, and only their
// ids and sizes - the years themselves are never all read at once.
async function boot() {
  const meta = await grab('/collection/resultsindex?meta=1').catch(() => null);

  if (meta === null) {
    fail(++turn, OFFLINE);
    return;
  }

  // WHY (23 Oct 2026, bug hunt 10): a busy or failed listing (429, 5xx) is
  // not "no index at all" - it set flat for good. idx stays null, so the
  // next poll boots again; only a 404 or an empty listing goes flat.
  if (meta.missing && meta.status !== 404) {
    fail(++turn, OFFLINE);
    return;
  }

  const items = meta.missing || !Array.isArray(meta.body.items) ? [] : meta.body.items;

  // No index at all is not an error and not a lesser page: it is a club
  // whose app has not been updated yet, and the flat listing is still
  // every result they have published. A club that updates mid-visit is
  // one reload away from the archive.
  if (items.length === 0) {
    flat = true;
    await loadFlat();
    return;
  }

  // Newest year first, by its own name rather than by when it was last
  // published: republishing 2024 to correct a result in it does not make
  // 2024 the current season.
  years = items.map((item) => String(item.id)).sort().reverse();

  await jump();
}

// The thirty-second refresh, for the live view only. It re-reads the
// listing as well as the year because the first race night of January
// publishes a year this page has never seen, and a phone left open over
// New Year should not go on showing an empty December.
//
// Nothing is said when any of it fails - see fail(). A refresh that wiped
// a race day off the screen because a phone walked behind the clubhouse
// would be worse than one that quietly leaves the stamp where it is.
async function refresh() {
  quiet = true;
  quietFrom = turn;

  try {
    const meta = await grab('/collection/resultsindex?meta=1').catch(() => null);

    if (meta === null || meta.missing || !Array.isArray(meta.body.items) || meta.body.items.length === 0) return;

    const fresh = meta.body.items.map((item) => String(item.id)).sort().reverse();

    years = fresh;

    if (fresh[0] !== year) {
      byYear.delete(fresh[0]);
      await openYear(fresh[0]);
      return;
    }

    // WHY (20 Oct 2026): the year is kept from before the fetch. A reader
    // who picked another year while it was on its way used to have this
    // year's index filed under the one they picked, so that year showed
    // the wrong racing until the page was reloaded. An answer for a year
    // no longer on screen is now dropped.
    const was = year;
    const answer = await grab('/collection/resultsindex/' + encodeURIComponent(was)).catch(() => null);

    if (year !== was) return;
    if (answer === null || answer.missing || !usable(answer.body.body)) return;

    install(was, answer.body.body);
    await draw();
  } finally {
    quiet = false;
  }
}

// The page as it was before any of this, and what a club with no index
// still gets: every result the relay will hand over in one listing,
// newest first, under the day it was run. None of the archive's controls
// are shown, because there is no index to drive any of them with and a
// control that does nothing is worse than no control at all.
async function loadFlat() {
  const mine = ++turn;
  const answer = await grab('/collection/results').catch(() => null);

  tools.style.display = 'none';
  shortnames.style.display = 'none';

  if (answer === null) {
    fail(mine, OFFLINE);
    return;
  }

  const items = answer.missing || !Array.isArray(answer.body.items) ? [] : answer.body.items;
  const note = behind
    ? '<p class="note bad">This page is older than the app this club publishes with, so its year, season ' +
      'and driver controls are switched off. Every result the club has published is below.</p>'
    : '';

  if (items.length === 0) {
    paint(mine, note + '<p class="note">Nothing has been published yet. Results appear here as each session is saved.</p>', '');
    return;
  }

  // Newest first, and grouped by the day they were run rather than run
  // together: a page covering two race days as one list is a page nobody
  // can find anything in.
  const sorted = items.slice().sort((a, b) => {
    const x = when(a.body || {}, a.publishedAt);
    const y = when(b.body || {}, b.publishedAt);
    return (y ? y.getTime() : 0) - (x ? x.getTime() : 0);
  });

  let html = note;
  let heading = null;

  for (const item of sorted) {
    const body = item.body || {};
    // WHY (2026-11-05, Bug hunt 11: View laps in the flat listing): the
    // toggle writes a driver's lap panel from bodyOf, which only bodies()
    // filled - here View laps opened empty until the next redraw.
    bodyOf.set(item.id, body);
    const d = when(body, item.publishedAt);
    const iso = d ? (nightIsoOf(body, item.publishedAt) || isoOf(d)) : '';
    const label = d ? dayLabel(iso) : 'Undated';

    if (label !== heading) {
      heading = label;
      html += dayHeading(iso);
    }

    // The same card the archive draws, given by hand what the index would
    // have said about this session - the day included, so that a link
    // shared from here names the same day the archive would name.
    html += card({
      id: item.id,
      day: iso,
      at: d ? d.toLocaleTimeString([], { hour12: HC_H12, hour: HC_HOUR, minute: '2-digit' }) : '',
      type: body.type,
      label: body.label,
      track: body.track,
      season: '',
      drivers: Array.isArray(body.results) ? body.results.length : 0,
    }, body, '');
  }

  const drawn = paint(mine, html, '');

  // Every day is on screen at once here, so a shared link is a matter of
  // finding it rather than of paging to it.
  if (drawn && mine === turn) landFlat();

  return drawn;
}

async function load() {
  if (flat) {
    await loadFlat();
    return;
  }

  // Still nothing read: the first call, or a relay that could not be
  // reached on the last one. Either way this is the page trying again,
  // which is what the note left on screen promised it would do.
  if (idx === null) {
    if (booting) return;

    booting = true;

    try {
      await boot();
    } finally {
      booting = false;
    }

    return;
  }

  if (live()) await refresh();
}

// Remembered across refreshes and across views: a session opened to read
// should not shut itself thirty seconds later, or on the way back from a
// look at somebody's history. Opening one also makes it what the address
// bar names, so the link in it is a link to what is being read.
// RACE VIDEO ON RESULTS (14 Nov 2026, race video plan V2): an opened race
// asks the relay for its moment in the club's stream, once every five
// minutes at most, and shows Watch this race when there is one - never for
// a junior's race, a hidden one, or while the club keeps video to drivers'
// own nights (the relay answers 404 for all of those). A driver's View laps
// adds Watch their best lap.
const raceVideos = new Map();
async function raceVideoOf(sid, name) {
  const key = sid + '|' + (name || '');
  const kept = raceVideos.get(key);
  if (kept && Date.now() - kept.at < 300000) return kept.v;
  let v = null;
  try {
    const answer = await fetch('/api/v1/c/' + encodeURIComponent(CLUB) + '/video/race/' + encodeURIComponent(sid)
      + (name ? '?n=' + encodeURIComponent(name) : ''), { cache: 'no-store' });
    const body = answer.ok ? await answer.json() : null;
    v = body && hcVideoOk(body.video) ? body.video : null;
  } catch (e) { /* no signal: no button this time */ }
  raceVideos.set(key, { at: Date.now(), v: v });
  return v;
}
function raceTitleIn(details) {
  const t = details && details.querySelector ? details.querySelector('.title') : null;
  return t && t.textContent ? t.textContent : 'Race';
}
async function showRaceVideo(sid, details) {
  const v = await raceVideoOf(sid, '');
  const at = details && details.querySelector ? details.querySelector('.rvid') : null;
  if (!v || !at || at.firstChild) return;
  const title = raceTitleIn(details);
  // Open-only (28 Nov 2026, stream setup plan S4.3): a link to YouTube's own site.
  if (hcVideoOpenOnly(v)) {
    at.appendChild(hcVideoLink(v, 'Open in YouTube at this race', 'Open ' + title + ' in YouTube, at this race'));
    at.appendChild(hcVideoOnYouTubeNote());
    return;
  }
  at.appendChild(hcVideoButton('Watch this race', 'Watch this race, ' + title + ', video from YouTube',
    () => hcVideoSheet(v, { title: title, where: 'results' })));
}
async function showBestLapVideo(sid, row, lx) {
  const race = row && typeof row.name === 'string' ? await raceVideoOf(sid, '') : null;
  if (!race) return;
  const panel = lx && lx.querySelector ? lx.querySelector('.lxp') : null;
  if (!panel || panel.querySelector('.hcvbtn')) return;
  const title = raceTitleIn(lx.closest ? lx.closest('details[data-id]') : null);
  // Open-only (S4.3): a link needs its moment before the tap, so their laps are asked for now.
  if (hcVideoOpenOnly(race)) {
    const v = (await raceVideoOf(sid, row.name)) || race;
    if (panel.querySelector('.hcvbtn')) return;
    const best = Array.isArray(v.laps) && typeof v.best === 'number' && typeof v.laps[v.best] === 'number' ? v.laps[v.best] : undefined;
    panel.insertBefore(hcVideoOnYouTubeNote(), panel.firstChild);
    panel.insertBefore(hcVideoLink(v, best === undefined ? 'Open in YouTube at this race' : 'Open in YouTube at their best lap',
      'Open ' + title + ' in YouTube, at ' + (best === undefined ? 'this race' : row.name + '\\u2019s best lap'), best), panel.firstChild);
    return;
  }
  panel.insertBefore(hcVideoButton('Watch their best lap', 'Watch ' + row.name + '\\u2019s best lap in ' + title + ', video from YouTube', async () => {
    const v = await raceVideoOf(sid, row.name);
    if (!v) return;
    const best = Array.isArray(v.laps) && typeof v.best === 'number' ? v.laps[v.best] : undefined;
    hcVideoSheet(v, { title: title + ', ' + row.name, from: typeof best === 'number' ? best : undefined, where: 'results' });
  }), panel.firstChild);
}

feed.addEventListener('toggle', (e) => {
  // A driver's View laps (28 Oct 2026): remembered like a session, and its
  // panel written the first time it opens - rows() leaves it out while shut.
  const lx = e.target && e.target.dataset ? e.target.dataset.lx : null;

  if (lx) {
    if (e.target.open && !lapsOpen.has(lx)) {
      lapsOpen.add(lx);
      const at = lx.lastIndexOf(':');
      const body = bodyOf.get(lx.slice(0, at));
      const row = body && Array.isArray(body.results) ? body.results[Number(lx.slice(at + 1))] : null;
      if (row && !e.target.querySelector('.lxp')) {
        e.target.insertAdjacentHTML('beforeend', lapPanel(row, body && Number(body.lengthS) > 0 ? Number(body.lengthS) : 0));
      }
    } else if (!e.target.open) {
      lapsOpen.delete(lx);
    }
    if (e.target.open) {
      const at = lx.lastIndexOf(':');
      const body = bodyOf.get(lx.slice(0, at));
      void showBestLapVideo(lx.slice(0, at), body && Array.isArray(body.results) ? body.results[Number(lx.slice(at + 1))] : null, e.target);
    }
    return;
  }

  const id = e.target && e.target.dataset ? e.target.dataset.id : null;

  if (!id) return;

  if (e.target.open) {
    // Only a session somebody has just opened becomes the one the address
    // bar names. A redraw puts back whatever was already open, and the
    // browser calls that a toggle too - taking the link off the day
    // somebody is reading every thirty seconds if it counted.
    if (!opened.has(id)) marked = id;

    opened.add(id);
    void showRaceVideo(id, e.target);
  } else {
    opened.delete(id);

    if (marked === id) marked = '';
  }

  syncLink(dayOnScreen);
}, true);

feed.addEventListener('click', (e) => {
  const button = e.target instanceof Element ? e.target.closest('.share') : null;

  if (button === null) return;

  // A share button inside a summary must not open the card underneath it
  // as well - the same reason a driver's name in there does not.
  e.preventDefault();
  e.stopPropagation();

  share(button.dataset.share || '', button.dataset.what || '', button.dataset.when || '');
});

copy.addEventListener('click', (e) => {
  if (e.target instanceof Element && e.target.id === 'copyshut') {
    copy.style.display = 'none';
    copy.innerHTML = '';
  }
});

// A day's link pasted into the address bar of the tab this page is
// already in. The browser moves the fragment and tells nobody, so this is
// the same road a link opened cold takes, without the reading already
// done. A session's link is a path, so pasting one of those is an
// ordinary visit and never arrives here.
window.addEventListener('hashchange', () => {
  if (!readLink()) return;

  if (flat) {
    landFlat();
    return;
  }

  // Nothing read yet: the boot already under way picks the fragment up
  // when it lands.
  //
  // WHY (20 Oct 2026): a pasted link is the reader asking too, so it ends
  // the refresh's silence - see the pager.
  if (idx !== null) {
    quiet = false;
    jump();
  }
});

pager.addEventListener('click', (e) => {
  const button = e.target instanceof Element ? e.target.closest('button') : null;

  if (button === null) return;

  const wasAt = pageAt;
  const wasShown = shown;

  if (button.id === 'more') shown += STEP;
  else if (button.id === 'older') pageAt += 1;
  else if (button.id === 'newer') pageAt -= 1;
  else return;

  // WHY (20 Oct 2026): a tap is the reader asking, so it ends the
  // refresh's silence. A tap that failed while a refresh happened to be
  // running used to say nothing at all. The refresh's own draws are still
  // discarded once this one bumps turn, so they stay quiet either way.
  quiet = false;

  // Back to the controls, not to the top of the window: the new day
  // starts under the picker that chose it, and the club's logo does not
  // have to be scrolled past again to get at Older a second time. Not for
  // more, which is a reader asking for what comes next where they are.
  if (button.id !== 'more') tools.scrollIntoView({ block: 'start' });

  // A day that would not load leaves the page where it was, so that the
  // same tap tries it again rather than stepping over it.
  draw().then((drawn) => {
    if (drawn) return;

    pageAt = wasAt;
    shown = wasShown;
  });
});

// WHY (20 Oct 2026): each of these is the reader asking, so each ends the
// refresh's silence - see the pager above.
yearPick.addEventListener('change', () => {
  quiet = false;
  openYear(yearPick.value);
});

seasonPick.addEventListener('change', () => {
  quiet = false;
  pageAt = 0;
  shown = STEP;
  draw();
});

driverPick.addEventListener('change', () => {
  quiet = false;
  pageAt = 0;
  shown = STEP;
  draw();
});

// Typing is not searching. Every keystroke would otherwise be twenty
// results fetched for a word nobody has finished writing.
find.addEventListener('input', () => {
  clearTimeout(typing);
  shown = STEP;
  typing = setTimeout(() => {
    quiet = false;
    draw();
  }, 250);
});

// What the link somebody followed is asking for, read before the first
// load so that the year it names is the year that gets opened.
readLink();
poll(load, 30000);
`;

export function resultsPage(club: string, clubName: string, context: PageContext = DEFAULT_CONTEXT): string {
  return shell({
    club,
    clubName,
    active: "results",
    heading: "Results",
    sub: "Straight from the club's timing. Every session the club has kept, newest first.",
    // Hidden by inline display rather than the hidden attribute: .tools is
    // display:flex, and an author's rule beats the browser's own [hidden]
    // whatever order they are written in.
    //
    // The club's name rides on the toolbar because the share text has to
    // say whose racing a link leads to, and this page is built with the
    // name already in hand - nothing is fetched to find it out.
    body:
      `<div class="tools" id="tools" data-club-name="${escapeHtml(clubName)}" style="display:none">` +
      '<select id="year" aria-label="Year"></select>' +
      '<select id="season" aria-label="Season" style="display:none"></select>' +
      '<select id="driver" aria-label="Driver" style="display:none"></select>' +
      '<input id="find" type="search" placeholder="Find a date or an event" autocomplete="off">' +
      '</div>' +
      '<div class="copy" id="copy" style="display:none"></div>' +
      '<p class="when" id="shortnames" style="display:none"></p>' +
      '<div id="feed"><p class="note">Loading&hellip;</p></div>' +
      '<div class="pager" id="pager" style="display:none"></div>',
    script: LAPS_JS + RESULTS_JS,
  }, context);
}

// ------------------------------------------------------------------- live

/**
 * The lap voice on the phone (29 Oct 2026, asked for by Asher) - the
 * ElevenLabs clips lapvoice.ts describes, played one after another for
 * each lap on the Live page and on a driver's own night. Shared by both:
 * each builds its call as parts, each part its words and the clips that
 * say them, and hands it here.
 *
 * NEVER HALF A CALL. Every clip a call needs is loaded first, and only then
 * does any of it play; a clip the relay does not have (a 2.40 lap, P31), a
 * load that fails, or one that takes longer than a second, and the phone's
 * own voice says the whole line instead, as it did before this existed.
 * A relay with no clips is the phone's voice every time. There is no
 * "Phone voice" box any more (3 Nov 2026, Asher: "remove the option").
 *
 * A phone only plays sound once the page has been tapped, so unlock() is
 * called from the same taps that let the phone's voice talk. Clips are
 * kept as they came - a few kilobytes each - and decoded as they are
 * played, so a whole night of them costs a phone a few megabytes, not the
 * hundreds that decoded sound would.
 */
/** A twentieth of a second of silence as an mp3 - the same as LISTEN_JS's SILENCE. */
const SILENT_MP3 = 'data:audio/mpeg;base64,//sQxAADwAABpAAAACAAADSAAAAETEFNRTMuMTAwVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVX/+xLEKYPAAAGkAAAAIAAANIAAAARVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVX/+xDEU4PAAAGkAAAAIAAANIAAAARVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVQ==';

const LAPVOICE_JS = `
const lapVoice = (function () {
  // A call whose clips are not all here by then is said by the phone instead.
  const LATE_MS = 1000;
  // The breath between the parts of a call - the commas the phone voice pauses on.
  const BREATH = 0.12;
  // How long a call waits for the phone's sound to wake (see wake()).
  const WAKE_MS = 300;
  // A call older than this when its turn comes is history, and is dropped.
  const STALE_MS = LATE_MS + WAKE_MS + 1000;
  // And a lap older than this - counted from when it reached the relay, its
  // lapAt - is history too: STALE_MS and the second between two reads.
  const LAP_STALE_MS = STALE_MS + 1000;
  // A twentieth of a second of silence, looped while lap times are on - see holdOn().
  const SILENT = ${JSON.stringify(SILENT_MP3)};

  let ctx = null, asked = false, version = '', voice = '';
  let have = null, listed = false, hold = null, held = 0;
  // Whether lap times are on, from unlock() to release(). Only then does a
  // tap or the page coming back start the silence again (6 Nov 2026: a tap
  // after lap times went off started it again, and nothing stopped it).
  let on = false;
  const kept = new Map();
  let playing = 0, sources = [];
  const waiting = [];

  function load() {
    if (asked) return;
    asked = true;
    try {
      fetch('/lap-voice').then((r) => r && r.ok ? r.json() : null).then((m) => {
        if (m && Array.isArray(m.clips) && m.clips.length > 0 && typeof m.v === 'string') {
          have = new Set(m.clips.filter((c) => typeof c === 'string'));
          version = m.v;
          voice = typeof m.voice === 'string' ? m.voice : '';
        }
        listed = true;
        waiting.splice(0).forEach((f) => { try { f(); } catch (e) { /* its own redraw */ } });
      }, () => { asked = false; });
    } catch (e) { asked = false; }
  }

  // From a tap: the sound may start, and the clip list is asked for once.
  function unlock() {
    load();
    try {
      // iPhone: play through the silent switch, as the phone's voice does.
      if (navigator.audioSession) navigator.audioSession.type = 'playback';
    } catch (e) { /* an older phone */ }
    on = true;
    if (!ctx) fresh(); else nudge();
    holdOn();
  }

  // WHY (3 Nov 2026, Asher: the phone's voice said "Lap times on", then
  // no ElevenLabs until lap times went off and on again - Chrome on an
  // iPhone): an iPhone plays a page's Web Audio as if it were a ringtone,
  // so the silent switch mutes it, unless a media element is playing too.
  // The phone's own voice is never muted that way, which is why it always
  // worked. The announcer player found the same (LISTEN_JS); this is its answer: a
  // twentieth of a second of silence, looped on a media element started in
  // a tap, for as long as lap times are on. navigator.audioSession says
  // the same where there is one; Chrome on an iPhone has none.
  function holdOn() {
    held++;
    try {
      if (hold === null) {
        hold = new Audio();
        hold.loop = true;
        hold.src = SILENT;
      }
      const going = hold.play();
      if (going && typeof going.catch === 'function') going.catch(() => { /* the next tap, then */ });
    } catch (e) { hold = null; }
  }

  // Lap times off: the silence stops too - after afterMs, so a last call
  // ("Lap times off") is heard, unless lap times are on again by then.
  function release(afterMs) {
    on = false;
    const mine = held;
    const pause = () => {
      if (held !== mine) return;
      try { if (hold !== null) hold.pause(); } catch (e) { /* stopped already */ }
    };
    if (afterMs > 0) setTimeout(pause, afterMs);
    else { stop(); pause(); }
  }

  // A new context, made inside a tap - the only time a phone allows it.
  function fresh() {
    try {
      const Kind = window.AudioContext || window.webkitAudioContext;
      if (!Kind) return;
      if (ctx && typeof ctx.close === 'function') { try { ctx.close(); } catch (e) { /* gone already */ } }
      ctx = new Kind();
      away = false;
      try { ctx.onstatechange = () => { if (ctx && ctx.state && ctx.state !== 'running') away = true; }; } catch (e) { /* not told, then */ }
    } catch (e) { ctx = null; }
    nudge();
  }

  // WHY (3 Nov 2026, Asher: closed the app, came back, no ElevenLabs; wants
  // it back on its own, with no phone voice): the page put away stops the
  // context and the silence under it. So once the page has been away they
  // are both started again - the moment it is back, and again before the
  // next call plays - and a tap after it was away makes a new context.
  let away = false, waking = null;
  function back() {
    if (ctx === null) return;
    if (away) fresh(); else nudge();
    if (on) holdOn();
  }

  function wake() {
    if (waking) return waking;
    waking = new Promise((done) => {
      let finished = false;
      const end = () => {
        if (finished) return;
        finished = true; waking = null; away = false;
        nudge();
        done();
      };
      if (on) holdOn();
      nudge();
      setTimeout(end, WAKE_MS);
    });
    return waking;
  }

  // Whether sound played now would be heard. A phone stops a page's audio
  // when the screen locks, another app plays, a call comes in or the page
  // is put away - "suspended", or "interrupted" on an iPhone - and clips
  // played then are silent, with nothing to say so.
  function live() { return ctx !== null && (!ctx.state || ctx.state === 'running'); }

  // Asks a stopped context to start again: from a tap it always may, and
  // when the page comes back many phones let it without one.
  function nudge() {
    if (ctx === null || live() || typeof ctx.resume !== 'function') return;
    try {
      const p = ctx.resume();
      if (p && typeof p.catch === 'function') p.catch(() => { /* the next tap, then */ });
    } catch (e) { /* the next tap, then */ }
  }

  function has() { return have !== null; }

  function using() { return have !== null && ctx !== null && typeof ctx.decodeAudioData === 'function'; }

  function fetchClip(name) {
    let got = kept.get(name);
    if (!got) {
      got = fetch('/lap-voice/' + name + '.mp3?v=' + version)
        .then((r) => { if (!r || !r.ok) throw new Error('no clip'); return r.arrayBuffer(); });
      got.catch(() => { if (kept.get(name) === got) kept.delete(name); });
      kept.set(name, got);
    }
    return got;
  }

  function decode(bytes) {
    return new Promise((done, fail) => {
      // A copy: decoding hands the bytes to the audio and empties them.
      const p = ctx.decodeAudioData(bytes.slice(0), done, fail);
      if (p && typeof p.then === 'function') p.then(done, fail);
    });
  }

  // The sound of a clip without the quiet ElevenLabs leaves at each end.
  function trim(buf) {
    let from = 0, to = buf.duration;
    try {
      const data = buf.getChannelData(0);
      const rate = buf.sampleRate;
      let a = 0, b = data.length - 1;
      while (a < data.length && Math.abs(data[a]) < 0.01) a++;
      while (b > a && Math.abs(data[b]) < 0.01) b--;
      if (b > a) { from = Math.max(0, a / rate - 0.01); to = Math.min(buf.duration, b / rate + 0.04); }
    } catch (e) { /* the whole clip, then */ }
    return { buf: buf, from: from, length: Math.max(0, to - from) };
  }

  function stop() {
    playing++;
    sources.splice(0).forEach((s) => { try { s.stop(); } catch (e) { /* finished already */ } });
  }

  // parts: [{ text, clips }] - clips null when there is none for those words.
  // lapAt: when the lap reached the relay, on the relay's clock (the row's
  // lapAt, else the board's publishedAt) - left out for "Lap times on".
  function say(parts, speak, lapAt) {
    const text = parts.map((p) => p.text).join(', ');
    const groups = parts.map((p) => p.clips);

    // WHY (3 Nov 2026, Asher: "when i left the app and came back it fed me
    // old laps until it caught up. it should just cut to whats live"): calls
    // made while the page was away waited - for the phone's sound, for
    // their clips, in the phone's own queue of lines - and all came out on
    // the way back. Nothing is said while the page is away, a call is said
    // only while it is fresh, and the page going away drops whatever is
    // waiting (see the listeners below). The page's next read says the
    // newest lap.
    //
    // WHY THE LAP'S OWN TIME TOO (8 Nov 2026, timing review): "made" is
    // when this page read the lap, so a lap that took its time reaching
    // the relay, or a read that came back late, was still fresh here - and
    // its gaps and time left, read with it, were as old. So a call is
    // fresh only while the lap itself is under LAP_STALE_MS old on the
    // relay's clock (relayClock(), from the relay's answers). With no
    // lapAt, or no word yet of the relay's clock, only "made" counts.
    const made = Date.now();
    const lapAge = () => {
      const now = relayClock();
      return now === null || !(typeof lapAt === 'number' && lapAt > 0) ? 0 : now - lapAt;
    };
    const fresh = () => !document.hidden && Date.now() - made <= STALE_MS && lapAge() <= LAP_STALE_MS;
    const fallback = () => { if (fresh()) speak(text); };
    if (document.hidden) { stop(); return; }
    // A lap that is history already is not said at all, in either voice.
    if (!fresh()) return;

    // The list of clips still on its way - "Lap times on", the moment lap
    // times are turned on: waited for, up to LATE_MS, rather than said in
    // the phone's voice (3 Nov 2026, Asher).
    if (asked && !listed && ctx !== null) {
      stop();
      const mine = playing;
      let went = false;
      waiting.push(() => { if (went || mine !== playing) return; went = true; if (fresh()) say(parts, speak, lapAt); });
      setTimeout(() => { if (went || mine !== playing) return; went = true; fallback(); }, LATE_MS);
      return;
    }
    if (!using() || groups.some((g) => !Array.isArray(g) || g.some((n) => !have.has(n)))) {
      stop();
      speak(text);
      return;
    }

    stop();
    const mine = playing;
    let settled = false;
    const late = setTimeout(() => {
      if (settled || mine !== playing) return;
      settled = true;
      fallback();
    }, LATE_MS + (away || !live() ? WAKE_MS : 0));

    // WHY (3 Nov 2026, Asher: "not hearing the elevenlabs lap times on the
    // me tab"): a context the phone had stopped took the clips and played
    // nothing. Now it is woken first (see wake()) and asked to start again.
    const ready = away || !live() ? wake() : null;
    Promise.all(groups.map((g) => Promise.all(g.map((n) => fetchClip(n).then(decode)))))
      .then((decoded) => ready ? ready.then(() => decoded) : decoded)
      .then((decoded) => {
        if (settled || mine !== playing) return;
        settled = true;
        clearTimeout(late);
        if (!fresh()) return;
        nudge();
        try { window.speechSynthesis.cancel(); } catch (e) { /* not talking */ }
        let at = ctx.currentTime + 0.02;
        decoded.forEach((group, i) => {
          if (i > 0) at += BREATH;
          group.forEach((buf) => {
            const t = trim(buf);
            const s = ctx.createBufferSource();
            s.buffer = t.buf;
            s.connect(ctx.destination);
            s.start(at, t.from, t.length);
            sources.push(s);
            at += t.length;
          });
        });
      }, () => {
        if (settled || mine !== playing) return;
        settled = true;
        clearTimeout(late);
        fallback();
      });
  }

  // The clips a coming lap is likely to want, fetched while nothing is said.
  function warm(names) {
    if (!using()) return;
    names.forEach((n) => { if (have.has(n)) fetchClip(n).catch(() => {}); });
  }

  function whenReady(f) { if (asked && have === null) waiting.push(f); }

  // Any tap, and the page coming back, wakes a context the phone stopped;
  // a tap after the page was away makes a new one.
  try {
    document.addEventListener('click', back, true);
    document.addEventListener('touchend', back, true);
    const gone = () => {
      away = true;
      stop();
      try { window.speechSynthesis.cancel(); } catch (e) { /* not talking */ }
    };
    document.addEventListener('visibilitychange', () => {
      if (document.hidden) { gone(); return; }
      // Anything the phone kept queued while the page was away is history.
      stop();
      try { window.speechSynthesis.cancel(); } catch (e) { /* not talking */ }
      if (ctx !== null && away) wake();
    });
    window.addEventListener('pagehide', gone);
  } catch (e) { /* the taps that unlock it, then */ }

  return {
    unlock: unlock, has: has, using: using, say: say, stop: stop, release: release, warm: warm,
    voice: () => voice, whenReady: whenReady,
  };
})();

// --- What to say (3 Nov 2026, Asher: "enable each component of what is
// spoken") -------------------------------------------------------------------
// One box per part of a lap's call, kept on this phone, in place of the
// single Time only box. Every part is on until it is turned off. A phone
// that had Time only ticked keeps what it said: the time, best lap and the
// target. Nothing ticked says nothing.
// Each part: its key, its box's words, and whether it is on until changed.
// Gap behind and Gap to P1 (3 Nov 2026, Asher: "time to P1") make a call
// longer, so they are off until ticked.
const LV_SAY = [
  ['lap', 'Lap number', true], ['time', 'Lap time', true], ['best', 'Best lap', true],
  ['vsbest', 'Against your best', false], ['target', 'Target', true], ['pos', 'Position', true],
  ['moves', 'Places gained', false], ['gap', 'Gap ahead', true],
  ['behind', 'Gap behind', false], ['leader', 'Gap to P1', false],
  ['left', 'Laps or time left', false],
  // 11 Nov 2026 (build plan 7.3): on until turned off - see lvLappedPart.
  ['lapped', 'Leader behind you', true],
];

// The parts added since phones began saving their choice (11 Nov 2026),
// which a choice saved before them never mentions. Saved as "no-lapped"
// once turned off, so a phone that never saw the box hears it - it is on
// until turned off - and one that turned it off does not.
const LV_SAY_LATER = ['lapped'];

// "Leader behind" (11 Nov 2026, build plan 7.3): the race leader is about
// to lap them. The laptop works it out from every car's crossings
// (LeaderBehind.cs) and puts "lapping" on the row - which lapping it would
// be, 1 for the first - only while it is so. Said once per lapping: warned
// holds the last one said, and the page clears it for a new race, so a
// leader seen closing on three reads in a row is one warning, and the next
// time round is another. Never on its own: it rides in the call for the
// lap it came with, so a call dropped as late (STALE_MS, LAP_STALE_MS)
// drops it too - a "leader behind" after the leader has gone by is worse
// than none. Said first, ahead of the lap number: it is the one thing in
// the call that cannot wait.
function lvLappedPart(say, row, warned) {
  if (!say.lapped || !row || typeof row.lapping !== 'number') return null;
  const n = Math.floor(row.lapping);
  if (!(n >= 1) || warned.n === n) return null;
  warned.n = n;
  return { text: 'Leader behind', clips: ['lead-behind'] };
}

// Laps or time left (3 Nov 2026, Asher), from the board's own countdown -
// "5 LAPS TO GO", "1 LAP TO GO", "04:32 REMAINING" - counted from the
// leader, as the big screen shows it: "five laps to go", "last lap", "four
// minutes left", "thirty seconds left". Said last. Nothing for a count past
// the clips (more than 50 laps or an hour), a warm-up, or no countdown.
function lvLeftPart(say, state) {
  if (!say.left || !state || typeof state.countdown !== 'string') return null;
  const t = state.countdown.trim();
  const laps = /^(\\d+) LAPS? TO GO$/i.exec(t);
  if (laps) {
    const n = Number(laps[1]);
    if (n === 1) return { text: 'last lap', clips: ['lt-last'] };
    return n >= 2 && n <= 50 ? { text: n + ' laps to go', clips: ['lt-l' + n] } : null;
  }
  const time = /^(\\d+):(\\d\\d) REMAINING$/i.exec(t);
  if (!time) return null;
  const total = Number(time[1]) * 60 + Number(time[2]);
  if (total === 0) return { text: 'last lap', clips: ['lt-last'] };
  if (total < 55) {
    const tens = Math.max(10, Math.round(total / 10) * 10);
    return { text: tens + ' seconds left', clips: ['lt-s' + tens] };
  }
  const minutes = Math.max(1, Math.floor(total / 60));
  return minutes <= 60 ? { text: minutes + (minutes === 1 ? ' minute left' : ' minutes left'), clips: ['lt-m' + minutes] } : null;
}

// The place (3 Nov 2026, Asher): "Up to P2" or "Down to P4" with Places
// gained ticked and a different place from the last lap said (from, 0 for
// none), else "P2" with Position ticked; null for neither.
function lvPlacePart(say, pos, from) {
  if (say.moves && from > 0 && pos !== from) {
    const up = pos < from;
    return { text: (up ? 'Up to P' : 'Down to P') + pos, clips: pos >= 1 && pos <= 30 ? [(up ? 'pu' : 'pd') + pos] : null };
  }
  return say.pos ? { text: 'P' + pos, clips: lvPlace(pos) } : null;
}

// How far a lap was off their best, with Against your best ticked: "point
// two off your best". Not for a best lap, which is "best lap", and not past
// two seconds - a lap that slow is a crash or a stop, and there is no clip.
function lvBestPart(say, last, best, count) {
  if (!say.vsbest || count < 2 || !(best > 0) || last <= best) return null;
  const cs = Math.round((last - best) / 10);
  if (cs < 1 || cs > 200) return null;
  const n = Number((cs / 100).toFixed(2));
  return { text: (n >= 1 ? n.toFixed(2) : String(n)) + ' off your best', clips: ['tg-m' + cs, 'pb-off'] };
}

function lvSayRead(key, shortKey) {
  const say = {};
  LV_SAY.forEach((p) => { say[p[0]] = p[2]; });
  try {
    const saved = localStorage.getItem(key);
    if (typeof saved === 'string') {
      const on = saved.split(',');
      // A part added after the phone saved its choice keeps its own
      // default until it is changed: the choice never mentioned it.
      LV_SAY.forEach((p) => {
        say[p[0]] = on.indexOf(p[0]) >= 0
          || (LV_SAY_LATER.indexOf(p[0]) >= 0 && p[2] && on.indexOf('no-' + p[0]) < 0);
      });
    } else if (localStorage.getItem(shortKey) === '1') {
      say.lap = false; say.pos = false; say.gap = false;
    }
  } catch (e) { /* everything, then */ }
  return say;
}

function lvSaySave(key, say) {
  const kept = LV_SAY.filter((p) => say[p[0]]).map((p) => p[0])
    .concat(LV_SAY_LATER.filter((k) => !say[k]).map((k) => 'no-' + k));
  try { localStorage.setItem(key, kept.join(',')); } catch (e) { /* this visit only */ }
}

// The boxes for the parts this page says (names), each changing say in place.
function lvSayBoxes(say, names, idPrefix, key) {
  const wrap = document.createElement('div');
  wrap.className = 'lvsay';
  const head = document.createElement('span');
  head.textContent = 'What to say';
  wrap.appendChild(head);
  LV_SAY.filter((p) => names.indexOf(p[0]) >= 0).forEach((p) => {
    const label = document.createElement('label');
    const box = document.createElement('input');
    box.type = 'checkbox';
    box.id = idPrefix + p[0];
    box.checked = !!say[p[0]];
    box.addEventListener('change', () => { say[p[0]] = !!box.checked; lvSaySave(key, say); });
    label.appendChild(box);
    const words = document.createElement('span');
    words.textContent = p[1];
    label.appendChild(words);
    wrap.appendChild(label);
  });
  return wrap;
}

// --- The clips for each kind of words, the names lapvoice.ts makes. ---------
// Null when there is no clip: the call is then the phone's.

// A lap time, 3.000 to 19.999, never rounded (31 Oct 2026): one clip when
// there is nothing in the thousandths ("nine forty-two"), and the two halves
// back to back when there is ("six nine" "thirty-five") - as the app says it.
function lvTime(ms) {
  const t = Math.round(ms);
  if (t < 3000 || t > 19999) return null;
  if (t % 10 === 0) return ['t' + (t / 10)];
  return ['tt' + Math.floor(t / 100), 'tp' + (t % 100)];
}

// The same time for the phone's own voice: every digit the screen shows.
function lvTimeText(ms) {
  const t = Math.round(ms);
  return (t / 1000).toFixed(t % 10 === 0 ? 2 : 3);
}

function lvLap(n) { return n >= 1 && n <= 200 ? ['lap' + n] : null; }

function lvPlace(n) { return n >= 1 && n <= 30 ? ['p' + n] : null; }

// The gap to the car ahead, as RaceNumbers.GapSpoken rounds it: tenths
// under a second, halves to ten, whole seconds to thirty; or laps.
// set: 'g' for the car ahead ("back"), 'gl' for P1 ("off the lead"), 'gb'
// for the car behind ("clear"). Nothing in it is 'g-0' for all three.
function lvGap(gap, set) {
  const k = set || 'g';
  const t = String(gap || '').trim();
  const laps = /^\\+?(\\d+)\\s*L(aps?)?$/i.exec(t);
  if (laps) { const l = Number(laps[1]); return l >= 1 && l <= 9 ? [k + '-l' + l] : null; }
  const secs = /^\\+(\\d+([.,]\\d+)?)s?$/.exec(t);
  if (!secs) return null;
  const g = Math.abs(Number(secs[1].replace(',', '.')));
  if (!isFinite(g)) return null;
  if (g < 0.05) return ['g-0'];
  if (g < 0.95) return [k + '-t' + Math.max(1, Math.round(g * 10))];
  if (g < 1.05) return [k + '-h2'];
  if (g >= 10) { const s = Math.round(g); return s <= 30 ? [k + '-s' + s] : null; }
  const halves = Math.round(g * 2);
  return halves >= 20 ? [k + '-s10'] : [k + '-h' + halves];
}

// A gap in the phone's own voice: "0.41 seconds clear", "1 lap off the lead".
function lvGapWords(gap, tail) {
  const t = String(gap || '').trim();
  const laps = /^\\+?(\\d+)\\s*L(aps?)?$/i.exec(t);
  if (laps) return laps[1] + (laps[1] === '1' ? ' lap ' : ' laps ') + tail;
  const secs = /^\\+(\\d+([.,]\\d+)?)s?$/.exec(t);
  return secs ? secs[1].replace(',', '.') + ' seconds ' + tail : '';
}

// The gap to P1 as the board has it: HeatCaller's own figure on the row
// (from 3 Nov 2026), else the club's Gap to P1 column.
function lvLeaderGap(state, row) {
  if (typeof row.leader === 'string' && row.leader !== '') return row.leader;
  const columns = Array.isArray(state.columns) ? state.columns.map((c) => String(c)) : [];
  const at = columns.findIndex((c) => /^gap/i.test(c));
  const cell = at >= 0 && Array.isArray(row.cells) ? row.cells[at] : null;
  return cell && typeof cell === 'object' ? String(cell.text || '') : '';
}

// The gap to the car behind and to P1, when ticked, after the gap ahead.
// The car behind's gap is that car's own gap to the car ahead - this one -
// so gapAhead (the page's) on the next row. P2's gap to P1 is its gap
// ahead, so it is only said from P3 back.
function lvMoreGaps(say, state, rows, row, pos, gapAhead) {
  const more = [];
  if (say.behind && pos < rows.length && rows[pos] && typeof rows[pos] === 'object') {
    const raw = gapAhead(state, rows[pos], pos + 1);
    const words = lvGapWords(raw, 'clear');
    if (words) more.push({ text: words, clips: lvGap(raw, 'gb') });
  }
  if (say.leader && pos > 2) {
    const raw = lvLeaderGap(state, row);
    const words = lvGapWords(raw, 'off the lead');
    if (words) more.push({ text: words, clips: lvGap(raw, 'gl') });
  }
  return more;
}

// Against a target lap: "on target", or how far and which way.
function lvTarget(last, target) {
  const off = last - target;
  if (Math.abs(off) < 5) return ['tg-on'];
  const cs = Math.max(1, Math.round(Math.abs(off) / 10));
  return cs <= 200 ? ['tg-m' + cs, off < 0 ? 'tg-under' : 'tg-off'] : null;
}

// When a row's newest lap reached the relay, on the relay's clock: the
// relay's own lapAt on the row (8 Nov 2026), else when the board it came
// in reached the relay (at, its publishedAt), else 0 for not known.
function lapAtOf(row, at) {
  if (row && typeof row.lapAt === 'number' && row.lapAt > 0) return row.lapAt;
  return typeof at === 'number' && at > 0 ? at : 0;
}

// What the next lap may want: its number, and times near this one.
function lvAhead(lapNumber, ms) {
  const names = ['best', 'lap' + (lapNumber + 1)];
  const cs = Math.round(ms / 10);
  for (let d = -10; d <= 10; d++) names.push('t' + (cs + d));
  const ds = Math.floor(Math.round(ms) / 100);
  for (let d = -1; d <= 1; d++) names.push('tt' + (ds + d));
  return names;
}
`;

/**
 * THE NEXT RACE'S COUNTDOWN ON PHONES (12 Nov 2026, setup plan step 8).
 *
 * While Auto start counts down between races the Big Screen shows "NEXT RACE
 * IN 1:42" and the phones showed an estimate to the minute. The laptop now
 * puts the next race's start (UTC) and its state - counting, held or soon -
 * in the live state (nextStart), and the Live and Schedule pages count down
 * to it themselves, a second at a time, by the relay's clock (relayClock)
 * where they have heard it. A count that reaches zero says "starting soon"
 * until the laptop says otherwise; a state older than STALE_MS says nothing,
 * since a laptop that went quiet is no longer counting anything.
 *
 * Exported for the tests, which run nextStartWords on its own.
 */
export const NEXT_START_JS = `
const NEXT_START_STALE_MS = 20 * 60 * 1000;
function nextStartWords(ns, nowMs, publishedMs) {
  if (!ns || typeof ns !== 'object') return '';
  if (Number.isFinite(publishedMs) && publishedMs > 0 && nowMs - publishedMs > NEXT_START_STALE_MS) return '';
  if (ns.state === 'held') return 'Next race on hold';
  if (ns.state === 'soon') return 'Next race starting soon';
  if (ns.state !== 'counting') return '';
  const at = Date.parse(String(ns.at || ''));
  if (!Number.isFinite(at)) return '';
  const left = Math.ceil((at - nowMs) / 1000);
  if (left <= 0) return 'Next race starting soon';
  if (left > 3600) return '';
  return 'Next race in ' + Math.floor(left / 60) + ':' + String(left % 60).padStart(2, '0');
}
function nextStartNow() {
  const c = typeof relayClock === 'function' ? relayClock() : null;
  return c === null ? Date.now() : c;
}
`;

const LIVE_JS = NEXT_START_JS + `${CLOCK_JS}
// The countdown between races (setup plan step 8): the last state's
// nextStart and when it was published, redrawn every second by itself.
let nextStart = null;
let nextStartAt = 0;
setInterval(() => {
  const at = document.getElementById('nextin');
  if (at) at.textContent = nextStartWords(nextStart, nextStartNow(), nextStartAt);
}, 1000);

const board = document.getElementById('board');
const bar = document.getElementById('bar');

// --- Lap times in my ear (29 Oct 2026, asked for by Asher) ---------------
// The followed driver's laps read out by the phone's own voice, as the
// coach page and Live Results do on the club Wi-Fi: "Lap 7, 9.42, best lap,
// P2, 0.4 seconds behind", or with Time only ticked "9.42, best lap".
//
// NOTHING NEW ON THE WIRE. Every row of the board the laptop sends the
// relay already carries the driver's name (the one the Driver column
// shows), their flying laps and their best lap; this is the first page to
// read them out. Who is followed stays on this phone (followed(), above).
//
// A name on two rows - "Unnamed driver", or a name the board could not
// tell apart - is never read out: it could be anybody's lap. Laps already
// on the board when it was turned on, or when somebody else was followed,
// are not said; fewer laps than last time, or a different first lap, is a
// new race, which starts the count again quietly.
//
// A phone only lets a page speak once it has been tapped since it loaded,
// so after a reload the button says "tap to resume" and the first tap
// anywhere starts the voice again. While it is on, the page reads the
// board every second rather than every two, and asks the phone to keep
// the screen on - the relay is https, so the Screen Wake Lock works here
// as it cannot on the club Wi-Fi.
const lapTalk = (function () {
  const box = document.getElementById('laptalk');
  const btn = document.getElementById('lapbtn');
  const sayRow = document.getElementById('lapsayrow');
  const note = document.getElementById('lapnote');
  const canSpeak = typeof window.speechSynthesis === 'object' && window.speechSynthesis !== null
    && typeof SpeechSynthesisUtterance === 'function';
  const ON_KEY = 'hg-laptalk-' + CLUB;
  const SHORT_KEY = 'hg-laptalk-short-' + CLUB;
  const SAY_KEY = 'hg-laptalk-say-' + CLUB;
  const AUTOLOCK = ' If your screen goes dark, set Auto-Lock to Never (iPhone: Settings, Display & Brightness) or the screen timeout to its longest (Android: Settings, Display) while you race.';

  let on = false, unlocked = false;
  const say = lvSayRead(SAY_KEY, SHORT_KEY);
  try {
    on = canSpeak && localStorage.getItem(ON_KEY) === '1';
  } catch (e) { /* off, and full calls */ }

  // Whose laps were last counted, how many, and the first of them.
  let heardFor = '', heardLaps = 0, firstLap = 0;
  // Whether lap 1 has been heard - or was already done when counting began.
  let heardStart = false;
  // Their place when the last lap was said, for Places gained: 0 for none yet.
  let placeAt = 0;
  // The lapping "Leader behind" was last said for - see lvLappedPart.
  const warned = { n: 0 };
  // Who has been off the board since this was turned on: arriving is a new race.
  let absent = '';
  // The screen wake lock, and whether the phone gave one (null: not asked).
  let lock = null, awake = null;

  function save(key, yes) {
    try { localStorage.setItem(key, yes ? '1' : '0'); } catch (e) { /* this visit only */ }
  }

  function speak(text) {
    if (!canSpeak) return;
    try {
      window.speechSynthesis.cancel();
      const u = new SpeechSynthesisUtterance(text);
      u.rate = 1.1;
      window.speechSynthesis.speak(u);
    } catch (e) { /* a phone that will not talk says nothing */ }
  }

  function hush() {
    // "Lap times off" (3 Nov 2026, Asher), then the silence goes.
    lapVoice.say([{ text: 'Lap times off', clips: ['off'] }], speak);
    lapVoice.release(2500);
  }

  // A call in the lap voice's clips, or the phone's voice - see LAPVOICE_JS.
  function call(parts, lapAt) {
    lapVoice.say(parts, speak, lapAt);
  }

  function wake() {
    lapVoice.unlock();
    lapVoice.whenReady(show);
  }

  function stayAwake() {
    if (!on || !unlocked || lock !== null || document.hidden) return;
    const wl = navigator.wakeLock;
    if (!wl || typeof wl.request !== 'function') { awake = false; show(); return; }
    try {
      wl.request('screen').then((got) => {
        if (!on) { try { got.release(); } catch (e) { /* gone already */ } return; }
        lock = got; awake = true;
        if (got && typeof got.addEventListener === 'function') got.addEventListener('release', () => { lock = null; });
        show();
      }, () => { awake = false; show(); });
    } catch (e) { awake = false; show(); }
  }

  function letSleep() {
    try { if (lock !== null) lock.release(); } catch (e) { /* gone already */ }
    lock = null; awake = null;
  }

  function show() {
    if (!box) return;
    box.hidden = !canSpeak;
    if (!canSpeak) return;
    const who = memory;
    btn.hidden = !who;
    if (sayRow) sayRow.hidden = !who;
    btn.setAttribute('aria-pressed', on ? 'true' : 'false');
    btn.textContent = 'Lap times in my ear: ' + (!on ? 'off' : unlocked ? 'on' : 'tap to resume');
    if (!who) {
      note.textContent = 'Tap a driver\\u2019s name on the board to follow them, then your phone can read out each of their laps.';
    } else if (!on) {
      note.textContent = 'Your phone reads out each of ' + who + '\\u2019s laps. Keep this page open with the screen on.';
    } else if (!unlocked) {
      note.textContent = 'Tap anywhere to start the voice again.';
    } else {
      note.textContent = 'Reading out ' + who + '\\u2019s laps, a second or two after each one.'
        + (awake === true ? ' Your screen stays on while this is on.' : awake === false ? AUTOLOCK : '');
    }
  }

  function gapWords(gap) {
    const t = String(gap || '').trim();
    const laps = /^\\+?(\\d+)\\s*L(aps?)?$/i.exec(t);
    if (laps) return laps[1] + (laps[1] === '1' ? ' lap' : ' laps') + ' behind';
    const secs = /^\\+(\\d+([.,]\\d+)?)s?$/.exec(t);
    return secs ? secs[1].replace(',', '.') + ' seconds behind' : '';
  }

  // The gap to the car ahead, as the board wrote it: the laptop's own figure on the row (a
  // HeatCaller from 29 Oct 2026 on sends it), else the club's Interval
  // column, or Gap to P1 for the car in second, where the two are the same.
  function gapAhead(state, row, pos) {
    if (typeof row.ahead === 'string' && row.ahead !== '') return row.ahead;
    const columns = Array.isArray(state.columns) ? state.columns.map((c) => String(c)) : [];
    let at = columns.findIndex((c) => /^interval$/i.test(c));
    if (at < 0 && pos === 2) at = columns.findIndex((c) => /^gap/i.test(c));
    const cell = at >= 0 && Array.isArray(row.cells) ? row.cells[at] : null;
    return cell && typeof cell === 'object' ? String(cell.text || '') : '';
  }

  function take(state, at) {
    show();
    const who = memory;
    if (!on || !unlocked || !who) { heardFor = ''; absent = ''; return; }

    const rows = Array.isArray(state && state.standings) ? state.standings : [];
    const mine = rows.filter((r) => r && typeof r === 'object' && r.name === who);
    if (mine.length === 0) absent = who;
    if (who === 'Unnamed driver' || mine.length !== 1) return;

    const row = mine[0];
    const laps = (Array.isArray(row.laps) ? row.laps : []).filter((v) => typeof v === 'number' && v > 0);
    const count = laps.length;
    const first = count > 0 ? laps[0] : 0;
    const started = typeof row.lap === 'number' && row.lap >= 1;
    let lapOne = false;

    // Somebody new, or a lap race control took away: counted from here,
    // quietly. A new race - or the driver arriving on the board - says its
    // newest lap (3 Nov 2026, Asher: "I didn't hear lap one"; see nightTalk).
    if (heardFor !== who || count < heardLaps || (heardLaps > 0 && first !== firstLap)) {
      const newRace = absent === who || (heardFor === who && first !== firstLap);
      heardFor = who; heardLaps = count; firstLap = first; absent = ''; heardStart = started;
      placeAt = newRace ? 0 : rows.indexOf(row) + 1;
      warned.n = 0;
      if (!newRace) return;
      if (count === 0) { if (!started) return; lapOne = true; }
    } else if (count === heardLaps) {
      if (count > 0 || !started || heardStart) return;
      heardStart = true; lapOne = true;
    } else {
      heardLaps = count; firstLap = first; heardStart = true;
    }

    // Lap 1 (3 Nov 2026, Asher: "add Lap 1"): the start lap has no time -
    // it runs from the green - so it is the lap number, place and gap.
    // "lap" is the car's crossings, sent by HeatCaller from 3 Nov 2026;
    // an older one sends none, and lap 1 is not said. Only the parts
    // ticked in What to say.
    if (lapOne) {
      const pos = rows.indexOf(row) + 1;
      const one = [];
      if (say.lap) one.push({ text: 'Lap 1', clips: lvLap(1) });
      const place = lvPlacePart(say, pos, placeAt);
      if (place) one.push(place);
      placeAt = pos;
      const raw = say.gap && pos > 1 ? gapAhead(state, row, pos) : '';
      const gap = gapWords(raw);
      if (gap) one.push({ text: gap, clips: lvGap(raw) });
      lvMoreGaps(say, state, rows, row, pos, gapAhead).forEach((m) => one.push(m));
      const left = lvLeftPart(say, state);
      if (left) one.push(left);
      lapVoice.warm(['lap2', 'best']);
      if (one.length > 0) call(one, lapAtOf(row, at));
      return;
    }

    // Two laps in one read - the phone or the relay was slow - says the newest.
    const last = laps[count - 1];
    const best = typeof row.best === 'number' && row.best > 0 ? row.best : Math.min.apply(null, laps);
    const isBest = count > 1 && last <= best;
    const pos = rows.indexOf(row) + 1;

    // In the order they are said; only the parts ticked in What to say.
    const parts = [];
    const lapped = lvLappedPart(say, row, warned);
    if (lapped) parts.push(lapped);
    if (say.lap) parts.push({ text: 'Lap ' + (count + 1), clips: lvLap(count + 1) });
    if (say.time) parts.push({ text: lvTimeText(last), clips: lvTime(last) });
    if (say.best && isBest) parts.push({ text: 'best lap', clips: ['best'] });
    const vsBest = lvBestPart(say, last, best, count);
    if (vsBest) parts.push(vsBest);
    const place = lvPlacePart(say, pos, placeAt);
    if (place) parts.push(place);
    placeAt = pos;
    const raw = say.gap && pos > 1 ? gapAhead(state, row, pos) : '';
    const gap = gapWords(raw);
    if (gap) parts.push({ text: gap, clips: lvGap(raw) });
    lvMoreGaps(say, state, rows, row, pos, gapAhead).forEach((m) => parts.push(m));
    const left = lvLeftPart(say, state);
    if (left) parts.push(left);
    lapVoice.warm(lvAhead(count + 1, last).concat(lvPlace(pos) || []));

    if (parts.length > 0) call(parts, lapAtOf(row, at));
  }

  if (canSpeak && btn) {
    btn.addEventListener('click', () => {
      // On, but waiting for a tap since a reload: this tap resumes it.
      if (on && !unlocked) {
        unlocked = true; heardFor = ''; absent = '';
        hcHushListen(); wake(); call([{ text: 'Lap times on', clips: ['on'] }]); stayAwake(); show();
        return;
      }
      unlocked = true;
      on = !on;
      save(ON_KEY, on);
      heardFor = ''; absent = '';
      // Lap times on stops Listen, here or kept playing behind another tab.
      if (on) { hcHushListen(); wake(); call([{ text: 'Lap times on', clips: ['on'] }]); stayAwake(); } else { hush(); letSleep(); }
      show();
    });

    if (sayRow) sayRow.appendChild(lvSayBoxes(say, ['lap', 'time', 'best', 'vsbest', 'pos', 'moves', 'gap', 'behind', 'leader', 'left', 'lapped'], 'lapsay-', SAY_KEY));

    // Any tap lets a page that was on before a reload speak again - and a
    // tap on a name changes who is followed, so the button is redrawn
    // once the follow has been taken.
    document.addEventListener('click', (e) => {
      if (on && !unlocked && !(e && e.target === btn)) {
        unlocked = true; heardFor = ''; absent = '';
        speak(' '); wake(); stayAwake();
      }
      setTimeout(show, 0);
    }, true);

    // A phone lets go of the wake lock when the page is hidden.
    document.addEventListener('visibilitychange', () => {
      if (!document.hidden) { lock = null; stayAwake(); }
    });
  }

  show();

  return {
    take: take,
    show: show,
    talking: () => on && unlocked,
  };
})();

// Which columns read as words rather than numbers. The relay has no idea
// what columns a club has chosen - they arrive as labels - so this is the
// page making a presentation guess, and getting it wrong only means a
// column is aligned the other way.
const WORDY = /driver|car|name|class|team|status/i;

// A row with no cells array - a frame from an older app, or one cut short -
// draws as an empty row rather than throwing, which used to blank the whole
// board until the next good frame. A cell that is not an object is drawn
// as empty for the same reason.
function cells(row, columns, roles) {
  const list = row && Array.isArray(row.cells) ? row.cells : [];
  return list.map((raw, i) => {
    const cell = raw && typeof raw === 'object' ? raw : {};
    const label = columns[i] || '';
    const align = i === 0 || WORDY.test(label) ? '' : ' n';
    const tone = cell.emphasis && cell.emphasis !== 'none' ? ' e-' + esc(cell.emphasis) : '';
    const text = /driver|name/i.test(label) ? nm(cell.text) : esc(cell.text);
    // k: one of the four a phone keeps (see A BOARD MADE FOR A PHONE).
    const keep = roles && typeof boardKeeps === 'function' && boardKeeps(roles, i) ? ' k' : '';
    // kd: the driver, who gives way (cut short) so the row fits; kl: the
    // last column a phone keeps, kept off the card's edge (item 6, at 130%).
    const fit = keep === '' || typeof boardLastKept !== 'function' ? ''
      : (i === roles.driver ? ' kd' : '') + (i === boardLastKept(roles, list.length) ? ' kl' : '');
    return '<td class="' + (i === 0 ? 'pos' : '') + align + tone + keep + fit + '">' + text + '</td>';
  }).join('');
}

// The last table render() wrote, so an unchanged read leaves the card be.
// The notes that replace the table also take the card away, which is what
// makes the next table be written again.
let boardHtml = '';

// --- The flag card (4 Nov 2026, Asher picked direction 5: "build 5 lap
// progress") --------------------------------------------------------------
// What the race is doing under the flag's name, the leader's lap against
// the race's length, and a bar of the race's laps filling towards the
// finish. The length is the leader's lap plus the laps the countdown says
// are left ("5 LAPS TO GO"). A timed race's countdown is the time left
// ("07:30 REMAINING"), so its bar is one track filling with the time gone,
// measured against the race's length the laptop sends as raceSecs (5 Nov
// 2026, Asher: "make a progress bar for a timed race as well as the lap
// number race"); from a laptop that does not send it, no bar, as before.
// The look is the stylesheet's (.flagbar); this only picks the classes and
// writes the words.
const LB_FLAG_WORDS = {
  green: 'Green flag', yellow: 'Caution', red: 'Red flag \\u00B7 stopped',
  white: 'White flag \\u00B7 last lap', checkered: 'Chequered flag', chequered: 'Chequered flag',
  warmup: 'Warm-up \\u00B7 not counted',
};

// The leader's crossings, the start lap included (see posChart's lapsOf).
function lbLaps(r) {
  if (r && typeof r.lap === 'number' && r.lap >= 0) return Math.floor(r.lap);
  const n = r && Array.isArray(r.laps) ? r.laps.filter((v) => typeof v === 'number' && v > 0).length : 0;
  return n > 0 ? n + 1 : 0;
}

// "5 LAPS TO GO", "1 LAP TO GO", "LAST LAP": the laps left. null for a
// countdown that is not in laps.
function lbToGo(text) {
  const t = String(text || '').trim();
  if (/^last lap$/i.test(t)) return 1;
  const m = /^(\\d+)\\s*laps?\\s*to\\s*go$/i.exec(t);
  return m ? Number(m[1]) : null;
}

// "07:30 REMAINING" (minutes may run past 59): the seconds left. null for
// a countdown that is not a time.
function lbTimeLeft(text) {
  const m = /^(\\d+):(\\d{2})\\s*remaining$/i.exec(String(text || '').trim());
  return m ? Number(m[1]) * 60 + Number(m[2]) : null;
}

// A timed race's bar: one track, filled with the share of the race gone.
function lbTimeBar(secsLeft, raceSecs) {
  if (!(raceSecs > 0) || secsLeft === null) return '';
  const gone = Math.min(1, Math.max(0, (raceSecs - secsLeft) / raceSecs));
  return '<div class="lp-bar lp-timed" aria-hidden="true"><span class="lp-track"><b style="width:'
    + Math.round(gone * 1000) / 10 + '%"></b></span><span class="lp-fin"></span></div>';
}

function lbPlural(n, one) {
  return n + ' ' + one + (n === 1 ? '' : 's');
}

// A segment a lap, the one being run lit; past forty, one track filling.
function lbBar(done, total, over) {
  if (!(total > 0)) return '';
  const upto = Math.min(done, total);
  let inner = '';
  if (total <= 40) {
    for (let i = 0; i < total; i++) {
      inner += '<i class="' + (over ? 'done' : i < upto - 1 ? 'on' : i === upto - 1 ? 'now' : '') + '"></i>';
    }
  } else {
    inner = '<span class="lp-track"><b style="width:' + Math.round(upto / total * 100) + '%"></b></span>';
  }
  return '<div class="lp-bar" aria-hidden="true">' + inner + '<span class="lp-fin"></span></div>';
}

// over: the race is done - the laptop says Finished, or the board went
// empty and the last race's is being kept up. at: when that board was
// last updated, shown on the right of a race that is over. rows: the
// board the lap and the leader are read from.
function drawBar(state, over, at, rows, mode) {
  // Lost touch (see HOW OLD THE BOARD IS): the last update, never a live race.
  // A copy shown with no signal says only how old it is: the phone, not
  // the track, may be what lost touch.
  if (mode === 'old') {
    bar.className = 'flagbar f-none lost';
    bar.innerHTML = '<div class="lp-top"><span class="lp-id"><span class="kick"><i></i>Last seen</span>'
      + '<span class="state">No update</span></span>'
      + '<span class="lp-time"><b>' + esc(whenShort(at)) + '</b><span>Last update</span></span></div>'
      + '<div class="lp-foot"><span>No update from the track since ' + esc(whenSaid(at)) + '.</span></div>';
    return;
  }
  if (mode === 'lost') {
    bar.className = 'flagbar f-none lost';
    bar.innerHTML = '<div class="lp-top"><span class="lp-id"><span class="kick"><i></i>Lost touch</span>'
      + '<span class="state">No update</span></span>'
      + '<span class="lp-time"><b>' + esc(whenShort(at)) + '</b><span>Last update</span></span></div>'
      + '<div class="lp-foot"><span>Lost touch with the track at ' + esc(whenSaid(at)) + '. The timing may be offline.</span></div>';
    return;
  }
  // The warm-up flag (14 Nov 2026) runs between races - after one, the
  // laptop still says Finished - and it is the news, not the race before.
  const warmUp = String(state.flag || '').toLowerCase() === 'warmup';
  if (warmUp) over = false;
  const flag = over ? 'checkered' : String(state.flag || 'None').toLowerCase();
  const running = String(state.state || 'Idle');
  bar.className = 'flagbar f-' + esc(flag) + (over ? ' over' : '');
  // Before the green there is no flag: the stage is named instead.
  const kick = over ? 'Chequered flag'
    : LB_FLAG_WORDS[flag] || (running === 'Staging' ? 'Get ready' : running === 'Countdown' ? 'Start sequence' : 'Race control');
  const said = over ? 'Race over' : flag === 'warmup' ? 'Free laps' : running === 'Idle' ? 'Not racing' : running;

  // WHY (23 Nov 2026, bug hunt 24): in a warm-up the board is still the
  // last race's (the laptop stays Finished, or this phone kept it), so the
  // card read its winner's laps and name as the warm-up's: "Lap 12 ...
  // warm-up 2:00 left - Leader Sam P.". A warm-up reads no rows: its own
  // countdown only, with the last race's board left below as it was.
  const list = warmUp ? [] : Array.isArray(rows) ? rows : [];
  const lead = list[0] && typeof list[0] === 'object' ? list[0] : null;
  const done = lead ? lbLaps(lead) : 0;
  const left = over ? null : lbToGo(state.countdown);
  const total = over ? done : left !== null && done > 0 ? done + left : 0;
  const secsLeft = over ? null : lbTimeLeft(state.countdown);
  const raceSecs = Number(state.raceSecs) > 0 ? Number(state.raceSecs) : 0;
  const who = lead && lead.name ? esc(String(lead.name)) : '';

  let right = '';
  if (over) {
    // The day too once it isn't today (item 3): "Thu 13 Nov, 7:14 PM".
    if (at) right = '<span class="lp-time"><b>' + esc(whenShort(at)) + '</b><span>Last update</span></span>';
  } else if (done > 0) {
    right = '<span class="lp-lap">Lap ' + done + (total > 0 ? '<span> / ' + total + '</span>' : '') + '</span>';
  }

  let info = '';
  if (over) {
    if (done > 0) info = '<b>' + lbPlural(done, 'lap') + '</b>' + (who ? ' \\u00B7 Winner ' + who : '');
  } else {
    const count = String(state.countdown || '').trim();
    const words = left === null ? count.toLowerCase()
      : left === 0 ? 'Finishing' : /^last lap$/i.test(count) ? 'Last lap' : lbPlural(left, 'lap') + ' to go';
    const leader = who && done > 0 ? 'Leader ' + who : '';
    info = (words ? '<b>' + esc(words) + '</b>' : '') + (words && leader ? ' \\u00B7 ' : '') + leader;
    // Nothing to count yet: what the stage is.
    if (info === '') {
      info = running === 'Staging' ? 'Cars to the start line'
        : running === 'Countdown' ? 'Starting any moment'
        : running === 'Racing' ? 'Waiting for the first crossing' : '';
    }
  }
  // Between races, the next one's countdown (setup plan step 8), kept up to
  // the second by the timer at the top of this script.
  const counting = (over || running === 'Idle') ? nextStartWords(state.nextStart, nextStartNow(), nextStartAt) : '';
  if (counting !== '') info = '<b id="nextin">' + esc(counting) + '</b>' + (info ? ' \\u00B7 ' + info : '');
  const next = state.onDeck ? '<span class="ondeck">Next up: <b>' + esc(state.onDeck) + '</b></span>' : '';

  bar.innerHTML = '<div class="lp-top"><span class="lp-id"><span class="kick"><i></i>' + esc(kick) + '</span>'
    + '<span class="state">' + esc(said) + '</span></span>' + right + '</div>'
    + (total > 0 ? lbBar(done, total, over) : lbTimeBar(secsLeft, raceSecs))
    // The followed driver's line lives on their card under this since 14 Nov
    // 2026 (see YOUR CARD ON LIVE).
    + (info || next ? '<div class="lp-foot"><span>' + info + '</span>' + next + '</div>' : '');
}

// --- The driver this phone follows, on the flag card (4 Nov 2026, from the
// relay roadmap Asher asked to have built) -------------------------------
// Their place, the gap to the car ahead and whether it is closing, the
// room to the car behind, and - with the laps left known - how much a lap
// they must find to catch the car ahead by the flag. Only for a name on
// exactly one row, and only once they have a lap: an "Unnamed driver" or
// a name the board shows twice could be anybody.
//
// The gaps are the board's own: the laptop's figure for the car ahead
// (row.ahead, from 29 Oct 2026), else the club's Interval column, or the
// Gap column for the car in second. A gap in laps ("+1L") is said as laps
// and has no catching to do.
let lbTrail = { who: '', gaps: [] };

function lbGapText(state, row, pos) {
  if (typeof row.ahead === 'string' && row.ahead !== '') return row.ahead;
  const columns = Array.isArray(state.columns) ? state.columns.map((c) => String(c)) : [];
  let at = columns.findIndex((c) => /^interval$/i.test(c));
  if (at < 0 && pos === 2) at = columns.findIndex((c) => /^gap/i.test(c));
  const cell = at >= 0 && Array.isArray(row.cells) ? row.cells[at] : null;
  return cell && typeof cell === 'object' ? String(cell.text || '') : '';
}

// Seconds, or null for a gap in laps or one that cannot be read.
function lbGapSecs(text) {
  const m = /^\\+?(\\d+(?:[.,]\\d+)?)s?$/.exec(String(text || '').trim());
  return m ? Number(m[1].replace(',', '.')) : null;
}

function lbFollow(state, rows, left) {
  const who = memory;
  if (!who || who === 'Unnamed driver') return '';
  const mine = rows.filter((r) => r && typeof r === 'object' && r.name === who);
  if (mine.length !== 1) return '';
  const row = mine[0];
  const pos = rows.indexOf(row) + 1;
  const lapNow = lbLaps(row);
  if (lapNow < 1) return '';

  // A new race, or somebody else followed: the trail starts again.
  if (lbTrail.who !== who || (lbTrail.gaps.length > 0 && lapNow < lbTrail.gaps.at(-1).lap)) lbTrail = { who: who, gaps: [] };

  const parts = ['<b>' + esc(who) + '</b> P' + pos];
  if (pos > 1) {
    const ahead = rows.at(pos - 2);
    const text = lbGapText(state, row, pos);
    const secs = lbGapSecs(text);
    const name = ahead && ahead.name ? esc(String(ahead.name)) : 'the car ahead';
    if (secs === null) {
      if (text) parts.push(esc(text.replace(/^\\+/, '')) + ' behind ' + name);
    } else {
      // One reading a lap, the first seen on it: the trend is over the last three laps.
      const to = ahead && ahead.name ? String(ahead.name) : '';
      if (lbTrail.gaps.length === 0 || lbTrail.gaps.at(-1).lap !== lapNow) lbTrail.gaps.push({ lap: lapNow, secs: secs, to: to });
      if (lbTrail.gaps.length > 12) lbTrail.gaps.shift();
      parts.push(secs.toFixed(2) + 's behind ' + name);
      // Only against the same car: a new car ahead is a new gap, not a trend.
      const then = lbTrail.gaps.find((g) => g.lap === lapNow - 3 && g.to === to);
      if (then) {
        const per = (then.secs - secs) / 3;
        if (Math.abs(per) >= 0.02) parts.push((per > 0 ? 'closing ' : 'losing ') + Math.abs(per).toFixed(2) + 's a lap');
      }
      if (left !== null && left > 0) parts.push('needs ' + (secs / left).toFixed(2) + 's a lap to catch by the flag');
    }
  }
  const behind = rows.at(pos);
  if (behind && typeof behind === 'object') {
    const secs = lbGapSecs(lbGapText(state, behind, pos + 1));
    if (secs !== null) parts.push(secs.toFixed(2) + 's clear of ' + esc(String(behind.name || 'the car behind')));
  }
  return '<div class="lp-me">' + parts.join(' \\u00B7 ') + '</div>';
}

// --- The last race, kept (4 Nov 2026, Asher: "keep the board for the last
// race up on the live after the race is over. clearly indicate that the
// race is over"). The laptop empties the board between races; the last
// board that had anybody on it is kept on this phone, with the time it was
// last seen, and shown under "Race over" until the next race fills the
// board again. Twelve hours at most, so last week's final is not this
// week's.
const LB_LAST_KEY = 'hg-lastrace-' + CLUB;
const LB_KEEP_MS = 12 * 3600 * 1000;
let lastRace = null;
try {
  const raw = JSON.parse(localStorage.getItem(LB_LAST_KEY) || 'null');
  if (raw && raw.state && typeof raw.at === 'number') lastRace = raw;
} catch (e) { /* nothing kept */ }

function keepRace(state, at) {
  lastRace = { state: state, at: at };
  try { localStorage.setItem(LB_LAST_KEY, JSON.stringify(lastRace)); } catch (e) { /* this visit only */ }
}

function keptRace() {
  return lastRace && Date.now() - lastRace.at < LB_KEEP_MS ? lastRace : null;
}

function lbClock(at) {
  try { return new Date(at).toLocaleTimeString([], { hour12: HC_H12, hour: 'numeric', minute: '2-digit' }); } catch (e) { return ''; }
}

// --- The position chart (4 Nov 2026, Asher: "create a position chart to
// appear on a separate card below the leaderboard that updates as the
// board above does"). The live board carries nobody's place lap by lap,
// so the chart is what this page saw: each driver's place on the board
// the first time it showed them on a new lap, and their grid slot before
// the start. Kept on this phone with the race, so a reload keeps the lines;
// a page opened mid-race draws from the lap it joined at and says so,
// rather than making up the laps it missed. A new race - a different
// field, or fewer laps than a driver already had - starts it again.
const posChart = (function () {
  const box = document.getElementById('livepos');
  const out = document.getElementById('lposbody');
  const tbox = document.getElementById('livetimes');
  const tout = document.getElementById('ltimebody');
  const KEY = 'hg-livepos-' + CLUB;
  const COLOURS = ['var(--ln0)', 'var(--ln1)', 'var(--ln2)', 'var(--ln3)', 'var(--ln4)', 'var(--ln5)',
    'var(--ln6)', 'var(--ln7)', 'var(--ln8)', 'var(--ln9)', 'var(--ln10)', 'var(--ln11)'];
  // d: name -> { c: colour, p: { lap: place } }; n: the next colour.
  let h = { d: {}, n: 0 };
  try {
    const raw = JSON.parse(localStorage.getItem(KEY) || 'null');
    if (raw && raw.d && typeof raw.d === 'object' && typeof raw.n === 'number') h = raw;
  } catch (e) { /* a new chart */ }

  function save() {
    try { localStorage.setItem(KEY, JSON.stringify(h)); } catch (e) { /* this visit only */ }
  }

  // WHY (23 Nov 2026, bug hunt 24): the lines are kept by driver name in a
  // plain object, and a name every object already has - "constructor",
  // "toString", "__proto__" - read back the built-in in place of a line, so
  // take() threw on it and render stopped before the board: one such name
  // froze the Live board on every phone. A driver's line is only ever one
  // this chart put there itself.
  function own(k) {
    return Object.prototype.hasOwnProperty.call(h.d, k) ? h.d[k] : undefined;
  }

  // A name per row; one the board shows twice gets a number after it.
  function names(rows) {
    const seen = Object.create(null);
    return rows.map((r) => {
      const k = String((r && r.name) || 'Unnamed driver');
      seen[k] = (seen[k] || 0) + 1;
      return seen[k] > 1 ? k + ' (' + seen[k] + ')' : k;
    });
  }

  // Crossings, the start lap included: the laptop's own count when it
  // sends one, else the flying laps and the start lap before them.
  function lapsOf(r) {
    if (r && typeof r.lap === 'number' && r.lap >= 0) return Math.floor(r.lap);
    const n = r && Array.isArray(r.laps) ? r.laps.filter((v) => typeof v === 'number' && v > 0).length : 0;
    return n > 0 ? n + 1 : 0;
  }

  function top(d) {
    let m = -1;
    for (const k in d.p) m = Math.max(m, Number(k));
    return m;
  }

  function take(rows) {
    const ns = names(rows);
    const counts = rows.map(lapsOf);
    let fresh = Object.keys(h.d).length > 0 && !ns.some((k) => own(k));
    ns.forEach((k, i) => { if (own(k) && counts[i] < top(own(k))) fresh = true; });
    if (fresh) h = { d: {}, n: 0 };
    let changed = fresh;
    ns.forEach((k, i) => {
      let d = own(k);
      if (!d) {
        d = { c: h.n % COLOURS.length, p: {} };
        // Defined, not assigned: assigning "__proto__" would not make a line.
        Object.defineProperty(h.d, k, { value: d, writable: true, enumerable: true, configurable: true });
        h.n += 1; changed = true;
      }
      const lap = counts[i];
      const pos = i + 1;
      if (lap === 0) {
        if (d.p[0] !== pos) { d.p[0] = pos; changed = true; }
      } else if (d.p[lap] === undefined) {
        d.p[lap] = pos; changed = true;
      }
    });
    if (changed) save();
  }

  function hide() {
    if (box) box.hidden = true;
    if (tbox) tbox.hidden = true;
  }

  function drawPos(rows) {
    if (!box || !out) return;
    const ns = names(rows);
    const lines = ns.map((k, i) => ({ k: k, now: i + 1, d: own(k) })).filter((x) => x.d);
    const laps = [];
    lines.forEach((x) => Object.keys(x.d.p).forEach((l) => laps.push(Number(l))));
    box.hidden = false;
    if (!laps.some((l) => l >= 1)) {
      const wait = '<p class="note">The lines start with the first lap: one per driver, their place after every lap.</p>';
      if (out.innerHTML !== wait) out.innerHTML = wait;
      return;
    }

    const lo = Math.min.apply(null, laps);
    const hi = Math.max.apply(null, laps);
    let field = lines.length;
    lines.forEach((x) => { for (const l in x.d.p) field = Math.max(field, x.d.p[l]); });
    // As wide as the card really is, so the labels stay their own size on
    // a phone rather than shrinking with a chart drawn for a laptop.
    const W = Math.max(300, Math.min(760, Math.round(out.clientWidth || 600)));
    const L = 66, R = 18, T = 16, B = 52;
    const H = T + B + Math.max(2, field - 1) * 30;
    const x = (l) => L + (l - lo) * (W - L - R) / Math.max(1, hi - lo);
    const y = (p) => T + (p - 1) * (H - T - B) / Math.max(1, field - 1);
    const base = H - B + 12;

    let svg = '<svg class="posg" viewBox="0 0 ' + W + ' ' + H + '" role="img" aria-label="Each driver\\u2019s position after every lap">';
    for (let p = 1; p <= field; p++) {
      svg += '<line class="grid" x1="' + L + '" x2="' + (W - R) + '" y1="' + y(p).toFixed(1) + '" y2="' + y(p).toFixed(1) + '"/>'
        + '<text class="ax" x="' + (L - 10) + '" y="' + (y(p) + 4).toFixed(1) + '" text-anchor="end">P' + p + '</text>';
    }
    svg += '<line class="axl" x1="' + L + '" x2="' + L + '" y1="' + (T - 6) + '" y2="' + base + '"/>'
      + '<line class="axl" x1="' + L + '" x2="' + (W - R) + '" y1="' + base + '" y2="' + base + '"/>';
    const span = hi - lo;
    // The fewest laps between labels that leaves each one room to read.
    const step = [1, 2, 5, 10, 20, 50].find((s) => s * (W - L - R) / Math.max(1, span) >= 30) || 100;
    for (let l = lo; l <= hi; l++) {
      if (l !== lo && l !== hi && l % step !== 0) continue;
      if (l === hi && l !== lo && l % step !== 0 && (hi - Math.floor(hi / step) * step) * (W - L - R) / Math.max(1, span) < 24) continue;
      svg += '<text class="ax" x="' + x(l).toFixed(1) + '" y="' + (base + 18) + '" text-anchor="middle">' + (l === 0 ? 'Start' : l) + '</text>';
    }
    svg += '<text class="axt" x="' + ((L + W - R) / 2).toFixed(1) + '" y="' + (H - 4) + '" text-anchor="middle">Lap</text>'
      + '<text class="axt" text-anchor="middle" transform="translate(14 ' + ((T + base) / 2).toFixed(1) + ') rotate(-90)">Position</text>';

    // Last place first, so the leader's line is drawn on top.
    lines.slice().reverse().forEach((line) => {
      const colour = COLOURS[line.d.c % COLOURS.length];
      const pts = Object.keys(line.d.p).map(Number).sort((a, b) => a - b).map((l) => [l, line.d.p[l]]);
      const path = pts.map((pt) => x(pt[0]).toFixed(1) + ',' + y(pt[1]).toFixed(1)).join(' ');
      svg += '<g style="--c:' + colour + '"><polyline points="' + path + '"/>'
        + pts.map((pt, j) => '<circle' + (j === pts.length - 1 ? ' class="now" r="5"' : ' r="3"') + ' cx="' + x(pt[0]).toFixed(1) + '" cy="' + y(pt[1]).toFixed(1) + '"/>').join('')
        + '</g>';
    });
    svg += '</svg>';

    const key = '<ul class="posk">' + lines.map((line) =>
      '<li><span class="sw" style="--c:' + COLOURS[line.d.c % COLOURS.length] + '"></span><b>P' + line.now + '</b>' + esc(line.k) + '</li>').join('') + '</ul>';
    const joined = lo > 1 ? '<p class="note">Drawn from lap ' + lo + ', when this page started watching.</p>' : '';
    const html = svg + key + joined;
    if (out.innerHTML !== html) out.innerHTML = html;
  }

  // --- Lap times (4 Nov 2026, Asher: "add a live time by lap chart below
  // the position one"). Every row of the board carries all of its flying
  // laps, so unlike the places this is the whole race however late the
  // page was opened. A line per driver in the same colour as their place
  // line, on the same laps: the start lap has no time, so the first time
  // is lap 2. Quicker is higher, as on a driver's night (lapChart), and a
  // lap far slower than the rest - a crash, a flipped car - sits on the
  // bottom edge rather than flattening every other lap into a line.
  function drawTimes(rows) {
    if (!tbox || !tout) return;
    const ns = names(rows);
    const lines = ns.map((k, i) => {
      const laps = rows[i] && Array.isArray(rows[i].laps)
        ? rows[i].laps.filter((v) => typeof v === 'number' && isFinite(v) && v > 0).slice(0, 300) : [];
      const d = own(k);
      return { k: k, now: i + 1, laps: laps, c: d ? d.c : i % COLOURS.length };
    });
    const all = [];
    lines.forEach((line) => line.laps.forEach((ms) => all.push(ms)));
    tbox.hidden = false;
    if (all.length === 0) {
      const wait = '<p class="note">The lines start with the first timed lap: one per driver, every lap they run.</p>';
      if (tout.innerHTML !== wait) tout.innerHTML = wait;
      return;
    }

    const sorted = all.slice().sort((a, b) => a - b);
    const quick = sorted[0];
    const cap = Math.max(sorted[Math.floor(sorted.length / 2)] * 1.6, quick * 1.2);
    const slow = Math.min(sorted[sorted.length - 1], cap);
    const step = [0.1, 0.2, 0.25, 0.5, 1, 2, 5, 10].find((s) => (slow - quick) / 1000 / s <= 5) || 10;
    const lo = Math.floor(quick / 1000 / step) * step;
    let hi = Math.ceil(slow / 1000 / step) * step;
    if (hi - lo < step / 2) hi = lo + step;
    const places = step >= 1 ? 0 : step === 0.25 ? 2 : 1;
    const most = Math.max.apply(null, lines.map((line) => line.laps.length));
    const first = 2, last = Math.max(3, most + 1);

    const W = Math.max(300, Math.min(760, Math.round(tout.clientWidth || 600)));
    const L = 66, R = 18, T = 16, B = 52, H = 260;
    const base = H - B + 12;
    const x = (lap) => L + (lap - first) * (W - L - R) / Math.max(1, last - first);
    const yOf = (s) => T + (s - lo) / (hi - lo) * (base - 12 - T);
    const y = (ms) => ms > cap ? base - 4 : yOf(ms / 1000);

    let svg = '<svg class="posg" viewBox="0 0 ' + W + ' ' + H + '" role="img" aria-label="Each driver\\u2019s time for every lap">';
    const count = Math.round((hi - lo) / step);
    for (let i = 0; i <= count; i++) {
      const s = lo + i * step;
      svg += '<line class="grid" x1="' + L + '" x2="' + (W - R) + '" y1="' + yOf(s).toFixed(1) + '" y2="' + yOf(s).toFixed(1) + '"/>'
        + '<text class="ax" x="' + (L - 10) + '" y="' + (yOf(s) + 4).toFixed(1) + '" text-anchor="end">' + s.toFixed(places) + '</text>';
    }
    svg += '<line class="axl" x1="' + L + '" x2="' + L + '" y1="' + (T - 6) + '" y2="' + base + '"/>'
      + '<line class="axl" x1="' + L + '" x2="' + (W - R) + '" y1="' + base + '" y2="' + base + '"/>';
    const span = last - first;
    const xstep = [1, 2, 5, 10, 20, 50].find((s) => s * (W - L - R) / Math.max(1, span) >= 30) || 100;
    for (let l = first; l <= last; l++) {
      if (l !== first && l !== last && l % xstep !== 0) continue;
      if (l === last && l !== first && l % xstep !== 0 && (last - Math.floor(last / xstep) * xstep) * (W - L - R) / Math.max(1, span) < 24) continue;
      svg += '<text class="ax" x="' + x(l).toFixed(1) + '" y="' + (base + 18) + '" text-anchor="middle">' + l + '</text>';
    }
    svg += '<text class="axt" x="' + ((L + W - R) / 2).toFixed(1) + '" y="' + (H - 4) + '" text-anchor="middle">Lap</text>'
      + '<text class="axt" text-anchor="middle" transform="translate(14 ' + ((T + base) / 2).toFixed(1) + ') rotate(-90)">Lap time (s)</text>';

    // Last place first, so the leader's line is drawn on top; each
    // driver's best lap filled in.
    lines.slice().reverse().forEach((line) => {
      if (line.laps.length === 0) return;
      const colour = COLOURS[line.c % COLOURS.length];
      const best = Math.min.apply(null, line.laps);
      const path = line.laps.map((ms, i) => x(i + 2).toFixed(1) + ',' + y(ms).toFixed(1)).join(' ');
      svg += '<g style="--c:' + colour + '"><polyline points="' + path + '"/>'
        + line.laps.map((ms, i) => '<circle' + (ms === best ? ' class="now" r="5"' : ' r="3"') + ' cx="' + x(i + 2).toFixed(1) + '" cy="' + y(ms).toFixed(1) + '"/>').join('')
        + '</g>';
    });
    svg += '</svg>';

    const key = '<ul class="posk">' + lines.filter((line) => line.laps.length > 0).map((line) =>
      '<li><span class="sw" style="--c:' + COLOURS[line.c % COLOURS.length] + '"></span>' + esc(line.k)
      + ' <b>' + (Math.min.apply(null, line.laps) / 1000).toFixed(3) + '</b></li>').join('') + '</ul>';
    const capped = sorted[sorted.length - 1] > cap
      ? '<p class="note">Higher is quicker; the filled dot is each driver\\u2019s best. Laps over ' + (cap / 1000).toFixed(1) + 's sit on the bottom line.</p>'
      : '<p class="note">Higher is quicker; the filled dot is each driver\\u2019s best.</p>';
    const html = svg + key + capped;
    if (tout.innerHTML !== html) tout.innerHTML = html;
  }

  function draw(rows) {
    drawPos(rows);
    drawTimes(rows);
  }

  // The colour a driver has in these charts, for the track map's dots.
  function colourOf(name) {
    const d = own(name);
    return d ? COLOURS[d.c % COLOURS.length] : '#9E8AC7';
  }

  return { take: take, draw: draw, hide: hide, colourOf: colourOf };
})();

// --- The live track map (4 Nov 2026, Asher: "the live track map should
// be on the live tab") --------------------------------------------------
// The laptop's own map, as its Big Screen and the club Wi-Fi pages draw it:
// the layout's line from the start-finish round, the split loops on it,
// and a dot per car where the laptop works out it is - its last crossing
// of the line or a split, and its usual lap. Between the once-a-second
// frames each dot carries on at its own pace (rate, laps a second), held
// short of the next loop it has not crossed yet (cap), as the Wi-Fi page's
// do; a car well overdue sits still and is marked. Each car comes by its
// row's tag, never its transponder, so the dot is named from the board:
// numbered by place and in the colour its lines have in the charts below.
//
// Drawn only while a race is on and the layout has a plan; the frame
// carries no map otherwise, and the card goes.
const liveMap = (function () {
  const box = document.getElementById('livemap');
  const out = document.getElementById('lmapbody');
  let shape = '';
  let pts = [];
  let cum = [];
  let total = 0;
  let cars = [];
  let at = 0;
  let timer = 0;
  let base = '';
  let frame = '';
  let toScreen = null;

  function hide() {
    if (box) box.hidden = true;
    if (timer) { clearInterval(timer); timer = 0; }
    cars = [];
  }

  function pointAt(f) {
    if (pts.length < 2 || total <= 0) return pts[0] || [0, 0];
    const want = ((f % 1) + 1) % 1 * total;
    let i = 1;
    while (i < cum.length - 1 && cum[i] < want) i++;
    const a = pts.at(i - 1), b = pts.at(i);
    const span = cum[i] - cum[i - 1];
    const t = span > 0 ? (want - cum[i - 1]) / span : 0;
    return [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t];
  }

  function build(raw, splits) {
    pts = raw;
    cum = [0];
    for (let i = 1; i < pts.length; i++) {
      const a = pts.at(i - 1), b = pts.at(i);
      cum.push(cum[i - 1] + Math.hypot(b[0] - a[0], b[1] - a[1]));
    }
    total = cum[cum.length - 1];
    const xs = pts.map((p) => p[0]), ys = pts.map((p) => p[1]);
    const minX = Math.min.apply(null, xs), maxX = Math.max.apply(null, xs);
    const minY = Math.min.apply(null, ys), maxY = Math.max.apply(null, ys);
    const W = 600, pad = 28;
    const scale = (W - 2 * pad) / Math.max(1e-6, maxX - minX);
    const H = Math.max(160, Math.min(520, Math.round((maxY - minY) * scale + 2 * pad)));
    const s = Math.min(scale, (H - 2 * pad) / Math.max(1e-6, maxY - minY));
    const ox = (W - (maxX - minX) * s) / 2, oy = (H - (maxY - minY) * s) / 2;
    toScreen = (p) => [ox + (p[0] - minX) * s, oy + (p[1] - minY) * s];
    const d = pts.map((p, i) => { const q = toScreen(p); return (i === 0 ? 'M' : 'L') + q[0].toFixed(1) + ' ' + q[1].toFixed(1); }).join(' ');
    const start = toScreen(pts[0]);
    const ticks = (Array.isArray(splits) ? splits : []).filter((f) => typeof f === 'number' && f > 0 && f < 1)
      .map((f) => { const q = toScreen(pointAt(f)); return '<circle class="lm-split" r="4" cx="' + q[0].toFixed(1) + '" cy="' + q[1].toFixed(1) + '"/>'; }).join('');
    // The road, the line and the loops: drawn once a layout, the dots over them each tick.
    frame = '<svg class="lmap" viewBox="0 0 ' + W + ' ' + H + '" role="img" aria-label="Where each car is on the track">';
    base = '<path class="lm-edge" d="' + d + '"/><path class="lm-road" d="' + d + '"/>' + ticks
      + '<rect class="lm-line" x="' + (start[0] - 3).toFixed(1) + '" y="' + (start[1] - 10).toFixed(1) + '" width="6" height="20" rx="2"/>';
  }

  // The dots, at where each car has got to since the frame came.
  function tick() {
    if (!toScreen || !out) return;
    const secs = Math.max(0, (Date.now() - at) / 1000);
    const html = cars.slice().sort((a, b) => b.pos - a.pos).map((c) => {
      const f = c.stop ? c.f : Math.min(c.cap, c.f + c.rate * secs);
      const q = toScreen(pointAt(f));
      return '<g class="lm-car' + (c.stop ? ' stop' : '') + (c.me ? ' me' : '') + '" style="--c:' + c.colour + '" transform="translate(' + q[0].toFixed(1) + ' ' + q[1].toFixed(1) + ')">'
        + '<circle r="' + (c.me ? 13 : 11) + '"/><text y="4" text-anchor="middle">' + c.pos + '</text></g>';
    }).join('');
    out.innerHTML = frame + base + '<g class="lm-cars">' + html + '</g></svg>'
      + '<p class="note">Where each car is, worked out from its last crossing of the line or a split. The number is its place.</p>';
  }

  function take(map, rows, colourOf) {
    if (!box || !out || !map || typeof map !== 'object' || !Array.isArray(map.pts)) { hide(); return; }
    const raw = map.pts.filter((p) => Array.isArray(p) && p.length === 2 && p.every((v) => typeof v === 'number' && isFinite(v)));
    if (raw.length < 3) { hide(); return; }
    const key = raw.length + ':' + raw[0].join(',') + ':' + raw.at(-1).join(',') + ':' + raw.at(Math.floor(raw.length / 2)).join(',');
    if (key !== shape) { shape = key; build(raw, map.splits); }
    box.hidden = false;
    const byTag = new Map();
    (Array.isArray(rows) ? rows : []).forEach((r) => { if (r && typeof r.tag === 'string' && r.tag !== '') byTag.set(r.tag, r); });
    cars = (Array.isArray(map.cars) ? map.cars : [])
      .filter((c) => c && typeof c.tag === 'string' && byTag.has(c.tag) && typeof c.f === 'number')
      .map((c) => {
        const row = byTag.get(c.tag);
        const name = String(row.name || '');
        return {
          pos: Math.max(1, Math.round(Number(c.pos) || 1)),
          f: c.f,
          rate: typeof c.rate === 'number' && isFinite(c.rate) ? c.rate : 0,
          cap: typeof c.cap === 'number' && isFinite(c.cap) ? c.cap : c.f,
          stop: c.stop === true,
          me: name !== '' && name === memory,
          colour: colourOf(name),
        };
      });
    at = Date.now();
    tick();
    if (!timer) timer = setInterval(tick, 100);
  }

  return { take: take, hide: hide };
})();

// A BOARD MADE FOR A PHONE (14 Nov 2026, driver phone plan item 4; mockup
// relay/mockups/live-phone-board.html). At 375 px the club's seven columns
// were 479 px in a 342 px box, and GAP and TREND - what a driver in the pits
// wants most - were off the edge. On a phone (under 480 px) the board keeps
// four: POS, DRIVER, the club's own gap column and LAST. A tap on a row
// opens the rest of it in place; "All columns" brings back the full table;
// the driver's own row sticks to the edge of the screen it is scrolling off.
// Which column is which is read from the club's own headings.
function boardRoles(columns) {
  const at = (re) => columns.findIndex((c) => re.test(String(c)));
  return {
    driver: at(/driver|name/i),
    gap: at(/^(gap|interval|behind)/i),
    last: at(/last/i),
    best: at(/best/i),
    laps: at(/^laps?$/i),
    trend: at(/trend/i),
  };
}
function boardKeeps(roles, i) {
  return i === 0 || i === roles.driver || i === roles.gap || i === roles.last;
}
// The right-most column a phone keeps, of n.
function boardLastKept(roles, n) {
  for (let i = n - 1; i >= 0; i--) if (boardKeeps(roles, i)) return i;
  return 0;
}
function rowName(row, roles) {
  if (row && typeof row.name === 'string' && row.name !== '') return row.name;
  const c = row && Array.isArray(row.cells) && roles.driver >= 0 ? row.cells[roles.driver] : null;
  return c && typeof c === 'object' ? String(c.text || '') : '';
}
function cellText(row, i) {
  const c = row && Array.isArray(row.cells) && i >= 0 ? row.cells[i] : null;
  return c && typeof c === 'object' ? String(c.text || '') : '';
}
// The row a tap opened (by driver), and whether every column is on show.
let boardOpen = '';
let boardAll = false;
let boardState = null;
// When the folded-away last race was published (see drawFolded), for a tap
// inside "See the last race" to draw it folded again.
let boardFoldAt = 0;

function drawBoard(state) {
  boardState = state;
  const columns = Array.isArray(state.columns) ? state.columns : [];
  const rows = Array.isArray(state.standings) ? state.standings : [];
  const roles = boardRoles(columns);
  const mine = typeof youName === 'function' ? youName(rows, roles) : '';
  const hiding = columns.some((c, i) => !boardKeeps(roles, i));
  const more = (r) => '<tr class="bmore"><td class="bmc" colspan="' + columns.length + '"><div class="bm">'
    + columns.map((c, i) => boardKeeps(roles, i) ? '' : '<span><b>' + esc(cellText(r, i) || '-') + '</b><i>' + esc(c) + '</i></span>').join('')
    + '</div></td></tr>';
  const html = '<div class="card' + (boardAll ? ' all' : '') + '"><table><thead><tr>' +
    columns.map((c, i) => '<th class="' + (i === 0 ? 'pos' : '') + (i === 0 || WORDY.test(c) ? '' : ' n') + (boardKeeps(roles, i) ? ' k' : '')
      + (boardKeeps(roles, i) && i === roles.driver ? ' kd' : '') + (boardKeeps(roles, i) && i === boardLastKept(roles, columns.length) ? ' kl' : '') + '">' + esc(c) + '</th>').join('') +
    '</tr></thead><tbody>' +
    rows.map((r) => {
      const name = rowName(r, roles);
      const open = name !== '' && name === boardOpen;
      return '<tr data-row="' + esc(name) + '"' + (name !== '' && name === mine ? ' class="me"' : '') + (hiding ? ' aria-expanded="' + open + '"' : '') + '>'
        + cells(r, columns, roles) + '</tr>' + (open && hiding ? more(r) : '');
    }).join('') +
    '</tbody></table></div>' +
    (hiding ? '<div class="ballc">' + (boardAll ? '<p class="bswipe">Scroll the board sideways for the rest.</p>' : '')
      + '<button type="button" class="linkish" data-all>' + (boardAll ? 'Fewer columns' : 'All columns') + '</button></div>' : '') +
    // WHAT THE * MEANS (7 Nov 2026, known issues): the laptop marks a lap
    // count that includes laps race control counted by hand ("12*"), and
    // says so with handCounted, so the board carries the same legend the
    // laptop's own pages and printouts do. The words are the relay's own,
    // never text off the frame.
    (state.handCounted === true ? '<p class="hint">* includes laps counted by hand</p>' : '');

  // The board redraws every second or two, and a fresh card starts
  // scrolled hard left - so a phone that had swiped over to the last
  // columns was thrown back to the start on the next read (3 Nov 2026).
  // Nothing is written that is already on screen, and a redraw that is
  // needed carries the sideways scroll across to the new card.
  const old = board.querySelector ? board.querySelector('.card') : null;
  if (old && html === boardHtml) return;
  const left = old ? old.scrollLeft : 0;
  board.innerHTML = html;
  boardHtml = html;
  const card = left && board.querySelector ? board.querySelector('.card') : null;
  if (card) card.scrollLeft = left;
}

// YOUR CARD ON LIVE (14 Nov 2026, driver phone plan item 4). Above the
// board, for the driver this phone follows - or, with nobody followed, the
// driver signed in on Me: a big position, the gap to the car ahead and the
// car behind with their names, a line spacing the three by their gaps, and
// last, best, laps and trend. The flag card's one line about the followed
// driver (closing, losing, what they need a lap) moved in here. "You" when
// it is the driver signed in on this phone; "Following" for anybody else,
// so being a driver and following one never look the same (item 2).
const you = document.getElementById('you');
let youSaid = '';
let youSaidAt = 0;

function youSignedIn() {
  try {
    const code = meCode();
    const d = code ? meDrivers().find((x) => x.c === code) : null;
    return d && d.n ? d.n : '';
  } catch (e) { return ''; }
}
// THE BOARD'S NAME FOR THE DRIVER SIGNED IN (bug hunt 20 #1). Their night
// carries their full name ("Ella Smith") and the board the club's short one
// ("Ella S", "Ella Sm" beside an "Ella Stone" - RelayPublisher.DisplayNames
// cuts the last word to the letters that keep the field apart), so the two
// never matched and the card hid. A row is theirs when it is the full name,
// or the full name with its last word cut short; the full name wins over a
// short one, and two short ones that could both be them are nobody.
function youIsSignedIn(name) {
  const full = youSignedIn();
  if (!full || !name) return false;
  if (name === full) return true;
  const parts = full.split(/\\s+/);
  if (parts.length < 2) return false;
  const head = parts.slice(0, -1).join(' ') + ' ';
  const cut = name.slice(head.length);
  return name.indexOf(head) === 0 && cut !== '' && parts[parts.length - 1].indexOf(cut) === 0;
}
function youBoardName(rows, roles) {
  const names = (Array.isArray(rows) ? rows : []).map((r) => rowName(r, roles)).filter((n) => youIsSignedIn(n));
  const full = youSignedIn();
  if (names.indexOf(full) >= 0) return full;
  return names.length === 1 ? names[0] : '';
}
function youName(rows, roles) {
  return memory || youBoardName(rows, roles);
}
function youHide() {
  if (!you) return;
  try { document.body.classList.remove('has-you'); } catch (e) { /* no page */ }
  you.hidden = true;
  you.innerHTML = '';
}
// The gap from this car to the one ahead (or the next car to this one):
// the board's own figure when it has one (row.ahead, an Interval column),
// else worked out from the two cars' Gap to P1 - a club showing Gap to P1
// still gets both gaps on the card. Laps (+1L) stay laps.
function youGap(state, row, pos, aheadRow) {
  const text = lbGapText(state, row, pos);
  const secs = lbGapSecs(text);
  if (text !== '' && (secs !== null || /L/i.test(text))) return { text: text, secs: secs };
  const columns = Array.isArray(state.columns) ? state.columns : [];
  const at = columns.findIndex((c) => /^gap/i.test(String(c)));
  if (at < 0 || !aheadRow) return { text: text, secs: secs };
  const mine = cellText(row, at);
  const theirs = cellText(aheadRow, at);
  if (/L/i.test(mine) && !/L/i.test(theirs)) return { text: mine, secs: null };
  const m = lbGapSecs(mine);
  const t = pos === 2 ? 0 : lbGapSecs(theirs);
  if (m === null || t === null) return { text: text, secs: secs };
  const d = Math.max(0, m - t);
  return { text: '+' + d.toFixed(2), secs: d };
}
// A FOLLOWED DRIVER WHO ISN'T IN THIS RACE (19 Nov 2026, driver phone plan
// item 4 step 1): the card says their next race and when, from the public
// running order - the line-ups and the laptop's "about 20:42" - so it knows
// nothing the Schedule page doesn't. Read every 30 s at most, and only
// while somebody is followed and not on this board. Nothing for a club
// that doesn't publish line-ups.
let youProg = null;
let youProgAt = 0;
let youProgAsking = false;
let youLast = null;
function youReadProg() {
  if (youProgAsking || Date.now() - youProgAt < 30000) return;
  youProgAsking = true;
  grab('/snapshot/programme').then((a) => {
    if (a && !a.missing && a.body) youProg = { doc: a.body.body || null, at: typeof a.body.publishedAt === 'string' ? a.body.publishedAt : '' };
    else if (a && a.missing && a.status === 404) youProg = null;
  }).catch(() => {}).then(() => {
    youProgAsking = false;
    youProgAt = Date.now();
    if (youLast) drawYou(youLast[0], youLast[1], youLast[2]);
  });
}
function youElsewhere(who) {
  const doc = youProg && youProg.doc;
  if (!doc || !doc.lineups || !who) return null;
  if (doc.event && doc.event.startedUtc && !hcDayIsTonight(doc, youProg.at)) return null;
  let away = 0;
  for (const l of Array.isArray(doc.lines) ? doc.lines : []) {
    if (!l || (l.status !== 'running' && l.status !== 'next' && l.status !== 'upcoming')) continue;
    if (Array.isArray(l.drivers) && l.drivers.some((n) => String(n) === who)) {
      const e = typeof l.estimate === 'string' ? l.estimate.trim() : '';
      return {
        title: [l.className, l.description].filter(Boolean).join(' - ') || 'Their next race',
        when: l.status === 'running' ? 'on track now' : /^about /.test(e) ? e : '',
        away: l.status === 'running' ? -1 : away,
      };
    }
    if (l.status !== 'running') away += 1;
  }
  return null;
}
function drawYouElsewhere(who, isYou) {
  const n = youElsewhere(who);
  if (!n) { youHide(); return; }
  const far = n.away < 0 ? '' : n.away === 0 ? 'up next' : n.away === 1 ? '1 race away' : n.away + ' races away';
  you.className = 'you elsewhere';
  you.innerHTML = '<div class="yw"><span class="chip' + (isYou ? '' : ' ghost') + '">' + (isYou ? 'You' : '\\u2606 Following') + '</span> <b>' + esc(who) + '</b>'
    + followShareButton(who, isYou ? 'Share my race' : 'Share') + '</div>'
    + '<div class="yx">' + (isYou ? 'You\\u2019re not in this race. Your next: ' : 'Not in this race. Next: ') + '<b>' + esc(n.title) + '</b>'
    + (n.when ? ', ' + esc(n.when) : '') + (far ? ' (' + esc(far) + ')' : '') + '</div>';
  you.hidden = false;
  try { document.body.classList.add('has-you'); } catch (e) { /* no page */ }
}

function drawYou(state, rows, stale) {
  if (!you) return;
  youLast = [state, rows, stale];
  const columns = Array.isArray(state.columns) ? state.columns : [];
  const roles = boardRoles(columns);
  const who = youName(rows, roles);
  const mine = who ? rows.filter((r) => rowName(r, roles) === who) : [];
  if (mine.length !== 1) {
    // Somebody followed by name and not on this board: their next race.
    if (mine.length === 0 && memory && who === memory) {
      youReadProg();
      drawYouElsewhere(who, youIsSignedIn(who));
      return;
    }
    youHide();
    return;
  }
  const row = mine[0];
  const pos = rows.indexOf(row) + 1;
  const ahead = pos > 1 ? rows[pos - 2] : null;
  const behind = rows[pos] || null;
  const gA = ahead ? youGap(state, row, pos, ahead) : null;
  const gB = behind ? youGap(state, behind, pos + 1, row) : null;
  const isYou = who !== '' && who === youBoardName(rows, roles);
  const gapWords = (g, tail) => !g ? '' : g.secs !== null ? g.secs.toFixed(2) + '<em>' + tail + '</em>' : esc(g.text.replace(/^\\+/, ''));
  const line = (name, g, cls, arrow, tail, none) => '<div class="yg ' + cls + '"><span class="ar" aria-hidden="true">' + arrow + '</span>'
    + '<span class="n">' + (name ? esc(name) : none) + '</span><span class="t">' + (g ? gapWords(g, tail) : esc(cls === 'ahead' ? 'Leading' : 'Last on road')) + '</span></div>';
  // The three dots spaced by their gaps, on a scale of the bigger gap.
  const a = gA && gA.secs !== null ? gA.secs : null;
  const b = gB && gB.secs !== null ? gB.secs : null;
  const scale = Math.max(a || 0, b || 0) * 1.2 || 1;
  const mid = !ahead ? 12 : !behind ? 88 : 50;
  const half = !ahead || !behind ? 76 : 44;
  let dots = '<span class="ydot me" style="left:' + mid + '%"></span>';
  if (ahead) { const x = mid - half * Math.min(1, a === null ? 1 : a / scale); dots += '<span class="ydot" style="left:' + x.toFixed(1) + '%"></span>'; }
  if (behind) { const x = mid + half * Math.min(1, b === null ? 1 : b / scale); dots += '<span class="ydot" style="left:' + x.toFixed(1) + '%"></span>'; }
  const stat = (i, label, cls) => '<div><b class="' + (cls || '') + '">' + esc(cellText(row, i) || '-') + '</b><span>' + label + '</span></div>';
  const left = lbToGo(state.countdown);
  const extra = state.state === 'Finished' ? '' : lbFollow(state, rows, left);
  you.className = 'you' + (stale ? ' stale' : '');
  you.innerHTML = '<div class="yw"><span class="chip' + (isYou ? '' : ' ghost') + '">' + (isYou ? 'You' : '\\u2606 Following') + '</span> <b>' + esc(who) + '</b>'
    // Send a link that follows them (overlay plan 7.1): the chip that has
    // Share is hidden while this card shows, so the card carries it.
    + followShareButton(who, isYou ? 'Share my race' : 'Share') + '</div>'
    + '<div class="ym"><div class="yp">P' + pos + '<small>of ' + rows.length + '</small></div><div class="ygs">'
    + line(ahead ? rowName(ahead, roles) : '', gA, 'ahead', '\\u25B2', 'to catch', 'Nobody ahead')
    + line(behind ? rowName(behind, roles) : '', gB, 'behind', '\\u25BC', 'clear', 'Nobody behind')
    + '</div></div>'
    + '<div class="yl" aria-hidden="true">' + dots + '</div>'
    + '<div class="ys">' + stat(roles.last, 'Last') + stat(roles.best, 'Best', 'best') + stat(roles.laps, 'Laps') + stat(roles.trend, 'Trend') + '</div>'
    + (extra ? '<div class="yx">' + extra.replace(/^<div class="lp-me">|<\\/div>$/g, '') + '</div>' : '')
    + '<p class="sr" aria-live="polite">' + esc(youSaid) + '</p>';
  you.hidden = false;
  // The Following chip says the same thing over the board: not while the card shows.
  try { document.body.classList.add('has-you'); } catch (e) { /* no page */ }
  // Said to a screen reader on a change, at most every ten seconds.
  const words = (isYou ? 'You\\u2019re ' : who + ' is ') + ordinalWord(pos)
    + (gA && gA.secs !== null && ahead ? ', ' + gA.secs.toFixed(2) + ' behind ' + rowName(ahead, roles) : pos === 1 ? ', leading' : '') + '.';
  if (words !== youSaid && Date.now() - youSaidAt > 10000) {
    youSaid = words;
    youSaidAt = Date.now();
    const sr = you.querySelector ? you.querySelector('.sr') : null;
    if (sr) sr.textContent = words;
  }
}
function ordinalWord(n) {
  const words = ['first', 'second', 'third', 'fourth', 'fifth', 'sixth', 'seventh', 'eighth', 'ninth', 'tenth'];
  return words[n - 1] || ('P' + n);
}

// A tap on a row opens the rest of it (a name tapped follows, as everywhere);
// All columns shows the club's whole table on the same card.
// WHY (15 Nov 2026, bug hunt 21 #24): a tap inside "See the last race" drew
// the plain board, so the next read found no folded box open and folded it
// shut. A folded board is drawn folded again, still open.
function boardRedraw() {
  if (!boardState) return;
  const fold = board.querySelector ? board.querySelector('details.lastrace') : null;
  if (fold) drawFolded(boardState, boardFoldAt); else drawBoard(boardState);
}
if (board && typeof board.addEventListener === 'function') {
  board.addEventListener('click', (e) => {
    const t = e.target;
    if (!t || typeof t.closest !== 'function' || t.closest('.nm')) return;
    if (t.closest('[data-all]')) {
      // ON THE CARD ITSELF (27 Nov 2026, Asher asked): All columns opened
      // a second window (a sheet over the board, 19 Nov) holding a copy of
      // the table - a step away from the race to see one more column. Now
      // the board's own card shows every column and scrolls sideways inside
      // itself (.card's overflow-x), its scroll kept across redraws, and
      // Fewer columns folds it back to four.
      boardAll = !boardAll;
      boardHtml = '';
      boardRedraw();
      return;
    }
    const tr = t.closest('tr[data-row]');
    if (!tr) return;
    const name = tr.getAttribute('data-row') || '';
    boardOpen = boardOpen === name ? '' : name;
    boardHtml = '';
    boardRedraw();
  });
}

// How long this page has been watching without a break, for settling Who
// wins? picks (2026-11-05, Bug hunt 11). The relay holds only the newest
// board, and a page hidden or closed reads nothing, so a phone locked from
// its pick until the next race was under way never saw the race it voted
// on finish - and the next race's finish settled the pick instead.
// watchingSince is when the reads last started again after a break of
// more than LOOK_GAP_MS (this phone's clock, as a pick's time is).
const LOOK_GAP_MS = 15000;
let lastLook = 0;
let watchingSince = 0;

// The leader's race so far, in ms: the flying laps (the start lap is not
// sent, so a little short of the race). 0 when there are none.
function raceMsOf(row) {
  const laps = row && Array.isArray(row.laps) ? row.laps.filter((v) => typeof v === 'number' && v > 0) : [];
  return laps.reduce((a, b) => a + b, 0);
}

// HOW OLD THE BOARD IS (14 Nov 2026, driver phone plan item 3). On 14 Nov
// at 12:27 PM Live still said "Chequered flag - Race over - 7:14 PM" from
// the night before: the relay keeps the last frame the laptop sent, and
// nothing here looked at how old it was. Now every frame is judged by its
// age, on the relay's clock:
//  - a race running, staged or counting down with no update for two
//    minutes: "Lost touch with the track", the board dimmed, never drawn
//    as live (the trust-over-chatter rule, on the screen);
//  - a race over, under twelve hours: as before, under "Race over", with
//    the day once it isn't today;
//  - a race over twelve hours or more (Asher's pick, 14 Nov 2026: "12
//    hours after", the same twelve hours the phone keeps the last race):
//    "Not racing", the last race's time, and its board folded away under
//    "See the last race".
// A copy shown because there is no signal and that was itself old says
// "Last seen - no update since": the phone may be what lost touch.
const LIVE_STATES = ['Staging', 'Countdown', 'Racing'];
const LOST_MS = 120000;

function ageOf(at) {
  if (!(at > 0)) return NaN;
  const now = relayClock();
  return (now === null ? Date.now() : now) - at;
}

// at: when the laptop published this board. empty: what to say when there
// is no board, and no last race to keep up either. copy: drawn from this
// phone's copy with no signal.
function render(state, seen, at, empty, copy) {
  // A copy's laps are not news: only a fresh read is counted for speaking.
  if (!seen) lapTalk.take(state, at);
  const rows = Array.isArray(state.standings) ? state.standings : [];
  const running = String(state.state || 'Idle');
  const age = ageOf(at);
  if (board.classList) board.classList.toggle('stale', false);

  if (rows.length > 0 && running === 'Finished' && age >= LB_KEEP_MS) {
    youHide();
    drawFolded(state, at);
    return;
  }
  if (LIVE_STATES.includes(running) && age > LOST_MS) {
    drawBar(state, false, at, rows, copy ? 'old' : 'lost');
    if (!copy) hcCount('stale_live_shown');
    liveMap.hide();
    if (rows.length > 0) {
      drawBoard(state);
      drawYou(state, rows, true);
      if (board.classList) board.classList.toggle('stale', true);
      posChart.draw(rows);
    } else {
      youHide();
      board.innerHTML = '<p class="note">No update from the track since ' + esc(whenSaid(at)) + '.</p>';
      boardHtml = '';
      posChart.hide();
    }
    return;
  }

  if (rows.length === 0) {
    // THE NEXT RACE UNDER WAY (4 Nov 2026, Asher: "it didn't show the
    // stages as they updated and at one point went back to race over").
    // The laptop empties the board when a race is staged and again at the
    // green (RaceControlSession.Stage, GreenFlag), so Staging, Countdown and
    // the first lap of Racing all come with nobody on the board. Each of
    // those is the new race: the card says which, and the last race's
    // board goes, rather than "Race over" over the old board until the
    // first car crosses the line.
    if (running === 'Staging' || running === 'Countdown' || running === 'Racing') {
      drawBar(state, false, 0, []);
      board.innerHTML = '<p class="note">' + (running === 'Racing'
        ? 'Green flag. The board fills as the cars cross the line.'
        : 'The cars are lining up. The board fills once the race is under way.') + '</p>';
      boardHtml = '';
      youHide();
      posChart.hide();
      // The track with nobody on it yet, once the green has gone.
      if (running === 'Racing') liveMap.take(state.map, [], posChart.colourOf); else liveMap.hide();
      return;
    }

    // Between races: the last one's board under "Race over".
    const kept = keptRace();
    liveMap.hide();
    // WHY (23 Nov 2026, bug hunt 24): any kept board was drawn as a finished
    // race, so a race reset part-way (Racing, then an empty Idle board) showed
    // on every phone as "Chequered flag - Race over - Winner Sam P.", and the
    // followed driver's card still said what they needed "to catch by the
    // flag". Only a board the laptop called Finished is a result; one that
    // never got there stays up under "Not racing", with no winner and no
    // lap or leader read from it. Either way it is not a live race, so the
    // driver's card says nothing about catching anybody.
    const keptDone = !!kept && String(kept.state.state || '') === 'Finished';
    drawBar(state, keptDone, keptDone ? kept.at : 0, keptDone && Array.isArray(kept.state.standings) ? kept.state.standings : []);
    if (kept) {
      drawBoard(kept.state);
      drawYou(Object.assign({}, kept.state, { state: 'Finished' }), Array.isArray(kept.state.standings) ? kept.state.standings : [], false);
      posChart.draw(Array.isArray(kept.state.standings) ? kept.state.standings : []);
      return;
    }
    youHide();
    board.innerHTML = '<p class="note">' + (empty || 'Nobody is on track. The board fills as soon as a session starts.') + '</p>';
    boardHtml = '';
    posChart.hide();
    return;
  }

  const over = running === 'Finished';
  // A finished race settles this phone's Who wins? picks (4 Nov 2026).
  if (over && rows[0] && typeof rows[0].name === 'string' && typeof picksSettle === 'function') picksSettle(rows[0].name, at || Date.now(), raceMsOf(rows[0]), watchingSince);
  drawBar(state, over, at, rows);
  keepRace(state, at || Date.now());
  posChart.take(rows);
  drawBoard(state);
  drawYou(state, rows, false);
  posChart.draw(rows);
  if (over) liveMap.hide(); else liveMap.take(state.map, rows, posChart.colourOf);
}

// Twelve hours after the last race (see HOW OLD THE BOARD IS): not racing,
// when the last race was, and its board one tap away rather than on top.
function drawFolded(state, at) {
  boardFoldAt = at;
  bar.className = 'flagbar f-none';
  const counting = nextStartWords(state.nextStart, nextStartNow(), nextStartAt);
  const next = state.onDeck ? '<span class="ondeck">Next up: <b>' + esc(state.onDeck) + '</b></span>' : '';
  bar.innerHTML = '<div class="lp-top"><span class="lp-id"><span class="kick"><i></i>Race control</span>'
    + '<span class="state">Not racing</span></span></div>'
    + '<div class="lp-foot"><span>' + (counting ? '<b id="nextin">' + esc(counting) + '</b> \\u00B7 ' : '')
    + 'Last race: ' + esc(whenSaid(at)) + '</span>' + next + '</div>';
  liveMap.hide();
  posChart.hide();
  const open = board.querySelector ? board.querySelector('details.lastrace') : null;
  const wasOpen = !!(open && open.open);
  drawBoard(state);
  const inner = board.innerHTML;
  board.innerHTML = '<details class="lastrace"' + (wasOpen ? ' open' : '') + '><summary>See the last race</summary>' + inner + '</details>';
  boardHtml = '';
}

// Shows or hides the broadcast bug (see load).
function onAir(on) {
  const body = document.body;
  if (body && body.classList) body.classList.toggle('on-air', !!on);
}

async function load() {
  // Given up on after five seconds: read() holds the next one back until
  // this one answers, so one that never did would stop the board for good.
  const answer = await grab('/snapshot/state', 5000).catch(() => null);

  // Only a 404 is "nothing published" (6 Nov 2026): a 503 from the relay
  // or a 502 from the proxy during a deploy turned a running race into
  // Race over on every phone watching it.
  if (answer === null || (answer.missing && answer.status !== 404)) {
    // Nothing on this phone to show instead (see NO SIGNAL): say so plainly.
    board.innerHTML = '<p class="note bad">' + esc(offlineNote(0, answer === null ? 'net' : 'busy')) + '</p>';
    boardHtml = '';
    return;
  }

  // A read that answered: still watching, or watching again after a break.
  // A copy from this phone's own storage (no signal) is not watching
  // (Bug hunt 18): the gap has to show, or a pick made before the outage
  // is settled against a race that ran during it.
  if (answer.stale !== true) {
    const looked = Date.now();
    if (lastLook === 0 || looked - lastLook > LOOK_GAP_MS) watchingSince = looked;
    lastLook = looked;
  }

  if (answer.missing) {
    render({}, true, 0, 'No race has been published yet.');
    onAir(false);
    lapTalk.show();
    touched();
    return;
  }

  const state = answer.body.body || {};
  const at = Date.parse(answer.body.publishedAt);
  nextStart = state.nextStart && typeof state.nextStart === 'object' ? state.nextStart : null;
  nextStartAt = isFinite(at) ? at : 0;
  render(state, answer.seen === true, isFinite(at) ? at : 0, undefined, answer.stale === true);

  // The broadcast bug in the corner (30 Oct 2026, relay branding) while a
  // race is staged, counting down or running - the same reading, and the
  // same two minutes before a laptop that went quiet stops counting, as
  // the red dot the other pages put on the Live tab.
  // WHY (23 Nov 2026, bug hunt 24): on the relay's clock, as render() just
  // judged the same board - the phone's own clock left a fast phone with no
  // on-air mark, and so no hold on the reload prompt, mid-race.
  const fresh = hcRelayAge(at) < 120000;
  onAir(fresh && ['Staging', 'Countdown', 'Racing'].includes(String(state.state)));
  touched();
}

// Two seconds against the app's one: fast enough that the board is never
// more than a lap behind, slow enough that a field of phones does not
// hammer a small server. Every second while lap times are being read out
// (29 Oct 2026), so a lap is said about as soon as the laptop has sent it.
// One read at a time, so an answer that comes back late cannot draw over
// a newer one or have a lap said twice.
let reading = false;
let beat = 0;

async function read() {
  if (reading) return;
  reading = true;
  try { await load(); } finally { reading = false; }
}

// A race on, or Listen on: no "Updated - tap to reload" until it's over
// (see THE PAGES AFTER A DEPLOY).
window.hcBusy = () => document.body.classList.contains('on-air')
  || (typeof window.hcListening === 'function' && window.hcListening() === true);

readFirst(read);
setInterval(() => {
  beat += 1;
  if (!document.hidden && (lapTalk.talking() || beat % 2 === 0)) read();
}, 1000);
document.addEventListener('visibilitychange', () => { if (!document.hidden) read(); });
`;

/**
 * Listening along from home.
 *
 * ONLY WHERE THE CLUB HAS TURNED IT ON. A Listen button for a club that
 * has not is a button that answers nothing, so the control is not drawn at
 * all rather than drawn and disabled.
 *
 * A BUTTON RATHER THAN AUTOPLAY, and that is not only because browsers
 * refuse to start audio without somebody pressing something. It is the
 * honest shape: a page that starts talking at whoever opens it is a page
 * people close.
 */
function listenControl(listening: boolean): string {
  if (!listening) {
    return "";
  }

  return '<div class="card" id="listen">'
    + '<button type="button" id="listenbtn" class="btn">Listen live</button>'
    + '<p class="note" id="listennote">Press Listen Live to hear the broadcast.</p>'
    + "</div>";
}

/**
 * The longest message, matching NOTE_MAX_CHARS on the relay and
 * ClubNotes.MostChars on the laptop. If one moves, all three have to.
 */
const NOTE_MOST_CHARS = 200;

/** And the longest name, matching NOTE_MAX_NAME and ClubNote.From's 40. */
const NOTE_MOST_NAME = 40;

/**
 * MESSAGE THE ANNOUNCER (2 Nov 2026, docs audit). The app's "Take them
 * from the club's own web page" had a route on this relay (notes/send) and
 * no page that called it, so ticking it did nothing anybody could see.
 * This is the laptop's own /shoutout page on Live, in the same words.
 *
 * ONLY WHERE THE CLUB HAS TURNED IT ON, for the reason Listen gives: a
 * form for a club that has not is a form that sends into nothing.
 *
 * Nothing it sends is said until the race director approves it on the
 * laptop, and the card says so - see NOTES_CHANNEL on the relay.
 */
function noteControl(notes: boolean): string {
  if (!notes) {
    return "";
  }

  return '<div class="card shout" id="shout">'
    + "<h3>Message the announcer</h3>"
    + '<p class="note">A birthday, a dedication, somebody&rsquo;s first race, the raffle closing - whatever the '
    + "announcer would not otherwise know. Keep it short and it may get read out between races.</p>"
    + `<textarea id="shouttext" maxlength="${NOTE_MOST_CHARS}" aria-label="Your message" `
    + 'placeholder="It&rsquo;s Jack&rsquo;s first race since his operation - good to have him back"></textarea>'
    + '<p class="left" id="shoutleft"></p>'
    + `<input id="shoutwho" maxlength="${NOTE_MOST_NAME}" aria-label="Your name" placeholder="Your name (optional)" autocomplete="name">`
    + '<button type="button" class="go" id="shoutsend">Send it</button>'
    + '<p class="said" id="shoutsaid" role="status"></p>'
    + '<p class="note">The race director reads every message before the announcer says anything, so this is not '
    + "a promise that it goes out - and nothing you send here reaches the timing or the results.</p>"
    + "</div>";
}

const NOTE_JS = `
(function () {
  const text = document.getElementById('shouttext');
  const who = document.getElementById('shoutwho');
  const send = document.getElementById('shoutsend');
  const said = document.getElementById('shoutsaid');
  const left = document.getElementById('shoutleft');

  if (!text || !who || !send || !said || !left) {
    return;
  }

  const MOST = ${NOTE_MOST_CHARS};

  function count() {
    left.textContent = (MOST - text.value.length) + ' left';
  }

  text.addEventListener('input', count);
  count();

  send.addEventListener('click', async () => {
    const message = text.value.trim();

    if (!message) {
      said.textContent = 'Type something first.';
      return;
    }

    send.disabled = true;
    said.textContent = 'Sending\\u2026';

    let r = null;
    let d = {};

    try {
      r = await fetch('/api/v1/c/' + encodeURIComponent(CLUB) + '/notes/send', {
        method: 'POST',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify({ m: message, n: who.value.trim() }),
        cache: 'no-store',
      });
      d = await r.json().catch(() => ({}));
    } catch (e) {
      said.textContent = 'Could not reach the relay.';
      send.disabled = false;
      return;
    }

    send.disabled = false;

    if (r.ok && d && d.ok) {
      said.textContent = 'Sent to the race director. Thanks!';
      text.value = '';
      count();
      return;
    }

    // 404 is the club having switched this off since the page was drawn.
    said.textContent = r.status === 404
      ? 'Messages to the announcer aren\\u2019t being taken right now.'
      : (d && typeof d.error === 'string' && d.error) || 'Could not send that.';
  });
})();
`;

/**
 * WHO WINS? (2 Nov 2026, docs audit). The room's vote from the club's own
 * page - the laptop's /vote page on Live, for the same reason as the note
 * form above: "Let the club's own web page vote" had routes on this relay
 * and no page that used them.
 *
 * Drawn for a club that has the vote switched on, and HIDDEN until a vote
 * is open: the page asks for the ballot every five seconds, as the
 * laptop's own page does, so a phone left on Live through two races is
 * never offering the wrong grid and a closed vote stops taking taps.
 *
 * NO TALLY, as on the laptop's page: the ballot route sends none. The
 * relay does not say who this phone picked either, so the page remembers
 * its own pick for as long as it shows the same ballot.
 */
function voteControl(vote: boolean): string {
  if (!vote) {
    return "";
  }

  return '<div class="card vote" id="vote" hidden>'
    + '<h3 id="votehead">Who wins?</h3>'
    + '<p class="race" id="voterace"></p>'
    + '<div id="votelist"></div>'
    + '<p class="said" id="votesaid" role="status"></p>'
    + '<p class="note" id="votenote">Tap a name. You can change your mind while voting is open, and the announcer says what '
    + "the room reckoned after the race - it never says who you picked. Nothing you tap here reaches the timing "
    + "or the results.</p>"
    + "</div>";
}

const VOTE_JS = `
// THE WHO WINS? RECORD (4 Nov 2026, from the relay roadmap Asher asked to
// have built): this phone's picks and how many came right - the season
// table a prediction game needs, for the one person who can see it. Kept
// on this phone only, as the vote itself is anonymous. Voting is only ever
// open for the race about to run, so a pick belongs to the first race to
// finish after it - but it is settled right or wrong only when this page
// can tell it saw that race finish (it kept watching since the pick, or the
// finish came too soon for another whole race to have run first). Otherwise
// it is marked 'missed' and counts neither way (5 Nov 2026, Bug hunt 11
// review; see picksSettle).
const PICKS_KEY = 'hg-picks-' + CLUB;

function picksRead() {
  try {
    const list = JSON.parse(localStorage.getItem(PICKS_KEY) || '[]');
    return Array.isArray(list) ? list.filter((x) => x && typeof x.name === 'string' && typeof x.at === 'number').slice(-60) : [];
  } catch (e) { return []; }
}

function picksWrite(list) {
  try { localStorage.setItem(PICKS_KEY, JSON.stringify(list.slice(-60))); } catch (e) { /* this visit only */ }
}

// A pick just made: one per race, the latest standing.
function picksAdd(race, name) {
  const list = picksRead().filter((x) => !(x.right === null && x.race === race));
  list.push({ race: race, name: name, at: Date.now(), right: null, over: picksOver });
  picksWrite(list);
}

// The finished race last seen on the board: its winner and how long they
// ran. A pick made with that board still up is for the race after it, and
// the laptop sends the same board again, newly stamped, whenever the
// next-race countdown changes - which settled the pick against the race
// before its own (Bug hunt 17). '' when no finish has been seen, or it came
// without lap times to tell it from another by.
let picksOver = '';

// A race has finished at finishedAt with winner first: settle the picks waiting for it.
//
// Only a race this page can tell was the pick's (2026-11-05, Bug hunt 11):
// the first finish it saw after a pick was taken as the pick's race, but a
// phone locked from its vote until the next race was running never saw
// the voted race finish, and the next one's settled the pick - often as
// wrong. raceMs is how long the finished race ran, watchingSince when this
// page last started reading again after a break (left out: it never
// stopped). A pick is settled when the page has watched since it was made,
// or when the finish came too soon after it for another whole race to have
// run first. Otherwise its race may have finished unseen: it is put aside
// as missed, and counts neither way.
function picksSettle(winner, finishedAt, raceMs, watchingSince) {
  const list = picksRead();
  let changed = false;
  picksOver = typeof raceMs === 'number' && raceMs > 0 ? winner + '|' + raceMs : '';
  for (const x of list) {
    // Not the finish that was already up when the pick was made.
    if (picksOver !== '' && x.over === picksOver) continue;
    if (x.right === null && finishedAt > x.at && finishedAt - x.at < 3 * 3600000) {
      const watched = typeof watchingSince !== 'number' || watchingSince <= x.at;
      const soon = typeof raceMs === 'number' && raceMs > 0 && finishedAt - x.at < 2 * raceMs;
      x.right = watched || soon ? x.name === winner : 'missed';
      changed = true;
    }
  }
  if (changed) picksWrite(list);
}

function picksWords() {
  const done = picksRead().filter((x) => x.right === true || x.right === false);
  if (done.length === 0) return '';
  const right = done.filter((x) => x.right).length;
  return 'Your picks: ' + right + ' of ' + done.length + ' right';
}

(function () {
  const box = document.getElementById('vote');
  const race = document.getElementById('voterace');
  const list = document.getElementById('votelist');
  const said = document.getElementById('votesaid');

  if (!box || !race || !list || !said) {
    return;
  }

  const API = '/api/v1/c/' + encodeURIComponent(CLUB) + '/vote';

  // WHICH PHONE THIS IS (7 Nov 2026, bug hunt 14): a made-up id this phone
  // keeps and sends with its vote, so the relay counts two phones on the
  // venue's one Wi-Fi address as two voters rather than one. It says
  // nothing about the phone - it is random, and the relay only ever keeps
  // it hashed with the race's own salt. One that cannot be kept is made
  // again for this visit, which is one voter for as long as the page is open.
  const VOTER_KEY = 'hg-voter-' + CLUB;
  let voterId = '';
  function voter() {
    if (voterId) return voterId;
    try { voterId = localStorage.getItem(VOTER_KEY) || ''; } catch (e) { voterId = ''; }
    if (!/^[A-Za-z0-9_-]{8,40}$/.test(voterId)) {
      let made = '';
      try {
        const bytes = new Uint8Array(12);
        crypto.getRandomValues(bytes);
        made = Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
      } catch (e) {
        made = Math.random().toString(36).slice(2) + Date.now().toString(36);
      }
      voterId = made.slice(0, 40);
      try { localStorage.setItem(VOTER_KEY, voterId); } catch (e) { /* this visit only */ }
    }
    return voterId;
  }

  // Which ballot is showing: the race and its grid. A new one is a new
  // race, and this phone has picked nobody in it yet. (The relay keeps
  // the laptop's own race id to itself; two classes' A-mains have the
  // same label but never the same grid.)
  let ballotKey = '';
  let mine = null;
  let mineName = '';
  let shown = null;
  // A vote on anything the desk typed (15 Nov 2026, Asher: "set up a
  // custom vote on anything"): its question in place of "Who wins?", and
  // never on this phone's Who wins? record - it has no race to come right.
  let custom = false;

  function draw(d) {
    const drivers = Array.isArray(d.drivers) ? d.drivers.filter((one) => one
      && typeof one.id === 'string' && typeof one.name === 'string') : [];
    const key = String(d.race || '') + '|' + drivers.map((one) => one.id).join(',');

    if (key !== ballotKey) {
      ballotKey = key;
      mine = null;
      mineName = '';
      shown = null;
    }

    const open = d.open === true;

    // Only while a vote is open - or just closed on one this phone voted
    // in, so the pick it made does not vanish under its thumb.
    if (!open && mine === null) {
      box.hidden = true;
      shown = null;
      return;
    }

    box.hidden = false;
    race.textContent = d.race || 'Tonight';
    custom = d.custom === true;
    const head = document.getElementById('votehead');
    if (head) head.textContent = custom ? 'Room vote' : 'Who wins?';
    const note = document.getElementById('votenote');
    if (note) note.textContent = custom
      ? 'Tap your answer. You can change your mind while voting is open. Nobody is told who picked what, and nothing you tap here reaches the timing or the results.'
      : 'Tap a name. You can change your mind while voting is open, and the announcer says what the room reckoned after the race - it never says who you picked. Nothing you tap here reaches the timing or the results.';
    list.textContent = '';

    for (const one of drivers) {
      const b = document.createElement('button');
      b.type = 'button';
      b.className = 'pick' + (one.id === mine ? ' mine' : '');
      b.textContent = one.name;
      b.disabled = !open;
      b.addEventListener('click', () => cast(one.id, one.name));
      list.appendChild(b);
    }

    // Only rewritten when what it says has changed, so an error from the
    // last tap is not wiped by the next poll.
    const now = (open ? 'open' : 'closed') + '|' + (mine || '');
    if (now === shown) return;
    shown = now;

    const record = !custom && typeof picksWords === 'function' ? picksWords() : '';
    if (!open) said.textContent = 'Voting has closed. Your pick is in.' + (record ? ' ' + record + '.' : '');
    else if (mine) said.textContent = 'You have ' + mineName + (custom ? '.' : '. Good luck.') + (record ? ' ' + record + '.' : '');
    else said.textContent = (custom ? 'Tap your answer.' : 'Tap who you reckon wins.') + (record ? ' ' + record + ' so far.' : '');
  }

  async function ballot() {
    let r = null;

    try {
      r = await fetch(API + '/ballot', { cache: 'no-store' });
    } catch (e) {
      return;
    }

    // Switched off since the page was drawn.
    if (r.status === 404) {
      box.hidden = true;
      ballotKey = '';
      mine = null;
      shown = null;
      return;
    }

    // Busy or broken keeps what is on screen.
    if (!r.ok) return;

    const d = await r.json().catch(() => null);
    if (d && d.ok) draw(d);
  }

  async function cast(id, name) {
    said.textContent = 'Sending\\u2026';

    let r = null;
    let d = {};

    try {
      r = await fetch(API + '/send', {
        method: 'POST',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify({ d: id, p: voter() }),
        cache: 'no-store',
      });
      d = await r.json().catch(() => ({}));
    } catch (e) {
      said.textContent = 'Could not reach the relay.';
      return;
    }

    if (r.ok && d && d.ok) {
      mine = id;
      mineName = name;
      shown = null;
      if (!custom && typeof picksAdd === 'function') picksAdd(race.textContent || '', name);
      ballot();
      return;
    }

    said.textContent = (d && typeof d.error === 'string' && d.error) || 'Could not send that.';

    // Closed or moved on while it was being tapped: show what is true now.
    if (r.status === 409 || r.status === 404) {
      shown = null;
      ballot();
    }
  }

  ballot();
  setInterval(() => { if (!document.hidden) ballot(); }, 5000);
  document.addEventListener('visibilitychange', () => { if (!document.hidden) ballot(); });
})();
`;

/**
 * Lap times in my ear (29 Oct 2026, asked for by Asher: the coach page's
 * "Say my lap time" on the relay, so a driver hears their laps on any
 * connection). Drawn for every club: it reads the public board the page
 * already reads and talks with the phone's own voice, so it costs the club
 * nothing and shows nothing new. The page hides it on a phone that cannot
 * speak, and leaves only the note until somebody is followed.
 */
function lapTalkControl(): string {
  return '<div class="card ears" id="laptalk">'
    + '<button type="button" id="lapbtn" class="btn" aria-pressed="false" hidden>Lap times in my ear: off</button>'
    + '<div id="lapsayrow" hidden></div>'
    + '<p class="note" id="lapnote">Tap a driver&rsquo;s name on the board to follow them, then your phone can read out each of their laps.</p>'
    + "</div>";
}

/**
 * The announcer's words as text (22 Oct 2026, driver experience, RP2) -
 * for somebody who cannot hear the PA, or is somewhere they cannot play
 * sound. Drawn for every club, unlike Listen: the relay page cannot know
 * whether the laptop has captions switched on, so the view says so itself
 * when there is nothing to show. Nothing is fetched until it is pressed.
 * aria-pressed says whether it is on; the lines go into a polite live
 * region, so a screen reader reads each new line once, as it arrives.
 */
function captionsControl(): string {
  return '<div class="card caps" id="captions">'
    + '<button type="button" id="capbtn" class="btn" aria-pressed="false" aria-controls="caplines">Captions</button>'
    + '<p class="note" id="capnote">The announcer&rsquo;s words as text. No sound needed.</p>'
    + '<div id="caplines" class="lines" role="log" aria-live="polite" aria-label="Captions" hidden></div>'
    + "</div>";
}

/**
 * The captions view's script. Its own closure, beside LISTEN_JS and never
 * touching it: captions and listening are separate presses, and either
 * works without the other.
 *
 * ONLY NEW LINES ARE ADDED, never the whole list redrawn: the region is
 * aria-live, and rebuilding it every two seconds would have a screen
 * reader start the last six lines again on every poll. A highest line
 * number lower than the one already drawn is the laptop starting its
 * count again (a restart), and starts the view afresh.
 */
const CAPTIONS_JS = `
(function () {
  const btn = document.getElementById('capbtn');
  const box = document.getElementById('caplines');
  const note = document.getElementById('capnote');

  if (!btn || !box || !note) {
    return;
  }

  const SHOWN = 6;
  const EVERY_MS = 2000;
  const INTRO = 'The announcer\\u2019s words as text. No sound needed.';
  const NONE = 'No captions just now. They show here as the announcer speaks, when the club has them switched on.';

  let on = false;
  let timer = 0;
  let busy = false;
  let last = 0;

  // Moved on by every press, so a read still on its way when Captions is
  // turned off cannot draw lines into a view that has been closed.
  let turn = 0;

  function clear() {
    box.textContent = '';
    last = 0;
  }

  function drawLines(list) {
    const good = (Array.isArray(list) ? list : [])
      .filter((l) => l && typeof l === 'object' && typeof l.t === 'string' && l.t.trim() !== ''
        && typeof l.n === 'number' && Number.isFinite(l.n))
      .sort((a, b) => a.n - b.n)
      .slice(-SHOWN);

    if (good.length === 0) {
      clear();
      note.textContent = NONE;
      return;
    }

    const top = good[good.length - 1].n;
    if (top < last) clear();

    for (const l of good) {
      if (l.n <= last) continue;
      const p = document.createElement('p');
      p.textContent = l.t.trim().slice(0, 300);
      box.appendChild(p);
    }

    while (box.children.length > SHOWN) box.children[0].remove();

    last = Math.max(last, top);
    note.textContent = 'The announcer\\u2019s words as text, every couple of seconds. No sound needed.';
    touched();
  }

  async function sweep() {
    if (!on || busy) return;

    busy = true;
    const mine = turn;
    // Given up on after ten seconds: busy holds the next read back until
    // this one answers, so one that never did stopped the captions for good.
    const answer = await grab('/snapshot/captions', 10000).catch(() => null);
    busy = false;

    if (!on || mine !== turn) return;

    if (answer === null) {
      note.textContent = 'Can’t reach the club’s live pages right now. This keeps trying.';
      return;
    }

    // Never published is the same as nothing to say. Anything else that
    // is not an answer - too many requests, a relay starting up - keeps
    // what is on screen and tries again.
    if (answer.missing) {
      if (answer.status === 404) drawLines([]);
      else note.textContent = 'The club’s live pages are busy. This keeps trying.';
      return;
    }

    const doc = answer.body && typeof answer.body.body === 'object' && answer.body.body !== null ? answer.body.body : null;
    drawLines(doc ? doc.lines : []);
  }

  function loop() {
    clearTimeout(timer);
    timer = setTimeout(() => {
      if (!on) return;
      if (!document.hidden) sweep();
      loop();
    }, EVERY_MS);
  }

  btn.addEventListener('click', () => {
    on = !on;
    turn++;
    btn.setAttribute('aria-pressed', on ? 'true' : 'false');

    if (on) {
      box.hidden = false;
      note.textContent = 'Loading captions\\u2026';
      sweep();
      loop();
    } else {
      clearTimeout(timer);
      clear();
      box.hidden = true;
      note.textContent = INTRO;
    }
  });

  document.addEventListener('visibilitychange', () => {
    if (on && !document.hidden) sweep();
  });
})();
`;

/**
 * OUR SPONSORS (5 Nov 2026, Asher: "add sponsorships to the live tab at the
 * bottom"): the sponsors on the laptop's Sponsors page, last on Live - a
 * logo or the name, their line, and their website where the club gave one.
 *
 * And what each sponsor got from it, for the sponsor report: the card
 * counts a sponsor as SEEN once it is on screen, once per phone per half
 * hour (so a phone left on Live all night is one view every half hour, not
 * one every poll), and a TAP when somebody follows the link. Both go to
 * the relay, which keeps them by the hour for the laptop to read. Nothing
 * about the phone goes with them.
 */
const SPONSORS_JS = `
(function () {
  const box = document.getElementById('sponsors');
  const body = document.getElementById('spbody');
  if (!box || !body) return;
  const SEEN_KEY = 'hg-spseen-' + CLUB;
  const AGAIN_MS = 30 * 60000;
  let text = '';
  let shown = [];

  function seenRead() {
    try { const o = JSON.parse(localStorage.getItem(SEEN_KEY) || '{}'); return o && typeof o === 'object' && !Array.isArray(o) ? o : {}; } catch (e) { return {}; }
  }

  function seenWrite(o) {
    try { localStorage.setItem(SEEN_KEY, JSON.stringify(o)); } catch (e) { /* counted again next time */ }
  }

  // What the relay made of it (bug hunt 14): 'done' when it counted it or
  // turned it down for good (a sponsor no longer published - sending it
  // again would get the same no), 'again' when it was busy (429), broken
  // (5xx) or out of reach, so a view it never took is not written down.
  function tell(what) {
    try {
      return fetch('/api/v1/c/' + encodeURIComponent(CLUB) + '/sponsors/seen', {
        method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(what), cache: 'no-store', keepalive: true,
      }).then((r) => (r.status === 429 || r.status >= 500 ? 'again' : 'done'), () => 'again');
    } catch (e) { return Promise.resolve('again'); }
  }

  // Ids not to send yet, with when they may go: forever while one is on
  // its way (the scroll fires many times a second), then a minute after a
  // busy or broken answer, so a room of phones does not pile straight back
  // onto a relay that has just said wait.
  const AGAIN_AFTER_MS = 60000;
  const notBefore = new Map();

  // On screen now: in the window, on a page that is not hidden.
  function onScreen() {
    if (box.hidden || document.hidden) return false;
    if (typeof box.getBoundingClientRect !== 'function') return true;
    const r = box.getBoundingClientRect();
    const tall = window.innerHeight || 0;
    return !(tall > 0 && (r.top > tall || r.bottom < 0));
  }

  function countSeen() {
    if (shown.length === 0 || !onScreen()) return;
    const was = seenRead();
    const now = Date.now();
    const due = shown.filter((id) => !(notBefore.get(id) > now) && !(Number(was[id]) > now - AGAIN_MS));
    if (due.length === 0) return;
    // WRITTEN DOWN ONLY ONCE ANSWERED (7 Nov 2026, bug hunt 14): this used
    // to stamp the half hour before it sent, and ignore the answer - so a
    // view the relay turned away (a room of phones on one address used to
    // meet its limit) was never sent again and the sponsor never got it.
    // Now a busy or failed send leaves it due, tried again a minute on; a
    // yes, or a no that would never change, is stamped as before.
    for (const id of due) notBefore.set(id, Infinity);
    tell({ seen: due }).then((answer) => {
      if (answer !== 'done') {
        const later = Date.now() + AGAIN_AFTER_MS;
        for (const id of due) notBefore.set(id, later);
        return;
      }
      for (const id of due) notBefore.delete(id);
      const at = Date.now();
      const latest = seenRead();
      const kept = {};
      for (const id of Object.keys(latest)) if (Number(latest[id]) > at - AGAIN_MS) kept[id] = latest[id];
      for (const id of due) kept[id] = now;
      seenWrite(kept);
    });
  }

  function web(url) {
    return typeof url === 'string' && /^https?:[/][/][^\\s]+$/i.test(url) ? url : '';
  }

  function draw(list) {
    shown = list.map((s) => s.id);
    const grid = document.createElement('div');
    grid.className = 'spgrid';
    for (const s of list) {
      const url = web(s.url);
      const one = document.createElement(url ? 'a' : 'div');
      one.className = 'sp';
      if (url) {
        one.href = url;
        one.target = '_blank';
        one.rel = 'noopener sponsored';
        one.addEventListener('click', () => tell({ tap: s.id }));
      }
      if (typeof s.picture === 'string' && s.picture.indexOf('data:image/') === 0) {
        const img = document.createElement('img');
        img.src = s.picture;
        img.alt = String(s.name || '');
        one.appendChild(img);
      } else {
        const name = document.createElement('b');
        name.className = 'spname';
        name.textContent = String(s.name || '');
        one.appendChild(name);
      }
      if (s.tagline) {
        const line = document.createElement('span');
        line.className = 'spline';
        line.textContent = String(s.tagline);
        one.appendChild(line);
      }
      grid.appendChild(one);
    }
    body.innerHTML = '';
    body.appendChild(grid);
    box.hidden = list.length === 0;
  }

  async function load() {
    const answer = await grab('/snapshot/sponsors').catch(() => null);
    if (answer === null) return;
    if (answer.missing) {
      if (answer.status === 404) { shown = []; box.hidden = true; text = ''; }
      return;
    }
    const doc = answer.body && answer.body.body;
    const t = JSON.stringify(doc);
    if (t !== text) {
      text = t;
      const list = doc && Array.isArray(doc.sponsors)
        ? doc.sponsors.filter((s) => s && typeof s.id === 'string' && s.id !== '' && typeof s.name === 'string' && s.name !== '')
        : [];
      draw(list);
    }
    countSeen();
  }

  if (typeof window.addEventListener === 'function') window.addEventListener('scroll', countSeen, { passive: true });
  poll(load, 60000);
})();
`;

export function livePage(club: string, clubName: string, context: PageContext = DEFAULT_CONTEXT): string {
  return shell({
    club,
    clubName,
    active: "live",
    heading: "Live",
    sub: "The race as it runs. Updates every couple of seconds.",
    // The race board first, under its flag bar (29 Oct 2026, asked for by
    // Asher: "the race board should be first"): it is what the page is
    // for, so on a phone it is what shows without scrolling. Listen,
    // Captions and Lap times in my ear follow it. Who wins? sits straight
    // under the board while a vote is open, since it only matters before
    // the race; Message the announcer goes with Listen (2 Nov 2026).
    // With Listen on there is no Captions card (4 Nov 2026, asked for by
    // Asher): Listen shows the announcer's words as they are heard, so a
    // second set under Message the announcer said the same thing twice.
    // Without Listen it stays, as the only way to read them.
    // The docked live player and its Watch live button (race video V4),
    // filled by LIVE_VIDEO_JS - empty and hidden until the stream is on.
    body: '<div id="hcdock" class="hcdock" hidden></div>'
      + '<div id="bar" class="flagbar"><span class="state">Loading&hellip;</span></div>'
      + '<div id="hcwatch" class="hcwatch" hidden></div>'
      // Your card (driver phone plan item 4), filled by LIVE_JS.
      + '<section id="you" class="you" aria-label="Your race" hidden></section>'
      + '<div id="board"></div>'
      + '<div id="livemap" class="card livepos" hidden><h3>Track map</h3><div id="lmapbody"></div></div>'
      + '<div id="livepos" class="card livepos" hidden><h3>Position by lap</h3><div id="lposbody"></div></div>'
      + '<div id="livetimes" class="card livepos" hidden><h3>Lap times</h3><div id="ltimebody"></div></div>'
      + voteControl(context.look.vote)
      + listenControl(context.look.listening)
      + noteControl(context.look.notes)
      + (context.look.listening ? "" : captionsControl())
      + lapTalkControl()
      // The club's sponsors, last on the page (5 Nov 2026) - see SPONSORS_JS.
      + '<div id="sponsors" class="card livepos sponsors" hidden><h3>Our sponsors</h3><div id="spbody"></div></div>',
    script: LAPVOICE_JS + LIVE_JS + (context.look.listening ? LISTEN_JS : CAPTIONS_JS)
      + (context.look.notes ? NOTE_JS : "") + (context.look.vote ? VOTE_JS : "") + SPONSORS_JS + LIVE_VIDEO_JS,
  }, context);
}

/**
 * WATCHING LIVE ALONGSIDE THE BOARD (14 Nov 2026, race video plan V4; Asher:
 * "Dock it"). While the relay says the club's stream is on (a piece open and
 * the laptop still sending), Watch live docks YouTube's player at the top of
 * Live, sticky, with the board scrolling under it. Shrink makes it a small
 * corner player; close takes it away - both remembered for the night. The
 * board is never held back to match the video: the video is the late one,
 * and says so. Watching turns Listen off, since the stream carries the
 * room's sound. The stream stopping says so, with the way to the results.
 */
const LIVE_VIDEO_JS = `
(function () {
  const dock = document.getElementById('hcdock');
  const watch = document.getElementById('hcwatch');
  if (!dock || !watch) return;
  const KEY = 'hc-video-dock:' + CLUB;
  const DAY = new Date().toDateString();
  let liveId = null;
  let shown = null;
  let small = false;
  let gone = false;
  let lowLatency = false;
  let lastRace = null;
  // A piece is open (28 Nov 2026, stream setup plan S4.8): asked every 20 s, not 60.
  let pieceOpen = false;
  let testing = false;
  // Open-only (28 Nov 2026, stream setup plan S4.3, decision 5): YouTube
  // won't play this stream on other sites, so no player docks; Watch live
  // is a link to YouTube's own site instead.
  let liveOpenOnly = false;
  // The director's test link (S6, L23): ?testvideo=<tonight's token> shows
  // the test stream on this phone only. Never kept, never on Home.
  const TEST = (function () {
    try { const t = new URLSearchParams(location.search || '').get('testvideo'); return t && /^[A-Za-z0-9_-]{16,64}$/.test(t) ? t : ''; } catch (e) { return ''; }
  })();

  function kept() {
    try {
      const k = JSON.parse(localStorage.getItem(KEY) || 'null');
      return k && k.day === DAY ? k.state : '';
    } catch (e) { return ''; }
  }
  function keep(state) {
    try { localStorage.setItem(KEY, JSON.stringify({ day: DAY, state: state })); } catch (e) { /* this visit only */ }
  }
  function button(text, label, onTap) {
    const b = hcVel('button', 'page', text);
    b.type = 'button';
    b.setAttribute('aria-label', label);
    b.addEventListener('click', onTap);
    return b;
  }
  function controls() {
    const bar = hcVel('div', 'hcdbar');
    // Only the size changes: the player keeps playing.
    const size = button('', '', () => {
      small = !small;
      keep(small ? 'small' : 'open');
      dock.className = 'hcdock' + (small ? ' small' : '');
      label();
    });
    const label = () => {
      size.textContent = small ? '\\u2197' : '\\u2013';
      size.setAttribute('aria-label', small ? 'Make the player bigger' : 'Make the player smaller');
    };
    label();
    bar.appendChild(size);
    bar.appendChild(button('\\u2715', 'Close the player', () => close(true)));
    return bar;
  }
  function open(id, byTap) {
    if (!id || liveOpenOnly) return;
    hcCount('video_live_opened');
    shown = id;
    gone = false;
    dock.hidden = false;
    dock.className = 'hcdock' + (small ? ' small' : '');
    dock.textContent = '';
    const box = hcVel('div', 'hcvplayer');
    const f = document.createElement('iframe');
    f.src = HC_YT + '/embed/' + encodeURIComponent(id) + '?autoplay=' + (byTap ? 1 : 0) + '&playsinline=1&controls=0&enablejsapi=1&rel=0&origin=' + encodeURIComponent(location.origin);
    f.title = 'Live stream, ' + CLUB_NAME;
    f.setAttribute('allow', 'autoplay; encrypted-media; picture-in-picture; fullscreen');
    // YouTube refuses to play an embed it can't see the page of (its error 153).
    f.setAttribute('referrerpolicy', 'strict-origin-when-cross-origin');
    box.appendChild(f);
    // Docked again by itself (not a tap), it waits, as before: nobody asked to hear it.
    if (byTap) hcVideoAutoplay(f, box);
    dock.appendChild(box);
    dock.appendChild(controls());
    const notes = [lowLatency ? 'The video runs a few seconds behind the timing.' : 'The video runs about 20 s behind the timing.'];
    if (testing) notes.unshift('Test stream. Only people with this link can see it.');
    // Listen goes off only for a tap on Watch live (bug hunt 19 #39): a
    // player docked again by itself is not playing, so Listen carries on.
    if (typeof window.hcStopListen === 'function' && typeof window.hcListening === 'function' && window.hcListening() === true) {
      if (byTap) {
        window.hcStopListen();
        notes.push('Listen is off while you watch.');
      } else {
        notes.push('Listen is still on. Turn it off before you play the video.');
      }
    }
    dock.appendChild(hcVel('p', 'note hcdnote', notes.join(' ')));
    drawButton();
  }
  function close(byUser) {
    shown = null;
    gone = false;
    dock.hidden = true;
    dock.textContent = '';
    if (byUser) keep('closed');
    drawButton();
  }
  function stopped() {
    gone = true;
    dock.className = 'hcdock' + (small ? ' small' : '');
    dock.textContent = '';
    const box = hcVel('div', 'hcvplayer');
    box.appendChild(hcVel('p', 'note', 'The stream has stopped.'));
    if (lastRace && hcVideoOpenOnly(lastRace.video)) {
      box.appendChild(hcVideoLink(lastRace.video, 'Open in YouTube at the last race', 'Open the last race, ' + lastRace.title + ', in YouTube'));
    } else if (lastRace) {
      const watchLast = lastRace;
      box.appendChild(hcVideoButton('Watch the last race', 'Watch the last race, ' + watchLast.title + ', video from YouTube', () => hcVideoSheet(watchLast.video, { title: watchLast.title, where: 'live' })));
    }
    const res = hcVel('a', 'page', 'See the results');
    res.href = '/c/' + encodeURIComponent(CLUB) + '/results';
    box.appendChild(res);
    dock.appendChild(box);
    dock.appendChild(controls());
  }
  function drawButton() {
    watch.textContent = '';
    watch.hidden = !liveId || shown !== null;
    if (watch.hidden) return;
    if (liveOpenOnly) {
      const a = hcVideoLink({ id: liveId, t: 0, end: 0 }, 'Open in YouTube', 'Open the club\\u2019s live stream in YouTube', undefined, true);
      // Live: YouTube's own live edge, with no moment to start at.
      a.href = 'https://www.youtube.com/watch?v=' + encodeURIComponent(liveId);
      watch.appendChild(a);
      watch.appendChild(hcVideoOnYouTubeNote());
      return;
    }
    watch.appendChild(hcVideoButton('Watch live', 'Watch the club\\u2019s stream live, video from YouTube', () => {
      keep(small ? 'small' : 'open');
      open(liveId, true);
    }, true));
  }
  async function check() {
    let id = null;
    try {
      const answer = await fetch('/api/v1/c/' + encodeURIComponent(CLUB) + '/video/live' + (TEST ? '?test=' + encodeURIComponent(TEST) : ''), { cache: 'no-store' });
      // A busy or restarting relay (a 429, a 502) is no signal, not "no
      // stream" (bug hunt 19 #38): the player is left as it was.
      if (!answer.ok) throw new Error('not answered');
      const body = await answer.json();
      id = body && typeof body.live === 'string' && /^[A-Za-z0-9_-]{11}$/.test(body.live) ? body.live : null;
      lowLatency = !!(body && body.lowLatency === true);
      pieceOpen = !!(body && (body.open === true || id));
      testing = !!(body && body.test === true);
      liveOpenOnly = !!(id && body.openOnly === true);
      lastRace = body && body.last && typeof body.last === 'object' && hcVideoOk(body.last.video) ? body.last : null;
    } catch (e) { id = liveId; /* no signal: as it was */ }
    liveId = id;
    // Gone open-only mid-stream (S4.3): the docked player can't play it, so
    // it goes, without being remembered as closed - the link takes its place.
    if (shown && liveId && liveOpenOnly) close(false);
    // Drawn again while stopped, so Watch the last race appears once the relay knows it.
    if (shown && !liveId) stopped();
    else if (shown && gone && liveId) open(liveId, false);
    else if (shown && liveId && liveId !== shown) open(liveId, false);
    else if (!shown && liveId) {
      // Docked by itself when Home's Watch sent them here, or they had it
      // docked earlier tonight - without playing until they tap it.
      const was = kept();
      const asked = /[?&]watch=1(&|$)/.test(location.search || '');
      if (asked || was === 'open' || was === 'small') {
        small = was === 'small';
        open(liveId, false);
      }
      // Asked once, honoured once (15 Nov 2026, bug hunt 21 #23): left on
      // the address, ?watch=1 docked the player again a minute after it
      // was closed, every minute. Taken off as follow= and from= are.
      if (asked) {
        try {
          const rest = new URLSearchParams(location.search);
          rest.delete('watch');
          const s = rest.toString();
          history.replaceState(history.state, '', location.pathname + (s ? '?' + s : '') + (location.hash || ''));
        } catch (e) { /* the address keeps it */ }
      }
    }
    drawButton();
  }
  void check();
  // WHY (28 Nov 2026, stream setup plan S4.8, N12): asked once a minute, so
  // a link pasted mid-stream took up to a minute more to reach the phone.
  // Every 20 s while a piece is open (the relay says open), every third
  // tick - once a minute, as before - otherwise.
  let ticks = 0;
  setInterval(() => {
    ticks++;
    if (document.hidden || (!pieceOpen && ticks % 3 !== 0)) return;
    void check();
  }, 20000);
})();
`;

/**
 * The player.
 *
 * THE WHOLE ROOM, NOT ONLY THE VOICE (2 Nov 2026, asked for by Asher:
 * "listen in on the relay should include all audio. not just the voice.
 * imaging, ambiance, music, etc."). The laptop now sends the room's mix as
 * one mp3 stream, cut into segments of about three seconds on frame
 * boundaries (ListenStream on the laptop). A segment says kind "mix", and
 * carries a few frames from the one before it ("lead"): the whole thing is
 * decoded, and only the segment's own frames - the last frames*spf samples
 * - are played, so the decoder starts each one warmed up and the joins are
 * seamless. That needs Web Audio rather than one media element: an element
 * swapping its source every three seconds leaves a gap at every join, which
 * a voice hides and music does not. A document without a kind is a single
 * line of the announcer's, from a laptop sending lines (an older version,
 * or one whose encoder will not stream); it is played whole, after whatever
 * is already playing.
 *
 * IT JOINS WHERE THE EVENING IS. On the first poll it marks everything it
 * finds as already heard - except the newest stretch of the stream, which it
 * plays at once - so pressing Listen does not replay the last two minutes
 * before catching up. On every poll after that, anything new is played.
 *
 * IT NEVER FALLS BEHIND (2 Nov 2026, asked for by Asher: "if you go to
 * another app on ios then comeback the audio is way behind realtime. it
 * should drop evertyhing and pick up from where it left off."). A phone that
 * puts the page in the background stops its timers and its audio, and on
 * coming back the player used to work through everything it had missed, a
 * line at a time, and stay that far behind the room for the rest of the
 * night. Now, coming back, it drops whatever it had waiting and starts again
 * from the newest stretch, as it does when Listen is first pressed. The same
 * happens whenever it finds more than three new documents at once, or more
 * than MOST_BEHIND_S seconds waiting to be played.
 *
 * THE RELAY NEVER DECODES THE AUDIO, so this does. The bytes arrive as
 * base64 inside the club's own document - see the media-src note on the
 * content security policy for why that is the choice rather than a route
 * that serves them.
 */
const LISTEN_JS = `
(function () {
  const btn = document.getElementById('listenbtn');
  const note = document.getElementById('listennote');

  if (!btn || !note) {
    return;
  }

  // A twentieth of a second of silence, as an mp3, looped on a media
  // element started inside the press. iPhone Safari plays Web Audio as if it
  // were a ringtone - so the silent switch mutes it - unless a media element
  // is playing too; this is that element. (navigator.audioSession, where
  // there is one, says the same thing more directly.)
  const SILENCE = 'data:audio/mpeg;base64,//sQxAADwAABpAAAACAAADSAAAAETEFNRTMuMTAwVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVX/+xLEKYPAAAGkAAAAIAAANIAAAARVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVX/+xDEU4PAAAGkAAAAIAAANIAAAARVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVQ==';

  // A line the laptop sent again because its answer was lost lands a
  // moment after the first copy. Its id coming back long after is the
  // laptop starting its count again (a restart, a new race day), which is
  // a new line and must be played.
  const SAME_LINE_MS = 2 * 60 * 1000;

  // How long one request may take before it is given up on, and how many
  // goes one line gets before it is passed over. See ask and sweepOnce.
  const WAIT_MS = 10000;
  const MOST_TRIES = 3;

  // How far ahead of now a line is started, so a slow decode cannot open a
  // hole at its start.
  const START_AHEAD_S = 0.3;

  // THE STREAM'S CUSHION (11 Nov 2026, asked for by Asher: Listen Now was "a
  // little choppy"). A stretch that does not follow straight on from the one
  // before is started this far ahead of now, so the next one has this long
  // to turn up before the sound runs dry. It used to be START_AHEAD_S, a
  // third of a second, and the next stretch's arrival varies by far more
  // than that: the laptop sends one every three seconds, the page looked
  // every two (so a stretch was found anywhere up to two seconds after it
  // landed), and an upload between races or a slow phone connection adds
  // more. Each time a stretch came late the player went quiet until it
  // arrived and then started again a third of a second ahead, ready to run
  // dry on the next late one. Now the cushion starts at a second, the page
  // looks every second (see the timer in the press), and each stretch that
  // still comes late adds half a second, up to three - so a bad connection
  // costs a hiccup or two and then plays smoothly a little further behind.
  // Stop, or coming back from the background, starts it at a second again.
  const STREAM_AHEAD_S = 1;
  const STREAM_AHEAD_STEP_S = 0.5;
  const STREAM_AHEAD_MOST_S = 3;
  let streamAhead = STREAM_AHEAD_S;

  // How often the page asks the relay what is new while listening. Only the
  // listing's ids and times, which the relay holds in memory.
  const SWEEP_EVERY_MS = 1000;

  // Past this much waiting to be played, the player is not listening along
  // any more but listening back: it drops what it has and starts again now.
  const MOST_BEHIND_S = 9;

  // Id to the time the relay had it, for every line already heard.
  const heard = new Map();

  // Id to how many times fetching it has failed - see sweepOnce.
  const tries = new Map();
  let on = false;
  let started = false;
  let timer = null;
  let ctx = null;
  let keepAlive = null;

  // Where the stream is decoded - see decoderFor.
  let decoder = null;

  // When the next sound starts, on the audio clock, and which stretch of
  // which run of the stream was scheduled last - so the next one is joined
  // straight on to it only when it really is the next one.
  let nextAt = 0;
  let lastRun = null;
  let lastN = -1;

  // Everything scheduled and not yet finished, and the captions waiting to
  // be shown, so Stop and a catch-up can take them all back.
  let playing = [];
  let captions = [];

  // Decodes run one after another, so a short stretch decoded quickly
  // cannot be scheduled ahead of a longer one before it.
  let chain = Promise.resolve();

  // Moved on by every press and every catch-up, so a sweep or a decode
  // still in flight from before cannot schedule anything into what follows.
  let turn = 0;

  // One sweep at a time. The timer starts one every second whatever
  // happens, and a sweep used to mark a line heard before fetching it - so
  // a slow fetch let the next sweep fetch and play the line after it first.
  // 17 Oct 2026, Bug Hunt 8, A21-1. (A line is marked heard once fetched
  // now - see sweepOnce - and this still keeps two sweeps from fetching,
  // and queueing, the same line.)
  let sweeping = false;

  // Which sweep holds sweeping (2026-11-05, Bug hunt 11: rejoin clears
  // sweeping so a stuck sweep from before cannot hold up the new one, and
  // that old sweep's finally then cleared it again under the new sweep -
  // so the next tick started a second sweep that fetched and played the
  // newest stretch twice, one over the other). Only the sweep that set the
  // flag last may clear it.
  let sweepId = 0;

  // THE LISTENER'S OWN COUNTS (11 Nov 2026, asked for by Asher: Listen
  // Now's music "skips or drops", and maybe the voice). With
  // ?listendebug=1 on the page's address, a small block under the note
  // says what the player is doing, so a phone at a race night shows where
  // a hiccup came from: a stretch that came too late (late), numbers that
  // never arrived (quiet stretches are never sent, so these are quiet or
  // lost), how evenly the stretches turned up (every three seconds is
  // perfect), and how long each fetch and decode took. The laptop counts
  // its own side in its console - see ListenStream.HealthEvery. Nobody
  // without the address sees any of it.
  const DEBUG = typeof location !== 'undefined' && /[?&]listendebug=1(&|$)/.test(location.search || '');
  const stats = {
    played: 0, late: 0, skipped: 0, behind: 0, rejoins: 0, failed: 0,
    lastArrived: 0, gapN: 0, gapSum: 0, gapWorst: 0,
    fetchLast: 0, fetchWorst: 0, decodeLast: 0, decodeWorst: 0,
  };
  let statsBox = null;

  function showStats() {
    if (!DEBUG || typeof document.createElement !== 'function') {
      return;
    }

    try {
      if (statsBox === null) {
        statsBox = document.createElement('pre');
        statsBox.className = 'listendebug';
        statsBox.style.cssText = 'font:12px/1.4 ui-monospace,monospace;white-space:pre-wrap;opacity:.8;margin:8px 0 0';
        note.parentNode.insertBefore(statsBox, note.nextSibling);
      }

      const ms = (s) => Math.round(s * 1000) + ' ms';
      const now = ctx === null ? 0 : ctx.currentTime;
      const inHand = nextAt > now ? nextAt - now : 0;

      statsBox.textContent = [
        'in hand ' + inHand.toFixed(2) + ' s, cushion ' + streamAhead.toFixed(1) + ' s',
        'played ' + stats.played + ', late ' + stats.late + ', skipped numbers ' + stats.skipped,
        'too far behind ' + stats.behind + ', rejoined ' + stats.rejoins + ', failed fetches ' + stats.failed
          // Spoken lines dropped as more than 8 s late (14 Nov 2026, item 19).
          + ', late lines dropped ' + (stats.lateDropped || 0),
        'arrived every ' + (stats.gapN === 0 ? '-' : (stats.gapSum / stats.gapN).toFixed(2) + ' s') +
          ', worst ' + (stats.gapN === 0 ? '-' : stats.gapWorst.toFixed(2) + ' s'),
        'fetch ' + ms(stats.fetchLast) + ' (worst ' + ms(stats.fetchWorst) + '), decode ' +
          ms(stats.decodeLast) + ' (worst ' + ms(stats.decodeWorst) + ')',
        'player ' + (ctx === null ? '-' : ctx.sampleRate + ' Hz') + ', decoding at ' +
          (decoder === null ? 'the player\\'s rate' : decoder.sampleRate + ' Hz'),
      ].join('\\n');
    } catch (err) {
      // The counts are never worth the sound.
    }
  }

  // When the page was hidden, for the catch-up on coming back.
  let hiddenAt = 0;

  // A word about the player, in the note's own small grey.
  function say(text) {
    note.textContent = text;
    if (note.classList) note.classList.remove('cap');
  }

  // The announcer's own words, as they are heard: three times the size,
  // white and bold (4 Nov 2026, asked for by Asher), so they read from
  // arm's length. This is the page's one set of captions while Listen is
  // there - see livePage.
  function sayLine(text) {
    note.textContent = text;
    if (note.classList) note.classList.add('cap');
  }

  function isNew(id, at) {
    if (!heard.has(id)) {
      return true;
    }

    return Math.abs(at - heard.get(id)) > SAME_LINE_MS;
  }

  async function sweep() {
    if (sweeping) {
      return;
    }

    sweeping = true;
    sweepId += 1;
    const me = sweepId;

    try {
      await sweepOnce();
    } finally {
      if (sweepId === me) {
        sweeping = false;
      }

      showStats();
    }
  }

  // One request and its answer, given up on after WAIT_MS (26 Oct 2026).
  // Only one sweep runs at a time (see sweeping), so a request that never
  // came back - a phone moving between networks, the venue's Wi-Fi
  // dropping - used to leave the player waiting on it for good: nothing
  // else was ever fetched and nothing else was played. A browser without
  // AbortController asks as it always did.
  async function ask(url) {
    if (typeof AbortController !== 'function') {
      const plain = await fetch(url);
      return { ok: plain.ok, status: plain.status, body: plain.ok ? await plain.json() : null };
    }

    const stop = new AbortController();
    const timer = setTimeout(() => stop.abort(), WAIT_MS);

    try {
      const got = await fetch(url, { signal: stop.signal });
      return { ok: got.ok, status: got.status, body: got.ok ? await got.json() : null };
    } finally {
      clearTimeout(timer);
    }
  }

  // NO SIGNAL WHILE LISTENING (14 Nov 2026, driver phone plan item 19): the
  // page says the audio is held up, asks no more often than the rest of the
  // page does (hcNet's backoff), and says so again once it is back.
  let listenPaused = false;
  function listenHeldUp() {
    if (!listenPaused) { listenPaused = true; say('Audio paused - no signal. Trying again…'); }
  }
  function listenBack() {
    if (listenPaused) { listenPaused = false; say('Back - listening.'); }
  }

  async function sweepOnce() {
    const mine = turn;

    // Only once Listen's own ask has failed (bug hunt 20 #3): one board read
    // slower than its 5 s on venue signal set the page's backoff, and the
    // audio - whose own small asks were still getting through - stopped for
    // up to 15 s with "no signal" on a phone that had some.
    if (listenPaused && typeof hcNet === 'object' && hcNet.since > 0 && Date.now() < hcNet.nextTry) {
      return;
    }

    try {
      let listing;
      try { listing = await ask('/api/v1/c/' + CLUB + '/collection/listen?meta=1'); } catch (e) { listenHeldUp(); return; }

      // An answer is signal: the page stops saying there is none.
      if (typeof hcNetOk === 'function') hcNetOk();

      if (!listing.ok) {
        return;
      }

      listenBack();

      const body = listing.body || {};

      if (!on || mine !== turn) {
        return;
      }

      const items = Array.isArray(body.items) ? body.items : [];

      // Oldest first, so the room is played in the order it was heard.
      let lines = items
        .filter((one) => one && typeof one.id === 'string')
        .map((one) => ({ id: one.id, at: Date.parse(one.publishedAt) || 0 }))
        .sort((a, b) => (a.id < b.id ? -1 : a.id > b.id ? 1 : 0));

      // THE FIRST SWEEP MARKS, and plays only the newest - see the remarks
      // above. The newest is fetched like any other; if it turns out to be a
      // line rather than a stretch of the stream it is not played (a line
      // can be minutes old, where the stream's newest is seconds).
      let joining = false;

      if (!started) {
        started = true;
        joining = lines.length > 0;
        lines.slice(0, -1).forEach((one) => heard.set(one.id, one.at));
        lines = lines.slice(-1);
        say(lines.length > 0 ? 'Listening.' : 'Listening. Nothing to hear just now.');
      }

      // Too many new at once is a page that was asleep: all but the newest
      // is let go rather than played late.
      const fresh = lines.filter((one) => isNew(one.id, one.at));

      if (fresh.length > 3) {
        fresh.slice(0, -1).forEach((one) => heard.set(one.id, one.at));
        lines = fresh.slice(-1);
        joining = true;
        dropAll();
      }

      // FETCH AHEAD (19 Nov 2026, driver phone plan item 19 step 5): while
      // the signal is good, every new line listed is asked for at once, and
      // the answers are taken in order below - so the next clip is already
      // in hand while this one decodes, and a short gap is not silence. With
      // no signal it asks one at a time, as before. The 8 s late-drop rule
      // below is unchanged: a clip fetched ahead is still judged when it is
      // its turn.
      function fetchOne(id) {
        const asked = Date.now();
        return ask('/api/v1/c/' + CLUB + '/collection/listen/' + encodeURIComponent(id))
          .catch(() => null)
          .then((got) => ({ got, took: (Date.now() - asked) / 1000 }));
      }

      const ahead = new Map();

      if (!listenPaused) {
        for (const one of lines) {
          if (isNew(one.id, one.at) && !ahead.has(one.id)) {
            ahead.set(one.id, fetchOne(one.id));
          }
        }
      }

      for (const one of lines) {
        if (!isNew(one.id, one.at)) {
          continue;
        }

        const fetched = await (ahead.get(one.id) || fetchOne(one.id));
        const got = fetched.got;
        const took = fetched.took;
        stats.fetchLast = took;
        stats.fetchWorst = Math.max(stats.fetchWorst, took);

        if (got === null || !got.ok) {
          stats.failed += 1;
        }

        if (!on || mine !== turn) {
          return;
        }

        // HEARD ONLY ONCE IT HAS BEEN FETCHED, or is gone for good (26 Oct
        // 2026, asked for by Asher: "can't hear the heat reminders that fire
        // between races by listening through the relay"). A line was marked
        // heard before it was fetched, so one fetch that failed - a busy
        // relay, a moment without signal - lost that line for good. In a
        // race the next call is a few seconds behind and nobody noticed;
        // between races a reminder is the only thing said for minutes, and
        // losing it was losing everything. Now a failed fetch is tried again
        // on the next sweep, and the sweep stops there, so the lines after it
        // still play in the order they were said. A line that fails
        // MOST_TRIES times is passed over, so one bad line cannot hold up
        // the evening; a 404 means it has rolled off the relay already.
        if (got === null || (!got.ok && got.status !== 404)) {
          const failed = (tries.get(one.id) || 0) + 1;

          if (failed < MOST_TRIES) {
            tries.set(one.id, failed);
            break;
          }
        }

        tries.delete(one.id);
        heard.set(one.id, one.at);

        const doc = got && got.ok ? got.body : null;
        const said = doc && doc.body ? doc.body : {};

        if (typeof said.audio !== 'string' || said.audio.length === 0 || (joining && said.kind !== 'mix')) {
          continue;
        }

        // NEVER A RACE CALL LATE (14 Nov 2026, item 19): the trust-over-
        // chatter rule on the phone. A line - a lap, a gap, a place - that
        // would start more than eight seconds after the relay had it is
        // dropped, not played late; the music and the bed (mix) are not.
        // On the relay's own clock only (x-relay-now, read with the board):
        // a phone's clock can be minutes out, and a line is never dropped
        // on a guess.
        const relayNowAt = typeof relayClock === 'function' ? relayClock() : null;
        if (said.kind !== 'mix' && one.at > 0 && relayNowAt !== null) {
          if (relayNowAt - one.at > 8000) {
            stats.lateDropped = (stats.lateDropped || 0) + 1;
            if (typeof hcCount === 'function') hcCount('listen_late_dropped');
            continue;
          }
        }

        chain = chain.then(() => play(said, mine, one.at)).catch(() => {});
      }

      await chain;
    } catch (err) {
      // A sweep that failed is one sweep. The next one is in a second,
      // and a race night is not the moment to put an error on a page
      // somebody is listening to.
    }
  }

  function bytesOf(base64) {
    const text = atob(base64);
    const bytes = new Uint8Array(text.length);

    for (let i = 0; i < text.length; i++) {
      bytes[i] = text.charCodeAt(i);
    }

    return bytes.buffer;
  }

  // decodeAudioData as a promise, for the Safari that only takes callbacks.
  function decode(into, bytes) {
    return new Promise((done, fail) => {
      const promised = into.decodeAudioData(bytes, done, fail);

      if (promised && typeof promised.then === 'function') {
        promised.then(done, fail);
      }
    });
  }

  // THE STREAM IS DECODED AT ITS OWN RATE (11 Nov 2026, the other half of
  // "a little choppy"). decodeAudioData hands back audio at its context's
  // rate, so where the player's context does not run at the stream's 44.1
  // kHz - an iPhone is 48 kHz underneath, and a browser that will not take
  // the rate asked for makes its context at that - every stretch was
  // resampled on its own. Its length is then not a whole number of
  // samples, its ends are where the resampler starts and stops, and the
  // joins no longer meet: measured on the laptop's own encoder in Chromium,
  // a 48 kHz decode put an error at every join of up to 0.04, twenty times
  // the codec's own (0.002) - a tick every three seconds under the music.
  // Decoded on an offline context at the stream's rate, the stretches are
  // whole frames that join exactly, and the playing context resamples them
  // as it plays (the same measurement: 0.001 at the joins, as if there were
  // none). A line is played whole and joins nothing, so it decodes as it
  // always did, and so does everything where there is no offline context.
  function decoderFor(rate) {
    const Offline = window.OfflineAudioContext || window.webkitOfflineAudioContext;

    if (!(rate > 0) || typeof Offline !== 'function' || ctx.sampleRate === rate) {
      return ctx;
    }

    if (decoder === null || decoder.sampleRate !== rate) {
      try {
        decoder = new Offline(1, 1, rate);
      } catch (err) {
        decoder = null;
        return ctx;
      }
    }

    return decoder;
  }

  async function decodeOne(said) {
    const into = said.kind === 'mix' ? decoderFor(Number(said.rate)) : ctx;

    if (into !== ctx) {
      try {
        return await decode(into, bytesOf(said.audio));
      } catch (err) {
        // Decoded the old way below: fresh bytes, as a decode may have
        // taken the first ones.
      }
    }

    return decode(ctx, bytesOf(said.audio));
  }

  async function play(said, mine, relayAt) {
    if (!on || mine !== turn || ctx === null) {
      return;
    }

    const decoding = Date.now();
    const buffer = await decodeOne(said);
    stats.decodeLast = (Date.now() - decoding) / 1000;
    stats.decodeWorst = Math.max(stats.decodeWorst, stats.decodeLast);

    if (!on || mine !== turn) {
      return;
    }

    const now = ctx.currentTime;
    let offset = 0;
    let length = buffer.duration;
    let at;

    if (said.kind === 'mix' && said.frames > 0 && said.spf > 0 && said.rate > 0) {
      // Only the segment's own frames: the lead is decoded to warm the
      // decoder up and is not played. Taken from the END, which is right
      // whether or not this browser trims the decoder's delay from the front.
      const own = Math.min(buffer.length, Math.round(said.frames * said.spf * buffer.sampleRate / said.rate));
      offset = (buffer.length - own) / buffer.sampleRate;
      length = own / buffer.sampleRate;

      const next = said.run === lastRun && said.n === lastN + 1;
      const follows = next && nextAt > now;

      // The very next stretch, after the last one has run out: the cushion
      // was not enough for this connection, so it grows - see STREAM_AHEAD_S.
      if (next && !follows) {
        streamAhead = Math.min(STREAM_AHEAD_MOST_S, streamAhead + STREAM_AHEAD_STEP_S);
        stats.late += 1;
      }

      // The counts - see DEBUG. How long since the one before it turned
      // up, for the very next stretch only.
      const arrived = Date.now();

      if (next && stats.lastArrived > 0) {
        const gap = (arrived - stats.lastArrived) / 1000;
        stats.gapN += 1;
        stats.gapSum += gap;
        stats.gapWorst = Math.max(stats.gapWorst, gap);
      }

      if (said.run === lastRun && said.n > lastN + 1) {
        stats.skipped += said.n - lastN - 1;
      }

      stats.lastArrived = arrived;
      stats.played += 1;

      lastRun = said.run;
      lastN = said.n;
      at = follows ? nextAt : now + streamAhead;
    } else {
      lastRun = null;
      lastN = -1;
      at = Math.max(nextAt, now + START_AHEAD_S);
    }

    if (at - now > MOST_BEHIND_S) {
      stats.behind += 1;
      dropAll();
      at = now + (said.kind === 'mix' ? streamAhead : START_AHEAD_S);
      // dropAll forgot which stretch this is, and the one after it then
      // started on top of it rather than joining on.
      if (said.kind === 'mix') { lastRun = said.run; lastN = said.n; }
    }

    // NEVER A RACE CALL LATE, AT ITS START (14 Nov 2026, bug hunt 19 #40):
    // the eight seconds are checked again for when the line would start,
    // not only when it was fetched - one queued behind other lines, or held
    // up decoding, could otherwise still be heard well over eight late.
    const relayNowAt = typeof relayClock === 'function' ? relayClock() : null;
    if (said.kind !== 'mix' && relayAt > 0 && relayNowAt !== null && relayNowAt + (at - now) * 1000 - relayAt > 8000) {
      stats.lateDropped = (stats.lateDropped || 0) + 1;
      if (typeof hcCount === 'function') hcCount('listen_late_dropped');
      return;
    }

    const source = ctx.createBufferSource();
    source.buffer = buffer;
    source.connect(ctx.destination);
    source.onended = () => {
      playing = playing.filter((one) => one !== source);
    };
    source.start(at, offset, length);
    playing.push(source);
    nextAt = at + length;

    // The words, shown as they are heard: a line's at its start, the
    // stream's where each one falls in its stretch.
    const shown = said.kind === 'mix'
      ? (Array.isArray(said.captions) ? said.captions : [])
      : [{ text: typeof said.said === 'string' ? said.said : '', at: 0 }];

    shown.forEach((one) => {
      if (one && typeof one.text === 'string' && one.text.length > 0) {
        const wait = Math.max(0, (at - now + (Number(one.at) || 0)) * 1000);
        captions.push(setTimeout(() => sayLine(one.text), wait));
      }
    });
  }

  // Everything scheduled stops, and nothing waiting is shown.
  function dropAll() {
    playing.forEach((source) => {
      try {
        source.onended = null;
        source.stop();
      } catch (err) {
        // Already ended.
      }
    });

    playing = [];
    captions.forEach((one) => clearTimeout(one));
    captions = [];
    nextAt = 0;
    lastRun = null;
    lastN = -1;
  }

  // Back from the background: drop it all and join the room again from the
  // newest stretch. Moving the turn on throws away any sweep or decode still
  // in flight from before.
  function rejoin() {
    turn += 1;
    stats.rejoins += 1;
    stats.lastArrived = 0;
    dropAll();
    streamAhead = STREAM_AHEAD_S;
    chain = Promise.resolve();
    started = false;
    sweeping = false;

    if (ctx !== null && ctx.state !== 'running' && typeof ctx.resume === 'function') {
      const resumed = ctx.resume();

      if (resumed && typeof resumed.catch === 'function') {
        resumed.catch(() => {});
      }
    }

    if (keepAlive !== null) {
      const going = keepAlive.play();

      if (going && typeof going.catch === 'function') {
        going.catch(() => {});
      }
    }

    sweep();
  }

  function cameBack() {
    if (!on) {
      return;
    }

    // Back within a moment and still on time - a tab flicked away and back
    // on a computer, where the sound carried on - is left alone.
    const away = Date.now() - hiddenAt;
    const onTime = ctx !== null && ctx.state === 'running' && nextAt > ctx.currentTime && nextAt - ctx.currentTime < MOST_BEHIND_S;

    if (away < 2000 && onTime) {
      return;
    }

    rejoin();
  }

  if (typeof document.addEventListener === 'function') {
    document.addEventListener('visibilitychange', () => {
      if (document.hidden) {
        hiddenAt = Date.now();
      } else {
        cameBack();
      }
    });
  }

  if (typeof window.addEventListener === 'function') {
    // Back from the browser's page cache, which an iPhone often does
    // instead of firing visibilitychange.
    window.addEventListener('pageshow', (event) => {
      if (event && event.persisted) {
        cameBack();
      }
    });
  }

  // For the bar's page (see LISTEN CARRIES ON ACROSS THE TABS in COMMON_JS):
  // whether to keep this page playing when another tab is shown, and the
  // stop that lap times turned on anywhere asks for.
  window.hcListening = () => on;
  window.hcStopListen = () => {
    if (on) {
      on = false;
      turn += 1;
      stop();
    }
  };

  // THE SOUND IS CHECKED, NOT TRUSTED (27 Nov 2026, Asher: "the listen live
  // button is sketch. you can't rely on it to load the first touch"). The
  // press asked the phone to start the sound and then never looked again:
  // a phone that held the sound back - an iPhone leaves its audio
  // "interrupted" when the media element below switches it over to
  // playback, or a resume that never took - left the page saying Listening
  // over silence, with nothing but Stop and Listen again to get it going.
  // Now every second while listening the player asks once more, and when
  // the sound still has not started after STALL_TICKS of them the button
  // says so; the next tap starts the sound, inside that tap, rather than
  // turning Listen off. Once it runs, the player joins the room afresh,
  // since what it lined up meanwhile is stale.
  const STALL_TICKS = 2;
  let quietTicks = 0;
  let stalled = false;

  function soundRunning() {
    return ctx !== null && (!ctx.state || ctx.state === 'running');
  }

  // Inside a press: the media element first, so a phone's switch to
  // playback is over before the sound itself is asked to start.
  function startSound() {
    try {
      if (typeof navigator !== 'undefined' && navigator.audioSession) {
        navigator.audioSession.type = 'playback';
      }
    } catch (err) {
      // Not this browser.
    }

    if (keepAlive === null) {
      keepAlive = new Audio();
      keepAlive.loop = true;
      keepAlive.src = SILENCE;
    }

    const unlocked = keepAlive.play();

    if (unlocked && typeof unlocked.catch === 'function') {
      unlocked.catch(() => {});
    }

    if (ctx !== null && typeof ctx.resume === 'function') {
      const resumed = ctx.resume();

      if (resumed && typeof resumed.catch === 'function') {
        resumed.catch(() => {});
      }
    }
  }

  function checkSound() {
    if (!on || ctx === null) {
      return;
    }

    if (soundRunning()) {
      quietTicks = 0;

      if (stalled) {
        stalled = false;
        btn.textContent = 'Stop listening';
        rejoin();
      }

      return;
    }

    // Many phones let a page start its sound again without a tap.
    if (typeof ctx.resume === 'function') {
      try {
        const resumed = ctx.resume();

        if (resumed && typeof resumed.catch === 'function') {
          resumed.catch(() => {});
        }
      } catch (err) {
        // The next tap, then.
      }
    }

    if (document.hidden || stalled) {
      return;
    }

    quietTicks += 1;

    if (quietTicks >= STALL_TICKS) {
      stalled = true;
      btn.textContent = 'Start the sound';
      say('Your phone has not started the sound yet. Tap Start the sound.');
    }
  }

  function tick() {
    checkSound();
    sweep();
  }

  btn.addEventListener('click', () => {
    // Listening, but the phone held the sound back: this tap starts it.
    if (on && stalled) {
      startSound();
      quietTicks = 0;

      if (soundRunning()) {
        stalled = false;
        btn.textContent = 'Stop listening';
        say('Listening...');
        rejoin();
      } else {
        // The phone answers in a moment; checkSound picks it up.
        say('Starting the sound...');
      }

      return;
    }

    on = !on;
    turn += 1;
    quietTicks = 0;
    stalled = false;

    if (on) {
      btn.textContent = 'Stop listening';
      say('Listening...');

      // All of this inside the press, which is the only place a phone lets
      // sound start.
      if (ctx === null) {
        const Context = window.AudioContext || window.webkitAudioContext;

        if (typeof Context !== 'function') {
          on = false;
          btn.textContent = 'Listen live';
          say('This browser cannot play it.');
          return;
        }

        // The stream's own rate where the browser allows it, so nothing is
        // resampled a segment at a time.
        try {
          ctx = new Context({ sampleRate: 44100 });
        } catch (err) {
          ctx = new Context();
        }
      }

      startSound();

      started = false;
      streamAhead = STREAM_AHEAD_S;
      sweep();
      timer = window.setInterval(tick, SWEEP_EVERY_MS);
      return;
    }

    stop();
  });

  function stop() {
    btn.textContent = 'Listen live';
    say('Press Listen Live to hear the broadcast.');

    if (timer !== null) {
      window.clearInterval(timer);
      timer = null;
    }

    // Stop means stop: what is playing now as well as what is waiting.
    // And the next Listen joins where the evening is then, like the first
    // one did, rather than playing back everything said in between.
    dropAll();
    chain = Promise.resolve();
    started = false;

    if (keepAlive !== null) {
      keepAlive.pause();
    }

    if (ctx !== null && typeof ctx.suspend === 'function') {
      const suspended = ctx.suspend();

      if (suspended && typeof suspended.catch === 'function') {
        suspended.catch(() => {});
      }
    }
  }
})();
`;

// -------------------------------------------------------------- standings

const STANDINGS_JS = `
const picker = document.getElementById('season');
const table = document.getElementById('table');
let seasons = [];
let seasonSig = '';

function draw() {
  const season = seasons.find((s) => s.id === picker.value) || seasons[0];

  if (!season || !Array.isArray(season.standings) || season.standings.length === 0) {
    table.innerHTML = '<p class="note">No points yet in this season.</p>';
    return;
  }

  table.innerHTML = '<div class="card"><table><thead><tr>' +
    '<th class="pos">#</th><th>Driver</th><th class="n">Points</th>' +
    '<th class="n opt">Rounds</th><th class="n opt">Wins</th>' +
    '<th class="n opt">Podiums</th><th class="n opt">Best</th>' +
    '</tr></thead><tbody>' +
    season.standings.map((r) => \`<tr>
      <td class="pos">\${esc(r.pos)}</td>
      <td>\${nm(r.name)}</td>
      <td class="n">\${esc(r.points)}</td>
      <td class="n opt">\${esc(r.counted ?? '-')}</td>
      <td class="n opt">\${esc(r.wins ?? 0)}</td>
      <td class="n opt">\${esc(r.podiums ?? 0)}</td>
      <td class="n opt">\${r.best == null ? '-' : esc(r.best)}</td>
    </tr>\`).join('') +
    '</tbody></table></div>' + whatItTakes(season);
}

// WHAT IT TAKES (4 Nov 2026, from the relay roadmap Asher asked to have
// built): with the season's length known, the points still to be won and
// who can still catch the leader - each driver's gap to the top against
// the most the rounds left could pay them. Nothing at all for a season
// whose length the club has not set: a guessed length would tell a driver
// they are out of it when they are not. With a best-rounds rule a dropped
// round can change it, and the page says so rather than pretend.
function whatItTakes(season) {
  const planned = Number(season.planned) || 0;
  const most = Number(season.most) || 0;
  const held = Number(season.held) || 0;
  const rows = Array.isArray(season.standings) ? season.standings : [];
  if (planned <= 0 || most <= 0 || rows.length < 2) return '';
  const left = Math.max(0, planned - held);
  const top = Number(rows[0].points) || 0;
  const most_left = left * most;
  const head = left === 0
    ? 'All ' + planned + ' rounds are run.'
    : left + (left === 1 ? ' round' : ' rounds') + ' to go, up to ' + most_left + ' points still to win.';
  const second = Number(rows[1].points) || 0;
  const settled = top - second > most_left;
  const lines = rows.slice(1, 8).map((r) => {
    const gap = top - (Number(r.points) || 0);
    const alive = gap <= most_left;
    return '<li>' + nm(r.name) + ' <span class="wt-gap">' + gap + ' behind</span> ' +
      (left === 0 ? '' : alive ? '<b class="wt-in">can still win it</b>' : '<span class="wt-out">cannot catch the leader</span>') + '</li>';
  }).join('');
  const crown = settled && left > 0
    ? '<p class="wt-crown">' + nm(rows[0].name) + ' has the title won: nobody can make up ' + (top - second) + ' points in what is left.</p>'
    : '';
  const rule = Number(season.bestOf) > 0
    ? '<p class="note">Best ' + Number(season.bestOf) + ' rounds count, so a dropped round can change these.</p>'
    : '';
  return '<div class="card wt"><h3>What it takes</h3><p>' + esc(head) + '</p>' + crown + '<ul>' + lines + '</ul>' + rule + '</div>';
}

async function load() {
  const answer = await grab('/snapshot/standings').catch(() => null);

  // Only a 404 is "nothing published" (6 Nov 2026): a busy or broken relay
  // said no standings had been published.
  if (answer === null || (answer.missing && answer.status !== 404)) {
    table.innerHTML = '<p class="note bad">Can’t reach the club’s live pages right now. This page keeps trying.</p>';
    return;
  }

  if (answer.missing) {
    picker.style.display = 'none';
    table.innerHTML = '<p class="note">No standings have been published yet. They go up after each session is saved.</p>';
    touched();
    return;
  }

  const chosen = picker.value;
  seasons = Array.isArray(answer.body.body?.seasons) ? answer.body.body.seasons : [];

  // One season needs no picker. More than one and the club decides what
  // to look at, because nothing in the app says which is "current".
  picker.style.display = seasons.length > 1 ? '' : 'none';

  // WHY (20 Oct 2026): the list is only rewritten when the seasons in it
  // have changed. It used to be rewritten on every poll, and a select
  // rewritten every thirty seconds closes itself in the hand of whoever
  // was choosing from it. Unchanged, the options and the choice stay put
  // and draw() below still picks up the new points.
  const sig = JSON.stringify(seasons.map((s) => [s.id, s.name]));

  if (sig !== seasonSig) {
    seasonSig = sig;
    picker.innerHTML = seasons.map((s) => '<option value="' + esc(s.id) + '">' + esc(s.name) + '</option>').join('');

    if (seasons.some((s) => s.id === chosen)) {
      picker.value = chosen;
    }
  }

  draw();
  touched();
}

picker.addEventListener('change', draw);
poll(load, 30000);
`;

export function standingsPage(club: string, clubName: string, context: PageContext = DEFAULT_CONTEXT): string {
  return shell({
    club,
    clubName,
    active: "standings",
    heading: "Standings",
    sub: "Championship points, recalculated every time a session is saved.",
    body: '<select id="season" style="display:none"></select><div id="table"><p class="note">Loading&hellip;</p></div>',
    script: STANDINGS_JS,
  }, context);
}

// ------------------------------------------------------------------- home

/**
 * YOUR NEXT RACE (29 Oct 2026, relay navigation round 3). When this phone
 * remembers a driver (round 2), Home asks the relay for their live entry -
 * the same {part:"live"} read the night page polls, once a minute here -
 * and shows their next race above everything else, with the way to their
 * night and, when it is on or next, to Live or the running order. Nothing
 * at all for a phone that remembers nobody, a driver with no race in the
 * next few, or a club that is not opening nights. Built with textContent:
 * the race's name is the laptop's words.
 */
const HOME_ME_JS = `
const mine = document.getElementById('mine');
const MINE = meCode();

function mineWords(n) {
  if (typeof n.words === 'string' && n.words.trim() !== '') return n.words;
  if (n.staged === true) return 'Staged - go to the driver stand';
  if (n.now === true) return 'On track now';
  const away = Math.max(0, Math.round(Number(n.away) || 0));
  if (away === 0) return "You're up next";
  return away === 1 ? '1 race before yours' : away + ' races before yours';
}

// A Pit Wall outline button like Home's others (11 Nov 2026, Asher: "you
// missed see the running order on home").
function mineLink(words, path) {
  const a = document.createElement('a');
  a.className = 'page wide hp-go';
  a.textContent = words;
  a.setAttribute('href', BASE + path);
  return a;
}

// Marshal duty, the charger and qualifying, as [label, words] lines.
var mineQual = null;
var mineQualAt = 0;

function mineExtras(entry) {
  const out = [];
  const m = entry && entry.marshal;
  if (m && typeof m === 'object' && typeof m.race === 'string' && m.race !== '') {
    const away = Math.round(Number(m.away) || 0);
    out.push(['Marshal duty', m.race + (typeof m.post === 'string' && m.post !== '' ? ' - ' + m.post : '') +
      (away <= 0 ? ' - next' : away === 1 ? ' - 1 race away' : ' - ' + away + ' races away')]);
  }
  // No "On charge" line since 6 Nov 2026: the charge timer it read went.
  const tags = entry && Array.isArray(entry.cars) ? entry.cars.map((x) => x && x.tag).filter((x) => typeof x === 'string' && x !== '') : [];
  const classes = mineQual && Array.isArray(mineQual.classes) ? mineQual.classes : [];
  for (const cls of classes) {
    const rows = Array.isArray(cls.rows) ? cls.rows : [];
    const r = rows.find((x) => x && typeof x.tag === 'string' && tags.includes(x.tag));
    if (r) {
      out.push(['Qualifying', ordinal(r.pos) + ' of ' + rows.length + ' in ' + String(cls.name || '') + (r.main ? ' - ' + r.main + ' main' : '')]);
      break;
    }
  }
  // Read once a minute at most, and only for a driver with cars to match.
  if (tags.length > 0 && Date.now() - mineQualAt > 60000) {
    mineQualAt = Date.now();
    grab('/snapshot/qualifying').then((a) => {
      if (!a || a.missing || !a.body) return;
      const had = JSON.stringify(mineQual);
      mineQual = a.body.body || null;
      if (JSON.stringify(mineQual) !== had) drawMine(entry);
    }).catch(() => {});
  }
  return out;
}

function drawMine(entry) {
  const n = entry && typeof entry === 'object' && entry.next && typeof entry.next === 'object' ? entry.next : null;

  mine.textContent = '';
  mine.hidden = n === null;
  if (n === null) return;

  const next = n.now !== true && Math.round(Number(n.away) || 0) === 0;
  mine.className = 'lc' + (n.staged === true ? ' staged' : next ? ' next' : '');

  const h = document.createElement('h3');
  h.textContent = 'Your next race';
  mine.appendChild(h);

  const big = document.createElement('div');
  big.className = 'lc-big';
  big.textContent = mineWords(n);
  mine.appendChild(big);

  if (typeof n.race === 'string' && n.race !== '') {
    const race = document.createElement('div');
    race.textContent = n.race;
    mine.appendChild(race);
  }

  // The rest of their night on the same card (5 Nov 2026): marshal duty,
  // the pack on charge (kept on this phone by the night page's timer) and
  // where they stand in qualifying.
  for (const extra of mineExtras(entry)) {
    const p = document.createElement('p');
    p.className = 'you-l';
    const k = document.createElement('span');
    k.className = 'gl-k';
    k.textContent = extra[0];
    const v = document.createElement('b');
    v.textContent = extra[1];
    p.appendChild(k);
    p.appendChild(v);
    mine.appendChild(p);
  }

  // No "Open your night" (5 Nov 2026, Asher: "remove open your night and
  // check in from home screen") - Me is a tap away on the bar.
  const where = n.now === true ? mineLink('Watch live', '/live') : next ? mineLink('See the running order', '/schedule') : null;
  if (where) mine.appendChild(where);
}

async function readMine() {
  let r = null;
  try {
    r = await fetch('/api/v1/c/' + encodeURIComponent(CLUB) + '/night', {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ id: MINE, part: 'live' }),
      cache: 'no-store',
    });
  } catch (e) { return; }

  // A busy relay (429) or a failed read keeps what is on screen.
  if (r.status === 404) { drawMine(null); hcOweFrom(MINE, 404, null); }
  if (r.status !== 200) return;

  let body = {};
  try { body = await r.json(); } catch (e) { return; }
  drawMine(body && body.live);
  hcOweFrom(MINE, 200, body);
}

if (mine && MINE) { hcOweFed = true; poll(readMine, 60000); }

// THE FOLLOWED DRIVER'S NEXT RACE (14 Nov 2026, overlay plan 7.1, Asher:
// "Build those first"). Your next race needs the badge code; a family at
// home following by name had nothing to tell them when to come back. This
// is the same card for a FOLLOWED driver, from the public running order
// alone - the names in each line-up and the laptop's "about 20:42" - so it
// knows nothing the Schedule page does not already show. Said with their
// name ("Mia's next race"), never "Your", so following somebody and being
// them never look the same (driver phone plan item 2). Nothing for a phone
// following nobody, following the driver it is signed in as (Your next
// race covers them), or a club that does not publish line-ups.
const fol = document.getElementById('fol');
let folDoc = null;
let folAt = '';

function folSignedInName() {
  try {
    const code = meCode();
    const d = code ? meDrivers().find((x) => x.c === code) : null;
    return d && d.n ? String(d.n) : '';
  } catch (e) { return ''; }
}

// What the card says for this driver in this running order, or null for no card.
function folNext(doc, who, publishedAt) {
  if (!doc || !who) return null;
  const ev = doc.event || {};
  if (ev.startedUtc && !hcDayIsTonight(doc, publishedAt)) return null;
  if (!doc.lineups) return null;
  const lines = Array.isArray(doc.lines) ? doc.lines : [];
  const has = (l) => Array.isArray(l.drivers) && l.drivers.some((n) => String(n) === who);
  const open = (l) => l.status === 'running' || l.status === 'next' || l.status === 'upcoming';
  let away = 0;
  for (const l of lines) {
    if (!open(l)) continue;
    if (has(l)) {
      const title = [l.className, l.description].filter(Boolean).join(' - ');
      const e = typeof l.estimate === 'string' ? l.estimate.trim() : '';
      const when = l.status !== 'running' && /^about /.test(e) ? e : '';
      const big = l.status === 'running' ? 'On track now'
        : away === 0 ? 'Up next'
        // Plain words under a heading that already says whose race it is.
        : away === 1 ? '1 race away'
        : away + ' races away';
      return { big: big, title: title, when: when, now: l.status === 'running', next: l.status !== 'running' && away === 0 };
    }
    away += 1;
  }
  if (lines.some(has)) return { big: who + '\\u2019s racing is done for tonight', title: '', when: '', done: true };
  return lines.length > 0 ? { big: who + ' isn\\u2019t in tonight\\u2019s running order', title: '', when: '', missing: true } : null;
}

function drawFol() {
  if (!fol) return;
  folAlertsCheck();
  const who = memory;
  const n = who && who !== folSignedInName() ? folNext(folDoc, who, folAt) : null;
  fol.textContent = '';
  fol.hidden = n === null;
  if (n === null) return;
  fol.className = 'lc' + (n.now || n.next ? ' next' : '');

  const h = document.createElement('h3');
  h.textContent = who + '\\u2019s next race';
  fol.appendChild(h);

  const big = document.createElement('div');
  big.className = 'lc-big';
  big.textContent = n.big;
  fol.appendChild(big);

  for (const text of [n.title, n.when]) {
    if (!text) continue;
    const p = document.createElement('div');
    p.textContent = text;
    fol.appendChild(p);
  }

  const where = n.now ? mineLink('Watch live', '/live') : n.done ? mineLink('See the results', '/results') : n.missing ? null : mineLink('See the running order', '/schedule');
  if (where) fol.appendChild(where);
  const share = document.createElement('div');
  share.className = 'fol-share';
  share.innerHTML = followShareButton(who, 'Send a link that follows ' + who);
  fol.appendChild(share);

  // FOLLOWER ALERTS (overlay plan 7.1): before their race, and their result.
  if (!n.done && !n.missing) {
    const alerts = document.createElement('div');
    alerts.className = 'fol-share';
    const on = folAlertsFor() === who;
    const b = document.createElement('button');
    b.type = 'button';
    b.className = 'fshare';
    b.id = 'folalerts';
    b.textContent = folAlertWords || (on ? 'Alerts on for ' + who + ' \u00b7 Turn off' : 'Tell me before ' + who + ' races');
    b.addEventListener('click', () => { if (folAlertsFor() === who) folAlertsOff(who); else folAlertsOn(who); });
    alerts.appendChild(b);
    fol.appendChild(alerts);
  }
}

// Which name this phone has follower alerts on for, kept on the phone.
const FOL_ALERTS_KEY = 'hg-follow-alerts-' + CLUB;
let folAlertWords = '';
function folAlertsFor() {
  try { return localStorage.getItem(FOL_ALERTS_KEY) || ''; } catch (e) { return ''; }
}
function folAlertsKeep(name) {
  try { if (name) localStorage.setItem(FOL_ALERTS_KEY, name); else localStorage.removeItem(FOL_ALERTS_KEY); } catch (e) { /* this visit only */ }
}
function folKeyBytes(text) {
  const t = String(text).replace(/-/g, '+').replace(/_/g, '/');
  const raw = atob(t + '='.repeat((4 - t.length % 4) % 4));
  const out = new Uint8Array(raw.length);
  for (let i = 0; i < raw.length; i++) out[i] = raw.charCodeAt(i);
  return out;
}
function folSay(words) { folAlertWords = words; drawFol(); setTimeout(() => { folAlertWords = ''; drawFol(); }, 6000); }
async function folPost(path, body) {
  const r = await fetch('/api/v1/c/' + encodeURIComponent(CLUB) + path, { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(body), cache: 'no-store' });
  let a = {};
  try { a = await r.json(); } catch (e) { /* no words */ }
  return { status: r.status, error: a && typeof a.error === 'string' ? a.error : '' };
}

// Signs this phone up for alerts about the driver it follows. Permission is
// asked inside the tap - an iPhone only asks from a tap, and only from the
// page added to its Home Screen (Apple's rule), which is said plainly.
function folAlertsOn(name) {
  const supported = typeof navigator === 'object' && 'serviceWorker' in navigator && typeof window.PushManager !== 'undefined' && typeof Notification === 'function';
  if (!supported) {
    folSay(/iPhone|iPad|iPod/.test(navigator.userAgent || '') ? 'On an iPhone: Share, then Add to Home Screen, then open it from there' : 'This browser can\u2019t show alerts');
    return;
  }
  let asked = null;
  try { asked = Notification.requestPermission(); } catch (e) { asked = null; }
  folSay('Setting up alerts\u2026');
  Promise.resolve(asked).then(async (answer) => {
    if ((answer || Notification.permission) !== 'granted') { folSay('Alerts are blocked for this page in the phone\u2019s settings'); return; }
    try {
      await navigator.serviceWorker.register('/c/' + encodeURIComponent(CLUB) + '/sw.js');
      const reg = await navigator.serviceWorker.ready;
      const k = await fetch('/api/v1/c/' + encodeURIComponent(CLUB) + '/push/key', { cache: 'no-store' }).then((r) => r.json());
      if (!k || typeof k.key !== 'string') throw new Error('no key');
      let sub = await reg.pushManager.getSubscription();
      if (!sub) sub = await reg.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: folKeyBytes(k.key) });
      const a = await folPost('/push/follow/subscribe', { name, sub: sub.toJSON(), kinds: ['race', 'result'] });
      if (a.status === 200) { folAlertsKeep(name); folSay('Alerts on: we\u2019ll tell you before ' + name + ' races, and their result'); }
      else folSay(a.error || 'Alerts couldn\u2019t be set up just now');
    } catch (e) {
      folSay('Alerts couldn\u2019t be set up just now');
    }
  });
}

// Takes this phone off a name's alerts (the phone keeps its own push
// sign-up: a driver's own alerts may be using it too).
async function folAlertsOff(name) {
  folAlertsKeep('');
  try {
    const reg = await navigator.serviceWorker.getRegistration('/c/' + encodeURIComponent(CLUB) + '/sw.js');
    const sub = reg ? await reg.pushManager.getSubscription() : null;
    if (sub) await folPost('/push/follow/unsubscribe', { name, sub: { endpoint: sub.endpoint } });
  } catch (e) { /* the relay forgets a gone phone on its own */ }
  folSay('Alerts off for ' + name);
}

// Following somebody else takes the alerts off the one before.
function folAlertsCheck() {
  const was = folAlertsFor();
  if (was && was !== memory) folAlertsOff(was);
}

async function readFol() {
  if (!memory) { folDoc = null; drawFol(); return; }
  const answer = await grab('/snapshot/programme').catch(() => null);
  // A busy relay or no signal keeps what is on screen.
  if (answer === null || (answer.missing && answer.status !== 404)) return;
  folDoc = answer.missing ? null : (answer.body && answer.body.body) || null;
  folAt = !answer.missing && answer.body && typeof answer.body.publishedAt === 'string' ? answer.body.publishedAt : '';
  drawFol();
}

if (fol) {
  poll(readFol, 30000);
  // Following somebody else, or nobody, is a tap on a name: redraw from
  // what is already read rather than waiting for the next read.
  document.addEventListener('click', () => setTimeout(() => {
    if (folDoc === null && memory) readFol(); else drawFol();
  }, 0));
}

// THE "YOU" STRIP that was here (30 Oct 2026, relay navigation round 6:
// a remembered driver's best finish, standings place and newest
// achievement) went on 6 Nov 2026, asked for by Asher: "remove the You,
// driver card from home". Me has all three.
`;


/**
 * HOME, REIMAGINED (5 Nov 2026, Asher: "Plan on reimagining what the home tab
 * does. it's under utilized right now", then "build it all"). Home answers
 * "what should I do right now?", and changes through the night:
 *
 *   - the hero card says who is leading, who is on the line next, and when
 *     tonight's racing is done (in HOME_JS's load);
 *   - Your next race also carries marshal duty, the pack on charge and the
 *     qualifying place (drawMine, in HOME_ME_JS);
 *   - Club updates, moved here from the driver's night;
 *   - Tonight in numbers, Moments, Season at a glance and Sponsor of the
 *     night, below.
 */
const HOME_PLUS_JS = `
// Shared with HOME_JS's load and the recap. var, not let: load can run
// before this part of the script has.
var homeLines = [];
var homeTracks = [];

// The race night a moment belongs to: six in the morning to six the next,
// the same turn the laptop files a night by. yyyy-mm-dd, in the club's zone.
// WHY (23 Nov 2026, bug hunt 24): the day was read on the phone's own clock,
// so for a far-away parent (a UK club watched from Sydney) the phone's six
// in the morning fell mid-evening at the club: the key moved to the next day
// while the laptop's night had not, and Tonight in numbers, Moments and
// "racing done for tonight" lost the races before it. Read in the club's
// zone (hcYmd, as hcIsTonight does); the phone's day only without one.
function nightOf(ms) {
  const d = new Date(ms - 6 * 3600000);
  const club = typeof hcYmd === 'function' ? hcYmd(d) : '';
  if (/^[0-9]{4}-[0-9]{2}-[0-9]{2}$/.test(club)) return club;
  return d.getFullYear() + '-' + String(d.getMonth() + 1).padStart(2, '0') + '-' + String(d.getDate()).padStart(2, '0');
}

function tonightKey() {
  return nightOf(Date.now());
}

function startedTonight(l) {
  const t = Date.parse(String(l && l.startedUtc || ''));
  return Number.isFinite(t) && nightOf(t) === tonightKey();
}

function doneTonight(lines) {
  return Array.isArray(lines) && lines.length > 0 && lines.every((l) => l && l.status === 'done') && lines.some(startedTonight);
}

function heroLeader(s) {
  const rows = s && Array.isArray(s.standings) ? s.standings : [];
  const top = rows[0];
  if (!top || typeof top.name !== 'string' || top.name === '') return '';
  return '<span class="when">Leading: ' + esc(top.name) + '</span>';
}

function heroLineup(l) {
  const names = Array.isArray(l && l.drivers) ? l.drivers.filter((n) => typeof n === 'string' && n !== '') : [];
  if (names.length === 0) return '';
  return '<span class="when">' + names.length + (names.length === 1 ? ' driver' : ' drivers') +
    (names.length <= 6 ? ': ' + names.map((n) => esc(n)).join(', ') : '') + '</span>';
}

// A line's time as the club typed it ("7:30 pm", "19.30"), on the day it
// started. NaN for anything else.
function planAt(text, dayOf) {
  const t = String(text || '').trim().toLowerCase();
  const pm = t.endsWith('pm');
  const am = t.endsWith('am');
  const core = (pm || am ? t.slice(0, -2) : t).trim().replace('.', ':');
  const bits = core.split(':');
  if (bits.length !== 2 || bits[1].length !== 2) return NaN;
  let h = Number(bits[0]);
  const m = Number(bits[1]);
  if (!Number.isInteger(h) || !Number.isInteger(m)) return NaN;
  if (pm && h < 12) h += 12;
  if (am && h === 12) h = 0;
  if (h > 23 || m > 59) return NaN;
  // On whichever day - the one before, the same or the one after - puts it
  // nearest dayOf (2026-11-05, Bug hunt 11): a night past midnight read a
  // 23:55 line started at 00:10 as 1425 min ahead. The laptop's
  // ScheduleDrift.MinutesOff does the same.
  let best = NaN;
  for (const shift of [-1, 0, 1]) {
    const d = new Date(dayOf);
    d.setDate(d.getDate() + shift);
    d.setHours(h, m, 0, 0);
    const t = d.getTime();
    if (!Number.isFinite(best) || Math.abs(t - dayOf) < Math.abs(best - dayOf)) best = t;
  }
  return best;
}

// Minutes behind (negative: ahead) by the latest line that has started, or null.
function behindBy(lines) {
  let late = null;
  let latest = -Infinity;
  for (const l of lines) {
    const started = Date.parse(String(l && l.startedUtc || ''));
    if (!Number.isFinite(started) || started < latest) continue;
    const planned = planAt(l.time, started);
    if (!Number.isFinite(planned)) continue;
    latest = started;
    late = Math.round((started - planned) / 60000);
  }
  return late;
}

// ---------------------------------------------------- tonight in numbers

function drawTonight() {
  const box = document.getElementById('tonight');
  if (!box) return;
  const lines = Array.isArray(homeLines) ? homeLines : [];
  const ran = lines.filter(startedTonight);
  const night = nightHeld && nightHeld.day === tonightKey() ? nightHeld : null;

  if (ran.length === 0 && night === null) {
    box.hidden = true;
    box.textContent = '';
    return;
  }

  const drivers = new Set();
  for (const l of ran.length > 0 ? lines : []) {
    for (const n of Array.isArray(l.drivers) ? l.drivers : []) {
      if (typeof n === 'string' && n.trim() !== '') drivers.add(n.trim().toLowerCase());
    }
  }

  const done = ran.filter((l) => l.status === 'done').length;
  const races = Math.max(done, night ? night.sessions.filter((x) => x.type === 'Race').length : 0);
  const late = ran.length > 0 ? behindBy(lines) : null;
  const left = lines.filter((l) => l.status === 'next' || l.status === 'upcoming').length;

  const tiles = [];
  tiles.push(['Races run', String(races)]);
  if (left > 0 && ran.length > 0) tiles.push(['Still to run', String(left)]);
  if (drivers.size > 0) tiles.push(['Drivers', String(drivers.size)]);
  if (night && night.fast) tiles.push(['Fastest lap', lap(night.fast.ms)]);
  if (late !== null) tiles.push(['Schedule', Math.abs(late) <= 2 ? 'On time' : late > 0 ? late + ' min behind' : (-late) + ' min ahead']);

  box.innerHTML = '<h3>Tonight in numbers</h3><div class="tn-grid">' +
    tiles.map((t) => '<div class="tn"><b>' + esc(t[1]) + '</b><span>' + esc(t[0]) + '</span></div>').join('') + '</div>' +
    (night && night.fast ? '<p class="when">Fastest lap by ' + esc(night.fast.name) + (night.fast.label ? ' in ' + esc(night.fast.label) : '') + '</p>' : '');
  box.hidden = false;
}

// --------------------------------------------------------------- moments

// The best of tonight, as it happens: photo finishes, a lap record broken
// tonight and achievements earned tonight - each a tap from its results.
function drawMoments() {
  const box = document.getElementById('moments');
  if (!box) return;
  const today = tonightKey();
  const night = nightHeld && nightHeld.day === today ? nightHeld : null;
  const rows = [];

  if (night) {
    for (const c of (night.close || []).slice(0, 3)) {
      rows.push('<li><span class="title">Photo finish' + (c.label ? ' &middot; ' + esc(c.label) : '') + '</span>' +
        '<span class="when">' + esc(c.won) + ' by ' + (c.by / 1000).toFixed(2) + 's from ' + esc(c.second) + '</span></li>');
    }
  }

  for (const t of Array.isArray(homeTracks) ? homeTracks : []) {
    const rec = t && t.record;
    const at = rec ? Date.parse(String(rec.setUtc || '')) : NaN;
    if (rec && Number(rec.ms) > 0 && Number.isFinite(at) && nightOf(at) === today) {
      rows.push('<li><span class="title">New lap record &middot; ' + esc(t.name) + '</span>' +
        '<span class="when">' + esc(lap(Number(rec.ms))) + (rec.holder ? ' by ' + esc(rec.holder) : '') + '</span></li>');
    }
  }

  if (night) {
    for (const r of earnedThatNight(night).slice(0, 3)) {
      rows.push('<li><span class="title">Achievement</span>' +
        '<span class="when">' + esc(r.name) + ' &middot; ' + esc(badgeName(r.id)) + '</span></li>');
    }
  }

  if (rows.length === 0) {
    box.hidden = true;
    box.textContent = '';
    return;
  }

  box.innerHTML = '<h3>Tonight&rsquo;s moments</h3><ul class="list">' + rows.join('') +
    '</ul><a class="page wide hp-go" href="' + BASE + '/results#d=' + encodeURIComponent(today) + '">Tonight&rsquo;s results</a>';
  box.hidden = false;
}

// ------------------------------------------------------ season at a glance

function drawSeason() {
  const box = document.getElementById('season');
  if (!box) return;
  const seasons = standingsDoc && Array.isArray(standingsDoc.seasons) ? standingsDoc.seasons : [];
  const shown = seasons.filter((x) => x && Array.isArray(x.standings) && x.standings.length > 0).slice(0, 3);

  if (shown.length === 0) {
    box.hidden = true;
    box.textContent = '';
    return;
  }

  box.innerHTML = '<h3>Season at a glance</h3>' + shown.map((x) =>
    (shown.length > 1 || x.name ? '<p class="sg-name">' + esc(x.name || 'Season') + '</p>' : '') +
    '<ol class="sg">' + x.standings.slice(0, 3).map((r) =>
      '<li><span class="sg-pos">' + esc(ordinal(r.pos)) + '</span><span class="sg-who">' + esc(r.name) + '</span>' +
      '<span class="sg-pts">' + esc(r.points) + ' pts</span></li>').join('') + '</ol>').join('') +
    '<a class="page wide hp-go" href="' + BASE + '/standings">Full standings</a>';
  box.hidden = false;
}

// ----------------------------------------------------------- club updates

// The club's news (moved from the driver's night, 5 Nov 2026). Got it hides
// it on this phone against these very words - the same key the night page
// kept, so news a driver already hid there stays hidden here.
function updatesParts() {
  try {
    const parts = JSON.parse(document.body.dataset.updates || '[]');
    return Array.isArray(parts)
      ? parts.filter((x) => x && typeof x.words === 'string' && x.words !== '')
        .map((x) => [typeof x.heading === 'string' ? x.heading : '', x.words])
      : [];
  } catch (e) {
    return [];
  }
}

function updatesMark(parts) {
  let h = 5381;
  const text = JSON.stringify(parts);
  for (let i = 0; i < text.length; i++) h = ((h * 33) ^ text.charCodeAt(i)) >>> 0;
  return h.toString(36);
}

let updatesOpen = false;

function drawUpdates() {
  const into = document.getElementById('up');
  if (!into) return;
  const parts = updatesParts();
  const key = 'hc-updates-done:' + CLUB + ':' + updatesMark(parts);
  let gone = false;
  try { gone = localStorage.getItem(key) === '1'; } catch (e) { /* shown, then */ }
  into.textContent = '';
  if (gone || parts.length === 0) return;

  // FOLDED LIKE THE GUIDE (7 Nov 2026, Asher: "the club notes card should
  // be small and expand like the newcomer card"): one short strip - an
  // icon, Club updates, how many and how long they take - that opens to
  // the whole news, and stays as it was left while this page is open.
  const card = document.createElement('details');
  card.className = 'guide updates';
  card.open = updatesOpen;
  card.addEventListener('toggle', () => { updatesOpen = card.open; });
  const bar = document.createElement('summary');
  bar.className = 'gbar';
  const icon = document.createElement('span');
  icon.className = 'gico';
  icon.setAttribute('aria-hidden', 'true');
  icon.innerHTML = '<svg viewBox="0 0 24 24"><path d="M4 10v4h3l6 4V6L7 10H4zM16 9a4 4 0 0 1 0 6"/></svg>';
  bar.appendChild(icon);
  const text = document.createElement('span');
  text.className = 'gtx';
  const title = document.createElement('b');
  title.textContent = 'Club updates';
  text.appendChild(title);
  const words = parts.map((p) => p.join(' ')).join(' ').split(' ').filter(Boolean).length;
  const sub = document.createElement('span');
  sub.className = 'gsub';
  sub.textContent = parts.length + (parts.length === 1 ? ' update' : ' updates') + ' \\u00b7 ' + Math.max(1, Math.ceil(words / 200)) + ' min read';
  text.appendChild(sub);
  bar.appendChild(text);
  const chev = document.createElement('span');
  chev.className = 'gchev';
  chev.setAttribute('aria-hidden', 'true');
  chev.innerHTML = '<svg viewBox="0 0 24 24"><path d="M6 9l6 6 6-6"/></svg>';
  bar.appendChild(chev);
  card.appendChild(bar);

  const list = document.createElement('dl');
  for (const pair of parts) {
    if (pair[0] !== '') {
      const t = document.createElement('dt');
      t.textContent = pair[0];
      list.appendChild(t);
    }
    const w = document.createElement('dd');
    w.textContent = pair[1];
    list.appendChild(w);
  }
  card.appendChild(list);

  const done = document.createElement('button');
  done.type = 'button';
  done.className = 'go quiet gdone';
  done.textContent = 'Got it - hide this';
  done.addEventListener('click', () => {
    try { localStorage.setItem(key, '1'); } catch (e) { /* this visit only */ }
    card.remove();
  });
  card.appendChild(done);
  into.appendChild(card);
}

// ------------------------------------------------------ sponsor of the night

// One sponsor at a time, in turn every ten minutes, counted exactly as Live
// counts its sponsors card (SPONSORS_JS) and on the same once-a-half-hour
// key, so a phone that has both open is one view, not two.
const SP_SEEN_KEY = 'hg-spseen-' + CLUB;
let spList = [];

// What the relay made of it, as on Live (bug hunt 14): 'done' for a yes or
// a no that would never change, 'again' for busy (429), broken (5xx) or
// out of reach.
function spTell(what) {
  try {
    return fetch('/api/v1/c/' + encodeURIComponent(CLUB) + '/sponsors/seen', {
      method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(what), cache: 'no-store', keepalive: true,
    }).then((r) => (r.status === 429 || r.status >= 500 ? 'again' : 'done'), () => 'again');
  } catch (e) { return Promise.resolve('again'); }
}

function spSeenRead() {
  try { const o = JSON.parse(localStorage.getItem(SP_SEEN_KEY) || '{}'); if (o && typeof o === 'object' && !Array.isArray(o)) return o; } catch (e) { /* none */ }
  return {};
}

// Ids not to send yet, with when they may go: forever while one is on its
// way, then a minute after a busy or broken answer.
const SP_AGAIN_AFTER_MS = 60000;
const spNotBefore = new Map();

// WRITTEN DOWN ONLY ONCE ANSWERED (7 Nov 2026, bug hunt 14), as on Live:
// the half-hour stamp used to go in before the view was sent, so one the
// relay turned away was never sent again. A busy or failed send now leaves
// it due, tried again a minute on.
function spCount(id) {
  const now = Date.now();
  if (document.hidden || spNotBefore.get(id) > now) return;
  if (Number(spSeenRead()[id]) > now - 30 * 60000) return;
  spNotBefore.set(id, Infinity);
  spTell({ seen: [id] }).then((answer) => {
    if (answer !== 'done') {
      spNotBefore.set(id, Date.now() + SP_AGAIN_AFTER_MS);
      return;
    }
    spNotBefore.delete(id);
    const was = spSeenRead();
    const at = Date.now();
    const kept = {};
    for (const k of Object.keys(was)) if (Number(was[k]) > at - 30 * 60000) kept[k] = was[k];
    kept[id] = now;
    try { localStorage.setItem(SP_SEEN_KEY, JSON.stringify(kept)); } catch (e) { /* counted again next time */ }
  });
}

function drawSponsor() {
  const box = document.getElementById('spnight');
  if (!box) return;
  if (spList.length === 0) {
    box.hidden = true;
    box.textContent = '';
    return;
  }
  const s = spList[Math.floor(Date.now() / 600000) % spList.length];
  const url = typeof s.url === 'string' && (s.url.indexOf('https://') === 0 || s.url.indexOf('http://') === 0) ? s.url : '';

  box.textContent = '';
  const h = document.createElement('h3');
  h.textContent = 'Sponsor of the night';
  box.appendChild(h);

  const one = document.createElement(url ? 'a' : 'div');
  one.className = 'sp';
  if (url) {
    one.href = url;
    one.target = '_blank';
    one.rel = 'noopener sponsored';
    one.addEventListener('click', () => spTell({ tap: s.id }));
  }
  if (typeof s.picture === 'string' && s.picture.indexOf('data:image/') === 0) {
    const img = document.createElement('img');
    img.src = s.picture;
    img.alt = String(s.name || '');
    one.appendChild(img);
  } else {
    const name = document.createElement('b');
    name.className = 'spname';
    name.textContent = String(s.name || '');
    one.appendChild(name);
  }
  if (s.tagline) {
    const line = document.createElement('span');
    line.className = 'spline';
    line.textContent = String(s.tagline);
    one.appendChild(line);
  }
  box.appendChild(one);
  box.hidden = false;
  spCount(s.id);
}

async function loadSponsor() {
  const answer = await grab('/snapshot/sponsors').catch(() => null);
  if (answer === null) return;
  // WHY (23 Nov 2026, bug hunt 24): only a 404 is "no sponsors". A busy or
  // broken relay (429, or a 5xx with no copy on this phone) hid the card for
  // five minutes, and those views went uncounted, although the sponsors were
  // still published; it keeps what it shows, as Live's sponsors card does.
  if (answer.missing && answer.status !== 404) return;
  const doc = !answer.missing && answer.body ? answer.body.body : null;
  spList = doc && Array.isArray(doc.sponsors)
    ? doc.sponsors.filter((x) => x && typeof x.id === 'string' && x.id !== '' && typeof x.name === 'string' && x.name !== '')
    : [];
  drawSponsor();
}

drawUpdates();
poll(loadSponsor, 300000);
`;

const HOME_JS = `${CLOCK_JS}
const now = document.getElementById('now');
const recap = document.getElementById('recap');
const trackList = document.getElementById('tracks');
const newbie = document.getElementById('newbie');
const BASE = '/c/' + encodeURIComponent(CLUB);
const LIVE = ['Staging', 'Countdown', 'Racing'];

// The relay keeps the last frame it was given. A laptop that closed in
// the middle of a heat leaves "Racing" behind it for good, so a frame
// only counts as live while it is fresh - they arrive every second while
// anything is running.
const STALE_MS = 120000;

function lineTitle(l) {
  return [l.className, l.description].filter(Boolean).join(' - ') || 'Next session';
}

// Hides an empty section together with the heading above it.
function section(el, html) {
  el.innerHTML = html;
  el.style.display = html ? '' : 'none';
  const heading = el.previousElementSibling;
  if (heading && heading.classList.contains('day')) heading.style.display = html ? '' : 'none';
}

function ordinal(value) {
  const n = Math.round(Number(value));
  if (!(n > 0)) return '';
  const teen = n % 100 >= 11 && n % 100 <= 13;
  return n + (teen ? 'th' : ({ 1: 'st', 2: 'nd', 3: 'rd' })[n % 10] || 'th');
}

function sameName(a, b) {
  return String(a ?? '').trim().toLowerCase() === String(b ?? '').trim().toLowerCase();
}

// A race night as its own heading - "Tue 28 Oct" - from the index's
// yyyy-mm-dd. Noon UTC, drawn as UTC, so neither the phone's zone nor the
// club's (CLOCK_JS draws dates in the club's) can move it a day.
function nightName(iso) {
  const d = new Date(String(iso) + 'T12:00:00Z');
  return isNaN(d) ? '' : d.toLocaleDateString([], { weekday: 'short', day: 'numeric', month: 'short', timeZone: 'UTC' });
}

// HOME CHANGES WITH THE NIGHT (30 Oct 2026, relay navigation round 6,
// Asher's pick). Racing now: what is on track or up next, and nothing
// that Live and Schedule already show in full. Before a night: the
// club's own preview is the main card. In between: how the last race
// night went. The recap only shows while nothing is on and no preview
// is up - quiet is that, set by load() and read by drawRecap().
let quiet = false;

// THE PREVIEW, AND THE EXPIRY THE PAGE HONOURS RATHER THAN THE RELAY.
//
// A preview is the one document on this relay that goes wrong by itself:
// left up it describes a meeting in the future tense hours after it
// finished. The laptop takes it down when the meeting starts - but the
// case that actually matters is the laptop NEVER COMING BACK, because it
// was packed up and taken home, and that is the one the laptop cannot fix.
// So the document carries its own 'until' and this decides.
//
// Empty text is a withdrawal, not an error: the laptop replaces a preview
// with an empty one rather than dropping the channel, because dropping
// would leave the last one standing for good.
function previewHtml(answer) {
  if (answer === null || answer.missing) return '';
  const b = answer.body && answer.body.body ? answer.body.body : {};
  const text = typeof b.text === 'string' ? b.text.trim() : '';
  if (text === '') return '';

  // A bad or missing date reads as expired. The other way round - treating
  // an unreadable date as "stands forever" - is how a preview from March
  // is still on a club's front page in June.
  const until = Date.parse(String(b.until || ''));
  if (!Number.isFinite(until) || Date.now() > until) return '';

  // DOUBLE-BACKSLASHED, because this lives in a template literal: one
  // backslash would be eaten there and the regex would carry a real
  // newline, which is a syntax error that stops the whole page running.
  // Same reason img() doubles the slash in its data: test.
  //
  // AND THE FIRST VERSION OF THIS COMMENT HAD THE BUG IN IT - it wrote
  // the escape out to explain it, the template literal ate it, and the
  // comment broke across two lines and took the page with it. So the
  // explanation says it in words.
  const paragraphs = text.split(/\\n\\s*\\n/).map((one) => one.trim()).filter(Boolean);
  return '<div class="hero next" style="cursor:default">' +
    '<span class="kicker">' + esc(b.kicker || 'Coming up') + '</span>' +
    '<span class="big">' + esc(b.title || 'Next race day') + '</span>' +
    (b.when ? '<span class="when">' + esc(b.when) + '</span>' : '') +
    '</div>' +
    '<div class="card">' + paragraphs.map((one) => '<p class="note">' + esc(one) + '</p>').join('') + '</div>';
}

// THE NEXT RACE NIGHT (12 Nov 2026, setup plan D13: the club announces its
// next night). A card of its own above everything else on Home, because
// "when do we race next, and in what" is the question a club is asked most
// between nights - and, when the night is called off, the one place a
// driver about to load the car will look before setting out.
//
// The same expiry rule as the preview, for the same reason: the laptop
// that put it up may be packed away and never take it down, and a "next
// race night" from three weeks ago is worse than none. A missing or
// unreadable 'until' reads as expired.
//
// Called off draws instead of the night, never beside it: a card saying
// Juniors, Stock and Mod at 19:00 next to one saying it is off leaves the
// driver to work out which is true.
function nextNightHtml(answer) {
  if (answer === null || answer === undefined || answer.missing) return '';
  const b = answer.body && answer.body.body ? answer.body.body : null;
  if (!b || typeof b !== 'object') return '';
  const until = Date.parse(String(b.until || ''));
  if (!Number.isFinite(until) || Date.now() > until) return '';
  const word = (v) => (typeof v === 'string' ? v.trim() : '');
  const when = word(b.when);

  if (b.off === true) {
    const said = word(b.offText);
    return '<div class="hero off" style="cursor:default">' +
      '<span class="kicker">Called off</span>' +
      '<span class="big">' + esc('No racing ' + (when || 'at the next race night')) + '</span>' +
      (said ? '<p class="note bad">' + esc(said) + '</p>' : '') +
      '</div>';
  }

  // "Juniors, Stock and Mod": the way the club would say it out loud.
  const classes = (Array.isArray(b.classes) ? b.classes : []).map(word).filter(Boolean);
  const list = classes.length < 2 ? classes.join('') : classes.slice(0, -1).join(', ') + ' and ' + classes[classes.length - 1];
  const times = [
    word(b.entriesClose) ? esc('Entries close ' + hcHm(word(b.entriesClose))) : '',
    word(b.firstRace) ? esc('First race ' + hcHm(word(b.firstRace))) : '',
  ].filter(Boolean).join(' &middot; ') +
    // "NZDT" once after the times, only when the phone is somewhere else.
    (typeof hcZoneWord === 'function' && /^[0-9]{4}-[0-9]{2}-[0-9]{2}$/.test(word(b.day)) && (word(b.entriesClose) || word(b.firstRace))
      ? esc(hcZoneWord(new Date(word(b.day) + 'T12:00:00Z'))) : '');
  const title = word(b.title);
  // Taking entries: the card is a way in to say so (12 Nov 2026, Asher:
  // "theres no way to say you're coming to the next race... when you tap it
  // i just highlihts the card"). It opens Me on Tonight at its I'm coming
  // card, the classes to tick and the button - the Me tab's own address, so
  // a phone that has the driver goes straight to their night.
  // A button since 13 Nov 2026 (Asher: "the link for the coming? ask on the
  // next race day card should be a button, like the link to schedule
  // button"): the card itself stays still, and the way in is the same
  // pill as See the running order.
  // Once Me has put them down for this night, Dismiss instead of Coming?,
  // and the card goes for good once dismissed (16 Nov 2026, Asher: "if
  // marked coming on the home page change the coming? button to a dismiss
  // button that removes the card when clicked"). Me's own I'm coming card
  // stays, for a change of mind.
  const day = word(b.day);
  const stored = (p) => (typeof nnStored === 'function' ? nnStored(p) : '');
  if (day !== '' && stored('hg-nn-gone-') === day) return '';
  const coming = day !== '' && stored('hg-coming-') === day;
  const comingTo = !coming && b.takingEntries === true && typeof nextNightComingHref === 'function' ? nextNightComingHref() : '';
  return '<div class="hero next" style="cursor:default">' +
    '<span class="kicker">Next race night</span>' +
    '<span class="big">' + esc([title, when].filter(Boolean).join(' - ') || 'Next race night') + '</span>' +
    (list ? '<span class="when">' + esc(list) + '</span>' : '') +
    (times ? '<span class="when">' + times + '</span>' : '') +
    (word(b.venue) ? '<span class="when">' + esc(word(b.venue)) + '</span>' : '') +
    (comingTo ? '<a class="page wide hp-go nn-go" href="' + esc(comingTo) + '">Coming? Put yourself down</a>' : '') +
    (coming ? '<button class="page wide hp-go nn-gone" type="button" data-day="' + esc(day) + '">Dismiss</button>' : '') +
    // Into the phone's calendar (14 Nov 2026, driver phone plan item 10).
    (word(b.day) && typeof CLUB === 'string' && CLUB ? '<a class="page wide hp-go nn-cal" href="/c/' + encodeURIComponent(CLUB) + '/nextnight.ics" download>Add to calendar</a>' : '') +
    // Every night, subscribed to once (19 Nov 2026, item 10 step 3): a
    // webcal: address, so the phone's calendar keeps it up to date - a
    // night called off shows struck out. A quiet link under the button.
    (word(b.day) && typeof CLUB === 'string' && CLUB ? '<a class="linkish nn-feed" href="' + esc(typeof nightsFeedHref === 'function' ? nightsFeedHref() : '/c/' + encodeURIComponent(CLUB) + '/nights.ics') + '">Every race night in your calendar</a>' : '') +
    '</div>';
}

// The nights feed as a subscription: webcal:// on the relay's own host
// (https: is what a calendar fetches it with); the plain address on a
// local relay, which no phone calendar can reach anyway.
function nightsFeedHref() {
  const path = '/c/' + encodeURIComponent(CLUB) + '/nights.ics';
  try {
    if (location.protocol === 'https:' && location.host) return 'webcal://' + location.host + path;
  } catch (e) {}
  return path;
}

// This phone's note for this club: the day Me put them down for
// ('hg-coming-'), or the day Home's card was dismissed ('hg-nn-gone-').
function nnStored(prefix) {
  try { return typeof CLUB === 'string' && CLUB ? localStorage.getItem(prefix + CLUB) || '' : ''; } catch (e) { return ''; }
}

// Dismiss: the card goes now and stays gone for that night.
function nnWire(at) {
  const b = at.querySelector('.nn-gone');
  if (!b) return;
  b.addEventListener('click', () => {
    try { localStorage.setItem('hg-nn-gone-' + CLUB, String(b.getAttribute('data-day') || '')); } catch (e) { /* this visit only */ }
    at.innerHTML = '';
  });
}

// Me's I'm coming card: the Me tab's own link (their night once the phone
// has the driver), opened on Tonight with the card brought into view.
function nextNightComingHref() {
  const base = typeof BASE === 'string' ? BASE : '';
  const tab = typeof document !== 'undefined' && document.querySelector
    ? document.querySelector('nav.tabs a[href$="/mynight"], nav.tabs a[href*="/night#d="]')
    : null;
  const href = tab && tab.getAttribute('href') ? tab.getAttribute('href') : base + '/mynight';
  return href + (href.indexOf('#') >= 0 ? '&' : '#') + 's=tonight&go=coming';
}

// RACING TONIGHT? (14 Nov 2026, driver phone plan item 22). Home's "New
// here?" card explains the club; it didn't say what to do tonight. On a
// race night, for a phone with no driver signed in, three steps lead off
// Home: sign in, check in at the track, turn on alerts. Once a driver is
// signed in the card goes - their own page has the rest.
function drawRacingTonight(prog) {
  const at = document.getElementById('rtw');
  if (!at) return;
  const p = prog && !prog.missing && prog.body ? prog.body.body || {} : null;
  const ev = p && p.event ? p.event : null;
  const tonight = !!(ev && ev.startedUtc && hcDayIsTonight(p, prog.body.publishedAt));
  // From the poster's QR code (19 Nov 2026, item 22 step 4): counted, once
  // a page load, and greeted by the club's name.
  if (RTW_POSTER && !rtwPosterCounted) { rtwPosterCounted = true; if (typeof hcCount === 'function') hcCount('poster_opened'); }
  if (!tonight) { at.innerHTML = ''; return; }
  const me = BASE + '/mynight';
  const code = meCode();
  // SIGNED IN, EACH STEP TICKS (19 Nov 2026, item 22 step 5): the card
  // stays for a signed-in phone until the night's three steps are done,
  // each ticked as it is, then folds to one line for the rest of the night.
  // What this phone has done is asked (rtwProbe), never kept.
  if (code !== '') {
    if (rtwKnown.code !== code || Date.now() - rtwKnown.at > 60000) rtwProbe(code, prog);
    const k = rtwKnown.code === code ? rtwKnown : null;
    if (!k || k.at === 0) { at.innerHTML = ''; return; }
    const ciDone = k.open === false || k.inNow === true;
    if (ciDone && k.alerts) {
      at.innerHTML = '<p class="rtw-set" role="status">You\\u2019re all set for tonight \\u2713</p>';
      return;
    }
    at.innerHTML = '<section class="lc rtw"><h3>Racing tonight?</h3><ol class="rtw-steps">'
      + '<li class="done"><b>Signed in</b></li>'
      + (k.open === false ? '' : '<li' + (k.inNow ? ' class="done"' : '') + '><b>' + (k.inNow ? 'Checked in' : 'Check in') + '</b>'
        + (k.inNow ? '' : ' on your page once you\\u2019re at the track. <a class="more" href="' + me + '">Your page &rarr;</a>') + '</li>')
      + '<li' + (k.alerts ? ' class="done"' : '') + '><b>' + (k.alerts ? 'Alerts on' : 'Turn on alerts') + '</b>'
        + (k.alerts ? '' : ' on your page to hear when your race is next. <a class="more" href="' + me + '">Your page &rarr;</a>') + '</li>'
      + '</ol></section>';
    return;
  }
  const welcome = RTW_POSTER && CLUB_NAME ? '<p class="note">Welcome to ' + esc(CLUB_NAME) + '.</p>' : '';
  // New to the club (item 22 step 3): sign-up, only while the club takes them.
  const signup = document.body.dataset.signup === '1'
    ? '<p class="note">Not on the list? <a class="more" href="' + BASE + '/signup">Sign up &rarr;</a></p>' : '';
  at.innerHTML = '<section class="lc rtw"><h3>Racing tonight?</h3>' + welcome
    + (ev.name ? '<p class="note">' + esc(ev.name) + ' is on today.</p>' : '')
    + '<ol class="rtw-steps">'
    + '<li><b>Sign in</b> with the PIN the club emailed you, or the link on your badge. <a class="more" href="' + me + '">Sign in &rarr;</a></li>'
    + '<li><b>Check in</b> on your page once you\\u2019re at the track, so the desk puts you in the heats.</li>'
    + '<li><b>Turn on alerts</b> on your page to hear when your race is next. On an iPhone, add this page to your Home Screen first.</li>'
    + '</ol>' + signup + '</section>';
}

const RTW_POSTER = /[?&]from=poster(&|$)/.test(location.search || '');
let rtwPosterCounted = false;
// What a signed-in phone has done tonight: checked in (null when unknown),
// whether check-in is open at all, and whether this phone has alerts on.
let rtwKnown = { at: 0, code: '', inNow: null, open: true, alerts: false };
let rtwAsking = false;

async function rtwProbe(code, prog) {
  if (rtwAsking) return;
  rtwAsking = true;
  const next = { at: Date.now(), code: code, inNow: null, open: true, alerts: false };
  try {
    const r = await fetch('/api/v1/c/' + encodeURIComponent(CLUB) + '/checkin/one', {
      method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify({ id: code }), cache: 'no-store',
    });
    let b = {};
    try { b = await r.json(); } catch (e) { /* empty */ }
    if (r.status === 409 || r.status === 404) next.open = false;
    else if (r.status === 200 && b && b.driver) next.inNow = b.driver.checkedIn === true;
  } catch (e) { /* no signal: unknown */ }
  try {
    if (navigator.serviceWorker && typeof navigator.serviceWorker.getRegistration === 'function') {
      const reg = await navigator.serviceWorker.getRegistration('/c/' + encodeURIComponent(CLUB) + '/');
      const sub = reg && reg.pushManager ? await reg.pushManager.getSubscription() : null;
      // WHY (23 Nov 2026, bug hunt 24): the phone has one push sign-up, and
      // follower alerts ("Tell me before Mia races") make it too - and keep it
      // when turned off - so a driver whose own alerts were off was ticked
      // "Alerts on", told "You're all set for tonight", and then got no "your
      // race is next". The driver's own switch (Me's, 'hc-alerts:' + CLUB) has
      // to be on as well, with the phone still letting the page notify.
      let ownOn = false;
      try { ownOn = localStorage.getItem('hc-alerts:' + CLUB) === '1'; } catch (e) { /* off */ }
      const allowed = typeof Notification === 'undefined' || !Notification || Notification.permission === 'granted';
      next.alerts = ownOn && allowed && !!sub;
    }
  } catch (e) { /* no alerts here */ }
  rtwKnown = next;
  rtwAsking = false;
  drawRacingTonight(prog);
}

// LIVE ON YOUTUBE (14 Nov 2026, race video plan V2): under the On track
// card while the club's stream is on - the relay says so only while a piece
// is open and the laptop is still sending. Read fresh each time, never from
// a kept copy, so it is never "live" when it isn't. Watch opens Live with
// the player docked at the top (V4).
let homeLive = { at: 0, id: null, open: false, openOnly: false };
async function homeLiveVideo() {
  // Asked at most once a minute; Home redraws its card every poll.
  // WHY (28 Nov 2026, stream setup plan S4.8, N12): every 20 s while a
  // piece is open, so a link pasted mid-stream shows here inside half a
  // minute, not after a minute's wait on top of the laptop's.
  if (Date.now() - homeLive.at > (homeLive.open ? 20000 : 60000)) {
    let id = null;
    let open = false;
    let openOnly = false;
    try {
      const answer = await fetch('/api/v1/c/' + encodeURIComponent(CLUB) + '/video/live', { cache: 'no-store' });
      const body = answer.ok ? await answer.json() : null;
      id = body && typeof body.live === 'string' ? body.live : null;
      open = !!(body && (body.open === true || id));
      openOnly = !!(body && body.openOnly === true);
    } catch (e) { /* no signal: no button */ }
    homeLive = { at: Date.now(), id: id, open: open, openOnly: openOnly };
  }
  const live = homeLive.id;
  const hero = now.querySelector ? now.querySelector('.hero.live') : null;
  if (!live || !hero || now.querySelector('.hcvlive')) return;
  const a = document.createElement('a');
  a.className = 'go hcvlive';
  // Open-only (28 Nov 2026, stream setup plan S4.3): YouTube won't play the
  // stream on other sites, so the link goes to YouTube's own, not to Live's player.
  if (homeLive.openOnly && /^[A-Za-z0-9_-]{11}$/.test(live)) {
    a.className = 'go hcvlive hcvopen';
    a.href = 'https://www.youtube.com/watch?v=' + encodeURIComponent(live);
    a.target = '_blank';
    a.rel = 'noopener';
    a.textContent = '\\u{1F534} Live on YouTube now \\u00b7 Open in YouTube';
    a.setAttribute('aria-label', 'Open the club\\u2019s live stream in YouTube');
    a.addEventListener('click', () => hcCount('video_youtube_app'));
    const note = hcVideoOnYouTubeNote();
    note.classList.add('hcvlive');
    hero.insertAdjacentElement('afterend', note);
    hero.insertAdjacentElement('afterend', a);
    return;
  }
  a.href = BASE + '/live?watch=1';
  a.textContent = '\\u{1F534} Live on YouTube now \\u00b7 Watch';
  a.setAttribute('aria-label', 'Watch the club\\u2019s stream live, video from YouTube');
  a.addEventListener('click', () => hcCount('video_race_opened_home'));
  hero.insertAdjacentElement('afterend', a);
}

async function load() {
  const [state, prog, pre, nn] = await Promise.all([
    grab('/snapshot/state').catch(() => null),
    grab('/snapshot/programme').catch(() => null),
    grab('/snapshot/preview').catch(() => null),
    grab('/snapshot/nextnight').catch(() => null),
  ]);

  // The next race night's card, whatever else is on: a driver at tonight's
  // meeting is exactly who wants to know about the next one.
  const nnAt = document.getElementById('nn');
  if (nnAt) { nnAt.innerHTML = nextNightHtml(nn); nnWire(nnAt); }
  drawRacingTonight(prog);

  if (state === null && prog === null) {
    now.innerHTML = '<p class="note bad">Can’t reach the club’s live pages right now. This page keeps trying.</p>';
    return;
  }

  const frame = state && !state.missing ? state.body : null;
  const s = frame ? frame.body || {} : null;
  // On the relay's clock (bug hunt 24) - see hcRelayAge.
  const fresh = frame !== null && hcRelayAge(Date.parse(frame.publishedAt)) < STALE_MS;
  const p = prog && !prog.missing ? prog.body.body || {} : null;
  const lines = p && Array.isArray(p.lines) ? p.lines : [];
  const running = lines.find((l) => l.status === 'running');
  const next = lines.find((l) => l.status === 'next');
  const ev = p && p.event ? p.event : null;
  const live = s && fresh && LIVE.includes(String(s.state));

  // A line that is only 'next' is not racing: a club that has built
  // tomorrow's rounds has a 'next' line all the night before, which is
  // exactly when the preview is meant to show. The laptop withdraws it
  // once the first race is filed, and its own expiry covers the rest.
  const coming = live || running ? '' : previewHtml(pre);

  if (live) {
    now.innerHTML = '<a class="hero live" href="' + BASE + '/live">' +
      '<span class="kicker">On track now</span>' +
      '<span class="big">' + esc(running ? lineTitle(running) : s.state) + '</span>' +
      '<span class="when">' + esc(s.state) + (s.countdown ? ' &middot; ' + esc(s.countdown) : '') +
      ' &middot; follow it live &rarr;</span>' + heroLeader(s) + '</a>';
    void homeLiveVideo();
  } else if (coming) {
    now.innerHTML = coming;
  } else if (next && !running) {
    // No Up next card (6 Nov 2026, Asher: "remove the up next card right
    // below the hero card on home"): Schedule has the running order.
    now.innerHTML = '';
  } else if (running) {
    const l = running;
    now.innerHTML = '<a class="hero next" href="' + BASE + '/schedule">' +
      '<span class="kicker">On now</span>' +
      '<span class="big">' + esc(lineTitle(l)) + '</span>' +
      '<span class="when">' + (l.time ? esc(hcHm(l.time)) + ' &middot; ' : '') + 'see the full schedule &rarr;</span>' + heroLineup(l) + '</a>';
  } else if (doneTonight(lines)) {
    // Tonight's racing is over (5 Nov 2026): say so, and where the results are.
    now.innerHTML = '<a class="hero" href="' + BASE + '/results">' +
      '<span class="kicker">' + (ev && ev.name ? esc(ev.name) : 'Tonight') + '</span>' +
      '<span class="big">That\\'s racing done for tonight</span>' +
      '<span class="when">See tonight\\'s results &rarr;</span></a>';
  } else {
    const usual = now.dataset.when || '';
    now.innerHTML = '<div class="hero">' +
      '<span class="kicker">' + (ev && ev.name ? esc(ev.name) : 'Welcome') + '</span>' +
      '<span class="big">No racing right now</span>' +
      (usual ? '<span class="when">We race ' + esc(usual) + '</span>' : '') + '</div>';
  }

  quiet = !live && !running && !next && !coming;
  homeLines = lines;
  drawRecap();
  drawTonight();
  touched();
}

// ---------------------------------------------------------- last night

// What the recap and the You strip read, held between polls.
let nightHeld = null;
let standingsDoc = null;
let achievementsDoc = null;
let badgeNames = null;
let badgesAt = 0;

// THE LAST RACE NIGHT, CHEAPLY. The results index's newest year names
// every session of every night, newest night first, with its winner; the
// fastest lap needs that night's own results, read once by id. All of it
// is read again only when the newest year's index changes, so the five
// minute poll is one small meta read on a quiet day.
let nightSig = null;

async function lastNight() {
  const meta = await grab('/collection/resultsindex?meta=1').catch(() => null);

  if (meta === null || meta.missing || !Array.isArray(meta.body.items) || meta.body.items.length === 0) return nightHeld;

  const items = meta.body.items.slice().sort((a, b) => String(b.id).localeCompare(String(a.id)));
  // Its size too: two writes inside the same second are the same time.
  const sig = items[0].id + '@' + items[0].publishedAt + '/' + items[0].bytes;

  if (sig === nightSig) return nightHeld;

  const year = await grab('/collection/resultsindex/' + encodeURIComponent(items[0].id)).catch(() => null);

  if (year === null || year.missing) return nightHeld;

  const doc = year.body.body || {};
  const days = Array.isArray(doc.days) ? doc.days : [];
  const all = Array.isArray(doc.sessions) ? doc.sessions : [];
  const first = days[0];

  if (!first) {
    nightSig = sig;
    nightHeld = null;
    return null;
  }

  const sessions = (Array.isArray(first.sessions) ? first.sessions : [])
    .map((i) => all[i])
    .filter((x) => x && typeof x === 'object');
  const ids = sessions.map((x) => String(x.id || '')).filter(Boolean).slice(0, 50);
  let fast = null;
  const close = [];
  const raceIds = new Set(sessions.filter((x) => x.type === 'Race').map((x) => String(x.id || '')));
  // 2026-11-05, Bug hunt 11: a results read that failed (busy - a paddock
  // of phones on one address gets 429s - or the connection dropped) was
  // kept as the night, with no fastest lap and no photo finishes, until
  // the club next published. The night still shows from the index, but
  // like a failed year read it is not marked read, so the next poll asks
  // again. A 404 is an answer, as grab keeps it.
  let readAll = true;

  if (ids.length > 0) {
    const answer = await grab('/collection/results?ids=' + ids.map(encodeURIComponent).join(',')).catch(() => null);
    if (answer === null || (answer.missing && answer.status !== 404)) readAll = false;
    const list = answer && !answer.missing && Array.isArray(answer.body.items) ? answer.body.items : [];

    for (const item of list) {
      const b = item && item.body || {};
      for (const r of Array.isArray(b.results) ? b.results : []) {
        const ms = Number(r && r.fastLapMs);
        if (ms > 0 && r.name && (fast === null || ms < fast.ms)) fast = { ms, name: r.name, label: b.label || '' };
      }
      // A photo finish (5 Nov 2026, Moments): first and second on the same
      // lap, under a second and a half apart at the flag.
      if (raceIds.has(String(item && item.id || ''))) {
        const top = (Array.isArray(b.results) ? b.results : []).filter((r) => r && Number(r.pos) > 0)
          .sort((x, y) => Number(x.pos) - Number(y.pos));
        const a = top[0];
        const c = top[1];
        const gap = a && c ? Number(c.elapsedMs) - Number(a.elapsedMs) : NaN;
        if (a && c && Number(a.laps) > 0 && Number(a.laps) === Number(c.laps) && Number(a.elapsedMs) > 0 && gap >= 0 && gap < 1500) {
          close.push({ label: b.label || '', won: a.name, second: c.name, by: gap });
        }
      }
    }
  }

  if (readAll) nightSig = sig;
  nightHeld = { day: String(first.day || ''), sessions, fast, close };
  return nightHeld;
}

// The night's finals and their winners: every race called a main or a
// final, in the order they ran. A club that names neither gets its last
// four races, which on most nights are the ones that decided it.
// (10 Nov 2026, bug hunt 16) The index already lists a night's sessions in
// the order they started. They were sorted again by their "HH:mm" start,
// which has no date, so a B-main at 00:15 on a night that ran late went
// ahead of the 19:00 heats - and a club with no mains lost its last races
// from the four. Index order is kept as it comes.
function winners(night) {
  const races = night.sessions.filter((x) => x.type === 'Race' && x.won);
  const finals = races.filter((x) => /\\b(main|final)/i.test(String(x.label)));
  return finals.length > 0 ? finals : races.slice(-4);
}

// Who leads each season (a club with several runs one per class), and by
// how much - at most three, which is as many as a phone shows at a glance.
function leaders() {
  const seasons = standingsDoc && Array.isArray(standingsDoc.seasons) ? standingsDoc.seasons : [];
  return seasons.map((season) => {
    const rows = Array.isArray(season.standings) ? season.standings : [];
    const top = rows[0];
    if (!top || !top.name) return null;
    const second = rows[1];
    const clear = second ? Number(top.points) - Number(second.points) : NaN;
    return { season: season.name || '', name: top.name, points: top.points, clear };
  }).filter(Boolean).slice(0, 3);
}

// Achievements earned on that night: from its six in the morning to the
// next, the same turn the laptop files a night's races by.
function earnedThatNight(night) {
  const recent = achievementsDoc && Array.isArray(achievementsDoc.recent) ? achievementsDoc.recent : [];
  const start = new Date(night.day + 'T06:00:00').getTime();
  if (isNaN(start)) return [];
  return recent.filter((r) => {
    const t = Date.parse(String(r && r.whenUtc || ''));
    return r && r.name && t >= start && t < start + 86400000;
  }).slice(0, 5);
}

function badgeName(id) {
  return badgeNames && badgeNames.get(id) || String(id || 'Achievement');
}

function drawRecap() {
  const night = nightHeld;

  if (!quiet || night === null) {
    section(recap, '');
    return;
  }

  const head = recap.previousElementSibling;
  if (head && head.classList.contains('day')) head.textContent = 'Last race night' + (nightName(night.day) ? ' \\u00b7 ' + nightName(night.day) : '');

  const rows = [];

  for (const x of winners(night)) {
    rows.push('<li><span class="title">' + esc(x.label || 'Race') + '</span>' +
      '<span class="when">1st ' + nm(x.won) + '</span></li>');
  }

  if (night.fast) {
    rows.push('<li><span class="title">Fastest lap</span>' +
      '<span class="when">' + lap(night.fast.ms) + ' &middot; ' + nm(night.fast.name) + '</span>' +
      (night.fast.label ? '<span class="right">' + esc(night.fast.label) + '</span>' : '') + '</li>');
  }

  // Points leaders: on Season at a glance since 5 Nov 2026.
  for (const l of []) {
    rows.push('<li><span class="title">Points leader' + (l.season ? ' &middot; ' + esc(l.season) : '') + '</span>' +
      '<span class="when">' + nm(l.name) + ' &middot; ' + esc(l.points) + ' pts' +
      (Number.isFinite(l.clear) ? ' &middot; ' + esc(l.clear) + ' clear' : '') + '</span></li>');
  }

  for (const r of earnedThatNight(night)) {
    rows.push('<li><span class="title">New achievement</span>' +
      '<span class="when">' + nm(r.name) + ' &middot; ' + esc(badgeName(r.id)) + '</span></li>');
  }

  section(recap, rows.length === 0 ? '' : '<ul class="list">' + rows.join('') +
    '</ul><a class="page wide hp-go" href="' + BASE + '/results#d=' + encodeURIComponent(night.day) + '">All of that night\\'s results</a>');
}

async function loadRecap() {
  if (badgeNames === null || Date.now() - badgesAt > 600000) {
    const badges = await grab('/snapshot/badges').catch(() => null);
    if (badges && !badges.missing) {
      const list = Array.isArray(badges.body.body && badges.body.body.badges) ? badges.body.body.badges : [];
      badgeNames = new Map(list.map((b) => [b.id, b.name]));
      badgesAt = Date.now();
    }
  }

  const [night, standings, achievements] = await Promise.all([
    lastNight().catch(() => nightHeld),
    grab('/snapshot/standings').catch(() => null),
    grab('/snapshot/achievements').catch(() => null),
  ]);

  nightHeld = night;
  if (standings && !standings.missing) standingsDoc = standings.body.body || null;
  if (achievements && !achievements.missing) achievementsDoc = achievements.body.body || null;

  drawRecap();
  drawTonight();
  drawMoments();
  drawSeason();
}

// ------------------------------------------------------------- tracks

// THE CLUB'S TRACKS, ON HOME (30 Oct 2026, round 6, Asher: "move track
// there as well"). Each layout in a line - its picture, its lap record and
// who holds it, today's layout first - and the Tracks page itself, with
// the quickest drivers on each, one tap away.
async function loadTracks() {
  const answer = await grab('/snapshot/tracks').catch(() => null);

  // Only a 404 is "no tracks" (6 Nov 2026): a busy relay hid the card.
  if (answer === null || (answer.missing && answer.status !== 404)) return;

  const doc = answer.missing ? {} : answer.body.body || {};
  const tracks = Array.isArray(doc.tracks) ? doc.tracks.slice() : [];
  homeTracks = tracks;
  drawMoments();

  tracks.sort((a, b) => (b.name === doc.current) - (a.name === doc.current));

  const see = newbie ? newbie.querySelector('a[href="#tracks-h"]') : null;
  if (see) see.hidden = tracks.length === 0;

  // One row per layout (5 Nov 2026, Asher: "it looks off"): its picture, or
  // a track mark when it has none; its name, with Racing here today on
  // today's; and the lap record on the right, big, with who holds it - or
  // "No record yet" and its typical lap. The card hides with no tracks.
  const MARK = '<span class="trk-img trk-mark" aria-hidden="true"><svg viewBox="0 0 24 24"><path d="M7 4h7a5 5 0 0 1 0 10H9a3 3 0 0 0 0 6h11"/><path d="M4 4h3M17 20h3"/></svg></span>';
  section(trackList, tracks.length === 0 ? '' : tracks.slice(0, 6).map((t) => {
    const rec = t.record && t.record.ms > 0 ? t.record : null;
    const facts = [
      t.lengthFeet > 0 ? esc(Math.round(t.lengthFeet)) + ' ft' : '',
      !rec && t.averageLapSeconds > 0 ? 'Typical lap ' + esc(Number(t.averageLapSeconds).toFixed(1)) + 's' : '',
    ].filter(Boolean).join(' &middot; ');
    const record = rec
      ? '<span class="trk-rec"><span class="trk-k">Lap record</span><b>' + lap(rec.ms) + '</b>' +
        (rec.holder ? '<span class="trk-who">' + esc(rec.holder) + '</span>' : '') + '</span>'
      : '<span class="trk-rec none"><span class="trk-k">Lap record</span><span class="trk-who">No record yet</span></span>';
    return '<a class="trk" href="' + BASE + '/tracks">' + (img(t.image, 'trk-img', t.name) || MARK) +
      '<span class="trk-t"><b>' + esc(t.name) + '</b>' +
      (t.name === doc.current ? '<span class="pill running">Racing here today</span>' : '') +
      (facts ? '<span class="trk-s">' + facts + '</span>' : '') + '</span>' + record + '</a>';
  }).join('') + '<a class="page wide trk-all" href="' + BASE + '/tracks">Lap records and the quickest drivers</a>');
  const card = document.getElementById('tracks-h');
  if (card) card.hidden = tracks.length === 0;
}

// "New here?" is for somebody the club does not know yet. A phone that
// remembers a driver has its own strip instead.
if (newbie && meCode()) newbie.hidden = true;

poll(load, 15000);
poll(loadRecap, 300000);
poll(loadTracks, 300000);
`;

export function homePage(club: string, clubName: string, context: PageContext = DEFAULT_CONTEXT): string {
  const base = `/c/${escapeHtml(club)}`;
  const look = context.look;
  // Where else to find the club, under everything else. Nothing - not even
  // the heading - for a club that has set no links.
  const anchors = socialAnchors(look.social, clubName);
  const social = anchors === "" ? "" : `<div class="day">Find us</div><div class="social">${anchors}</div>`;

  // NEW HERE? (30 Oct 2026, relay navigation round 6, Asher: "build it with
  // newcomer"). Where the club races, when, and how to join, as the club
  // typed them in the app - escaped here, on the way in. No card at all
  // for a club that left all three blank, and the page hides it on a phone
  // that remembers a driver, who has their own strip instead.
  const n = look.newcomer;
  const fact = (label: string, text: string) =>
    text === "" ? "" : `<p class="you-l"><span class="gl-k">${label}</span><b>${escapeHtml(text)}</b></p>`;
  const newcomer = n.where === "" && n.when === "" && n.join === ""
    ? ""
    : `<section class="lc newbie" id="newbie"><h3>New here?</h3>${fact("Where we race", n.where)}${fact("When we race", n.when)}`
      + (n.join === "" ? "" : `<p class="newbie-join">${escapeHtml(n.join)}</p>`)
      + `<a class="page wide hp-go" href="#tracks-h">See our tracks</a></section>`;

  return shell({
    club,
    clubName,
    active: "home",
    heading: "Home",
    sub: look.tagline || "Live timing, the day's running order, results and more - straight from the club's timing.",
    // "mine" is Your next race (29 Oct 2026, relay navigation round 3),
    // empty and hidden unless this phone remembers a driver (the "you"
    // strip beside it went on 6 Nov 2026). Then what is on now - or the club's
    // preview of the next night - and, while nothing is, the last race
    // night (round 6: the Up next and Latest results lists went, as
    // Schedule and Results show both in full).
    // Since 5 Nov 2026 (Home reimagined, Asher: "build it all"): the
    // club's updates under the hero, then the driver's own strips, then
    // Tonight in numbers, Moments, Season at a glance and Sponsor of the
    // night - each hidden until it has something to say - and New here?
    // further down, for the visitor who has scrolled to find out more.
    // The first-night guide first of all (6 Nov 2026), in "gd", and the
    // club's updates ("up") right under it since 7 Nov 2026 (Asher: "move
    // club notes to right below newcomer card") - two slim strips together.
    body:
      '<div id="gd"></div>' +
      '<div id="up"></div>' +
      // The club's next race night, or that it is off (12 Nov 2026, setup
      // plan D13), right under the club's updates: filled by load().
      '<div id="nn"></div>' +
      // Racing tonight? (14 Nov 2026, driver phone plan item 22): three steps
      // for somebody who has just scanned the poster, filled in by HOME_JS.
      // Above Your next race, which only a signed-in phone ever shows.
      // The followed driver's next race (overlay plan 7.1), from the public
      // running order: for a family following by name, with no badge code.
      // Above Racing tonight?, which is for drivers: Grandma opening the
      // link she was sent sees Mia first, not how to sign in.
      '<section class="lc" id="fol" hidden></section>' +
      '<div id="rtw"></div>' +
      '<section class="lc" id="mine" hidden></section>' +
      `<div id="now" data-when="${escapeHtml(n.when)}"><p class="note">Loading&hellip;</p></div>` +
      // No "Check in: tap Me and type your PIN" line any more (5 Nov 2026,
      // Asher: "remove open your night and check in from home screen"):
      // checking in is on Me, a tap away on the bar.
      '<section class="card hp" id="tonight" hidden></section>' +
      '<section class="card hp" id="moments" hidden></section>' +
      '<section class="card hp" id="season" hidden></section>' +
      '<section class="card hp sponsors" id="spnight" hidden></section>' +
      '<div class="day">Last race night</div><div class="card" id="recap" style="display:none"></div>' +
      newcomer +
      // Tracks live on Home (30 Oct 2026, round 6), no longer a Results tab.
      // A card of its own like its neighbours since 5 Nov 2026 (Asher: "do
      // something with our tracks and lap records. it looks off").
      '<section class="card hp trkcard" id="tracks-h" hidden><h3>Our tracks</h3><div id="tracks" style="display:none"></div></section>' +
      social,
    script: HOME_JS + HOME_ME_JS + HOME_PLUS_JS + HOME_GUIDE_JS,
  }, context);
}

// --------------------------------------------------------------- schedule

/**
 * QUALIFYING AND THE MAINS (4 Nov 2026, from the relay roadmap Asher asked
 * to have built): the laptop's qualifying order for each class on the race
 * day, and the main each driver would make. What it takes to move up is
 * worked out here: the score of the last driver into the main above.
 * Shared by the Schedule page (every class) and a driver's night (theirs).
 */
const QUAL_JS = `
// A qualifying score as LiveRC writes it: laps and time ("18/5:02.103"), or
// the best run of laps in a row ("3 in 27.512").
function qualScore(cls, r) {
  if (!r) return '';
  // Points qualifying (11 Nov 2026, Phase 5.1): the laptop's own words,
  // "6 pts (best 2 of 3)", so the phone and the desk say it the same way.
  if (cls && cls.method === 'RoundPoints' && r.pointsText) return String(r.pointsText);
  if (cls && cls.method === 'BestConsecutiveLaps' && Number(r.consecutiveMs) > 0) return (Number(cls.consecutive) || 3) + ' in ' + lap(Number(r.consecutiveMs));
  return Number(r.laps) > 0 ? Number(r.laps) + '/' + lap(Number(r.timeMs)) : '-';
}

// "Provisional until 20:42" while the class's protest window is open (11 Nov
// 2026): the laptop sends the words and the moment it closes, so the line
// goes at that time even before the next copy arrives. Nothing from an
// older laptop.
//
// 29 Nov 2026: with provisionalHeld - a query still being checked, or the
// race director still to make the results final - the line stays up past
// that time, until the laptop sends a copy without it. Not for ever: a
// laptop shut with a query open must not leave it up all week (bug hunt 24),
// so six hours past the time at most.
const QUAL_HELD_MAX_MS = 6 * 3600 * 1000;
function qualProvisional(cls) {
  const until = Number(cls && cls.provisionalUntil) || 0;
  const held = cls && cls.provisionalHeld === true;
  const showing = until > Date.now() || (held && until + QUAL_HELD_MAX_MS > Date.now());
  return showing && cls && typeof cls.provisional === 'string' ? cls.provisional : '';
}

// For a row in a lower main: the score to beat for the one above, as words.
function qualToMoveUp(cls, rows, r) {
  const size = Number(cls && cls.mainSize) || 0;
  const pos = Number(r && r.pos) || 0;
  if (size < 2 || pos <= size) return '';
  const tier = Math.floor((pos - 1) / size);
  const cut = rows.find((x) => Number(x.pos) === tier * size);
  const above = cut ? String(cut.main || '') : '';
  // Fewest points wins, so "beat" means fewer - said, so nobody aims high.
  if (cut && above && cls && cls.method === 'RoundPoints' && Number(cut.points) > 0) return 'Beat ' + Number(cut.points) + ' pts (fewest wins) to make the ' + above + ' main';
  return cut && above ? 'Beat ' + qualScore(cls, cut) + ' to make the ' + above + ' main' : '';
}
`;

const SCHEDULE_JS = `${CLOCK_JS}
const board = document.getElementById('board');
const head = document.getElementById('head');
const picker = document.getElementById('cls');
const find = document.getElementById('find');
const LABEL = { done: 'Done', running: 'On track', next: 'Next', upcoming: '' };
const opened = new Set();
let doc = null;
// When the laptop last sent the running order: one sign the day is tonight's.
let docAt = '';
let lastText = '';

function hit(name, q) {
  return q.length > 0 && String(name).toLowerCase().includes(q);
}

// HOW FAR BEHIND THE NIGHT IS RUNNING (4 Nov 2026, from the relay roadmap
// Asher asked to have built): each line's time as the club typed it
// against when the laptop actually started it (startedUtc), the latest
// started line setting how late the night is - and the lines still to
// come shown at their planned time plus that. Times are the club's clock,
// read on this phone's: a phone at the track is in the track's time zone.
// A time typed in a way this does not read ("after lunch") is left alone.
function clockOn(text, dayOf) {
  const m = /^(\\d{1,2})[:.](\\d{2})\\s*(am|pm)?$/i.exec(String(text || '').trim());
  if (!m) return NaN;
  let h = Number(m[1]);
  const min = Number(m[2]);
  const half = m[3] ? m[3].toLowerCase() : '';
  if (half === 'pm' && h < 12) h += 12;
  if (half === 'am' && h === 12) h = 0;
  if (h > 23 || min > 59) return NaN;
  // On whichever day - the one before, the same or the one after - puts it
  // nearest dayOf (2026-11-05, Bug hunt 11): a night past midnight read a
  // 23:55 line started at 00:10 as 1425 min early, and a 00:20 line not
  // yet started, seen at 23:50, as a day early. The laptop's
  // ScheduleDrift.MinutesOff does the same.
  let best = NaN;
  for (const shift of [-1, 0, 1]) {
    const d = new Date(dayOf);
    d.setDate(d.getDate() + shift);
    d.setHours(h, min, 0, 0);
    const t = d.getTime();
    if (!Number.isFinite(best) || Math.abs(t - dayOf) < Math.abs(best - dayOf)) best = t;
  }
  return best;
}

function clockWords(ms) {
  try { return new Date(ms).toLocaleTimeString([], { hour12: HC_H12, hour: 'numeric', minute: '2-digit' }); } catch (e) { return ''; }
}

// Minutes late (negative: early) by the latest line that has started, or null.
function runningLate(lines) {
  let late = null;
  for (const l of lines) {
    const started = Date.parse(String(l.startedUtc || ''));
    if (!Number.isFinite(started)) continue;
    const planned = clockOn(l.time, started);
    if (Number.isFinite(planned)) late = Math.round((started - planned) / 60000);
  }
  return late;
}

// WHEN IT SHOULD START (11 Nov 2026): the laptop's own estimate, "about
// 20:42", from its plan of the rest of the night (NightPlan) - every race
// still to come, typed time or not, moving as the night runs. Preferred to
// the typed time plus how late the night is. Nothing from an older laptop.
function estimateWords(l) {
  if (!l || (l.status !== 'next' && l.status !== 'upcoming')) return '';
  const e = typeof l.estimate === 'string' ? l.estimate.trim() : '';
  return /^about /.test(e) ? e : '';
}

function lateWords(late) {
  if (late === null) return '';
  if (Math.abs(late) <= 2) return 'Running on time';
  return late > 0 ? 'Running ' + late + ' min behind' : 'Running ' + (-late) + ' min ahead';
}

// TAP A RACE FOR ITS GRID (6 Nov 2026, Asher): an opened race shows who
// starts where and in what car, a row each, when the laptop sends the grid;
// a laptop from before then sends only the names, which stay a plain list.
function lineupHtml(l, drivers, q) {
  const grid = Array.isArray(l.grid) ? l.grid.filter((g) => g && g.name) : [];
  if (grid.length > 0) {
    const anyCar = grid.some((g) => g.car);
    return '<div class="sgrid-wrap"><table class="sgrid"><thead><tr><th class="pos">Grid</th><th>Driver</th>' +
      (anyCar ? '<th>Car</th>' : '') + '</tr></thead><tbody>' +
      grid.map((g) => {
        const who = hit(g.name, q) ? '<mark>' + nm(g.name) + '</mark>' : nm(g.name);
        return '<tr' + (hit(g.name, q) ? ' class="me"' : '') + '><td class="pos">' + esc(Number(g.slot) > 0 ? g.slot : '') + '</td>' +
          '<td>' + who + '</td>' + (anyCar ? '<td class="scar">' + (g.car ? esc(g.car) : '&ndash;') + '</td>' : '') + '</tr>';
      }).join('') + '</tbody></table></div>';
  }
  return drivers.length > 0
    ? '<div class="lineup">' + drivers.map((n) => hit(n, q) ? '<mark>' + nm(n) + '</mark>' : nm(n)).join(', ') + '</div>'
    : '';
}

function draw() {
  if (doc === null) return;

  const lines = Array.isArray(doc.lines) ? doc.lines : [];
  const cls = picker.value;
  const q = find.value.trim().toLowerCase();
  // Asked once for the whole draw (23 Nov 2026, bug hunt 24): both the empty
  // board and the laptop's estimates below hang on it.
  const dayTonight = !(doc.event && doc.event.startedUtc) || hcDayIsTonight(doc, docAt);

  if (lines.length === 0) {
    // "today" only when it is (item 3): an old race day had no order.
    board.innerHTML = dayTonight
      ? '<p class="note">No running order has been published for today yet.</p>'
      : '<p class="note">No running order was published for that race day.</p>';
    return;
  }

  const shown = lines
    .filter((l) => !cls || l.className === cls)
    .filter((l) => !q || (Array.isArray(l.drivers) && l.drivers.some((n) => hit(n, q))));

  if (shown.length === 0) {
    board.innerHTML = '<p class="note">Nothing matches.</p>';
    return;
  }

  // WHY (23 Nov 2026, bug hunt 24): how late the night runs only for a race
  // started tonight, as Home's tile has it (startedTonight), and the
  // laptop's "about 20:42" only on a day that is tonight's. The old page
  // said "Running 14 min behind" in the present tense under "Last race day",
  // a week on, with unrun lines still "about 21:14".
  const ranTonight = lines.some((l) => l && typeof l.startedUtc === 'string' && l.startedUtc !== '' && hcIsTonight(l.startedUtc));
  const late = ranTonight ? runningLate(lines) : null;
  const banner = late === null ? '' : '<p class="late' + (late > 2 ? ' behind' : '') + '">' + esc(lateWords(late)) + '</p>';

  board.innerHTML = banner + shown.map((l) => {
    const drivers = Array.isArray(l.drivers) ? l.drivers : [];
    // When it really started, or when it should now go off.
    const started = Date.parse(String(l.startedUtc || ''));
    const planned = clockOn(l.time, Number.isFinite(started) ? started : Date.now());
    let when = '';
    if (Number.isFinite(started)) {
      const by = Number.isFinite(planned) ? Math.round((started - planned) / 60000) : 0;
      when = 'started ' + clockWords(started) + (Math.abs(by) > 2 ? (by > 0 ? ', ' + by + ' min late' : ', ' + (-by) + ' min early') : '');
    } else if (dayTonight && estimateWords(l)) {
      when = estimateWords(l);
    } else if (late !== null && late > 2 && Number.isFinite(planned) && (l.status === 'next' || l.status === 'upcoming')) {
      when = 'about ' + clockWords(planned + late * 60000);
    }
    const status = ['done', 'running', 'next', 'upcoming'].includes(l.status) ? l.status : 'upcoming';
    const pill = LABEL[status] ? '<span class="pill ' + status + '">' + LABEL[status] + '</span>' : '';
    const open = drivers.length > 0 && (opened.has(l.id) || (q && drivers.some((n) => hit(n, q))));

    return '<details class="' + status + '" data-id="' + esc(l.id) + '"' + (open ? ' open' : '') + '><summary>' +
      '<span class="tm">' + esc(hcHm(l.time)) + '</span>' +
      '<span class="title">' + esc([l.className, l.description].filter(Boolean).join(' - ') || 'Session') +
        (when ? '<span class="eta">' + esc(when) + '</span>' : '') + '</span>' +
      '<span class="winner">' +
        (drivers.length > 0 ? '<span class="when">' + drivers.length + (drivers.length === 1 ? ' driver' : ' drivers') + '</span> ' : '') +
        pill + '</span></summary>' +
      lineupHtml(l, drivers, q) +
      '</details>';
  }).join('');
}

// Remembered across refreshes: redrawing every fifteen seconds would
// otherwise snap shut whatever heat somebody had opened to read.
board.addEventListener('toggle', (e) => {
  const id = e.target && e.target.dataset ? e.target.dataset.id : null;
  if (!id) return;
  if (e.target.open) opened.add(id); else opened.delete(id);
}, true);

async function load() {
  const answer = await grab('/snapshot/programme').catch(() => null);

  // WHY (23 Oct 2026, bug hunt 10): a failed poll overwrote the board but
  // kept lastText, so the next good answer with the same programme hit the
  // "unchanged" early return and the failure message stayed up. Any failure
  // now forgets lastText so the next good answer always redraws, and only a
  // 404 means "nothing published" - a 429/5xx is the relay being busy.
  if (answer === null || (answer.missing && answer.status !== 404)) {
    lastText = '';
    board.innerHTML = '<p class="note bad">Can’t reach the club’s live pages right now. This page keeps trying.</p>';
    return;
  }

  if (answer.missing) {
    lastText = '';
    doc = { lines: [] };
    draw();
    touched();
    return;
  }

  // With when it was sent (bug hunt 21 #6): the laptop sending the same
  // order again today makes an old-looking day today's.
  const text = JSON.stringify(answer.body.body) + '|' + (answer.body.publishedAt || '');
  touched();

  if (text === lastText) return;

  lastText = text;
  doc = answer.body.body || {};
  docAt = typeof answer.body.publishedAt === 'string' ? answer.body.publishedAt : '';

  const ev = doc.event || {};
  const facts = [ev.venue, ev.track ? 'Track: ' + ev.track : '', day(ev.startedUtc)].filter(Boolean);
  // Today only when it is (item 3): a race day a week old is the last one.
  const today = !ev.startedUtc || hcDayIsTonight(doc, docAt);
  head.innerHTML = ev.name
    ? '<div class="hero"><span class="kicker">' + (today ? 'Today' : 'Last race day') + '</span><span class="big">' + esc(ev.name) + '</span>' +
      (facts.length ? '<span class="when">' + facts.map(esc).join(' &middot; ') + '</span>' : '') + '</div>'
    : '';

  const classes = [...new Set((doc.lines || []).map((l) => l.className).filter(Boolean))];
  const chosen = picker.value;
  picker.innerHTML = '<option value="">Every class</option>' +
    classes.map((c) => '<option value="' + esc(c) + '">' + esc(c) + '</option>').join('');
  picker.value = classes.includes(chosen) ? chosen : '';
  picker.style.display = classes.length > 1 ? '' : 'none';

  // Searching for yourself only works when the club publishes who is in
  // which heat; without line-ups there is nothing to search.
  find.style.display = doc.lineups ? '' : 'none';

  draw();
}

picker.addEventListener('change', draw);
find.addEventListener('input', draw);
poll(load, 15000);

// Qualifying, under the running order (4 Nov 2026) - see QUAL_JS. A line
// across the table where each main ends, and the drivers searched for
// marked as they are in the line-ups.
const qualBox = document.getElementById('qual');
let qualText = '';
// The provisional lines as last drawn (bug hunt 24) - see loadQual.
let qualProvKey = '';

function qualProvKeyOf(classes) {
  return classes.map((c) => qualProvisional(c)).join('|');
}

function drawQual(classes) {
  qualProvKey = qualProvKeyOf(classes);
  const cls = picker.value;
  const q = find.value.trim().toLowerCase();
  const shown = classes.filter((c) => c && Array.isArray(c.rows) && c.rows.length > 0 && (!cls || c.name === cls));
  if (shown.length === 0) { qualBox.innerHTML = ''; return; }
  qualBox.innerHTML = '<div class="day">Qualifying</div>' + shown.map((c) => {
    const size = Number(c.mainSize) || 0;
    const rows = c.rows.map((r) => {
      const cut = size >= 2 && Number(r.pos) > 1 && (Number(r.pos) - 1) % size === 0;
      const who = hit(r.name, q) ? '<mark>' + nm(r.name) + '</mark>' : nm(r.name);
      return '<tr' + (cut ? ' class="cut"' : '') + '><td class="pos">' + esc(r.pos) + '</td><td>' + who + '</td>' +
        '<td class="n">' + esc(qualScore(c, r)) + '</td><td class="n">' + esc(r.main || '') + '</td></tr>';
    }).join('');
    const prov = qualProvisional(c);
    return '<div class="card qual"><h3>' + esc(c.name) + '</h3>' + (prov ? '<p class="prov">' + esc(prov) + '</p>' : '') + '<table><thead><tr><th class="pos">#</th><th>Driver</th>' +
      '<th class="n">Best</th><th class="n">Main</th></tr></thead><tbody>' + rows + '</tbody></table></div>';
  }).join('');
}

let qualClasses = [];
async function loadQual() {
  const answer = await grab('/snapshot/qualifying').catch(() => null);
  if (answer === null || answer.missing) { if (answer && answer.status === 404) { qualClasses = []; drawQual([]); } return; }
  const text = JSON.stringify(answer.body.body);
  // WHY (23 Nov 2026, bug hunt 24): the same copy is drawn again when a
  // "Provisional until 20:42" line has run out. The old page redrew only on
  // a new copy, so with the laptop shut at the end of the night the line
  // stayed long after the protest window had closed.
  if (text === qualText) {
    if (qualProvKeyOf(qualClasses) !== qualProvKey) drawQual(qualClasses);
    return;
  }
  qualText = text;
  qualClasses = answer.body.body && Array.isArray(answer.body.body.classes) ? answer.body.body.classes : [];
  drawQual(qualClasses);
}

picker.addEventListener('change', () => drawQual(qualClasses));
find.addEventListener('input', () => drawQual(qualClasses));
poll(loadQual, 30000);
`;

/**
 * The Schedule page's "Next race in 1:42" (12 Nov 2026, setup plan step 8):
 * the live state read every ten seconds - only for its nextStart, and only
 * while nothing is on track - and counted down every second between reads.
 */
const SCHEDULE_NEXT_JS = `
const nextBox = document.getElementById('nextstart');
let schedNext = null;
let schedNextAt = 0;
function drawNextStart() {
  if (!nextBox) return;
  const words = nextStartWords(schedNext, nextStartNow(), schedNextAt);
  nextBox.hidden = words === '';
  if (nextBox.textContent !== words) nextBox.textContent = words;
}
async function loadNextStart() {
  const answer = await grab('/snapshot/state', 5000).catch(() => null);
  if (answer === null) return;
  const s = !answer.missing && answer.body && answer.body.body && typeof answer.body.body === 'object' ? answer.body.body : null;
  const running = s ? String(s.state || 'Idle') : 'Idle';
  schedNext = s && (running === 'Idle' || running === 'Finished') && s.nextStart && typeof s.nextStart === 'object' ? s.nextStart : null;
  const at = s ? Date.parse(answer.body.publishedAt) : NaN;
  schedNextAt = Number.isFinite(at) ? at : 0;
  drawNextStart();
}
poll(loadNextStart, 10000);
setInterval(drawNextStart, 1000);
`;

export function schedulePage(club: string, clubName: string, context: PageContext = DEFAULT_CONTEXT): string {
  return shell({
    club,
    clubName,
    active: "schedule",
    heading: "Schedule",
    sub: "Today's running order, ticked off as it happens.",
    body:
      '<div id="head"></div>' +
      // The next race's countdown while Auto start counts (setup plan step 8).
      '<div id="nextstart" class="card nextstart" role="status" hidden></div>' +
      '<div class="tools"><select id="cls" style="display:none"></select>' +
      '<input id="find" type="search" placeholder="Find your name" autocomplete="off" style="display:none"></div>' +
      '<div class="day">Running order</div>' +
      '<div id="board"><p class="note">Loading&hellip;</p></div>' +
      '<div id="qual"></div>',
    script: QUAL_JS + SCHEDULE_JS + NEXT_START_JS + SCHEDULE_NEXT_JS,
  }, context);
}

// ----------------------------------------------------------------- badges

const BADGES_JS = `
const recent = document.getElementById('recent');
const leaders = document.getElementById('leaders');
const all = document.getElementById('all');
let catalogue = null;
let catalogueAt = 0;

function tierClass(b) {
  return 'tier-' + String(b && b.tier || 'bronze').toLowerCase().replace(/[^a-z]/g, '');
}

// The art is most of the weight, and it all but never changes - fetched
// once per visit and then every ten minutes, not with every poll.
async function loadCatalogue() {
  if (catalogue !== null && Date.now() - catalogueAt < 600000) return;

  const answer = await grab('/snapshot/badges').catch(() => null);

  if (answer && !answer.missing) {
    const list = Array.isArray(answer.body.body && answer.body.body.badges) ? answer.body.body.badges : [];
    catalogue = new Map(list.map((b) => [b.id, b]));
    catalogueAt = Date.now();
  }
}

function drawRecent(doc) {
  const rows = Array.isArray(doc.recent) ? doc.recent : [];

  // Each one opens to how it was won (13 Nov 2026, Asher: "make the newly
  // won achievements at the top clickable so you can see how you got the
  // achievements"): what it takes, what they did, when, and that night's
  // results. A details element, so it opens with no script and a reader
  // hears it as something to expand.
  // One opened stays open through the minute's redraw.
  const opened = new Set(Array.from(recent.querySelectorAll ? recent.querySelectorAll('details[open]') : [])
    .map((d) => d.getAttribute('data-k')));
  recent.innerHTML = rows.length === 0
    ? '<p class="note">Nobody has earned an achievement yet. They are handed out after every race.</p>'
    : rows.map((r) => {
        const b = catalogue && catalogue.get(r.id) || { name: r.id };
        const k = [r.id, r.name, r.whenUtc].map((v) => String(v || '')).join('|');
        return '<details class="earned" data-k="' + esc(k) + '"' + (opened.has(k) ? ' open' : '') + '><summary class="row">' + img(b.art, 'art small', b.name) + '<div>' +
          '<b>' + nm(r.name) + ' &middot; <span class="' + tierClass(b) + '">' + esc(b.name) + '</span></b>' +
          '<span>' + [r.detail, ago(r.whenUtc)].filter(Boolean).map(esc).join(' &middot; ') + '</span>' +
          '</div></summary>' + earnedHow(r, b) + '</details>';
      }).join('');
}

// The night a time belongs to: from its six in the morning to the next,
// the same turn the laptop files a night's races by. '' when unreadable.
function earnedDay(whenUtc) {
  const t = Date.parse(String(whenUtc || ''));
  if (!Number.isFinite(t)) return '';
  const d = new Date(t - 6 * 3600000);
  // WHY (23 Nov 2026, bug hunt 24): in the club's zone, as nightOf on Home.
  // The phone's own day linked an achievement earned late in the club's
  // evening, seen from far away, to the next day's results - a night with none.
  const club = typeof hcYmd === 'function' ? hcYmd(d) : '';
  if (/^[0-9]{4}-[0-9]{2}-[0-9]{2}$/.test(club)) return club;
  const two = (n) => (n < 10 ? '0' : '') + n;
  return d.getFullYear() + '-' + two(d.getMonth() + 1) + '-' + two(d.getDate());
}

function earnedHow(r, b) {
  const lines = [];
  if (b.description) lines.push(['What it takes', esc(b.description)]);
  if (r.detail) lines.push(['How they got it', esc(r.detail)]);
  const t = Date.parse(String(r.whenUtc || ''));
  if (Number.isFinite(t)) {
    lines.push(['When', esc(new Date(t).toLocaleString([], { weekday: 'short', day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' }))]);
  }
  const day = earnedDay(r.whenUtc);
  return '<div class="how">' +
    lines.map((l) => '<p><span>' + l[0] + '</span>' + l[1] + '</p>').join('') +
    (day ? '<a class="page wide hp-go" href="/c/' + encodeURIComponent(CLUB) + '/results#d=' + encodeURIComponent(day) + '">That night&rsquo;s results</a>' : '') +
    '</div>';
}

function drawLeaders(doc) {
  const drivers = Array.isArray(doc.drivers) ? doc.drivers.slice(0, 10) : [];

  if (drivers.length === 0) {
    leaders.innerHTML = '';
    return;
  }

  const count = (d, tier) => (Array.isArray(d.badges) ? d.badges : [])
    .filter((x) => catalogue && catalogue.get(x.id) && String(catalogue.get(x.id).tier).toLowerCase() === tier).length;

  leaders.innerHTML = '<div class="card"><table><thead><tr>' +
    '<th class="pos">#</th><th>Driver</th><th class="n">Achievements</th>' +
    '<th class="n opt">Gold</th><th class="n opt">Legend</th></tr></thead><tbody>' +
    drivers.map((d, i) => '<tr><td class="pos">' + (i + 1) + '</td><td>' + nm(d.name) + '</td>' +
      '<td class="n">' + esc(d.count) + '</td>' +
      '<td class="n opt">' + count(d, 'gold') + '</td><td class="n opt">' + count(d, 'legend') + '</td></tr>').join('') +
    '</tbody></table></div>';
}

function drawAll(doc) {
  if (catalogue === null || catalogue.size === 0) {
    all.innerHTML = '<p class="note">The achievement list has not been published yet.</p>';
    return;
  }

  const holders = new Map();

  for (const d of Array.isArray(doc.drivers) ? doc.drivers : []) {
    for (const x of Array.isArray(d.badges) ? d.badges : []) {
      if (!holders.has(x.id)) holders.set(x.id, []);
      holders.get(x.id).push(d.name);
    }
  }

  const TIERS = ['legend', 'gold', 'silver', 'bronze'];
  const rank = (b) => { const i = TIERS.indexOf(String(b.tier).toLowerCase()); return i < 0 ? 9 : i; };

  all.innerHTML = '<div class="grid">' + [...catalogue.values()]
    .sort((a, b) => rank(a) - rank(b) || String(a.name).localeCompare(String(b.name)))
    .map((b) => {
      const who = holders.get(b.id) || [];
      const names = who.slice(0, 5).map(nm).join(', ') + (who.length > 5 ? ' and ' + (who.length - 5) + ' more' : '');
      return '<div class="badge' + (who.length === 0 ? ' none' : '') + '">' + img(b.art, 'art', b.name) + '<div>' +
        '<b class="' + tierClass(b) + '">' + esc(b.name) + '</b>' +
        '<p>' + esc(b.description) + '</p>' +
        '<small>' + (who.length === 0 ? 'Not earned yet' : names) + '</small>' +
        '</div></div>';
    }).join('') + '</div>';
}

// WHAT IS NEXT FOR THE DRIVER THIS PHONE FOLLOWS (22 Oct 2026, driver
// experience): "2 more podiums for Podium Regular", from the counts the
// achievements document carries as drivers[].next. Only for the one driver
// followed on this phone - the counts are public (anybody could work them
// out from the results), but a page of everybody's would be a league table
// of who is nearly something, which is not what this is for. Built with
// textContent: the name and the noun are the club's own typing.
const nextUp = document.getElementById('nextup');
let lastDoc = {};

function sameName(a, b) {
  return String(a ?? '').trim().toLowerCase() === String(b ?? '').trim().toLowerCase();
}

function nextFor(doc, who) {
  if (!who || !doc || !Array.isArray(doc.drivers)) return [];

  const d = doc.drivers.find((x) => x && x.name === who) || doc.drivers.find((x) => x && sameName(x.name, who));
  const list = d && Array.isArray(d.next) ? d.next : [];

  return list.slice(0, 2).map((n) => {
    const b = n && catalogue && catalogue.get(n.id);
    const left = n ? Math.round(Number(n.left)) : 0;

    if (!b || !b.name || !Number.isFinite(left) || left <= 0 || typeof n.noun !== 'string' || n.noun.trim() === '') return null;

    return { badge: b, words: left + ' more ' + n.noun.trim() + ' for ' + b.name };
  }).filter(Boolean);
}

function drawNext(doc) {
  if (!nextUp) return;

  nextUp.textContent = '';

  const who = memory;
  const near = nextFor(doc, who);

  if (near.length === 0) {
    nextUp.hidden = true;
    return;
  }

  const head = document.createElement('div');
  head.className = 'day';
  head.textContent = 'Next for ' + who;
  nextUp.appendChild(head);

  const list = document.createElement('div');
  list.className = 'feed';

  for (const n of near) {
    const row = document.createElement('div');
    row.className = 'row';

    const words = document.createElement('div');
    const title = document.createElement('b');
    title.textContent = n.words;
    title.className = tierClass(n.badge);
    words.appendChild(title);

    if (n.badge.description) {
      const sub = document.createElement('span');
      sub.textContent = String(n.badge.description);
      words.appendChild(sub);
    }

    row.appendChild(words);
    list.appendChild(row);
  }

  nextUp.appendChild(list);
  nextUp.hidden = false;
}

// Following somebody else - or nobody - redraws it at once rather than at
// the next minute's poll. After the shared handler, which has already
// changed who is followed by the time this runs.
document.addEventListener('click', () => setTimeout(() => drawNext(lastDoc), 0));

async function load() {
  await loadCatalogue();
  const answer = await grab('/snapshot/achievements').catch(() => null);

  // Only a 404 is "nothing earned yet" (6 Nov 2026), not a busy relay.
  if (answer === null || (answer.missing && answer.status !== 404)) {
    recent.innerHTML = '<p class="note bad">Can’t reach the club’s live pages right now. This page keeps trying.</p>';
    return;
  }

  const doc = answer.missing ? {} : answer.body.body || {};
  lastDoc = doc;
  drawNext(doc);
  drawRecent(doc);
  drawLeaders(doc);
  drawAll(doc);
  touched();
}

poll(load, 60000);
`;

export function badgesPage(club: string, clubName: string, context: PageContext = DEFAULT_CONTEXT): string {
  return shell({
    club,
    clubName,
    active: "badges",
    heading: "Achievements",
    sub: "Earned on track, handed out after every race.",
    body:
      '<div id="nextup" hidden></div>' +
      '<div class="day">Just earned</div><div class="feed" id="recent"><p class="note">Loading&hellip;</p></div>' +
      '<div class="day">Most collected</div><div id="leaders"></div>' +
      '<div class="day">Every achievement</div><div id="all"></div>',
    script: BADGES_JS,
  }, context);
}

// ----------------------------------------------------------------- tracks

const TRACKS_JS = `
const list = document.getElementById('list');

function stat(label, value) {
  return value ? '<div><span>' + esc(label) + '</span><b>' + value + '</b></div>' : '';
}

function card(t, current) {
  const rec = t.record && t.record.ms > 0 ? t.record : null;
  const best = Array.isArray(t.best) ? t.best : [];

  return '<div class="track' + (current ? ' current' : '') + '">' + img(t.image, '', t.name) +
    '<div class="body"><h2>' + esc(t.name) + (current ? ' &nbsp;<span class="pill running">Racing here today</span>' : '') + '</h2>' +
    '<div class="stats">' +
      stat('Lap record', rec ? lap(rec.ms) + (rec.holder ? ' &middot; ' + nm(rec.holder) : '') : '') +
      stat('Set', rec ? esc(day(rec.setUtc)) : '') +
      stat('Length', t.lengthFeet > 0 ? esc(Math.round(t.lengthFeet)) + ' ft' : '') +
      stat('Typical lap', t.averageLapSeconds > 0 ? esc(Number(t.averageLapSeconds).toFixed(1)) + 's' : '') +
      stat('Sector records', Array.isArray(t.sectorRecords) && t.sectorRecords.length > 0
        // Rounded as the laptop rounds it (hcHundredths, bug hunt 24).
        ? t.sectorRecords.map((r) => esc('S' + r.sector + ' ' + hcHundredths(r.ms)) + (r.holder ? ' ' + nm(r.holder) : '')).join(' &middot; ')
        : '') +
    '</div>' + (rec === null && best.length === 0 ? '<p class="when">No laps recorded here yet.</p>' : '') + '</div>' +
    (best.length === 0 ? '' : '<table><thead><tr><th class="pos">#</th><th>Driver</th>' +
      '<th class="n">Best lap</th><th class="n opt">Set</th></tr></thead><tbody>' +
      best.map((b, i) => '<tr><td class="pos">' + (i + 1) + '</td><td>' + nm(b.name) + '</td>' +
        '<td class="n">' + lap(b.ms) + '</td><td class="n opt">' + esc(day(b.whenUtc)) + '</td></tr>').join('') +
      '</tbody></table>') +
    '</div>';
}

async function load() {
  const answer = await grab('/snapshot/tracks').catch(() => null);

  // Only a 404 is "no tracks published" (6 Nov 2026), not a busy relay.
  if (answer === null || (answer.missing && answer.status !== 404)) {
    list.innerHTML = '<p class="note bad">Can’t reach the club’s live pages right now. This page keeps trying.</p>';
    return;
  }

  const doc = answer.missing ? {} : answer.body.body || {};
  const tracks = Array.isArray(doc.tracks) ? doc.tracks.slice() : [];

  if (tracks.length === 0) {
    list.innerHTML = '<p class="note">No tracks have been published yet.</p>';
    touched();
    return;
  }

  // Today's layout first; the rest in the order the club keeps them.
  tracks.sort((a, b) => (b.name === doc.current) - (a.name === doc.current));
  list.innerHTML = tracks.map((t) => card(t, t.name === doc.current)).join('');
  touched();
}

poll(load, 300000);
`;

export function tracksPage(club: string, clubName: string, context: PageContext = DEFAULT_CONTEXT): string {
  return shell({
    club,
    clubName,
    active: "tracks",
    heading: "Tracks",
    sub: "Every layout the club runs, its lap record and the quickest drivers on it.",
    body: '<div id="list"><p class="note">Loading&hellip;</p></div>',
    script: TRACKS_JS,
  }, context);
}

// --------------------------------------------------------------- check-in

/**
 * "Your first night" (22 Oct 2026, driver experience, item 8): a short,
 * collapsible guide for a driver the laptop says has never raced here
 * before, on both pages that open with their badge code - the check-in
 * page (from checkin/one's firstNight) and their night page (from the
 * night or the live entry). Static words written for drivers, not the
 * desk's own racing words, which say things like "Build the finals".
 *
 * Shared by both scripts rather than written twice, and built with
 * createElement and textContent like the rest of the new parts. Whether it
 * is open survives the redraws both pages do on every poll.
 */
const GUIDE_JS = `
// The club's own guide when the laptop sent one (4 Nov 2026), from the
// page's body - already tidied by the relay, and only ever drawn as text -
// else HeatCaller's standard one below.
function clubGuide() {
  return clubParts('guide');
}

// The club's own parts from the page's body: [heading, words] pairs, or none.
function clubParts(name) {
  try {
    const parts = JSON.parse(document.body.dataset[name] || '[]');
    return Array.isArray(parts)
      ? parts.filter((p) => p && typeof p.words === 'string' && p.words !== '')
        .map((p) => [typeof p.heading === 'string' ? p.heading : '', p.words])
      : [];
  } catch (e) {
    return [];
  }
}

// THE STANDARD GUIDE AS CLUB RULES (6 Nov 2026, Asher: "rework the default
// first night. make it about general club rules"): how to race at a club
// rather than how this page works. RelayDocuments.cs in the app has it word
// for word (FirstNightGuideTests checks), so no apostrophes or quotes in it.
const STANDARD_GUIDE = [
  ['Welcome', 'Everybody here was new once. If you are not sure about anything, ask anyone in the pits or at the timing desk.'],
  ['Check in first', 'Check in before you race so the timing desk can put you in the heats. Fit your transponder, switch it on, and make sure its number matches the one the desk has.'],
  ['Safety in the pits', 'Cars run on the track only - never in the pits, the car park or the walkways. Switch your radio on before your car, and your car off before your radio.'],
  ['Batteries', 'Charge LiPo packs in a LiPo bag or a safe box, and never leave them charging on their own. Stop using any pack that is puffed up, dented or damaged.'],
  ['On the driver stand', 'Stay on the stand for the whole race. If your car breaks down, say so and park it off the racing line.'],
  ['Race clean', 'Give other cars room and do not block. If you knock someone out of a place, wait and let them back past. When the leaders come up to lap you, hold your line and let them through.'],
  ['The start', 'Wait for the start signal. Going early is a jump start, and it can add time to your race.'],
  ['Marshal after your race', 'After you race, you marshal the next one: stand at your post, get to a flipped or stuck car quickly and put it back where it left the track. Watch for cars coming.'],
  ['Race control', 'Race control has the last word on the night. If you think something was wrong, ask at the desk after the race, not during it.'],
  ['Leave it tidy', 'Keep your pit space tidy, take your rubbish home, and leave the track as you found it.'],
];

const OWN_GUIDE = clubGuide();
const GUIDE = OWN_GUIDE.length > 0 ? OWN_GUIDE : STANDARD_GUIDE;

let guideOpen = false;

// Got it (4 Nov 2026, Asher: "have the option to dismiss it once read"):
// kept on this phone for this club, so the guide stays gone on every page
// and every visit. Without storage it stays gone for this visit. Kept
// against these very words: when the club sends a new guide from the
// laptop ("club should be able to push newly updated card"), it shows
// again to a driver who had hidden the old one.
function guideMark(parts) {
  let h = 5381;
  const text = JSON.stringify(parts);
  for (let i = 0; i < text.length; i++) h = ((h * 33) ^ text.charCodeAt(i)) >>> 0;
  return h.toString(36);
}
const GUIDE_KEY = 'hc-guide-done:' + CLUB + ':' + guideMark(GUIDE);
let guideDone = false;
try { guideDone = localStorage.getItem(GUIDE_KEY) === '1'; } catch (e) { /* shown, then */ }

// How long the guide takes to read, in whole minutes (about 200 words a
// minute, never under one).
function guideMinutes(parts) {
  const words = parts.map((p) => p.join(' ')).join(' ').split(/\\s+/).filter(Boolean).length;
  return Math.max(1, Math.ceil(words / 200));
}

// THE SLIM BANNER ON HOME (6 Nov 2026, Asher picked option A of five): Home
// is opened by regulars too, so folded the guide is one short strip - a
// flag, "New here?", how many parts and how long they take - that opens to
// the whole guide. The check-in and night pages, which only show it to a
// driver the laptop says is new, keep their plain heading.
function guideBar(s) {
  s.className = 'gbar';
  const flag = document.createElement('span');
  flag.className = 'gico';
  flag.setAttribute('aria-hidden', 'true');
  flag.innerHTML = '<svg viewBox="0 0 24 24"><path d="M5 21V4M5 4h11l-2 4 2 4H5"/></svg>';
  s.appendChild(flag);

  const text = document.createElement('span');
  text.className = 'gtx';
  const title = document.createElement('b');
  title.textContent = 'New here?';
  text.appendChild(title);
  const sub = document.createElement('span');
  sub.className = 'gsub';
  sub.textContent = GUIDE.length + (OWN_GUIDE.length > 0 ? ' things to know' : ' club rules') +
    ' \\u00b7 ' + guideMinutes(GUIDE) + ' min read';
  text.appendChild(sub);
  s.appendChild(text);

  const chev = document.createElement('span');
  chev.className = 'gchev';
  chev.setAttribute('aria-hidden', 'true');
  chev.innerHTML = '<svg viewBox="0 0 24 24"><path d="M6 9l6 6 6-6"/></svg>';
  s.appendChild(chev);
}

// The guide, or null once they have tapped Got it. Slim: Home's banner.
function firstNightGuide(slim) {
  if (guideDone) return null;
  const d = document.createElement('details');
  d.className = 'guide';
  d.open = guideOpen;
  d.addEventListener('toggle', () => { guideOpen = d.open; });

  const s = document.createElement('summary');
  if (slim) guideBar(s); else s.textContent = 'Your first night - what happens';
  d.appendChild(s);

  const list = document.createElement('dl');

  for (const pair of GUIDE) {
    // A part the club wrote with no heading is its words alone.
    if (pair[0] !== '') {
      const t = document.createElement('dt');
      t.textContent = pair[0];
      list.appendChild(t);
    }
    const w = document.createElement('dd');
    w.textContent = pair[1];
    list.appendChild(w);
  }

  d.appendChild(list);

  const done = document.createElement('button');
  done.type = 'button';
  done.className = 'go quiet gdone';
  done.textContent = 'Got it - hide this';
  done.addEventListener('click', () => {
    guideDone = true;
    try { localStorage.setItem(GUIDE_KEY, '1'); } catch (e) { /* this visit only */ }
    d.remove();
  });
  d.appendChild(done);

  // Who runs the timing, and the way to the "What's HeatCaller?" sheet
  // (30 Oct 2026, relay branding).
  const who = document.createElement('p');
  who.className = 'hcline';
  const mark = document.createElement('span');
  mark.innerHTML = ${JSON.stringify(HC_SUN)};
  who.appendChild(mark);
  const words = document.createElement('span');
  words.textContent = 'Timing and race calls by HeatCaller. ';
  const ask = document.createElement('button');
  ask.type = 'button';
  ask.setAttribute('data-hc-about', '');
  ask.textContent = "What's that?";
  words.appendChild(ask);
  who.appendChild(words);
  d.appendChild(who);
  return d;
}

// Club updates moved to Home on 5 Nov 2026 (Asher: "club news already
// exists. move that card from the me tab to the home tab") - see
// HOME_PLUS_JS.
`;

/**
 * THE FIRST-NIGHT GUIDE ON HOME (6 Nov 2026, Asher: "add first night guide
 * to top of home page"). At the very top, for every phone - Home cannot
 * tell a newcomer from a regular before they sign in - folded until
 * tapped, and gone for good once they tap Got it: the same key as the
 * check-in and night pages, so hiding it on one hides it on all.
 */
const HOME_GUIDE_JS = GUIDE_JS + `
(function () {
  const at = document.getElementById('gd');
  const guide = at ? firstNightGuide(true) : null;
  if (guide) at.appendChild(guide);
})();
`;

/**
 * WHY (26 Oct 2026, asked for by Asher: "is there a reason the phone sign
 * in page you can sign in/out anyone you want without a pin?"): a check-in
 * tap by badge code alone is refused for a driver who has a personal PIN
 * (checkinRequest answers 403 with needPin). This is how both pages that
 * tap by badge code - the check-in card and the driver's night - get past
 * it: ask for the PIN in a small dialog of the page's own, and send the
 * tap again with the PIN in its POST body (never an address). The relay
 * checks it against that badge's own PIN only, with a limit of its own,
 * so somebody else's guessing - a club-wide lockout, or ten wrong from the
 * venue's shared address - never stops a driver checking themselves in.
 *
 * The PIN is never kept. A right one is answered with the driver's own
 * racer pass, which the caller keeps for the tab so the next tap need not
 * ask; nothing else is ever kept.
 *
 * WHY THE DIALOG (26 Oct 2026, review): window.prompt shows what is typed
 * in plain text and cannot be told to bring up the number pad. This is a
 * password box with inputmode=numeric, built with createElement and
 * textContent only, which Enter sends and Escape (or Cancel) closes.
 */
const TAP_PIN_JS = `
function askPin(message) {
  return new Promise((resolve) => {
    const shade = document.createElement('div');
    shade.className = 'pinask';
    shade.setAttribute('role', 'dialog');
    shade.setAttribute('aria-modal', 'true');
    shade.setAttribute('aria-label', 'Your check-in PIN');

    const card = document.createElement('div');
    card.className = 'pinask-card';

    const said = document.createElement('p');
    said.className = 'when';
    said.textContent = message;
    card.appendChild(said);

    const input = document.createElement('input');
    input.id = 'tappin';
    input.type = 'password';
    input.setAttribute('inputmode', 'numeric');
    input.setAttribute('autocomplete', 'off');
    input.setAttribute('maxlength', '8');
    input.setAttribute('aria-label', 'Your check-in PIN');
    card.appendChild(input);

    let done = false;
    const finish = (value) => {
      if (done) return;
      done = true;
      input.value = '';
      shade.remove();
      resolve(value);
    };

    const ok = document.createElement('button');
    ok.type = 'button';
    ok.className = 'go';
    ok.textContent = 'Continue';
    ok.addEventListener('click', () => finish(String(input.value || '').trim()));

    const cancel = document.createElement('button');
    cancel.type = 'button';
    cancel.className = 'go quiet';
    cancel.textContent = 'Cancel';
    cancel.addEventListener('click', () => finish(''));

    input.addEventListener('keydown', (e) => {
      if (e && e.key === 'Enter') { if (e.preventDefault) e.preventDefault(); finish(String(input.value || '').trim()); }
      else if (e && e.key === 'Escape') finish('');
    });

    card.appendChild(ok);
    card.appendChild(cancel);
    shade.appendChild(card);
    document.body.appendChild(shade);
    try { input.focus(); } catch (e) { /* the box is there to tap */ }
  });
}

// Sends the tap; while the relay says it needs this driver's PIN, asks
// for it and sends the tap again with it. Cancel stops with nothing done.
async function tapWithPin(send, first) {
  let a = null;
  try { a = await send(first); } catch (e) { a = null; }
  let message = 'Type your own check-in PIN (the one the club emailed you) to check in or out.';

  while (a !== null && a.status === 403 && a.body && a.body.needPin === true) {
    const p = await askPin(message);
    if (!p) return { status: 403, body: { error: 'Not changed - your own check-in PIN is needed to check in or out from a phone.' } };

    const again = Object.assign({}, first, { pin: p });
    delete again.pass;
    try { a = await send(again); } catch (e) { a = null; }
    message = a && a.body && typeof a.body.error === 'string' && a.body.error ? a.body.error + ' Try again:' : message;
  }

  return a;
}
`;

const CHECKIN_JS = `
${GUIDE_JS}
${TAP_PIN_JS}
const box = document.getElementById('ci');
const params = new URLSearchParams(location.search);
const BADGE = /^[0-9a-f]{20}$/.test(params.get('d') || '') ? params.get('d') : '';
const PIN_KEY = 'hg-pin-' + CLUB;

// A tap shows at once, and keeps showing for a while even if a refresh
// arrives saying otherwise: the laptop has to collect the tap, apply it
// and publish again before the relay's copy is the truth, and a row that
// flicked back to "not checked in" in the meantime would look broken.
const pending = new Map();
let drivers = [];
let eventName = '';
let built = false;
let closed = false;
// True while a racer's own PIN has this page showing just them.
let racer = false;
// Whether this club offers drivers their own night - the relay says, on
// the one answer that already knows which driver this is.
let nights = false;
// Whether the laptop says this is their first night here (22 Oct 2026,
// driver experience) - on the same badge-code answer, only ever true.
let firstNight = false;

// The first-night guide under their card, for a badge only: a racer signed
// in by PIN gets checkin/list's answer, which does not carry the flag.
function showGuide() {
  const guide = firstNight && BADGE && drivers.length > 0 ? firstNightGuide() : null;
  if (guide) box.appendChild(guide);
}

async function api(action, payload) {
  const r = await fetch('/api/v1/c/' + encodeURIComponent(CLUB) + '/checkin/' + action, {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify(payload),
    cache: 'no-store',
  });
  let body = {};
  try { body = await r.json(); } catch (e) { /* an empty answer is still an answer */ }
  return { status: r.status, body };
}

// The PIN lasts as long as the tab does, and no longer: a phone handed
// back to its owner should not stay unlocked.
function pin() { try { return sessionStorage.getItem(PIN_KEY) || ''; } catch (e) { return ''; } }
function setPin(v) {
  try {
    // A pass belongs to the PIN it was earned with, so any new PIN - or
    // none - starts without one.
    sessionStorage.removeItem(PIN_KEY + '-pass');
    if (v) sessionStorage.setItem(PIN_KEY, v);
    else { sessionStorage.removeItem(PIN_KEY); sessionStorage.removeItem(PIN_KEY + '-racer'); }
  } catch (e) {}
}

// What the relay answered the right PIN with, sent back with it on every
// poll: it keeps this phone signed in even while the club's PIN sign-in
// is closed because somebody else has been guessing. Kept and forgotten
// with the PIN.
function pass() { try { return sessionStorage.getItem(PIN_KEY + '-pass') || ''; } catch (e) { return ''; } }
function setPass(v) { try { if (typeof v === 'string' && v) sessionStorage.setItem(PIN_KEY + '-pass', v); } catch (e) {} }

// Whether the stored PIN has opened a racer's own view before - kept
// with the PIN so a reload knows, and gone whenever the PIN goes. Only
// used to say why a PIN that used to work was refused.
function wasRacer() { try { return sessionStorage.getItem(PIN_KEY + '-racer') === '1'; } catch (e) { return false; } }
function markRacer() { try { sessionStorage.setItem(PIN_KEY + '-racer', '1'); } catch (e) {} }

function isIn(d) {
  const p = pending.get(d.id);
  return p && p.until > Date.now() ? p.wanted : d.checkedIn === true;
}

function initials(name) {
  const words = String(name || '').trim().split(' ').filter(Boolean);
  const first = words.length > 0 ? words[0].charAt(0) : '?';
  const last = words.length > 1 ? words[words.length - 1].charAt(0) : '';
  return (first + last).toUpperCase();
}

function avatar(d, size) {
  return img(d.photo, 'av ' + size, d.name) || '<span class="av ' + size + ' ini">' + esc(initials(d.name)) + '</span>';
}

function facts(d) {
  return [d.number ? '#' + d.number : '', d.className].filter(Boolean).map(esc).join(' &middot; ');
}

function closedNote() {
  closed = true;
  box.innerHTML = '<div class="solo"><h2>Check-in is closed</h2>' +
    '<p class="when">Online check-in opens when the timing desk switches it on. Try again closer to the start, or check in at the desk.</p></div>';
}

async function tap(d) {
  const wanted = !isIn(d);
  pending.set(d.id, { wanted, until: Date.now() + 20000 });
  draw();

  // The pass a right PIN earned, when this tab has one, so a driver with a
  // personal PIN is let through (26 Oct 2026 - see TAP_PIN_JS). Left out
  // when there is none, as a tap always was.
  const held = pass();
  // A badge alone is not enough for a driver with a PIN: ask for it.
  // Only the driver's OWN racer pass is ever kept here - the relay hands
  // one back only for that driver's own PIN - so a desk PIN can never be
  // left behind on a driver's phone (26 Oct 2026, review).
  const answer = await tapWithPin((payload) => api('tap', payload), held ? { id: d.id, wanted, pass: held } : { id: d.id, wanted });

  if (answer !== null && answer.status === 200 && typeof answer.body.pass === 'string' && answer.body.pass !== '') {
    setPass(answer.body.pass);
  }

  if (answer === null || answer.status !== 200) {
    pending.delete(d.id);
    draw();
    toast(answer && answer.body.error ? answer.body.error : 'Could not reach the relay. Try again.');
    return;
  }

  if (navigator.vibrate) navigator.vibrate(30);
  toast(d.name + (wanted ? ' is checked in.' : ' is checked out.'));
}

// ---- one driver, from a badge

function drawOne() {
  // Tonight's entry, paid or owing (12 Nov 2026, setup plan step 8): the
  // laptop's own words, "Entry: $15.00 - pay at the desk" or "Paid ✓". The
  // relay only ever hands it with this one driver - to their badge or their
  // PIN - and never on the staff list, so nobody sees anyone else's money.
  // Inside drawOne, so drawOne still stands on its own.
  function entryLine(d) {
    const e = d && d.entry && typeof d.entry === 'object' ? d.entry : null;
    if (!e || typeof e.words !== 'string' || e.words.trim() === '') return '';
    return '<p class="fee' + (e.paid === true ? ' ok' : '') + '">' + esc(e.words) + '</p>';
  }

  const d = drivers[0];
  if (!d) return;
  const on = isIn(d);

  box.innerHTML = '<div class="solo">' + avatar(d, 'big') +
    '<h2>' + esc(d.name) + '</h2>' +
    '<div class="when">' + [facts(d), esc(eventName)].filter(Boolean).join(' &middot; ') + '</div>' +
    entryLine(d) +
    '<button class="go' + (on ? ' on' : '') + '" id="go" type="button">' + (on ? 'Checked in &#10003;' : 'Check in') + '</button>' +
    '<p class="when">' + (on ? 'Tap again if you need to check out.' : 'One tap and the timing desk knows you are here.') + '</p>' +
    '</div>' +
    // THEIR OWN NIGHT, FROM THE ONE PAGE THEY ALREADY REACH WITH THEIR
    // CODE. A driver's night is opened by the twenty characters on their
    // badge, and this is the only page in the club's whole site that
    // already has them - so without this link a club would have to
    // compose and send every driver their own address by hand, and the
    // feature would go unused.
    //
    // The code goes in the FRAGMENT, which is never sent to any server:
    // the night's own route takes it in a POST body for exactly that
    // reason, and a link that put it back in a query would have undone it
    // from here. Only drawn with a real badge in the address - a racer
    // signed in by PIN has not shown a code - and only for a club that
    // offers it.
    // A racer signed in by PIN has shown no code, but the relay's answer
    // to their PIN carries it as their id (29 Oct 2026, relay navigation
    // round 2), so they get the same link.
    (nights && (BADGE || (racer && /^[0-9a-f]{20}$/.test(String(d.id))))
      ? '<p class="note"><a class="more" href="/c/' + encodeURIComponent(CLUB) + '/night#d=' + encodeURIComponent(BADGE || d.id) + '">See your racing from last time</a></p>'
      : '') +
    '<p class="note">' +
    (racer
      ? '<a class="more" href="?" id="signout">Not you? Sign out</a>'
      : '<a class="more" href="?">Not you? Open the full list</a>') +
    '</p>';

  document.getElementById('go').addEventListener('click', () => tap(d));

  const out = document.getElementById('signout');
  if (out) out.addEventListener('click', (e) => { e.preventDefault(); signOut(); });
}

// Forgets the racer's PIN on this phone and goes back to the PIN box.
function signOut() {
  setPin('');
  racer = false;
  drivers = [];
  pending.clear();
  drawPin('');
}

async function loadOne() {
  const answer = await api('one', { id: BADGE }).catch(() => null);

  if (answer === null) {
    if (drivers.length === 0) box.innerHTML = '<p class="note bad">Can’t reach the club’s live pages right now. This page keeps trying.</p>';
    return;
  }

  if (answer.status === 409) { closedNote(); return; }

  // Busy, not wrong: keep what is on screen and let the next poll try.
  if (answer.status === 429 || answer.status >= 500) { busy(answer); return; }

  if (answer.status !== 200) {
    box.innerHTML = '<div class="solo"><h2>QR check-in not recognized</h2><p class="when">' + esc(answer.body.error || '') +
      '</p></div><p class="note"><a class="more" href="?">Open the full list instead</a></p>';
    return;
  }

  closed = false;
  drivers = [answer.body.driver];
  eventName = answer.body.event || '';
  nights = answer.body.nights === true;
  firstNight = answer.body.firstNight === true;
  drawOne();
  showGuide();
  touched();
}

// ---- behind a PIN: everybody for the desk's PIN, one racer for their own

function drawPin(message) {
  built = false;
  box.innerHTML = '<form class="pin" id="pinform">' +
    '<label for="pin">Your PIN</label>' +
    '<input id="pin" inputmode="numeric" autocomplete="off" maxlength="8" required>' +
    '<p class="when">Racers: your personal PIN from your email. Staff: the desk PIN.</p>' +
    '<button class="go" type="submit">Continue</button>' +
    (message ? '<p class="note bad">' + esc(message) + '</p>' : '') +
    '<p class="when">Got a QR check-in? Scan it with your phone camera instead. If the club gave you a personal PIN, it asks for it when you tap Check in.</p>' +
    '</form>';

  document.getElementById('pinform').addEventListener('submit', (e) => {
    e.preventDefault();
    setPin(document.getElementById('pin').value.trim());
    loadList();
  });

  document.getElementById('pin').focus();
}

// The search box and filter are built once and the rows beneath them
// redrawn - rebuilding the box on every refresh would snatch the
// keyboard away from whoever was typing in it.
function buildList() {
  built = true;
  box.innerHTML =
    '<div class="tally"><b id="tally">0</b><span class="when" id="tallyof"></span></div>' +
    '<div class="bar"><i id="barfill" style="width:0"></i></div>' +
    '<div class="tools"><select id="cls" style="display:none"></select>' +
    '<input id="find" type="search" placeholder="Find a name" autocomplete="off"></div>' +
    '<div class="day" id="evt"></div><div id="rows"></div>';

  document.getElementById('find').addEventListener('input', draw);
  document.getElementById('cls').addEventListener('change', draw);
  document.getElementById('rows').addEventListener('click', (e) => {
    const row = e.target instanceof Element ? e.target.closest('.ci-row') : null;
    const d = row ? drivers.find((x) => x.id === row.getAttribute('data-id')) : null;
    if (d) tap(d);
  });
}

function drawList() {
  // Built again whenever the box no longer holds it: a failed poll with
  // nobody on the list yet writes its note over the whole box, and with
  // only the flag to go on the next good answer found no search field and
  // threw - every poll after it too, until the page was reloaded.
  if (!built || !document.getElementById('rows')) buildList();

  const q = document.getElementById('find').value.trim().toLowerCase();
  const picker = document.getElementById('cls');
  const classes = [...new Set(drivers.map((d) => d.className).filter(Boolean))].sort();
  const chosen = picker.value;

  // By name, not by how many: a class renamed, or one gone as another
  // came, left the old name in the picker to match nobody.
  const offered = [...picker.options].slice(1).map((o) => o.value);
  if (picker.options.length !== classes.length + 1 || offered.some((v, i) => v !== classes[i])) {
    picker.innerHTML = '<option value="">Every class</option>' +
      classes.map((c) => '<option value="' + esc(c) + '">' + esc(c) + '</option>').join('');
    picker.value = classes.includes(chosen) ? chosen : '';
  }

  picker.style.display = classes.length > 1 ? '' : 'none';

  const inCount = drivers.filter(isIn).length;
  document.getElementById('tally').textContent = inCount;
  document.getElementById('tallyof').textContent = 'of ' + drivers.length + ' checked in';
  document.getElementById('barfill').style.width = drivers.length ? Math.round(inCount / drivers.length * 100) + '%' : '0';
  document.getElementById('evt').textContent = eventName;

  const shown = drivers
    .filter((d) => !picker.value || d.className === picker.value)
    .filter((d) => !q || String(d.name).toLowerCase().includes(q) || String(d.number) === q);

  document.getElementById('rows').innerHTML = shown.length === 0
    ? '<p class="note">' + (drivers.length === 0 ? 'Nobody is on the check-in list yet.' : 'Nobody matches.') + '</p>'
    : shown.map((d) => {
        const on = isIn(d);
        return '<button type="button" class="ci-row' + (on ? ' on' : '') + '" data-id="' + esc(d.id) + '">' +
          avatar(d, '') +
          '<span class="who"><b>' + esc(d.name) + '</b><span>' + facts(d) + '</span></span>' +
          '<span class="tick">' + (on ? 'Checked in &#10003;' : 'Tap to check in') + '</span></button>';
      }).join('');
}

async function loadList() {
  const p = pin();

  if (!p) {
    // Only once: a refresh redrawing the form would wipe a half-typed PIN.
    if (!document.getElementById('pinform')) drawPin('');
    return;
  }

  const answer = await api('list', { pin: p, pass: pass() }).catch(() => null);

  // Signed out, or another PIN typed, while this was on its way: it
  // answers a question nobody is asking any more.
  if (pin() !== p) return;

  if (answer === null) {
    if (drivers.length === 0) box.innerHTML = '<p class="note bad">Can’t reach the club’s live pages right now. This page keeps trying.</p>';
    return;
  }

  if (answer.status === 409) { closedNote(); return; }

  // Read before the PIN is forgotten, since forgetting it forgets this.
  const changed = racer || wasRacer();

  // Only a wrong PIN forgets the PIN. A 429 is the relay saying "not so
  // fast" - to a whole paddock sharing one address, as often as not - and
  // treating that as a wrong PIN logged everybody out of a list they had
  // every right to, then made them type the PIN into a lockout.
  if (answer.status === 403) {
    setPin('');
    racer = false;
    drivers = [];
    drawPin(changed ? 'That PIN has changed - check your latest email.' : (answer.body.error || 'That PIN is not right.'));
    return;
  }

  if (answer.status !== 200) { busy(answer); return; }

  setPass(answer.body.pass);

  // A racer's own PIN: just them, drawn exactly as a badge draws them.
  // The poll carries on re-sending the PIN, so a PIN the laptop has since
  // replaced is noticed within one poll rather than at the next reload.
  if (answer.body.mode === 'racer' && answer.body.driver) {
    racer = true;
    closed = false;
    built = false;
    markRacer();
    drivers = [answer.body.driver];
    eventName = answer.body.event || '';
    drawOne();
    touched();
    return;
  }

  if (racer) { racer = false; built = false; }
  if (closed) { closed = false; built = false; }
  drivers = Array.isArray(answer.body.drivers) ? answer.body.drivers : [];
  eventName = answer.body.event || '';
  drawList();
  touched();
}

// Whatever is on screen stays; the reason goes in a toast, or in the box
// if there is nothing on screen yet. The poll carries on and clears it.
function busy(answer) {
  // The relay's own words first: a 429 may be this connection going too
  // fast, or the whole club's PIN sign-in closed for hours, and only the
  // relay knows which.
  const why = (answer.body && answer.body.error) || (answer.status === 429
    ? 'Too many attempts from this connection. Wait a few minutes - this page will try again by itself.'
    : 'The club’s live pages didn’t answer just now. This page keeps trying.');
  if (drivers.length > 0) toast(why);
  else box.innerHTML = '<p class="note bad">' + esc(why) + '</p>';
}

function draw() {
  if (BADGE || racer) { drawOne(); showGuide(); } else if (built) drawList();
}

// Ten seconds for both. A paddock of phones on one connection all polling
// is what the relay's per-address limit sees; five seconds each doubled
// that for no reader's benefit - a tap shows at once on the phone that
// made it, whatever the poll.
poll(BADGE ? loadOne : loadList, 10000);
`;

export function checkinPage(club: string, clubName: string, context: PageContext = DEFAULT_CONTEXT): string {
  return shell({
    club,
    clubName,
    active: "checkin",
    heading: "Check in",
    sub: "Let the timing desk know you're here - from your own phone, on any network.",
    body: '<div id="ci"><p class="note">Loading&hellip;</p></div>',
    script: CHECKIN_JS,
  }, context);
}

// ---------------------------------------------------------------- sign-up

/**
 * Driver sign-up: a new driver, invited by the desk, putting themselves on
 * the club's books from their own phone.
 *
 * Reached only by the link in an invite (or the address the desk reads
 * out), so it is never in the nav bar and never on the home page - there
 * is nothing here for anybody without a code. The invite link carries the
 * code after a #, which a browser never sends to any server, and the page
 * takes it out of the address bar as soon as it has read it, so it is not
 * left in the history for the next person to pick the phone up.
 *
 * The code is traded for a pass (signup/signin), kept in this browser's
 * own storage so that closing the tab and coming back - or opening the
 * invite link again - shows where the sign-up stands rather than asking
 * for the code again. The pass opens this one sign-up and nothing else.
 * localStorage rather than check-in's sessionStorage for exactly that
 * reason: the answer can take a day, and a new driver who has to find
 * their invite email again to see it is one who asks at the desk instead.
 *
 * While the desk has it the page polls signup/status every ten seconds,
 * and "You are in!" appears by itself - with a link to the driver's own
 * check-in card when the laptop sends one.
 */
const SIGNUP_JS = `
const box = document.getElementById('su');
const PASS_KEY = 'hg-signup-' + CLUB;
const BASE = '/c/' + encodeURIComponent(CLUB);

let classes = [];
let eventName = '';
// What the relay last said about this sign-up, or null before it has said anything.
let standing = null;
// WHY (23 Oct 2026, bug hunt 10): true while the last status read failed
// before the relay had said anything. The page promised "This page will keep
// trying", but the polls below only ran for a pending sign-up, so with
// standing still null nothing ever asked again. Set only by refresh()'s own
// failures, so the code box and an in-flight signIn are never polled under.
let retrying = false;
// True while the form is on screen, so a poll never redraws it under somebody
// typing - unless the desk has answered meanwhile (see refresh). 17 Oct 2026,
// Bug Hunt 8, A21-2: the polls now run while editing a pending sign-up, or
// that answer could never arrive.
let editing = false;

function held() { try { return localStorage.getItem(PASS_KEY) || ''; } catch (e) { return ''; } }
function hold(v) {
  try {
    if (v) localStorage.setItem(PASS_KEY, v); else localStorage.removeItem(PASS_KEY);
  } catch (e) { /* this visit still works; coming back will ask for the code */ }
}

async function api(action, payload) {
  const r = await fetch('/api/v1/c/' + encodeURIComponent(CLUB) + '/signup/' + action, {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify(payload),
    cache: 'no-store',
  });
  let body = {};
  try { body = await r.json(); } catch (e) { /* an empty answer is still an answer */ }
  return { status: r.status, body };
}

// Digits only: the desk shows a code as "1234 5678", and people type what
// they see - the space, a dash, whatever the keyboard offers.
function digits(v) { return String(v || '').replace(/[^0-9]/g, ''); }

// The code from an invite link (#code=12345678), taken off the address
// straight away. Never sent anywhere but to signup/signin.
function codeFromLink() {
  const m = /code=([0-9 -]{6,12})/.exec(location.hash || '');
  if (!location.hash) return '';
  try { history.replaceState(null, '', location.pathname + location.search); } catch (e) { location.hash = ''; }
  return m ? digits(m[1]) : '';
}

function closedNote() {
  editing = false;
  box.innerHTML = '<div class="solo"><h2>Sign-up is not open right now.</h2>' +
    '<p class="when">The timing desk opens it when they are ready for new drivers. Try your invite link again later, or ask at the desk.</p></div>';
}

function trouble(text) {
  box.innerHTML = '<p class="note bad">' + esc(text) + '</p>';
}

// ---- the code

function drawCode(message) {
  editing = false;
  standing = null;
  retrying = false;
  box.innerHTML = '<form class="pin" id="codeform">' +
    '<label for="code">Your sign-up code</label>' +
    '<input id="code" inputmode="numeric" autocomplete="one-time-code" maxlength="12" required>' +
    '<p class="when">It is in your invite email, or the timing desk can give you one.</p>' +
    '<button class="go" type="submit">Continue</button>' +
    (message ? '<p class="note bad">' + esc(message) + '</p>' : '') +
    '</form>';

  document.getElementById('codeform').addEventListener('submit', (e) => {
    e.preventDefault();
    const code = digits(document.getElementById('code').value);
    if (code) signIn(code);
  });

  document.getElementById('code').focus();
}

async function signIn(code) {
  box.innerHTML = '<p class="note">Checking your code&hellip;</p>';
  const answer = await api('signin', { pin: code, pass: held() }).catch(() => null);

  if (answer === null) { drawCode('Can’t reach the club’s live pages. Check your signal and try again.'); return; }
  if (answer.status === 409) { closedNote(); return; }
  if (answer.status !== 200) { drawCode(answer.body.error || 'That code is not right.'); return; }

  take(answer.body);
}

// ---- what the relay said

function take(body) {
  if (typeof body.pass === 'string' && body.pass) hold(body.pass);
  classes = Array.isArray(body.classes) ? body.classes.filter((c) => typeof c === 'string') : [];
  eventName = typeof body.event === 'string' ? body.event : '';
  standing = body.status && typeof body.status === 'object' ? body.status : { state: 'open' };
  draw();
  touched();
}

function draw() {
  const state = standing ? standing.state : '';
  if (state === 'open') drawForm(null);
  else if (state === 'pending') drawPending();
  else if (state === 'approved') drawApproved();
  else if (state === 'rejected') drawRejected();
  else drawCode('');
}

async function refresh() {
  const p = held();
  if (!p) return;

  const answer = await api('status', { pass: p }).catch(() => null);

  // Signed out, or signed in again with another code, while this was on its way.
  if (held() !== p) return;

  retrying = false;

  if (answer === null) {
    if (!standing) { trouble('Can’t reach the club’s live pages right now. This page keeps trying.'); retrying = true; }
    return;
  }

  if (answer.status === 409) { closedNote(); return; }

  // The pass opens nothing any more - the invite was cancelled, or ran out
  // before anything was sent. Back to the code, with the relay's reason.
  if (answer.status === 403) { hold(''); drawCode(answer.body.error || ''); return; }

  if (answer.status !== 200) {
    if (!standing) { trouble(answer.body.error || 'The club’s live pages didn’t answer just now. This page keeps trying.'); retrying = true; }
    return;
  }

  const next = answer.body.status && typeof answer.body.status === 'object' ? answer.body.status : { state: 'open' };

  // Somebody filling in the form is left alone - unless the desk has
  // answered meanwhile, which is worth interrupting them for.
  if (editing && (next.state === 'open' || next.state === 'pending')) {
    standing = next;
    return;
  }

  take(answer.body);
}

// ---- the form

function kindOf() {
  const picked = document.querySelector('input[name="kind"]:checked');
  return picked ? picked.value : '';
}

function drawForm(prefill) {
  editing = true;
  const f = prefill || {};
  const kind = f.transponderKind || '';

  const classField = classes.length > 0
    ? '<select id="f-class" required><option value="">Pick a class</option>' +
      classes.map((c) => '<option value="' + esc(c) + '"' + (c === f.className ? ' selected' : '') + '>' + esc(c) + '</option>').join('') +
      '</select>'
    : '<input id="f-class" maxlength="60" autocomplete="off" value="' + esc(f.className || '') + '">';

  const choice = (value, label) =>
    '<label class="opt"><input type="radio" name="kind" value="' + value + '"' + (kind === value ? ' checked' : '') + ' required> ' + label + '</label>';

  box.innerHTML =
    (eventName ? '<div class="day">' + esc(eventName) + '</div>' : '') +
    '<form class="su" id="suform" novalidate>' +
    '<label class="f">Driver&rsquo;s name' +
    '<input id="f-name" maxlength="60" autocomplete="name" required value="' + esc(f.name || '') + '"></label>' +
    '<label class="f">Class' + classField + '</label>' +
    '<fieldset><legend>Transponder</legend>' +
    choice('own', 'I have my own') +
    '<label class="f" id="f-tx-row"' + (kind === 'own' ? '' : ' hidden') + '>Transponder number' +
    '<input id="f-tx" inputmode="numeric" maxlength="20" autocomplete="off" value="' + esc(f.transponder || '') + '">' +
    '<span class="hint">The number printed on it.</span></label>' +
    choice('rental', 'I&rsquo;d like to rent one from the club') +
    choice('unknown', 'I don&rsquo;t know yet') +
    '</fieldset>' +
    '<label class="f">Car <span class="hint">optional</span>' +
    '<input id="f-car" maxlength="60" autocomplete="off" value="' + esc(f.car || '') + '"></label>' +
    '<label class="f">Email' +
    '<input id="f-email" type="email" maxlength="254" autocomplete="email" value="' + esc(f.email || '') + '">' +
    '<span class="hint">Where the club sends your own check-in PIN once you are signed up.</span></label>' +
    '<label class="chk"><input id="f-guardian" type="checkbox"' + (f.guardian ? ' checked' : '') + '> ' +
    'I am a parent or guardian signing up a driver under 18</label>' +
    '<button class="go" id="send" type="submit">Send to the timing desk</button>' +
    '<p class="note bad" id="why" hidden></p>' +
    '</form>';

  document.querySelectorAll('input[name="kind"]').forEach((el) => el.addEventListener('change', () => {
    document.getElementById('f-tx-row').hidden = kindOf() !== 'own';
  }));

  document.getElementById('suform').addEventListener('submit', (e) => {
    e.preventDefault();
    send();
  });
}

function formError(text) {
  const why = document.getElementById('why');
  if (!why) { toast(text); return; }
  why.textContent = text;
  why.hidden = false;
  why.scrollIntoView({ block: 'nearest' });
}

async function send() {
  const value = (id) => document.getElementById(id).value.trim();
  const kind = kindOf();

  // The relay checks all of this again and says what is wrong in its own
  // words; these are only the ones worth saying before a round trip.
  if (!value('f-name')) { formError("Type the driver's name."); return; }
  if (!value('f-class')) { formError('Pick a class.'); return; }
  if (!kind) { formError("Say whether you have your own transponder, would like to rent one, or don't know yet."); return; }
  if (kind === 'own' && !value('f-tx')) { formError("Type your transponder's number."); return; }

  const form = {
    name: value('f-name'),
    className: value('f-class'),
    transponderKind: kind,
    transponder: kind === 'own' ? value('f-tx') : '',
    car: value('f-car'),
    email: value('f-email'),
    guardian: document.getElementById('f-guardian').checked,
  };

  const button = document.getElementById('send');
  button.disabled = true;

  const answer = await api('submit', { pass: held(), form }).catch(() => null);

  if (answer === null) {
    button.disabled = false;
    formError('Can’t reach the club’s live pages. Check your signal and try again - nothing has been lost.');
    return;
  }

  if (answer.status === 409) { closedNote(); return; }

  // Already answered, or the invite has gone: the status says which.
  if (answer.status === 403) { editing = false; await refresh(); return; }

  if (answer.status !== 200) {
    button.disabled = false;
    formError(answer.body.error || 'That didn’t go through just now. Try again in a moment.');
    return;
  }

  editing = false;
  standing = answer.body.status || { state: 'pending', form };
  draw();
  touched();
  toast('Sent to the timing desk.');
}

// ---- where it stands

function summary(f) {
  const tx = f.transponderKind === 'own' ? f.transponder
    : f.transponderKind === 'rental' ? 'Would like to rent one'
    : "Doesn't know yet";
  const line = (label, v) => v ? '<li><span class="when">' + label + '</span><span>' + esc(v) + '</span></li>' : '';

  return '<ul class="list facts">' +
    line('Name', f.name) +
    line('Class', f.className) +
    line('Transponder', tx) +
    line('Car', f.car) +
    line('Email', f.email) +
    (f.guardian ? '<li><span>Signed up by a parent or guardian</span></li>' : '') +
    '</ul>';
}

function drawPending() {
  editing = false;
  const f = standing.form && typeof standing.form === 'object' ? standing.form : {};

  box.innerHTML = '<div class="solo"><h2>With the timing desk</h2>' +
    '<p class="when">Your sign-up is with the timing desk. This page updates by itself once they have answered - ' +
    'or close it, and open your invite link again later.</p>' +
    summary(f) +
    '<button class="go" id="change" type="button">Change my details</button></div>';

  document.getElementById('change').addEventListener('click', () => drawForm(f));
}

function drawApproved() {
  editing = false;
  const d = standing.driver && typeof standing.driver === 'object' ? standing.driver : null;
  const card = d && /^[0-9a-f]{20}$/.test(String(d.id)) ? BASE + '/checkin?d=' + d.id : '';

  box.innerHTML = '<div class="solo"><h2>You are in!</h2>' +
    '<p class="when">' + (d && d.name ? esc(d.name) + ' is' : 'You are') + " on the club's books" +
    (d && d.className ? ' in ' + esc(d.className) : '') + (d && d.number ? ', number ' + esc(d.number) : '') + '.</p>' +
    (standing.checkedIn ? '<p class="when">You are checked in for today.</p>' : '') +
    (standing.message ? '<p class="when">' + esc(standing.message) + '</p>' : '') +
    (card
      ? '<a class="go" href="' + card + '">Open my check-in card</a>' +
        '<p class="when">Keep it - add it to your home screen. It checks you in at every meeting.</p>'
      : '') +
    // Go to Me (29 Oct 2026, relay navigation round 3): where their own
    // nights open from here on, so a new driver learns the tab exists.
    '<p class="when">Your own races and results open under Me, at the bottom of the page on a phone.</p>' +
    '<a class="more" href="' + BASE + '/mynight">Go to Me</a>' +
    '</div>';
}

function drawRejected() {
  editing = false;
  box.innerHTML = '<div class="solo"><h2>Not signed up</h2>' +
    '<p class="when">' + esc(standing.message || "The timing desk couldn't take this sign-up.") + '</p>' +
    '<p class="when">Ask at the timing desk if you are not sure why.</p></div>';
}

// ---- start

const fromLink = codeFromLink();

if (fromLink) signIn(fromLink);
else if (held()) { box.innerHTML = '<p class="note">Loading&hellip;</p>'; refresh(); }
else drawCode('');

// Only while the desk has it: an open form, an answer or the code box has
// nothing to wait for. Ten seconds, as check-in's page polls.
// ...or while a first status read failed and the page said it would keep trying.
setInterval(() => {
  if (!document.hidden && ((standing && standing.state === 'pending') || retrying)) refresh();
}, 10000);

document.addEventListener('visibilitychange', () => {
  if (!document.hidden && ((standing && standing.state === 'pending') || retrying)) refresh();
});
`;

export function signupPage(club: string, clubName: string, context: PageContext = DEFAULT_CONTEXT): string {
  return shell({
    club,
    clubName,
    active: "signup",
    heading: "Sign up",
    sub: "New to the club? Put yourself on its books from your own phone, with the invite the timing desk sent you.",
    body: '<div id="su"><p class="note">Loading&hellip;</p></div>',
    script: SIGNUP_JS,
    noindex: true,
  }, context);
}

// ------------------------------------------------- a driver's own night

/**
 * ONE DRIVER'S OWN NIGHT, for somebody holding that driver's badge.
 *
 * Reached only by a link with their code in it, so it is never in the nav
 * bar, never on the home page, and noindex: there is nothing here for
 * anybody without a code, and nothing a search engine should hold a copy
 * of.
 *
 * THE CODE GOES IN THE BODY, NEVER THE QUERY, which is the one thing about
 * this page that is not ordinary. The code is the whole credential - twenty
 * hex characters HMAC'd from a transponder under the club's own secret -
 * and a query string lands in access logs, in the referrer any outbound
 * link carries, and in a shared browser's history. So the page reads the
 * code out of the address, POSTs it, and then REWRITES the address into the
 * "#d=" form: a fragment is never sent to any server, so a reload, a
 * bookmark or a forwarded link from that point on keeps the code out of
 * every log it would otherwise have reached.
 *
 * Both forms are read because both exist in the wild. The club's own
 * check-in badge is printed as "?d=<code>" and a driver may simply edit the
 * last word of it; a link the club sends should be the "#d=" form, and is
 * what this page hands back.
 *
 * ONE ANSWER FOR EVERY KIND OF NOTHING. The relay answers a bare 404
 * whether the club does not offer this, the driver has no night, or the
 * code is not a code - deliberately the same, so that somebody working
 * through guesses cannot learn which codes are real. This page keeps that
 * promise: one message, for all of it, and it never says which it was.
 *
 * THE DOWNLOAD IS BUILT HERE, in the browser, out of what the page already
 * holds. No endpoint, nothing stored, and nothing for the relay to serve
 * twice - the words are already on the screen.
 */
const NIGHT_JS = `${CLOCK_JS}
const box = document.getElementById('nt');

// The code, from either form. Validated to the relay's own shape before
// anything is sent, so a typed address cannot even make a request.
function codeFrom(raw) {
  const m = /[#?&]?d=([0-9a-fA-F]{20})(?:&|$)/.exec(String(raw || ''));
  return m ? m[1].toLowerCase() : '';
}

const CODE = codeFrom(location.hash) || codeFrom(location.search);

// Out of the query and into the fragment - see the note above. Only when
// it came from the query, and only when the browser will let us: a page
// that threw here would show nothing at all.
function tuck() {
  try {
    if (CODE && !codeFrom(location.hash)) {
      history.replaceState(null, '', location.pathname + '#d=' + CODE);
    }
  } catch (e) { /* the page still works; the code simply stays where it was */ }
}

let night = null;

// Stop following, from the Following line under their name (item 2 step 3).
document.addEventListener('click', (e) => {
  const b = e.target && e.target.closest ? e.target.closest('[data-unfollow]') : null;
  if (!b || typeof setFollowed !== 'function') return;
  setFollowed('');
  const line = b.closest('.me-following');
  if (line) line.remove();
});

// ONE ANSWER FOR EVERY KIND OF NOTHING, written once - see the note above.
// A closed club, a driver with no night, and a code that is not a code all
// land here. It names both possibilities and commits to neither, which
// tells somebody guessing nothing and tells a real driver what to do.
// Defined as a constant rather than typed twice: two copies of this are
// two places for it to drift into saying which.
const NOTHING = 'No night was found for that code. It may be that your club does not offer this, '
  + 'or that there is nothing filed for you yet.';

function lines(list) {
  return Array.isArray(list) ? list.filter((l) => typeof l === 'string' && l.trim() !== '') : [];
}

// Their podium videos were listed here from 21 to 28 Oct 2026; they now
// stay on the club's laptop (asked for by Asher), and the relay's answer
// no longer carries any.

function nothing(message) {
  box.innerHTML = '<p class="note">' + esc(message) + '</p>';
}

function draw() {
  const said = lines(night.lines);

  if (said.length === 0) {
    // A document with a name and no lines cannot come off the laptop -
    // it refuses to build one - so this is a relay holding something
    // from a build that could. Said plainly rather than drawn empty.
    nothing('There is nothing in this night yet. Ask at the timing desk.');
    return;
  }

  // The Following line (item 2 step 3): the followed driver, unless it is
  // the driver whose page this is - their full name, or it with the last
  // word cut short as the boards cut it ("Ella S" for "Ella Smith").
  function followingLine(me) {
    const who = typeof followed === 'function' ? followed() : '';
    if (!who) return '';
    const mine = String(me || '').trim().toLowerCase();
    const f = who.trim().toLowerCase();
    const words = mine.split(/\\s+/);
    const last = words.length > 1 ? words[words.length - 1] : '';
    const short = last ? words.slice(0, -1).join(' ') : '';
    if (f === mine || (short && f.indexOf(short + ' ') === 0 && last.indexOf(f.slice(short.length + 1)) === 0)) return '';
    return '<div class="me-following">Following: <b>' + esc(who) + '</b> <button type="button" class="linkish" data-unfollow>Stop following</button></div>';
  }

  // Whether the night's own name already says its day ("Race Day 6 Nov
  // 2026"): its day of the month and the month's first three letters.
  function nightSaysItsDay(n) {
    // WHY (23 Nov 2026, bug hunt 24): noon UTC, read in UTC. The month was
    // drawn in the club's zone from the phone's noon, so 12 hours or more
    // away, on the 1st or the last of a month, it named the wrong month.
    const d = n && typeof n.night === 'string' ? new Date(n.night + 'T12:00:00Z') : null;
    const title = String((n && n.title) || '').toLowerCase();
    if (!d || isNaN(d) || title === '') return false;
    const month = d.toLocaleDateString('en-GB', { month: 'short', timeZone: 'UTC' }).toLowerCase().slice(0, 3);
    return new RegExp('(^|\\\\D)' + d.getUTCDate() + '(\\\\D|$)').test(title) && title.indexOf(month) >= 0;
  }

  // The date once (14 Nov 2026, driver phone plan item 14): a night named
  // "Race Day 6 Nov 2026" already says its day, so "Friday 6 November 2026"
  // after it was the same thing twice.
  const head = [
    '<h2>' + esc(night.driver || 'Your night') + '</h2>',
    '<div class="sub">' + esc([night.title, nightSaysItsDay(night) ? '' : night.when].filter(Boolean).join(' · ')) + '</div>',
    // WHO YOU FOLLOW, APART FROM WHO YOU ARE (19 Nov 2026, driver phone
    // plan item 2 step 3): the driver this phone follows on the boards, in
    // smaller words under the name, with a way to stop. Not when it is them.
    followingLine(night.driver),
    // No "Send my family a link that follows me" under their name since
    // 15 Nov 2026 (Asher: "remove the family link from the top keep on
    // bottom"): the Family links card at the foot of Me makes them.
  ].join('');

  // A night of more than one car (22 Oct 2026, second transponder) draws
  // each car's facts and report card in that car's own section, under
  // drawExtras - so here there is only the heading.
  // (The test of carsOf, written out, so draw stays whole on its own.)
  const split = Array.isArray(night.cars) && night.cars.some((c) => c && typeof c === 'object' && typeof c.id === 'string' && c.id !== '');

  const body = split ? '' : '<ul class="night">' + said.map((l) => '<li>' + esc(l) + '</li>').join('') + '</ul>';

  // "nj" is the jump bar and "ng" the night at a glance, above the facts;
  // "nx" is where drawExtras() puts the races, the report card (since 28
  // Oct 2026, under the races), the driver score, progress, reach and
  // clips - built with the DOM rather than as markup, so all three are
  // empty hooks here and nothing more.
  // Their name and the night's title go first on the page, above their
  // live card and the first-night guide (4 Nov 2026, Asher: the guide is
  // "the second thing on the me page after the driver name/info"), in "nh"
  // where the page has one.
  const nameBox = document.getElementById('nh');
  if (nameBox) nameBox.innerHTML = head;
  // The tab bar ("nj"), the glance ("ng") and the cards ("nx") are places of
  // their own above this since 4 Nov 2026 (Asher: "Tabs should be above
  // right now card"), so a night not filed yet still has its cards.
  box.innerHTML = (nameBox ? '' : head) + body
    + '<div class="nshare">'
    + '<button id="pic" class="go" type="button">Make a picture to share</button>'
    + '</div>';

  // No "Save as a text file" since 4 Nov 2026 (asked for by Asher): the
  // picture is the one way a night leaves the page.
  const shot = document.getElementById('pic');
  if (shot) shot.addEventListener('click', picture);
}

// What a saved file is called. Their own name and the date, so a driver
// with three of these in a downloads folder can tell them apart - and
// through a character filter, because a name is whatever the club typed
// and this becomes a file name on somebody's phone.
function fileName(what, ext) {
  const who = String((what && what.driver) || '').replace(/[^A-Za-z0-9 ._-]/g, '_').trim();
  const day = String((what && what.night) || '').replace(/[^0-9-]/g, '');

  return (who || 'my night') + (day ? ' - ' + day : '') + '.' + ext;
}

// Handed straight to the browser. revokeObjectURL after, or every press
// leaks the whole file for as long as the tab is open.
function hand(blob, name) {
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');

  link.href = url;
  link.download = name;
  document.body.appendChild(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 10000);
}

// ---- the picture a driver actually shares ------------------------------
//
// DRAWN IN THIS BROWSER, AND THAT IS THE WHOLE POINT RATHER THAN A
// SHORTCUT (13 Oct 2026).
//
// The relay already draws 1200x630 cards for a shared RESULT, at
// /c/<club>/results/<id>/card.png, and pointing that machinery at a
// driver's night was the obvious next step. It is also the one thing this
// feature must not do. A card served from an address has to be KEYED by
// something, and the only key a night has is the driver's badge code - so
// the moment a driver posted their card to a club group, the address
// carrying that code would be in the post, in the referrer, and in the
// logs of whatever fetched it to draw the preview. Anybody who read the
// post could lift the twenty characters back out of it and open that
// driver's whole night - and check them in or out, because a tap needs
// the badge code and nothing else.
//
// So the one thing the card is FOR - being shared - is the thing that
// would turn its address into a published credential. A driver shares a
// PICTURE, never an address: the canvas is drawn here from what the page
// already holds, handed over as a file, and nothing about it exists on
// the relay. No route, no cache, no budget, and nothing to leak.
//
// 1200x630 all the same, because that is the size a chat app draws as a
// banner rather than a thumbnail (see CARD_WIDTH in card.ts).

const CARD_W = 1200;
const CARD_H = 630;

// Where the facts sit, and how many rows of them there is room for.
const CARD_PAD = 64;
const CARD_ROW = 34;
const CARD_FACTS_TOP = 250;
const CARD_ROWS = Math.floor((CARD_H - CARD_FACTS_TOP - CARD_PAD - 30) / CARD_ROW);

// One line of text broken into rows that fit. "measure" is passed in
// rather than taken from a canvas, so this can be reasoned about - and
// tested - without one.
//
// A single word wider than the whole card goes on a row of its own and
// overflows it. There is no hyphenation in a canvas, and the alternative,
// breaking mid-word, makes a lap time unreadable.
function wrap(text, width, measure) {
  const words = String(text || '').split(/\\s+/).filter(Boolean);
  const rows = [];
  let row = '';

  for (const word of words) {
    const next = row === '' ? word : row + ' ' + word;

    if (row !== '' && measure(next) > width) {
      rows.push(row);
      row = word;
    } else {
      row = next;
    }
  }

  if (row !== '') rows.push(row);

  return rows;
}

// Which facts fit, in the order they happened, and how many were left
// off. Filled until the rows run out rather than cut to a fixed count:
// one fact may take two rows and another one, so a fixed count either
// overflows the card or wastes half of it.
function fitLines(said, width, rows, measure) {
  const blocks = [];
  let used = 0;

  for (const line of said) {
    const wrapped = wrap(line, width, measure);

    if (used + wrapped.length > rows) break;

    blocks.push(wrapped);
    used += wrapped.length;
  }

  return { blocks: blocks, more: said.length - blocks.length };
}

// The club's own colours, off the page the shell has already styled, so
// the card looks like the club rather than like HeatCaller. Falls back to
// the stock palette for anything a club has not set.
function paint(name, fallback) {
  try {
    const value = getComputedStyle(document.documentElement).getPropertyValue(name).trim();
    return /^#[0-9a-fA-F]{3,8}$/.test(value) ? value : fallback;
  } catch (e) {
    return fallback;
  }
}

// HeatCaller's sun beside its name at the foot of the card (30 Oct 2026,
// relay branding), in HeatCaller's own colours whatever the club's: the
// logo's drawing, on its 256-unit square, scaled to size.
function sunTile(ctx, x, y, size) {
  const u = size / 256;
  ctx.save();
  ctx.translate(x, y);
  ctx.scale(u, u);
  ctx.beginPath();
  if (ctx.roundRect) ctx.roundRect(0, 0, 256, 256, 56); else ctx.rect(0, 0, 256, 256);
  ctx.clip();
  ctx.fillStyle = '#140829';
  ctx.fillRect(0, 0, 256, 256);

  ctx.save();
  ctx.beginPath();
  ctx.rect(0, 0, 256, 176);
  ctx.clip();
  const bands = ctx.createLinearGradient(0, 46, 0, 190);
  bands.addColorStop(0, '#FFE9A0');
  bands.addColorStop(0.222, '#FFE9A0');
  bands.addColorStop(0.222, '#FFB347');
  bands.addColorStop(0.5, '#FFB347');
  bands.addColorStop(0.5, '#FF5FA2');
  bands.addColorStop(1, '#FF5FA2');
  ctx.fillStyle = bands;
  ctx.beginPath();
  ctx.arc(128, 118, 72, 0, Math.PI * 2);
  ctx.fill();
  ctx.fillStyle = '#140829';
  ctx.fillRect(40, 130, 176, 6);
  ctx.fillRect(40, 146, 176, 8);
  ctx.fillRect(40, 163, 176, 10);
  ctx.restore();

  ctx.fillStyle = '#3B1063';
  ctx.fillRect(0, 176, 256, 80);
  ctx.strokeStyle = '#FF2E9A';
  ctx.lineWidth = 3;
  ctx.beginPath();
  for (const end of [[0, 214], [20, 256], [74, 256], [128, 256], [182, 256], [236, 256], [256, 214]]) {
    ctx.moveTo(128, 176);
    ctx.lineTo(end[0], end[1]);
  }
  for (const level of [190, 206, 228]) {
    ctx.moveTo(0, level);
    ctx.lineTo(256, level);
  }
  ctx.stroke();
  ctx.strokeStyle = '#FFD9F0';
  ctx.lineWidth = 4;
  ctx.beginPath();
  ctx.moveTo(0, 176);
  ctx.lineTo(256, 176);
  ctx.stroke();
  ctx.restore();
}

// DEMO RACES AND PRACTICE ON THE PICTURE TOO (6 Nov 2026, Asher: "allow
// make a picture to include demos and practice. just label them as such").
// The laptop's facts (night.lines) leave them out, so they are added here
// from the race list, each one starting with Demo or Practice - and left
// off while "Hide demo and practice" is ticked, as the list leaves them.
// With any on the card, the laptop's "only demo races or practice" line
// goes: the runs themselves say it.
const ONLY_RUNS_LINE = 'No races filed for you tonight - only demo races or practice.';

function runLines() {
  const races = Array.isArray(night && night.races) ? night.races : [];
  return shownRaces(races).filter((r) => runKind(r) !== '').map((r) => {
    const word = RUN_WORDS[runKind(r)];
    const label = typeof r.label === 'string' ? r.label.trim() : '';
    const bits = [word];
    if (label !== '' && label.toLowerCase() !== word.toLowerCase()) bits.push(label);
    bits.push(finishWords(r));
    if (num(r.laps) > 0) bits.push(plural(num(r.laps), 'lap', 'laps'));
    if (num(r.bestMs) > 0) bits.push('best ' + lap(Math.round(num(r.bestMs))));
    return bits.filter(Boolean).join(' · ');
  });
}

function pictureLines() {
  const runs = runLines();
  const facts = lines(night.lines);
  return (runs.length > 0 ? facts.filter((l) => l.trim() !== ONLY_RUNS_LINE) : facts).concat(runs);
}

function picture() {
  const canvas = document.createElement('canvas');

  canvas.width = CARD_W;
  canvas.height = CARD_H;

  const ctx = canvas.getContext('2d');

  if (!ctx || !canvas.toBlob) {
    // A toast, not nothing(): nothing() would replace the night itself.
    // 17 Oct 2026, Bug Hunt 8, A21-4.
    toast('This browser cannot make the picture.');
    return;
  }

  const face = '-apple-system, "Segoe UI", Roboto, system-ui, sans-serif';
  const bg = paint('--bg', '#0F0722');
  const text = paint('--text', '#F7F2FF');
  const muted = paint('--muted', '#9E8AC7');
  const primary = paint('--primary', '#FF2E9A');

  ctx.fillStyle = bg;
  ctx.fillRect(0, 0, CARD_W, CARD_H);

  // A band of the club's own colour down the left, which is what makes
  // two clubs' cards tell themselves apart in a feed.
  ctx.fillStyle = primary;
  ctx.fillRect(0, 0, 14, CARD_H);

  ctx.textBaseline = 'alphabetic';

  ctx.fillStyle = muted;
  ctx.font = '600 26px ' + face;
  ctx.fillText(CLUB_NAME, CARD_PAD, 96);

  ctx.fillStyle = text;
  ctx.font = '700 68px ' + face;
  ctx.fillText(night.driver || 'My night', CARD_PAD, 172);

  ctx.fillStyle = muted;
  ctx.font = '400 28px ' + face;
  ctx.fillText([night.title, night.when].filter(Boolean).join(' · '), CARD_PAD, 214);

  ctx.font = '400 26px ' + face;

  const room = CARD_W - CARD_PAD * 2;
  const fitted = fitLines(pictureLines(), room, CARD_ROWS, (v) => ctx.measureText(v).width);

  let y = CARD_FACTS_TOP;

  for (const block of fitted.blocks) {
    for (let i = 0; i < block.length; i++) {
      ctx.fillStyle = i === 0 ? text : muted;
      ctx.fillText(block[i], CARD_PAD, y);
      y += CARD_ROW;
    }

    y += 8;
  }

  // Said rather than hidden: a card that quietly dropped half a night
  // would have a driver sharing a picture that is not their evening.
  if (fitted.more > 0) {
    ctx.fillStyle = muted;
    ctx.font = 'italic 400 24px ' + face;
    ctx.fillText('and ' + fitted.more + ' more', CARD_PAD, y + 6);
  }

  sunTile(ctx, CARD_PAD, CARD_H - 66, 34);
  ctx.fillStyle = muted;
  ctx.font = '400 22px ' + face;
  ctx.fillText('Timed and called by HeatCaller', CARD_PAD + 46, CARD_H - 40);

  handOver(canvas);
}

// THE PICTURE GOES TO THE SHARE SHEET (4 Nov 2026, Asher: "Make a picture
// to share doesn't do anything"). It used to be handed over only as a
// download, and a phone drops a download from a page in a frame - which
// is every page opened from the home-screen icon - and an iPhone drops it
// from the icon anyway. Now: the phone's own share sheet with the picture
// in it, where the phone can share a file; otherwise the picture shown on
// the page itself to press and hold or save, so the button always shows it.
//
// Made with toDataURL rather than toBlob, so the share sheet is asked for
// in the same tick as the tap: a phone only opens one straight after a tap.
function pictureBlob(canvas) {
  const url = canvas.toDataURL('image/png');
  const raw = atob(url.slice(url.indexOf(',') + 1));
  const bytes = new Uint8Array(raw.length);
  for (let i = 0; i < raw.length; i++) bytes[i] = raw.charCodeAt(i);
  return { url: url, blob: new Blob([bytes], { type: 'image/png' }) };
}

function handOver(canvas) {
  let made;
  try { made = pictureBlob(canvas); } catch (e) {
    toast('This browser cannot make the picture.');
    return;
  }

  const name = fileName(night, 'png');
  let file = null;
  try { file = new File([made.blob], name, { type: 'image/png' }); } catch (e) { file = null; }

  let shareable = false;
  try {
    shareable = !!file && typeof navigator.share === 'function'
      && typeof navigator.canShare === 'function' && navigator.canShare({ files: [file] });
  } catch (e) { shareable = false; }

  if (!shareable) {
    showPicture(made, name);
    return;
  }

  navigator.share({ files: [file], title: night.driver || 'My night' }).catch((e) => {
    // Closing the sheet is them changing their mind, not a failure.
    if (e && e.name === 'AbortError') return;
    showPicture(made, name);
  });
}

// The picture on the page, over everything, with Save picture and Close.
// Built with the DOM: nothing here is markup.
function showPicture(made, name) {
  const old = document.getElementById('picview');
  if (old) old.remove();

  const view = document.createElement('div');
  view.id = 'picview';
  view.setAttribute('role', 'dialog');
  view.setAttribute('aria-label', 'Your picture to share');

  const img = document.createElement('img');
  img.src = made.url;
  img.alt = 'A picture of your night';

  const hint = document.createElement('p');
  hint.textContent = 'Press and hold the picture to save or share it.';

  const row = document.createElement('div');
  row.className = 'nshare';

  const keep = document.createElement('button');
  keep.type = 'button';
  keep.className = 'go';
  keep.textContent = 'Save picture';
  keep.addEventListener('click', () => hand(made.blob, name));

  const shut = document.createElement('button');
  shut.type = 'button';
  shut.className = 'go quiet';
  shut.textContent = 'Close';
  shut.addEventListener('click', () => view.remove());

  row.appendChild(keep);
  row.appendChild(shut);
  view.appendChild(img);
  view.appendChild(hint);
  view.appendChild(row);
  view.addEventListener('click', (e) => { if (e.target === view) view.remove(); });
  document.body.appendChild(view);
  shut.focus();
}


// ---- their evening as it happens ----------------------------------------
//
// 22 Oct 2026, driver experience (items 2-8). The relay's night answer now
// carries, beside the night itself, the driver's own entry in the private
// live document (next race, marshal duty, the last time their transponder
// was seen, whether they are checked in, whether it is their first night)
// and their own race clips. The page polls only the live part, every
// twenty seconds while it is on screen, and every five while a
// transponder check is waiting.
//
// EVERYTHING BELOW IS BUILT WITH createElement AND textContent, never as
// markup: race names, posts and penalty reasons are the club's own typing.
// The code goes only into POST bodies, through post(), exactly as the
// night's own read does - never into an address.

const lvBox = document.getElementById('lv');
const API = '/api/v1/c/' + encodeURIComponent(CLUB);
const SVG_NS = 'http://www.w3.org/2000/svg';

// Their own race calls, as the relay lists them.
let clips = [];
// Their live entry, or null when the laptop is not sending one.
let live = null;
// Phone clock minus relay clock, learned off each answer's Date header, so
// a phone set five minutes out still counts down to the right minute.
let skew = 0;
let firstNight = false;

// Check-in from this page: shown only once checkin/one has said check-in
// is open and they are on the list. pending holds a tap until the laptop's
// next live entry agrees, as the check-in page does.
const ci = { shown: false, on: false, busy: false, pending: null };

// Alerts: off until tapped, because a phone only lets a page beep or buzz
// after a touch. lastKey is what the call-up said last time.
let alertsOn = false;
let audio = null;
let lastKey = '';
// ALERTS FOR MORE THAN THE CALL-UP (4 Nov 2026, from the relay roadmap
// Asher asked to have built): their marshal duty coming up next, and their
// result filed, as well as their race - and, with the page in the
// background, a notice from the phone itself when it lets the page show
// one. lastDuty is what the duty said last time; racesSeen the races on
// the night when it was last drawn (-1 before the first answer).
let lastDuty = '';
let racesSeen = -1;

function dutyKey(m) {
  return m && typeof m === 'object' && typeof m.race === 'string' ? m.race + '|' + num(m.away) : 'none';
}

// PUSH ALERTS (6 Nov 2026, Asher: "Build real push alerts") - see push.ts
// on the relay. The page's own beep only ever worked while it was open on
// screen, and the phone's notice it tried for a page out of sight could
// never fire: the page stops polling once hidden, and phones refuse a
// notice made that way. Now "Turn on alerts" signs this phone up with the
// relay, which sends the phone's own notification - locked, in a pocket,
// page closed. On an iPhone only from the page on the Home Screen.
// pushState: '' not tried, 'waiting', 'on', 'blocked' (said no, or turned
// off in settings), 'install' (an iPhone outside the Home Screen app),
// 'unsupported', 'failed'.
let pushState = '';
const ALERTS_KEY = 'hc-alerts:' + CLUB;
// WHY (6 Nov 2026, bug hunt): alerts turned off while pushOn() was still
// signing up found no subscription to take off, and pushOn() then signed
// the phone up anyway - pushes to a phone showing alerts off. Each turn on
// or off is a new run; a run that is no longer the newest stops.
let pushRun = 0;

function keyBytes(text) {
  const s = String(text).replace(/-/g, '+').replace(/_/g, '/');
  const raw = atob(s + '='.repeat((4 - s.length % 4) % 4));
  const out = new Uint8Array(raw.length);
  for (let i = 0; i < raw.length; i++) out[i] = raw.charCodeAt(i);
  return out;
}

function pushSupported() {
  return typeof navigator === 'object' && 'serviceWorker' in navigator && typeof window.PushManager !== 'undefined' && typeof Notification === 'function';
}

function workerUrl() {
  return '/c/' + encodeURIComponent(CLUB) + '/sw.js';
}

// Signs this phone up. Asks for permission first and at once, inside the
// tap - an iPhone only asks from a tap.
function pushOn() {
  if (!pushSupported()) {
    pushState = /iPhone|iPad|iPod/.test(navigator.userAgent || '') ? 'install' : 'unsupported';
    return;
  }

  let asked = null;
  try { asked = Notification.requestPermission(); } catch (e) { asked = null; }
  pushState = 'waiting';
  const run = ++pushRun;

  Promise.resolve(asked).then(async (answer) => {
    if (run !== pushRun) return;
    const perm = answer || Notification.permission;
    if (perm !== 'granted') { pushState = 'blocked'; drawLive(); return; }
    try {
      await navigator.serviceWorker.register(workerUrl());
      const reg = await navigator.serviceWorker.ready;
      const k = await fetch(API + '/push/key', { cache: 'no-store' }).then((r) => r.json());
      if (!k || typeof k.key !== 'string') throw new Error('no key');
      let sub = await reg.pushManager.getSubscription();
      if (!sub) sub = await reg.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: keyBytes(k.key) });
      if (run !== pushRun) {
        // Turned off meanwhile: the phone forgets it too. On again, and
        // the newer run has it.
        if (!alertsOn) { try { await sub.unsubscribe(); } catch (e) { /* gone already */ } }
        return;
      }
      const a = await post('/push/subscribe', { id: CODE, sub: sub.toJSON(), label: pushLabel(), kinds: alertKinds() });
      if (run !== pushRun) return;
      pushState = a.status === 200 ? 'on' : 'failed';
      await pushTellOthers(sub);
    } catch (e) {
      if (run !== pushRun) return;
      pushState = 'failed';
    }
    drawLive();
  });
}

// THE OTHER DRIVERS ON THIS PHONE (bug hunt 20 #2). The switch and Which
// alerts are kept for the phone (ALERTS_KEY, ALERT_KINDS_KEY), and the
// phone has one push address that every driver signed in on it shares. Off
// and on again on Ella's page made a new address and told the relay for
// Ella only, so Ben's alerts went to the dead one while his page said on;
// a kind ticked off on Ella's page stayed on for Ben. Every driver on the
// phone is told whatever this page tells the relay.
function pushOthers() {
  try {
    const many = meDrivers().length > 1;
    return meDrivers().filter((d) => d.c !== CODE).map((d) => ({ c: d.c, label: many && meFirstName(d.n) !== '' ? meFirstName(d.n) : undefined }));
  } catch (e) { return []; }
}
async function pushTellOthers(sub) {
  for (const d of pushOthers()) {
    try { await post('/push/subscribe', { id: d.c, sub: sub.toJSON(), label: d.label, kinds: alertKinds() }); } catch (e) { /* told again when their page opens */ }
  }
}

// Takes this phone off: the relay forgets it, and so does the phone.
async function pushOff() {
  pushState = '';
  const run = ++pushRun;
  if (!pushSupported()) return;
  try {
    const reg = await navigator.serviceWorker.getRegistration(workerUrl());
    const sub = reg ? await reg.pushManager.getSubscription() : null;
    if (!sub || run !== pushRun) return;
    await post('/push/unsubscribe', { id: CODE, sub: { endpoint: sub.endpoint } });
    for (const d of pushOthers()) {
      try { await post('/push/unsubscribe', { id: d.c, sub: { endpoint: sub.endpoint } }); } catch (e) { /* the relay drops it on the first 410 */ }
    }
    if (run !== pushRun) return;
    await sub.unsubscribe();
  } catch (e) { /* the relay drops a phone the push service says is gone */ }
}

// A phone that turned alerts on before: on again, and signed up again
// quietly where it still is - a push address can change under it.
async function pushResume(everyone) {
  try { alertsOn = localStorage.getItem(ALERTS_KEY) === '1'; } catch (e) { alertsOn = false; }
  if (!alertsOn) return;
  if (!pushSupported()) { pushState = /iPhone|iPad|iPod/.test(navigator.userAgent || '') ? 'install' : 'unsupported'; return; }
  if (Notification.permission !== 'granted') { pushState = Notification.permission === 'denied' ? 'blocked' : ''; return; }
  try {
    const reg = await navigator.serviceWorker.getRegistration(workerUrl());
    const sub = reg ? await reg.pushManager.getSubscription() : null;
    if (!sub) { pushState = ''; return; }
    const a = await post('/push/subscribe', { id: CODE, sub: sub.toJSON(), label: pushLabel(), kinds: alertKinds() });
    pushState = a.status === 200 ? 'on' : 'failed';
    if (everyone) await pushTellOthers(sub);
  } catch (e) {
    pushState = 'failed';
  }
  drawLive();
}

// WHICH ALERTS (14 Nov 2026, driver phone plan item 9): my races, marshal
// duty, my results and club news, each on or off for this phone. Sent with
// the sign-up; the relay sends only what is on. All on until changed.
const ALERT_KINDS_KEY = 'hc-alert-kinds:' + CLUB;
const ALERT_KIND_WORDS = [['race', 'My races (next, staged, 5 minutes)'], ['marshal', 'Marshal duty'], ['result', 'My results'], ['news', 'Club news (a night called off)'], ['video', 'Race videos are up']];
function alertKinds() {
  try {
    const kept = JSON.parse(localStorage.getItem(ALERT_KINDS_KEY) || 'null');
    if (Array.isArray(kept)) {
      // A kind added since the phone chose (race video, 14 Nov 2026) starts
      // on, as it does for a phone that never chose - once, so turning it
      // off afterwards sticks. hc-alert-kinds-seen lists the kinds offered.
      const SEEN_KEY = 'hc-alert-kinds-seen:' + CLUB;
      const seen = JSON.parse(localStorage.getItem(SEEN_KEY) || '["race","marshal","result","news"]');
      const fresh = ALERT_KIND_WORDS.map((w) => w[0]).filter((k) => Array.isArray(seen) && seen.indexOf(k) < 0);
      if (fresh.length > 0) {
        fresh.forEach((k) => { if (kept.indexOf(k) < 0) kept.push(k); });
        localStorage.setItem(ALERT_KINDS_KEY, JSON.stringify(kept));
        localStorage.setItem(SEEN_KEY, JSON.stringify(ALERT_KIND_WORDS.map((w) => w[0])));
      }
      return kept.filter((k) => ALERT_KIND_WORDS.some((w) => w[0] === k));
    }
  } catch (e) { /* all on */ }
  return ALERT_KIND_WORDS.map((w) => w[0]);
}
function alertKindsBox() {
  const box = el('div', 'akinds');
  box.setAttribute('role', 'group');
  box.setAttribute('aria-label', 'Which alerts');
  const on = alertKinds();
  for (const [key, words] of ALERT_KIND_WORDS) {
    const label = el('label', 'chk');
    const tick = document.createElement('input');
    tick.type = 'checkbox';
    tick.checked = on.indexOf(key) >= 0;
    tick.addEventListener('change', () => {
      const now = alertKinds().filter((k) => k !== key);
      if (tick.checked) now.push(key);
      try {
        localStorage.setItem(ALERT_KINDS_KEY, JSON.stringify(now));
        localStorage.setItem('hc-alert-kinds-seen:' + CLUB, JSON.stringify(ALERT_KIND_WORDS.map((w) => w[0])));
      } catch (e) { /* this visit only */ }
      // Told again with the new choice; the subscription itself is the same.
      // Every driver on the phone, whose pages show this same choice.
      void pushResume(true);
    });
    label.appendChild(tick);
    label.appendChild(el('span', '', words));
    box.appendChild(label);
  }
  return box;
}

// What the card says under the switch.
function alertsWords() {
  const what = 'when your race is next, when it is staged, ' + alertsAlso();
  if (!alertsOn) return 'Your phone tells you ' + what;
  if (pushState === 'on') return 'Your phone will tell you ' + what + ' Even with this page closed and the phone locked.';
  if (pushState === 'waiting') return 'Setting up alerts on this phone...';
  if (pushState === 'install') return 'On an iPhone, alerts with this page closed need it on your Home Screen: tap Share, then Add to Home Screen, open it from there and turn alerts on. Until then keep this page open - it beeps ' + what;
  if (pushState === 'blocked') return 'Notifications are turned off for this site in your phone\\'s settings, so only this page can beep - keep it open. It beeps ' + what;
  if (pushState === 'unsupported') return 'This browser cannot alert you with the page closed. Keep this page open - it beeps ' + what;
  if (pushState === 'failed') return 'Alerts with the page closed could not be set up just now - tap off and on to try again. Until then keep this page open - it beeps ' + what;
  return 'Keep this page open. It beeps ' + what;
}

// The rest of what alerts cover, as the card says it: marshal duty only for
// a driver who has one.
function alertsAlso() {
  const m = live && live.marshal;
  return (m && typeof m === 'object' && typeof m.race === 'string' && m.race !== '' ? 'when your marshal duty is next ' : '') + 'and when your result is in.';
}

// On the page while it is open; the relay's push says it with the page
// closed (pushOn).
//
// A banner (12 Nov 2026, Asher: "theme in the in app notifications for the
// relay. can we make them a banner notification?"): it drops in from the top
// in the club's own colours - title bold, the words under it, a line each -
// the way the phone's own notifications look, instead of the small
// one-line pill that confirms a tap. Tap it to put it away; it goes by
// itself after eight seconds. A newer alert takes its place.
function alertNow(title, body) {
  buzz();
  let b = document.getElementById('hc-banner');
  if (!b) {
    b = document.createElement('div');
    b.id = 'hc-banner';
    b.className = 'hc-banner';
    b.setAttribute('role', 'alert');
    b.addEventListener('click', () => { b.className = 'hc-banner'; });
    document.body.appendChild(b);
  }
  b.textContent = '';
  const t = document.createElement('b');
  t.textContent = String(title || '');
  b.appendChild(t);
  const lines = String(body || '').split('\\n').filter((line) => line.trim() !== '');
  for (const line of lines) {
    const s = document.createElement('span');
    s.textContent = line;
    b.appendChild(s);
  }
  // Read out as one sentence, the way the pill read.
  b.setAttribute('aria-label', [String(title || '')].concat(lines).join(' - '));
  // Out and in again, so a second alert drops in rather than just changing.
  b.className = 'hc-banner';
  void b.offsetWidth;
  b.className = 'hc-banner on';
  clearTimeout(alertNow.timer);
  alertNow.timer = setTimeout(() => { b.className = 'hc-banner'; }, 8000);
}

// The race's top three under "Your result is in", as the push lists them.
function topLines(r) {
  const top = r && Array.isArray(r.top) ? r.top : [];
  return top.slice(0, 3)
    .filter((x) => x && num(x.p) > 0 && typeof x.n === 'string' && x.n.trim() !== '')
    .map((x) => num(x.p) + '. ' + x.n.trim() + (num(x.laps) > 0 ? ' - ' + num(x.laps) + (num(x.laps) === 1 ? ' lap' : ' laps') : '')
      + (num(x.p) === num(r.pos) ? ' (you)' : ''));
}

// --- Lap times in my ear, on their own night (29 Oct 2026, asked for by
// Asher) -------------------------------------------------------------------
// The Live page's spoken laps, without having to pick yourself: the laptop
// puts the tags of the driver's own cars in their private live entry
// (live.cars), the same tags their rows carry on the public board, so this
// page finds their row by tag rather than by a name somebody else may
// share. A car's target lap, when race control set one, comes with its tag:
// "Lap 7, 9.42, best lap, 0.2 under target, P2, 0.4 seconds behind", or
// with Time only ticked "9.42, best lap, 0.2 under target".
//
// Only drawn when the laptop sends the tags - an older HeatCaller does not,
// and then there is nothing to say whose row is theirs. The rest is the
// Live page's care: laps already on the board when it was turned on are not
// said, fewer laps or a different first lap is a new race, two laps in one
// read say the newest, and a phone has to be tapped after a reload before
// it may talk. While it is on and they are racing, the board is read every
// second and the phone is asked to keep the screen on.
const nightTalk = (function () {
  const canSpeak = typeof window.speechSynthesis === 'object' && window.speechSynthesis !== null
    && typeof SpeechSynthesisUtterance === 'function';
  const ON_KEY = 'hg-nighttalk-' + CLUB;
  const SHORT_KEY = 'hg-nighttalk-short-' + CLUB;
  const SAY_KEY = 'hg-nighttalk-say-' + CLUB;
  const AUTOLOCK = ' If your screen goes dark, set Auto-Lock to Never (iPhone: Settings, Display & Brightness) or the screen timeout to its longest (Android: Settings, Display) while you race.';

  let on = false, unlocked = false;
  const say = lvSayRead(SAY_KEY, SHORT_KEY);
  try {
    on = canSpeak && localStorage.getItem(ON_KEY) === '1';
  } catch (e) { /* off, and full calls */ }

  // Which car's laps were last counted, how many, and the first of them.
  let heardTag = '', heardLaps = 0, firstLap = 0;
  // Whether lap 1 has been heard - or was already done when counting began.
  let heardStart = false;
  // Their place when the last lap was said, for Places gained: 0 for none yet.
  let placeAt = 0;
  // The lapping "Leader behind" was last said for - see lvLappedPart.
  const warned = { n: 0 };
  // Whether their car has been off the board since lap times were turned on.
  let absent = false;
  // The screen wake lock: held, being asked for, and whether the phone gave one.
  let lock = null, asking = false, awake = null;
  let reading = false;

  function save(key, yes) {
    try { localStorage.setItem(key, yes ? '1' : '0'); } catch (e) { /* this visit only */ }
  }

  function speak(text) {
    if (!canSpeak) return;
    try {
      window.speechSynthesis.cancel();
      const u = new SpeechSynthesisUtterance(text);
      u.rate = 1.1;
      window.speechSynthesis.speak(u);
    } catch (e) { /* a phone that will not talk says nothing */ }
  }

  function hush() {
    // "Lap times off" (3 Nov 2026, Asher), then the silence goes.
    lapVoice.say([{ text: 'Lap times off', clips: ['off'] }], speak);
    lapVoice.release(2500);
  }

  // A call in the lap voice's clips, or the phone's voice - see LAPVOICE_JS.
  function call(parts, lapAt) {
    lapVoice.say(parts, speak, lapAt);
  }

  function wake() {
    lapVoice.unlock();
    lapVoice.whenReady(drawLive);
  }

  // Their cars as the laptop sent them, tags checked to the laptop's shape.
  function cars() {
    const listed = live && Array.isArray(live.cars) ? live.cars : [];
    return listed.filter((c) => c && typeof c === 'object' && typeof c.tag === 'string' && /^[0-9a-f]{16}$/.test(c.tag));
  }

  function ready() {
    return canSpeak && cars().length > 0;
  }

  function stayAwake() {
    if (!on || !unlocked || lock !== null || asking || document.hidden) return;
    const wl = navigator.wakeLock;
    if (!wl || typeof wl.request !== 'function') { awake = false; return; }
    asking = true;
    try {
      wl.request('screen').then((got) => {
        asking = false;
        if (!on) { try { got.release(); } catch (e) { /* gone already */ } return; }
        lock = got; awake = true;
        if (got && typeof got.addEventListener === 'function') got.addEventListener('release', () => { lock = null; });
      }, () => { asking = false; awake = false; });
    } catch (e) { asking = false; awake = false; }
  }

  function letSleep() {
    try { if (lock !== null) lock.release(); } catch (e) { /* gone already */ }
    lock = null; awake = null;
  }

  function gapWords(gap) {
    const t = String(gap || '').trim();
    const laps = /^\\+?(\\d+)\\s*L(aps?)?$/i.exec(t);
    if (laps) return laps[1] + (laps[1] === '1' ? ' lap' : ' laps') + ' behind';
    const secs = /^\\+(\\d+([.,]\\d+)?)s?$/.exec(t);
    return secs ? secs[1].replace(',', '.') + ' seconds behind' : '';
  }

  // The gap to the car ahead, as the board wrote it: the laptop's own figure on the row, else the
  // club's Interval column, else Gap to P1 for the car in second.
  function gapAhead(state, row, pos) {
    if (typeof row.ahead === 'string' && row.ahead !== '') return row.ahead;
    const columns = Array.isArray(state.columns) ? state.columns.map((c) => String(c)) : [];
    let at = columns.findIndex((c) => /^interval$/i.test(c));
    if (at < 0 && pos === 2) at = columns.findIndex((c) => /^gap/i.test(c));
    const cell = at >= 0 && Array.isArray(row.cells) ? row.cells[at] : null;
    return cell && typeof cell === 'object' ? String(cell.text || '') : '';
  }

  // "0.2 under target", "0.35 off target", "on target" - or nothing with no target.
  function targetWords(last, target) {
    if (!(typeof target === 'number' && target > 0)) return '';
    const off = last - target;
    if (Math.abs(off) < 5) return 'on target';
    const n = Number((Math.abs(off) / 1000).toFixed(2));
    return (n >= 1 ? n.toFixed(2) : String(n)) + (off < 0 ? ' under target' : ' off target');
  }

  function take(state, at) {
    if (!on || !unlocked) { heardTag = ''; absent = false; return; }

    const mineCars = cars();
    const rows = Array.isArray(state && state.standings) ? state.standings : [];
    const mine = rows.filter((r) => r && typeof r === 'object' && typeof r.tag === 'string'
      && mineCars.some((c) => c.tag === r.tag));

    // Not on track - or, somehow, two of their cars at once: says nothing.
    if (mine.length === 0) absent = true;
    if (mine.length !== 1) return;

    const row = mine[0];
    const car = mineCars.find((c) => c.tag === row.tag);
    const laps = (Array.isArray(row.laps) ? row.laps : []).filter((v) => typeof v === 'number' && v > 0);
    const count = laps.length;
    const first = count > 0 ? laps[0] : 0;
    const started = typeof row.lap === 'number' && row.lap >= 1;
    let lapOne = false;

    if (heardTag !== row.tag || count < heardLaps || (heardLaps > 0 && first !== firstLap)) {
      // WHY (3 Nov 2026, Asher: "I didn't hear lap one"): a new race was
      // always counted from quietly, so a race whose first read already had
      // a lap - the board between races still showing the last one, or the
      // car not on it till it crossed the line - never said that lap. Only
      // the board as it was when lap times were turned on is quiet now; a
      // new race, another of their cars, or the car arriving says its newest
      // lap. A lap race control took away is still quiet.
      const newRace = absent || (heardTag !== '' && (heardTag !== row.tag || first !== firstLap));
      heardTag = row.tag; heardLaps = count; firstLap = first; absent = false; heardStart = started;
      placeAt = newRace ? 0 : rows.indexOf(row) + 1;
      warned.n = 0;
      if (!newRace) return;
      if (count === 0) { if (!started) return; lapOne = true; }
    } else if (count === heardLaps) {
      if (count > 0 || !started || heardStart) return;
      heardStart = true; lapOne = true;
    } else {
      heardLaps = count; firstLap = first; heardStart = true;
    }

    // Lap 1 (3 Nov 2026, Asher: "add Lap 1"): the start lap has no time -
    // it runs from the green - so it is the lap number, place and gap.
    // "lap" is the car's crossings, sent by HeatCaller from 3 Nov 2026;
    // an older one sends none, and lap 1 is not said. Only the parts
    // ticked in What to say.
    if (lapOne) {
      const pos = rows.indexOf(row) + 1;
      const one = [];
      if (say.lap) one.push({ text: 'Lap 1', clips: lvLap(1) });
      const place = lvPlacePart(say, pos, placeAt);
      if (place) one.push(place);
      placeAt = pos;
      const raw = say.gap && pos > 1 ? gapAhead(state, row, pos) : '';
      const gap = gapWords(raw);
      if (gap) one.push({ text: gap, clips: lvGap(raw) });
      lvMoreGaps(say, state, rows, row, pos, gapAhead).forEach((m) => one.push(m));
      const left = lvLeftPart(say, state);
      if (left) one.push(left);
      lapVoice.warm(['lap2', 'best']);
      if (one.length > 0) call(one, lapAtOf(row, at));
      return;
    }

    const last = laps[count - 1];
    const best = typeof row.best === 'number' && row.best > 0 ? row.best : Math.min.apply(null, laps);
    const pos = rows.indexOf(row) + 1;

    // In the order they are said; only the parts ticked in What to say.
    const parts = [];
    const lapped = lvLappedPart(say, row, warned);
    if (lapped) parts.push(lapped);
    if (say.lap) parts.push({ text: 'Lap ' + (count + 1), clips: lvLap(count + 1) });
    if (say.time) parts.push({ text: lvTimeText(last), clips: lvTime(last) });
    if (say.best && count > 1 && last <= best) parts.push({ text: 'best lap', clips: ['best'] });
    const vsBest = lvBestPart(say, last, best, count);
    if (vsBest) parts.push(vsBest);
    const target = say.target ? targetWords(last, car && car.target) : '';
    if (target) parts.push({ text: target, clips: lvTarget(last, car.target) });
    const place = lvPlacePart(say, pos, placeAt);
    if (place) parts.push(place);
    placeAt = pos;
    const raw = say.gap && pos > 1 ? gapAhead(state, row, pos) : '';
    const gap = gapWords(raw);
    if (gap) parts.push({ text: gap, clips: lvGap(raw) });
    lvMoreGaps(say, state, rows, row, pos, gapAhead).forEach((m) => parts.push(m));
    const left = lvLeftPart(say, state);
    if (left) parts.push(left);
    lapVoice.warm(lvAhead(count + 1, last).concat(lvPlace(pos) || []));

    if (parts.length > 0) call(parts, lapAtOf(row, at));
  }

  async function read() {
    if (reading) return;
    reading = true;
    try {
      const a = await grab('/snapshot/state', 5000);
      if (a && a.body && a.body.body) take(a.body.body, Date.parse(a.body.publishedAt) || 0);
    } catch (e) {
      // A read that failed is tried again in a second; nothing is lost,
      // because the next one still has every lap.
    } finally {
      reading = false;
    }
  }

  function tick() {
    if (!on || !unlocked || document.hidden) return;
    if (!ready()) { if (lock !== null) letSleep(); return; }
    stayAwake();
    read();
  }

  function toggle() {
    if (on && !unlocked) {
      unlocked = true; heardTag = ''; absent = false;
      hcHushListen(); wake(); call([{ text: 'Lap times on', clips: ['on'] }]); stayAwake(); read(); drawLive();
      return;
    }
    unlocked = true;
    on = !on;
    save(ON_KEY, on);
    heardTag = ''; absent = false;
    // Lap times on stops Listen, kept playing behind another tab.
    if (on) { hcHushListen(); wake(); call([{ text: 'Lap times on', clips: ['on'] }]); stayAwake(); read(); } else { hush(); letSleep(); }
    drawLive();
  }

  // Its part of the Right now card, or null when there is nothing to read out.
  function part() {
    if (!ready()) return null;

    const p = el('div', 'lc-part nt-ears');
    const b = tapButton(!on ? 'Read out my laps' : unlocked ? 'Reading out your laps - tap to stop' : 'Tap to resume your lap times',
      'go quiet' + (on && unlocked ? ' on' : ''), toggle);
    b.id = 'nt-laptalk';
    b.setAttribute('aria-pressed', on ? 'true' : 'false');
    p.appendChild(b);

    p.appendChild(lvSayBoxes(say, ['lap', 'time', 'best', 'vsbest', 'target', 'pos', 'moves', 'gap', 'behind', 'leader', 'left', 'lapped'], 'nt-say-', SAY_KEY));

    p.appendChild(el('div', 'when', !on
      ? 'Your phone reads out each of your laps as you race: lap, time, best lap, your target when one is set, place and gap. Keep this page open with the screen on.'
      : !unlocked
        ? 'Tap anywhere to start the voice again.'
        : 'Reading out your laps, a second or two after each one.'
          + (awake === true ? ' Your screen stays on while this is on.' : awake === false ? AUTOLOCK : '')));
    return p;
  }

  if (canSpeak) {
    setInterval(tick, 1000);

    // Any tap lets a page that was on before a reload speak again.
    document.addEventListener('click', (e) => {
      if (on && !unlocked && !(e && e.target && e.target.id === 'nt-laptalk')) {
        unlocked = true; heardTag = ''; absent = false;
        speak(' '); wake(); stayAwake();
        setTimeout(drawLive, 0);
      }
    }, true);

    // A phone lets go of the wake lock when the page is hidden.
    document.addEventListener('visibilitychange', () => {
      if (!document.hidden) { lock = null; stayAwake(); }
    });
  }

  return {
    part: part,
    talking: () => on && unlocked,
  };
})();

// The transponder check: '' (not running), 'waiting', 'seen' or 'missed'.
const check = { state: '', pressed: 0, baseline: '', until: 0, words: '' };

function el(tag, cls, text) {
  const e = document.createElement(tag);
  if (cls) e.className = cls;
  if (text !== undefined && text !== null && text !== '') e.textContent = String(text);
  return e;
}

function sv(tag, attrs) {
  const e = document.createElementNS(SVG_NS, tag);
  for (const k of Object.keys(attrs || {})) e.setAttribute(k, String(attrs[k]));
  return e;
}

function tapButton(text, cls, onTap) {
  const b = el('button', cls, text);
  b.type = 'button';
  b.addEventListener('click', onTap);
  return b;
}

function num(v) {
  return typeof v === 'number' && Number.isFinite(v) ? v : 0;
}

function nth(v) {
  const n = Math.round(num(v));
  const tail = n % 100;
  return n + (tail >= 11 && tail <= 13 ? 'th' : (['th', 'st', 'nd', 'rd'][n % 10] || 'th'));
}

function plural(n, one, many) {
  return n + ' ' + (n === 1 ? one : many);
}

// Where they stand in qualifying, found by the row tags of their own cars
// (live.cars) - the same tags Live's board gives them, never a name match.
// Read from the relay once a minute while the night page is open.
let qualDoc = null;
let qualAt = 0;

async function readQual() {
  if (Date.now() - qualAt < 60000) return;
  qualAt = Date.now();
  const answer = await grab('/snapshot/qualifying').catch(() => null);
  if (answer === null) return;
  qualDoc = !answer.missing && answer.body && answer.body.body ? answer.body.body : null;
  drawLive();
}

function qualMine() {
  const tags = live && Array.isArray(live.cars) ? live.cars.map((c) => c && c.tag).filter((x) => typeof x === 'string' && x !== '') : [];
  const classes = qualDoc && Array.isArray(qualDoc.classes) ? qualDoc.classes : [];
  for (const c of classes) {
    const rows = Array.isArray(c.rows) ? c.rows : [];
    const r = rows.find((x) => x && typeof x.tag === 'string' && tags.includes(x.tag));
    if (r) return { cls: c, rows: rows, r: r };
  }
  return null;
}

function qualPart() {
  // Only for a driver with a car to find: nothing to look up otherwise.
  if (!(live && Array.isArray(live.cars) && live.cars.some((c) => c && typeof c.tag === 'string' && c.tag !== ''))) return null;
  readQual();
  const m = qualMine();
  if (!m) return null;
  const part = el('div', 'lc-part lc-qual');
  part.appendChild(el('b', '', 'Qualifying'));
  part.appendChild(el('div', '', nth(Number(m.r.pos)) + ' of ' + m.rows.length + ' in ' + String(m.cls.name || '') + (m.r.main ? ' - ' + m.r.main + ' main' : '')));
  part.appendChild(el('div', 'when', 'Best ' + qualScore(m.cls, m.r)));
  const prov = qualProvisional(m.cls);
  if (prov) part.appendChild(el('div', 'when', prov));
  const up = qualToMoveUp(m.cls, m.rows, m.r);
  if (up) part.appendChild(el('div', 'when', up));
  return part;
}

// THE CHARGE TIMER that was here (4 Nov 2026) went on 6 Nov 2026, asked for by
// Asher: "remove the check in button and the pack charge from the right now
// tile on the me tab". It lived only on that card, so it went whole; Me's
// sign-out still clears a timer an older page kept (ME_LEFTOVERS).

function hm(ms) {
  return new Date(ms).toLocaleTimeString([], { hour12: HC_H12, hour: HC_HOUR, minute: '2-digit' });
}

// A time off the laptop, drawn as the phone's own clock reads it - or a
// short "19:42" kept as it came, or nothing.
function timeOf(raw) {
  if (typeof raw !== 'string' || raw === '') return '';
  if (/^[0-9]{1,2}:[0-9]{2}$/.test(raw)) return raw;
  const at = Date.parse(raw);
  return Number.isFinite(at) && /T/.test(raw) ? hm(at) : '';
}

function relayNow() {
  return Date.now() + skew;
}

function learnClock(r) {
  try {
    const at = Date.parse(r.headers.get('date') || '');
    if (Number.isFinite(at)) skew = at - Date.now();
  } catch (e) { /* no header, or no headers at all: the phone's own clock */ }
}

// Every relay call this page makes beyond the first read: a POST, with
// whatever it carries in the body.
//
// WHY (23 Nov 2026, bug hunt 24): waitMs gives up after that long, as
// grab's does (26 Oct 2026). The live card's poll waits for its answer
// before it sets the next one, so a poll that never came back - a phone
// moving between venue Wi-Fi and mobile data - left the Right now card,
// the You're up buzz and Your result is in frozen until a reload. Only the
// reads pass it; a send that changes something is left to take its time.
async function post(path, payload, waitMs) {
  const stop = waitMs && typeof AbortController === 'function' ? new AbortController() : null;
  const timer = stop ? setTimeout(() => stop.abort(), waitMs) : 0;
  try {
    return await postNow(path, payload, stop);
  } finally {
    if (stop) clearTimeout(timer);
  }
}

async function postNow(path, payload, stop) {
  const asked = {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify(payload),
    cache: 'no-store',
  };
  if (stop) asked.signal = stop.signal;
  const r = await fetch(API + path, asked);
  let body = {};
  try { body = await r.json(); } catch (e) { /* an empty answer is still an answer */ }
  learnClock(r);
  // A route this old page knows and the relay no longer has (item 21).
  if (r.status === 404 && typeof hcRouteGone === 'function') hcRouteGone(r);
  return { status: r.status, body: body || {} };
}

// "about 7 min (19:42)" from the laptop's estimate, or nothing when it has
// none. Measured on the relay's clock - see skew.
function etaWords(eta, now) {
  const at = Date.parse(String(eta || ''));
  if (!Number.isFinite(at)) return '';
  const mins = Math.round((at - now) / 60000);
  if (mins <= 0) return 'due now (' + hm(at) + ')';
  if (mins > 90) return 'at about ' + hm(at);
  return 'about ' + mins + ' min (' + hm(at) + ')';
}

// The laptop's own words for a call-up, with the same rule as a fallback
// for an entry that came without them (PhoneFollow.Words).
function callWords(n) {
  if (typeof n.words === 'string' && n.words.trim() !== '') return n.words;
  if (n.staged === true) return 'Staged - go to the driver stand';
  if (n.now === true) return 'On track now';
  if (num(n.away) === 0) return "You're up next";
  return plural(num(n.away), 'race', 'races') + ' before yours';
}

// What a call-up says, as one string: a change in it is what alerts
// listen for. race|away|staged, as the Wi-Fi follow page keys its buzz.
function callKey(n) {
  return n && typeof n === 'object' ? String(n.race || '') + '|' + num(n.away) + '|' + (n.staged === true) : 'none';
}

// Whether a new call-up is worth beeping for: their race has just become
// the next one, or has just been staged. Never on the first look - before
// is '' until alerts have seen one - so turning alerts on does not go off
// for a race that was already next.
function worthABuzz(before, n) {
  if (before === '' || !n || typeof n !== 'object' || callKey(n) === before) return false;
  return n.staged === true || (n.now !== true && num(n.away) === 0);
}

// Two beeps and a buzz - the Wi-Fi follow page's own.
function buzz() {
  try { if (navigator.vibrate) navigator.vibrate([250, 120, 250, 120, 400]); } catch (e) {}
  try {
    if (!audio) return;
    if (audio.state !== 'running') audio.resume();
    [0, 0.25].forEach((at) => {
      const o = audio.createOscillator();
      const g = audio.createGain();
      o.frequency.value = 880;
      o.connect(g);
      g.connect(audio.destination);
      g.gain.setValueAtTime(0.2, audio.currentTime + at);
      g.gain.exponentialRampToValueAtTime(0.001, audio.currentTime + at + 0.2);
      o.start(audio.currentTime + at);
      o.stop(audio.currentTime + at + 0.22);
    });
  } catch (e) {}
}

function toggleAlerts() {
  alertsOn = !alertsOn;

  if (alertsOn) {
    // Made - or woken - inside the tap, which is the only time a phone
    // allows it; the test buzz says it works before it matters.
    try {
      audio = audio || new (window.AudioContext || window.webkitAudioContext)();
      if (audio.state !== 'running') audio.resume();
    } catch (e) { audio = null; }
    lastKey = callKey(live && live.next);
    lastDuty = dutyKey(live && live.marshal);
    // The phone's own alerts, page closed or not (6 Nov 2026) - asked
    // for here, inside the tap.
    pushOn();
    buzz();
    toast(pushState === 'install' || pushState === 'unsupported' ? 'Alerts on. Keep this page open on your screen.' : 'Alerts on.');
  } else {
    lastKey = '';
    void pushOff();
    toast('Alerts off.');
  }

  // Remembered on this phone, so a reload or another tab does not turn
  // them off without saying.
  try { localStorage.setItem(ALERTS_KEY, alertsOn ? '1' : '0'); } catch (e) { /* this visit only */ }

  drawLive();
}

// ---- the transponder check

function seenAtOf(entry) {
  return entry && entry.seen && typeof entry.seen.at === 'string' ? entry.seen.at : '';
}

// Whether a sighting is new since the button was pressed: one that differs
// from the sighting on screen when they pressed (the baseline). Anything
// else can only be a pass made since the last poll - a real sighting.
//
// WHY (23 Oct 2026, bug hunt 10): this also asked for seen.at >= pressed -
// 10 s, but pressed is the relay's clock (relayNow) and seen.at is the race
// laptop's, rounded up to ten seconds. Nothing relates the two, so a laptop
// whose clock was minutes slow had every real pass read as "before the
// press" and the check ended "Not seen in 3 minutes". The Wi-Fi follow page
// never mixes the clocks either. pressed is kept as a parameter, unused, so
// callers and tests that lift this function keep the same shape.
function sighted(seen, pressed, baseline) {
  if (!seen || typeof seen !== 'object' || typeof seen.at !== 'string') return false;
  const at = Date.parse(seen.at);
  return Number.isFinite(at) && seen.at !== baseline;
}

function signalWords(signal) {
  if (signal === 'good') return 'signal good';
  if (signal === 'weak') return 'signal weak - mount it higher and clear of carbon and wires';
  return 'signal not reported by this timing system';
}

function seenWords(seen) {
  const at = seen && typeof seen.at === 'string' ? Date.parse(seen.at) : NaN;
  return Number.isFinite(at)
    ? 'Last seen at ' + hm(at) + ', ' + signalWords(seen.signal) + '.'
    : 'Not seen by the timing line tonight yet.';
}

function startCheck() {
  check.state = 'waiting';
  check.pressed = relayNow();
  check.baseline = seenAtOf(live);
  check.until = Date.now() + 180000;
  check.words = 'Drive past the timing line now. This page is watching for it.';
  drawLive();
  schedule();
}

// After every poll: has the car been seen, or has the wait run out?
function watchCheck() {
  if (check.state !== 'waiting') return;

  const seen = live && live.seen;

  if (sighted(seen, check.pressed, check.baseline)) {
    check.state = 'seen';
    check.words = 'Seen at ' + hm(Date.parse(seen.at)) + ', ' + signalWords(seen.signal) + '.';
    if (navigator.vibrate) navigator.vibrate(60);
  } else if (Date.now() > check.until) {
    check.state = 'missed';
    check.words = 'Not seen in 3 minutes. Check it is switched on, charged and mounted where the timing line can see it, '
      + 'then try again - or ask at the timing desk.';
  }
}

// ---- check-in

function checkedIn() {
  if (ci.pending && ci.pending.until > Date.now()) return ci.pending.wanted;
  if (live) return live.checkedIn === true;
  return ci.on;
}

async function loadCheckIn() {
  let a = null;
  try { a = await post('/checkin/one', { id: CODE }); } catch (e) { return; }

  // 409 is check-in closed and 404 is not on tonight's list: either way
  // there is no button to offer. Busy answers leave things as they are.
  if (a.status === 409 || a.status === 404) {
    ci.shown = false;
  } else if (a.status === 200 && a.body.driver) {
    ci.shown = true;
    ci.on = a.body.driver.checkedIn === true;
    ci.event = typeof a.body.event === 'string' ? a.body.event : '';
    if (a.body.firstNight === true) firstNight = true;
  }

  drawLive();
}

async function tapCheckIn() {
  if (ci.busy) return;

  const wanted = !checkedIn();
  ci.busy = true;
  ci.pending = { wanted: wanted, until: Date.now() + 60000 };
  drawLive();

  // The pass their personal PIN earned on this page, when it has one (26
  // Oct 2026 - see TAP_PIN_JS): a driver with a PIN is checked in or out
  // only with it. Left out when there is none, as a tap always was.
  const held = pass();
  // The badge code alone is not enough for a driver with a PIN: ask for
  // it. The pass a right PIN is answered with is their own racer pass - the
  // one "Your details" signs in with too - kept for this tab only.
  let a = await tapWithPin((payload) => post('/checkin/tap', payload), held ? { id: CODE, wanted: wanted, pass: held } : { id: CODE, wanted: wanted });

  if (a !== null && a.status === 200 && typeof a.body.pass === 'string' && a.body.pass !== '') setPass(a.body.pass);

  ci.busy = false;

  if (a !== null && a.status === 409) {
    ci.shown = false;
    ci.pending = null;
    drawLive();
    toast('Online check-in is closed just now - check in at the desk.');
    return;
  }

  if (a === null || a.status !== 200) {
    ci.pending = null;
    drawLive();
    toast(a && a.body.error ? a.body.error : 'Could not reach the club. Try again.');
    return;
  }

  ci.on = wanted;
  if (navigator.vibrate) navigator.vibrate(30);
  toast(wanted ? 'You are checked in.' : 'You are checked out.');
  drawLive();
}

// ---- the live card

function marshalWhen(away) {
  const n = Math.round(num(away));
  return n <= 0 ? 'That race is next - head to your post.' : plural(n, 'race', 'races') + ' before it.';
}

// ---- marshals from their phones (12 Nov 2026, setup plan step 8)
//
// I'M AT MY POST: on the duty while it is the next race to start (m.next),
// once - the laptop files it by itself and Race Control has them in; when
// every marshal of the race has said so, the start stops waiting for them.
// ASK SOMEONE TO COVER: the laptop sends who can (m.choices: a key and a
// short name each, never a badge code), and the asked driver's own card
// says "Max P. asks you to cover Turn 3 in Q2 Heat 3" with Accept and
// Decline. A yes becomes the swap - by itself, or after the desk's OK.
// Only while the club takes asks and this phone has the driver.
const coverPick = { round: '', k: '', open: false, sel: null, since: 0 };

// WHY (23 Nov 2026, bug hunt 24): the live card is not built again while the
// driver has the "Who to ask" list open. Every poll used to throw the list
// away and make a new one, so the phone's driver list shut by itself under
// their finger. Held for half a minute at most, so a list left focused
// (iOS keeps it so until a tap elsewhere) never stops the card updating.
const COVER_HOLD_MS = 30000;
function coverHeld() {
  const sel = coverPick.sel;
  return sel !== null && typeof document !== 'undefined' && document.activeElement === sel &&
    coverPick.since > 0 && Date.now() - coverPick.since < COVER_HOLD_MS;
}

function marshalActs(m) {
  if (!(typeof asksOpen !== 'undefined' && asksOpen && me)) return null;
  const round = typeof m.round === 'string' && /^[0-9a-f]{32}$/.test(m.round) ? m.round : '';
  if (round === '') return null;
  const box = el('div', 'lc-marshal');
  const post = typeof m.post === 'string' && m.post !== '' ? m.post : 'your post';
  if (m.in === true) {
    box.appendChild(el('div', 'lc-check ok', "You're at " + post + ' - Race Control knows'));
  } else if (m.next === true) {
    box.appendChild(tapButton("I'm at my post (" + post + ')', 'go', async () => {
      const got = await sendAsk('post', { round: round });
      toast(got.ok ? 'Sent - Race Control will have you in a few seconds' : got.words);
    }));
  }
  const choices = Array.isArray(m.choices) ? m.choices.filter((c) => c && typeof c.k === 'string' && /^[0-9a-f]{12}$/.test(c.k) && typeof c.name === 'string') : [];
  if (choices.length > 0 && m.in !== true) {
    if (coverPick.round !== round) { coverPick.round = round; coverPick.k = ''; coverPick.open = false; }
    const part = el('details', 'lc-cover');
    part.open = coverPick.open;
    part.addEventListener('toggle', () => { coverPick.open = part.open; });
    part.appendChild(el('summary', '', 'Ask someone to cover...'));
    const pick = document.createElement('select');
    pick.setAttribute('aria-label', 'Who to ask');
    const none = document.createElement('option');
    none.value = '';
    none.textContent = 'Pick a driver not racing it';
    pick.appendChild(none);
    for (const c of choices) {
      const o = document.createElement('option');
      o.value = c.k;
      o.textContent = c.name;
      if (c.k === coverPick.k) o.selected = true;
      pick.appendChild(o);
    }
    pick.addEventListener('change', () => { coverPick.k = pick.value; });
    // While the driver is choosing (bug hunt 24) - see coverHeld.
    coverPick.sel = pick;
    pick.addEventListener('focus', () => { coverPick.since = Date.now(); });
    part.appendChild(pick);
    part.appendChild(tapButton('Ask them', 'go quiet', async () => {
      if (coverPick.k === '') { toast('Pick who to ask first'); return; }
      const who = choices.find((c) => c.k === coverPick.k);
      const got = await sendAsk('swap', { round: round, to: coverPick.k });
      toast(got.ok ? 'Asked ' + (who ? who.name : 'them') + ' - their phone will ask them' : got.words);
      if (got.ok) { coverPick.open = false; coverPick.k = ''; }
    }));
    box.appendChild(part);
  } else if (m.swapAtDesk === true && m.in !== true) {
    // A junior's swaps go through the desk, never driver to driver (15 Nov 2026).
    box.appendChild(el('p', 'when', 'Need a swap? Ask at the desk.'));
  }
  return box.children.length > 0 ? box : null;
}

function coverAskPart() {
  const a = live && live.coverAsk && typeof live.coverAsk === 'object' ? live.coverAsk : null;
  if (!a || typeof a.offer !== 'string' || !/^[0-9a-f]{24}$/.test(a.offer)) return null;
  if (!(typeof asksOpen !== 'undefined' && asksOpen && me)) return null;
  // Answered from this page already: the live entry catches up in a moment.
  if (sentAsks.some((s) => s.kind === 'cover' && s.offer === a.offer)) return null;
  const part = el('div', 'lc-part lc-coverask');
  part.setAttribute('role', 'status');
  const where = (typeof a.post === 'string' && a.post !== '' ? a.post : 'their post') + (typeof a.race === 'string' && a.race !== '' ? ' in ' + a.race : '');
  part.appendChild(el('b', '', String(a.from || 'A driver') + ' asks you to cover ' + where));
  const acts = el('div', 'acts');
  const answer = async (yes) => {
    const got = await sendAsk('cover', { offer: a.offer, answer: yes ? 'yes' : 'no' });
    if (got.ok) {
      const last = sentAsks.length > 0 ? sentAsks[sentAsks.length - 1] : null;
      if (last && last.kind === 'cover') last.offer = a.offer;
      toast(yes ? 'Said yes - HeatCaller will let you know' : 'Said no');
      drawLive();
    } else {
      toast(got.words);
    }
  };
  acts.appendChild(tapButton('Accept', 'go', () => answer(true)));
  acts.appendChild(tapButton('Decline', '', () => answer(false)));
  part.appendChild(acts);
  return part;
}

function askedCoverPart() {
  const a = live && live.askedCover && typeof live.askedCover === 'object' ? live.askedCover : null;
  if (!a) return null;
  const to = typeof a.to === 'string' && a.to !== '' ? a.to : 'them';
  const where = (typeof a.post === 'string' && a.post !== '' ? a.post : 'your post') + (typeof a.race === 'string' && a.race !== '' ? ' in ' + a.race : '');
  const words = a.state === 'accepted' ? to + ' is covering ' + where
    : a.state === 'desk' ? to + ' said yes to covering ' + where + ' - waiting for the desk'
    : a.state === 'declined' ? to + " can't cover " + where + ' - you are still on it'
    : 'Asked ' + to + ' to cover ' + where + ' - waiting for them';
  return el('div', 'lc-part lc-askedcover ' + (a.state === 'accepted' ? 'ok' : a.state === 'declined' ? 'no' : ''), words);
}

function entryMoneyPart() {
  const e = live && live.entry && typeof live.entry === 'object' ? live.entry : null;
  if (!e || typeof e.words !== 'string' || e.words === '') return null;
  return el('div', 'lc-part lc-entry ' + (e.paid === true ? 'ok' : 'owing'), e.words);
}

// ADD MY RACES (19 Nov 2026, driver phone plan item 10 step 4): their next
// race, the ones after it the laptop estimates (live.later), and their
// marshal duty, as one calendar file made here on the phone - never an
// address with their badge code in it, nothing sent anywhere. Each with a
// reminder 15 minutes before, at the laptop's estimate (on the relay's
// clock, as the card's own minutes are).
function myRaces() {
  const out = [];
  const add = (race, eta) => {
    const at = Date.parse(String(eta || ''));
    if (typeof race === 'string' && race.trim() !== '' && Number.isFinite(at) && at > relayNow() - 5 * 60000) out.push({ race: race.trim(), at: at });
  };
  const n = live && live.next && typeof live.next === 'object' ? live.next : null;
  if (n && n.now !== true) add(n.race, n.eta);
  (live && Array.isArray(live.later) ? live.later : []).forEach((l) => { if (l && typeof l === 'object') add(l.race, l.eta); });
  const m = live && live.marshal && typeof live.marshal === 'object' ? live.marshal : null;
  if (m && typeof m.race === 'string') add('Marshal ' + m.race + (typeof m.post === 'string' && m.post !== '' ? ' - ' + m.post : ''), m.eta);
  return out.slice(0, 12);
}
function myRacesIcs(list, clubName, nowMs) {
  const text = (s) => String(s).replace(/\\\\/g, '\\\\\\\\').replace(/;/g, '\\\\;').replace(/,/g, '\\\\,').replace(/\\r?\\n/g, ' ');
  const utc = (ms) => new Date(ms).toISOString().replace(/[-:]/g, '').replace(/\\.\\d{3}/, '');
  const fold = (line) => { let out = ''; while (line.length > 70) { out += line.slice(0, 70) + '\\r\\n '; line = line.slice(70); } return out + line; };
  const lines = ['BEGIN:VCALENDAR', 'VERSION:2.0', 'PRODID:-//HeatCaller//My races//EN', 'CALSCALE:GREGORIAN', 'METHOD:PUBLISH'];
  list.forEach((r, i) => {
    lines.push('BEGIN:VEVENT', 'UID:' + utc(r.at) + '-' + i + '-' + (typeof CLUB === 'string' ? CLUB : 'club') + '@heatcaller', 'DTSTAMP:' + utc(nowMs),
      'DTSTART:' + utc(r.at), 'DURATION:PT10M', 'SUMMARY:' + text(r.race + (clubName ? ' at ' + clubName : '')),
      'BEGIN:VALARM', 'ACTION:DISPLAY', 'DESCRIPTION:' + text(r.race), 'TRIGGER:-PT15M', 'END:VALARM', 'END:VEVENT');
  });
  lines.push('END:VCALENDAR');
  return lines.map(fold).join('\\r\\n') + '\\r\\n';
}
function addMyRaces() {
  const list = myRaces();
  if (list.length === 0) { toast('No race times yet - try again once the desk has the running order.'); return; }
  try {
    const blob = new Blob([myRacesIcs(list, typeof CLUB_NAME === 'string' ? CLUB_NAME : '', relayNow())], { type: 'text/calendar' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = 'my-races.ics';
    document.body.appendChild(a);
    a.click();
    a.remove();
    setTimeout(() => URL.revokeObjectURL(url), 60000);
    toast(list.length === 1 ? 'Your race is in the file - open it to add it' : 'Your ' + list.length + ' races are in the file - open it to add them');
  } catch (e) {
    toast("This browser can't make the file - try Safari or Chrome");
  }
}

function liveCard() {
  const n = live && live.next && typeof live.next === 'object' ? live.next : null;
  const card = el('section', 'lc' + (n && n.staged === true ? ' staged' : n && n.now !== true && num(n.away) === 0 ? ' next' : ''));

  // SETUP, NOT RIGHT NOW (6 Nov 2026, Asher: "remove top lines of right
  // now card on me tonight. change the title of right now to Setup"): the
  // race that is next, its grid slot, when it goes and the way to watch it
  // were the card's first lines, and the moment card above already says
  // all of them. What is left is getting ready: alerts, marshalling, the
  // transponder and the pack. Qualifying moved up to the moment card too.
  // Alerts since later on 6 Nov 2026 (Asher: "change setup on tonight tab
  // to Alerts"): the alerts switch is the first thing on it.
  card.appendChild(el('h3', '', 'Alerts'));

  if (live) {
    card.appendChild(tapButton(alertsOn ? 'Alerts on - tap to turn off' : 'Turn on alerts', 'go quiet' + (alertsOn ? ' on' : ''), toggleAlerts));
    card.appendChild(el('div', 'when', alertsWords()));
    // Inside Facebook's (or another app's) browser alerts can't work: say so (item 16).
    const stuck = typeof inAppHelp === 'function' ? inAppHelp() : null;
    if (stuck) card.appendChild(stuck);
    if (alertsOn && pushState === 'on') card.appendChild(alertKindsBox());

    const m = live.marshal;

    // On one line (29 Oct 2026, My Night's second round): the duty, the post
    // and how far off it is.
    if (m && typeof m === 'object' && typeof m.race === 'string' && m.race !== '') {
      const duty = el('div', 'lc-part lc-duty');
      duty.appendChild(el('b', '', 'Your marshal duty: '));
      duty.appendChild(el('span', '', m.race + (typeof m.post === 'string' && m.post !== '' ? ' - ' + m.post : '')));
      duty.appendChild(el('span', 'when', ' · ' + marshalWhen(m.away)));
      // At my post, and ask someone to cover (12 Nov 2026, setup plan step 8).
      const acts = marshalActs(m);
      if (acts) duty.appendChild(acts);
      card.appendChild(duty);
    }

    // Somebody asked them to cover a post, and the last ask they sent.
    const cover = coverAskPart();
    if (cover) card.appendChild(cover);
    const askedOut = askedCoverPart();
    if (askedOut) card.appendChild(askedOut);

    // Their own entry money tonight (setup plan step 8): never anyone else's.
    const money = entryMoneyPart();
    if (money) card.appendChild(money);

    // Add my races (19 Nov 2026, item 10 step 4).
    if (myRaces().length > 0) card.appendChild(tapButton('Add my races to my calendar', 'btn myraces-cal', addMyRaces));
  }

  // The race-day jobs in one row (28 Oct 2026, My Night laid out to be
  // found; lap times and the battery pack joined them on 29 Oct): the
  // transponder and the pack in the car - side by side on a wide screen,
  // one under the other on a phone. No Check in button here since 6 Nov
  // 2026 (Asher: "remove the check in button and the pack charge from the
  // right now tile on the me tab"): Me's moment card above still offers
  // Check in until they are in, and signing in with the PIN checks them in.
  const jobs = el('div', 'lc-row');

  if (live) {
    const tp = el('div', 'lc-part');
    // Where Me's "Transponder not heard" chip takes them (7 Nov 2026).
    tp.id = 'lc-tp';
    tp.appendChild(el('b', '', 'Your transponder'));
    tp.appendChild(el('div', 'when', seenWords(live.seen)));
    if (check.state !== '') tp.appendChild(el('div', 'lc-check ' + check.state, check.words));
    if (check.state !== 'waiting') tp.appendChild(tapButton('Check my transponder', 'go quiet', startCheck));
    jobs.appendChild(tp);


    // The pack is a race-night job, so on race night it sits here rather
    // than in Your details. The same element every time the card redraws,
    // so a pack half picked is still picked after the next poll.
    const pack = asksOpen && me ? packBox() : null;
    if (pack) {
      pack.className = 'su lc-part lc-pack';
      jobs.appendChild(pack);
    }

    // Where they stand in qualifying is on the moment card since 6 Nov 2026
    // (Asher: "move the qualifying and best information on the right now
    // card to the hero card above it") - see meQual in mespaces.ts.
  }

  if (jobs.children.length > 0) card.appendChild(jobs);

  const asked = asksPart();
  if (asked) card.appendChild(asked);

  return card;
}

function drawLive() {
  if (!lvBox) return;
  // The next poll draws it (bug hunt 24) - see coverHeld.
  if (coverHeld()) return;

  lvBox.textContent = '';

  // Only while they have a live entry: with Check in gone (6 Nov 2026) the
  // card has nothing to say before that.
  if (live) lvBox.appendChild(liveCard());

  // Lap times in my ear as a card of its own (4 Nov 2026, Asher: "lap
  // times in my ear should be it's own card"), out of the Right now card's
  // row of jobs, so it can be moved like the others. There while they have
  // a live entry and the laptop sends their cars' tags.
  const eaBox = document.getElementById('ea');
  let ears = null;
  if (eaBox) {
    eaBox.textContent = '';
    ears = live ? nightTalk.part() : null;
    if (ears) {
      const card = el('section', 'lc ears-card');
      card.appendChild(el('h3', '', 'Lap times in my ear'));
      card.appendChild(ears);
      eaBox.appendChild(card);
    }
  }

  // No first-night guide on Me since 6 Nov 2026 (Asher: "remove first
  // night card from me tab"): Home has it at the top for everybody, and
  // the check-in page for a driver the laptop says is new.

  // The jump bar has a Setup or Lap times button only while that card
  // is there.
  const now = (live ? 'n' : '') + (ears ? 'e' : '');
  if (now !== jumpNow) {
    jumpNow = now;
    drawJump();
  }
}

// Whether the jump bar was last drawn with the Right now card there.
let jumpNow = '';

// The minutes on the card, kept counting between polls.
function tickClock() {
  const e = document.getElementById('lc-eta');
  const n = live && live.next;
  if (e && n && n.now !== true) e.textContent = etaWords(n.eta, relayNow());
}

// ---- the night's own extras, under its facts

// Only the relay's own clip addresses are played: the
// club's path, a 32-hex id, and the download form of that same address.
function ownClip(c) {
  const at = /^\\/c\\/([a-z0-9-]+)\\/clip\\/[0-9a-f]{32}\\.mp3$/.exec(c && typeof c.url === 'string' ? c.url : '');
  return at !== null && at[1] === CLUB && c.download === c.url + '?download=1';
}

function clipBlock(c, words) {
  const box = el('div', 'clip');
  box.appendChild(el('div', 'sub', [words || c.label, timeOf(c.at)].filter(Boolean).join(' · ')));
  const player = document.createElement('audio');
  player.controls = true;
  player.preload = 'none';
  player.src = c.url;
  box.appendChild(player);
  const link = el('a', '', 'Download the call (mp3)');
  link.href = c.download;
  link.setAttribute('download', '');
  box.appendChild(link);
  return box;
}

// THE RACE CARD'S CHARTS AS LIVE'S (4 Nov 2026, Asher: "make the two
// charts on the me tab the same as the two charts on the live tab. add a
// themed tick box that removes the other drivers and just shows you").
// Position by lap and Lap times, drawn as the Live page draws its two
// cards under the board: a line per driver in its own colour, P1 at the
// top, labelled axes, the newest place or best lap filled in, and a key.
//
// A driver's night carries only their own laps, so the rest of the field
// comes from the race's public result (the results page's own document,
// by the race's sid), read once per race and kept for the visit. Until it
// answers - or for a race the club has not published - the charts carry
// their line alone, and there is no tick box, since there is nobody to
// hide. Their own line is found in the result by its laps, then by their
// place, is drawn last so it sits on top, and is called You.
//
// Built from elements, never markup: every name in a result is the club's
// typing, and goes in as text.
const ME_COLOURS = ['var(--ln0)', 'var(--ln1)', 'var(--ln2)', 'var(--ln3)', 'var(--ln4)', 'var(--ln5)',
  'var(--ln6)', 'var(--ln7)', 'var(--ln8)', 'var(--ln9)', 'var(--ln10)', 'var(--ln11)'];
const JUST_ME_KEY = 'hg-night-just-me';

// The tick, as this phone last left it: read the first time a chart is
// drawn, since view is declared further down this script.
function justMe() {
  if (view.justMe === undefined) {
    try { view.justMe = localStorage.getItem(JUST_ME_KEY) === '1'; } catch (e) { view.justMe = false; }
  }
  return view.justMe;
}

// Each race's field from its public result, by sid: an array of results,
// null while it is being read, false when the relay has none, or absent -
// not asked yet, or the read failed and the next redraw asks again.
const fieldOf = new Map();

function svText(attrs, words) {
  const t = sv('text', attrs);
  t.textContent = String(words);
  return t;
}

// As wide as the screen the card is on, so the labels stay their own size
// on a phone: the chart is drawn while its tab may still be hidden, when
// it has no width of its own to measure.
function meChartWidth(box) {
  const own = box && box.clientWidth ? box.clientWidth : 0;
  const screen = document.documentElement && document.documentElement.clientWidth ? document.documentElement.clientWidth - 72 : 600;
  return Math.max(300, Math.min(760, Math.round(own || screen)));
}

function sameLaps(a, b) {
  return a.length > 0 && a.length === b.length && a.every((v, i) => v === b[i]);
}

// [{name, colour, me, posAt, start, laps, first}], in the order they
// finished. first is the lap number of their first flying lap: 2 when the
// start lap was sent apart (startMs), so posAt and laps are drawn at the
// laps the card and the result count - see lapRows. A demo or practice
// field (races[].field, DriverNightExtras.FieldOf) has its start lap taken
// off the same way as their own laps, so a row of it sent without startMs
// (a laptop from before 9 Nov) is drawn from their own first lap.
//
// WHY (23 Nov 2026, bug hunt 24): a credited start's dash from the grid is
// the first entry of lapsMs, marked by startLaps. It was drawn as a lap on
// the Lap times chart - a few seconds, the "best lap" dot and the top of the
// scale. laps now leaves it out, and lapsFirst is the lap its first entry
// is (one on from first per dash entry); posAt, in step with lapsMs, keeps
// its own first.
function meLines(r, field) {
  const skip = (x) => lxStartLaps(x.startLaps);
  const own = { name: 'You', me: true, posAt: r.posAt, start: num(r.start), laps: lxLaps(lxFlying(r.lapsMs, r.startLaps)), first: lxHasStart(r.startMs) ? 2 : 1 };
  own.lapsFirst = own.first + skip(r);
  const night = Array.isArray(field) && field === r.field;
  const list = Array.isArray(field) ? field.filter((x) => x && typeof x === 'object') : [];
  let at = list.findIndex((x) => sameLaps(lxLaps(lxFlying(x.lapsMs, x.startLaps)), own.laps));
  if (at < 0 && num(r.pos) > 0) at = list.findIndex((x) => num(x.pos) === num(r.pos));
  if (list.length < 2 || at < 0) return [Object.assign(own, { colour: ME_COLOURS[0] })];
  return list.map((x, i) => i === at
    ? Object.assign(own, {
      colour: ME_COLOURS[i % ME_COLOURS.length],
      // Their own night's places, else the result's.
      posAt: Array.isArray(own.posAt) && own.posAt.length > 0 ? own.posAt : x.posAt,
      start: own.start > 0 ? own.start : num(x.qual),
    })
    : (() => {
      const first = lxHasStart(x.startMs) ? 2 : night && x.startMs == null ? own.first : 1;
      return {
        name: String(x.name || 'Unnamed driver'), me: false, colour: ME_COLOURS[i % ME_COLOURS.length],
        posAt: x.posAt, start: num(x.qual), laps: lxLaps(lxFlying(x.lapsMs, x.startLaps)),
        first, lapsFirst: first + skip(x),
      };
    })());
}

// The frame both charts share: level lines with their labels are the
// caller's; this draws both axes, the lap numbers and the two titles.
function meFrame(W, H, lo, hi, side, aria, cls) {
  const L = 66, R = 18, T = 16, B = 52;
  const base = H - B + 12;
  const svg = sv('svg', { viewBox: '0 0 ' + W + ' ' + H, class: 'posg ' + cls, role: 'img', 'aria-label': aria });
  const x = (l) => L + (l - lo) * (W - L - R) / Math.max(1, hi - lo);
  // The level lines go in here, under everything else.
  const grid = sv('g', {});
  svg.appendChild(grid);
  svg.appendChild(sv('line', { class: 'axl', x1: L, x2: L, y1: T - 6, y2: base }));
  svg.appendChild(sv('line', { class: 'axl', x1: L, x2: W - R, y1: base, y2: base }));
  const span = hi - lo;
  const step = [1, 2, 5, 10, 20, 50].find((s) => s * (W - L - R) / Math.max(1, span) >= 30) || 100;
  for (let l = lo; l <= hi; l++) {
    if (l !== lo && l !== hi && l % step !== 0) continue;
    if (l === hi && l !== lo && l % step !== 0 && (hi - Math.floor(hi / step) * step) * (W - L - R) / Math.max(1, span) < 24) continue;
    svg.appendChild(svText({ class: 'ax', x: x(l).toFixed(1), y: base + 18, 'text-anchor': 'middle' }, l === 0 ? 'Start' : l));
  }
  svg.appendChild(svText({ class: 'axt', x: ((L + W - R) / 2).toFixed(1), y: H - 4, 'text-anchor': 'middle' }, 'Lap'));
  svg.appendChild(svText({ class: 'axt', 'text-anchor': 'middle', transform: 'translate(14 ' + ((T + base) / 2).toFixed(1) + ') rotate(-90)' }, side));
  return { svg, grid, x, L, R, T, B, base };
}

// One driver's line: its points, the last (or the best) filled in.
function meLine(svg, line, pts, filled) {
  const g = sv('g', { style: '--c:' + line.colour, class: line.me ? 'me' : '' });
  g.appendChild(sv('polyline', { points: pts.map((p) => p[0].toFixed(1) + ',' + p[1].toFixed(1)).join(' ') }));
  pts.forEach((p, j) => {
    const big = filled(j);
    const attrs = { cx: p[0].toFixed(1), cy: p[1].toFixed(1), r: big ? 5 : 3 };
    if (big) attrs.class = 'now';
    else if (p[2]) attrs.class = 'slow';
    g.appendChild(sv('circle', attrs));
  });
  svg.appendChild(g);
}

function meKey(lines, tail) {
  const ul = el('ul', 'posk');
  for (const line of lines) {
    const li = el('li', line.me ? 'me' : '');
    const sw = el('span', 'sw');
    sw.setAttribute('style', '--c:' + line.colour);
    li.appendChild(sw);
    li.appendChild(el('span', '', line.name));
    const more = tail(line);
    if (more) li.appendChild(el('b', 'kv', more));
    ul.appendChild(li);
  }
  return ul;
}

function meFigure(title, svg, key, note) {
  const fig = el('figure', 'livepos lpfig');
  fig.appendChild(el('h3', '', title));
  fig.appendChild(svg);
  fig.appendChild(key);
  if (note) fig.appendChild(el('p', 'note', note));
  return fig;
}

// Position by lap: lap 0 is the grid slot when it is known. Null without
// a place for every lap from anybody shown.
function mePositions(lines, of, W) {
  const use = lines.filter((l) => Array.isArray(l.posAt) && l.posAt.length > 0 && l.posAt.every((p) => typeof p === 'number' && p > 0));
  if (use.length === 0) return null;
  const marks = use.map((l) => (l.start > 0 ? [[0, l.start]] : []).concat(l.posAt.map((p, k) => [k + (l.first || 1), p])));
  const laps = [].concat.apply([], marks.map((m) => m.map((p) => p[0])));
  const lo = Math.min.apply(null, laps);
  const hi = Math.max.apply(null, laps);
  let field = Math.max(num(of), use.length);
  marks.forEach((m) => m.forEach((p) => { field = Math.max(field, p[1]); }));
  const H = 16 + 52 + Math.max(2, field - 1) * 30;
  const f = meFrame(W, H, lo, hi, 'Position', 'Position after every lap', 'mepos');
  const y = (p) => f.T + (p - 1) * (f.base - 12 - f.T) / Math.max(1, field - 1);
  for (let p = 1; p <= field; p++) {
    f.grid.appendChild(sv('line', { class: 'grid', x1: f.L, x2: W - f.R, y1: y(p).toFixed(1), y2: y(p).toFixed(1) }));
    f.svg.appendChild(svText({ class: 'ax', x: f.L - 10, y: (y(p) + 4).toFixed(1), 'text-anchor': 'end' }, 'P' + p));
  }
  // Everybody else from last to first, then them on top.
  const order = use.map((l, i) => i).filter((i) => !use[i].me).reverse().concat(use.map((l, i) => i).filter((i) => use[i].me));
  for (const i of order) {
    const pts = marks[i].map((p) => [f.x(p[0]), y(p[1])]);
    meLine(f.svg, use[i], pts, (j) => j === pts.length - 1);
  }
  const key = meKey(use, (l) => 'P' + l.posAt[l.posAt.length - 1]);
  return meFigure('Position by lap', f.svg, key, '');
}

// Lap times: quicker is higher; a lap far slower than the rest sits on
// the bottom line rather than flattening every other lap. Null with no
// laps.
function meTimes(lines, W) {
  const use = lines.filter((l) => l.laps.length > 0);
  if (use.length === 0) return null;
  const all = [].concat.apply([], use.map((l) => l.laps)).sort((a, b) => a - b);
  const quick = all[0];
  const cap = Math.max(all[Math.floor(all.length / 2)] * 1.6, quick * 1.2);
  const slow = Math.min(all[all.length - 1], cap);
  const step = [0.1, 0.2, 0.25, 0.5, 1, 2, 5, 10].find((s) => (slow - quick) / 1000 / s <= 5) || 10;
  const lo = Math.floor(quick / 1000 / step) * step;
  let hi = Math.ceil(slow / 1000 / step) * step;
  if (hi - lo < step / 2) hi = lo + step;
  const places = step >= 1 ? 0 : step === 0.25 ? 2 : 1;
  // lapsFirst: the lap a line's first lap time is (meLines, bug hunt 24).
  const lf = (l) => l.lapsFirst || l.first || 1;
  const most = Math.max.apply(null, use.map((l) => l.laps.length - 1 + lf(l)));
  const lowest = Math.min.apply(null, use.map(lf));
  const me = use.find((l) => l.me);
  const mine = me ? Math.min.apply(null, me.laps) : 0;
  const aria = 'Lap times for every lap' + (me ? ', your best ' + lap(mine) + ' on lap ' + (me.laps.indexOf(mine) + lf(me)) : '');
  const f = meFrame(W, 260, lowest, Math.max(lowest + 1, most), 'Lap time (s)', aria, 'metimes');
  const yOf = (s) => f.T + (s - lo) / (hi - lo) * (f.base - 12 - f.T);
  const y = (ms) => ms > cap ? f.base - 4 : yOf(ms / 1000);
  const count = Math.round((hi - lo) / step);
  for (let i = 0; i <= count; i++) {
    const s = lo + i * step;
    f.grid.appendChild(sv('line', { class: 'grid', x1: f.L, x2: W - f.R, y1: yOf(s).toFixed(1), y2: yOf(s).toFixed(1) }));
    f.svg.appendChild(svText({ class: 'ax', x: f.L - 10, y: (yOf(s) + 4).toFixed(1), 'text-anchor': 'end' }, s.toFixed(places)));
  }
  const order = use.map((l, i) => i).filter((i) => !use[i].me).reverse().concat(use.map((l, i) => i).filter((i) => use[i].me));
  for (const i of order) {
    const l = use[i];
    const best = Math.min.apply(null, l.laps);
    const at = l.laps.indexOf(best);
    const pts = l.laps.map((ms, k) => [f.x(k + lf(l)), y(ms), ms > cap]);
    meLine(f.svg, l, pts, (j) => j === at);
  }
  const key = meKey(use, (l) => lap(Math.min.apply(null, l.laps)));
  const note = 'Higher is quicker; the filled dot is the best lap.'
    + (all[all.length - 1] > cap ? ' Laps over ' + (cap / 1000).toFixed(1) + 's sit on the bottom line.' : '');
  return meFigure('Lap times', f.svg, key, note);
}

// The Lap chart tab: the tick box when there is a field to hide, then the
// two charts, redrawn when the tick changes or the result arrives.
function raceSid(r) {
  return typeof r.sid === 'string' && /^[A-Za-z0-9._-]{1,128}$/.test(r.sid) ? r.sid : '';
}

// The race's field from its public result, asked for once a visit and
// shared by the charts and the race story: what is known now (an array,
// null while it is read, false when the relay has none, undefined before
// it is asked), with done called once it arrives.
const fieldWaiting = new Map();

function fieldFor(sid, done) {
  if (!sid) return false;
  if (fieldOf.has(sid)) {
    if (fieldOf.get(sid) === null && done) fieldWaiting.get(sid).push(done);
    return fieldOf.get(sid);
  }
  fieldOf.set(sid, null);
  fieldWaiting.set(sid, done ? [done] : []);
  const settle = () => {
    const waiting = fieldWaiting.get(sid) || [];
    fieldWaiting.delete(sid);
    for (const fn of waiting) { try { fn(); } catch (e) { /* one card's redraw never stops another's */ } }
  };
  grab('/collection/results?ids=' + encodeURIComponent(sid)).then((answer) => {
    if (answer === null || answer === undefined) { fieldOf.delete(sid); fieldWaiting.delete(sid); return; }
    // Bug hunt 11 (2026-11-05): busy or broken (a 429, a 5xx) is a failed
    // read, not 'the relay has none' - left absent so the next redraw asks.
    if (answer.missing && answer.status !== 404) { fieldOf.delete(sid); fieldWaiting.delete(sid); return; }
    const items = !answer.missing && answer.body && Array.isArray(answer.body.items) ? answer.body.items : [];
    const item = items.find((x) => x && String(x.id) === sid);
    const list = item && item.body && Array.isArray(item.body.results) ? item.body.results : null;
    fieldOf.set(sid, list === null ? false : list);
    if (list !== null) settle(); else fieldWaiting.delete(sid);
  }, () => { fieldOf.delete(sid); fieldWaiting.delete(sid); });
  return null;
}

// The field for a race card (8 Nov 2026): a demo or practice run carries
// its own in the night (races[].field, DriverNightExtras.FieldOf) - a demo
// never has a public result to read it from - and a race reads its result.
function raceField(r, done) {
  if (Array.isArray(r.field) && r.field.length > 0) return r.field;
  return fieldFor(raceSid(r), done);
}

// The Lap chart tab: Just me and Compare with when there is a field, then
// the two charts, redrawn when either changes or the result arrives.
//
// COMPARE WITH ANYONE (4 Nov 2026, from the relay roadmap Asher asked to
// have built): one other driver from the race beside their own line, the
// rest taken away - the head-to-head a driver wants after being beaten by
// someone. Just me, when ticked, wins over it. The pick is kept by name
// for the visit, so the next race with the same rival opens on them too.
function meCharts(r) {
  const box = el('div', 'charts mecharts');
  let out = el('div');
  box.appendChild(out);

  // The two controls, made afresh on every draw.
  const controls = (others, vs) => {
    const bar = el('div', 'mesay');
    const tick = el('div', 'lvsay jm');
    const label = el('label');
    const input = document.createElement('input');
    input.type = 'checkbox';
    input.checked = justMe();
    input.addEventListener('change', () => {
      view.justMe = input.checked;
      try { localStorage.setItem(JUST_ME_KEY, view.justMe ? '1' : '0'); } catch (e) { /* this visit only */ }
      paint();
    });
    label.appendChild(input);
    label.appendChild(el('span', '', 'Just me'));
    tick.appendChild(label);
    bar.appendChild(tick);
    const pickBox = el('label', 'mevs');
    pickBox.appendChild(el('span', '', 'Compare with'));
    const pick = document.createElement('select');
    const all = document.createElement('option');
    all.value = '';
    all.textContent = 'Everyone';
    pick.appendChild(all);
    for (const l of others) {
      const o = document.createElement('option');
      o.value = l.name;
      o.textContent = l.name;
      if (l.name === vs) o.selected = true;
      pick.appendChild(o);
    }
    // The rival worked out for this race (6 Nov 2026): one kept from a race
    // they were not in left the box blank over the whole field.
    pick.value = vs;
    pick.disabled = justMe();
    pick.addEventListener('change', () => { view.vs = pick.value; paint(); });
    pickBox.appendChild(pick);
    bar.appendChild(pickBox);
    return bar;
  };

  const paint = () => {
    // A fresh holder each time, the old one and its charts gone.
    out.remove();
    out = el('div');
    box.appendChild(out);
    const lines = meLines(r, raceField(r, paint));
    const others = lines.filter((l) => !l.me);
    if (typeof view.vs !== 'string') view.vs = '';
    const vs = others.some((l) => l.name === view.vs) ? view.vs : '';
    // The choices only when there is somebody to hide, above the charts.
    if (others.length > 0) out.appendChild(controls(others, vs));
    const shown = others.length === 0 ? lines
      : justMe() ? lines.filter((l) => l.me)
      : vs !== '' ? lines.filter((l) => l.me || l.name === vs) : lines;
    const W = meChartWidth(box);
    const places = mePositions(shown, r.of, W);
    if (places) out.appendChild(places);
    const times = meTimes(shown, W);
    if (times) out.appendChild(times);
  };

  paint();
  return box;
}

// THE RACE STORY (4 Nov 2026, from the relay roadmap): how the race went,
// in the few numbers a driver can do something about - the mistakes and
// what they cost, the start, the passes, how the pace held up - worked out
// from their own laps and places, and, once the race's public result is
// read, how their laps stood against the field's. Nothing here is a guess:
// a figure that cannot be worked out is left out.
//
// A MISTAKE is a lap over 110% of their own typical (median) lap: a crash,
// a flip, a marshal wait. What it cost is how far each one ran over that
// typical lap.
function raceStory(r, field) {
  const laps = lxLaps(r.lapsMs);
  const lines = [];
  const notes = [];
  if (laps.length === 0) return { lines, notes };

  const sorted = laps.slice().sort((a, b) => a - b);
  const typical = sorted.length % 2 === 1
    ? sorted[(sorted.length - 1) / 2]
    : (sorted.at(sorted.length / 2 - 1) + sorted.at(sorted.length / 2)) / 2;
  // Numbered as the Lap times tab numbers them: from 2 after a start lap.
  const first = lxHasStart(r.startMs) ? 2 : 1;
  const slips = laps.map((ms, i) => ({ ms, n: i + first })).filter((x) => x.ms > typical * 1.1);
  const lost = slips.reduce((a, x) => a + (x.ms - typical), 0);
  const secs = (ms) => (ms / 1000).toFixed(ms >= 10000 ? 1 : 2) + 's';

  lines.push(['Mistakes', slips.length === 0 ? 'None' : String(slips.length)]);
  if (slips.length > 0) {
    lines.push(['Time lost to them', secs(lost)]);
    notes.push((slips.length === 1 ? 'The slow lap was lap ' : 'The slow laps were laps ')
      + slips.map((x) => x.n).join(', ') + ', against a typical lap of ' + lap(Math.round(typical)) + '.');
  }

  let run = 0, longest = 0;
  for (const ms of laps) { run = ms > typical * 1.1 ? 0 : run + 1; longest = Math.max(longest, run); }
  if (laps.length >= 3) lines.push(['Longest clean run', plural(longest, 'lap', 'laps')]);

  if (laps.length >= 6) {
    const first = lxMean(laps.slice(0, 3));
    const last = lxMean(laps.slice(-3));
    const d = last - first;
    lines.push(['Pace at the end', Math.abs(d) < 50 ? 'Held' : (d > 0 ? secs(d) + ' slower' : secs(-d) + ' quicker')]);
  }

  const places = Array.isArray(r.posAt) && r.posAt.length > 0 && r.posAt.every((p) => typeof p === 'number' && p > 0) ? r.posAt : null;
  if (places) {
    const grid = num(r.start);
    if (grid > 0) {
      const d = grid - places[0];
      lines.push(['Start', d > 0 ? 'Gained ' + plural(d, 'place', 'places') : d < 0 ? 'Lost ' + plural(-d, 'place', 'places') : 'Held ' + nth(grid)]);
    }
    let made = 0, gone = 0;
    for (let i = 1; i < places.length; i++) {
      const d = places.at(i - 1) - places.at(i);
      if (d > 0) made += d; else gone -= d;
    }
    lines.push(['Places gained / lost', made + ' / ' + gone]);
    const led = places.filter((p) => p === 1).length;
    if (led > 0) lines.push(['Laps led', String(led)]);
    lines.push(['Best place', nth(Math.min.apply(null, places))]);
  }

  // Their best sectors, added up - from their own row of the race's result.
  const own = Array.isArray(field) ? field.find((x) => x && typeof x === 'object' && sameLaps(lxLaps(x.lapsMs), laps)) : null;
  const theory = own ? lxTheoretical(own.sectorsMs) : null;
  if (theory !== null) {
    lines.push(['Theoretical best', lap(theory)]);
    lines.push(['Left on the table', secs(Math.max(0, sorted[0] - theory))]);
    notes.push('Theoretical best adds up your best time in each sector: the lap you had in you.');
  }

  // Against the field, lap by lap: where their time ranked among everyone
  // who ran that lap.
  const rest = Array.isArray(field) ? field.filter((x) => x && typeof x === 'object' && !sameLaps(lxLaps(x.lapsMs), laps)) : [];
  if (rest.length > 0) {
    let quickest = 0, ranks = 0, counted = 0;
    laps.forEach((ms, i) => {
      const theirs = rest.map((x) => lxLaps(x.lapsMs)).filter((l) => l.length > i).map((l) => l.at(i));
      if (theirs.length === 0) return;
      const rank = 1 + theirs.filter((t) => t < ms).length;
      if (rank === 1) quickest++;
      ranks += rank;
      counted++;
    });
    if (counted > 0) {
      lines.push(['Quickest car', 'On ' + quickest + ' of ' + plural(counted, 'lap', 'laps')]);
      lines.push(['Average lap rank', (ranks / counted).toFixed(1) + ' of ' + (rest.length + 1)]);
    }
    const mine = typical;
    const theirTypical = rest.map((x) => lxLaps(x.lapsMs)).filter((l) => l.length > 0)
      .map((l) => l.slice().sort((a, b) => a - b).at(Math.floor((l.length - 1) / 2)));
    if (theirTypical.length > 0) {
      const fieldTypical = theirTypical.slice().sort((a, b) => a - b).at(Math.floor((theirTypical.length - 1) / 2));
      const d = fieldTypical - mine;
      lines.push(['Against the field', Math.abs(d) < 20 ? 'Level' : secs(Math.abs(d)) + ' a lap ' + (d > 0 ? 'quicker' : 'slower')]);
      notes.push('Against the field compares your typical lap with the typical lap of the middle driver.');
    }
  }

  return { lines, notes };
}

// The Race story tab: the figures as the stats tab sets them out, and the
// notes under them. Drawn again once the field arrives.
function storyPanel(r) {
  const box = el('div', 'nlx story');
  let out = el('div');
  box.appendChild(out);
  const paint = () => {
    out.remove();
    out = el('div');
    box.appendChild(out);
    const s = raceStory(r, raceField(r, paint));
    const dl = el('dl', 'lxs');
    for (const line of s.lines) {
      const one = el('div');
      one.appendChild(el('dt', '', line[0]));
      one.appendChild(el('dd', '', line[1]));
      dl.appendChild(one);
    }
    out.appendChild(dl);
    for (const n of s.notes) out.appendChild(el('p', 'note', n));
  };
  paint();
  return box;
}

// The cars a driver raced tonight, when one of them was a second
// transponder raced as a car of its own (22 Oct 2026): [{id, label, name?,
// lines?, coach?, improve?, progress?}]. The first car's lines, report card,
// improvement and progress are the night's own top-level ones, so a page
// from before cars still showed them. Empty for a night of one car, which
// draws exactly as it always did.
function carsOf(n) {
  return n && Array.isArray(n.cars)
    ? n.cars.filter((c) => c && typeof c === 'object' && typeof c.id === 'string' && c.id !== '')
    : [];
}

// "Main car · B6.4", or the label alone when the results did not say which car.
function carHeading(c) {
  const label = c && typeof c.label === 'string' && c.label.trim() !== '' ? c.label.trim() : 'Car';
  const name = c && typeof c.name === 'string' ? c.name.trim() : '';
  return name !== '' ? label + ' · ' + name : label;
}

// Which car ran a race: its own tag, or the first car for an untagged one.
function carOf(r, cars) {
  const id = r && typeof r.car === 'string' && r.car !== '' ? r.car : '';
  return id === '' ? cars[0] : cars.find((c) => c.id === id);
}

function raceFacts(r) {
  const parts = [];
  if (r.out === 'DQ') parts.push('Disqualified');
  else if (r.out === 'DNF') parts.push('Did not finish');
  else if (num(r.pos) > 0) parts.push(nth(r.pos) + (num(r.of) > 0 ? ' of ' + num(r.of) : ''));
  if (num(r.start) > 0) parts.push('started ' + nth(r.start));
  if (num(r.laps) > 0) parts.push(plural(num(r.laps), 'lap', 'laps'));
  if (num(r.bestMs) > 0) parts.push('best ' + lap(r.bestMs));
  return parts.join(' · ');
}

// "2026-10-22" as the day it names, not midnight UTC (see dayDate on the
// results page): "22 Oct". Noon, so the club's time zone can't move it.
function shortDay(iso) {
  const p = /^([0-9]{4})-([0-9]{2})-([0-9]{2})$/.exec(String(iso || ''));
  if (!p) return '';
  // WHY (23 Nov 2026, bug hunt 24): noon UTC drawn in UTC. The phone's noon
  // drawn in the club's zone was the day before (or after) for a phone 12
  // hours or more from the club.
  const d = new Date(Date.UTC(Number(p[1]), Number(p[2]) - 1, Number(p[3]), 12));
  return d.toLocaleDateString([], { day: 'numeric', month: 'short', timeZone: 'UTC' });
}

// Their best lap on one layout, night by night - six bars at most, tonight
// last, and a quicker night stands taller.
function progressPart(p) {
  if (!p || typeof p !== 'object') return null;

  const nights = (Array.isArray(p.nights) ? p.nights : [])
    .filter((n) => n && typeof n.bestMs === 'number' && n.bestMs > 0)
    .slice(-6);
  const since = typeof p.since === 'string' ? p.since.trim() : '';

  if (nights.length === 0 && since === '') return null;

  const part = el('div', 'pg');
  part.appendChild(el('h3', '', 'Your progress' + (typeof p.layout === 'string' && p.layout !== '' ? ' on ' + p.layout : '')));

  if (nights.length > 0) {
    const all = nights.map((n) => n.bestMs);
    const lo = Math.min.apply(null, all);
    const hi = Math.max.apply(null, all);
    const W = 300;
    const H = 130;
    const slot = W / 6;
    const room = H - 40;
    const svg = sv('svg', { viewBox: '0 0 ' + W + ' ' + H, class: 'pgchart', role: 'img',
      'aria-label': 'Best lap on each of your last ' + nights.length + (nights.length === 1 ? ' night' : ' nights') });
    const left = (6 - nights.length) * slot;

    nights.forEach((n, i) => {
      const share = hi === lo ? 0.8 : 0.35 + 0.65 * (hi - n.bestMs) / (hi - lo);
      const h = Math.round(room * share);
      const cx = left + slot * i + slot / 2;
      const last = i === nights.length - 1;
      svg.appendChild(sv('rect', { x: (cx - slot * 0.32).toFixed(1), y: 18 + room - h, width: (slot * 0.64).toFixed(1), height: h, rx: 3,
        class: last ? 'tonight' : '' }));
      const value = sv('text', { x: cx.toFixed(1), y: 14 + room - h, class: last ? 't' : '' });
      value.textContent = lap(n.bestMs);
      svg.appendChild(value);
      const when = sv('text', { x: cx.toFixed(1), y: H - 6 });
      when.textContent = last ? 'Tonight' : shortDay(n.night);
      svg.appendChild(when);
    });

    part.appendChild(svg);
  }

  if (since !== '') part.appendChild(el('p', 'pg-since', since));
  return part;
}

// A badge within reach: the laptop's own words, or built from its counts.
function reachWords(r) {
  if (typeof r === 'string') return r.trim();
  if (!r || typeof r !== 'object') return '';
  if (typeof r.words === 'string' && r.words.trim() !== '') return r.words.trim();
  const left = typeof r.left === 'number' ? r.left : num(r.need) - num(r.have);
  return typeof r.name === 'string' && r.name !== '' && typeof r.noun === 'string' && left > 0
    ? left + ' more ' + r.noun + ' for ' + r.name
    : '';
}

function listPart(title, said) {
  const part = el('div', 'rch');
  part.appendChild(el('h3', '', title));
  const list = el('ul', 'night');
  for (const s of said) list.appendChild(el('li', '', s));
  part.appendChild(list);
  return part;
}

// ---- the night laid out to be found (28 Oct 2026, asked for by Asher: "My
// night needs some more organizing. Plan a way to make it easier to find
// what you want"). Summary first - a few big numbers - then their races as a
// short list with ONE race open at a time, its lap stats, lap times and lap
// chart on tabs as LiveRC's driver window has them, then how they did:
// report card, driver score, progress. A jump bar across the top goes
// straight to each part. What is open is kept here, so the redraw that
// comes with new results leaves the page where they had it.
//
// view.race is the race open in the list: '' until they choose, which
// opens their latest race (the one they came to look at after a heat), and
// 'none' once they close it.
const view = { race: '', tab: 'stats', pick: 'best', asks: false, details: false, crew: false, ydTab: 'called', scroll: '', hideRuns: false };

// Demo races and practice runs (3 Nov 2026, asked for by Asher: "marked as
// demo, and do the same for practice. make a tick mark to remove both
// easily"). The laptop sends them with kind 'demo' or 'practice'; they are
// in the race list with a chip, never in the night at a glance or the
// Driver score, and one tick box hides them. The tick is remembered on
// this phone only.
const RUN_WORDS = { demo: 'Demo', practice: 'Practice' };
const HIDE_RUNS_KEY = 'hg-night-hide-runs';
try { view.hideRuns = localStorage.getItem(HIDE_RUNS_KEY) === '1'; } catch (e) { /* not kept: shown */ }

function runKind(r) {
  return r && typeof r.kind === 'string' && Object.prototype.hasOwnProperty.call(RUN_WORDS, r.kind) ? r.kind : '';
}

// The races the list shows: every one, or only real races when ticked.
function shownRaces(races) {
  return view.hideRuns ? races.filter((r) => runKind(r) === '') : races;
}

function hideRunsBox() {
  const label = el('label', 'hidek');
  const box = document.createElement('input');
  box.type = 'checkbox';
  box.checked = view.hideRuns;
  box.addEventListener('change', () => {
    view.hideRuns = box.checked;
    try { localStorage.setItem(HIDE_RUNS_KEY, box.checked ? '1' : '0'); } catch (e) { /* this time only */ }
    drawExtras();
  });
  label.appendChild(box);
  label.appendChild(el('span', '', 'Hide demo and practice'));
  return label;
}

// The parts the jump bar can go to, as drawExtras built them this time.
let jumps = [];

// The race list shows each race's best lap (view.pick). A row of Best lap,
// Avg. lap, Top 3 consec. and Consistency buttons above the list used to
// change it; it went on 4 Nov 2026 (Asher: "aren't needed as they are
// contained as info revealed with the Lap Stats button").

// The four lap stats a race shows first; the rest follow them in the same
// grid (behind a More stats fold until 6 Nov 2026).
const HEADLINE = ['Fast lap', 'Avg. lap', 'Top 3 consec.', 'Consistency'];

// Which race a row is: its race id and car, or for a race sent without an
// id, when it started and its name.
function raceKey(r) {
  const id = typeof r.sid === 'string' && r.sid !== '' ? r.sid : String(r.at || '') + '#' + String(r.label || '');
  return id + '|' + (typeof r.car === 'string' ? r.car : '');
}

// The race that opens by itself: their latest, by drawExtras.
let latest = '';

// "3rd of 8", "Did not finish" - where a race left them, in a few words.
function finishWords(r) {
  if (r.out === 'DQ') return 'Disqualified';
  if (r.out === 'DNF') return 'Did not finish';
  return num(r.pos) > 0 ? nth(r.pos) + (num(r.of) > 0 ? ' of ' + num(r.of) : '') : '';
}

function pickValue(r, stats, key) {
  if (key === 'best') return num(r.bestMs) > 0 ? r.bestMs : stats ? stats.fast : null;
  const v = stats ? stats[key] : null;
  return typeof v === 'number' && Number.isFinite(v) ? v : null;
}

function pickText(key, v) {
  return key === 'consistency' ? v.toFixed(1) + '%' : lap(Math.round(v));
}

// A heading that the jump bar can reach.
function partHead(into, id, title) {
  const part = el('div', 'nsec');
  if (id) {
    part.id = id;
    jumps.push(id);
  }
  part.appendChild(el('h3', '', title));
  into.appendChild(part);
  return part;
}

// Tonight in four numbers: their best finish and best lap (with the race
// each came in), how many races and how many laps.
function glancePart(races) {
  const ran = races.filter((r) => r.out !== 'DQ' && r.out !== 'DNF' && num(r.pos) > 0);
  const timed = races.filter((r) => num(r.bestMs) > 0);
  const tiles = [];

  if (ran.length > 0) {
    const top = ran.reduce((a, r) => (num(r.pos) < num(a.pos) ? r : a));
    tiles.push(['Best finish', finishWords(top), top.label]);
  }

  if (timed.length > 0) {
    const quick = timed.reduce((a, r) => (num(r.bestMs) < num(a.bestMs) ? r : a));
    tiles.push(['Best lap', lap(quick.bestMs), quick.label]);
  }

  if (races.length > 0) tiles.push([races.length === 1 ? 'Race' : 'Races', String(races.length), '']);

  const laps = races.reduce((a, r) => a + num(r.laps), 0);
  if (laps > 0) tiles.push(['Laps', String(laps), '']);

  // Their driver score in the glance (4 Nov 2026, asked for by Asher: "add
  // driver score to me tab"): the same average the Driver score card shows,
  // up top where it is seen without scrolling past the races.
  const rated = races.filter(ratedRace);
  if (rated.length > 0) {
    tiles.push(['Driver score', (rated.reduce((a, r) => a + r.rating, 0) / rated.length).toFixed(1), 'out of 150']);
  }

  if (tiles.length === 0) return null;

  const box = el('div', 'glance');
  for (const t of tiles) {
    const tile = el('div', 'gl');
    tile.appendChild(el('span', 'gl-k', t[0]));
    tile.appendChild(el('b', '', t[1]));
    if (typeof t[2] === 'string' && t[2] !== '') tile.appendChild(el('span', 'gl-s', t[2]));
    box.appendChild(tile);
  }
  return box;
}

// The bar across the top of the night that goes straight to each part.
// Buttons, not links: the page's address carries their code after the #,
// and a link to a part would put something else there.
function drawJump() {
  const at = document.getElementById('nj');
  if (!at) return;

  at.textContent = '';
  // In the order of the cards (jumps, from arrange), each only while its
  // card is there: Right now and Lap times come and go with the live entry.
  const names = { lv: 'Alerts', ea: 'Lap times', 'n-races': 'Races', 'n-how': 'Report card', 'n-score': 'Driver score', 'n-prog': 'Progress', 'n-calls': 'Race calls' };
  const list = jumps
    .filter((id) => hasCard(document.getElementById(id)))
    .map((id) => [id, names[id] || (carNames[id] || '')])
    .filter((x) => x[1] !== '');
  if (ydBox && ydBox.children && ydBox.children.length > 0) list.push(['yd', 'Your details']);

  if (list.length === 0) return;

  const bar = el('nav', 'jump');
  bar.setAttribute('aria-label', 'Parts of your night');
  for (const x of list) {
    bar.appendChild(tapButton(x[1], 'jb', () => {
      const to = document.getElementById(x[0]);
      if (to) to.scrollIntoView({ behavior: 'smooth', block: 'start' });
    }));
  }
  // Rearrange on the tab bar, where it is seen (4 Nov 2026, Asher: "don't
  // see how to reorder the cards"), as Done while they are at it.
  if (movable > 1) {
    const b = tapButton(arranging ? 'Done' : 'Rearrange', 'jb jb-mv' + (arranging ? ' on' : ''), toggleArranging);
    b.setAttribute('aria-pressed', arranging ? 'true' : 'false');
    bar.appendChild(b);
  }
  at.appendChild(bar);
}

// The car sections' names for the jump bar, by section id.
let carNames = {};

// One race as a row: its name and time, where it left them, its laps and
// the stat picked above the list - the night's best of it marked.
function raceRow(r, value, top, open, onTap) {
  const b = el('button', 'rbtn');
  b.type = 'button';
  b.setAttribute('aria-expanded', open ? 'true' : 'false');

  const name = el('span', 'rname');
  name.appendChild(el('b', '', typeof r.label === 'string' && r.label !== '' ? r.label : 'Race'));
  const t = timeOf(r.at);
  if (t) name.appendChild(el('span', 'when', t));
  b.appendChild(name);

  const fin = el('span', 'rfin', [finishWords(r), num(r.laps) > 0 ? plural(num(r.laps), 'lap', 'laps') : ''].filter(Boolean).join(' · '));
  if (runKind(r) !== '') name.appendChild(el('span', 'chip kind', RUN_WORDS[runKind(r)]));
  if (lines(r.pen).length > 0) fin.appendChild(el('span', 'chip', 'Penalty'));
  b.appendChild(fin);

  b.appendChild(el('span', 'rval' + (value !== null && value === top ? ' top' : ''), value === null ? '-' : pickText(view.pick, value)));
  b.addEventListener('click', onTap);
  return b;
}

// An open race: its facts, then Lap stats, Lap times and Lap chart on
// tabs (28 Oct 2026, as LiveRC's driver window), then its penalties, its
// call and "Something wrong?". The tabs switch without a redraw, so a call
// playing in the card keeps playing.
// RACE VIDEO ON THEIR NIGHT (14 Nov 2026, race video plan V2, V3, V7):
// the relay answers which of their races have video (and where), and which
// the stream missed, for their badge code alone. Asked once the night is
// drawn and every five minutes while the page is open, since the club's
// links usually come in after the racing.
let nightVideos = {};
let nightMissed = [];
let videoRaceShown = false;
async function loadVideos() {
  if (!CODE || document.hidden) return;
  try {
    const answer = await fetch('/api/v1/c/' + encodeURIComponent(CLUB) + '/video/night', {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ id: CODE }),
      cache: 'no-store',
    });
    if (!answer.ok) return;
    const body = await answer.json();
    const videos = body && typeof body.videos === 'object' && body.videos !== null ? body.videos : {};
    const missed = body && Array.isArray(body.missed) ? body.missed.filter((s) => typeof s === 'string') : [];
    const before = JSON.stringify([nightVideos, nightMissed]);
    nightVideos = videos;
    nightMissed = missed;
    // The "videos are up" alert opens the night at its race (?race=<sid>),
    // once - then the race list is theirs again.
    const asked = /[?&]race=([0-9a-f]{32})(&|$)/.exec(location.search || '');
    const races = night && Array.isArray(night.races) ? night.races : [];
    const want = asked && !videoRaceShown ? races.find((r) => raceSid(r) === asked[1]) : null;
    if (want) {
      videoRaceShown = true;
      view.race = raceKey(want);
      view.scroll = view.race;
      drawExtras();
      return;
    }
    if (JSON.stringify([nightVideos, nightMissed]) !== before) drawExtras();
  } catch (e) { /* no video this time; the race cards are unchanged */ }
}
function videoPart(r) {
  const sid = raceSid(r);
  const v = sid ? nightVideos[sid] : undefined;
  const name = typeof r.label === 'string' && r.label !== '' ? r.label : 'your race';
  if (!hcVideoOk(v)) {
    if (sid && nightMissed.includes(sid)) {
      hcCount('video_unavailable_shown');
      return el('p', 'hcvmiss', 'This race wasn\\u2019t on the stream.');
    }
    return null;
  }
  const box = el('div', 'rc-video');
  // Open-only (28 Nov 2026, stream setup plan S4.3): links to YouTube's own
  // site, the best lap's named for it, and asking the club about the video
  // stays, since there is no sheet to ask from.
  if (hcVideoOpenOnly(v)) {
    box.appendChild(hcVideoLink(v, 'Open in YouTube at this race', 'Open my race, ' + name + ', in YouTube'));
    if (Array.isArray(v.laps) && typeof v.best === 'number' && typeof v.laps[v.best] === 'number') {
      box.appendChild(hcVideoLink(v, 'Open in YouTube at my best lap', 'Open my best lap in ' + name + ' in YouTube', v.laps[v.best]));
    }
    box.appendChild(hcVideoOnYouTubeNote());
    box.appendChild(hcVideoReportPart((kind, f) => sendAsk(kind, Object.assign({ race: sid }, f || {}))));
    return box;
  }
  const open = (from) => hcVideoSheet(v, {
    title: name,
    finish: num(r.pos) > 0 && !r.out ? 'You finished P' + num(r.pos) : '',
    from: from,
    where: 'night',
    report: report,
  });
  box.appendChild(hcVideoButton('Watch my race', 'Watch my race, ' + name + ', video from YouTube', () => open(undefined)));
  // V5, V6: from the sheet, through the desk's request queue.
  const report = (kind, f) => sendAsk(kind, Object.assign({ race: sid }, f || {}));
  if (Array.isArray(v.laps) && typeof v.best === 'number' && typeof v.laps[v.best] === 'number') {
    box.appendChild(hcVideoButton('Jump to my best lap', 'Jump to my best lap in ' + name + ', video from YouTube', () => open(v.laps[v.best])));
  }
  return box;
}

function raceDetail(r, stats, own) {
  const c = el('div', 'rc');
  const facts = raceFacts(r);
  if (facts) c.appendChild(el('div', 'rc-facts', facts));
  const video = videoPart(r);
  if (video) c.appendChild(video);

  // Their own lines for the race (11 Nov 2026, build plan 7.4): "Held off
  // Sam for 4 laps", "Best Stock finish this year" - worked out on the
  // laptop (RaceLines.cs), only ever good news, and usually none. A night
  // from an older HeatCaller has none and shows nothing here.
  const said = lines(r.lines);
  if (said.length > 0) {
    const ul = el('ul', 'rc-lines');
    ul.setAttribute('aria-label', 'Your race');
    for (const line of said) ul.appendChild(el('li', '', line));
    c.appendChild(ul);
  }

  // r.startLaps: a credited start's dash, listed but left out of best and pace (bug hunt 24).
  const list = lapRows(r.lapsMs, r.posAt, r.startMs, r.lenS, r.bestMs, r.startLaps);
  const tabs = [];

  if (list.length > 0) {
    const all = lapStatLines(stats);

    if (all.length > 0) {
      const p = el('div', 'nlx');
      const grid = (rows) => {
        const dl = el('dl', 'lxs');
        for (const line of rows) {
          const one = el('div');
          one.appendChild(el('dt', '', line[0]));
          one.appendChild(el('dd', '', line[1]));
          dl.appendChild(one);
        }
        return dl;
      };
      // Every stat at once, the headline four first (6 Nov 2026, Asher: "the
      // four additional KPIs under more stats should show by default.
      // remove the more stats button").
      p.appendChild(grid(all.filter((x) => HEADLINE.includes(x[0])).concat(all.filter((x) => !HEADLINE.includes(x[0])))));
      tabs.push(['stats', 'Lap stats', p]);
    }

    const pace = list.some((x) => x.pace !== '');
    const pos = list.some((x) => x.pos > 0);
    const wrap = el('div', 'tw');
    const table = el('table', 'lxt');
    const head = el('thead');
    const top = el('tr');
    for (const name of ['#', 'Time'].concat(pace ? ['Pace'] : [], pos ? ['Pos'] : [])) top.appendChild(el('th', 'n', name));
    head.appendChild(top);
    table.appendChild(head);
    const body = el('tbody');
    for (const x of list) {
      const tr = el('tr', x.best ? 'best' : '');
      tr.appendChild(el('td', 'n', x.n));
      tr.appendChild(el('td', 'n', lap(x.ms)));
      if (pace) tr.appendChild(el('td', 'n', x.pace));
      if (pos) tr.appendChild(el('td', 'n', x.pos > 0 ? ordinalOf(x.pos) : ''));
      body.appendChild(tr);
    }
    table.appendChild(body);
    wrap.appendChild(table);
    tabs.push(['laps', 'Lap times (' + list.length + ')', wrap]);

    // Their place lap by lap when the laptop sent one for every lap (4 Nov
    // 2026), and the lap times under it - the position chart first since
    // 4 Nov 2026 (Asher: "postion chart before lap time chart").
    // Since 4 Nov 2026 the same two charts as Live's, with the rest of the
    // field from the race's public result - see meCharts.
    if (lxLaps(r.lapsMs).length > 0) tabs.push(['chart', 'Lap chart', meCharts(r)]);
    // How the race went, from the relay roadmap (4 Nov 2026) - see raceStory.
    if (lxLaps(r.lapsMs).length > 0) tabs.push(['story', 'Race story', storyPanel(r)]);
  }

  if (tabs.length > 0) {
    const shown = tabs.some((x) => x[0] === view.tab) ? view.tab : tabs[0][0];
    const bar = el('div', 'rtabs');
    bar.setAttribute('role', 'tablist');
    const buttons = [];

    for (const x of tabs) {
      const b = tapButton(x[1], 'rtab' + (x[0] === shown ? ' on' : ''), () => {
        view.tab = x[0];
        tabs.forEach((y, i) => {
          y[2].hidden = y[0] !== x[0];
          buttons[i].className = 'rtab' + (y[0] === x[0] ? ' on' : '');
          buttons[i].setAttribute('aria-selected', y[0] === x[0] ? 'true' : 'false');
        });
      });
      b.setAttribute('role', 'tab');
      b.setAttribute('aria-selected', x[0] === shown ? 'true' : 'false');
      buttons.push(b);
      bar.appendChild(b);
    }

    c.appendChild(bar);
    for (const x of tabs) {
      x[2].hidden = x[0] !== shown;
      x[2].setAttribute('role', 'tabpanel');
      c.appendChild(x[2]);
    }
  }

  // The reasons are theirs alone: only their own night carries them.
  const pen = lines(r.pen);

  if (pen.length > 0) {
    const ul = el('ul', 'rc-pen');
    ul.setAttribute('aria-label', 'Penalties');
    for (const p of pen) ul.appendChild(el('li', '', p));
    c.appendChild(ul);
  }

  for (const clip of own) c.appendChild(clipBlock(clip, 'The call of this race'));

  const ask = queryPart(r);
  if (ask) c.appendChild(ask);

  return c;
}

// Their races as a list. clipsOf(r) gives a race's own calls (and marks
// them as shown, open or not, so they are not listed again under Race
// calls).
function racesPart(into, id, title, all, clipsOf) {
  const part = partHead(into, id, title);
  const races = shownRaces(all);
  if (all.some((r) => runKind(r) !== '')) part.appendChild(hideRunsBox());
  if (races.length === 0) {
    part.appendChild(el('p', 'note', 'Only demo races and practice so far. Untick to see them.'));
    return;
  }
  const stats = races.map((r) => lapStats(r.lapsMs, r.bestMs, r.startLaps));

  const values = races.map((r, i) => pickValue(r, stats[i], view.pick));
  const good = values.filter((v) => v !== null);
  const top = good.length < 2 ? null
    : view.pick === 'consistency' ? Math.max.apply(null, good) : Math.min.apply(null, good);
  const keys = races.map(raceKey);
  const open = view.race === '' ? latest : view.race;

  const ul = el('ul', 'rlist');
  races.forEach((r, i) => {
    const own = clipsOf(r);
    const isOpen = keys[i] === open;
    const li = el('li', 'rrow' + (isOpen ? ' open' : ''));
    li.appendChild(raceRow(r, values[i], top, isOpen, () => {
      view.race = isOpen ? 'none' : keys[i];
      view.scroll = isOpen ? '' : keys[i];
      drawExtras();
    }));
    if (isOpen) {
      li.appendChild(raceDetail(r, stats[i], own));
      if (view.scroll === keys[i]) {
        view.scroll = '';
        setTimeout(() => li.scrollIntoView({ block: 'nearest' }), 0);
      }
    }
    ul.appendChild(li);
  });
  part.appendChild(ul);
}

// Their driver rating for each race, as their score for the night (28 Oct
// 2026, asked for by Asher: "Add in driver score, probably near the report
// card or progress"). The laptop works each race's rating out (its
// DriverRating, 0 to 150) and sends it with the race; the page only adds up.
function ratedRace(r) {
  return typeof r.rating === 'number' && r.rating >= 0 && r.rating <= 150;
}

function scorePart(into, id, races) {
  const rated = races.filter(ratedRace);
  if (rated.length === 0) return false;

  const part = partHead(into, id, 'Driver score');
  const avg = rated.reduce((a, r) => a + r.rating, 0) / rated.length;
  const big = el('div', 'sc-big');
  big.appendChild(el('b', '', avg.toFixed(1)));
  big.appendChild(el('span', '', ' out of 150'));
  part.appendChild(big);

  if (rated.length > 1) {
    const best = rated.reduce((a, r) => (r.rating > a.rating ? r : a));
    part.appendChild(el('div', 'when', 'Average of ' + rated.length + ' races. Best ' + best.rating.toFixed(1)
      + (typeof best.label === 'string' && best.label !== '' ? ', in ' + best.label : '') + '.'));

    const ul = el('ul', 'scbars');
    for (const r of rated) {
      const li = el('li');
      li.appendChild(el('span', 'sc-n', typeof r.label === 'string' && r.label !== '' ? r.label : 'Race'));
      const bar = el('span', 'sc-bar');
      const fill = el('span', 'sc-fill');
      fill.style.width = Math.round(r.rating / 150 * 100) + '%';
      bar.appendChild(fill);
      li.appendChild(bar);
      li.appendChild(el('span', 'sc-v', r.rating.toFixed(1)));
      ul.appendChild(li);
    }
    part.appendChild(ul);
  }

  part.appendChild(el('p', 'cap', 'Out of 150 for each race: where you finished, a win, laps led, your best lap against the quickest, the fastest lap, laps completed and places gained, less 5 for each warning.'));
  return true;
}

// The report card's lines, less its driver rating line when the Driver
// score shows the same figure just below it.
function cardLines(said, scored) {
  return scored ? said.filter((l) => !/^Driver rating /.test(l)) : said;
}

// Everything under the night's heading for one car's races: the glance,
// the races, how they did, the score and progress. A night of one car is
// drawn with this once; a night of two cars once per car, in its section.
// ids: where the jump bar can go ({} for a car's section, which the bar
// reaches as a whole); mine: whether the headings say "Your".
function nightPart(into, glanceInto, races, facts, coach, improve, progress, clipsOf, ids, mine) {
  // The glance and the score count real races only: a demo or a practice
  // run is never a best finish (3 Nov 2026).
  const glance = glancePart(races.filter((r) => runKind(r) === ''));
  if (glance) glanceInto.appendChild(glance);

  if (facts.length > 0) {
    const ul = el('ul', 'night');
    for (const l of facts) ul.appendChild(el('li', '', l));
    into.appendChild(ul);
  }

  // A night of one car always has its races, report card, driver score and
  // progress cards (4 Nov 2026, Asher: "I don't see driver score, report
  // card, or progress"): one with nothing in it yet says when it fills in,
  // rather than the card not being there to find or move.
  if (races.length > 0) {
    const n = shownRaces(races).length;
    racesPart(into, ids.races, (mine ? 'Your ' : '') + (n === 1 ? (mine ? 'race' : 'Race') : (mine ? 'races' : 'Races')), races, clipsOf);
  } else if (mine) {
    partHead(into, ids.races, 'Your races').appendChild(el('p', 'note', 'Your races show here after each one: where you finished, your laps and your lap charts.'));
  }

  const scored = races.some(ratedRace);
  const card = cardLines(coach, scored);
  const better = typeof improve === 'string' ? lines([improve]) : lines(improve);
  const betterTitle = mine ? 'Your improvement tonight' : 'Improvement tonight';

  if (card.length > 0 || better.length > 0) {
    const part = partHead(into, ids.how, card.length > 0 ? (mine ? 'Your report card' : 'Report card') : betterTitle);
    if (card.length > 0) {
      const ul = el('ul', 'night');
      for (const l of card) ul.appendChild(el('li', '', l));
      part.appendChild(ul);
      if (better.length > 0) part.appendChild(el('h4', '', betterTitle));
    }
    if (better.length > 0) {
      const ul = el('ul', 'night');
      for (const l of better) ul.appendChild(el('li', '', l));
      part.appendChild(ul);
    }
  } else if (mine) {
    partHead(into, ids.how, 'Your report card').appendChild(el('p', 'note', 'Your report card is written after your first race: your best lap, how consistent you were and what to work on.'));
  }

  if (!scorePart(into, ids.score, races) && mine) {
    partHead(into, ids.score, 'Driver score').appendChild(el('p', 'note', races.length > 0
      ? 'No driver score yet. A score comes with each race against other drivers, never a demo or practice run.'
      : 'Your driver score shows here after your first race: out of 150 for each race you run.'));
  }

  const prog = progressPart(progress);
  if (prog) {
    if (ids.prog) prog.id = ids.prog;
    into.appendChild(prog);
  } else if (mine) {
    const part = el('div', 'pg');
    if (ids.prog) part.id = ids.prog;
    part.appendChild(el('h3', '', 'Your progress'));
    part.appendChild(el('p', 'note', 'Your best lap on each night you race the same track, night by night, shows here.'));
    into.appendChild(part);
  }
}

// ---- the cards in the order they want (4 Nov 2026, asked for by Asher:
// "allow cards to be reordered on me tab", then "don't see how to reorder
// the cards"). Right now, Lap times in my ear and the night's cards - races,
// report card, driver score, progress, achievements, race calls, or a
// night of two cars' sections - each move up or down after Rearrange on the
// tab bar at the top, and the order is kept on this phone only. Their name,
// the guide and club updates stay above them.
//
// Up and Down buttons rather than dragging: a drag is easy to start by
// mistake while scrolling a phone in the pits, and a button says what it
// does to a screen reader.
const ORDER_KEY = 'hg-night-order';
const CARD_WORDS = { now: 'Alerts', ear: 'Lap times in my ear', races: 'Races', how: 'Report card', score: 'Driver score', prog: 'Progress', reach: 'Achievements in reach', calls: 'Race calls' };
let cardOrder = [];
try {
  const kept = JSON.parse(localStorage.getItem(ORDER_KEY) || '[]');
  if (Array.isArray(kept)) cardOrder = kept.filter((k) => typeof k === 'string').slice(0, 20);
} catch (e) { /* not kept: the usual order */ }
let arranging = false;

// What a card is, from how it was built; '' for one that stays put.
function cardKey(node) {
  const id = node.id || '';
  if (id === 'lv') return 'now';
  if (id === 'ea') return 'ear';
  if (id === 'n-races') return 'races';
  if (id === 'n-how') return 'how';
  if (id === 'n-score') return 'score';
  if (id === 'n-calls') return 'calls';
  const cls = String(node.className || '').split(' ');
  if (cls.indexOf('pg') >= 0) return 'prog';
  if (cls.indexOf('rch') >= 0) return 'reach';
  if (/^n-car-[0-9]+$/.test(id)) return 'car' + id.slice(6);
  return '';
}

function cardName(key) {
  return CARD_WORDS[key] || carNames['n-car-' + key.slice(3)] || 'This card';
}

// Right now and Lap times are empty boxes while there is nothing live.
function hasCard(node) {
  return !!node && !!node.children && node.children.length > 0;
}

function markMoving(node, on) {
  const kept = String(node.className || '').split(' ').filter((c) => c !== '' && c !== 'moving');
  if (on) kept.push('moving');
  node.className = kept.join(' ');
}

// The keys in the order to draw them: theirs first, and a card they have
// never placed (one that was not there when they arranged) where it would
// usually be, after the card it usually follows.
function orderedKeys(keys, saved) {
  const out = saved.filter((k) => keys.indexOf(k) >= 0);
  keys.forEach((k, i) => {
    if (out.indexOf(k) >= 0) return;
    const before = keys.slice(0, i).reverse().find((p) => out.indexOf(p) >= 0);
    out.splice(before ? out.indexOf(before) + 1 : 0, 0, k);
  });
  return out;
}

function keepOrder(keys) {
  cardOrder = keys.slice();
  try { localStorage.setItem(ORDER_KEY, JSON.stringify(cardOrder)); } catch (e) { /* this time only */ }
}

function toggleArranging() {
  arranging = !arranging;
  drawExtras();
}

// How many cards there are to move, for the tab bar's Rearrange button.
let movable = 0;

function arrange(at) {
  const cards = Array.from(at.children).filter((n) => cardKey(n) !== '');
  const keys = cards.map(cardKey);
  const order = orderedKeys(keys, cardOrder);
  const byKey = {};
  cards.forEach((n) => { byKey[cardKey(n)] = n; });
  const shown = order.filter((k) => hasCard(byKey[k]));
  movable = shown.length;
  if (movable < 2) arranging = false;

  // Re-appended in order, each with its Up and Down above it while they
  // are arranging - beside the card rather than in it, so Right now
  // redrawing itself every few seconds leaves them be. The cards that stay
  // put (a car's stray races) go after them.
  // I'm coming rides under Lap times in my ear wherever that goes (13 Nov 2026).
  const coming = document.getElementById('me-coming');
  const rest = Array.from(at.children).filter((n) => cardKey(n) === '' && n !== coming);
  for (const k of order) {
    const card = byKey[k];
    const j = shown.indexOf(k);
    markMoving(card, arranging && j >= 0);

    if (arranging && j >= 0) {
      const bar = el('div', 'mv');
      bar.appendChild(el('span', 'mv-n', cardName(k)));
      // Swapped with the next card they can see, so a move is never spent
      // on an empty Right now.
      const move = (to) => () => {
        const next = order.slice();
        const a = next.indexOf(k);
        const b = next.indexOf(shown[to]);
        next[a] = shown[to];
        next[b] = k;
        keepOrder(next);
        drawExtras();
        const moved = document.getElementById(card.id || '');
        if (moved && moved.scrollIntoView) moved.scrollIntoView({ block: 'center' });
      };
      const up = tapButton('Up', 'mvb', move(j - 1));
      up.setAttribute('aria-label', 'Move ' + cardName(k) + ' up');
      up.disabled = j === 0;
      const down = tapButton('Down', 'mvb', move(j + 1));
      down.setAttribute('aria-label', 'Move ' + cardName(k) + ' down');
      down.disabled = j === shown.length - 1;
      bar.appendChild(up);
      bar.appendChild(down);
      at.appendChild(bar);
    }
    at.appendChild(card);
    if (k === 'ear' && coming && coming.parentNode === at) at.appendChild(coming);
  }
  for (const n of rest) at.appendChild(n);

  // The tab bar goes in the same order as the page.
  jumps = order.map((k) => byKey[k].id).filter((id) => id !== '');

  // Under the cards as well as on the tab bar: on a phone the tab bar
  // scrolls sideways, and its last button is off the edge of the screen.
  if (movable > 1) {
    const foot = el('p', 'mvfoot');
    foot.appendChild(tapButton(arranging ? 'Done' : 'Rearrange cards', arranging ? 'go' : 'mvgo', toggleArranging));
    if (arranging && cardOrder.length > 0) {
      foot.appendChild(tapButton('Put back the usual order', 'mvgo', () => {
        keepOrder([]);
        drawExtras();
      }));
    }
    at.appendChild(foot);
  }
}

function drawExtras() {
  const at = document.getElementById('nx');
  if (!at) return;

  // Right now and Lap times in my ear are drawn by drawLive, not here:
  // lifted out before the rest is cleared, and put back as they were.
  // Lap times in my ear first since 7 Nov 2026 (Asher: "move laptimes in
  // my ear above alerts on the tonight tab").
  // I'm coming under Lap times in my ear since 13 Nov 2026 (Asher: "move
  // are you coming card below lap times in my ear").
  const held = [document.getElementById('ea'), document.getElementById('me-coming'), lvBox].filter(Boolean);
  for (const n of held) n.remove();
  at.textContent = '';
  for (const n of held) at.appendChild(n);
  jumps = [];
  carNames = {};

  const glanceAt = document.getElementById('ng');
  if (glanceAt) glanceAt.textContent = '';

  // Nothing filed yet is a night of no races: every card still drawn.
  const nt = night || {};
  const good = (Array.isArray(clips) ? clips : []).filter(ownClip);
  const shown = new Set();
  const races = Array.isArray(nt.races) ? nt.races.filter((r) => r && typeof r === 'object') : [];
  const clipsOf = (r) => {
    const own = good.filter((c) => typeof c.race === 'string' && c.race !== '' && c.race === r.sid);
    own.forEach((c) => shown.add(c));
    return own;
  };
  const cars = carsOf(nt);
  const listed = shownRaces(races);
  latest = listed.length > 0 ? raceKey(listed[listed.length - 1]) : '';

  if (cars.length === 0) {
    // One car: the glance in its place above the cards, the cards in "nx".
    nightPart(at, glanceAt || at, races, [], lines(nt.coach), nt.improve, nt.progress, clipsOf,
      { races: 'n-races', how: 'n-how', score: 'n-score', prog: 'n-prog' }, true);
  } else {
    // One section per car (22 Oct 2026, second transponder), each laid out
    // as a night of its own and nothing added up across cars - a best lap
    // or a place means something for one car. The jump bar goes to each car.
    cars.forEach((car, i) => {
      const sec = el('section', 'car');
      sec.id = 'n-car-' + i;
      carNames[sec.id] = carHeading(car);
      sec.appendChild(el('h3', 'car-h', carHeading(car)));

      const theirs = races.filter((r) => carOf(r, cars) === car);
      nightPart(sec, sec, theirs,
        lines(i === 0 ? nt.lines : car.lines),
        lines(i === 0 ? nt.coach : car.coach),
        i === 0 ? nt.improve : car.improve,
        i === 0 ? nt.progress : car.progress,
        clipsOf, {}, false);
      at.appendChild(sec);
    });

    // A race tagged with a car the list does not have cannot come off the
    // laptop; drawn rather than lost if it ever does.
    const stray = races.filter((r) => carOf(r, cars) === undefined);
    if (stray.length > 0) racesPart(at, '', 'Other races', stray, clipsOf);
  }

  const reach = (Array.isArray(nt.reach) ? nt.reach : []).map(reachWords).filter(Boolean).slice(0, 3);
  if (reach.length > 0) at.appendChild(listPart('Achievements in reach', reach));

  const rest = good.filter((c) => !shown.has(c));

  if (rest.length > 0) {
    const part = partHead(at, 'n-calls', 'Your race calls');
    for (const c of rest) part.appendChild(clipBlock(c, ''));
  }

  arrange(at);
  drawJump();
}

// What goes in the night box: the night, or - for a driver with a live
// entry and nothing filed yet, which is everybody before their first race
// - a line that says so. Only ever reached with a real code that has a
// live entry, so it gives nothing away that the live card does not.
function paintNight() {
  watchQueryWindows();
  if (night !== null) {
    draw();
    drawExtras();
    return;
  }

  box.textContent = '';
  box.appendChild(el('p', 'note', 'Nothing is filed for you yet tonight. Your races show here after each one.'));
  // The cards all the same (4 Nov 2026, Asher: "I don't see driver score,
  // report card, or progress"), each saying when it fills in.
  drawExtras();
}

function take(body) {
  night = body && typeof body.night === 'object' && body.night !== null ? body.night : null;
  // Bug hunt 11 (2026-11-05): any answer is the first answer - a night of
  // null (a driver before their first race) is none seen, so their first
  // result still says 'Your result is in' when refreshNight reads it.
  if (racesSeen < 0) racesSeen = night && Array.isArray(night.races) ? night.races.length : 0;
  clips = Array.isArray(body && body.clips) ? body.clips : [];
  live = body && typeof body.live === 'object' && body.live !== null ? body.live : null;
  if ((night && night.firstNight === true) || (live && live.firstNight === true)) firstNight = true;
  // What they can ask the desk to change, and whether they can ask at all
  // (22 Oct 2026, driver experience, RP2). Both only on the full answer;
  // anything missing or of the wrong shape counts as no.
  me = body && typeof body.me === 'object' && body.me !== null && !Array.isArray(body.me) ? body.me : null;
  asksOpen = !!body && body.asksOpen === true;
  comingOpen = !!body && body.comingOpen === true;
  queriesOff = !!body && body.queriesOff === true;
}

// ---- asking the desk
//
// 22 Oct 2026, driver experience (items 12-14), RP2. Shown only while the
// relay says asksOpen - the club takes requests, and this driver is on
// tonight's check-in list - and every one is only a REQUEST: it goes to
// driver/ask, waits for the desk, and comes back as a state in the live
// entry's "asks", drawn on the live card.
//
// THE CODE GOES ONLY INTO POST BODIES, through post(), as everything else
// on this page. The personal PIN is sent once, to checkin/list, and never
// kept; what is kept is the pass it is answered with, in sessionStorage -
// this tab only, gone when it closes, as the check-in page keeps its own -
// and NEVER localStorage, which would leave a phone handed back to its
// owner able to change their details for good.
//
// PRIVACY TICKS ARE ONLY EVER SENT AS true. The relay refuses false, and
// turning one off is the desk's to do, so a tick already on is drawn on
// and fixed, with "ask at the desk to undo".

const ydBox = document.getElementById('yd');
const PASS_KEY = 'hg-night-pass-' + CLUB;
const OBJECT_ID = /^[0-9a-f]{32}$/;
const ASK_STATES = ['waiting', 'approved', 'noted', 'declined'];

// The driver's own details off the relay (driverme, plus pin), or null.
let me = null;
// Whether the relay will take a request from this code right now.
let asksOpen = false;
// "I'm coming" may be asked with no check-in tonight (12 Nov 2026) - the relay's comingGateOf.
let comingOpen = false;
// Whether the club has switched result queries off on the laptop (5 Nov
// 2026): each race's "Something wrong?" goes, the other requests stay.
let queriesOff = false;
// What this page sent and the relay took, until the live entry lists it.
const sentAsks = [];
// Each race's "Something wrong?", by race id, so a redraw of the night
// keeps what was being typed.
const queries = new Map();
// What "Your details" was drawn from, and whether it has been typed in
// since - a refresh never redraws over somebody's typing.
let asksKey = '';
let edited = false;

function pass() {
  try { return sessionStorage.getItem(PASS_KEY) || ''; } catch (e) { return ''; }
}

function setPass(v) {
  try {
    if (typeof v === 'string' && v !== '') sessionStorage.setItem(PASS_KEY, v);
    else sessionStorage.removeItem(PASS_KEY);
  } catch (e) { /* private browsing: they sign in again next time */ }
}

// The relay's own cleaning (cleanAskText), so "changed" means changed to
// the relay too: control characters out, runs of space one, trimmed.
function cleanText(v) {
  return String(v === undefined || v === null ? '' : v).replace(/[\\u0000-\\u001f\\u007f]/g, ' ').replace(/\\s+/g, ' ').trim();
}

// Every refusal driver/ask has, in words - the relay's own where it has
// them, which are already plain; never "Not found", which is the one
// answer for every closed gate and reads as broken.
function askTrouble(a) {
  if (a === null) return 'Could not reach the club. Check your connection and try again.';

  const said = a.body && typeof a.body.error === 'string' && a.body.error.trim() !== '' ? a.body.error.trim() : '';

  if (a.status === 400) return said || 'That could not be sent. Check what you typed and try again.';
  if (a.status === 403) return said || 'Sign in with your personal PIN first.';
  if (a.status === 404) return "The desk is not taking requests from phones just now, or you are not on tonight's check-in list. Ask at the desk.";
  if (a.status === 413) return said || 'That is too long.';
  if (a.status === 429) return said || 'You have asked a few times already - wait a while, or ask at the desk.';
  if (a.status === 503) return said || 'The desk has a lot to get through right now. Try again in a while, or ask at the desk.';
  return 'The club could not take that just now. Try again in a minute.';
}

// One request to the desk. The pass goes only with a details change, the
// one kind that needs it. Answers { ok, words, status }.
async function sendAsk(kind, f) {
  const payload = { id: CODE, kind: kind, f: f };
  // The pass goes with everything but a query (5 Nov 2026): packs and
  // setups now change by themselves, so a driver with a PIN needs it.
  const p = kind === 'query' ? '' : pass();
  if (p !== '') payload.pass = p;

  let a = null;
  try { a = await post('/driver/ask', payload); } catch (e) { a = null; }

  if (a !== null && a.status === 200 && a.body.ok === true) {
    const ref = typeof a.body.ref === 'string' && /^[0-9A-F]{6}$/.test(a.body.ref) ? a.body.ref : '';
    if (ref !== '') {
      // Which fields went, so the card can say Waiting for the desk on their lines.
      sentAsks.push({ ref: ref, kind: kind, fields: f && typeof f === 'object' ? Object.keys(f) : [] });
      if (sentAsks.length > 10) sentAsks.shift();
    }
    if (navigator.vibrate) navigator.vibrate(30);
    drawLive();
    // "coming" too (12 Nov 2026, setup plan C1): the laptop files it by itself.
    const self = kind === 'pack' || kind === 'setup' || kind === 'coming' || kind === 'post' || kind === 'swap' || kind === 'cover';
    // A crew ask is the desk's - it reads the names and notes - but its
    // voice picks apply by themselves (15 Nov 2026, driver crew plan).
    const words = kind === 'crew' ? 'Sent - voice picks apply in a few seconds; the desk checks names and notes'
      : self ? 'Sent - HeatCaller will have it in a few seconds' : 'Sent - the desk will check it';
    return { ok: true, status: 200, words: words + (ref !== '' ? ' (ref ' + ref + ')' : '') };
  }

  return { ok: false, status: a === null ? 0 : a.status, words: askTrouble(a) };
}

// ---- how each request is getting on, on the live card

function kindWords(kind) {
  if (kind === 'details') return 'Your details';
  if (kind === 'pack') return 'Battery pack';
  if (kind === 'query') return 'Race query';
  if (kind === 'setup') return 'Setup log';
  if (kind === 'late') return 'More time';
  if (kind === 'skip') return 'Skip my race';
  if (kind === 'coming') return 'Next race night';
  if (kind === 'post') return 'At my marshal post';
  if (kind === 'swap') return 'Cover my post';
  if (kind === 'cover') return 'Marshal swap';
  if (kind === 'videooff') return 'Video in the wrong place';
  if (kind === 'videohide') return 'Hide a race video';
  if (kind === 'crew') return 'Your crew';
  return 'Request';
}

function stateWords(state) {
  if (state === 'approved') return 'approved';
  if (state === 'noted') return 'noted by the desk';
  if (state === 'declined') return 'declined';
  return 'waiting for the desk';
}

function asksPart() {
  const list = (live && Array.isArray(live.asks) ? live.asks : []).filter((a) => a && typeof a === 'object');
  const known = new Set(list.map((a) => String(a.ref || '')));
  const all = list.concat(sentAsks.filter((s) => !known.has(s.ref)).map((s) => ({ ref: s.ref, kind: s.kind })));

  if (all.length === 0) return null;

  // Folded to a count (28 Oct 2026): the live card is redrawn every few
  // seconds, so whether it is open is kept in view.
  const part = el('details', 'lc-part lc-asks');
  part.open = view.asks;
  part.addEventListener('toggle', () => { view.asks = part.open; });
  const answered = all.filter((a) => ASK_STATES.includes(a.state) && a.state !== 'waiting').length;
  part.appendChild(el('summary', '', 'Your requests to the desk (' + all.length + (answered > 0 ? ', ' + answered + ' answered' : '') + ')'));
  const ul = el('ul', 'yd-asks');

  for (const a of all.slice(-8)) {
    // A missing or unknown state is one the desk has not answered yet.
    const state = ASK_STATES.includes(a.state) ? a.state : 'waiting';
    const ref = typeof a.ref === 'string' && /^[0-9A-F]{6}$/.test(a.ref) ? ' (ref ' + a.ref + ')' : '';
    const said = typeof a.said === 'string' && a.said.trim() !== '' ? ': ' + a.said.trim() : '';
    ul.appendChild(el('li', 'ask-' + state, kindWords(a.kind) + ref + ' - ' + stateWords(state) + said));
  }

  part.appendChild(ul);
  return part;
}

// ---- "Something wrong?" under a race

// WHY (23 Nov 2026, bug hunt 24): the window's end is the laptop's time, so
// it is read on the relay's clock (relayNow), as the rest of this page reads
// laptop times - not the phone's own, which can be minutes out and took the
// button away early or left it after the desk had closed. (A laptop whose
// own clock is out still moves it; that needs the laptop to say its time.)
function queryStillOpen(r) {
  const until = Number(r && r.qUntil) || 0;
  return until <= 0 || relayNow() < until;
}

// Redraw the night when the next race's query window closes, so its
// "Something wrong?" goes on time rather than at the next change.
let queryWindowTimer = 0;
function watchQueryWindows() {
  clearTimeout(queryWindowTimer);
  const races = night && Array.isArray(night.races) ? night.races : [];
  const next = races
    .map((r) => Number(r && r.qUntil) || 0)
    .filter((t) => t > relayNow())
    .sort((a, b) => a - b)[0];
  if (!next) return;
  queryWindowTimer = setTimeout(() => { paintNight(); }, Math.min(next - relayNow() + 500, 2147483000));
}

function queryPart(r) {
  if (!asksOpen || queriesOff || !r || typeof r.sid !== 'string' || !OBJECT_ID.test(r.sid)) return null;
  // The protest window (11 Nov 2026): a qualifier of a class whose window
  // has closed carries qUntil, and its "Something wrong?" goes at that
  // moment - see queryWindowTimer. No qUntil, as before.
  if (!queryStillOpen(r)) return null;

  // Both of a driver's cars in one race is two cards with the same race id
  // (22 Oct 2026, second transponder). Each keeps its own query, and says
  // which car it is about - the desk sees two rows for them in that race.
  const tag = typeof r.car === 'string' ? r.car : '';
  const key = r.sid + '|' + tag;
  let q = queries.get(key);
  if (!q) {
    const cars = carsOf(night);
    const both = cars.length > 0
      && (Array.isArray(night.races) ? night.races : []).filter((x) => x && x.sid === r.sid).length > 1;
    const car = both ? carOf(r, cars) : undefined;
    q = { open: false, text: '', said: '', busy: false, prefix: car ? '[' + carHeading(car) + '] ' : '' };
    queries.set(key, q);
  }

  const part = el('div', 'rc-ask');
  fillQuery(part, r.sid, q);
  return part;
}

function fillQuery(part, sid, q) {
  part.textContent = '';

  const said = el('p', 'yd-said', q.said);
  said.setAttribute('role', 'status');

  if (!q.open) {
    part.appendChild(tapButton('Something wrong?', 'linkish', () => {
      q.open = true;
      q.said = '';
      fillQuery(part, sid, q);
    }));
    part.appendChild(said);
    return;
  }

  const label = el('label', 'f', 'What looks wrong with this race?');
  // Room for the car's name in front, when it goes in front (and the space after it).
  const room = cleanText(q.prefix || '') === '' ? 300 : 300 - cleanText(q.prefix).length - 1;
  const box = document.createElement('textarea');
  box.setAttribute('maxlength', String(room));
  box.setAttribute('rows', '3');
  box.value = q.text;
  label.appendChild(box);
  part.appendChild(label);

  const count = el('div', 'when', cleanText(q.text).length + ' of ' + room + ' characters. The desk reads it and notes it against the race.');
  part.appendChild(count);
  box.addEventListener('input', () => {
    q.text = String(box.value || '');
    count.textContent = cleanText(q.text).length + ' of ' + room + ' characters. The desk reads it and notes it against the race.';
  });

  const send = tapButton(q.busy ? 'Sending\\u2026' : 'Send to the desk', 'go', async () => {
    if (q.busy) return;
    q.text = String(box.value || '');
    const m = cleanText(q.text);

    if (m === '') { said.textContent = 'Say what looks wrong.'; return; }
    if (m.length > room) { said.textContent = 'Keep it under ' + room + ' characters.'; return; }

    q.busy = true;
    send.disabled = true;
    said.textContent = 'Sending\\u2026';
    const got = await sendAsk('query', { race: sid, m: cleanText((q.prefix || '') + m) });
    q.busy = false;
    q.said = got.words;
    if (got.ok) {
      q.open = false;
      q.text = '';
    }
    fillQuery(part, sid, q);
  });
  send.disabled = q.busy;
  part.appendChild(send);

  part.appendChild(tapButton('Cancel', 'linkish', () => {
    q.open = false;
    q.said = '';
    fillQuery(part, sid, q);
  }));
  part.appendChild(said);
}

// ---- "Your details" and their pack

// Drawn again only when what it shows has changed and nobody is typing in
// it, so a twenty-second refresh never takes a half-typed change away.
function refreshAsks() {
  // Whether the live card is up is in the key: it holds the pack box while
  // it is, and Your details takes the box back when it goes. The asks'
  // states are in it too, so "Waiting for the desk" goes when they answer.
  const key = JSON.stringify([asksOpen, me, !!live, ydAskStates()]);
  if (key === asksKey) return;
  // With the form in Me's sheet there is no typing here to protect: this
  // card only says what the desk has, and the sheet is not touched. One
  // letter typed there and left unsent kept the card stale for the visit.
  if (edited && asksOpen && me && !ydSheetCan()) return;
  asksKey = key;
  drawAsks('');
}

// Typed in anywhere in Your details: noticed, and the sheet's Send count
// and tab dots brought up to date.
function markEdited() {
  edited = true;
  if (typeof ydOnEdit === 'function') ydOnEdit();
}

function drawAsks(message) {
  if (!ydBox) return;

  ydBox.textContent = '';
  edited = false;

  // No details off the laptop yet: nothing to show them, so no form - a
  // race's "Something wrong?" still works, needing only asksOpen.
  if (!asksOpen || !me) {
    if (ydSheetShowing() && typeof meCloseSheet === 'function') meCloseSheet();
    drawJump();
    return;
  }

  const sec = el('section', 'yd');
  const top = el('div', 'yd-top');
  top.appendChild(el('h3', '', 'Your details'));
  const chip = ydPinChip();
  if (chip) top.appendChild(chip);
  sec.appendChild(top);

  // ONE SHEET WITH TABS (15 Nov 2026, Asher: "the change details of me
  // page on tonight tab is a mangled mess" - he picked B of
  // plans/me-details-mockups.html). The card says what the desk has on
  // file, in four groups; the sheet behind its one button has a tab for
  // each and one Send for all of it. A page without the sheet keeps the
  // same tabs in a fold below.
  // WHY (23 Nov 2026, Asher: "remove the pack section on the your details
  // card"): the card used to take the pack box back whenever there was no
  // live card, so off race night Your details opened on a pack picker that
  // had nothing to do with the details on file. The pack is only on the
  // Right now card now.

  if (ydSheetCan()) {
    sec.appendChild(ydSummary());
    sec.appendChild(tapButton('Change my details', 'go yd-ask', () => ydOpenSheet('')));
    sec.appendChild(el('p', 'when yd-foot', 'Nothing changes until the desk checks it.'));
    const sheetOn = ydSheetShowing();
    if (message && !sheetOn) {
      const said = el('p', 'yd-said', message);
      said.setAttribute('role', 'status');
      sec.appendChild(said);
    }
    ydBox.appendChild(sec);
    drawJump();
    // Signed in, or sent back to the PIN, from inside the sheet: it follows.
    if (message && sheetOn) ydFillSheet(message);
    return;
  }

  sec.appendChild(el('p', 'when', 'Ask the timing desk to change how you are called and shown. Nothing changes until the desk checks it.'));
  const change = el('details', 'yd-change');
  change.open = view.details || !!message;
  change.addEventListener('toggle', () => { view.details = change.open; });
  change.appendChild(el('summary', '', 'Change my details'));
  const box = el('div', 'yd-sheet');
  change.appendChild(box);
  ydFill(box, message);
  sec.appendChild(change);

  ydBox.appendChild(sec);
  drawJump();
}

// ---- the card: what is on file, in the sheet's four groups

// "Signed in · Sign out", or a way to sign in, for a driver with a
// personal PIN; nothing for one without (15 Nov 2026). This took the place
// of "Forget my PIN on this phone" in the middle of the form.
function ydPinChip() {
  if (me.pin !== true) return null;
  if (pass() !== '') {
    const chip = el('span', 'yd-pin on');
    chip.appendChild(el('span', '', 'Signed in \\u00b7 '));
    chip.appendChild(tapButton('Sign out', 'yd-pin-b', () => {
      setPass('');
      if (ydSheetShowing() && typeof meCloseSheet === 'function') meCloseSheet();
      drawAsks('Signed out on this phone.');
    }));
    return chip;
  }
  // Signed out: nothing at the top of the card (16 Nov 2026, Asher: "remove
  // the sign in to change cyan link at top of the card"). Change my details
  // under it asks for the PIN.
  return null;
}

// Each ask this tab sent, by ref, and where the desk has it: on the live
// card's list, or not there yet (waiting).
function ydAskStates() {
  const list = (live && Array.isArray(live.asks) ? live.asks : []).filter((a) => a && typeof a === 'object');
  return sentAsks.map((s) => {
    const seen = list.find((a) => String(a.ref || '') === s.ref);
    return [s.ref, seen && ASK_STATES.includes(seen.state) ? seen.state : 'waiting'];
  });
}

// Whether a change to this field went from this tab and the desk has not
// answered it yet - the card says so on its line.
function ydWaiting(fields) {
  const states = new Map(ydAskStates());
  return sentAsks.some((s) => Array.isArray(s.fields) && s.fields.some((k) => fields.includes(k)) && states.get(s.ref) === 'waiting');
}

function ydSummary() {
  const wrap = el('div', 'yd-sum');
  const group = (title) => {
    const g = el('div', 'yd-grp');
    g.appendChild(el('h4', '', title));
    const dl = el('dl');
    g.appendChild(dl);
    wrap.appendChild(g);
    return dl;
  };
  const line = (dl, k, v, none, tag, tagCls) => {
    const d = el('div');
    d.appendChild(el('dt', '', k));
    const dd = el('dd', v ? '' : 'none', v || none);
    if (tag) dd.appendChild(el('span', 'tag ' + tagCls, tag));
    d.appendChild(dd);
    dl.appendChild(d);
  };
  const wait = (fields) => ydWaiting(fields) ? 'Waiting for the desk' : '';

  const called = group('How you\\u2019re called');
  line(called, 'Name', cleanText(me.name), 'Not set', 'desk only', 'desk');
  line(called, 'Announcer', cleanText(me.announcer), 'Your name as it is', wait(['announcer']), 'wait');
  line(called, 'Pronouns', cleanText(me.pronouns), 'None', wait(['pronouns']), 'wait');
  // A junior's about line is online only once a parent agreed (15 Nov 2026):
  // until then the laptop says only that there is one.
  line(called, 'About you', cleanText(me.about) || (me.aboutSet === true ? 'Set at the desk' : ''), 'Nothing yet', wait(['about']), 'wait');

  const mail = group('Email');
  line(mail, 'On file', typeof me.email === 'string' ? cleanText(me.email) : '', 'None on file', wait(['email']), 'wait');
  line(mail, 'Night email', me.emailMyNight === true ? 'On' : '', 'Off', wait(['emailMyNight']), 'wait');

  const pv = me.privacy && typeof me.privacy === 'object' ? me.privacy : {};
  const hidden = [pv.noPhoto === true ? 'No photo' : '', pv.noVideo === true ? 'Not in videos' : '', pv.initials === true ? 'Initials only' : ''].filter(Boolean);
  line(group('Online privacy'), 'Online', hidden.join(' \\u00b7 '), 'Shown as normal', wait(['noPhoto', 'noVideo', 'initials']), 'wait');

  // Their own crew (15 Nov 2026), behind the personal PIN as its form is.
  if (crewOn() && me.pin === true) {
    const crew = group('My crew');
    line(crew, 'Principal', crewLine('principal'), "Club's own", wait(['pName', 'pSay', 'pVoice']), 'wait');
    line(crew, 'Tech lead', crewLine('tech'), "Club's own", wait(['tName', 'tSay', 'tVoice']), 'wait');
  }
  return wrap;
}

// ---- the sheet

function ydSheetCan() {
  return typeof meOpenSheet === 'function' && !!document.getElementById('me-sheet');
}

function ydSheetShowing() {
  const sheet = document.getElementById('me-sheet');
  return !!sheet && !sheet.hidden && !!document.getElementById('yd-sheet');
}

function ydOpenSheet(message) {
  meOpenSheet('Change your details', (body) => {
    // The heading and a close button on one line: no Done at the foot,
    // where Send is (15 Nov 2026).
    const h = document.getElementById('me-sheet-h');
    const head = el('div', 'yd-head');
    if (h) head.appendChild(h);
    const x = tapButton('\\u00d7', 'yd-x', meCloseSheet);
    x.setAttribute('aria-label', 'Close');
    head.appendChild(x);
    body.appendChild(head);
    const box = el('div', 'yd-sheet');
    box.id = 'yd-sheet';
    body.appendChild(box);
    ydFillSheet(message);
  }, true);
  // From the top, on its heading.
  const h = document.getElementById('me-sheet-h');
  if (h) { h.tabIndex = -1; h.focus(); }
  const inner = h && h.closest ? h.closest('.in') : null;
  if (inner) inner.scrollTop = 0;
}

function ydFillSheet(message) {
  const box = document.getElementById('yd-sheet');
  if (box) ydFill(box, message);
}

// The tabs, and which one the sheet is on - kept while the page is open.
const YD_TABS = [['called', 'Called'], ['email', 'Email'], ['privacy', 'Privacy'], ['crew', 'Crew']];
let ydOnEdit = null;

// Which tab a field the sheet sends is on.
function ydTabOf(field) {
  if (['announcer', 'pronouns', 'about'].includes(field)) return 'called';
  if (['email', 'emailMyNight'].includes(field)) return 'email';
  if (['noPhoto', 'noVideo', 'initials'].includes(field)) return 'privacy';
  return 'crew';
}

function ydFill(box, message) {
  box.textContent = '';
  ydOnEdit = null;

  // SIGN IN FIRST, ON ITS OWN. With a personal PIN and this tab not yet
  // signed in, the sheet is the PIN box and nothing else; signed in, it
  // carries straight on to the tabs.
  if (me.pin === true && pass() === '') {
    box.appendChild(pinGate(message));
    return;
  }

  box.appendChild(el('p', 'when yd-lead', 'Nothing changes until the timing desk checks it.'));

  const tabs = YD_TABS.filter(([k]) => k !== 'crew' || crewOn());
  if (!tabs.some(([k]) => k === view.ydTab)) view.ydTab = 'called';

  const bar = el('div', 'yd-tabs');
  bar.setAttribute('role', 'tablist');
  bar.setAttribute('aria-label', 'Your details');
  box.appendChild(bar);

  const panes = new Map();
  const buttons = new Map();
  for (const [k, words] of tabs) {
    const b = tapButton(words, 'yd-tab', () => show(k));
    b.setAttribute('role', 'tab');
    b.id = 'yd-tab-' + k;
    b.setAttribute('aria-controls', 'yd-pane-' + k);
    b.addEventListener('keydown', (e) => {
      const i = tabs.findIndex((t) => t[0] === k);
      const by = e.key === 'ArrowRight' ? 1 : e.key === 'ArrowLeft' ? -1 : 0;
      if (by === 0) return;
      e.preventDefault();
      const next = tabs[(i + by + tabs.length) % tabs.length][0];
      show(next);
      const nb = buttons.get(next);
      if (nb && nb.focus) nb.focus();
    });
    bar.appendChild(b);
    buttons.set(k, b);
    const pane = el('div', 'yd-pane su');
    pane.id = 'yd-pane-' + k;
    pane.setAttribute('role', 'tabpanel');
    pane.setAttribute('aria-labelledby', 'yd-tab-' + k);
    box.appendChild(pane);
    panes.set(k, pane);
  }

  const details = detailsParts(panes.get('called'), panes.get('email'), panes.get('privacy'));
  const crew = crewOn() ? crewPane(panes.get('crew')) : null;

  // ONE SEND FOR EVERY TAB, held at the foot of the sheet as it scrolls,
  // with the guardian tick that goes with the details ask: up to two asks,
  // details and crew, each with only what changed.
  const foot = el('div', 'yd-bar');
  const guardian = tick(foot, "I'm a parent or guardian making this change", '', false, false);
  const said = el('p', 'yd-said', message || '');
  said.setAttribute('role', 'status');
  const send = tapButton('Send to the desk', 'go', () => ydSend());
  // What happened goes above Send, where it is seen. Under it, it sat on
  // the sheet's bottom edge, behind the phone's own bar.
  foot.appendChild(said);
  foot.appendChild(send);
  box.appendChild(foot);
  // Sent with nothing left over: Send reads Sent and rests until the next
  // edit (17 Nov 2026, Asher: "it doesnt registar feedback. you can just
  // keep clicking it"). sending: a tap is on its way, so no second one.
  let justSent = false;
  let sending = false;

  function show(k) {
    view.ydTab = k;
    for (const [key, pane] of panes) pane.hidden = key !== k;
    paint();
  }

  // The count on Send and a dot on each tab with something unsent.
  function paint() {
    const df = details.diff();
    const cf = crew ? crew.diff() : {};
    const changed = Object.keys(df).concat(Object.keys(cf));
    const dirty = new Set(changed.map(ydTabOf));
    for (const [k, b] of buttons) {
      const on = k === view.ydTab;
      b.className = 'yd-tab' + (on ? ' on' : '') + (dirty.has(k) ? ' dirty' : '');
      b.setAttribute('aria-selected', on ? 'true' : 'false');
      b.tabIndex = on ? 0 : -1;
      b.setAttribute('aria-label', (dirty.has(k) ? b.textContent + ', not sent yet' : b.textContent));
    }
    const rest = changed.length === 0 && justSent;
    send.className = 'go' + (rest ? ' sent' : '');
    send.disabled = sending || rest;
    send.textContent = sending ? 'Sending\\u2026' : rest ? 'Sent \\u2713'
      : changed.length === 0 ? 'Send to the desk' : 'Send ' + changed.length + (changed.length === 1 ? ' change' : ' changes');
  }

  async function ydSend() {
    if (sending) return;
    const df = details.diff();
    const cf = crew ? crew.diff() : {};

    if (Object.keys(df).length === 0 && Object.keys(cf).length === 0) {
      said.textContent = 'Nothing has changed yet.';
      return;
    }

    // Checked before anything goes, and the sheet turned to the tab that
    // needs fixing.
    const trouble = details.check(df) || (crew ? crew.check(cf) : null);
    if (trouble) {
      show(trouble.tab);
      said.textContent = trouble.words;
      return;
    }

    // The tick goes on the details ask only: the desk records who made the
    // change. A crew ask carries none - a junior's notes are never taken
    // from a phone, tick or not (15 Nov 2026), and the relay drops it.
    if (guardian.checked === true && Object.keys(df).length > 0) df.guardian = true;

    sending = true;
    justSent = false;
    paint();
    said.textContent = 'Sending\\u2026';

    const parts = [];
    let failed = '';

    if (Object.keys(df).length > 0) {
      const got = await sendAsk('details', df);
      // Their PIN has changed since they signed in, or the pass is from
      // another driver's code: back to the PIN, saying why.
      if (!got.ok && got.status === 403 && me && me.pin === true && !/email/i.test(got.words)) {
        sending = false;
        setPass('');
        drawAsks(got.words);
        return;
      }
      if (got.ok) details.sent(df);
      else failed = failed || ydTabOf(Object.keys(df).find((k) => k !== 'guardian'));
      parts.push(['Your details', got.words]);
    }

    if (Object.keys(cf).length > 0) {
      const got = await sendAsk('crew', cf);
      if (!got.ok && got.status === 403 && /personal PIN/.test(got.words)) {
        sending = false;
        setPass('');
        drawAsks(got.words);
        return;
      }
      if (got.ok) crew.sent(cf);
      else failed = failed || 'crew';
      parts.push(['Your crew', got.words]);
    }

    sending = false;
    justSent = failed === '' && parts.every((p) => /^Sent/.test(p[1]));
    if (parts.some((p) => /^Sent/.test(p[1]))) guardian.checked = false;
    edited = false;
    // Both the same trouble (the desk shut, no signal): said once.
    const stop = (w) => /[.!?]$/.test(w) ? w : w + '.';
    said.textContent = parts.length === 1 || parts[0][1] === parts[1][1] ? parts[0][1]
      : parts.map((p) => p[0] + ': ' + stop(p[1])).join(' ');
    // A half that did not go: its tab, with its dot still on.
    if (failed !== '') show(failed);
    else paint();
    // The card behind says "Waiting for the desk" on what went.
    if (ydSheetShowing()) drawAsks('');
  }

  ydOnEdit = () => { justSent = false; paint(); };
  show(view.ydTab);
}

// ---- signing in with the personal PIN

function pinTrouble(a) {
  if (a === null) return 'Could not reach the club. Check your connection and try again.';

  const said = a.body && typeof a.body.error === 'string' && a.body.error.trim() !== '' ? a.body.error.trim() : '';

  if (a.status === 200 && a.body.mode === 'staff') return "That is the club's PIN, not your own. Use the personal PIN the club sent you.";
  if (a.status === 200 && a.body.mode === 'racer') return 'That PIN belongs to a different driver. Use your own personal PIN.';
  if (a.status === 200) return 'That PIN did not sign you in. Ask at the desk.';
  if (a.status === 403) return said || 'That PIN is not right.';
  if (a.status === 409) return 'Online check-in is closed just now, and PIN sign-in with it. Ask at the desk.';
  if (a.status === 429) return said || 'Too many tries. Wait a few minutes and try again.';
  return 'The club could not answer just now. Try again in a minute.';
}

function pinGate(message) {
  const part = el('div', 'su');
  part.appendChild(el('p', 'when', 'You have a personal PIN, so sign in with it before changing your details. '
    + 'This phone remembers it only until you close this tab.'));

  const label = el('label', 'f');
  const row = el('span', 'lr');
  row.appendChild(el('span', 'l', 'Your personal PIN'));
  row.appendChild(el('span', 'c', '4 to 8 digits'));
  label.appendChild(row);
  const input = document.createElement('input');
  input.type = 'password';
  input.className = 'yd-pinbox';
  input.setAttribute('inputmode', 'numeric');
  input.setAttribute('autocomplete', 'off');
  input.setAttribute('maxlength', '8');
  input.addEventListener('input', markEdited);
  label.appendChild(input);
  part.appendChild(label);

  const said = el('p', 'yd-said', message || '');
  said.setAttribute('role', 'status');

  const go = tapButton('Sign in', 'go', async () => {
    const p = String(input.value || '').trim();

    if (!/^[0-9]{4,8}$/.test(p)) {
      said.textContent = 'A personal PIN is 4 to 8 digits.';
      return;
    }

    go.disabled = true;
    said.textContent = 'Checking\\u2026';

    let a = null;
    try { a = await post('/checkin/list', { pin: p }); } catch (e) { a = null; }

    go.disabled = false;
    input.value = '';

    // Only their OWN racer pass: the club's staff PIN, or another
    // driver's, would be refused by driver/ask anyway - said here, at the
    // PIN, rather than at the first change they try to send.
    if (a !== null && a.status === 200 && a.body.mode === 'racer' && a.body.driver && a.body.driver.id === CODE
      && typeof a.body.pass === 'string' && a.body.pass !== '') {
      setPass(a.body.pass);
      drawAsks('Signed in.');
      return;
    }

    said.textContent = pinTrouble(a);
  });

  part.appendChild(go);
  part.appendChild(said);
  return part;
}

// ---- the parts of a field (15 Nov 2026): the label and its count on one
// line, the box, then one short line of hint - the same for every field.

function textField(parent, title, hint, value, max, long, opts) {
  const o = opts || {};
  const label = el('label', 'f');
  const row = el('span', 'lr');
  const words = el('span', 'l');
  if (o.hide) words.appendChild(el('span', 'vh', o.hide + ' '));
  words.appendChild(document.createTextNode ? document.createTextNode(title) : el('span', '', title));
  row.appendChild(words);
  const count = o.count ? el('span', 'c', '') : null;
  if (count) row.appendChild(count);
  label.appendChild(row);
  const input = document.createElement(long ? 'textarea' : 'input');
  if (!long) input.type = 'text';
  input.setAttribute('maxlength', String(max));
  input.setAttribute('autocomplete', 'off');
  if (o.placeholder) input.setAttribute('placeholder', o.placeholder);
  input.value = value;
  const showCount = () => { if (count) count.textContent = cleanText(input.value).length + ' / ' + max; };
  showCount();
  input.addEventListener('input', () => { showCount(); markEdited(); });
  label.appendChild(input);
  if (hint) label.appendChild(el('span', 'hint', hint));
  parent.appendChild(label);
  return input;
}

// What is on file and only the desk changes: a value, not a box.
function lockedRow(parent, title, value, tag) {
  const row = el('div', 'yd-lock');
  row.appendChild(el('span', 'k', title));
  row.appendChild(el('span', 'v', value));
  if (tag) row.appendChild(el('span', 'tag desk', tag));
  parent.appendChild(row);
  return row;
}

function tick(parent, title, hint, on, fixed) {
  const label = el('label', 'chk');
  const box = document.createElement('input');
  box.type = 'checkbox';
  box.checked = on === true;
  box.disabled = fixed === true;
  box.addEventListener('change', markEdited);
  label.appendChild(box);
  const words = el('span', '', title);
  if (hint) words.appendChild(el('span', 'hint', ' ' + hint));
  label.appendChild(words);
  parent.appendChild(label);
  return box;
}

// What a junior is told about the details entered at the desk - the relay's own words.
const JUNIOR_DESK_WORDS = 'Ask at the desk - a parent fills this in with you.';

// A setting that is on or off: the kit's tonal row with a real switch.
// A switch that is on and fixed says, on its own line, how to undo it.
function switchRow(parent, title, hint, on, fixed) {
  const label = el('label', 'yd-sw' + (fixed === true ? ' fixed' : ''));
  const words = el('span', 'w', title);
  if (hint) words.appendChild(el('small', '', hint));
  label.appendChild(words);
  const box = document.createElement('input');
  box.type = 'checkbox';
  box.setAttribute('role', 'switch');
  box.checked = on === true;
  box.disabled = fixed === true;
  box.addEventListener('change', markEdited);
  // In a span of its own: the kit draws every label holding a checkbox
  // straight inside it as a pill with a tick, and this one is a switch.
  const tog = el('span', 'tog');
  tog.appendChild(box);
  label.appendChild(tog);
  parent.appendChild(label);
  return box;
}

// ---- the details tabs: Called, Email and Privacy, sent as one details ask

function detailsParts(called, mailPane, privPane) {
  const base = {
    announcer: cleanText(me.announcer),
    pronouns: cleanText(me.pronouns),
    about: cleanText(me.about),
    emailMyNight: me.emailMyNight === true,
  };
  const privacy = me.privacy && typeof me.privacy === 'object' ? me.privacy : {};
  const email = typeof me.email === 'string' ? me.email : '';
  // Signed in by here when they have a PIN at all: without one, an email
  // change is the desk's, since the badge code alone is on a lanyard.
  const withPin = me.pin === true && pass() !== '';

  // A JUNIOR (15 Nov 2026): only the announcer name from here. Pronouns,
  // about line and email are entered at the desk with a parent, and the
  // relay refuses them from a junior's badge: locked rows saying so.
  const junior = me.junior === true;

  // Called
  lockedRow(called, 'Name', cleanText(me.name) || 'Not set', 'desk only');
  const announcer = textField(called, 'Announcer name', 'Spell it the way it sounds.', base.announcer, 40, false, { count: true });
  let pronouns = null;
  let about = null;
  if (junior) {
    lockedRow(called, 'Pronouns', JUNIOR_DESK_WORDS, 'desk only');
    lockedRow(called, 'About you', JUNIOR_DESK_WORDS, 'desk only');
  } else {
    pronouns = textField(called, 'Pronouns', 'Leave it empty for none.', base.pronouns, 24, false, { count: true, placeholder: 'e.g. she/her, he/him, they/them' });
    about = textField(called, 'About you', 'One line the commentary can use.', base.about, 120, true, { count: true, placeholder: 'e.g. races a red buggy and loves the hairpin' });
  }

  // Email
  lockedRow(mailPane, 'On file', email !== '' ? email : 'None on file', '');
  let newEmail = null;
  if (junior) {
    lockedRow(mailPane, 'New email', JUNIOR_DESK_WORDS, 'desk only');
  } else if (withPin) {
    newEmail = textField(mailPane, 'New email address', 'The desk lets your old address know.', '', 120, false, { placeholder: 'Only if it has changed' });
    newEmail.type = 'email';
  } else {
    mailPane.appendChild(el('p', 'when', 'Changing your email needs your personal PIN - ask at the desk.'));
  }
  const nightMail = switchRow(mailPane, 'Email me my night after racing', '', base.emailMyNight, false);
  const mailable = () => email !== '' || (newEmail !== null && cleanText(newEmail.value) !== '');
  // As the desk's own form: no address, nothing to email - unless it is
  // already on, which they may always turn off.
  nightMail.disabled = !mailable() && !base.emailMyNight;
  if (newEmail) newEmail.addEventListener('input', () => { nightMail.disabled = !mailable() && !base.emailMyNight; });

  // Privacy
  privPane.appendChild(el('p', 'when', "These change the club's web pages only. In the room - the PA, the big screen and the club's Wi-Fi pages - nothing changes."));
  const flags = [
    ['noPhoto', 'Leave my photo off the web pages'],
    ['noVideo', 'Leave me out of podium videos online'],
    ['initials', 'Show only my initials online'],
  ].map(([key, words]) => {
    const on = privacy[key] === true;
    return [key, switchRow(privPane, words, on ? 'On \\u00b7 ask at the desk to undo' : '', on, on)];
  });
  privPane.appendChild(el('p', 'when', 'Once one is on, only the desk can turn it off again.'));

  return {
    // What would go now: only what has changed. A junior has no pronouns
    // or about box, so neither is ever sent from their phone.
    diff() {
      const f = {};
      const a1 = cleanText(announcer.value);
      const p1 = pronouns ? cleanText(pronouns.value) : base.pronouns;
      const b1 = about ? cleanText(about.value) : base.about;
      if (a1 !== base.announcer) f.announcer = a1;
      if (p1 !== base.pronouns) f.pronouns = p1;
      if (b1 !== base.about) f.about = b1;
      if (newEmail !== null && cleanText(newEmail.value) !== '') f.email = cleanText(newEmail.value);
      if ((nightMail.checked === true) !== base.emailMyNight) f.emailMyNight = nightMail.checked === true;
      // PRIVACY ONLY EVER GOES AS true - see the note at the top of this part.
      for (const [key, box] of flags) {
        if (box.checked === true && !box.disabled && privacy[key] !== true) f[key] = true;
      }
      return f;
    },

    // WHY (23 Oct 2026, bug hunt 10): only fields being sent are checked,
    // like the relay's own check, and the message names the box.
    check(f) {
      if (f.email !== undefined && (f.email.length > 120 || !/^[^\\s@]+@[^\\s@]+\\.[^\\s@]+$/.test(f.email))) {
        return { tab: 'email', words: 'That email address does not look right.' };
      }
      if (f.announcer !== undefined && f.announcer.length > 40) {
        return { tab: 'called', words: 'Your announcer name is over 40 characters - shorten it to send.' };
      }
      if ((f.pronouns !== undefined && f.pronouns.length > 24) || (f.about !== undefined && f.about.length > 120)) {
        return { tab: 'called', words: 'One of those is too long - the box stops you at its limit.' };
      }
      return null;
    },

    // What was sent is the new starting point, so pressing again does not
    // send it twice; privacy switches sent stay on and fixed.
    sent(f) {
      if (f.announcer !== undefined) base.announcer = f.announcer;
      if (f.pronouns !== undefined) base.pronouns = f.pronouns;
      if (f.about !== undefined) base.about = f.about;
      if (f.emailMyNight !== undefined) base.emailMyNight = f.emailMyNight;
      if (newEmail !== null) newEmail.value = '';
      for (const [key, box] of flags) if (f[key] === true) box.disabled = true;
    },
  };
}

// ---- My crew (15 Nov 2026, plans/driver-crew-plan.md 2.5 and 5)
//
// Their own Team Principal and Technical Lead - a made-up name and a voice
// each - and three short broadcast notes, sent as one "crew" ask. Only
// while driverme carries a crew (the club has "Drivers can pick their own
// crew" on), and behind the personal PIN, which the relay insists on too.
// Voice picks apply as soon as HeatCaller fetches the ask; names and notes
// wait for the desk. A sample clip is fetched only when Play is tapped.

const CREW_KEY = /^[0-9a-f]{12}$/;
// The relay's own rule: letters of any script, spaces, hyphens, apostrophes, full stops.
const CREW_NAME = /^[\\p{L}\\p{M} '\\u2019.-]*$/u;
const CREW_NAME_WORDS = 'A crew name can only have letters, spaces, hyphens and apostrophes.';
let crewAudio = null;

function crewOn() {
  return !!me && !!me.crew && typeof me.crew === 'object' && !Array.isArray(me.crew);
}

function crewVoices() {
  return (Array.isArray(me.crew.voices) ? me.crew.voices : [])
    .filter((v) => v && typeof v.k === 'string' && CREW_KEY.test(v.k) && typeof v.n === 'string' && cleanText(v.n) !== '')
    .slice(0, 200);
}

// One role as driverme has it. A voice no longer on the list reads as the
// club's own, so the list never shows a pick it cannot name.
function crewMember(role) {
  const m = me.crew[role] && typeof me.crew[role] === 'object' ? me.crew[role] : {};
  const voice = typeof m.voice === 'string' && crewVoices().some((v) => v.k === m.voice) ? m.voice : '';
  return { name: cleanText(m.name), say: cleanText(m.say), voice: voice };
}

// Where a voice's sample plays from: its own https clip (an ElevenLabs
// preview), or the one the club's PC rendered and left on the relay under
// the voice's key (19 Nov 2026, h). Empty for none.
function crewSampleUrl(v) {
  if (!v) return '';
  if (typeof v.s === 'string' && /^https:\\/\\//.test(v.s)) return v.s;
  if (v.h === true && CREW_KEY.test(v.k)) return '/api/v1/c/' + encodeURIComponent(CLUB) + '/crew/sample/' + v.k + '.mp3';
  return '';
}

function crewVoiceName(k) {
  const v = crewVoices().find((x) => x.k === k);
  return v ? cleanText(v.n) : '';
}

// For the card, one role a line: "Gravel Jones · Rachel", or empty for
// the club's own name and voice.
function crewLine(role) {
  const m = crewMember(role);
  const voice = crewVoiceName(m.voice);
  if (m.name === '' && voice === '') return '';
  return (m.name || "Club's own name") + ' \\u00b7 ' + (voice || "club's own voice");
}

function crewStopAudio() {
  if (crewAudio === null) return;
  try { if (typeof crewAudio.pause === 'function') crewAudio.pause(); } catch (e) { /* already gone */ }
  if (typeof crewAudio.remove === 'function') crewAudio.remove();
  crewAudio = null;
}

// One role, as a small card: a name box, a voice list, and Play beside it
// for the voice picked. namesHere false (an under-13, 15 Nov 2026): the
// name is a locked row - picked at the desk - and only the voice is theirs.
function crewRole(parent, title, role, junior, namesHere = true) {
  const m = crewMember(role);
  const card = el('div', 'yd-role');
  card.appendChild(el('h4', '', title));
  parent.appendChild(card);

  let name = null;
  if (namesHere) {
    name = textField(card, 'Name',
      junior ? "Make one up - not Mum, Dad or anyone's real name." : "Make one up - not a real person's name.", m.name, 24, false,
      { count: true, hide: title, placeholder: "The club's own name" });
  } else {
    lockedRow(card, 'Name', m.name || "The club's own name", 'desk only');
  }

  // How the name sounds (19 Nov 2026), as an announcer name is: waits for
  // the desk with the name.
  let say = null;
  if (namesHere) {
    say = textField(card, 'Said as', 'Optional. Spell it how it sounds, if the announcer might get it wrong.', m.say, 40, false,
      { count: true, hide: title, placeholder: 'As spelled' });
  } else if (m.say !== '') {
    lockedRow(card, 'Said as', m.say, 'desk only');
  }

  const row = el('div', 'yd-vrow');
  const label = el('label', 'f');
  const lr = el('span', 'lr');
  const words = el('span', 'l');
  words.appendChild(el('span', 'vh', title + ' '));
  words.appendChild(document.createTextNode ? document.createTextNode('Voice') : el('span', '', 'Voice'));
  lr.appendChild(words);
  label.appendChild(lr);
  const pick = document.createElement('select');
  for (const [k, n] of [['', "The club's own voice"]].concat(crewVoices().map((v) => [v.k, cleanText(v.n)]))) {
    const o = document.createElement('option');
    o.value = k;
    o.textContent = n;
    if (k === m.voice) o.selected = true;
    pick.appendChild(o);
  }
  pick.value = m.voice;
  label.appendChild(pick);
  row.appendChild(label);
  card.appendChild(row);

  const sample = () => crewSampleUrl(crewVoices().find((x) => x.k === String(pick.value || '')));

  // The <audio> is made here, on the tap, and not before: nothing is
  // fetched from the voice's host until they ask to hear it.
  const play = tapButton('Play', 'yd-play', () => {
    const url = sample();
    crewStopAudio();
    if (url === '') return;
    const a = document.createElement('audio');
    a.src = url;
    crewAudio = a;
    card.appendChild(a);
    try {
      const p = typeof a.play === 'function' ? a.play() : null;
      if (p && typeof p.catch === 'function') p.catch(() => {});
    } catch (e) { /* the phone would not play it */ }
  });
  play.setAttribute('aria-label', 'Play the ' + title + ' voice');
  play.hidden = sample() === '';
  row.appendChild(play);

  pick.addEventListener('change', () => {
    crewStopAudio();
    play.hidden = sample() === '';
    markEdited();
  });

  return { name: name, say: say, pick: pick, base: m };
}

// The Crew tab: the form when signed in with the personal PIN (the sheet
// asks for it before any tab shows), and one line for a driver with no
// personal PIN at all. Answers what the sheet's Send needs, or null.
function crewPane(pane) {
  if (me.pin !== true) {
    pane.appendChild(el('p', 'when', 'Ask the desk for a personal PIN to pick your crew.'));
    return null;
  }

  const c = me.crew;
  const junior = c.junior === true;

  pane.appendChild(el('p', 'when', 'Voice picks change straight away. Names and notes wait for the desk to check them.'));
  if (c.repick === true) pane.appendChild(el('p', 'when', "Your club changed voices - pick your crew's voice again."));

  // An under-13's crew names are picked at the desk, with a parent there
  // (15 Nov 2026, children's privacy plan 2.1): no name boxes, just voices.
  const namesHere = c.under13 !== true;
  if (!namesHere) pane.appendChild(el('p', 'yd-note', "Your crew's names are picked at the desk, with a parent there."));

  const p = crewRole(pane, 'Team Principal', 'principal', junior, namesHere);
  const t = crewRole(pane, 'Technical Lead', 'tech', junior, namesHere);

  // A junior's notes are typed at the desk, never sent from a phone (15 Nov
  // 2026). No boxes and one line why - and what the desk has set: the words
  // once a parent agreed, before then only that there is one (c.goal is
  // true or false then, never the text).
  const notesHere = c.notes !== false && !junior;
  const noteText = (v) => (typeof v === 'string' ? cleanText(v) : '');
  pane.appendChild(el('h4', 'yd-sub', 'Notes for the commentary'));
  if (!notesHere) {
    pane.appendChild(el('p', 'yd-note', 'Your notes are filled in at the desk, with a parent or guardian there. Ask at the desk.'));
    for (const [title, v] of [["Tonight's goal", c.goal], ['Thanks / shout-out', c.thanks], ["Your car's story", c.car]]) {
      const words = noteText(v) || (v === true ? 'Set at the desk' : '');
      if (words !== '') lockedRow(pane, title, words, 'desk only');
    }
  }
  const goal = notesHere ? textField(pane, "Tonight's goal", 'Said before your race tonight only.', noteText(c.goal), 80, false, { count: true }) : null;
  const thanks = notesHere ? textField(pane, 'Thanks / shout-out', '', noteText(c.thanks), 80, false, { count: true }) : null;
  const car = notesHere ? textField(pane, "Your car's story", '', noteText(c.car), 120, true, { count: true }) : null;

  // Said before they send (15 Nov 2026, the Terms' 7.1): what they write
  // is spoken in public, and sending lets the club use it that way.
  pane.appendChild(el('p', 'yd-consent', 'What you send may be said over the PA and on the club\\u2019s stream. By sending, you let your club and HeatCaller use it in the announcer\\u2019s commentary.'));

  // What they have now, to send only what has changed. Notes only where
  // there are boxes for them.
  const base = { pName: p.base.name, pSay: p.base.say, pVoice: p.base.voice, tName: t.base.name, tSay: t.base.say, tVoice: t.base.voice };
  if (notesHere) Object.assign(base, { goal: noteText(c.goal), thanks: noteText(c.thanks), story: noteText(c.car) });

  return {
    junior: junior,

    diff() {
      const now = {
        pName: p.name ? cleanText(p.name.value) : base.pName, pVoice: String(p.pick.value || ''),
        tName: t.name ? cleanText(t.name.value) : base.tName, tVoice: String(t.pick.value || ''),
        pSay: p.say ? cleanText(p.say.value) : base.pSay, tSay: t.say ? cleanText(t.say.value) : base.tSay,
        goal: goal ? cleanText(goal.value) : base.goal, thanks: thanks ? cleanText(thanks.value) : base.thanks, story: car ? cleanText(car.value) : base.story,
      };
      const f = {};
      for (const k of Object.keys(base)) if (now[k] !== base[k]) f[k] = now[k];
      return f;
    },

    check(f) {
      for (const k of ['pName', 'tName']) {
        if (f[k] === undefined) continue;
        if (f[k].length > 24) return { tab: 'crew', words: 'Keep a crew name under 24 characters.' };
        if (!CREW_NAME.test(f[k])) return { tab: 'crew', words: CREW_NAME_WORDS };
      }
      for (const k of ['pSay', 'tSay']) {
        if (f[k] === undefined) continue;
        if (f[k].length > 40) return { tab: 'crew', words: 'Keep a \\u201csaid as\\u201d under 40 characters.' };
        if (!CREW_NAME.test(f[k])) return { tab: 'crew', words: 'A \\u201csaid as\\u201d can only have letters, spaces, hyphens and apostrophes.' };
      }
      if ((f.goal !== undefined && f.goal.length > 80) || (f.thanks !== undefined && f.thanks.length > 80) || (f.story !== undefined && f.story.length > 120)) {
        return { tab: 'crew', words: 'One of those is too long - the box stops you at its limit.' };
      }
      // A junior's notes never come from here: there are no boxes for them.
      return null;
    },

    sent(f) {
      for (const k of Object.keys(base)) if (typeof f[k] === 'string') base[k] = f[k];
    },
  };
}

// The pack part, built once for the packs the desk last sent and moved
// between the Right now card and Your details rather than built again, so
// what they have picked and what the desk said survive a redraw.
let packNode = null;
let packFor = '';

function packBox() {
  const key = JSON.stringify(me && me.packs ? me.packs : null);
  if (packNode === null || key !== packFor) {
    packNode = packPart();
    packFor = key;
  }
  return packNode;
}

// Which battery pack they are running, from the packs the desk knows are
// theirs. The badge is enough for this one.
function packPart() {
  const packs = me && me.packs && typeof me.packs === 'object' ? me.packs : null;
  const choices = (packs && Array.isArray(packs.choices) ? packs.choices : [])
    .filter((c) => c && typeof c.id === 'string' && OBJECT_ID.test(c.id) && typeof c.label === 'string')
    .slice(0, 12);

  if (choices.length === 0) return null;

  const current = typeof packs.current === 'string' && choices.some((c) => c.id === packs.current) ? packs.current : 'none';

  const part = el('div', 'su');
  part.appendChild(el('h4', '', 'Your battery pack'));

  const label = el('label', 'f', 'The pack in your car now');
  const pick = document.createElement('select');
  for (const [value, words] of [['none', 'No pack']].concat(choices.map((c) => [c.id, c.label]))) {
    const o = document.createElement('option');
    o.value = value;
    o.textContent = words;
    if (value === current) o.selected = true;
    pick.appendChild(o);
  }
  pick.value = current;
  pick.addEventListener('change', markEdited);
  label.appendChild(pick);
  part.appendChild(label);

  const said = el('p', 'yd-said', '');
  said.setAttribute('role', 'status');

  let sentPack = current;
  const send = tapButton('Save', 'go quiet', async () => {
    const value = String(pick.value || '');

    if (value !== 'none' && !OBJECT_ID.test(value)) {
      said.textContent = 'Pick one of your packs.';
      return;
    }

    if (value === sentPack) {
      said.textContent = value === current ? 'That is already your pack.' : 'Already sent - HeatCaller will have it in a few seconds.';
      return;
    }

    send.disabled = true;
    said.textContent = 'Sending\\u2026';
    const got = await sendAsk('pack', { pack: value });
    send.disabled = false;
    if (got.ok) {
      sentPack = value;
      edited = false;
    }
    said.textContent = got.words;
  });

  part.appendChild(send);
  part.appendChild(said);
  return part;
}

// ---- polling the live part

let liveTimer = 0;
let lastPoll = 0;
let polling = false;
let started = false;
let refreshTimer = 0;

function schedule() {
  clearTimeout(liveTimer);
  liveTimer = setTimeout(() => {
    if (document.hidden) schedule(); else pollLive();
  }, check.state === 'waiting' ? 5000 : 20000);
}

// A race of theirs has moved on - the one they were called for is no
// longer next - so their night has probably gained a card. Read again a
// little later, once the laptop has filed it; only redrawn when it says
// something new, so a call playing in a card is not cut off for nothing.
function refreshSoon() {
  clearTimeout(refreshTimer);
  refreshTimer = setTimeout(refreshNight, 30000);
}

async function refreshNight() {
  let a = null;
  // A limit, as the live poll has (bug hunt 24): see post.
  try { a = await post('/night', { id: CODE }, 10000); } catch (e) { return; }
  if (a.status !== 200) return;

  // asksOpen is in the key because each race card's "Something wrong?"
  // comes and goes with it (22 Oct 2026, driver experience, RP2).
  const before = JSON.stringify([night, clips, asksOpen, queriesOff]);
  const was = live;
  const wasNight = night;
  take(a.body);
  if (live === null) live = was;
  // WHY (23 Nov 2026, bug hunt 24): a different night starts from no races,
  // as the push side has it (push.ts nightAlerts). The relay keeps one night
  // per driver from meeting to meeting, so the page opened on last week's
  // five races, and tonight's first result (one race) was not more than
  // five: no buzz and no "Your result is in".
  if (wasNight && night && wasNight.night !== night.night) racesSeen = 0;
  if (JSON.stringify([night, clips, asksOpen, queriesOff]) !== before) paintNight();
  const races = night && Array.isArray(night.races) ? night.races : [];
  // Each kind as Which alerts has it (Bug hunt 18): one ticked off there
  // stops the buzz and banner here too, not only the push.
  if (alertsOn && racesSeen >= 0 && races.length > racesSeen && alertKinds().includes('result')) {
    const r = races[races.length - 1] || {};
    alertNow('Your result is in', [[String(r.label || ''), finishWords(r)].filter(Boolean).join(' - '), ...topLines(r)].join('\\n'));
  }
  racesSeen = races.length;
  drawLive();
  refreshAsks();
}

function takeLive(entry) {
  const before = live && live.next ? String(live.next.race || '') : '';
  live = entry && typeof entry === 'object' ? entry : null;
  if (live && live.firstNight === true) firstNight = true;

  const n = live && live.next;
  const now = n && typeof n === 'object' ? String(n.race || '') : '';

  if (alertsOn) {
    const kinds = alertKinds();
    if (worthABuzz(lastKey, n) && kinds.includes('race')) alertNow(callWords(n), String(n.race || ''));
    lastKey = callKey(n);
    // Their marshal duty, once, when it becomes the next race.
    const m = live && live.marshal;
    const duty = dutyKey(m);
    if (lastDuty !== '' && duty !== lastDuty && m && typeof m === 'object' && num(m.away) === 0 && kinds.includes('marshal')) {
      alertNow('Marshal duty next', String(m.race || '') + (typeof m.post === 'string' && m.post !== '' ? ' - ' + m.post : ''));
    }
    lastDuty = duty;
  }

  if (before !== '' && before !== now) refreshSoon();
}

async function pollLive() {
  if (polling) return;
  polling = true;
  lastPoll = Date.now();

  let a = null;
  // WHY (23 Nov 2026, bug hunt 24): ten seconds at most, so a poll that
  // never comes back fails into the catch and the next one is still set.
  try { a = await post('/night', { id: CODE, part: 'live' }, 10000); } catch (e) { a = null; }

  polling = false;

  // A 200 without a live entry is the laptop gone quiet; a 404 is the
  // club closing nights. Either way there is nothing live to show - but
  // the night already on screen stays. A busy or failed poll keeps it all.
  if (a !== null && a.status === 200) takeLive(a.body.live);
  else if (a !== null && a.status === 404) takeLive(null);

  watchCheck();
  drawLive();
  // After the live card: the pack box moves between it and Your details.
  refreshAsks();
  schedule();
}

function startLive() {
  if (started) return;
  started = true;
  schedule();
  setInterval(() => { if (!document.hidden) tickClock(); }, 15000);
  document.addEventListener('visibilitychange', () => {
    if (!document.hidden && Date.now() - lastPoll > 5000) pollLive();
  });
}

${GUIDE_JS}
${TAP_PIN_JS}

async function load() {
  if (!CODE) {
    nothing('This page needs the code from your check-in badge. Open the link your club sent you, or ask at the timing desk.');
    return;
  }

  tuck();

  let answer;

  try {
    answer = await fetch('/api/v1/c/' + encodeURIComponent(CLUB) + '/night', {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ id: CODE }),
      cache: 'no-store',
    });
  } catch (e) {
    nothing('Could not reach the club. Check your connection and try again.');
    return;
  }

  if (answer.status === 429) {
    nothing('Too many tries from here. Wait a minute and reload.');
    return;
  }

  // WHY (23 Oct 2026, bug hunt 10): a 5xx (a store read error, or Fly's
  // proxy while the relay restarts or deploys) fell into the refusal below,
  // telling a real driver their club may not offer this, and nothing ever
  // asked again. NOTHING stands in for the relay's 404 only; a fault says so
  // and tries again shortly. Safe to rerun: tuck() is idempotent and
  // startLive() has its own started guard.
  if (answer.status >= 500) {
    nothing('The club’s live pages didn’t answer just now. This page tries again in a moment.');
    setTimeout(load, 15000);
    return;
  }

  if (!answer.ok) {
    nothing(NOTHING);
    meWayOut();
    return;
  }

  learnClock(answer);

  let body = {};
  try { body = await answer.json(); } catch (e) { /* an empty answer is still an answer */ }

  take(body);

  // Neither a night nor a live entry: the same answer as every other kind
  // of nothing, for the same reason - and it should not be reachable at
  // all, because readOneNight sends one of them or a 404. night: null WITH
  // a live entry is a driver before their first race (22 Oct 2026).
  if (night === null && live === null) {
    nothing(NOTHING);
    meWayOut();
    return;
  }

  // Alerts this phone turned on before (6 Nov 2026), before the first draw.
  try { alertsOn = localStorage.getItem(ALERTS_KEY) === '1'; } catch (e) { /* off */ }
  paintNight();
  drawLive();
  void pushResume();
  refreshAsks();
  startLive();
  loadCheckIn();
  meRemembered(CODE, body.junior === true);
  void loadVideos();
  setInterval(() => { void loadVideos(); }, 300000);
}

load();
`;

/**
 * Remembering the driver on the night page (29 Oct 2026, relay navigation
 * round 2): once the relay has answered this code with a night, this phone
 * keeps it (meRemember, in the shared script) and the page offers to forget
 * it. Kept apart from NIGHT_JS so the night itself does not change.
 */
const NIGHT_ME_JS = `
// WHY (23 Nov 2026, bug hunt 24): a code this phone remembers that the
// relay no longer answers (nights switched off and on, Forget driver) showed
// only the NOTHING words: the Signed in button is drawn after a night opens,
// and My night sends a remembered phone straight back here, so there was no
// PIN box, no sign-out and no switch to another driver on the phone. Under
// the same words, the way out - shown only for what this phone remembers,
// never from the relay's answer, so a guessed code sees what it always did.
function meWayOut() {
  if (!CODE) return;
  const kept = meCode() === CODE || meDrivers().some((d) => d.c === CODE);
  if (!kept) return;
  const p = el('p', 'note');
  const a = el('a', 'more', 'Sign in with your PIN');
  a.setAttribute('href', '/c/' + encodeURIComponent(CLUB) + '/mynight?add=1');
  p.appendChild(a);
  box.appendChild(p);
  // Sign out, or switch to another driver on this phone.
  meSignedInButton();
}

function meRemembered(code, junior) {
  // Signed out of in this tab and come back to by Back or a reload: the
  // PIN again, never remembered again.
  if (meSignedOut(code)) { meToPin(); return; }
  // With the name the night gives, so the phone can say who is on it (item 8),
  // and whether they are a junior, whose sign-in expires (ME_JUNIOR_DAYS).
  meRemember(code, typeof night === 'object' && night && typeof night.driver === 'string' ? night.driver : '', junior === true);
  if (meCode() !== code) return;
  meSignedInButton();
}

// THE SIGNED IN BUTTON (6 Nov 2026, Asher: "when signed in if you hit the
// signed in button you should get a popup asking to confirming signing
// out"). Top of Me, on every space, once this phone remembers the night it
// is showing - the one way to sign out on Me since the foot's link went
// (7 Nov 2026). With more than one driver on the phone (14 Nov 2026, driver
// phone plan item 8) it says whose page this is, and its sheet switches
// between them, adds another, and signs one or all of them out.
function meSignedInButton() {
  const at = document.getElementById('mesi');
  if (!at) return;
  const many = meDrivers().length > 1;
  const mine = meDrivers().find((d) => d.c === CODE);
  const words = many && mine && mine.n ? meFirstName(mine.n) + ' \\u25BE' : 'Signed in';
  let b = at.querySelector('button');
  if (!b) {
    b = tapButton(words, 'me-chip ok', meAskSignOut);
    at.appendChild(b);
    at.setAttribute('data-on', '1');
  } else if (b.textContent !== words) {
    b.textContent = words;
  }
  b.setAttribute('aria-label', many ? 'Signed in as ' + (mine && mine.n ? mine.n : 'this driver') + '. Tap to switch driver or sign out.' : 'Signed in on this phone. Tap to sign out.');
  at.hidden = false;
}

// Whose alerts these are, for a phone with more than one driver on it
// (item 8): their first name goes before each alert's title. Nothing for
// a phone with one, whose alerts read as they always did.
function pushLabel() {
  if (meDrivers().length < 2) return undefined;
  const name = meFirstName(typeof night === 'object' && night && night.driver);
  return name === '' ? undefined : name;
}

// Opens another driver's page on this phone: they become the one shown.
// On the night page itself only the hash changes, and that loads nothing
// (Bug hunt 18): the old driver stayed on screen. So that one reloads.
function meSwitchTo(code) {
  meRemember(code);
  const path = '/c/' + encodeURIComponent(CLUB) + '/night';
  const to = path + '#d=' + code;
  const here = location.pathname === path;
  try { location.replace(to); } catch (e) { location.href = to; }
  if (here && code !== CODE) { try { location.reload(); } catch (e) { /* the address is right; a reload by hand shows them */ } }
}

function meAskSignOut() {
  const code = CODE;
  const list = meDrivers();
  const others = list.filter((d) => d.c !== code);
  const mine = list.find((d) => d.c === code);
  const name = mine && mine.n ? meFirstName(mine.n) : '';
  // Signed out with another driver still on the phone: their page, not the PIN.
  const after = (next) => { if (next) meSwitchTo(next); else meToPin(); };
  const out = () => after(meSignOut(code));
  const words = 'This phone forgets ' + (name || 'you') + ': ' + (name ? 'their' : 'your') + ' night, PIN sign-in and everything Me kept here. '
    + 'To open ' + (name ? 'their' : 'your') + ' page again on this phone, a personal PIN is needed.';
  if (!document.getElementById('me-sheet') || typeof meOpenSheet !== 'function') {
    let yes = false;
    try { yes = window.confirm('Sign out on this phone? ' + words); } catch (e) { yes = false; }
    if (yes) out();
    return;
  }
  meOpenSheet(others.length > 0 ? 'On this phone' : 'Sign out on this phone?', (body) => {
    if (others.length > 0) {
      for (const d of others) {
        body.appendChild(tapButton('Switch to ' + (d.n || 'another driver'), 'go quiet', () => meSwitchTo(d.c)));
      }
    }
    if (list.length < ME_MAX) {
      const add = el('a', 'more', '+ Add a driver to this phone');
      add.setAttribute('href', '/c/' + encodeURIComponent(CLUB) + '/mynight?add=1');
      body.appendChild(add);
    }
    body.appendChild(el('p', 'note', words));
    body.appendChild(tapButton(others.length > 0 && name ? 'Sign out ' + name : 'Sign out', 'go', out));
    if (others.length > 0) {
      body.appendChild(tapButton('Sign out everyone on this phone', 'go quiet', () => { meSignOutAll(); meToPin(); }));
    }
    body.appendChild(tapButton('Stay signed in', 'go quiet', meCloseSheet));
  }, true);
}

(function () {
  if (meSignedOut(CODE)) { meToPin(); return; }
  // A page the browser kept and shows again on Back.
  try { window.addEventListener('pageshow', (e) => { if (e && e.persisted && meSignedOut(CODE, true)) meToPin(); }); } catch (e) { /* reloads instead */ }
})();
`;

/**
 * WATCH LIVE AND THE RUNNING ORDER (29 Oct 2026, relay navigation round 3).
 * The Right now card says when their race is on track or next, but the
 * place to watch it, or to see what runs before it, was a tab away. One
 * link under the call-up: Watch live while their race is on track, See
 * the running order while it is next (staged included). Nothing for a race
 * further off. Kept apart from NIGHT_JS - liveCard calls it with one line -
 * so the night page's own script is left as it was.
 */
const NIGHT_GO_JS = `
function goLink(n) {
  if (!n || typeof n !== 'object') return null;
  const on = n.now === true;
  if (!on && num(n.away) !== 0) return null;
  const p = el('p', 'lc-go');
  const a = el('a', 'more', on ? 'Watch live' : 'See the running order');
  a.setAttribute('href', '/c/' + encodeURIComponent(CLUB) + (on ? '/live' : '/schedule'));
  p.appendChild(a);
  return p;
}
`;

/**
 * The page itself. Served whether or not the club offers this, and whatever
 * the code is, for the reason sign-up's page is: a link somebody was sent
 * that 404s is a link they think is broken. The page asks, and says what
 * came back.
 */
/**
 * FAMILY LINKS ON A DRIVER'S NIGHT (14 Nov 2026, stream overlay plan 7.1,
 * Asher: "family links-any driver"): make a link for each relative - a
 * label like "Grandma" - list them, and stop any one. Each opens the
 * family page (familyPage), read-only. At most ten at once.
 */
const NIGHT_FAMILY_JS = `
const famBox = document.getElementById('famlinks');
let famLinks = null;
let famSaid = '';

function famUrl(code) {
  let origin = '';
  try { origin = location.origin || ''; } catch (e) { /* relative works too */ }
  return origin + '/c/' + encodeURIComponent(CLUB) + '/family#f=' + code;
}

function drawFamily() {
  if (!famBox) return;
  if (!CODE || famLinks === null) { famBox.hidden = true; return; }
  famBox.hidden = false;
  famBox.textContent = '';
  const h = document.createElement('h3');
  h.textContent = 'Family links';
  famBox.appendChild(h);
  const p = document.createElement('p');
  p.className = 'note';
  p.textContent = 'A link for each person at home: your races tonight, where you finished, your next race and your race videos. They can\\u2019t change anything or see anything else. Stop one any time.';
  famBox.appendChild(p);
  for (const l of famLinks) {
    const row = document.createElement('div');
    row.className = 'famrow';
    const name = document.createElement('b');
    name.textContent = l.label || 'Family link';
    row.appendChild(name);
    const send = document.createElement('button');
    send.type = 'button';
    send.className = 'page';
    send.textContent = 'Send';
    send.addEventListener('click', () => hcShareLink(famUrl(l.code), 'Follow ' + ((night && night.driver) || 'my racing') + (CLUB_NAME ? ' at ' + CLUB_NAME : '')));
    row.appendChild(send);
    const stop = document.createElement('button');
    stop.type = 'button';
    stop.className = 'page';
    stop.textContent = 'Stop';
    // WHY (23 Nov 2026, bug hunt 24): Stopped only when the relay says so.
    // The old handler said 'Stopped. That link no longer opens.' whatever
    // the answer - a busy relay, a restart, no signal - while the link still
    // opened, and with no signal it said nothing at all.
    stop.addEventListener('click', async () => {
      let a = null;
      try { a = await post('/family/manage', { id: CODE, action: 'stop', code: l.code }); } catch (e) { a = null; }
      famSaid = a !== null && a.status === 200
        ? 'Stopped. That link no longer opens.'
        : (a !== null && a.body && typeof a.body.error === 'string' && a.body.error) || 'That link couldn\u2019t be stopped just now, so it still opens. Try again in a minute.';
      readFamily();
    });
    row.appendChild(stop);
    famBox.appendChild(row);
  }
  if (famLinks.length < 10) {
    const make = document.createElement('div');
    make.className = 'famrow';
    const label = document.createElement('input');
    label.type = 'text';
    label.maxLength = 30;
    label.placeholder = 'Who is it for? (Grandma)';
    label.setAttribute('aria-label', 'Who the link is for');
    make.appendChild(label);
    const go = document.createElement('button');
    go.type = 'button';
    go.className = 'go';
    go.textContent = 'Make a family link';
    go.addEventListener('click', async () => {
      const a = await post('/family/manage', { id: CODE, action: 'make', label: label.value });
      if (a.status === 200 && a.body.code) {
        hcShareLink(famUrl(a.body.code), 'Follow ' + ((night && night.driver) || 'my racing') + (CLUB_NAME ? ' at ' + CLUB_NAME : ''));
        famSaid = '';
      } else {
        famSaid = (a.body && a.body.error) || 'That link couldn\\u2019t be made just now.';
      }
      readFamily();
    });
    make.appendChild(go);
    famBox.appendChild(make);
  }
  if (famSaid) {
    const said = document.createElement('p');
    said.className = 'note';
    said.textContent = famSaid;
    famBox.appendChild(said);
  }
}

async function readFamily() {
  if (!CODE) return;
  try {
    const a = await post('/family/manage', { id: CODE, action: 'list' });
    // A busy or failed re-read keeps the list already showing (bug hunt 24),
    // so the words under it stay on screen; a 404 is nights closed.
    if (a.status === 200 && Array.isArray(a.body.links)) famLinks = a.body.links;
    else if (a.status === 404 || famLinks === null) famLinks = null;
  } catch (e) { /* no signal: the list already showing, if any, stays */ }
  drawFamily();
}

readFamily();
`;

export function nightPage(club: string, clubName: string, context: PageContext = DEFAULT_CONTEXT): string {
  return shell({
    club,
    clubName,
    active: "night",
    heading: "Your night",
    sub: "Your own races, from the timing desk's own record - opened with the code on your check-in badge.",
    // "lv" is their live card (22 Oct 2026, driver experience), above the
    // night itself; empty until the relay says there is something live.
    // "yd" is "Your details" (22 Oct 2026, driver experience, RP2), under
    // the night and outside it, so a redraw of the night never wipes a
    // half-typed change; empty unless the club is taking requests.
    // "nh" is their name and the night's title, "gd" the first-night guide
    // under it, above the live card. (The club's updates were under the
    // guide until 5 Nov 2026, when they moved to Home.)
    // Since 4 Nov 2026 (Asher: "Tabs should be above right now card") the
    // tab bar "nj" sits under their name, and "nx" holds every card they
    // can move - Right now ("lv"), Lap times in my ear ("ea") and the
    // night's own - with the night's facts and Share in "nt" under them.
    //
    // Since 5 Nov 2026 (Asher: "Yes, build it", the Pit Wall mix) Me is a
    // pit wall laid over all of that - see mespaces.ts: the moment card
    // (the status strip above it went on 6 Nov 2026), the switch and the Tonight tiles under their name;
    // the Garage folded in as a space ("me-garage", the Garage page's own
    // sections and script); the pack-swap sheet and the empty note at the foot.
    body: `<style>${ME_CSS}${GARAGE_CSS}</style>` +
      '<div class="me-top" id="metop"><div id="nh"></div></div><div id="nj"></div>' + ME_BODY_TOP + '<div id="ng"></div>' +
      '<div id="nx"><div id="ea"></div>' + ME_COMING + '<div id="lv"></div></div><div id="nt"><p class="note">Loading&hellip;</p></div>' +
      // No "Sign out on this phone" at the foot since 7 Nov 2026 (Asher:
      // "remove the sign out link at the bottom of the garage tab"): the
      // Signed in button at the top asks the same question.
      // Family links (overlay plan 7.1): under their details, hidden until read.
      // On Tonight only (15 Nov 2026, Asher: "family links should only be on
      // tonight tab"): with no data-sp nothing hid it, so it sat under every space.
      GARAGE_EMBED_BODY + '<div id="yd"></div>' + '<section class="card famlinks" id="famlinks" data-sp="tonight" hidden></section>' + ME_BODY_END,
    script: LAPS_JS + QUAL_JS + LAPVOICE_JS + NIGHT_JS + NIGHT_ME_JS + NIGHT_GO_JS + garageEmbedScript() + ME_JS + NIGHT_FAMILY_JS,
    noindex: true,
  }, context);
}

// ------------------------------------------------------------- my night

/**
 * "MY NIGHT" - A DRIVER'S WAY TO THEIR OWN NIGHT WITH THEIR PIN (26 Oct 2026).
 *
 * WHY (26 Oct 2026, asked for by Asher: "i want to driver to get to own night
 * page through the relay as long as they have their pin"): the night page
 * opens only with the code from a driver's badge, so a driver without their
 * badge or the club's email had no way in from the club's own pages.
 *
 * THE PIN ALONE SAYS WHO THEY ARE. Every racer's PIN is their own - no two
 * racers share one, and a PIN two drivers were given opens neither
 * (readCheckin) - so there is no name to pick and no list of drivers here
 * at all. A wrong PIN is answered the same whoever it was aimed at, so this
 * page cannot tell anybody which names or codes exist.
 *
 * EXACTLY THE CHECK-IN PIN PATH. The PIN goes once, in a POST body, to
 * checkin/list - the same salted slow hash, per-address and club-wide
 * limits and lockouts that check-in and "Your details" use - and only a
 * racer answer is any use: it carries that driver's badge code, which is
 * the night page's credential, handed out only after the PIN has passed.
 * The page then opens the night with the code in the FRAGMENT, never sent
 * to any server, and leaves the pass the PIN earned in this tab's
 * sessionStorage under the night page's own key, so "Your details" there
 * is already signed in. The PIN itself is never kept.
 *
 * WHICH NIGHT. The night page shows the driver's latest night the laptop
 * has filed - tonight's once tonight has racing in it, else the most recent
 * - and their live card for tonight. Nothing here chooses differently.
 *
 * Only while online check-in is open, because that is where the racers' PIN
 * hashes are published; closed, the page says to use their link instead.
 */
const MYNIGHT_JS = `
const box = document.getElementById('mn');
const NIGHT_PASS_KEY = 'hg-night-pass-' + CLUB;

// A driver this phone remembers goes straight to their night (29 Oct 2026,
// relay navigation round 2). replace, so Back does not land here again.
// Not when another driver is being added to this phone (?add=1, 14 Nov
// 2026, driver phone plan item 8): the PIN box, for them.
const ADDING = /[?&]add=1(&|$)/.test(location.search);
const REMEMBERED = ADDING ? '' : meCode();
// The race a "videos are up" alert named (?race=<sid>) goes along, so the
// night opens at it (race video V2; look-back, 14 Nov 2026).
const RACE_ASKED = (/[?&]race=([0-9a-f]{32})(&|$)/.exec(location.search) || [])[1] || '';
// A race or marshal alert (19 Nov 2026, driver phone plan item 9 step 2):
// Me opens at that card - &go=race or &go=duty in the fragment, no code.
const ALERT_GO = typeof HC_ALERT_FROM === 'string'
  ? (HC_ALERT_FROM === 'race' || HC_ALERT_FROM === 'soon' ? '&go=race' : HC_ALERT_FROM === 'marshal' ? '&go=duty' : '') : '';
if (REMEMBERED) {
  const there = '/c/' + encodeURIComponent(CLUB) + '/night' + (RACE_ASKED ? '?race=' + RACE_ASKED : '') + '#d=' + REMEMBERED + ALERT_GO;
  try { location.replace(there); } catch (e) { location.href = there; }
}

function el(tag, cls, text) {
  const e = document.createElement(tag);
  if (cls) e.className = cls;
  if (text !== undefined && text !== null && text !== '') e.textContent = String(text);
  return e;
}

async function post(action, payload) {
  const r = await fetch('/api/v1/c/' + encodeURIComponent(CLUB) + '/checkin/' + action, {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify(payload),
    cache: 'no-store',
  });
  let body = {};
  try { body = await r.json(); } catch (e) { /* an empty answer is still an answer */ }
  return { status: r.status, body: body || {} };
}

function keepPass(v) {
  try { sessionStorage.setItem(NIGHT_PASS_KEY, v); } catch (e) { /* private browsing: Your details asks again */ }
}

function go(url) {
  try { location.assign(url); } catch (e) { location.href = url; }
}

// Every answer in words. One wording for a wrong PIN, whoever it was meant
// for, so the page says nothing about which names or codes are real.
function trouble(a) {
  if (a === null) return 'Could not reach the club. Check your connection and try again.';
  const b = a.body || {};
  const said = typeof b.error === 'string' && b.error.trim() !== '' ? b.error.trim() : '';
  if (a.status === 200 && b.mode === 'staff') return "That is the club's desk PIN, not your own. Use the personal PIN the club sent you.";
  if (a.status === 403) return said || 'That PIN is not right.';
  if (a.status === 409) return 'Signing in with your PIN is switched off at this club just now. Use the link on your check-in badge or in the club\\'s email, or ask at the desk.';
  if (a.status === 429) return said || 'Too many tries. Wait a few minutes and try again.';
  return 'The club could not answer just now. Try again in a minute.';
}

// EMAIL ME A LINK (14 Nov 2026, driver phone plan item 17), only where the
// club has turned it on: the laptop emails the driver their own page's
// link if the address is one of its drivers'. The same answer either way.
function emailLinkBox() {
  const d = document.createElement('details');
  d.className = 'mn-mail';
  const s = document.createElement('summary');
  s.textContent = 'Email me a link to my page';
  d.appendChild(s);
  const label = el('label', 'f', 'The email the club has for you');
  const input = document.createElement('input');
  input.type = 'email';
  input.setAttribute('autocomplete', 'email');
  input.setAttribute('inputmode', 'email');
  input.setAttribute('maxlength', '254');
  label.appendChild(input);
  d.appendChild(label);
  const said = el('p', 'note', '');
  said.setAttribute('role', 'status');
  const send = el('button', 'go quiet', 'Email me the link');
  send.type = 'button';
  send.addEventListener('click', async () => {
    const email = String(input.value || '').trim();
    if (!/^[^\\s@]+@[^\\s@]+\\.[^\\s@]+$/.test(email)) { said.textContent = 'That doesn\\u2019t look like an email address.'; return; }
    send.disabled = true;
    said.textContent = 'Sending\\u2026';
    let a = null;
    try {
      const r = await fetch('/api/v1/c/' + encodeURIComponent(CLUB) + '/signin/email', {
        method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify({ email: email }), cache: 'no-store',
      });
      let b = {};
      try { b = await r.json(); } catch (e) { /* empty */ }
      a = { status: r.status, body: b || {} };
    } catch (e) { a = null; }
    send.disabled = false;
    if (a !== null && a.status === 200) { said.textContent = String(a.body.message || 'If that address is on the club\\u2019s list, a link is on its way.'); input.value = ''; return; }
    // WHY (23 Nov 2026, bug hunt 24): the relay's limit on sign-in links from
    // one connection is ten minutes now; the old words still said an hour.
    if (a !== null && a.status === 429) { said.textContent = 'That\\u2019s a few asks already. Try again in ten minutes, or ask at the desk.'; return; }
    if (a !== null && a.status === 400) { said.textContent = 'That doesn\\u2019t look like an email address.'; return; }
    if (a !== null && a.status === 404) { said.textContent = 'The club isn\\u2019t sending links just now. Ask at the desk.'; return; }
    said.textContent = 'That didn\\u2019t go through just now. Try again in a moment.';
  });
  d.appendChild(send);
  d.appendChild(said);
  return d;
}

function draw(message) {
  box.textContent = '';
  const part = el('div', 'su');
  // Inside Facebook's (or another app's) browser this phone may not keep a
  // sign-in at all (item 16): say so first, with the way out.
  const stuck = typeof inAppHelp === 'function' ? inAppHelp() : null;
  if (stuck) part.appendChild(stuck);
  // A phone that forgot its driver by itself (item 17): say so, and how back.
  if (!ADDING && typeof meForgotten === 'function' && meForgotten()) {
    if (typeof hcCount === 'function') hcCount('storage_forgot');
    part.appendChild(el('p', 'note bad', 'This phone forgot you - browsers clear what a page keeps after a while. Sign in again with your PIN'
      + (document.body.dataset.emailLink === '1' ? ', or have a link emailed to you below.' : ', or use the link on your badge.')
      + ' Adding the club\\u2019s page to your Home Screen keeps you signed in.'));
  }
  part.appendChild(el('p', 'when', ADDING
    ? 'Adding another driver to this phone: type their personal PIN. You can switch between drivers from Signed in at the top of Me.'
    : 'Type the PIN the club emailed you to open your own page on this phone: your races, your report card and, once you are racing, your live card. It doesn\\u2019t check you in - you do that on your page when you\\u2019re at the track.'));

  const label = el('label', 'f', 'Your personal PIN');
  const input = document.createElement('input');
  input.id = 'mnpin';
  input.type = 'password';
  input.setAttribute('inputmode', 'numeric');
  input.setAttribute('autocomplete', 'off');
  input.setAttribute('maxlength', '8');
  label.appendChild(input);
  part.appendChild(label);

  const said = el('p', 'note bad', message || '');
  said.setAttribute('role', 'status');

  const button = el('button', 'go', 'Sign in');
  button.type = 'button';
  button.addEventListener('click', async () => {
    const p = String(input.value || '').trim();
    input.value = '';

    if (!/^[0-9]{4,8}$/.test(p)) {
      said.textContent = 'A personal PIN is 4 to 8 digits.';
      return;
    }

    button.disabled = true;
    said.textContent = 'Checking\u2026';

    let a = null;
    try { a = await post('list', { pin: p }); } catch (e) { a = null; }

    button.disabled = false;
    const b = a === null ? {} : a.body || {};
    const code = b.mode === 'racer' && b.driver && typeof b.driver.id === 'string' && /^[0-9a-f]{20}$/.test(b.driver.id) ? b.driver.id : '';

    if (a !== null && a.status === 200 && code !== '') {
      const pass = typeof b.pass === 'string' ? b.pass : '';
      if (pass !== '') keepPass(pass);
      // Signed in again with the PIN: an earlier sign-out here is over.
      try { sessionStorage.removeItem(ME_OUT_KEY); } catch (e) { /* the badge link clears it too */ }

      // SIGNING IN, NOT CHECKING IN (14 Nov 2026, driver phone plan item
      // 2, replacing 30 Oct's "a correct pin should check you in"). Looking
      // at your own page on a Tuesday, from home, or on a night you're not
      // racing should never put you in the heats. Check-in is its own
      // button on the night, which asks "Are you at the track?" first.
      said.textContent = 'Signed in. Opening your page\u2026';
      go('/c/' + encodeURIComponent(CLUB) + '/night' + (RACE_ASKED ? '?race=' + RACE_ASKED : '') + '#d=' + code);
      return;
    }

    said.textContent = trouble(a);
  });

  part.appendChild(button);
  part.appendChild(said);
  part.appendChild(el('p', 'when', 'No personal PIN? Open your night with the link on your check-in badge or in the club\\'s email - or ask at the timing desk.'));
  if (document.body.dataset.emailLink === '1') part.appendChild(emailLinkBox());
  // The phone's other clubs (item 5).
  const clubs = typeof hcOtherClubs === 'function' ? hcOtherClubs() : null;
  if (clubs) part.appendChild(clubs);
  // WHY (23 Nov 2026, bug hunt 24): the sign-out at the foot of the page went
  // on 7 Nov 2026; these words still sent drivers to the bottom looking for it.
  part.appendChild(el('p', 'when', 'This phone remembers you once your night opens, until you sign out - tap Signed in at the top of your page.'));
  box.appendChild(part);
}

if (REMEMBERED) box.textContent = 'Opening your night\u2026';
else draw('');
`;

export function myNightPage(club: string, clubName: string, context: PageContext = DEFAULT_CONTEXT): string {
  return shell({
    club,
    clubName,
    active: "mynight",
    heading: "My night",
    sub: "See your own races from the timing desk - with your personal PIN.",
    // No link to the check-in page (30 Oct 2026, asked for by Asher). Since
    // 14 Nov 2026 a right PIN here signs the driver in only; checking in is
    // the button on their night (driver phone plan item 2).
    body: '<div id="mn"><p class="note">Loading&hellip;</p></div>',
    script: MYNIGHT_JS,
    noindex: true,
  }, context);
}

// ------------------------------------------------------------------ videos
//
// A race's podium videos page and the club's Videos tab (21 and 26 Oct
// 2026) were here. Both went on 28 Oct 2026, asked for by Asher: "Remove
// the podium videos for downloading from the relay and just have
// locally." The laptop still makes the videos; they stay on it.

// ------------------------------------------------------------------ manage

/**
 * The race-day manager, over the relay.
 *
 * Deliberately not part of PAGES and never wrapped in shell(): this is a
 * staff tool, not a club's public page, and it does not belong in anyone's
 * nav bar. That is one layer, not the real boundary - the manager PIN and
 * the pass it earns are what actually keep this locked, exactly as they do
 * for every manage/... route in server.ts.
 *
 * Everything here waits on a human at the other end: a phone enqueues one
 * op with manage/request and polls manage/response for the laptop's
 * answer, since nothing on this side of the relay can call the app
 * directly. This page only has to keep call()'s contract - a Promise of
 * RaceDayService's own {ok,error?,needsConfirm?,message?,confirmToken?,
 * data?} shape - which is exactly what the already-shipped Wi-Fi manage
 * page was built on. Every tab below is that page's own logic, unchanged;
 * only call() itself, and sign-in, are new.
 *
 * Race control has no place here - a phone on someone else's network is
 * seconds behind whatever the desk sees live, and RaceDayService.Run()
 * already refuses a RaceControl op unless the channel is Wi-Fi. Rather
 * than re-derive which buttons that touches, this page drops the race tab
 * outright and trusts the same caps.raceControl Hello() already reports
 * (always false over the relay) to keep hiding the one further place it
 * matters: the per-round START button on the programme.
 */
const MANAGE_JS = NO_ZOOM_JS + `
const CLUB = document.body.dataset.club;
const esc = (v) => String(v ?? '').replace(/[&<>"']/g, (c) => (
  { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]
));

const PASS_KEY = 'hg-manage-' + CLUB;
function pass() { try { return sessionStorage.getItem(PASS_KEY) || ''; } catch (e) { return ''; } }
function setPass(v) {
  try {
    if (v) sessionStorage.setItem(PASS_KEY, v);
    else sessionStorage.removeItem(PASS_KEY);
  } catch (e) {}
  // The PIN's key goes with the pass: signed out is signed out.
  if (!v) setPinKey('');
}
function signedIn() { return !!pass(); }

function uid() {
  try { if (crypto && crypto.randomUUID) return crypto.randomUUID(); } catch (e) {}
  return 'r' + Date.now().toString(36) + Math.random().toString(36).slice(2);
}

// ---- enrolment: the key this phone signs with -----------------------------
//
// The laptop mints a key, shows it as a QR code at the desk, and the phone
// reads it once. It arrives in the URL's FRAGMENT - "#e=<id>.<key>" - which
// a browser keeps to itself: it is never put in a request line, so the key
// does not reach the relay through a log, a proxy or a Referer header on
// the way in. It is taken out of the address bar the moment it is filed, so
// it is not left sitting in the bar for whoever picks the phone up, nor in
// whatever the next screenshot or shared link catches.
//
// localStorage, not sessionStorage: the pass expires with the tab by
// design, but this is the phone's identity and it is meant to survive being
// put in a pocket. Signing out clears the pass and leaves this alone - the
// phone is still the same phone, it just has to type the PIN again.
//
// A phone that has never scanned a code has no key. It carries on exactly
// as before, which is what a club that has not set this up needs, and the
// laptop refuses it only once that club enrols its first phone.
const KEY_KEY = 'hg-manage-key-' + CLUB;

function enrolment() {
  try {
    const raw = localStorage.getItem(KEY_KEY) || '';
    const dot = raw.indexOf('.');
    if (dot <= 0) return null;
    return { id: raw.slice(0, dot), key: raw.slice(dot + 1) };
  } catch (e) { return null; }
}

function takeEnrolmentFromUrl() {
  var hash = '';
  try { hash = location.hash || ''; } catch (e) { return; }
  var m = /^#e=([0-9a-f]{24})\\.([0-9a-f]{64})$/.exec(hash);
  if (!m) return;
  try { localStorage.setItem(KEY_KEY, m[1] + '.' + m[2]); } catch (e) {}
  // Out of the address bar, without adding a history entry to go back to.
  try { history.replaceState(null, '', location.pathname + location.search); } catch (e) { location.hash = ''; }
}

takeEnrolmentFromUrl();

// ---- the PIN's key: what this phone signs with now --------------------------
//
// The manager signs in with the PIN, and nothing else - no code to scan at
// the desk. From that PIN and the club's salt (which the relay hands back
// with the pass) this page makes a key, the laptop makes the same key from
// its own copy of the PIN, and every request is signed with it. So the
// laptop can tell a request this phone wrote from one the relay made up:
// the relay holds only a slow, salted hash of the PIN, made with a
// different recipe, never this key.
//
// PBKDF2 at the laptop's own count (PinKdf.Iterations) - a fraction of a
// second on a phone, once per sign-in. Kept in sessionStorage beside the
// pass and cleared with it; the PIN itself is never kept at all.
const PIN_KEY_KEY = 'hg-manage-pinkey-' + CLUB;
const ID_KEY = 'hg-manage-id-' + CLUB;
const PIN_KDF_ROUNDS = 100000;

function pinKey() { try { return sessionStorage.getItem(PIN_KEY_KEY) || ''; } catch (e) { return ''; } }
function setPinKey(v) {
  try {
    if (v) sessionStorage.setItem(PIN_KEY_KEY, v);
    else sessionStorage.removeItem(PIN_KEY_KEY);
  } catch (e) {}
}

// What this phone calls itself in a signature - a label for the laptop's
// log, not a credential: the key is what proves anything. Made once and
// kept, like the old enrolment was.
function phoneId() {
  try {
    var id = localStorage.getItem(ID_KEY) || '';
    if (/^[0-9a-f]{24}$/.test(id)) return id;
    var bytes = new Uint8Array(12);
    crypto.getRandomValues(bytes);
    id = hexOf(bytes);
    localStorage.setItem(ID_KEY, id);
    return id;
  } catch (e) { return '000000000000000000000000'; }
}

function derivePinKey(pin, salt) {
  var enc = new TextEncoder();
  return crypto.subtle
    .importKey('raw', enc.encode(pin), 'PBKDF2', false, ['deriveBits'])
    .then(function (k) {
      return crypto.subtle.deriveBits(
        { name: 'PBKDF2', hash: 'SHA-256', salt: enc.encode('hg-manage-key2|' + CLUB + '|' + salt), iterations: PIN_KDF_ROUNDS },
        k, 256);
    })
    .then(hexOf);
}

function hexOf(buffer) {
  var out = '';
  var view = new Uint8Array(buffer);
  for (var i = 0; i < view.length; i++) out += view[i].toString(16).padStart(2, '0');
  return out;
}

function keyBytes(hex) {
  var out = new Uint8Array(hex.length / 2);
  for (var i = 0; i < out.length; i++) out[i] = parseInt(hex.substr(i * 2, 2), 16);
  return out;
}

// HMAC-SHA256 over the same text the laptop rebuilds: a scheme tag, the
// club, this device, the request id, the moment, and the exact payload
// text - newline separated, so a signature made for one club or one
// request can never be lifted onto another. WebCrypto needs a secure
// context, which every https relay page is.
function sign(deviceId, key, reqId, sentAt, payload, scheme) {
  var text = [scheme || 'hg-manage-mac1', CLUB, deviceId, reqId, sentAt, payload].join('\\n');
  return crypto.subtle
    .importKey('raw', keyBytes(key), { name: 'HMAC', hash: 'SHA-256' }, false, ['sign'])
    .then(function (k) { return crypto.subtle.sign('HMAC', k, new TextEncoder().encode(text)); })
    .then(hexOf);
}

// The toast (see .msg). Good news clears itself after four seconds; an
// error stays until the manager's next tap - see the listener on #app below
// - or a change of tab, which clears either. It used to stay up for good,
// still saying "Checked in." on Program and Results.
const msgBox = document.getElementById('msg');
let msgTimer = 0;
function say(text, good) {
  clearTimeout(msgTimer);
  msgBox.textContent = text || '';
  msgBox.className = 'msg ' + (good ? 'good' : 'bad');
  msgBox.hidden = !text;
  if (text && good) msgTimer = setTimeout(() => say('', true), 4000);
}

async function api(path, body) {
  try {
    const r = await fetch('/api/v1/c/' + encodeURIComponent(CLUB) + '/manage/' + path, {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify(body || {}),
      cache: 'no-store',
    });
    let data = {};
    try { data = await r.json(); } catch (e) { /* an empty answer is still an answer */ }
    data._status = r.status;
    return data;
  } catch (e) {
    return { ok: false, _status: 0, error: 'Connection lost' };
  }
}

// ---- sign-in --------------------------------------------------------------

function showSignIn(message) {
  setPass('');
  document.body.classList.add('signin');
  document.getElementById('app').style.display = 'none';
  document.getElementById('signinForm').style.display = 'block';
  document.getElementById('btnSignOut').style.display = 'none';
  say(message || '', false);
  const box = document.getElementById('pin');
  box.value = '';
  box.focus();
}

function showApp() {
  document.body.classList.remove('signin');
  document.getElementById('signinForm').style.display = 'none';
  document.getElementById('app').style.display = 'block';
  document.getElementById('btnSignOut').style.display = '';
}

function poll(load, everyMs) {
  load();
  setInterval(() => { if (!document.hidden) load(); }, everyMs);
  document.addEventListener('visibilitychange', () => { if (!document.hidden) load(); });
}

let polling = false;
let ticking = null;
function afterSignIn() {
  showApp();
  if (!polling) {
    polling = true;
    // Twenty seconds, not the Wi-Fi page's four: every tick is a relay
    // round trip now, not a call across the same room, and a manager
    // working at a human's pace is nowhere near manageTraffic's budget
    // even at this slower pace.
    //
    // One background refresh at a time. Each call() can wait up to ninety
    // seconds for the laptop, so a tick that started a new one regardless
    // piled up a chain every twenty seconds while the laptop was away -
    // nine at once, hundreds of polls a minute - until manageTraffic
    // answered 429 to everything, the manager's own taps included.
    poll(() => {
      if (!signedIn() || ticking) return;
      ticking = Promise.all([loadHello(), refreshActive()]).finally(() => { ticking = null; });
    }, 20000);
  } else {
    loadHello();
    refreshActive();
  }
}

document.getElementById('signinForm').addEventListener('submit', (e) => {
  e.preventDefault();
  const box = document.getElementById('pin');
  const pin = box.value.trim();
  if (!pin) return;
  say('Signing in\\u2026', true);
  api('signin', { pin }).then((d) => {
    // Emptied whatever the answer - a wrong PIN, a manager switched off or
    // not open, or a sign-in that worked. It used to stay in the box after
    // a refusal, for anyone who picked the phone up to read.
    box.value = '';
    if (!d.ok) { say(d.error || 'That PIN is not right.', false); return; }
    // No salt: a laptop from before PIN signing, which signs nothing - the
    // pass alone, as it always was.
    const keyed = /^[0-9a-f]{64}$/.test(d.salt || '')
      ? derivePinKey(pin, d.salt).catch(function () { return ''; })
      : Promise.resolve('');
    return keyed.then(function (key) {
      if (d.salt && !key) { say('This phone could not make its signing key. Reload the page and sign in again.', false); return; }
      setPass(d.pass);
      setPinKey(key);
      say('', true);
      afterSignIn();
    });
  });
});
document.getElementById('btnSignOut').addEventListener('click', () => showSignIn(''));

// ---- the tunnel: enqueue a request, then poll for its answer --------------

function awaitAnswer(reqId, deadline) {
  return api('response', { pass: pass(), reqId }).then((d) => {
    if (d._status === 403) { showSignIn('Signed out - sign in again.'); return { ok: false, error: 'Signed out' }; }
    if (d.ok && d.ready) return d.response;
    if (Date.now() > deadline) return { ok: false, error: 'The laptop did not answer in time.' };
    // Backs off when the relay says it is busy: asking again at the same
    // pace only keeps the limit spent, and the manager's next tap with it.
    const wait = d._status === 429 ? 6000 : 1500;
    return new Promise((resolve) => {
      setTimeout(() => resolve(awaitAnswer(reqId, deadline)), wait);
    });
  });
}

function call(op, args, confirmToken) {
  if (!pass()) { showSignIn(''); return Promise.resolve({ ok: false, error: 'Sign in first.' }); }
  const reqId = uid();

  // The exact text this phone vouches for, and the exact text the laptop
  // will run. Built here rather than left to the relay's own rebuild of it,
  // because a signature over bytes that are not the bytes being executed
  // says nothing about what is about to happen. confirm is put in only when
  // there is one, so the signed payload is the same shape the laptop has
  // always been handed.
  const payloadObj = { op: op, args: args || {} };
  if (confirmToken) payloadObj.confirm = confirmToken;
  const payload = JSON.stringify(payloadObj);
  const sentAt = new Date().toISOString();
  const key = pinKey();
  const mine = key ? null : enrolment();
  const id = key ? phoneId() : '';

  // The PIN's key when there is one - every sign-in against a current
  // laptop makes one. A key scanned from a QR code before PIN signing is
  // still used for a laptop that has not been updated yet, and with
  // neither the request goes unsigned, which only such a laptop accepts.
  const proof = key
    ? sign(id, key, reqId, sentAt, payload, 'hg-manage-mac2').then(function (mac) {
        return { payload: payload, deviceId: id, sentAt: sentAt, mac: mac };
      }).catch(function () { return null; })
    : mine
    ? sign(mine.id, mine.key, reqId, sentAt, payload).then(function (mac) {
        return { payload: payload, deviceId: mine.id, sentAt: sentAt, mac: mac };
      }).catch(function () { return null; })
    : Promise.resolve({});

  return proof.then(function (signed) {
    // Refused here rather than sent unsigned. Unsigned, the laptop would
    // refuse it a poll later with a message about a phone that is not
    // enrolled, which is not what went wrong.
    if (signed === null) return { _local: true, ok: false, error: 'This phone could not sign the request. Reload the page and try again.' };
    const sending = { pass: pass(), reqId, op, args: args || {}, confirm: confirmToken || null };
    for (const k in signed) sending[k] = signed[k];
    return api('request', sending);
  }).then((d) => {
    if (d._local) return { ok: false, error: d.error };
    if (d._status === 403) { showSignIn('Signed out - sign in again.'); return { ok: false, error: 'Signed out' }; }
    if (d._status === 429 || d._status === 503) return { ok: false, error: d.error || 'Busy - try again in a moment.' };
    if (!d.ok) return { ok: false, error: d.error || 'Failed' };
    return awaitAnswer(reqId, Date.now() + 90000);
  });
}

// The shared two-step confirm flow every Change/RaceControl op uses (see
// raceday-protocol.md section 3): call once, and if the laptop asks a
// question, show it with confirm() and call again with the token it gave.
// A transport never needs to know in advance which ops ask - and args is
// reused untouched on the second call, since the laptop binds the token to
// the exact arguments it was asked about.
function doOp(op, args, onDone) {
  call(op, args).then((d) => { handleOpResult(op, args, d, onDone); });
}
function handleOpResult(op, args, d, onDone) {
  if (d.needsConfirm) {
    if (confirm(d.message || 'Are you sure?')) {
      call(op, args, d.confirmToken).then((d2) => { finishOp(d2, onDone); });
    }
    return;
  }
  finishOp(d, onDone);
}
function finishOp(d, onDone) {
  if (d.ok) {
    say(d.message || 'Done', true);
    if (onDone) onDone(d);
    return;
  }
  // A sign-out already said its own piece; no need to follow it with a
  // second, less helpful message.
  if (signedIn()) say(d.error || 'Failed', false);
}
function fieldBusy() {
  const a = document.activeElement;
  return !!(a && /^(INPUT|TEXTAREA|SELECT)$/.test(a.tagName));
}

// ---- tabs -------------------------------------------------------------------

const TABS = ['today', 'entries', 'program', 'results'];
let active = 'today';
const caps = { raceControl: false, allowResultEditing: false };

function showTab(name) {
  say('', true);
  active = name;
  TABS.forEach((t) => {
    const page = document.getElementById('tab-' + t);
    const nav = document.getElementById('nav-' + t);
    if (page) page.style.display = (t === name) ? 'block' : 'none';
    if (nav) nav.className = 'navbtn' + (t === name ? ' on' : '');
  });
  // Opening Today reads the allowances afresh; the poll's own reads of
  // them (refreshActive) are held to one a minute.
  if (name === 'today') refreshUsage(true);
  refreshActive();
}
function refreshActive() {
  if (fieldBusy()) return Promise.resolve();
  if (active === 'today') return Promise.all([refreshToday(), refreshUsage(false)]);
  if (active === 'entries') return refreshEntries();
  if (active === 'program') return refreshProgram();
  if (active === 'results') return refreshResults();
  return Promise.resolve();
}
document.querySelectorAll('.navbtn').forEach((btn) => {
  btn.addEventListener('click', () => showTab(btn.getAttribute('data-tab')));
});
// The manager's next tap clears whatever the last action said, error or
// not. Capture, so it runs before that tap's own handler has its say.
document.getElementById('app').addEventListener('click', () => say('', true), true);

function loadHello() {
  return call('hello', {}).then((d) => {
    if (!d.ok) { if (signedIn()) say(d.error || 'Could not reach the laptop', false); return d; }
    caps.raceControl = !!d.data.raceControl;
    caps.allowResultEditing = !!d.data.allowResultEditing;
    return d;
  });
}

// ---- Today ------------------------------------------------------------------
// Shape (RaceDayOpsToday.TodaySummary): { raceDay, classes:[{name,drivers,
// checkedIn}], counts:{drivers,checkedIn,rounds,recorded}, race:{...},
// nextStep:{headline,detail,...}, undo, undoCount, busy }.
function refreshToday() {
  return call('today.summary', {}).then((d) => {
    if (!d.ok) { if (signedIn()) say(d.error || 'Failed', false); return; }
    renderToday(d.data);
  });
}
function renderToday(d) {
  const box = document.getElementById('todayBody');
  const day = d.raceDay;
  const rows = [];

  rows.push('<div class="kv"><span class="lbl">Race day</span><b>' + esc(day ? day.name : 'None open') + '</b></div>');
  rows.push('<div class="kv"><span class="lbl">Classes racing</span><b>'
    + esc(((day && day.classNames) || []).join(', ') || 'None') + '</b></div>');

  // Every figure goes through esc() on its way into the page, not just the
  // names: the laptop sends numbers, but a string arriving where a number
  // was expected would otherwise be markup - and += with one in it builds a
  // string, not a sum.
  let checkedIn = 0, entered = 0;
  const perClass = [];
  (d.classes || []).forEach((c) => {
    checkedIn += Number(c.checkedIn) || 0;
    entered += Number(c.drivers) || 0;
    perClass.push(c.name + ' ' + c.checkedIn + '/' + c.drivers);
  });
  rows.push('<div class="kv"><span class="lbl">Checked in</span><b>' + esc(checkedIn) + ' / ' + esc(entered) + '</b></div>');
  if (perClass.length > 1) {
    rows.push('<div class="sub">' + esc(perClass.join(', ')) + '</div>');
  }

  const counts = d.counts || {};
  rows.push('<div class="kv"><span class="lbl">Rounds recorded</span><b>' + esc(counts.recorded || 0) + ' / ' + esc(counts.rounds || 0) + '</b></div>');
  rows.push('<div class="kv"><span class="lbl">Laptop</span><b>' + (d.busy ? 'Busy with a question' : 'Ready') + '</b></div>');

  if (d.nextStep && (d.nextStep.headline || d.nextStep.detail)) {
    rows.push('<div class="banner"><b>' + esc(d.nextStep.headline || '') + '</b>'
      + (d.nextStep.detail ? '<br>' + esc(d.nextStep.detail) : '') + '</div>');
  }

  box.innerHTML = rows.join('');

  // Only how many: what each change was is the laptop's own wording, which
  // can name a transponder in full, so the laptop keeps it off the relay
  // (RaceDayService.UndoListFor). A laptop from before undoCount sends the
  // list, which is counted instead. One that sends undoCount puts a single
  // line saying how many in undo, for a relay page from before this one,
  // so undoCount wins here and the count is not said twice.
  const undoBox = document.getElementById('undoList');
  const waiting = typeof d.undoCount === 'number' ? d.undoCount : (d.undo || []).length;
  undoBox.textContent = waiting
    ? (waiting === 1 ? '1 change' : waiting + ' changes') + ' can be undone on the laptop.'
    : 'Nothing to undo.';
}
document.getElementById('btnNewDay').addEventListener('click', () => {
  const name = prompt("Name for the new race day (blank = today's date):", '');
  if (name === null) return;
  doOp('day.create', { name }, refreshToday);
});
document.getElementById('btnBuildQualifying').addEventListener('click', () => {
  doOp('program.buildQualifying', {}, () => { refreshToday(); if (active === 'program') refreshProgram(); });
});

// ---- This month: the club's allowances ---------------------------------------
// Straight from the relay (manage/usage), not down the tunnel: it is the
// relay that counts commentary lines and HeatCaller voice characters, so
// this shows even while the laptop is away. Asked when the Today tab opens
// and, in the twenty-second poll, at most once a minute. Asking for more
// only records the ask on the relay - which sends no email - so the
// support address is offered beside it, prefilled.
const USAGE_METERS = [
  { key: 'commentary', name: 'AI commentary', unit: 'lines' },
  { key: 'voice', name: 'HeatCaller voice', unit: 'characters' },
];
const SUPPORT_EMAIL = 'support@heatcaller.com';
let usageAt = 0;
let usageData = null;
const usageSaid = {};

function refreshUsage(force) {
  if (!signedIn()) return Promise.resolve();
  if (!force && Date.now() - usageAt < 60000) return Promise.resolve();
  usageAt = Date.now();
  return api('usage', { pass: pass() }).then((d) => {
    if (d._status === 403) { showSignIn('Signed out - sign in again.'); return; }
    // Anything else that is not an answer - a relay from before this, a
    // busy minute - leaves the block as it was rather than saying so.
    if (!d.ok) return;
    usageData = d;
    renderUsage();
  });
}

function groupedNumber(n) {
  try { return Number(n).toLocaleString('en-US'); } catch (e) { return String(n); }
}

function resetDay(iso) {
  const when = new Date(String(iso || ''));
  if (isNaN(when.getTime())) return '';
  // UTC, as the relay counts: the first of the month there is still the
  // last of the month in the evening across the Atlantic.
  try { return when.toLocaleDateString('en-GB', { day: 'numeric', month: 'short', timeZone: 'UTC' }); }
  catch (e) { return when.toISOString().slice(0, 10); }
}

function renderUsage() {
  const box = document.getElementById('usageBox');
  const body = document.getElementById('usageBody');
  const d = usageData || {};
  const asks = Array.isArray(d.requests) ? d.requests : [];
  const rows = [];

  USAGE_METERS.forEach((meter) => {
    const m = d[meter.key];
    if (!m || m.enabled !== true) return;
    const used = Math.max(0, Number(m.used) || 0);
    const allowance = Math.max(0, Number(m.allowance) || 0);
    const pct = allowance > 0 ? Math.floor((used * 100) / allowance) : 0;
    const level = allowance > 0 && used >= allowance ? ' spent' : pct >= 80 ? ' watch' : '';
    const width = Math.min(100, pct);
    const open = asks.some((r) => r && r.meter === meter.key && r.status === 'open');
    const day = resetDay(m.resetsAt);
    const subject = 'Top-up request for ' + CLUB + ': ' + meter.name;
    const mailBody = groupedNumber(used) + ' of ' + groupedNumber(allowance) + ' ' + meter.unit + ' used this month.';
    const mail = 'mailto:' + SUPPORT_EMAIL + '?subject=' + encodeURIComponent(subject) + '&body=' + encodeURIComponent(mailBody);

    rows.push('<div class="meter">'
      + '<div class="kv"><span class="lbl">' + esc(meter.name) + '</span><b>'
      + esc(groupedNumber(used)) + ' of ' + esc(groupedNumber(allowance)) + ' ' + esc(meter.unit) + ' (' + esc(pct) + '%)</b></div>'
      + '<div class="bar' + level + '"><i style="width:' + esc(width) + '%"></i></div>'
      + (day ? '<div class="note">Starts again ' + esc(day) + '</div>' : '')
      + '<div class="rowActions">'
      + (open
        ? '<span class="note">' + esc(usageSaid[meter.key] || 'Already asked this month.') + '</span>'
        : '<button class="btn small" type="button" data-ask="' + esc(meter.key) + '">Ask for More</button>')
      + '<a class="note" href="' + esc(mail) + '">Email ' + esc(SUPPORT_EMAIL) + '</a>'
      + '</div></div>');
  });

  box.style.display = rows.length ? 'block' : 'none';
  body.innerHTML = rows.join('');
}
// One listener for every Ask for More button, however often they are drawn.
document.getElementById('usageBody').addEventListener('click', (e) => {
  const btn = e.target && e.target.closest ? e.target.closest('button[data-ask]') : null;
  if (btn && !btn.disabled) askForMore(btn.getAttribute('data-ask'), btn);
});

function askForMore(meter, btn) {
  // A request can't be taken back, so a stray tap on a phone in a pocket
  // asks first - as the laptop's Ask for More... does.
  const about = USAGE_METERS.find((m) => m.key === meter);
  if (!confirm('Ask for more ' + (about ? about.name + ' ' + about.unit : 'of this allowance') + ' this month?')) return;
  if (btn) btn.disabled = true;
  api('topup-request', { pass: pass(), meter: meter, note: '' }).then((d) => {
    if (d._status === 403) { showSignIn('Signed out - sign in again.'); return; }
    if (!d.ok) {
      if (btn) btn.disabled = false;
      say(d.error || 'Could not ask just now - email support instead.', false);
      return;
    }
    // The relay only notes the request - it sends no email - so the
    // email link beside it is what reaches support sooner.
    usageSaid[meter] = d.already ? 'Already asked this month.' : 'Asked - noted on the relay. Email support too if it is urgent.';
    // Shown at once from the answer, then read again for the rest.
    if (usageData && d.request) {
      usageData.requests = [d.request].concat((usageData.requests || []).filter((r) => r && r.id !== d.request.id));
    }
    renderUsage();
    refreshUsage(true);
  });
}

// ---- Entries ----------------------------------------------------------------
let entriesData = [];
// Every search is a request down the tunnel and a poll for its answer, so
// one per keystroke was a dozen of each for a name - enough to run into
// manageTraffic's limit - and whichever answer came back LAST was drawn,
// often not the newest search. A pause first, and only the newest drawn.
let entriesAsked = 0;
let entriesTimer = 0;
function refreshEntries() {
  const mine = ++entriesAsked;
  const q = document.getElementById('entrySearch').value.trim();
  return call('drivers.search', { query: q, limit: 200 }).then((d) => {
    if (!d.ok) { if (signedIn()) say(d.error || 'Failed', false); return; }
    if (mine !== entriesAsked) return;
    entriesData = d.data.drivers || [];
    renderEntries();
  });
}
function renderEntries() {
  const list = document.getElementById('entryList');
  list.innerHTML = '';
  if (!entriesData.length) {
    list.innerHTML = '<div class="empty">No drivers match.</div>';
    return;
  }
  entriesData.forEach((row) => {
    const el = document.createElement('button');
    el.type = 'button';
    el.className = 'row' + (row.checkedIn ? ' on' : '');
    el.innerHTML =
      '<span class="lt"><span class="nm">' + esc(row.name) + '</span>' +
      '<span class="cl">' + esc(row.className || 'No class') + (row.car ? ' \\u2022 ' + esc(row.car) : '') + '</span></span>' +
      '<span class="chip">' + (row.checkedIn ? 'HERE' : 'TAP') + '</span>';
    el.addEventListener('click', () => toggleCheckIn(row));
    list.appendChild(el);
    addPackLine(list, row);
  });
}
// The pack in the driver's car - what each race they run is recorded on.
// Only for a driver with packs to choose from (theirs or the club's):
// driver.setPack, as Use This One on Driver Hub does.
function addPackLine(list, row) {
  const packs = row.packs || [];
  if (!packs.length) return;
  const line = document.createElement('div');
  line.className = 'packline';
  const caption = document.createElement('span');
  caption.textContent = 'Pack in the car';
  const sel = document.createElement('select');
  const opts = ['<option value="">None</option>'];
  packs.forEach((p) => {
    opts.push('<option value="' + esc(p.id) + '"' + (p.id === row.packId ? ' selected' : '') + '>' +
      esc(p.label) + (p.club ? ' (club)' : '') + '</option>');
  });
  sel.innerHTML = opts.join('');
  sel.value = row.packId || '';
  sel.addEventListener('change', () => {
    // doOp, less its confirm (this op never asks), so that a refusal puts
    // the list back on the pack that is really in the car.
    const args = { driverId: row.id, packId: sel.value };
    call('driver.setPack', args).then((d) => {
      handleOpResult('driver.setPack', args, d, refreshEntries);
      if (!d.ok) sel.value = row.packId || '';
    });
  });
  line.appendChild(caption);
  line.appendChild(sel);
  list.appendChild(line);
}
function toggleCheckIn(row) {
  doOp('checkin.set', { driverId: row.id, checkedIn: !row.checkedIn }, refreshEntries);
}
document.getElementById('entrySearch').addEventListener('input', () => {
  clearTimeout(entriesTimer);
  entriesTimer = setTimeout(refreshEntries, 400);
});
document.getElementById('btnAddDriver').addEventListener('click', () => {
  const transponder = prompt('Transponder number:');
  if (!transponder) return;
  const name = prompt('Driver name (optional):', '') || '';
  const className = prompt('Class (optional):', '') || '';
  doOp('driver.add', { transponder, name, className }, refreshEntries);
});

// ---- Program ----------------------------------------------------------------
// Shape (RaceDayOpsProgram): program.list -> {classes:[string], rounds:[
// RoundRow]}; RoundRow has {id,label,className,drivers,status}. program.heat
// -> {round: RoundRow, locked, drivers:[in-heat], available:[not yet in]}.
let programRounds = [];
let programClasses = [];
function refreshProgram() {
  return call('program.list', {}).then((d) => {
    if (!d.ok) { if (signedIn()) say(d.error || 'Failed', false); return; }
    programRounds = d.data.rounds || [];
    programClasses = d.data.classes || [];
    renderClassPicker();
    renderProgram();
  });
}
function renderClassPicker() {
  const sel = document.getElementById('selClass');
  const current = sel.value;
  sel.innerHTML = '';
  programClasses.forEach((name) => {
    const opt = document.createElement('option');
    opt.value = name; opt.textContent = name;
    sel.appendChild(opt);
  });
  if (programClasses.indexOf(current) >= 0) sel.value = current;
}
function statusWord(r) {
  if (r.status === 'onTrack') return 'ON TRACK';
  if (r.status === 'next') return 'NEXT';
  if (r.status === 'recorded') return 'DONE';
  return 'SCHEDULED';
}
function renderProgram() {
  const list = document.getElementById('programList');
  list.innerHTML = '';
  if (!programRounds.length) {
    list.innerHTML = '<div class="empty">Nothing on the program yet.</div>';
    return;
  }
  programRounds.forEach((r) => {
    const el = document.createElement('div');
    el.className = 'row roundRow';

    const left = document.createElement('span'); left.className = 'lt';
    const nm = document.createElement('span'); nm.className = 'nm'; nm.textContent = r.label;
    const cl = document.createElement('span'); cl.className = 'cl';
    cl.textContent = r.className + ' \\u2022 ' + r.drivers + ' driver' + (r.drivers === 1 ? '' : 's');
    left.appendChild(nm); left.appendChild(cl);
    el.appendChild(left);

    const right = document.createElement('span'); right.className = 'rt';

    // caps.raceControl is always false over the relay (Hello() only ever
    // reports it true on the Wi-Fi channel), so this never shows here -
    // with no need to separately track which buttons count as race control.
    if (caps.raceControl && (r.status === 'scheduled' || r.status === 'next')) {
      const startBtn = document.createElement('button');
      startBtn.type = 'button';
      startBtn.className = 'chip go'; startBtn.textContent = 'START';
      startBtn.addEventListener('click', (ev) => {
        ev.stopPropagation();
        doOp('race.startRound', { roundId: r.id }, () => { refreshProgram(); });
      });
      right.appendChild(startBtn);
    }

    const chip = document.createElement('span');
    chip.className = 'chip status-' + r.status;
    chip.textContent = statusWord(r);
    right.appendChild(chip);

    el.appendChild(right);
    el.addEventListener('click', () => openHeat(r.id));
    list.appendChild(el);
  });
}
function openHeat(roundId) {
  call('program.heat', { roundId }).then((d) => {
    if (!d.ok) { if (signedIn()) say(d.error || 'Failed', false); return; }
    renderHeat(d.data);
  });
}
function driverLine(entry, extra) {
  const row = document.createElement('div'); row.className = 'row static';
  const left = document.createElement('span'); left.className = 'lt';
  const nm = document.createElement('span'); nm.className = 'nm'; nm.textContent = entry.name;
  const cl = document.createElement('span'); cl.className = 'cl';
  cl.textContent = entry.checkedIn ? 'checked in' : 'not checked in';
  left.appendChild(nm); left.appendChild(cl);
  row.appendChild(left);
  if (extra) row.appendChild(extra);
  return row;
}
function renderHeat(d) {
  const box = document.getElementById('heatDetail');
  box.innerHTML = '';

  const h3 = document.createElement('h3');
  h3.textContent = d.round.label + ' \\u2014 ' + d.round.className;
  box.appendChild(h3);

  if (d.locked) {
    const lockedNote = document.createElement('div');
    lockedNote.className = 'sub';
    lockedNote.textContent = 'This round has been run, so its drivers are locked.';
    box.appendChild(lockedNote);
  }

  (d.drivers || []).forEach((entry) => {
    let btn = null;
    if (!d.locked) {
      btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'chip'; btn.textContent = 'Remove';
      btn.addEventListener('click', () => {
        doOp('program.moveDriver', { driverId: entry.id, fromRoundId: d.round.id },
          () => { openHeat(d.round.id); refreshProgram(); });
      });
    }
    box.appendChild(driverLine(entry, btn));
  });

  if (!(d.drivers || []).length) {
    const noneRow = document.createElement('div'); noneRow.className = 'empty';
    noneRow.textContent = 'Nobody is in this heat yet.';
    box.appendChild(noneRow);
  }

  if (!d.locked && (d.available || []).length) {
    const h4 = document.createElement('h4'); h4.textContent = 'Add to this heat';
    box.appendChild(h4);

    d.available.forEach((entry) => {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'chip go'; btn.textContent = 'Add';
      btn.addEventListener('click', () => {
        doOp('program.moveDriver', { driverId: entry.id, toRoundId: d.round.id },
          () => { openHeat(d.round.id); refreshProgram(); });
      });
      box.appendChild(driverLine(entry, btn));
    });
  }

  const actions = document.createElement('div'); actions.className = 'rowActions';

  const btnDelete = document.createElement('button');
  btnDelete.type = 'button';
  btnDelete.className = 'btn small danger'; btnDelete.textContent = 'Delete round';
  btnDelete.addEventListener('click', () => deleteRound(d.round.id));
  actions.appendChild(btnDelete);

  const btnReorder = document.createElement('button');
  btnReorder.type = 'button';
  btnReorder.className = 'btn small'; btnReorder.textContent = 'Reorder\\u2026';
  btnReorder.addEventListener('click', () => showReorderPicker(d.round.id));
  actions.appendChild(btnReorder);

  box.appendChild(actions);
  box.style.display = 'block';
}
function deleteRound(roundId) {
  doOp('program.deleteRound', { roundId }, () => {
    document.getElementById('heatDetail').style.display = 'none';
    refreshProgram();
  });
}
function showReorderPicker(roundId) {
  const round = programRounds.find((r) => r.id === roundId);
  if (!round) return;

  const others = programRounds.filter((r) => r.className === round.className && r.id !== roundId);

  const wrap = document.createElement('div'); wrap.className = 'rowActions';
  const sel = document.createElement('select');

  const optEnd = document.createElement('option');
  optEnd.value = ''; optEnd.textContent = 'End of the program';
  sel.appendChild(optEnd);

  others.forEach((r) => {
    const opt = document.createElement('option');
    opt.value = r.id; opt.textContent = 'Before ' + r.label;
    sel.appendChild(opt);
  });

  const go = document.createElement('button');
  go.type = 'button';
  go.className = 'btn small'; go.textContent = 'Move here';
  go.addEventListener('click', () => {
    doOp('program.moveRound', { roundId, beforeRoundId: sel.value || null }, () => {
      document.getElementById('heatDetail').style.display = 'none';
      refreshProgram();
    });
  });

  wrap.appendChild(sel);
  wrap.appendChild(go);
  document.getElementById('heatDetail').appendChild(wrap);
}
document.getElementById('btnSeedMains').addEventListener('click', () => {
  const className = document.getElementById('selClass').value;
  if (!className) { say('No class to seed mains for', false); return; }
  doOp('program.seedMains', { className }, refreshProgram);
});
document.getElementById('btnBumpUps').addEventListener('click', () => {
  const className = document.getElementById('selClass').value;
  if (!className) { say('No class to bump up', false); return; }
  doOp('program.bumpUps', { className }, refreshProgram);
});

// ---- Results ----------------------------------------------------------------
// results.list -> {sessions:[SessionRow]}; SessionRow has {id,label,
// roundLabel,className,corrected,winner}. results.get -> {results:[ResultRow],
// canEdit}; ResultRow has {position,id,name,laps,outcome,addedLaps}.
let resultsData = [];
function refreshResults() {
  const todayOnly = document.getElementById('resultsTodayOnly').checked;
  return call('results.list', { todayOnly, limit: 50 }).then((d) => {
    if (!d.ok) { if (signedIn()) say(d.error || 'Failed', false); return; }
    resultsData = d.data.sessions || [];
    renderResults();
  });
}
function renderResults() {
  const list = document.getElementById('resultsList');
  list.innerHTML = '';
  if (!resultsData.length) {
    list.innerHTML = '<div class="empty">No results yet.</div>';
    return;
  }
  resultsData.forEach((s) => {
    const el = document.createElement('button');
    el.type = 'button';
    el.className = 'row';
    el.innerHTML =
      '<span class="lt"><span class="nm">' + esc(s.label || s.roundLabel || 'Race') + '</span>' +
      '<span class="cl">' + esc(s.className || '') + (s.corrected ? ' \\u2022 corrected' : '') + '</span></span>' +
      (s.winner ? '<span class="winner"><span class="lbl">Winner</span><span class="who">' + esc(s.winner) + '</span></span>' : '');
    el.addEventListener('click', () => openResult(s.id));
    list.appendChild(el);
  });
}
let currentResult = null;
function openResult(sessionId) {
  call('results.get', { sessionId }).then((d) => {
    if (!d.ok) { if (signedIn()) say(d.error || 'Failed', false); return; }
    currentResult = { id: sessionId, canEdit: d.data.canEdit, rows: d.data.results };
    renderResultDetail(d.data);
  });
}
function renderResultDetail(d) {
  const box = document.getElementById('resultDetail');
  box.innerHTML = '';

  const h3 = document.createElement('h3'); h3.textContent = 'Result';
  box.appendChild(h3);

  (d.results || []).forEach((r) => {
    const row = document.createElement('div'); row.className = 'kv';
    const left = document.createElement('span');
    left.textContent = 'P' + r.position + ' ' + r.name;
    const right = document.createElement('b');
    right.textContent = r.laps + ' laps' + (r.outcome ? ' \\u2022 ' + r.outcome : '');
    row.appendChild(left); row.appendChild(right);
    box.appendChild(row);
  });

  const actions = document.createElement('div'); actions.className = 'rowActions';

  const btnPublish = document.createElement('button');
  btnPublish.type = 'button';
  btnPublish.className = 'btn small'; btnPublish.textContent = 'Publish again';
  btnPublish.addEventListener('click', publishResult);
  actions.appendChild(btnPublish);

  if (d.canEdit) {
    const btnEdit = document.createElement('button');
    btnEdit.type = 'button';
    btnEdit.className = 'btn small'; btnEdit.textContent = 'Edit result\\u2026';
    btnEdit.addEventListener('click', openEditResult);
    actions.appendChild(btnEdit);
  }

  box.appendChild(actions);
  box.style.display = 'block';
}
function publishResult() {
  if (!currentResult) return;
  doOp('results.publish', { sessionId: currentResult.id });
}
function openEditResult() {
  if (!currentResult) return;
  const reason = prompt('Reason for the correction (required):', '');
  if (!reason) return;
  const changes = [];
  for (let i = 0; i < currentResult.rows.length; i++) {
    const r = currentResult.rows[i];
    // A total, as the laptop takes it (ResultAdjust). This used to call 0
    // no change, and a 1 typed for one more lap was read as the one lap
    // the driver already had.
    //
    // A whole number only, asked again until it is one: parseInt read
    // "two" or a slip of the thumb as 0 and quietly took every added lap
    // away. Negative is allowed - laps taken off, as the laptop's own
    // editor takes them.
    let addedLaps = null;
    for (;;) {
      const typed = prompt('Total laps added for ' + r.name + ' (now ' + (r.addedLaps || 0) + '; 0 = none):', String(r.addedLaps || 0));
      if (typed === null) return;
      if (/^\\s*-?[0-9]{1,4}\\s*$/.test(typed)) { addedLaps = parseInt(typed, 10); break; }
      alert('"' + typed + '" is not a whole number of laps. Type a number such as 0, 1 or -1.');
    }
    const outcome = prompt('Outcome for ' + r.name + ' (blank = finished, or DNF / DQ):', r.outcome || '');
    if (outcome === null) return;
    // Only the rows that changed, so a row nobody touched is never sent
    // back as an edit of itself.
    if (addedLaps === (r.addedLaps || 0) && (outcome || '') === (r.outcome || '')) continue;
    changes.push({ driverId: r.id, addedLaps: addedLaps, outcome: outcome || '' });
  }
  if (changes.length === 0) { alert('Nothing was changed.'); return; }
  doOp('result.adjust', { sessionId: currentResult.id, reason, changes },
    () => { openResult(currentResult.id); refreshResults(); });
}
document.getElementById('resultsTodayOnly').addEventListener('change', refreshResults);

// ---- Boot -------------------------------------------------------------------
if (pass()) { afterSignIn(); } else { showSignIn(''); }
`;

export function managePage(club: string, clubName: string, context: PageContext = DEFAULT_CONTEXT): string {
  const look = context.look;
  const safeClub = escapeHtml(club);
  const name = escapeHtml(clubName);
  const variables = Object.entries(look.vars);

  const overrides = variables.length === 0
    ? ""
    : `<style>:root{${variables.map(([k, v]) => `${k}:${v}`).join(";")}}</style>`;

  return `<!doctype html>
<html lang="en" class="${look.light ? "light" : "dark"}"${clockAttr(look.clock24)}${tzAttr(look.timeZone)}>
<head>
<meta charset="utf-8">
${NO_ZOOM_HEAD}
<meta name="color-scheme" content="${look.light ? "light" : "dark"}">
<meta name="theme-color" content="${look.themeColor}">
<meta name="robots" content="noindex, nofollow">
<title>${name} &mdash; Manager</title>
<style>
:root {
  --bg: #0F0722;
  --surface: #1A0F3A;
  --row-alt: #150B2E;
  --primary: #FF2E9A;
  --on-primary: #FFFFFF;
  --accent: #2EE6FF;
  --text: #F7F2FF;
  --muted: #9E8AC7;
  --border: #33215C;
  --good: #3DD68C;
  --bad: #FF5C7A;
  --raised: var(--row-alt);
  --hair: var(--border);
  /* color-mix is Safari 16.2 and later. Before that the variable it set
     was invalid, and a picked row or the next-step banner lost its tint
     altogether - so a plain colour first, and the mix where it works. */
  --on-tint: var(--row-alt);
  --on-edge: var(--primary);
}
@supports (color: color-mix(in srgb, red 50%, blue)) {
  :root { --on-tint: color-mix(in srgb, var(--primary) 16%, var(--surface)); }
}
* { box-sizing: border-box; }
/* Clear of a phone's status bar, as on the club's pages (see CLEAR OF THE
   CLOCK there): viewport-fit=cover draws the page under it otherwise. */
body {
  margin: 0;
  padding: env(safe-area-inset-top, 0px) env(safe-area-inset-right, 0px) 60px env(safe-area-inset-left, 0px);
  background: var(--bg);
  color: var(--text);
  font: 16px/1.5 system-ui, -apple-system, "Segoe UI", Roboto, sans-serif;
  -webkit-text-size-adjust: 100%;
}
.wrap { padding: 14px 14px 0; max-width: 640px; margin: 0 auto; }
/* 20px below: the room the status line took there even when it was empty,
   kept so nothing else moved when that line became a toast (.msg). */
.topbar { display: flex; align-items: center; justify-content: space-between; gap: 10px;
          padding: 16px 14px 20px; max-width: 640px; margin: 0 auto; }
.topbar .clubname { font-weight: 700; font-size: 15px; }
/* "Manager", beside the club's name. It used to be class "sub" - the caption
   line in the tabs below, whose bottom border and padding came along with
   its colour and drew a stray line under the word. Its own class now, with
   only the colour borrowed. */
.topbar .clubname.role { color: var(--muted); opacity: 0.6; font-weight: 600; margin-left: 6px; }
.linkbtn { background: none; border: 0; color: var(--muted); font: inherit; font-size: 13px;
           text-decoration: underline; cursor: pointer; padding: 4px; }
#signinForm label { display: block; font-weight: 600; margin-bottom: 6px; font-size: 14px; color: var(--muted); }
.pin { width: 100%; padding: 13px; font-size: 17px; border-radius: 8px; border: 1px solid var(--raised);
       background: var(--surface); color: var(--text); margin-bottom: 10px; }
.find { width: 100%; padding: 13px; font-size: 16px; border-radius: 8px; border: 1px solid var(--raised);
        background: var(--surface); color: var(--text); margin-bottom: 10px; }
/* What the last action said. It used to be a line in the page between the
   header and the tabs: it pushed the tab bar down whenever it appeared, was
   out of sight once the page was scrolled, and stayed up for good. Now a
   toast over the page, pinned to the bottom of the screen, so it moves
   nothing, and taps go through it to whatever is underneath. */
.msg { position: fixed; left: 50%; bottom: max(14px, env(safe-area-inset-bottom)); transform: translateX(-50%);
       z-index: 20; width: max-content; max-width: calc(100% - 28px); pointer-events: none;
       padding: 10px 16px; border: 1px solid currentColor; border-radius: 10px; background: var(--surface);
       box-shadow: 0 8px 28px rgba(0, 0, 0, 0.35); text-align: center; font-weight: 700; font-size: 15px; }
.msg[hidden] { display: none; }
.msg.good { color: var(--good); }
.msg.bad { color: var(--bad); }
html.light body:not(.signin) .msg { box-shadow: 0 8px 28px rgba(17, 21, 28, 0.18); }
/* Signing in, it is a line under the Sign in button instead: nothing sits
   below it there to be pushed, and a keyboard still up after "Go" would
   hide a toast at the bottom of the screen. */
.signin .msg { position: static; transform: none; width: auto; max-width: 640px; margin: 4px auto 0;
               padding: 8px 14px; border: 0; background: none; box-shadow: none; }

.tabs { display: flex; background: var(--surface); border-bottom: 1px solid var(--border);
        overflow-x: auto; position: sticky; top: env(safe-area-inset-top, 0px); z-index: 2; }
.navbtn { flex: 1 0 auto; padding: 13px 8px; background: none; border: 0; color: var(--muted);
          font-weight: 700; font-size: 11px; letter-spacing: 0.07em; text-transform: uppercase;
          cursor: pointer; font-family: inherit; border-bottom: 2px solid transparent; white-space: nowrap; }
.navbtn.on { color: var(--primary); border-bottom-color: var(--primary); }

.row { width: 100%; display: flex; align-items: center; justify-content: space-between;
       gap: 10px; padding: 13px 14px; margin: 7px 0; border: 1px solid var(--raised);
       border-radius: 10px; background: var(--surface); color: var(--text); text-align: left;
       font-family: inherit; cursor: pointer; }
.row.static { cursor: default; }
.row:not(.static):active { opacity: 0.7; }
.row.on { background: var(--on-tint); border-color: var(--on-edge); }
.lt { display: flex; flex-direction: column; gap: 3px; min-width: 0; }
.nm { font-size: 16px; font-weight: 700; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.packline { display: flex; align-items: center; justify-content: space-between; gap: 10px;
            margin: -3px 4px 9px; font-size: 12px; color: var(--muted); letter-spacing: 0.05em; }
.packline select { min-height: 40px; max-width: 60%; font-size: 16px; }
.cl { font-size: 12px; color: var(--muted); letter-spacing: 0.05em; }
.rt { display: flex; align-items: center; gap: 8px; flex: 0 0 auto; }

.chip { flex: 0 0 auto; font-size: 11px; font-weight: 700; letter-spacing: 0.09em;
        padding: 6px 10px; border-radius: 20px; background: var(--raised); color: var(--muted);
        border: 0; font-family: inherit; cursor: pointer; }
.row.on .chip { background: var(--primary); color: var(--on-primary); }
.chip.go { background: var(--primary); color: var(--on-primary); }
.chip.status-onTrack { background: var(--bad); color: #fff; }
.chip.status-next { background: var(--primary); color: var(--on-primary); }
.chip.status-recorded { background: var(--good); color: var(--bg); }

/* A result's winner: plain text under a small caption, the way the Today
   tab labels its figures. It used to be a grey pill, which looked like a
   button beside the row's real one. */
.winner { display: flex; flex-direction: column; align-items: flex-end; gap: 2px; min-width: 0; max-width: 55%;
          text-align: right; }
.winner .lbl { color: var(--muted); font-size: 11px; text-transform: uppercase; letter-spacing: 0.06em; }
.winner .who { max-width: 100%; font-size: 14px; font-weight: 700; overflow: hidden; text-overflow: ellipsis;
               white-space: nowrap; }

.kv { display: flex; justify-content: space-between; align-items: baseline; gap: 10px;
      padding: 9px 0; border-bottom: 1px solid var(--hair); font-size: 15px; }
.kv .lbl { color: var(--muted); font-size: 11px; text-transform: uppercase; letter-spacing: 0.06em; }
.kv b { font-weight: 700; }
.sub { font-size: 12px; color: var(--muted); padding: 0 0 9px; border-bottom: 1px solid var(--hair); margin-bottom: 4px; }
.banner { margin: 10px 0; padding: 12px 14px; border-radius: 10px; background: var(--on-tint); border: 1px solid var(--on-edge); }
.empty { padding: 24px; text-align: center; color: var(--muted); }
/* This month's allowances (renderUsage): a thin bar under each figure,
   amber from 80% used and red once it is all used. */
.sect { margin: 18px 0 2px; font-size: 11px; text-transform: uppercase; letter-spacing: 0.06em; color: var(--muted); }
.meter { padding-bottom: 8px; border-bottom: 1px solid var(--hair); }
.meter .kv { border-bottom: 0; padding-bottom: 4px; flex-wrap: wrap; }
.bar { height: 8px; border-radius: 4px; background: var(--raised); overflow: hidden; margin: 2px 0 6px; }
.bar i { display: block; height: 100%; background: var(--good); }
.bar.watch i { background: var(--warn); }
.bar.spent i { background: var(--bad); }
/* The dark looks' amber is too pale on a light page; the app's own light amber. */
html.light { --warn: #D99400; }
.note { font-size: 13px; color: var(--muted); }
a.note { color: var(--accent); }

.btn { display: inline-block; padding: 13px 16px; margin: 4px 6px 4px 0; font-size: 15px; font-weight: 700;
       border: 1px solid var(--border); border-radius: 10px; color: var(--text); background: var(--raised);
       cursor: pointer; font-family: inherit; text-align: center; }
.btn:active { opacity: 0.7; }
.btn.small { padding: 9px 14px; font-size: 13px; margin: 4px 6px 4px 0; }
.btn.danger { background: #7a2233; color: #fff; border-color: transparent; }
.btn.wide { display: block; width: 100%; margin: 8px 0; }
.grid2 { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }

.rowActions { display: flex; gap: 8px; margin-top: 10px; flex-wrap: wrap; align-items: center; }
/* The programme's toolbar. It used to be one wrapping row - the class list
   and Seed Mains on the first line, Bump Ups alone on the next. Now the
   class has a line of its own, full width, and the two actions share the
   line below evenly, each a full-size button to tap. 16px so a phone does
   not zoom in when the list is opened. */
.toolbar { display: grid; gap: 8px; margin: 10px 0 4px; }
.toolbar select { width: 100%; padding: 12px; font-size: 16px; }
.toolbar .btn { width: 100%; margin: 0; }
.detail { margin-top: 14px; padding: 14px; border: 1px solid var(--border); border-radius: 10px; background: var(--surface); }
.detail h3 { margin: 0 0 10px; font-size: 16px; }
.detail h4 { margin: 14px 0 6px; font-size: 11px; text-transform: uppercase; letter-spacing: 0.06em; color: var(--muted); }

select { font-family: inherit; font-size: 14px; padding: 10px; border-radius: 8px;
         border: 1px solid var(--raised); background: var(--surface); color: var(--text); }
label.chk { display: flex; align-items: center; gap: 8px; font-size: 14px; color: var(--muted); margin: 10px 0; }
${TICK_CHIP_CSS}

/* PIT WALL (3 Nov 2026, Asher picked direction A of the relay refresh):
   the club pages' kit on the desk too, so a button here looks like the
   same button there, and every colour comes from the club's look - the
   danger red, the recorded chip's text and the amber bar used to be
   written in. Written last so it wins over the rules above.
     Primary    Sign in.
     Tonal      every other .btn.
     Danger     .btn.danger, tinted from the look's own red.
     Segmented  the desk's four tabs. */
:root { --warn: #F5B83D; --tonal: var(--raised); --on-tonal: var(--text); --ring: var(--accent);
        --danger-bg: var(--surface); --danger-edge: var(--bad); }
@supports (color: color-mix(in srgb, red 50%, blue)) {
  :root { --tonal: color-mix(in srgb, var(--primary) 16%, var(--surface));
          --on-tonal: color-mix(in srgb, var(--primary) 45%, var(--text));
          --ring: color-mix(in srgb, var(--accent) 70%, transparent);
          --danger-bg: color-mix(in srgb, var(--bad) 16%, var(--surface));
          --danger-edge: color-mix(in srgb, var(--bad) 40%, transparent); }
}
.btn { display: inline-flex; align-items: center; justify-content: center; gap: 8px; min-height: 48px;
       padding: 0 18px; border: 1px solid transparent; border-radius: 14px; background: var(--tonal); color: var(--on-tonal);
       -webkit-tap-highlight-color: transparent; transition: transform 0.08s ease, filter 0.15s ease; }
.btn.wide { display: flex; }
.btn.small { min-height: 38px; padding: 0 14px; border-radius: 12px; }
.btn:active { opacity: 1; transform: scale(0.97); }
@media (hover: hover) { .btn:hover { filter: brightness(1.08); } }
#signinForm .btn { background: var(--primary); color: var(--on-primary); }
.btn.danger { background: var(--danger-bg); color: var(--bad); border-color: var(--danger-edge); }
.btn:focus-visible, .navbtn:focus-visible, .row:focus-visible, .chip:focus-visible, .linkbtn:focus-visible {
  outline: 3px solid var(--ring); outline-offset: 2px; }
@media (prefers-reduced-motion: reduce) { .btn { transition: none; } .btn:active { transform: none; } }
.tabs { width: calc(100% - 28px); max-width: 612px; margin: 0 auto; padding: 4px; gap: 4px;
        border: 1px solid var(--border); border-radius: 16px; box-shadow: 0 0 0 6px var(--bg); }
.navbtn { min-height: 44px; padding: 8px 10px; border-bottom: 0; border-radius: 12px; }
.navbtn.on { color: var(--on-primary); background: var(--primary); }
.row { border-color: var(--border); border-radius: 14px; }
.detail { border-radius: 14px; }
.pin, .find, select { border-color: var(--border); border-radius: 12px; }
</style>
${overrides}
</head>
<body data-club="${safeClub}">
<div class="topbar">
  <div><span class="clubname">${name}</span><span class="clubname role">Manager</span></div>
  <div>
    <a class="linkbtn" href="/c/${safeClub}">Club page</a>
    <button class="linkbtn" id="btnSignOut" type="button" style="display:none">Sign out</button>
  </div>
</div>
<form id="signinForm" class="wrap" method="post">
  <label for="pin">Manager PIN</label>
  <input class="pin" id="pin" type="password" inputmode="numeric" pattern="[0-9]*" title="Digits only"
         autocomplete="off" maxlength="32" required>
  <button class="btn wide" type="submit">Sign in</button>
</form>
<div class="msg" id="msg" role="status" aria-live="polite" hidden></div>
<div id="app" style="display:none">
  <div class="tabs">
    <button class="navbtn on" id="nav-today" data-tab="today" type="button">Today</button>
    <button class="navbtn" id="nav-entries" data-tab="entries" type="button">Entries</button>
    <button class="navbtn" id="nav-program" data-tab="program" type="button">Program</button>
    <button class="navbtn" id="nav-results" data-tab="results" type="button">Results</button>
  </div>
  <div class="wrap">
    <div id="tab-today">
      <div id="todayBody"></div>
      <button class="btn wide" id="btnNewDay" type="button">New Race Day&hellip;</button>
      <button class="btn wide" id="btnBuildQualifying" type="button">Build Qualifying</button>
      <div class="sub" id="undoList">Nothing to undo.</div>
      <div id="usageBox" style="display:none">
        <div class="sect">This month</div>
        <div id="usageBody"></div>
      </div>
    </div>

    <div id="tab-entries" style="display:none">
      <input class="find" id="entrySearch" placeholder="Find a driver" autocomplete="off">
      <div id="entryList"></div>
      <button class="btn wide" id="btnAddDriver" type="button">Add Driver&hellip;</button>
    </div>

    <div id="tab-program" style="display:none">
      <div class="toolbar">
        <select id="selClass"></select>
        <div class="grid2">
          <button class="btn" id="btnSeedMains" type="button">Seed Mains</button>
          <button class="btn" id="btnBumpUps" type="button">Bump Ups</button>
        </div>
      </div>
      <div id="programList"></div>
      <div id="heatDetail" class="detail" style="display:none"></div>
    </div>

    <div id="tab-results" style="display:none">
      <label class="chk"><input type="checkbox" id="resultsTodayOnly" checked> Today's races only</label>
      <div id="resultsList"></div>
      <div id="resultDetail" class="detail" style="display:none"></div>
    </div>
  </div>
</div>
<script nonce="${escapeHtml(context.nonce)}">${MANAGE_JS}</script>
</body>
</html>
`;
}

// --------------------------------------------------------------- manifest

/**
 * What makes "Add to Home Screen" install the club's pages as an app of
 * their own: its name, its icon, and opening full-screen on the club's
 * home page rather than as another browser tab.
 */

/**
 * The page that holds the home-screen icon's one bar (1 Nov 2026, see ONE
 * BAR in the style). Opened from the icon, every club page comes here first
 * (oneBarHead) with its own address after the "#", and is then shown under
 * the bar in a frame. A tap on a tab, or on a link to another of the club's
 * pages, loads that page in a second frame behind the one on screen and
 * swaps the two once it has loaded, so the screen never goes blank and the
 * bar is never redrawn. The address shown is the page's own, so a reload or
 * a shared link opens that page.
 */
export function appShellPage(club: string, clubName: string, context: PageContext = DEFAULT_CONTEXT): string {
  const safeClub = escapeHtml(club);
  const name = escapeHtml(clubName);
  const look = context.look;
  const shellTheme = themeHtmlClasses(look, look.driverThemes ? context.theme : undefined);
  const variables = Object.entries(look.vars);
  const overrides = variables.length === 0
    ? ""
    : `<style>:root{${variables.map(([k, v]) => `${k}:${v}`).join(";")}}</style>`;

  return `<!doctype html>
<html lang="en" class="hcshell ${shellTheme.scheme}${shellTheme.extra}"${clockAttr(look.clock24)}${tzAttr(look.timeZone)}${look.driverThemes ? "" : " data-nothemes"}${shellTheme.clubScheme}>
<head>
<meta charset="utf-8">
${NO_ZOOM_HEAD}
<meta name="color-scheme" content="${look.light ? "light" : "dark"}">
<meta name="theme-color" content="${look.themeColor}">
<meta name="robots" content="noindex, nofollow">
<meta name="apple-mobile-web-app-capable" content="yes">
<meta name="apple-mobile-web-app-status-bar-style" content="${look.light ? "default" : "black-translucent"}">
<meta name="apple-mobile-web-app-title" content="${name}">
<link rel="manifest" href="/c/${safeClub}/manifest.webmanifest">
<link rel="icon" type="image/png" href="/c/${safeClub}/icon.png?v=${look.iconVersion}">
<link rel="apple-touch-icon" href="/c/${safeClub}/icon.png?v=${look.iconVersion}">
<title>${name}</title>
${sharedStyleTag(safeClub)}
${overrides}
</head>
<body data-club="${safeClub}" data-club-name="${name}">
<div class="hcstage" id="hcstage"></div>
${tabsNav(safeClub, name, "")}
<div class="hcprobe" id="hcprobe" aria-hidden="true"></div>
${sharedScriptTag(safeClub, context.nonce)}
<script nonce="${escapeHtml(context.nonce)}">${HC_SHARED_CHECK_JS}${APP_SHELL_JS}</script>
</body>
</html>
`;
}

// The frames, the swap and the kept Live page are COMMON_JS's (see THE
// PAGES UNDER ONE BAR there), shared with a Live page holding the bar.
const APP_SHELL_JS = `
hcStage = document.getElementById('hcstage');
(function () {
  let first = HC_HOME;
  try {
    const asked = decodeURIComponent(location.hash.slice(1));
    if (hcInside(asked)) first = asked;
  } catch (e) { /* the club's home page */ }
  history.replaceState(null, '', first);
  hcComing = hcFrameFor(first);
})();
`;

export function manifest(club: string, clubName: string, look: Look): string {
  const base = `/c/${encodeURIComponent(club)}`;

  return JSON.stringify({
    name: clubName,
    // The name under the icon (14 Nov 2026, driver phone plan item 5): the
    // club's own when it set one - every club's icon is the same sun, so
    // this is what tells two clubs apart on a home screen.
    short_name: look.shortName ?? (clubName.length > 12 ? clubName.slice(0, 12).trim() : clubName),
    description: look.tagline || `${clubName}: live timing, schedule, results and standings.`,
    // The app's identity, which is what start_url used to be, so an app
    // already on a home screen stays the same app (14 Nov 2026).
    id: base,
    // base/ since 14 Nov 2026 (driver phone plan item 1): that is inside
    // the service worker's scope (/c/x/), so the installed app opens with
    // no signal. It is still inside the app's scope below.
    start_url: `${base}/`,
    // Not "base/": the app's scope still takes in "/c/x" itself, which
    // older links and alerts open.
    scope: base,
    display: "standalone",
    // Portrait only (7 Nov 2026, Asher: "disable landscape mode web app
    // wide"): every page is laid out for a phone held upright. Android
    // keeps the installed app upright; iPhones ignore this, so the pages
    // also ask the screen to stay upright (PORTRAIT_JS).
    orientation: "portrait",
    background_color: look.themeColor,
    theme_color: look.themeColor,
    // HeatCaller's sun for every club (sun.ts), always this size. A
    // manifest that claims a size its icon is not is one a browser may
    // refuse to install. Versioned like the pages' links (see
    // Look.iconVersion): an installed app picks up a redrawn icon instead
    // of keeping the old one.
    // Maskable too (14 Nov 2026, driver phone plan item 11): Android cuts
    // an icon to its own shape, and without "maskable" it drew the sun in a
    // white circle. The sun sits well inside the safe middle 80%.
    icons: [
      { src: `${base}/icon.png?v=${look.iconVersion}`, sizes: `${SUN_ICON_SIZE}x${SUN_ICON_SIZE}`, type: "image/png", purpose: "any" },
      { src: `${base}/icon.png?v=${look.iconVersion}`, sizes: `${SUN_ICON_SIZE}x${SUN_ICON_SIZE}`, type: "image/png", purpose: "maskable" },
      // And a 192 px one drawn at that size (19 Nov 2026, item 11), for the
      // launcher and the install prompt.
      { src: `${base}/icon-192.png?v=${look.iconVersion}`, sizes: `${SUN_SMALL_ICON_SIZE}x${SUN_SMALL_ICON_SIZE}`, type: "image/png", purpose: "any" },
      { src: `${base}/icon-192.png?v=${look.iconVersion}`, sizes: `${SUN_SMALL_ICON_SIZE}x${SUN_SMALL_ICON_SIZE}`, type: "image/png", purpose: "maskable" },
    ],
    categories: ["sports"],
    // A long press on the icon (item 11).
    shortcuts: [
      { name: "Live", url: `${base}/live` },
      { name: "My night", url: `${base}/mynight` },
      { name: "Results", url: `${base}/results` },
    ],
  });
}

/**
 * A club's "that page isn't here" (29 Oct 2026, relay navigation round 1).
 *
 * WHY: an address under a club that is not one of its pages - an old
 * podium-video QR code, a link cut short in a chat, a typo - used to get
 * the API's own answer, a line of JSON, with no way back. Now it is a page
 * in the club's colours with the club's tabs, so whoever landed on it can
 * carry on. Still a 404, and noindex, so nothing is told it exists.
 */
export function missingPage(club: string, clubName: string, context: PageContext = DEFAULT_CONTEXT): string {
  const base = `/c/${escapeHtml(club)}`;

  return shell({
    club,
    clubName,
    active: "missing",
    heading: "Not found",
    sub: "That page isn't here. It may have moved, or the link was cut short.",
    body: '<div class="tiles">' +
      `<a class="tile" href="${base}"><b>Home</b><span>Everything at the club</span></a>` +
      `<a class="tile" href="${base}/live"><b>Live</b><span>The race as it runs</span></a>` +
      `<a class="tile" href="${base}/results"><b>Results</b><span>Every session</span></a>` +
      "</div>",
    script: "",
    noindex: true,
  }, context);
}

/**
 * The cookie policy (15 Nov 2026), from every page's footer: what these
 * pages keep in the browser and why, written for whoever opens them. Part 3
 * of the terms the club accepts points here. See cookies.ts.
 */
export function cookiesPage(club: string, clubName: string, context: PageContext = DEFAULT_CONTEXT): string {
  return shell({
    club,
    clubName,
    active: "cookies",
    heading: "Cookies",
    sub: "What these pages keep on your phone, and why.",
    body: COOKIE_POLICY_HTML,
    script: "",
    noindex: true,
  }, context);
}

/**
 * The relay's own address, and a club address that is no club (29 Oct
 * 2026, relay navigation round 1): a plain notice saying what this is and
 * where HeatCaller lives, rather than a line of JSON. Not any club's look
 * - there is no club to take it from - and no script.
 */
export function relayNoticePage(heading: string, text: string): string {
  return heatcallerNotice(`${escapeHtml(heading)} - HeatCaller`, `<p class="wordmark hcword">Heat<span class="hcc">Caller</span></p>
  <h1>${escapeHtml(heading)}</h1>
  <p>${escapeHtml(text)}</p>`);
}

/**
 * HeatCaller's own pages in full synthwave (30 Oct 2026, relay branding,
 * Asher's pick): the relay's own address, an address that is no club,
 * and a paused club - the pages with no club's look to borrow, or none
 * running. A sky over the logo's striped sun setting into its grid
 * floor, and the words above it. Pure HTML and CSS, no script. title and
 * inner are already escaped.
 */
function heatcallerNotice(title: string, inner: string): string {
  return `<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
${NO_ZOOM_HEAD}
<meta name="robots" content="noindex">
<meta name="theme-color" content="#0D0820">
<title>${title}</title>
<style>
  html { color-scheme: dark; }
  body { margin: 0; min-height: 100vh; position: relative; overflow-x: hidden; background: #140829; color: #F4EDFF;
         font: 16px/1.5 system-ui, -apple-system, "Segoe UI", Roboto, sans-serif; }
  .sky { position: absolute; left: 0; right: 0; top: 0; height: 62vh;
         background: linear-gradient(#0D0820 0%, #241046 55%, #4A1470 100%); }
  .sun { position: absolute; left: 50%; top: calc(62vh - min(58vw, 260px) * 0.77); width: min(58vw, 260px);
         transform: translateX(-50%); filter: drop-shadow(0 0 30px rgba(255, 95, 162, 0.55)); }
  .floor { position: absolute; left: 0; right: 0; top: 62vh; bottom: 0; width: 100%; height: 38vh; min-height: 200px; }
  main { position: relative; max-width: 32rem; margin: 0 auto; padding: 10vh 24px 0; text-align: center; }
  .hcword { font-family: "Barlow Condensed", "Arial Narrow", "Roboto Condensed", sans-serif; font-stretch: condensed;
            font-weight: 700; letter-spacing: 0.05em; text-transform: uppercase; }
  .hcword .hcc { color: #FF2E88; }
  .wordmark { margin: 0 0 18px; font-size: 2.6rem; line-height: 1; text-shadow: 0 0 18px rgba(255, 46, 136, 0.55); }
  h1 { font-size: 1.5rem; margin: 0 0 .5rem; }
  p { margin: 0 0 1rem; color: #C9B8F0; }
  .home { position: absolute; left: 0; right: 0; bottom: 28px; text-align: center; }
  a { color: #2BE4F0; font-weight: 600; text-decoration: none; }
</style>
</head>
<body>
<div class="sky"></div>
<svg class="sun" viewBox="0 0 220 170" aria-hidden="true">
  <defs><linearGradient id="s" x1="0" y1="0" x2="0" y2="1">
    <stop offset="0" stop-color="#FFE9A0"/><stop offset=".45" stop-color="#FFB347"/><stop offset=".85" stop-color="#FF5FA2"/>
  </linearGradient></defs>
  <circle cx="110" cy="110" r="105" fill="url(#s)"/>
  <path d="M0 118h220v5H0zM0 134h220v7H0zM0 152h220v9H0z" fill="#3A1060"/>
</svg>
<svg class="floor" viewBox="0 0 380 290" preserveAspectRatio="none" aria-hidden="true">
  <g fill="none" stroke="#FF2E9A" stroke-width="1.5">
    <line x1="0" y1="1" x2="380" y2="1" stroke="#FFD9F0" stroke-width="3"/>
    <line x1="0" y1="12" x2="380" y2="12"/><line x1="0" y1="30" x2="380" y2="30"/><line x1="0" y1="58" x2="380" y2="58"/>
    <line x1="0" y1="100" x2="380" y2="100"/><line x1="0" y1="165" x2="380" y2="165"/><line x1="0" y1="260" x2="380" y2="260"/>
    <line x1="190" y1="1" x2="-400" y2="290"/><line x1="190" y1="1" x2="-160" y2="290"/><line x1="190" y1="1" x2="20" y2="290"/>
    <line x1="190" y1="1" x2="190" y2="290"/><line x1="190" y1="1" x2="360" y2="290"/><line x1="190" y1="1" x2="540" y2="290"/>
    <line x1="190" y1="1" x2="780" y2="290"/>
  </g>
</svg>
<main>
  ${inner}
</main>
<p class="home"><a href="https://heatcaller.com">heatcaller.com</a></p>
</body>
</html>
`;
}

/**
 * What a paused club's address shows instead of its pages (24 Oct 2026,
 * relay admin): one notice, nothing else.
 *
 * Deliberately not the club's usual shell. The shell carries the tabs,
 * the live channels and the club's script, and every one of those would
 * lead somewhere that is also paused. No script at all, so the page's
 * nonce goes unused. The club's name says whose page it is; the look is
 * HeatCaller's own since 30 Oct 2026 (see heatcallerNotice).
 */
export function pausedPage(club: string, clubName: string, _context: PageContext = DEFAULT_CONTEXT): string {
  const name = escapeHtml(clubName.length > 0 ? clubName : club);

  // In HeatCaller's own look since 30 Oct 2026 (relay branding): while a
  // club is paused there is no club running these pages to take a look
  // from, and its name still says whose address this is.
  return heatcallerNotice(`${name} - paused`, `<p class="wordmark hcword">Heat<span class="hcc">Caller</span></p>
  <h1>${name}</h1>
  <p>This club's pages are paused for now. Results, schedules and live timing will be back here when the club returns.</p>`);
}

/**
 * THE CLUB DIRECTORY, /clubs (19 Nov 2026, cross-club index phases 1 and
 * 2 - see directory.ts): the listed clubs, each a tile to its own pages,
 * with "Racing now" and its next night. Never a driver. HeatCaller's own
 * default look and the Pit Wall kit's tiles and pills; no script, so
 * nothing is kept in the browser. It reloads itself every 30 seconds so a
 * "Racing now" left open does not outlive the race by much.
 */
export function directoryPage(entries: readonly DirectoryEntry[]): string {
  const tiles = entries.map((entry) => {
    const badge = entry.racingNow ? ' <span class="pill running">Racing now</span>' : "";
    const racing = entry.racingNow && entry.racing !== "" ? `<span>${escapeHtml(entry.racing)}</span>` : "";
    const next = entry.next !== "" ? `<span>Next night: ${escapeHtml(entry.next)}</span>` : "";
    return `<li><a class="tile" href="/c/${escapeHtml(entry.club)}"><b>${escapeHtml(entry.name)}${badge}</b>${racing}${next}</a></li>`;
  }).join("");

  const body = entries.length === 0
    ? '<div class="card dirnone"><p>No clubs are listed here yet.</p></div>'
    : `<ul class="dirs">${tiles}</ul>`;

  return `<!doctype html>
<html lang="en" class="${DEFAULT_LOOK.light ? "light" : "dark"} synthwave">
<head>
<meta charset="utf-8">
${NO_ZOOM_HEAD}
<meta http-equiv="refresh" content="30">
<meta name="color-scheme" content="${DEFAULT_LOOK.light ? "light" : "dark"}">
<meta name="theme-color" content="${DEFAULT_LOOK.themeColor}">
<meta name="description" content="HeatCaller clubs, who is racing now, and when each races next.">
<title>Clubs on HeatCaller</title>
<style>${STYLE}
.dirs { list-style: none; margin: 0; padding: 0; display: grid; gap: 10px; }
.dirs .tile { display: flex; flex-direction: column; gap: 4px; min-height: 64px; padding: 14px 16px; }
.dirs .tile b { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; font-size: 1.1rem; }
.dirs .tile span:not(.pill) { font-size: 0.9rem; }
.dirnone { padding: 4px 16px; color: var(--muted); }
</style>
</head>
<body>
<div class="wrap">
  <header><div class="hcname"><div class="hchead"><h1>Clubs <span>on HeatCaller</span></h1></div></div></header>
  ${body}
  <footer><span>Clubs choose to be listed. Tap a club for its own pages.</span><a class="hcmark" href="https://heatcaller.com" aria-label="What's HeatCaller?">${HC_SUN}${HC_WORD}</a></footer>
</div>
</body>
</html>
`;
}


/**
 * A FAMILY LINK'S PAGE (14 Nov 2026, stream overlay plan 7.1, Asher: "family
 * links-any driver"): /c/:club/family#f=<code>, made by a driver from their
 * night for one relative. Read-only and in plain words - "Mia finished 3rd
 * of 8 in Junior - Heat 2" - with the laps and time small underneath, their
 * next race, and their race videos (juniors' too: it is the family's own
 * link). Nothing else of the driver's night. Polled every thirty seconds.
 */
const FAMILY_JS = `${CLOCK_JS}
const fam = document.getElementById('fam');
function famCode() {
  const m = /[#&]f=([0-9a-fA-F]{24})(?:&|$)/.exec(String(location.hash || ''));
  return m ? m[1].toLowerCase() : '';
}
const FCODE = famCode();
let famText = '';
// WHY (23 Nov 2026, Asher, security program section 5): wrong family link
// codes are now limited, and a run of them closes a club's family links for
// a while. The relay answers a working code with a pass, kept here and sent
// with every poll, so this page carries on through a lockout somebody else
// caused - even after the phone reloads it.
const FPASS_KEY = 'hc-fampass-' + CLUB + '-' + FCODE;
let famPass = '';
try { famPass = localStorage.getItem(FPASS_KEY) || ''; } catch (e) { famPass = ''; }
function famKeepPass(p) {
  famPass = p;
  try { if (p) localStorage.setItem(FPASS_KEY, p); else localStorage.removeItem(FPASS_KEY); } catch (e) { /* kept in memory */ }
}

function famOrdinal(n) {
  const t = n % 100, e = n % 10;
  return n + (t >= 11 && t <= 13 ? 'th' : e === 1 ? 'st' : e === 2 ? 'nd' : e === 3 ? 'rd' : 'th');
}

function famNext(n, who) {
  if (!n || typeof n !== 'object') return '';
  if (typeof n.words === 'string' && n.words.trim() !== '') return n.words;
  if (n.now === true) return who + ' is on track now';
  if (n.staged === true) return who + ' is on the grid';
  const away = Math.max(0, Math.round(Number(n.away) || 0));
  return away === 0 ? who + ' races next' : away === 1 ? '1 race before ' + who + '\\u2019s' : away + ' races before ' + who + '\\u2019s';
}

function drawFam(d) {
  fam.textContent = '';
  const who = d.driver || 'Your driver';
  const head = document.createElement('div');
  head.className = 'hero';
  head.innerHTML = '<span class="kicker">Following</span>';
  const big = document.createElement('span');
  big.className = 'big';
  big.textContent = who;
  head.appendChild(big);
  const when = document.createElement('span');
  when.className = 'when';
  when.textContent = [d.title, d.when].filter(Boolean).join(' \\u00b7 ');
  head.appendChild(when);
  fam.appendChild(head);

  const next = famNext(d.next, who);
  if (next) {
    const card = document.createElement('section');
    card.className = 'lc next';
    const h = document.createElement('h3');
    h.textContent = 'Next race';
    card.appendChild(h);
    const b = document.createElement('div');
    b.className = 'lc-big';
    b.textContent = next;
    card.appendChild(b);
    if (d.next && typeof d.next.race === 'string') { const r = document.createElement('div'); r.textContent = d.next.race; card.appendChild(r); }
    fam.appendChild(card);
  }

  const races = Array.isArray(d.races) ? d.races : [];
  const list = document.createElement('section');
  list.className = 'card famlinks';
  const h = document.createElement('h3');
  // WHY (23 Nov 2026, bug hunt 24): the relay keeps one night per driver, the
  // last one filed, so on any day after a meeting - or tonight before their
  // first race is filed - last week's finishes were headed Tonight, under a
  // live Next race card for tonight. With the night's day sent (d.night), an
  // older night is headed with its day, as Me's first tab is (meTonightLabel).
  const day = typeof d.night === 'string' && /^\\d{4}-\\d{2}-\\d{2}$/.test(d.night) ? d.night : '';
  const old = day !== '' && !hcIsTonight(day);
  let dayWords = '';
  if (old) {
    const at = new Date(day + 'T12:00:00Z');
    if (!isNaN(at)) dayWords = at.toLocaleDateString([], { weekday: 'short', day: 'numeric', month: 'short', timeZone: 'UTC' });
  }
  h.textContent = !races.length ? 'No races yet tonight' : old ? 'Last time out' + (dayWords ? ' - ' + dayWords : '') : 'Tonight';
  list.appendChild(h);
  if (old && races.length && next) {
    const p = document.createElement('p');
    p.className = 'note';
    p.textContent = 'Tonight\u2019s races show here once the desk files them.';
    list.appendChild(p);
  }
  for (const r of races.slice().reverse()) {
    const row = document.createElement('div');
    row.className = 'famrace';
    const pos = Number(r.pos) || 0, of = Number(r.of) || 0;
    const line = document.createElement('div');
    line.className = 'big';
    line.textContent = pos > 0 ? famOrdinal(pos) + (of > 0 ? ' of ' + of : '') : (r.out ? String(r.out) : 'Raced');
    row.appendChild(line);
    const what = document.createElement('div');
    what.textContent = r.label || 'A race';
    row.appendChild(what);
    const nums = document.createElement('div');
    nums.className = 'sub';
    nums.textContent = [Number(r.laps) > 0 ? r.laps + ' laps' : '', Number(r.bestMs) > 0 ? 'best lap ' + (Number(r.bestMs) / 1000).toFixed(3) : ''].filter(Boolean).join(' \\u00b7 ');
    row.appendChild(nums);
    const v = d.videos && r.sid ? d.videos[r.sid] : null;
    // Open-only (28 Nov 2026, stream setup plan S4.3): a link to YouTube's own site.
    if (hcVideoOpenOnly(v)) {
      row.appendChild(hcVideoLink(v, 'Open in YouTube at this race', 'Open ' + (r.label || 'this race') + ' in YouTube'));
      row.appendChild(hcVideoOnYouTubeNote());
    } else if (v) row.appendChild(hcVideoButton('Watch this race', 'Watch ' + (r.label || 'this race') + ', video from YouTube', () => hcVideoSheet(v, { title: r.label || 'Race video', where: 'night' })));
    list.appendChild(row);
  }
  fam.appendChild(list);

  for (const l of Array.isArray(d.lines) ? d.lines.slice(0, 6) : []) {
    const p = document.createElement('p');
    p.className = 'note';
    p.textContent = l;
    fam.appendChild(p);
  }
}

async function loadFam() {
  if (!FCODE) { fam.innerHTML = '<p class="note">This link isn\\u2019t complete. Ask for it to be sent again.</p>'; return; }
  let r;
  try {
    r = await fetch('/api/v1/c/' + encodeURIComponent(CLUB) + '/family/read', { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(famPass ? { code: FCODE, pass: famPass } : { code: FCODE }), cache: 'no-store' });
  } catch (e) { return; }
  if (r.status === 404) { famKeepPass(''); fam.innerHTML = '<p class="note">This family link has been stopped, or the club isn\\u2019t sharing drivers\\u2019 nights just now.</p>'; famText = ''; return; }
  if (r.status === 429) {
    // Too many wrong codes tried: the relay's own words, and the poll
    // carries on, so the page fills in by itself once it opens again.
    let said = '';
    try { const e = await r.json(); said = e && typeof e.error === 'string' ? e.error : ''; } catch (e) { said = ''; }
    const p = document.createElement('p');
    p.className = 'note';
    p.textContent = said || 'Too many wrong family link codes have been tried. Try again in a few minutes.';
    fam.textContent = '';
    fam.appendChild(p);
    famText = '';
    return;
  }
  if (r.status !== 200) return;
  let d = {};
  try { d = await r.json(); } catch (e) { return; }
  if (d && typeof d.pass === 'string' && /^[0-9a-f]{64}$/.test(d.pass) && d.pass !== famPass) famKeepPass(d.pass);
  const text = JSON.stringify(d);
  if (text === famText) return;
  famText = text;
  drawFam(d);
}

poll(loadFam, 30000);
`;

export function familyPage(club: string, clubName: string, context: PageContext = DEFAULT_CONTEXT): string {
  return shell({
    club,
    clubName,
    active: "home",
    heading: "Following",
    // Not "tonight" (bug hunt 24): the races shown may be their last night's.
    sub: "Their races, from the club's timing - a family link they sent you.",
    body: '<div id="fam"><p class="note">Loading&hellip;</p></div>',
    script: FAMILY_JS,
    noindex: true,
    // The club's own look (15 Nov 2026, driver themes plan): a relative's
    // link is the club's page, not a driver's own.
    noThemes: true,
  }, context);
}
