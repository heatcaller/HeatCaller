/**
 * A DRIVER ASKING THE DESK FOR SOMETHING, FROM THEIR OWN PHONE (22 Oct
 * 2026, driver experience).
 *
 * From the driver's night page and their garage page:
 *
 *   details   their announcer name, pronouns, an "about" line for the
 *             commentary, their email, whether to email them their
 *             night, and three online-privacy ticks;
 *   query     "something's wrong with this result" on one race;
 *   pack      the battery pack in their car now, or the one they ran a
 *             race on;
 *   packedit  one of their own packs added, edited, retired or removed;
 *   car       one of their own cars, every field, photos, racing tonight;
 *   setup     a setup sheet, or the short five-part log;
 *   crew      their own Team Principal and Technical Lead (a made-up name
 *             and a voice each) and three broadcast notes - personal PIN
 *             only (15 Nov 2026, plans/driver-crew-plan.md);
 *   name      "that's right" or "not quite" about the clip of their name
 *             as HeatCaller says it, and the clip's key - nothing typed
 *             (3 Dec 2026, co-announcer plan phase 3c).
 *
 * NOTHING HERE CHANGES ANYTHING. The relay holds each ask until the laptop
 * collects it (driver/inbox, then driver/collected - the notes shape). The
 * desk approves or declines details and queries; the laptop applies the
 * other four by itself (5 Nov 2026, DRIVER_WRITE_KINDS). The answer goes
 * back to the phone inside the driver's private live document, not through
 * any route here.
 *
 * This file is the pure half: the names, the limits and the checking of
 * what a phone sent. The routes are in server.ts (driverAsk and friends).
 */

/** Where the relay holds asks. Not a channel - nobody publishes to it - like the notes. */
export const DRIVER_ASKS_CHANNEL = "driverasks";

/** The flag the laptop sets to say its club takes these at all (driver/open). */
export const DRIVER_ASKS_OPEN_DOC = "driveraskopen";

/** One ask's whole request body. The biggest real one is a details change, a few hundred bytes. */
export const DRIVER_ASK_MAX_BODY = 2 * 1024;

/** And what one ask may come to as stored. */
export const DRIVER_ASK_MAX_STORED = 2 * 1024;

/** Asks held for one badge at once - the desk answers in minutes, so five waiting is a lot. */
export const DRIVER_ASKS_PER_DRIVER = 5;

/** Asks held for one club at once. A ceiling on what phones can leave in a club's folder. */
export const DRIVER_ASKS_PER_CLUB = 200;

/** The ids in one driver/collected batch - room for the whole held set and no more. */
export const DRIVER_ASKS_COLLECT_MAX_BODY = 16 * 1024;

/** Text limits, matching the laptop's own (Pronouns.MaxChars, DriverProfile.AboutLineMaxChars). */
export const ASK_MAX_ANNOUNCER = 40;
export const ASK_MAX_PRONOUNS = 24;
export const ASK_MAX_ABOUT = 120;
export const ASK_MAX_EMAIL = 120;
export const ASK_MAX_QUERY = 300;

/** A junior's details their phone may not send (15 Nov 2026): entered at the desk with a parent. */
export const ASK_JUNIOR_DESK_ONLY: readonly string[] = ["pronouns", "about", "email"];
export const ASK_JUNIOR_DESK_WORDS = "Ask at the desk - a parent fills this in with you.";

/**
 * A setup log entry from the driver's own night (4 Nov 2026, from the relay
 * roadmap Asher asked to have built): the setup sheet's five short parts and
 * a note, the laptop's legacy SetupEntry fields, which file straight into
 * the Garage's setup log and the technical lead's brief.
 */
export const ASK_SETUP_PARTS: readonly string[] = ["tires", "gearing", "springs", "ride", "motor"];
export const ASK_MAX_SETUP_PART = 80;
export const ASK_MAX_SETUP_NOTES = 300;

/** A pack id or a race (session) id: a Guid "N", as the laptop makes them. */
export const ASK_OBJECT_ID = /^[0-9a-f]{32}$/;

/*
 * THE DRIVER'S OWN GARAGE, FROM THE PHONE (5 Nov 2026, asked for by Asher:
 * "what they input on the relay should update 1:1 on the battery section of
 * the app ... build all of it"). See claude/garage-relay-contract.md.
 *
 * pack, packedit, car and setup are WRITES the laptop applies by itself -
 * no desk in between - so they carry their own, roomier limits (a driver
 * swapping packs between every round, logging a sheet and adding a car
 * would run through the desk kinds' six an hour in one evening) and, for a
 * driver who has a personal PIN, need it (server.ts driverAsk).
 *
 * "coming" joined them on 12 Nov 2026 (setup plan C1: "I'm coming to the
 * next race night, in these classes"). It is a write, not a desk ask,
 * because there is nothing for the desk to decide - a driver putting
 * themselves down for next week is the club's whole point in asking, and
 * the desk would only be clicking yes to every one. The laptop files it
 * on its entry list and says so in its answer ("You're down for Tue 18
 * Nov"); a second one for the same day replaces the first.
 *
 * "post", "swap" and "cover" joined them the same day (setup plan step 8):
 * a marshal's "I'm at my post", "ask someone to cover my post" and the
 * asked driver's yes or no. The laptop files them as they come - Race
 * Control takes the first, the second only asks - and a yes to covering
 * waits there for the desk while the club wants to OK swaps, so the relay
 * has nothing to tell apart: all three are writes, with the writes' room.
 */
