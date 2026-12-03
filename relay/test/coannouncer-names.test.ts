import type { Server } from "node:http";
import assert from "node:assert/strict";
import { afterEach, beforeEach, describe, it } from "node:test";
import { Relay } from "../src/server.js";
import { MemoryStore } from "../src/store.js";
import { MemoryClipVault } from "../src/clips.js";
import { mkdtemp, readdir, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { DiskNameClipVault, MemoryNameClipVault, NAME_CLIP_KEEP_MS, NAME_CLIP_MAX_BYTES, NAME_CLIP_MAX_PER_CLUB, type NameClipMeta } from "../src/nameclips.js";
import { askFieldsFrom, DRIVER_ASK_KINDS, DRIVER_WRITE_KINDS, isWriteKind } from "../src/driverasks.js";
import { ROBOTS_TXT } from "../src/privacy.js";
import { nightPage } from "../src/pages.js";
import { ACME_TOKEN, BROOK_TOKEN, call, tenants } from "./helpers.js";
import { API, BILL, OFF, SAM, checkinDoc, publish, setSwitch, type DriverHarness } from "./driverexp-r1-helpers.js";
import { FakePage, pageParts, type Answerer } from "./driverexp-rp1-fakepage.js";

/**
 * FAMILIES CONFIRM NAMES (3 Dec 2026, co-announcer plan phase 3c): the
 * laptop sends each checked-in driver's name as HeatCaller says it; the
 * driver's own night answer offers it (that badge only, only while asks are
 * open); the phone plays it and sends "name" - right or not quite, and the
 * clip's key, nothing typed. See nameclips.ts.
 */

const KEY = "0123456789ab";
const KEY2 = "ba9876543210";

interface NameHarness extends DriverHarness {
  readonly names: MemoryNameClipVault;
}

async function startNames(): Promise<NameHarness> {
  let clock = Date.parse("2026-12-03T19:00:00.000Z");
  const store = new MemoryStore();
  const clips = new MemoryClipVault();
  const names = new MemoryNameClipVault();
  const relay = new Relay({ store, tenants: tenants(), now: () => new Date(clock), log: () => {}, clips, nameClips: names });
  const server: Server = relay.listen(0, "127.0.0.1");
  await new Promise<void>((resolve) => server.once("listening", resolve));
  const address = server.address();

  if (address === null || typeof address === "string") {
    throw new Error("The test server did not get a port.");
  }

  return {
    base: `http://127.0.0.1:${address.port}`,
    store,
    relay,
    clips,
    names,
    advance: (ms) => {
      clock += ms;
    },
    close: () => new Promise<void>((resolve) => server.close(() => resolve())),
  };
}

/** An ID3-tagged "mp3" - enough for the sniff. */
function mp3(size = 3000, fill = 9): Buffer {
  const bytes = Buffer.alloc(size, fill);
  bytes.write("ID3", 0, "latin1");
  return bytes;
}

let h: NameHarness;

beforeEach(async () => {
  h = await startNames();
});

afterEach(async () => {
  await h.close();
});

async function putName(
  badge: string,
  options: { token?: string | null; key?: string; body?: Buffer } = {},
): Promise<{ status: number; json: Record<string, unknown> }> {
  const headers: Record<string, string> = { "content-type": "audio/mpeg" };

  if (options.token !== null) {
    headers["authorization"] = `Bearer ${options.token ?? ACME_TOKEN}`;
  }

  const response = await fetch(`${h.base}${API}/name/${badge}?key=${options.key ?? KEY}`, {
    method: "PUT",
    headers,
    body: new Uint8Array(options.body ?? mp3()),
  });

  return { status: response.status, json: JSON.parse(await response.text()) as Record<string, unknown> };
}

/** The relay's clubs with a name clip upload being read. */
const inFlight = (): Set<string> => (h.relay as unknown as { nameClipUploadsInFlight: Set<string> }).nameClipUploadsInFlight;

/** Waits, a turn at a time, until the relay is in the state a test needs - never on a guess of how long. */
async function until(test: () => boolean | Promise<boolean>): Promise<void> {
  for (let n = 0; n < 500; n++) {
    if (await test()) return;
    await new Promise((resolve) => setTimeout(resolve, 5));
  }

  throw new Error("The relay never got there.");
}

/** An upload whose body stops after its first kilobyte until released. */
function gatedUpload(path: string, method: string): { release: () => void; done: Promise<Response> } {
  const bytes = mp3(200_000);
  let release!: () => void;
  const gate = new Promise<void>((resolve) => { release = resolve; });
  const body = new ReadableStream<Uint8Array>({
    async start(controller) {
      controller.enqueue(new Uint8Array(bytes.subarray(0, 1000)));
      await gate;
      controller.enqueue(new Uint8Array(bytes.subarray(1000)));
      controller.close();
    },
  });
  const headers = { authorization: `Bearer ${ACME_TOKEN}`, "content-type": "audio/mpeg" };
  const done = fetch(`${h.base}${path}`, { method, headers, body, duplex: "half" } as RequestInit);
  return { release, done };
}

const listNames = (token = ACME_TOKEN) => call(h, "GET", `${API}/names`, { token });
const nightOf = (id: string) => call(h, "POST", `${API}/night`, { json: { id } });
const ask = (id: string, f: unknown) => call(h, "POST", `${API}/driver/ask`, { json: { id, kind: "name", f } });

/** Nights open, check-in published with Sam and Bill on it, asks open, and a night page for each. */
async function openAll(): Promise<void> {
  await setSwitch(h, "nights/open", true);
  assert.equal((await publish(h, "checkin", checkinDoc())).status, 200);
  await setSwitch(h, "driver/open", true);

  for (const badge of [SAM, BILL]) {
    await h.store.putItem("acme-rc", "nights", badge, { seq: 1, publishedAt: "2026-12-03T19:00:00.000Z", body: { driver: badge === SAM ? "Sam Parker" : "Bill Travers", races: [] } });
  }
}

describe("the laptop's upload", () => {
  it("is refused without a token, with another club's, while nights are closed, for a non-mp3 and when too big", async () => {
    // Nights closed (never opened).
    const closed = await putName(SAM);
    assert.equal(closed.status, 403);
    assert.match(String(closed.json["error"]), /not offering drivers their own night/);

    await openAll();

    assert.equal((await putName(SAM, { token: null })).status, 401);
    assert.equal((await putName(SAM, { token: BROOK_TOKEN })).status, 403);
    assert.equal((await putName(SAM, { body: Buffer.from("<html>not audio</html>") })).status, 400);
    assert.equal((await putName(SAM, { body: mp3(NAME_CLIP_MAX_BYTES + 1) })).status, 413);
    assert.equal((await putName("not-a-badge")).status, 400);
    assert.equal((await putName(SAM, { key: "0123456789AB" })).status, 400, "the key is lowercase hex only");
    assert.equal((await putName(SAM, { key: "0123" })).status, 400);

    assert.deepEqual(await h.names.list("acme-rc"), [], "nothing refused was kept");

    const ok = await putName(SAM);
    assert.equal(ok.status, 200);
    assert.deepEqual(ok.json, { ok: true });
  });

  it("replaces a badge's clip, file and all, and lists badge to key", async () => {
    await openAll();
    assert.equal((await putName(SAM, { key: KEY, body: mp3(3000, 1) })).status, 200);
    const first = (await h.names.list("acme-rc"))[0] as NameClipMeta;

    assert.equal((await putName(SAM, { key: KEY2, body: mp3(3000, 2) })).status, 200);
    assert.equal((await putName(BILL, { key: KEY })).status, 200);

    const held = await h.names.list("acme-rc");
    assert.equal(held.filter((c) => c.badge === SAM).length, 1, "one clip per badge");
    assert.equal(await h.names.read("acme-rc", first.id), undefined, "the old file is gone");
    assert.notEqual(held.find((c) => c.badge === SAM)?.id, first.id, "a fresh id for the new clip");

    const list = await listNames();
    assert.equal(list.status, 200);
    assert.deepEqual(list.body, { ok: true, names: { [SAM]: KEY2, [BILL]: KEY } });

    assert.equal((await call(h, "GET", `${API}/names`)).status, 401);
    assert.equal((await listNames(BROOK_TOKEN)).status, 403);
  });

  it("deletes one badge's clip, or all of them, with the token only", async () => {
    await openAll();
    await putName(SAM);
    await putName(BILL, { key: KEY2 });

    assert.equal((await call(h, "DELETE", `${API}/name/${SAM}`)).status, 401);
    assert.equal((await call(h, "DELETE", `${API}/name/${SAM}`, { token: BROOK_TOKEN })).status, 403);

    assert.equal((await call(h, "DELETE", `${API}/name/${SAM}`, { token: ACME_TOKEN })).status, 200);
    assert.deepEqual((await listNames()).body.names, { [BILL]: KEY2 });
    assert.equal((await call(h, "DELETE", `${API}/name/${SAM}`, { token: ACME_TOKEN })).status, 200, "already gone is fine");

    assert.equal((await call(h, "DELETE", `${API}/names`, { token: ACME_TOKEN })).status, 200);
    assert.deepEqual((await listNames()).body.names, {});
    assert.deepEqual(await h.names.list("acme-rc"), []);
  });

  it("keeps no more than the club's cap of badges, but a replacement always fits", async () => {
    await openAll();

    for (let n = 0; n < NAME_CLIP_MAX_PER_CLUB; n++) {
      const badge = n.toString(16).padStart(20, "0");
      await h.names.put("acme-rc", { id: n.toString(16).padStart(32, "0"), badge, key: KEY, at: "2026-12-03T18:00:00.000Z" }, mp3());
    }

    assert.equal((await putName(SAM)).status, 507);
    assert.equal((await putName("0".repeat(20), { key: KEY2 })).status, 200, "a badge already held is replaced");
  });

  it("is still refused, to the Allow list's word, at any other address", async () => {
    const answer = await call(h, "PUT", `${API}/whoami`, { token: ACME_TOKEN, json: {} });
    assert.equal(answer.status, 405);
  });
});

describe("the clips on disk", () => {
  it("put, list, meta, read, remove, removeClub and listClubs, and a hand-edited meta ignored", async () => {
    const dir = await mkdtemp(join(tmpdir(), "relay-nameclips-"));

    try {
      const vault = new DiskNameClipVault(dir);
      const one: NameClipMeta = { id: "a".repeat(32), badge: SAM, key: KEY, at: "2026-12-03T19:00:00.000Z" };
      const two: NameClipMeta = { id: "b".repeat(32), badge: BILL, key: KEY2, at: "2026-12-03T19:01:00.000Z" };

      assert.deepEqual(await vault.list("acme-rc"), []);
      assert.deepEqual(await vault.listClubs(), []);

      await vault.put("acme-rc", one, mp3(500, 1));
      await vault.put("acme-rc", two, mp3(600, 2));
      assert.deepEqual((await vault.list("acme-rc")).sort((a, b) => (a.id < b.id ? -1 : 1)), [one, two]);
      // WHY (3 Dec 2026, review of phase 3c): the list is kept between
      // reads now, so a put after a read must still show at once.
      const three: NameClipMeta = { id: "c".repeat(32), badge: "1".repeat(20), key: KEY, at: "2026-12-03T19:02:00.000Z" };
      await vault.put("acme-rc", three, mp3(400, 3));
      assert.equal((await vault.list("acme-rc")).length, 3, "a put drops the kept list");
      await vault.remove("acme-rc", three.id);
      assert.equal((await vault.list("acme-rc")).length, 2);
      assert.deepEqual(await vault.meta("acme-rc", one.id), one);
      assert.deepEqual(await vault.read("acme-rc", two.id), mp3(600, 2));
      assert.equal(await vault.read("acme-rc", "../../etc"), undefined);
      assert.deepEqual(await vault.listClubs(), ["acme-rc"]);
      assert.ok((await readdir(join(dir, ".nameclips"))).includes("acme-rc"), "under the dot folder");

      // A meta edited by hand into something that is not one is not trusted.
      await writeFile(join(dir, ".nameclips", "acme-rc", `${one.id}.json`), JSON.stringify({ ...one, key: "<script>" }), "utf8");
      assert.equal(await vault.meta("acme-rc", one.id), undefined);
      // The list is kept per club (only this relay writes the folder), so a
      // hand edit is seen by a relay started afresh.
      assert.deepEqual(await new DiskNameClipVault(dir).list("acme-rc"), [two]);

      await vault.remove("acme-rc", two.id);
      assert.ok(!(await vault.list("acme-rc")).some((m) => m.id === two.id), "a removed clip leaves the kept list at once");
      assert.equal(await vault.read("acme-rc", two.id), undefined, "the mp3 goes with its meta");
      assert.equal(await vault.meta("acme-rc", two.id), undefined);

      await vault.removeClub("acme-rc");
      assert.deepEqual(await vault.list("acme-rc"), []);
      assert.deepEqual(await vault.listClubs(), []);
    } finally {
      await rm(dir, { recursive: true, force: true });
    }
  });
});

describe("the served clip", () => {
  it("is audio, private, kept out of search, and robots.txt says so too", async () => {
    await openAll();
    await putName(SAM, { body: mp3(4000, 7) });
    const url = (await nightOf(SAM)).body.nameClip.url as string;
    assert.match(url, /^\/c\/acme-rc\/name\/[0-9a-f]{32}\.mp3$/);

    const response = await fetch(`${h.base}${url}`);
    assert.equal(response.status, 200);
    assert.equal(response.headers.get("content-type"), "audio/mpeg");
    assert.equal(response.headers.get("cache-control"), "private");
    assert.equal(response.headers.get("x-robots-tag"), "noindex");
    assert.deepEqual(Buffer.from(await response.arrayBuffer()), mp3(4000, 7));

    const missing = await fetch(`${h.base}/c/acme-rc/name/${"f".repeat(32)}.mp3`);
    assert.equal(missing.status, 404);
    assert.equal(missing.headers.get("x-robots-tag"), "noindex");

    assert.match(ROBOTS_TXT, /^Disallow: \/c\/\*\/name\/$/m);
    const robots = await call(h, "GET", "/robots.txt");
    assert.match(robots.text, /^Disallow: \/c\/\*\/name\/$/m);
  });
});

describe("the driver's night answer", () => {
  it("carries the clip for its own badge only, with the key", async () => {
    await openAll();
    await putName(SAM, { key: KEY });
    const sam = (await h.names.list("acme-rc"))[0] as NameClipMeta;

    const mine = await nightOf(SAM);
    assert.equal(mine.status, 200);
    assert.deepEqual(mine.body.nameClip, { url: `/c/acme-rc/name/${sam.id}.mp3`, key: KEY });

    const bills = await nightOf(BILL);
    assert.equal(bills.status, 200);
    assert.equal(bills.body.asksOpen, true);
    assert.equal(bills.body.nameClip, undefined, "never another driver's");
  });

  it("carries it only while asks are allowed", async () => {
    await openAll();
    await putName(SAM);
    assert.ok((await nightOf(SAM)).body.nameClip);

    // Asks closed: no asks, no clip.
    await setSwitch(h, "driver/open", false);
    const shut = await nightOf(SAM);
    assert.equal(shut.status, 200);
    assert.equal(shut.body.asksOpen, undefined);
    assert.equal(shut.body.nameClip, undefined);
    await setSwitch(h, "driver/open", true);

    // Off tonight's check-in list: the same.
    assert.equal((await publish(h, "checkin", checkinDoc({ drivers: [{ id: BILL, name: "Bill Travers", className: "GT", number: "", checkedIn: true, photo: "" }] }))).status, 200);
    const off = await nightOf(SAM);
    assert.equal(off.body.asksOpen, undefined);
    assert.equal(off.body.nameClip, undefined);

    // And the live-only poll never carries it.
    await publish(h, "checkin", checkinDoc());
    const poll = await call(h, "POST", `${API}/night`, { json: { id: SAM, part: "live" } });
    assert.equal(poll.body.nameClip, undefined);
  });
});

describe("deleting name clips", () => {
  it("goes on Forget this driver, that driver's only", async () => {
    await openAll();
    await putName(SAM);
    await putName(BILL);

    const forget = await call(h, "POST", `${API}/driver/forget`, { token: ACME_TOKEN, json: { badges: [SAM] } });
    assert.equal(forget.status, 200);
    assert.deepEqual((await h.names.list("acme-rc")).map((c) => c.badge), [BILL]);
  });

  it("goes when nights close, and when the club deletes everything", async () => {
    await openAll();
    await putName(SAM);
    await setSwitch(h, "nights/open", false);
    assert.deepEqual(await h.names.list("acme-rc"), []);

    await openAll();
    await putName(SAM);
    assert.equal((await call(h, "DELETE", "/api/v1/c/acme-rc", { token: ACME_TOKEN })).status, 200);
    assert.deepEqual(await h.names.list("acme-rc"), []);
  });

  it("keeps nothing from an upload still arriving when nights close, and takes one upload at a time", async () => {
    await openAll();
    const upload = gatedUpload(`${API}/name/${SAM}?key=${KEY}`, "PUT");
    await until(() => inFlight().has("acme-rc"));

    // One at a time per club: a second while the first is still arriving waits its turn.
    assert.equal((await putName(BILL)).status, 429);

    await setSwitch(h, "nights/open", false);
    upload.release();

    assert.equal((await upload.done).status, 410);
    assert.deepEqual(await h.names.list("acme-rc"), []);
  });

  it("taking every name clip away never throws away a race clip on its way", async () => {
    await openAll();
    const clipId = "1".repeat(32);
    const upload = gatedUpload(`${API}/clip/${clipId}?driver=${SAM}&label=Q1`, "POST");
    await until(async () => (h.relay as unknown as { clipUploadsInFlight: number }).clipUploadsInFlight > 0);

    assert.equal((await call(h, "DELETE", `${API}/names`, { token: ACME_TOKEN })).status, 200);
    upload.release();

    assert.equal((await upload.done).status, 200);
    assert.equal((await h.clips.list("acme-rc")).length, 1);
  });

  it("goes a week after it arrived, by the hourly sweep - and is hidden the moment it is past its week", async () => {
    await openAll();
    await putName(SAM);
    const id = ((await h.names.list("acme-rc"))[0] as NameClipMeta).id;

    h.advance(NAME_CLIP_KEEP_MS - 60_000);
    assert.equal(await h.relay.sweepNameClips(), 0, "not yet");
    assert.ok((await nightOf(SAM)).body.nameClip);

    h.advance(120_000);
    assert.equal((await nightOf(SAM)).body.nameClip, undefined, "hidden before any sweep");
    assert.deepEqual((await listNames()).body.names, {});
    assert.equal((await fetch(`${h.base}/c/acme-rc/name/${id}.mp3`)).status, 404);

    assert.equal(await h.relay.sweepNameClips(), 1);
    assert.deepEqual(await h.names.list("acme-rc"), []);
  });
});

describe("the name ask", () => {
  it("is a write kind with exactly a verdict and the clip's key", () => {
    assert.ok((DRIVER_ASK_KINDS as readonly string[]).includes("name"));
    assert.ok((DRIVER_WRITE_KINDS as readonly string[]).includes("name"));
    assert.equal(isWriteKind("name"), true);

    assert.deepEqual(askFieldsFrom("name", { verdict: "right", key: KEY }, false), { ok: true, f: { verdict: "right", key: KEY } });
    assert.deepEqual(askFieldsFrom("name", { verdict: "notquite", key: KEY }, false), { ok: true, f: { verdict: "notquite", key: KEY } });

    for (const f of [
      { verdict: "wrong", key: KEY },
      { verdict: "Right", key: KEY },
      { verdict: "right", key: "0123456789AB" },
      { verdict: "right", key: "0123" },
      { verdict: "right" },
      { key: KEY },
      { verdict: "right", key: KEY, how: "it's SHAWN not SEAN" },
      { verdict: "notquite", key: KEY, m: "" },
      "right",
    ]) {
      const check = askFieldsFrom("name", f, false);
      assert.equal(check.ok, false, JSON.stringify(f));
    }
  });

  it("is taken with the badge alone, reaches the laptop as verdict and key, and stops at ten an hour", async () => {
    await openAll();

    // Sam has a personal PIN, and still needs none for this.
    const first = await ask(SAM, { verdict: "notquite", key: KEY });
    assert.equal(first.status, 200, JSON.stringify(first.body));
    assert.match(first.body.ref, /^[0-9A-F]{6}$/);

    const inbox = await call(h, "GET", `${API}/driver/inbox`, { token: ACME_TOKEN });
    assert.equal(inbox.status, 200);
    const item = inbox.body.items[0];
    assert.deepEqual({ b: item.b, k: item.k, v: item.v, f: item.f }, { b: SAM, k: "name", v: "badge", f: { verdict: "notquite", key: KEY } });
    assert.equal(typeof item.id, "string");
    assert.equal(typeof item.at, "string");

    assert.equal((await ask(SAM, { verdict: "right", key: KEY, how: "free words" })).status, 400);
    assert.equal((await ask(SAM, { verdict: "maybe", key: KEY })).status, 400);
    assert.equal((await ask(OFF, { verdict: "right", key: KEY })).status, 404, "not on the list");

    for (let n = 2; n <= 10; n++) {
      assert.equal((await ask(SAM, { verdict: n % 2 === 0 ? "right" : "notquite", key: KEY })).status, 200, `answer ${n}`);
    }

    const eleventh = await ask(SAM, { verdict: "right", key: KEY });
    assert.equal(eleventh.status, 429);
    assert.equal((await ask(BILL, { verdict: "right", key: KEY })).status, 200, "another badge has its own ten");

    h.advance(60 * 60 * 1000 + 1000);
    assert.equal((await ask(SAM, { verdict: "right", key: KEY })).status, 200, "an hour on, again");
  });
});

describe("the phone's block", () => {
  const CODE = "a1b2c3d4e5f60718293a";
  const NIGHT = { driver: "Sam Parker", title: "Club Night", when: "Thursday 3 December 2026", night: "2026-12-03", lines: [], races: [] };
  const CLIP = { url: `/c/acme-rc/name/${"c".repeat(32)}.mp3`, key: KEY };

  function me(): Record<string, unknown> {
    return { name: "Sam Parker", announcer: "", pronouns: "", about: "", email: "", emailMyNight: false, privacy: {}, pin: false };
  }

  function answerer(full: unknown, sent: Record<string, unknown>[]): Answerer {
    return async (url, body) => {
      if (url.endsWith("/night")) return { status: 200, body: body["part"] === "live" ? { ok: true } : full };
      if (url.endsWith("/checkin/one")) return { status: 409, body: { ok: false } };
      if (url.endsWith("/driver/ask")) {
        sent.push(body);
        return { status: 200, body: { ok: true, ref: "A1B2C3" } };
      }
      return { status: 404 };
    };
  }

  async function open(full: unknown, sent: Record<string, unknown>[] = []): Promise<FakePage> {
    const { html, script } = pageParts(nightPage("acme-rc", "Acme RC"));
    const page = new FakePage(html, answerer(full, sent), { hash: `#d=${CODE}` });
    // Storage kept apart, as the night forms tests keep it.
    page.run(`
      function __store() {
        const held = new Map();
        return { getItem: (k) => (held.has(k) ? held.get(k) : null), setItem: (k, v) => { held.set(k, String(v)); }, removeItem: (k) => { held.delete(k); } };
      }
      globalThis.localStorage = __store();
      globalThis.sessionStorage = __store();
    `);
    page.run(script);
    await page.settle();
    return page;
  }

  it("shows under How you're called only when the night answer has the clip", async () => {
    const without = await open({ ok: true, night: NIGHT, me: me(), asksOpen: true });
    assert.match(without.get("yd").textContent, /Your details/);
    assert.doesNotMatch(without.get("yd").textContent, /as HeatCaller says it/);

    const page = await open({ ok: true, night: NIGHT, me: me(), asksOpen: true, nameClip: CLIP });
    const card = page.get("yd");
    assert.match(card.textContent, /How you’re called.*Your name, as HeatCaller says it/s);
    assert.ok(page.button(card, /^Play$/));
    assert.ok(page.button(card, /^That's right$/));
    assert.ok(page.button(card, /^Not quite$/));
    assert.deepEqual(card.find((n) => n.tagName === "AUDIO"), [], "no <audio> until Play is tapped");

    page.button(card, /^Play$/)!.click();
    const audio = card.find((n) => n.tagName === "AUDIO");
    assert.equal(audio.length, 1);
    assert.equal(audio[0]!.src, CLIP.url);

    // Another club's address, or a bad key, is not played.
    for (const bad of [{ url: `/c/brookside/name/${"c".repeat(32)}.mp3`, key: KEY }, { url: CLIP.url, key: "XYZ" }, { url: "https://evil.example/x.mp3", key: KEY }]) {
      const other = await open({ ok: true, night: NIGHT, me: me(), asksOpen: true, nameClip: bad });
      assert.doesNotMatch(other.get("yd").textContent, /as HeatCaller says it/, JSON.stringify(bad));
    }
  });

  it("shows for a checked-in driver before their first race (no night yet, a live entry)", async () => {
    const page = await open({ ok: true, night: null, live: { at: "2026-12-03T19:00:00Z" }, me: me(), asksOpen: true, nameClip: CLIP });
    assert.match(page.get("yd").textContent, /Your name, as HeatCaller says it/);
  });

  it("That's right sends the verdict and key, then thanks them", async () => {
    const sent: Record<string, unknown>[] = [];
    const page = await open({ ok: true, night: NIGHT, me: me(), asksOpen: true, nameClip: CLIP }, sent);
    page.button(page.get("yd"), /^That's right$/)!.click();
    await page.settle();

    assert.deepEqual(sent, [{ id: CODE, kind: "name", f: { verdict: "right", key: KEY } }]);
    assert.match(page.get("yd").textContent, /Thanks - the desk will see that\./);
    assert.equal(page.button(page.get("yd"), /^That's right$/)?.hidden ?? true, true, "no second answer offered");
  });

  it("Not quite sends it and opens the details sheet on the announcer name", async () => {
    const sent: Record<string, unknown>[] = [];
    const page = await open({ ok: true, night: NIGHT, me: me(), asksOpen: true, nameClip: CLIP }, sent);
    page.button(page.get("yd"), /^Not quite$/)!.click();
    await page.settle();

    assert.deepEqual(sent, [{ id: CODE, kind: "name", f: { verdict: "notquite", key: KEY } }]);
    assert.match(page.get("yd").textContent, /Thanks - the desk will see that\./);
    assert.equal(page.get("me-sheet").hidden, false, "the details sheet is open");
    const called = page.get("me-sheet-body").find((n) => n.id === "yd-pane-called")[0];
    assert.ok(called, "on its Called tab");
    assert.equal(called.hidden, false);
    assert.match(called.textContent, /Announcer name/);
  });
});