//
// "name" joined them on 3 Dec 2026 (co-announcer plan phase 3c): a family
// saying the clip of the driver's name, as HeatCaller says it, is right or
// not quite. The laptop files it by itself because it changes nothing
// anyone hears - it only informs the desk (Check Names' "Family says").
export const DRIVER_WRITE_KINDS: readonly DriverAskKind[] = ["pack", "packedit", "car", "setup", "coming", "post", "swap", "cover", "name"];

/** Whether a kind is one the laptop applies by itself. */
export function isWriteKind(kind: string): boolean {
  return (DRIVER_WRITE_KINDS as readonly string[]).includes(kind);
}

/** A setup sheet with every value filled is the biggest ask there is. */
export const DRIVER_ASK_SETUP_MAX_BODY = 12 * 1024;

/** Writes held for one badge at once, beside the desk kinds' five. */
export const DRIVER_WRITES_PER_DRIVER = 30;

/** Pack, car and sheet text limits, matching the laptop's (DriverAsk). */
export const ASK_MAX_PACK_LABEL = 40;
export const ASK_MAX_PACK_CHEM = 16;
export const ASK_MAX_NOTES = 300;
export const ASK_MAX_CAR_NAME = 60;
export const ASK_MAX_CAR_CLASS = 40;
export const ASK_MAX_CAR_BODY = 60;
export const ASK_MAX_CAR_NUMBER = 8;
/** A car's livery: the words, and its colours as palette names joined with commas (28 Nov 2026). */
export const ASK_MAX_CAR_LIVERY = 60;
export const ASK_MAX_CAR_COLOURS = 40;
export const ASK_MAX_SHEET_VALUE = 80;
export const ASK_MAX_SHEET_VALUES = 80;

/** A setup sheet field's id, as ChassisTemplate makes them. */
export const ASK_FIELD_ID = /^[A-Za-z0-9_-]{1,48}$/;

/** A car photo's id on the laptop: PhotoStore's leaf file name. */
export const ASK_PHOTO_ID = /^[0-9a-f]{12}\.jpg$/;

const PACK_OPS = ["add", "edit", "retire", "unretire", "remove"];
const CAR_OPS = ["add", "edit", "retire", "unretire", "tonight", "cover", "unphoto"];

/**
 * A note that may run over lines: control characters other than the line
 * break out, each line's spaces tidied, at most two breaks in a row.
 */
export function cleanAskNotes(value: unknown, max: number): string {
  if (typeof value !== "string") {
    return "";
  }

  return value
    .replace(/\r\n?/g, "\n")
    .replace(/[\u0000-\u0009\u000b-\u001f\u007f]/g, " ")
    .split("\n")
    .map((line) => line.replace(/\s+/g, " ").trim())
    .join("\n")
    .replace(/\n{3,}/g, "\n\n")
    .trim()
    .slice(0, max);
}

/** Plain enough to be an address and nothing else - the desk mails a notice to the OLD one before it changes. */
const EMAIL = /^[^\s@<>()",;:\\[\]]+@[^\s@<>()",;:\\[\]]+\.[^\s@<>()",;:\\[\]]+$/;

// "late" and "skip" (11 Nov 2026, race-night build plan, Phase 1): "I need 5
// more minutes" and "my car's broken - skip me", both for the desk to approve.
// "coming" (12 Nov 2026, setup plan C1): "I'm coming to the next race night,
// in these classes" - applied by the laptop by itself (DRIVER_WRITE_KINDS).
// "videooff" and "videohide" (14 Nov 2026, race video plan V5, V6): "this
// race's video starts in the wrong place" and "ask the club to hide this
// video" - which race, and for videooff which way and about how far. No free
// text, so nothing needs moderating. Both for the desk.
// "crew" (15 Nov 2026, driver crew plan 2.5): the driver's own Team
// Principal and Technical Lead - a made-up name and a voice for each - and
// three short broadcast notes. Behind the personal PIN, and for the desk:
// the laptop applies the voice picks on arrival and holds the text for the
// desk to check (crewAskFrom, at the foot of this file).
// "name" (3 Dec 2026, co-announcer plan phase 3c): "that's right" or "not
// quite" about the clip of their name as HeatCaller says it - a verdict and
// the clip's key, nothing typed. A write (DRIVER_WRITE_KINDS).
export type DriverAskKind = "details" | "pack" | "query" | "setup" | "packedit" | "car" | "late" | "skip" | "coming" | "post" | "swap" | "cover" | "videooff" | "videohide" | "crew" | "name";

export const DRIVER_ASK_KINDS: readonly DriverAskKind[] = ["details", "pack", "query", "setup", "packedit", "car", "late", "skip", "coming", "post", "swap", "cover", "videooff", "videohide", "crew", "name"];

/** A "name" ask's clip key: the laptop's 12 lowercase hex (NameClips.Key), as the night answer's nameClip carried it. */
export const ASK_NAME_KEY = /^[0-9a-f]{12}$/;

/** A "name" ask's verdict. */
export const ASK_NAME_VERDICTS: readonly string[] = ["right", "notquite"];

/** The longest note a "late" or "skip" can carry. */
export const ASK_MAX_RACE_NOTE = 120;

/** A "coming" ask's night: the next night snapshot's own day, yyyy-mm-dd. */
export const ASK_NIGHT_DAY = /^\d{4}-\d{2}-\d{2}$/;

/** A "swap" ask's driver asked: the laptop's cover key (MarshalSwaps.KeyOf), twelve hex. */
export const ASK_COVER_KEY = /^[0-9a-f]{12}$/;

/** A "cover" ask's offer: the relay's id for the swap ask it answers (randomBytes(12)). */
export const ASK_OFFER_ID = /^[0-9a-f]{24}$/;

/** A "coming" ask's classes, comma-separated on one line. */
export const ASK_MAX_COMING_CLASSES = 200;

/** Which proof came with the ask: the personal PIN's pass, or the badge code alone. */
export type DriverAskProof = "pin" | "badge";

/** What is stored for one ask - and exactly what driver/inbox hands the laptop, beside its id. */
export interface DriverAskBody {
  /** The badge id. */
  readonly b: string;
  readonly k: DriverAskKind;
  readonly v: DriverAskProof;
  readonly f: Readonly<Record<string, string | boolean>>;
  /** When the relay took it, ISO 8601. */
  readonly at: string;
}

/** What the phone is told to quote at the desk: the first six hex of the ask's id, upper case. */
export function askRefOf(id: string): string {
  return id.slice(0, 6).toUpperCase();
}

/**
 * One line of text: control characters out, runs of white space one space,
 * trimmed, no longer than max - server.ts's cleanText, repeated here so this
 * file stays pure and testable on its own.
 */
export function cleanAskText(value: unknown, max: number): string {
  if (typeof value !== "string") {
    return "";
  }

  return value.replace(/[\u0000-\u001f\u007f]/g, " ").replace(/\s+/g, " ").trim().slice(0, max);
}

export type AskCheck =
  | { readonly ok: true; readonly f: Readonly<Record<string, string | boolean>> }
  | { readonly ok: false; readonly status: number; readonly error: string };

const refuse = (status: number, error: string): AskCheck => ({ ok: false, status, error });

/**
 * What a phone sent as `f`, checked for its kind - or the status and words
 * to refuse it with. Fields this does not know are dropped, never passed on.
 *
 * `withPin` is whether the ask came with a pass that matched this driver's
 * own personal PIN. Only that can change an email address: the badge code
 * is a bearer credential printed on a lanyard, and an email is where the
 * desk sends the PIN itself.
 */
// `junior` (15 Nov 2026) is whether driverme says this driver is under 18 -
// read by the route from the stored document, never from the phone. A
// junior's words are only ever typed at the desk, with a parent there (COPPA:
// a child's words said in public need a parent's verified consent, which a
// tick on a phone is not): no crew notes, and of their details only the
// announcer name. `notesOff` is driverme's crew saying the same of the notes.
// `under13` (15 Nov 2026, children's privacy plan 2.1): driverme's crew
// says this driver is under 13, or a junior with no age band yet - their
// crew names are picked at the desk, never sent from a phone.
export function askFieldsFrom(kind: string, f: unknown, withPin: boolean, junior = false, notesOff = false, under13 = false): AskCheck {
  if (typeof f !== "object" || f === null || Array.isArray(f)) {
    return refuse(400, "That request could not be read.");
  }

  const input = f as Record<string, unknown>;

  // `junior` is whether driverme's crew says this driver is under 18.
  if (kind === "crew") {
    return crewAskFrom(input, withPin, junior, notesOff, under13);
  }

  if (kind === "pack") {
    const pack = typeof input["pack"] === "string" ? input["pack"].trim().toLowerCase() : "";

    if (pack !== "none" && !ASK_OBJECT_ID.test(pack)) {
      return refuse(400, "Pick one of your packs.");
    }

    // With a race, the pack they ran in it (5 Nov 2026); without, the
    // pack in the car now, as it always was.
    if (input["race"] !== undefined) {
      const race = typeof input["race"] === "string" ? input["race"].trim().toLowerCase() : "";

      if (!ASK_OBJECT_ID.test(race)) {
        return refuse(400, "Which race was it?");
      }

      return { ok: true, f: { pack, race } };
    }

    return { ok: true, f: { pack } };
  }

  if (kind === "packedit") {
    return packEditFrom(input);
  }

  if (kind === "car") {
    return carFrom(input);
  }

  if (kind === "query") {
    const race = typeof input["race"] === "string" ? input["race"].trim().toLowerCase() : "";
    const m = cleanAskText(input["m"], ASK_MAX_QUERY + 1);

    if (!ASK_OBJECT_ID.test(race)) {
      return refuse(400, "Which race is it about?");
    }

    if (m.length === 0) {
      return refuse(400, "Say what looks wrong.");
    }

    if (m.length > ASK_MAX_QUERY) {
      return refuse(400, `Keep it under ${ASK_MAX_QUERY} characters.`);
    }

    return { ok: true, f: { race, m } };
  }

  // Race video (V5, V6): which race, and for "videooff" whether the video
  // opens too early or too late and about how many seconds (both optional).
  if (kind === "videooff" || kind === "videohide") {
    const race = typeof input["race"] === "string" ? input["race"].trim().toLowerCase() : "";

    if (!/^[0-9a-f]{32}$/.test(race)) {
      return refuse(400, "Which race is it about?");
    }

    if (kind === "videohide") {
      return { ok: true, f: { race } };
    }

    const out: Record<string, string> = { race };
    if (input["d"] === "early" || input["d"] === "late") out["d"] = input["d"];
    if (typeof input["s"] === "number" && Number.isInteger(input["s"]) && input["s"] >= 1 && input["s"] <= 600) out["s"] = String(input["s"]);
    return { ok: true, f: out };
  }

  // More time, or skip my race: a short note, nothing else. Which race is the
  // laptop's to know - the next one the driver is in.
  if (kind === "late" || kind === "skip") {
    const m = cleanAskText(input["m"], ASK_MAX_RACE_NOTE + 1);

    if (m.length > ASK_MAX_RACE_NOTE) {
      return refuse(400, `Keep it under ${ASK_MAX_RACE_NOTE} characters.`);
    }

    return { ok: true, f: m.length > 0 ? { m } : {} };
  }

  // I'm coming to the next race night (12 Nov 2026, setup plan C1): which
  // night, as the nextnight snapshot names it, and the classes ticked. The
  // day is checked to the letter because the laptop matches it against the
  // night it announced - a phone holding last week's snapshot must not be
  // put down for a night that is not the one on offer, and the laptop can
  // only tell that from a day it can read. The classes are one tidied line
  // the laptop splits on commas and matches against its own class names;
  // anything it does not know it leaves out and says so. Empty is allowed
  // and means "not coming after all" - the way a driver takes it back.
  if (kind === "coming") {
    const day = typeof input["day"] === "string" ? input["day"].trim() : "";

    if (!ASK_NIGHT_DAY.test(day)) {
      return refuse(400, "Which race night is it?");
    }

    if (input["classes"] !== undefined && typeof input["classes"] !== "string") {
      return refuse(400, "That request could not be read.");
    }

    const raw = cleanAskText(input["classes"], ASK_MAX_COMING_CLASSES + 1);

    if (raw.length > ASK_MAX_COMING_CLASSES) {
      return refuse(400, `Keep your classes under ${ASK_MAX_COMING_CLASSES} characters.`);
    }

    // Each name trimmed and empties dropped, so "Stock, ,Mod," reads "Stock,Mod".
    const classes = raw.split(",").map((one) => one.trim()).filter((one) => one !== "").join(",");

    return { ok: true, f: { day, classes } };
  }

  // Marshals from their phones (12 Nov 2026, setup plan step 8). The round
  // is a round id as the driver's live entry named it; the driver asked is
  // a cover key from the same entry (a hash, never a badge code); the offer
  // is the relay's own id for the swap ask, as the asked driver's entry
  // named it. Whether any of it is true is the laptop's to check.
  if (kind === "post" || kind === "swap") {
    const round = typeof input["round"] === "string" ? input["round"].trim().toLowerCase() : "";

    if (!ASK_OBJECT_ID.test(round)) {
      return refuse(400, "Which race is it?");
    }

    if (kind === "post") {
      return { ok: true, f: { round } };
    }

    const to = typeof input["to"] === "string" ? input["to"].trim().toLowerCase() : "";

    if (!ASK_COVER_KEY.test(to)) {
      return refuse(400, "Pick who you are asking.");
    }

    return { ok: true, f: { round, to } };
  }

  // WHY (3 Dec 2026, Asher: "Start the next phase and move from phase to
  // phase without seeking approval"; co-announcer plan phase 3c): the plan's
  // lookback took free text off the phone for this ("how it sounds" would
  // have been a child's words with no desk in between), so a name answer is
  // a verdict and the clip's key and NOTHING ELSE. Every other kind drops a
  // field it does not know; this one refuses the whole ask instead, so a
  // phone that tries to carry words along is told no rather than quietly
  // half-heard. "Not quite" sends the family to the details sheet, where
  // the desk checks what they type.
  if (kind === "name") {
    if (Object.keys(input).some((name) => name !== "verdict" && name !== "key")) {
      return refuse(400, "That request could not be read.");
    }

    const verdict = input["verdict"];
    const key = input["key"];

    if (typeof verdict !== "string" || !ASK_NAME_VERDICTS.includes(verdict) || typeof key !== "string" || !ASK_NAME_KEY.test(key)) {
      return refuse(400, "That request could not be read.");
    }

    return { ok: true, f: { verdict, key } };
  }

  if (kind === "cover") {
    const offer = typeof input["offer"] === "string" ? input["offer"].trim().toLowerCase() : "";
    const answer = input["answer"];

    if (!ASK_OFFER_ID.test(offer) || (answer !== "yes" && answer !== "no")) {
      return refuse(400, "That request could not be read.");
    }

    return { ok: true, f: { offer, answer } };
  }

  if (kind === "setup" && (input["car"] !== undefined || input["sheet"] !== undefined)) {
    return sheetFrom(input);
  }

  if (kind === "setup") {
    const out: Record<string, string> = {};

    const limits: [string, number][] = ASK_SETUP_PARTS.map((n): [string, number] => [n, ASK_MAX_SETUP_PART]);
    limits.push(["notes", ASK_MAX_SETUP_NOTES]);

    for (const [name, max] of limits) {
      const value = input[name];

      if (value === undefined) {
        continue;
      }

      if (typeof value !== "string") {
        return refuse(400, "That request could not be read.");
      }

      const cleaned = cleanAskText(value, max + 1);

      if (cleaned.length > max) {
        return refuse(400, `Keep each part under ${max} characters.`);
      }

      if (cleaned.length > 0) {
        out[name] = cleaned;
      }
    }

    if (Object.keys(out).length === 0) {
      return refuse(400, "Say what you changed.");
    }

    return { ok: true, f: out };
  }

  if (kind !== "details") {
    return refuse(400, "That request could not be read.");
  }

  // A junior's pronouns, about line and email are entered at the desk with a
  // parent (15 Nov 2026, plan 2.2) - their phone offers only the announcer
  // name. Any of them sent at all, even empty, is refused.
  if (junior && ASK_JUNIOR_DESK_ONLY.some((name) => input[name] !== undefined)) {
    return refuse(403, ASK_JUNIOR_DESK_WORDS);
  }

  const out: Record<string, string | boolean> = {};

  // Text fields: kept when sent as a string, even an empty one - an empty
  // string is the driver asking to clear it, which the desk still approves.
  const texts: readonly [string, number][] = [
    ["announcer", ASK_MAX_ANNOUNCER],
    ["pronouns", ASK_MAX_PRONOUNS],
    ["about", ASK_MAX_ABOUT],
  ];

  for (const [name, max] of texts) {
    const value = input[name];

    if (value === undefined) {
      continue;
    }

    if (typeof value !== "string") {
      return refuse(400, "That request could not be read.");
    }

    const cleaned = cleanAskText(value, max + 1);

    if (cleaned.length > max) {
      return refuse(400, `Keep that under ${max} characters.`);
    }

    out[name] = cleaned;
  }

  if (input["email"] !== undefined) {
    if (!withPin) {
      return refuse(403, "Changing your email needs your personal PIN - ask at the desk.");
    }

    if (typeof input["email"] !== "string") {
      return refuse(400, "That request could not be read.");
    }

    const email = cleanAskText(input["email"], ASK_MAX_EMAIL + 1);

    if (email.length > ASK_MAX_EMAIL || (email.length > 0 && !EMAIL.test(email))) {
      return refuse(400, "That email address does not look right.");
    }

    out["email"] = email;
  }

  if (input["emailMyNight"] !== undefined) {
    if (typeof input["emailMyNight"] !== "boolean") {
      return refuse(400, "That request could not be read.");
    }

    out["emailMyNight"] = input["emailMyNight"];
  }

  // PRIVACY CAN ONLY BE TURNED ON FROM A PHONE. Turning one off again is a
  // desk-only edit: a badge code passed around a group chat must not be
  // able to put a child's photo back online.
  for (const name of ["noPhoto", "noVideo", "initials"]) {
    const value = input[name];

    if (value === undefined) {
      continue;
    }

    if (value !== true) {
      return refuse(400, "Ask at the desk to undo this.");
    }

    out[name] = true;
  }

  if (Object.keys(out).length === 0) {
    return refuse(400, "There is nothing to change.");
  }

  // Recorded, not judged: "I'm a parent or guardian making this change".
  if (input["guardian"] === true) {
    out["guardian"] = true;
  }

  return { ok: true, f: out };
}

/** An optional one-line text field: absent stays absent, a string is cleaned and checked, anything else is unreadable. */
function textInto(out: Record<string, string>, input: Record<string, unknown>, name: string, max: number, words: string): AskCheck | undefined {
  const value = input[name];

  if (value === undefined) {
    return undefined;
  }

  if (typeof value !== "string") {
    return refuse(400, "That request could not be read.");
  }

  const cleaned = name === "notes" ? cleanAskNotes(value, max + 1) : cleanAskText(value, max + 1);

  if (cleaned.length > max) {
    return refuse(400, `Keep the ${words} under ${max} characters.`);
  }

  out[name] = cleaned;
  return undefined;
}

/** An id the phone must send: lower-case 32 hex. */
function idFrom(input: Record<string, unknown>, name: string): string {
  const value = input[name];
  const id = typeof value === "string" ? value.trim().toLowerCase() : "";

  return ASK_OBJECT_ID.test(id) ? id : "";
}

/** One of their own packs: added, edited, retired, back in use or removed. */
function packEditFrom(input: Record<string, unknown>): AskCheck {
  const op = typeof input["op"] === "string" ? input["op"] : "";
  const pack = idFrom(input, "pack");

  if (!PACK_OPS.includes(op) || pack === "") {
    return refuse(400, "That request could not be read.");
  }

  const out: Record<string, string> = { op, pack };

  if (op === "add" || op === "edit") {
    for (const [name, max, words] of [
      ["label", ASK_MAX_PACK_LABEL, "label"],
      ["chem", ASK_MAX_PACK_CHEM, "type"],
      ["notes", ASK_MAX_NOTES, "notes"],
    ] as const) {
      const bad = textInto(out, input, name, max, words);

      if (bad !== undefined) {
        return bad;
      }
    }

    if (op === "add" && (out["label"] ?? "") === "") {
      return refuse(400, "Give the pack a label - what is written on it.");
    }
  }

  return { ok: true, f: out };
}

/** One of their own cars, every field the Garage has that a driver can change. */
function carFrom(input: Record<string, unknown>): AskCheck {
  const op = typeof input["op"] === "string" ? input["op"] : "";
  const car = idFrom(input, "car");

  if (!CAR_OPS.includes(op) || car === "") {
    return refuse(400, "That request could not be read.");
  }

  const out: Record<string, string> = { op, car };

  if (op === "add" || op === "edit") {
    for (const [name, max, words] of [
      ["name", ASK_MAX_CAR_NAME, "name"],
      ["chassisOther", ASK_MAX_CAR_NAME, "chassis name"],
      ["cls", ASK_MAX_CAR_CLASS, "class"],
      ["body", ASK_MAX_CAR_BODY, "bodyshell"],
      ["number", ASK_MAX_CAR_NUMBER, "race number"],
      ["livery", ASK_MAX_CAR_LIVERY, "livery"],
      ["colours", ASK_MAX_CAR_COLOURS, "colours"],
      ["notes", ASK_MAX_NOTES, "notes"],
    ] as const) {
      const bad = textInto(out, input, name, max, words);

      if (bad !== undefined) {
        return bad;
      }
    }

    // The announcer reads a livery out (28 Nov 2026), so a rude one is
    // turned away here, as a crew name is, rather than at the desk.
    if (crewRude(out["livery"] ?? "")) {
      return refuse(400, CREW_RUDE_WORDS);
    }

    if (input["chassis"] !== undefined) {
      const chassis = typeof input["chassis"] === "string" ? input["chassis"].trim().toLowerCase() : "-";

      if (chassis !== "" && !ASK_OBJECT_ID.test(chassis)) {
        return refuse(400, "Pick the chassis from the list.");
      }

      out["chassis"] = chassis;
    }

    if (op === "add" && (out["name"] ?? "") === "") {
      return refuse(400, "Give the car a name.");
    }
  }

  if (op === "cover" || op === "unphoto") {
    const photo = typeof input["photo"] === "string" ? input["photo"].trim().toLowerCase() : "";

    if (!ASK_PHOTO_ID.test(photo)) {
      return refuse(400, "Which photo?");
    }

    out["photo"] = photo;
  }

  return { ok: true, f: out };
}

/**
 * A whole setup sheet from the phone: the car, its sheet, the race it was
 * run in, a note and one "v.<field id>" per value. The relay checks only
 * the shape - the laptop holds the sheet and has the last word on which
 * fields and options are real.
 */
function sheetFrom(input: Record<string, unknown>): AskCheck {
  const car = idFrom(input, "car");

  if (car === "") {
    return refuse(400, "Which car is this setup for?");
  }

  const out: Record<string, string> = { car };

  for (const name of ["sheet", "race", "entry"]) {
    if (input[name] === undefined || input[name] === "") {
      continue;
    }

    const id = idFrom(input, name);

    if (id === "") {
      return refuse(400, "That request could not be read.");
    }

    out[name] = id;
  }

  const bad = textInto(out, input, "notes", ASK_MAX_NOTES, "notes");

  if (bad !== undefined) {
    return bad;
  }

  let values = 0;

  for (const [name, value] of Object.entries(input)) {
    if (!name.startsWith("v.")) {
      continue;
    }

    if (!ASK_FIELD_ID.test(name.slice(2)) || typeof value !== "string") {
      return refuse(400, "That request could not be read.");
    }

    const cleaned = cleanAskText(value, ASK_MAX_SHEET_VALUE + 1);

    if (cleaned.length > ASK_MAX_SHEET_VALUE) {
      return refuse(400, `Keep each value under ${ASK_MAX_SHEET_VALUE} characters.`);
    }

    if (cleaned === "") {
      continue;
    }

    values += 1;

    if (values > ASK_MAX_SHEET_VALUES) {
      return refuse(400, "That sheet has too many values.");
    }

    out[name] = cleaned;
  }

  // A car whose chassis has no sheet: the short log's five parts, on that car.
  if (out["sheet"] === undefined) {
    for (const name of ASK_SETUP_PARTS) {
      const bad = textInto(out, input, name, ASK_MAX_SETUP_PART, "part");

      if (bad !== undefined) {
        return bad;
      }

      if (out[name] === "") {
        delete out[name];
      } else if (out[name] !== undefined) {
        values += 1;
      }
    }
  }

  if (values === 0 && (out["notes"] ?? "") === "") {
    return refuse(400, "Fill in at least one part of the sheet.");
  }

  return { ok: true, f: out };
}

/** A stored ask read back, field by field - or undefined for anything that is not one. */
export function asDriverAsk(value: unknown): DriverAskBody | undefined {
  if (typeof value !== "object" || value === null || Array.isArray(value)) {
    return undefined;
  }

  const v = value as Record<string, unknown>;
  const b = v["b"];
  const k = v["k"];
  const proof = v["v"];
  const f = v["f"];
  const at = v["at"];

  if (
    typeof b !== "string" || !/^[0-9a-f]{20}$/.test(b)
    || typeof k !== "string" || !(DRIVER_ASK_KINDS as readonly string[]).includes(k)
    || (proof !== "pin" && proof !== "badge")
    || typeof f !== "object" || f === null || Array.isArray(f)
    || typeof at !== "string"
  ) {
    return undefined;
  }

  const fields: Record<string, string | boolean> = {};

  for (const [name, field] of Object.entries(f as Record<string, unknown>)) {
    if (typeof field === "string" || typeof field === "boolean") {
      fields[name] = field;
    }
  }

  return { b, k: k as DriverAskKind, v: proof, f: fields, at };
}

/*
 * THE DRIVER'S OWN CREW (15 Nov 2026, plans/driver-crew-plan.md 2.3-2.5
 * and 5). A "crew" ask's fields, all optional, at least one present; a
 * present "" asks to clear it:
 *
 *   pName, tName       the Team Principal's and Technical Lead's made-up names
 *   pSay, tSay         how each name is said, when not as spelled (19 Nov 2026)
 *   pVoice, tVoice     "" (the club's own voice) or a voice key off driverme
 *   goal, thanks, car  the three broadcast notes
 *
 * The whole kind needs the personal PIN: the badge code is printed on a
 * lanyard, and what is typed here is said over the PA and the stream. A
 * junior's notes are never taken from a phone at all (15 Nov 2026): they
 * are typed at the desk with a parent there. A junior may still pick their
 * crew's names and voices.
 */

export const ASK_MAX_CREW_NAME = 24;
/** A crew name's "said as" spelling (19 Nov 2026): pSay, tSay. The same letters as a name. */
export const ASK_MAX_CREW_SAY = 40;
export const ASK_MAX_CREW_GOAL = 80;
export const ASK_MAX_CREW_THANKS = 80;
export const ASK_MAX_CREW_CAR = 120;

/** A voice the club lets drivers pick, as the laptop keys it: twelve hex. */
export const CREW_VOICE_KEY = /^[0-9a-f]{12}$/;

/** The most voices driverme's crew.voices may list, and the longest name each may have. */
export const CREW_MAX_VOICES = 200;
export const CREW_MAX_VOICE_NAME = 60;
const CREW_MAX_SAMPLE_URL = 500;

/** Letters of any script (with their accents), spaces, hyphens, apostrophes and full stops. */
const CREW_NAME = /^[\p{L}\p{M} '’.-]*$/u;

/**
 * The obvious ones, whole words, any case. Not a filter - the desk is the
 * real check (plan 5.2.6) - just enough that "Principal: Mr Poopypants"
 * is turned away on the phone rather than at the desk.
 */
const CREW_RUDE = new Set([
  "poo", "poos", "pooey", "poop", "poops", "poopy", "poopypants", "poopyhead", "fart", "farts", "farty", "farting", "farted",
  "bum", "bums", "bumhole", "butt", "butthole", "turd", "turds", "piss", "pissed", "pissing",
  "shit", "shits", "shite", "shitty", "crap", "crappy", "fuck", "fucks", "fucking", "fucker", "cunt", "twat",
  "wank", "wanker", "bollocks", "bastard", "bitch", "dickhead", "cock", "prick", "arse", "arsehole", "ass", "asshole",
  "tits", "knob", "knobhead", "slag", "boobs",
]);

/** Whether a name or note has one of CREW_RUDE in it as a whole word. */
export function crewRude(text: string): boolean {
  return text.toLowerCase().split(/[^\p{L}\p{M}]+/u).some((word) => word !== "" && CREW_RUDE.has(word));
}

const CREW_RUDE_WORDS = "Please pick something else - the desk would have to turn that down.";

/** Said to a phone that sent an under-13's crew names (15 Nov 2026). */
export const CREW_UNDER13_NAMES = "Your crew's names are picked at the desk, with a parent there.";

function crewAskFrom(input: Record<string, unknown>, withPin: boolean, junior: boolean, notesOff = false, under13 = false): AskCheck {
  if (!withPin) {
    return refuse(403, "Your crew needs your personal PIN - ask at the desk.");
  }

  const out: Record<string, string | boolean> = {};

  for (const name of ["pName", "tName", "pSay", "tSay"]) {
    const value = input[name];

    if (value === undefined) {
      continue;
    }

    if (typeof value !== "string") {
      return refuse(400, "That request could not be read.");
    }

    const say = name === "pSay" || name === "tSay";
    const max = say ? ASK_MAX_CREW_SAY : ASK_MAX_CREW_NAME;
    const cleaned = cleanAskText(value, max + 1);

    if (cleaned.length > max) {
      return refuse(400, say ? `Keep a "said as" under ${max} characters.` : `Keep a crew name under ${max} characters.`);
    }

    if (!CREW_NAME.test(cleaned)) {
      return refuse(400, say
        ? 'A "said as" can only have letters, spaces, hyphens and apostrophes.'
        : "A crew name can only have letters, spaces, hyphens and apostrophes.");
    }

    if (crewRude(cleaned)) {
      return refuse(400, CREW_RUDE_WORDS);
    }

    out[name] = cleaned;
  }

  for (const name of ["pVoice", "tVoice"]) {
    const value = input[name];

    if (value === undefined) {
      continue;
    }

    const key = typeof value === "string" ? value.trim().toLowerCase() : "-";

    if (key !== "" && !CREW_VOICE_KEY.test(key)) {
      return refuse(400, "Pick a voice from the list.");
    }

    out[name] = key;
  }

  const notes: readonly [string, number][] = [
    ["goal", ASK_MAX_CREW_GOAL],
    ["thanks", ASK_MAX_CREW_THANKS],
    // "story", not "car": "car" is already a garage ask's field on the
    // laptop (a car id, 40 characters), and one name for two things would
    // cut a car's story to forty.
    ["story", ASK_MAX_CREW_CAR],
  ];

  for (const [name, max] of notes) {
    const value = input[name];

    if (value === undefined) {
      continue;
    }

    if (typeof value !== "string") {
      return refuse(400, "That request could not be read.");
    }

    const cleaned = cleanAskText(value, max + 1);

    if (cleaned.length > max) {
      return refuse(400, `Keep that under ${max} characters.`);
    }

    if (crewRude(cleaned)) {
      return refuse(400, CREW_RUDE_WORDS);
    }

    out[name] = cleaned;
  }

  if (Object.keys(out).length === 0) {
    return refuse(400, "There is nothing to change.");
  }

  // An under-13's crew names come only from the desk, with a parent there
  // (15 Nov 2026, children's privacy plan 2.1). Voices and clearing a name
  // are fine: neither puts a child's words on the PA.
  if (under13 && ["pName", "tName", "pSay", "tSay"].some((name) => typeof out[name] === "string" && out[name] !== "")) {
    return refuse(403, CREW_UNDER13_NAMES);
  }

  // A junior's notes are typed at the desk, never sent from a phone - with
  // or without a parent's tick (15 Nov 2026: "Juniors can send notes from
  // their phone" and the guardian tick it used were removed). Clearing one
  // is fine: an empty note says nothing. The guardian tick is not passed on.
  if ((junior || notesOff) && notes.some(([name]) => typeof out[name] === "string" && out[name] !== "")) {
    return refuse(403, "Your notes are filled in at the desk, with a parent there. Ask at the desk.");
  }

  return { ok: true, f: out };
}

/** One role's crew member as driverme has it. */
export interface CrewMember {
  readonly name: string;
  /** How the name is said, when not as spelled (19 Nov 2026); absent for as spelled. */
  readonly say?: string;
  readonly voice: string;
}

/**
 * A voice the driver may pick: key, display name, and an https sample clip
 * when there is one - or h, when the club's PC left a sample of it on this
 * relay under its key (19 Nov 2026, crewsamples.ts).
 */
export interface CrewVoice {
  readonly k: string;
  readonly n: string;
  readonly s?: string;
  readonly h?: true;
}

/** driverme's optional crew, as the relay hands it to a phone (voices from the document's crewVoices). */
export interface CrewDoc {
  readonly junior: boolean;
  /**
   * Under 13, or a junior with no age band (15 Nov 2026): crew names are
   * picked at the desk. Only present when true. A crew from a laptop too
   * old to send it counts a junior as under 13 - the strictest rules.
   */
  readonly under13?: true;
  /** False when this driver's notes are typed at the desk, not sent from a phone. */
  readonly notes: boolean;
  readonly principal: CrewMember;
  readonly tech: CrewMember;
  /**
   * Each note's text - or, for a junior whose parent has not agreed yet,
   * only whether it is set (15 Nov 2026, plan 1.5): the laptop never sends
   * a child's words online before then, and the phone says "set at the desk".
   */
  readonly goal: string | boolean;
  readonly thanks: string | boolean;
  readonly car: string | boolean;
  readonly voices: readonly CrewVoice[];
  readonly repick?: true;
}

function crewMemberFrom(value: unknown): CrewMember | undefined {
  if (typeof value !== "object" || value === null || Array.isArray(value)) {
    return undefined;
  }

  const v = value as Record<string, unknown>;
  const voice = v["voice"];

  if (typeof v["name"] !== "string" || typeof voice !== "string" || (voice !== "" && !CREW_VOICE_KEY.test(voice))) {
    return undefined;
  }

  // A laptop from before "said as" sends none, and "" is as spelled: left out.
  const say = typeof v["say"] === "string" ? cleanAskText(v["say"], ASK_MAX_CREW_SAY) : "";
  const name = cleanAskText(v["name"], ASK_MAX_CREW_NAME);

  return say !== "" && CREW_NAME.test(say) ? { name, say, voice } : { name, voice };
}

function sampleFrom(value: unknown): string | undefined {
  if (typeof value !== "string" || value.length > CREW_MAX_SAMPLE_URL) {
    return undefined;
  }

  try {
    const url = new URL(value);
    return url.protocol === "https:" && url.username === "" && url.password === "" ? url.href : undefined;
  } catch {
    return undefined;
  }
}

/**
 * The voices drivers may pick, as driverme lists them ONCE at its top level
 * (crewVoices, beside drivers - the document is 512 KB for every driver, so
 * the list is not repeated in each entry). Entries that will not read are
 * left out one by one; at most CREW_MAX_VOICES, names cut to
 * CREW_MAX_VOICE_NAME, and a sample kept only when it is an https address.
 * Anything that is not a list reads as no voices.
 */
export function crewVoicesFrom(value: unknown): CrewVoice[] {
  const voices: CrewVoice[] = [];

  if (!Array.isArray(value)) {
    return voices;
  }

  const seen = new Set<string>();

  for (const entry of value as unknown[]) {
    if (voices.length >= CREW_MAX_VOICES) {
      break;
    }

    if (typeof entry !== "object" || entry === null || Array.isArray(entry)) {
      continue;
    }

    const e = entry as Record<string, unknown>;
    const k = e["k"];
    const n = cleanAskText(e["n"], CREW_MAX_VOICE_NAME);

    if (typeof k !== "string" || !CREW_VOICE_KEY.test(k) || seen.has(k) || n === "") {
      continue;
    }

    seen.add(k);
    const s = sampleFrom(e["s"]);
    voices.push(s !== undefined ? { k, n, s } : e["h"] === true ? { k, n, h: true } : { k, n });
  }

  return voices;
}

/**
 * One driver's crew in driverme, checked field by field - or undefined when
 * it is absent or will not read, which drops the whole of it: a phone is
 * never handed a half-made crew to send asks against. `voices` is the
 * document's own list, already checked by crewVoicesFrom, handed on as the
 * crew's voices so the phone reads them in one place.
 */
export function crewFrom(value: unknown, voices: readonly CrewVoice[] = []): CrewDoc | undefined {
  if (typeof value !== "object" || value === null || Array.isArray(value)) {
    return undefined;
  }

  const v = value as Record<string, unknown>;
  const principal = crewMemberFrom(v["principal"]);
  const tech = crewMemberFrom(v["tech"]);
  const goal = v["goal"] ?? "";
  const thanks = v["thanks"] ?? "";
  const car = v["car"] ?? "";
  const junior = v["junior"];

  const note = (value: unknown, max: number): string | boolean | undefined =>
    typeof value === "boolean" ? value : typeof value === "string" ? cleanAskText(value, max) : undefined;
  const goalNote = note(goal, ASK_MAX_CREW_GOAL);
  const thanksNote = note(thanks, ASK_MAX_CREW_THANKS);
  const carNote = note(car, ASK_MAX_CREW_CAR);

  if (typeof junior !== "boolean" || principal === undefined || tech === undefined
    || goalNote === undefined || thanksNote === undefined || carNote === undefined) {
    return undefined;
  }

  return {
    junior,
    // A junior's notes are never sent from a phone, whatever the document says.
    notes: v["notes"] !== false && !junior,
    principal,
    tech,
    goal: goalNote,
    thanks: thanksNote,
    car: carNote,
    voices: voices.slice(0, CREW_MAX_VOICES),
    ...(v["repick"] === true ? { repick: true as const } : {}),
    ...(v["under13"] === true || (junior && v["under13"] === undefined) ? { under13: true as const } : {}),
  };
}

/**
 * One driver's driverme entry as a phone is handed it: as the laptop
 * published it, but with crew checked by crewFrom - and gone when that
 * will not read it - and the document's voice list attached to it as
 * crew.voices.
 */
export function meEntryForPhone(entry: Readonly<Record<string, unknown>>, voices: readonly CrewVoice[] = []): Record<string, unknown> {
  const { crew, ...rest } = entry;
  const checked = crew === undefined ? undefined : crewFrom(crew, voices);
  return checked === undefined ? rest : { ...rest, crew: checked };
}
