/**
 * RACE VIDEO ON THE DRIVER'S PHONE (14 Nov 2026, plans/race-video-access-plan.md).
 *
 * The club streams to its own YouTube channel; YouTube holds all the video
 * and the relay none. The laptop sends one private document, `stream`:
 * each piece of tonight's stream (when it started and stopped on the
 * laptop's clock, its YouTube id, the club's nudge), the lead-in, whether
 * video shows on public results, and the races that are hidden or had a
 * junior in them. From that and a race's own result the relay works out the
 * race's moment in the video (V1) - never the phone, and never a list of
 * every race's video for anyone to read.
 *
 *  - t: seconds into the video = green flag - piece start - lead-in, plus
 *    the nudge, never below 0 (the green flag is the result's startedUtc,
 *    stamped by StartGreenNow; lap times count from it too).
 *  - end: the race's end - piece start + 10 s, plus the nudge.
 *  - laps: each flying lap's start in the video, from startMs and lapsMs.
 *
 * No video at all when the club has video off, the race isn't inside a
 * piece with a YouTube id (the stream dropped, or the link isn't in yet),
 * the piece or the race is hidden, or the video failed its check (V7) -
 * unless the laptop knows it plays on YouTube's own site, when it is kept
 * open-only (S4.3, StreamPiece.watchOnYouTube). On
 * public results also when the club shows video on drivers' own nights
 * only, or a junior raced (a fixed rule, Asher: "juniors stay on their own
 * night").
 */

export const YOUTUBE_ID = /^[A-Za-z0-9_-]{11}$/;
const SID = /^[0-9a-f]{32}$/;

/** The most pieces one night may have. */
export const STREAM_MAX_PIECES = 10;

export interface StreamPiece {
  readonly videoId: string;
  readonly startMs: number;
  /** Undefined while the piece is still streaming. */
  readonly endMs: number | undefined;
  /** The club's nudge, seconds (V5). */
  readonly nudge: number;
  readonly hidden: boolean;
  /**
   * WHY (28 Nov 2026, stream setup plan S6 and look-back L23): the
   * director's "Test the stream" piece. Never shown to drivers, never in an
   * alert, never a race's video or the last race; only Live opened with the
   * night's test token (testToken) shows it. A laptop from before sends no
   * such field: every piece is a real one, as before.
   */
  readonly test: boolean;
  /**
   * WHY (28 Nov 2026, stream setup plan S4.3, decision 5; Asher: "show it"):
   * a video YouTube won't play on other sites used to give drivers nothing
   * at all. The laptop, signed in to YouTube, has asked YouTube itself and
   * knows this video is Unlisted or Public with embedding off: it plays on
   * YouTube's own site. A refused video of such a piece is kept, open-only
   * (RaceVideo.openOnly). A laptop from before sends no such field: a
   * refused video gives nothing, as before.
   */
  readonly watchOnYouTube: boolean;
}

/** What a director's test token looks like: random letters and digits, 16 to 64 of them. */
export const STREAM_TEST_TOKEN = /^[A-Za-z0-9_-]{16,64}$/;

export interface Stream {
  readonly on: boolean;
  readonly publicResults: boolean;
  readonly leadIn: number;
  /** The club streams with YouTube's Ultra-low latency (V4): the video is a few seconds behind, not about 20. */
  readonly lowLatency: boolean;
  readonly pieces: readonly StreamPiece[];
  readonly hidden: ReadonlySet<string>;
  readonly juniors: ReadonlySet<string>;
  /** Videos the relay's check found private, removed or not embeddable (V7). */
  readonly dead: ReadonlySet<string>;
  /**
   * Videos taken down after a copyright notice (takedown.ts). Never offered,
   * not even as Open in YouTube (S4.3): kept apart from dead for that.
   */
  readonly down: ReadonlySet<string>;
  /** The night's test token, for Live's ?testvideo= (S6, L23); "" when the laptop sent none. */
  readonly testToken: string;
}

export interface RaceVideo {
  readonly id: string;
  readonly t: number;
  readonly end: number;
  /** Each flying lap's start, seconds into the video - for one driver's race. */
  readonly laps?: readonly number[];
  /** Which of laps is their best (index), when known. */
  readonly best?: number;
  /**
   * YouTube won't play it on other sites, but it plays on YouTube's own (S4.3):
   * phones show "Open in YouTube at this race", never the embedded player.
   */
  readonly openOnly?: true;
}

const num =(v: unknown, fallback: number) => (typeof v === "number" && Number.isFinite(v) ? v : fallback);
const ms = (v: unknown) => (typeof v === "string" ? Date.parse(v) : NaN);
const sids = (v: unknown) => new Set(Array.isArray(v) ? v.filter((s): s is string => typeof s === "string" && SID.test(s)) : []);

/** The laptop's stream document, checked; undefined when there is none worth reading. */
export function streamFrom(body: unknown, dead: ReadonlySet<string> = new Set(), maxPieces: number = STREAM_MAX_PIECES, down: ReadonlySet<string> = new Set()): Stream | undefined {
  if (typeof body !== "object" || body === null) return undefined;
  const b = body as Record<string, unknown>;
  const pieces: StreamPiece[] = [];

  for (const raw of Array.isArray(b["pieces"]) ? b["pieces"].slice(0, maxPieces) : []) {
    if (typeof raw !== "object" || raw === null) continue;
    const p = raw as Record<string, unknown>;
    const startMs = ms(p["startedUtc"]);
    const endMs = p["endedUtc"] === null || p["endedUtc"] === undefined ? undefined : ms(p["endedUtc"]);
    if (!Number.isFinite(startMs) || (endMs !== undefined && (!Number.isFinite(endMs) || endMs < startMs))) continue;
    const videoId = typeof p["videoId"] === "string" && YOUTUBE_ID.test(p["videoId"]) ? p["videoId"] : "";
    pieces.push({ videoId, startMs, endMs, nudge: Math.max(-600, Math.min(600, num(p["nudge"], 0))), hidden: p["hidden"] === true, test: p["test"] === true, watchOnYouTube: p["watchOnYouTube"] === true });
  }
  const testToken = typeof b["testToken"] === "string" && STREAM_TEST_TOKEN.test(b["testToken"]) ? b["testToken"] : "";

  return {
    on: b["on"] === true,
    publicResults: b["publicResults"] !== false,
    leadIn: Math.max(0, Math.min(30, num(b["leadIn"], 10))),
    lowLatency: b["lowLatency"] === true,
    pieces,
    hidden: sids(b["hidden"]),
    juniors: sids(b["juniors"]),
    dead,
    down,
    testToken,
  };
}

/**
 * How a piece's video may be offered (S4.3): "embed" in the player sheet,
 * "open" as a plain link to YouTube's own site, or undefined for not at all.
 * A taken-down video is never offered. A video YouTube refused is offered
 * only as a link, and only when the laptop knows it plays on YouTube
 * (watchOnYouTube); a later 200 from YouTube brings the player back.
 */
export function videoWay(stream: Stream, p: StreamPiece): "embed" | "open" | undefined {
  if (p.videoId === "" || stream.down.has(p.videoId)) return undefined;
  if (!stream.dead.has(p.videoId)) return "embed";
  return p.watchOnYouTube ? "open" : undefined;
}

/**
 * The longest a piece with no end counts as still streaming: the laptop's
 * own night (StreamTonight lets a night go 20 hours after it began).
 */
export const STREAM_OPEN_PIECE_MAX_MS = 20 * 60 * 60 * 1000;

/** The piece a race at greenMs..endMs sits wholly inside, with a usable video. */
function pieceFor(stream: Stream, greenMs: number, endMs: number): StreamPiece | undefined {
  // WHY (23 Nov 2026, bug hunt 24): the old code took the first piece of any
  // kept night that had started before the green flag and had no end, so a
  // piece left open on an earlier night (the app closed with the stream up,
  // or "Stream stopped" never pressed) claimed every later race with no video
  // of its own - tonight's link not in yet, tonight's piece hidden, or no
  // stream at all - and phones opened last week's video days past its end.
  // Now the race belongs to the latest piece that began before its green
  // flag (pieces on one night never overlap), and a piece with no end only
  // counts for the 20 hours of its own night.
  let owner: StreamPiece | undefined;
  for (const p of stream.pieces) if (p.startMs <= greenMs && (owner === undefined || p.startMs > owner.startMs)) owner = p;
  // WHY (28 Nov 2026, stream setup plan L23): a race inside the director's
  // test piece has no video. The test piece still owns it, as a hidden one
  // does, so the race isn't handed to an earlier, real piece instead.
  // WHY (28 Nov 2026, stream setup plan S4.3): a refused video with
  // watchOnYouTube is kept (videoWay), open-only; hidden and test come first.
  if (owner === undefined || owner.hidden || owner.test || videoWay(stream, owner) === undefined) return undefined;
  return endMs <= (owner.endMs ?? owner.startMs + STREAM_OPEN_PIECE_MAX_MS) ? owner : undefined;
}

/** How many entries at the front of a row's lapsMs are the dash from the grid, not laps (pages.ts lxStartLaps). */
function startLapsOf(n: unknown): number {
  return typeof n === "number" && Number.isFinite(n) && n > 0 ? Math.floor(n) : 0;
}

/**
 * A race's moment in the video, or undefined (see the rules above).
 * startMs and lapsMs are one driver's, for the lap list; leave them out for
 * the race alone. forPublic applies the public-results and junior rules.
 */
export function raceVideo(
  stream: Stream | undefined,
  race: { sid: string; startedUtc: unknown; endedUtc: unknown },
  forPublic: boolean,
  driver?: { startMs?: unknown; lapsMs?: unknown; startLaps?: unknown },
): RaceVideo | undefined {
  if (stream === undefined || !stream.on || !SID.test(race.sid) || stream.hidden.has(race.sid)) return undefined;
  if (forPublic && (!stream.publicResults || stream.juniors.has(race.sid))) return undefined;
  const green = ms(race.startedUtc);
  const ended = ms(race.endedUtc);
  if (!Number.isFinite(green)) return undefined;
  const endMs = Number.isFinite(ended) && ended >= green ? ended : green;
  const piece = pieceFor(stream, green, endMs);
  if (piece === undefined) return undefined;

  const at = (whenMs: number) => Math.max(0, Math.round(((whenMs - piece.startMs) / 1000 + piece.nudge) * 10) / 10);
  const video: { id: string; t: number; end: number; laps?: number[]; best?: number; openOnly?: true } = {
    id: piece.videoId,
    t: Math.max(0, at(green) - stream.leadIn),
    end: at(endMs) + 10,
  };
  if (videoWay(stream, piece) === "open") video.openOnly = true;

  const laps = driver && Array.isArray(driver.lapsMs) ? driver.lapsMs.filter((v): v is number => typeof v === "number" && v > 0) : [];
  const start = driver && typeof driver.startMs === "number" && driver.startMs >= 0 ? driver.startMs : undefined;

  if (laps.length > 0 && start !== undefined) {
    let from = green + start;
    video.laps = laps.map((lap) => { const t = at(from); from += lap; return t; });
    // WHY (29 Nov 2026, bug hunt 25 #37): a driver credited with the start
    // lap has their dash from the grid as the first entry of lapsMs, marked
    // by the row's startLaps (bug hunt 24). The pages leave it out of best
    // and pace, but this took the shortest entry of all - the dash, a few
    // seconds long - so the chips starred "Lap 1" as the best and "Jump to
    // my best lap" opened the video at the green flag, while the lap list
    // beside it marked a different lap. The dash keeps its place in laps
    // (a tap on it still seeks to the start); it is never the best. With
    // nothing but the dash there is no best at all.
    const dash = Math.min(laps.length, startLapsOf(driver?.startLaps));
    const flying = laps.slice(dash);
    if (flying.length > 0) video.best = dash + flying.indexOf(Math.min(...flying));
  }

  return video;
}

/**
 * The piece streaming now, if any: open, with a usable video. The caller
 * checks the laptop is still sending. A test piece only with withTest -
 * Live opened with the night's test token (S6, L23).
 */
export function liveVideo(stream: Stream | undefined, withTest = false): string | undefined {
  return livePiece(stream, withTest)?.videoId;
}

/** The piece liveVideo's video comes from, so the caller can tell a test piece by the piece, not its link. */
export function livePiece(stream: Stream | undefined, withTest = false): StreamPiece | undefined {
  const open = openPieces(stream, withTest).filter((p) => videoWay(stream!, p) !== undefined);
  return open.length > 0 ? open[open.length - 1]! : undefined;
}

/** Whether the live piece's video is open-only (S4.3): phones get Open in YouTube, not the docked player. */
export function liveOpenOnly(stream: Stream | undefined, piece: StreamPiece | undefined): boolean {
  return stream !== undefined && piece !== undefined && videoWay(stream, piece) === "open";
}

/**
 * Whether a piece is open now, with a link or not yet (28 Nov 2026, stream
 * setup plan S4.8, N12): phones ask video/live every 20 s while one is, so
 * a link pasted mid-stream reaches them inside half a minute.
 */
export function pieceOpen(stream: Stream | undefined, withTest = false): boolean {
  return openPieces(stream, withTest).length > 0;
}

function openPieces(stream: Stream | undefined, withTest: boolean): StreamPiece[] {
  if (stream === undefined || !stream.on) return [];
  return stream.pieces.filter((p) => p.endMs === undefined && !p.hidden && (withTest || !p.test));
}

/**
 * Whether a test token from a phone is tonight's (S6, L23), compared in
 * constant time so a guess learns nothing from how long the answer took.
 */
export function testTokenMatches(stream: Stream | undefined, given: string | null | undefined): boolean {
  if (stream === undefined || stream.testToken === "" || typeof given !== "string" || given.length !== stream.testToken.length) return false;
  let diff = 0;
  for (let i = 0; i < given.length; i++) diff |= given.charCodeAt(i) ^ stream.testToken.charCodeAt(i);
  return diff === 0;
}

/**
 * The laptop's stream heartbeat (28 Nov 2026, stream setup plan S4.7, N13):
 * every 30 s while a piece is open. Watch live follows it, not the race
 * state, so a stream running while the laptop is quiet keeps its button.
 */
export interface StreamBeat {
  /** When the relay heard it, on the relay's clock. */
  readonly atMs: number;
  /** The open piece's start, as the laptop says it. */
  readonly pieceStartMs: number;
  /** Whether OBS says it is streaming; undefined when the laptop can't see OBS. Not used to hide Watch live. */
  readonly obs: boolean | undefined;
}

/** How long a heartbeat counts: three missed beats. */
export const STREAM_BEAT_FRESH_MS = 90_000;

/** How long the laptop's race state counts, the rule from before the heartbeat. */
export const STREAM_STATE_FRESH_MS = 120_000;

/** A heartbeat body, checked; undefined when it isn't one. */
export function streamBeatFrom(body: unknown, atMs: number): StreamBeat | undefined {
  if (typeof body !== "object" || body === null) return undefined;
  const b = body as Record<string, unknown>;
  const pieceStartMs = ms(b["pieceStartedUtc"]);
  if (!Number.isFinite(pieceStartMs)) return undefined;
  return { atMs, pieceStartMs, obs: typeof b["obs"] === "boolean" ? b["obs"] : undefined };
}

/**
 * Whether the laptop counts as still sending, for Watch live: a heartbeat
 * under 90 s old, or (a laptop from before the heartbeat, or one whose beat
 * hasn't come yet) race state under 2 minutes old - today's rule.
 */
export function stillSending(nowMs: number, beat: StreamBeat | undefined, statePublishedMs: number | undefined): boolean {
  if (beat !== undefined && nowMs - beat.atMs < STREAM_BEAT_FRESH_MS) return true;
  return statePublishedMs !== undefined && Number.isFinite(statePublishedMs) && nowMs - statePublishedMs < STREAM_STATE_FRESH_MS;
}

/**
 * YOUTUBE'S OWN ANSWER FOR A VIDEO (V7): the HTTP status of its public
 * oEmbed address for that video, or undefined when YouTube didn't answer.
 * Server to server, so no driver's phone tells Google anything.
 */
export type OEmbedAsk = (videoId: string) => Promise<number | undefined>;

/** The real ask: youtube.com/oembed, no key, five seconds at most. */
export const askYouTube: OEmbedAsk = async (videoId) => {
  try {
    const url = "https://www.youtube.com/oembed?format=json&url=" + encodeURIComponent("https://www.youtube.com/watch?v=" + videoId);
    const answer = await fetch(url, { signal: AbortSignal.timeout(5000), redirect: "manual" });
    await answer.body?.cancel().catch(() => {});
    return answer.status;
  } catch {
    return undefined;
  }
};

const DAY_MS = 24 * 60 * 60 * 1000;

/** Videos one club's checks have seen. */
const VIDEO_CHECK_MAX = 200;

/**
 * How long after its first, second, third and fourth refusal in a row a
 * dead video is asked about again; after that, once a day (open items 19
 * Nov 2026). A stream that is private when it ends and goes public an hour
 * later is picked up the same night, not the next day.
 */
export const VIDEO_RECHECK_BACKOFF_MS: readonly number[] = [2, 5, 15, 60].map((m) => m * 60 * 1000);

/** How soon a video is asked about again when YouTube gave no answer (bug hunt 24). */
export const VIDEO_NO_ANSWER_RETRY_MS = 2 * 60 * 1000;

/**
 * How soon a video is asked about again after its first, second, third and
 * fourth no-answer in a row; after that, the day it used to wait.
 *
 * WHY (24 Nov 2026, bug hunt 24 review): every no-answer was retried two
 * minutes on, for good - a video YouTube kept refusing to answer about (a
 * 429 that lasts, an outage) was asked about every two minutes all night,
 * which is what keeps a 429 going. Now the wait grows, and a real answer
 * starts it again.
 */
export const VIDEO_NO_ANSWER_BACKOFF_MS: readonly number[] = [VIDEO_NO_ANSWER_RETRY_MS, 5 * 60 * 1000, 15 * 60 * 1000, 60 * 60 * 1000];

/** The wait after this many no-answers in a row (1 = the first). */
function noAnswerWait(inARow: number): number {
  return VIDEO_NO_ANSWER_BACKOFF_MS[Math.max(0, inARow - 1)] ?? DAY_MS;
}

/** One video's checks: when first and last asked, YouTube's last word, refusals in a row, and no-answers in a row (not kept across restarts). */
type Checked = {
  firstMs: number; lastMs: number; dead: boolean; asking: boolean; refused: number; noAnswers?: number;
  /** When YouTube last answered 200 (relay's clock) - for holding the alert (P11). */
  okMs?: number;
  /** When the relay first saw its piece ended (relay's clock), so "the first check after the end" is known (P11). */
  endedMs?: number;
  /** Which end that was: the piece's own end on the laptop's clock, so a later piece on the same video arms it again. */
  endedPieceMs?: number;
  /** When the last ask began (relay's clock). Unlike lastMs, never moved back by the no-answer backoff. */
  askedMs?: number;
};

/** How soon the laptop may ask again about one video (S4.5). */
export const VIDEO_ASK_NOW_EVERY_MS = 20_000;

/**
 * Whether YouTube's answer is a verdict on the video (28 Nov 2026, stream
 * setup plan S4.9, N11): only 401 (embedding off, or private) and 404
 * (removed, or never was). The relay asks from a datacenter, where YouTube
 * rate-limits and bot-checks; a 403, a 429, a 5xx or no answer at all is
 * "couldn't ask", not "refused".
 */
export function isRefusal(status: number | undefined): boolean {
  return status === 401 || status === 404;
}

/** How long after its last ask a video is due again. */
function waitFor(v: Checked): number {
  return v.dead ? VIDEO_RECHECK_BACKOFF_MS[Math.max(0, v.refused - 1)] ?? DAY_MS : DAY_MS;
}

/** How long a video is checked for: the night it arrives, then once a day for a week. */
export const VIDEO_CHECK_FOR_MS = 7 * DAY_MS;

/**
 * Makes room for a new video once a club's checks are full (bug hunt 19
 * #14): forgets the oldest video whose week of checks is over, one still
 * playing before one found dead, so a dead video stays dead the longest.
 * False when every video is still inside its week.
 */
function roomFor(mine: Map<string, Checked>, now: number): boolean {
  let oldest: [string, { firstMs: number; dead: boolean }] | undefined;
  for (const entry of mine) {
    const [, v] = entry;
    if (v.asking || now - v.firstMs < VIDEO_CHECK_FOR_MS) continue;
    if (oldest === undefined || (oldest[1].dead && !v.dead) || (oldest[1].dead === v.dead && v.firstMs < oldest[1].firstMs)) oldest = entry;
  }
  if (oldest === undefined) return false;
  mine.delete(oldest[0]);
  return true;
}

/**
 * Checks each video the night it arrives, then once a day for a week (V7).
 * 401 (embedding turned off, or private) and 404 (removed) make it dead -
 * not 403 any more (28 Nov 2026, stream setup plan S4.9: from Fly's
 * addresses a 403 is YouTube's bot check, so it counts as no answer):
 * no race shows it, and it is asked about again after 2, 5, 15 and 60
 * minutes, then daily (VIDEO_RECHECK_BACKOFF_MS). A 200 brings it back - a video still processing after
 * the stream, or made public again. YouTube not answering changes nothing.
 * A dead video goes on being asked about once a day after its week (bug
 * hunt 20), so one the club makes public later still comes back. Kept in
 * the club's "videocheck" snapshot across restarts (see VideoCheckKeep).
 */
export class VideoCheck {
  private readonly seen = new Map<string, Map<string, Checked>>();

  /** Clubs whose checks have been read back from the keep (see VideoCheckKeep). */
  private readonly loaded = new Map<string, Promise<void>>();

  constructor(private readonly ask: OEmbedAsk, private readonly now: () => Date, private readonly keep?: VideoCheckKeep) {}

  /**
   * Reads the club's checks back once after a restart (look-back, 14 Nov
   * 2026), so a deploy mid-night neither forgets a dead video nor asks
   * YouTube about every video again. Call before dead().
   */
  ready(club: string): Promise<void> {
    let p = this.loaded.get(club);
    if (p === undefined) {
      p = (async () => {
        let kept: Awaited<ReturnType<VideoCheckKeep["load"]>>;
        try {
          kept = this.keep === undefined ? undefined : await this.keep.load(club);
        } catch {
          // Not read (bug hunt 20): read again next time, and saw() saves
          // nothing meanwhile, so the kept checks are not written over.
          this.loaded.delete(club);
          return;
        }
        if (kept === undefined || this.seen.has(club)) return;
        const mine = new Map<string, Checked>();
        for (const k of kept.slice(0, VIDEO_CHECK_MAX)) {
          if (!YOUTUBE_ID.test(k.id) || !Number.isFinite(k.firstMs) || !Number.isFinite(k.lastMs)) continue;
          const dead = k.dead === true;
          // Kept before refusals were counted: a dead one is taken as past its quick re-asks.
          const refused = !dead ? 0 : typeof k.refused === "number" && Number.isInteger(k.refused) && k.refused >= 1 ? k.refused : VIDEO_RECHECK_BACKOFF_MS.length + 1;
          const v: Checked = { firstMs: k.firstMs, lastMs: k.lastMs, dead, asking: false, refused };
          // Kept since 28 Nov 2026 (P11), so a restart doesn't hold the alert again.
          if (typeof k.okMs === "number" && Number.isFinite(k.okMs)) v.okMs = k.okMs;
          if (typeof k.endedMs === "number" && Number.isFinite(k.endedMs)) v.endedMs = k.endedMs;
          if (typeof k.endedPieceMs === "number" && Number.isFinite(k.endedPieceMs)) v.endedPieceMs = k.endedPieceMs;
          if (typeof k.askedMs === "number" && Number.isFinite(k.askedMs)) v.askedMs = k.askedMs;
          mine.set(k.id, v);
        }
        this.seen.set(club, mine);
      })();
      this.loaded.set(club, p);
    }
    return p;
  }

  /** The club's dead videos now. */
  dead(club: string): ReadonlySet<string> {
    const mine = this.seen.get(club);
    return new Set(mine ? [...mine].filter(([, v]) => v.dead).map(([id]) => id) : []);
  }

  /** Asks about any of these videos that is new, or due its daily check. Resolves when those asks are done. */
  async saw(club: string, ids: readonly string[]): Promise<void> {
    await this.ready(club);
    if (!this.loaded.has(club) && !this.seen.has(club)) return;
    let mine = this.seen.get(club);
    if (mine === undefined) {
      mine = new Map();
      this.seen.set(club, mine);
    }
    const now = this.now().getTime();
    const due: string[] = [];

    for (const id of new Set(ids)) {
      if (!YOUTUBE_ID.test(id)) continue;
      const known = mine.get(id);
      if (known === undefined) {
        if (mine.size >= VIDEO_CHECK_MAX && !roomFor(mine, now)) continue;
        mine.set(id, { firstMs: now, lastMs: now, dead: false, asking: true, refused: 0, askedMs: now });
        due.push(id);
      } else if (!known.asking && now - known.lastMs >= waitFor(known) && (known.dead || now - known.firstMs < VIDEO_CHECK_FOR_MS)) {
        known.lastMs = now;
        known.askedMs = now;
        known.asking = true;
        due.push(id);
      }
    }

    await Promise.all(due.map(async (id) => {
      const status = await this.ask(id).catch(() => undefined);
      const v = mine.get(id);
      if (v === undefined) return;
      v.asking = false;
      this.apply(club, id, v, status, now);
    }));

    if (due.length > 0) await this.save(club, mine);
  }

  /**
   * Called (on any thread of the relay's) when a video answers 200 after
   * its piece ended - "Videos from tonight are up" waits for that (P11).
   */
  onPlayableAfterEnd: ((club: string, videoId: string) => void) | undefined;

  /** YouTube's answer, put on the video's record. now is when the ask began. */
  private apply(club: string, id: string, v: Checked, status: number | undefined, now: number): void {
    if (status === 200) {
      v.dead = false;
      v.refused = 0;
      v.noAnswers = 0;
      // When the answer came, not when the ask began: a check that set off
      // before the piece ended was not "after the end" (P11).
      v.okMs = Math.max(now, this.now().getTime());
      if (v.endedMs !== undefined && v.okMs >= v.endedMs) this.onPlayableAfterEnd?.(club, id);
    } else if (isRefusal(status)) {
      v.dead = true;
      v.refused = Math.min(v.refused + 1, VIDEO_RECHECK_BACKOFF_MS.length + 1);
      v.noAnswers = 0;
    } else {
      // WHY (23 Nov 2026, bug hunt 24): no answer (a timeout, a 429 or 5xx)
      // used to count as the day's check, so a new video YouTube didn't
      // answer about was not asked again for 24 hours - a private or removed
      // one kept its Watch link all night. Now it is due again in a couple
      // of minutes; whether it is dead is still left as it was.
      // WHY (24 Nov 2026, bug hunt 24 review): by a wait that grows with
      // each no-answer in a row (VIDEO_NO_ANSWER_BACKOFF_MS), up to the
      // old day, not two minutes every time.
      // WHY (28 Nov 2026, stream setup plan S4.9): a 403 is here too now.
      v.noAnswers = Math.min((v.noAnswers ?? 0) + 1, VIDEO_NO_ANSWER_BACKOFF_MS.length + 1);
      v.lastMs = now - waitFor(v) + noAnswerWait(v.noAnswers);
    }
  }

  private async save(club: string, mine: Map<string, Checked>): Promise<void> {
    if (this.keep === undefined) return;
    await this.keep.save(club, [...mine].map(([id, v]) => ({
      id, firstMs: v.firstMs, lastMs: v.lastMs, dead: v.dead, refused: v.refused,
      ...(v.okMs !== undefined ? { okMs: v.okMs } : {}),
      ...(v.endedMs !== undefined ? { endedMs: v.endedMs } : {}),
      ...(v.endedPieceMs !== undefined ? { endedPieceMs: v.endedPieceMs } : {}),
      ...(v.askedMs !== undefined ? { askedMs: v.askedMs } : {}),
    }))).catch(() => {});
  }

  /** The club's record for one video, made when new; undefined when the club's checks are full. */
  private entry(club: string, id: string, now: number): Checked | undefined {
    let mine = this.seen.get(club);
    if (mine === undefined) {
      mine = new Map();
      this.seen.set(club, mine);
    }
    let v = mine.get(id);
    if (v === undefined) {
      if (mine.size >= VIDEO_CHECK_MAX && !roomFor(mine, now)) return undefined;
      v = { firstMs: now, lastMs: now, dead: false, asking: false, refused: 0 };
      mine.set(id, v);
    }
    return v;
  }

  /**
   * ASK AGAIN NOW (28 Nov 2026, stream setup plan S4.5): the laptop's own
   * check passed on a link, so the relay asks YouTube about it at once
   * rather than after its backoff (a day, after the fourth refusal). A 200
   * clears "refused". So does the laptop's own 200 when the relay couldn't
   * ask (S4.9: from a home connection, its word beats a datacenter's bot
   * check); a 401 or 404 the relay hears itself still stands. The caller
   * limits how often (VIDEO_ASK_NOW_EVERY_MS). Resolves with YouTube's
   * answer to the relay, and whether the video is now refused.
   */
  async askNow(club: string, id: string, laptopSaysPlayable: boolean): Promise<{ status: number | undefined; refused: boolean }> {
    if (!YOUTUBE_ID.test(id)) return { status: undefined, refused: false };
    await this.ready(club);
    const now = this.now().getTime();
    const status = await this.ask(id).catch(() => undefined);
    // The club's kept checks couldn't be read (bug hunt 20): answer, but
    // write nothing over them, as saw() does.
    if (!this.readable(club)) return { status, refused: isRefusal(status) };
    const v = this.entry(club, id, now);
    if (v === undefined) return { status, refused: false };
    v.lastMs = now;
    v.askedMs = now;
    this.apply(club, id, v, status, now);
    if (laptopSaysPlayable && status !== 200 && !isRefusal(status) && v.dead) {
      v.dead = false;
      v.refused = 0;
    }
    await this.save(club, this.seen.get(club)!);
    return { status, refused: v.dead };
  }

  /**
   * A piece's video has ended (P11): its first check after the end is what
   * lets "Videos from tonight are up" go. Asks at once unless YouTube was
   * already asked after the relay first heard of the end; later checks
   * follow the usual backoff (a refusal's 2, 5, 15, 60 minutes).
   */
  async ended(club: string, id: string, pieceEndMs: number): Promise<void> {
    if (!YOUTUBE_ID.test(id)) return;
    await this.ready(club);
    if (!this.readable(club)) return;
    const now = this.now().getTime();
    const known = this.seen.get(club)?.has(id) === true;
    const v = this.entry(club, id, now);
    if (v === undefined) return;
    // A later piece on the same video (the stream dropped and came back to
    // the same broadcast) ends again: its own end is waited for too.
    if (v.endedMs === undefined || (v.endedPieceMs !== undefined && pieceEndMs > v.endedPieceMs)) {
      v.endedMs = now;
      v.endedPieceMs = pieceEndMs;
    } else if (v.endedPieceMs === undefined) {
      v.endedPieceMs = pieceEndMs;
    }
    // Being asked now (its arrival check), or answered 200 since the end:
    // that answer is the one that counts.
    if (v.asking || (v.okMs !== undefined && v.okMs >= v.endedMs)) return;
    // Asked since the end already (askedMs, which the no-answer backoff
    // never moves back): the backoff has the next one, not every send.
    if (known && v.askedMs !== undefined && v.askedMs >= v.endedMs) return;
    v.lastMs = now;
    v.askedMs = now;
    v.asking = true;
    const status = await this.ask(id).catch(() => undefined);
    v.asking = false;
    this.apply(club, id, v, status, now);
    await this.save(club, this.seen.get(club)!);
  }

  /** Whether the club's checks may be written: read back from the keep, or there was nothing to read. */
  private readable(club: string): boolean {
    return this.loaded.has(club) || this.seen.has(club);
  }

  /** Whether YouTube answered 200 at or after the relay heard the video's piece end (P11). */
  playableAfterEnd(club: string, id: string): boolean {
    const v = this.seen.get(club)?.get(id);
    return v !== undefined && v.endedMs !== undefined && v.okMs !== undefined && v.okMs >= v.endedMs;
  }
}

/** Where VideoCheck keeps what it learnt, per club, across restarts. */
export interface VideoCheckKeep {
  load(club: string): Promise<{ id: string; firstMs: number; lastMs: number; dead?: boolean; refused?: number; okMs?: number; endedMs?: number; endedPieceMs?: number; askedMs?: number }[] | undefined>;
  save(club: string, checks: { id: string; firstMs: number; lastMs: number; dead: boolean; refused: number; okMs?: number; endedMs?: number; endedPieceMs?: number; askedMs?: number }[]): Promise<void>;
}

/** Nights of stream the relay keeps for a club: about eighteen months of weekly racing (VL7). */
export const STREAM_NIGHTS_KEPT = 120;

/** The races a club has hidden, remembered past the night (a sid -> true map), at most this many. */
export const STREAM_HIDDEN_KEPT = 3000;

/**
 * The name a night's stream is kept under: its first piece's start, so the
 * laptop's later sends of the same night write over it. Undefined for a
 * document with no piece, which names no night.
 */
export function streamNightId(body: unknown): string | undefined {
  const pieces = typeof body === "object" && body !== null && Array.isArray((body as Record<string, unknown>)["pieces"])
    ? ((body as Record<string, unknown>)["pieces"] as unknown[])
    : [];
  const starts = pieces.map((p) => (typeof p === "object" && p !== null ? Date.parse(String((p as Record<string, unknown>)["startedUtc"])) : NaN)).filter(Number.isFinite);
  return starts.length === 0 ? undefined : `n${Math.min(...starts)}`;
}

/**
 * The kept night that the laptop's new document replaces under another
 * name, or undefined.
 *
 * WHY (29 Nov 2026, bug hunt 25 #41): a night is kept under its first
 * piece's start. The laptop sends the document as soon as OBS starts, then
 * moves that same piece's start to YouTube's own a few seconds later, so
 * the next send named a new night and the first copy was never written
 * over: every signed-in night was kept twice (120 kept nights held about
 * 60), and the stale copy's open piece with no video hid that night's
 * missed races - or, when YouTube's start was the earlier one, owned every
 * race of the night with no video to show. The laptop holds one night at a
 * time and lets it go only when every piece is 20 hours old
 * (StreamTonight.LetGoOfEarlierNight), so a document whose first start is
 * within 20 hours of the one before, and no longer has that start in it,
 * can be the same night with its first piece moved - not a new night.
 *
 * WHY (29 Nov 2026, bug hunt 25 #41, lookback): "can be", not "is". That
 * test alone also fits a laptop that lost tonight's pieces part-way through
 * the night (its file would not read, a reinstall, a second laptop): OBS is
 * still sending, so it starts a fresh piece with no video and sends that,
 * and the relay deleted the earlier copy - the only one holding the night's
 * real videos - so every race run before then lost its Watch button for
 * good. The old night is now named only when its earliest piece is
 * recognisably the one that moved: that piece had no video yet, or has the
 * same video as the new document's earliest piece, and the new document has
 * at least as many pieces. A piece with a video replaced by one without, or
 * by another video, or a night with fewer pieces, leaves the old copy be.
 */
export function streamNightReplaced(before: unknown, after: unknown): string | undefined {
  const was = streamNightId(before);
  const now = streamNightId(after);
  if (was === undefined || now === undefined || was === now) return undefined;
  const wasMs = Number(was.slice(1));
  const nowMs = Number(now.slice(1));
  if (Math.abs(nowMs - wasMs) >= STREAM_OPEN_PIECE_MAX_MS) return undefined;
  const old = timedPieces(before);
  const pieces = timedPieces(after);
  if (pieces.some((p) => p.at === wasMs)) return undefined;
  if (pieces.length < old.length) return undefined;
  const moved = old.find((p) => p.at === wasMs)?.videoId ?? "";
  const first = pieces.find((p) => p.at === nowMs)?.videoId ?? "";
  return moved === "" || moved === first ? was : undefined;
}

/** A stream document's pieces that have a start, each with that start and its video ("" for none). */
function timedPieces(body: unknown): { at: number; videoId: string }[] {
  const pieces = typeof body === "object" && body !== null && Array.isArray((body as Record<string, unknown>)["pieces"])
    ? ((body as Record<string, unknown>)["pieces"] as unknown[])
    : [];
  const out: { at: number; videoId: string }[] = [];

  for (const p of pieces) {
    if (typeof p !== "object" || p === null) continue;
    const at = Date.parse(String((p as Record<string, unknown>)["startedUtc"]));
    if (!Number.isFinite(at)) continue;
    const id = (p as Record<string, unknown>)["videoId"];
    out.push({ at, videoId: typeof id === "string" ? id : "" });
  }

  return out;
}

/**
 * EVERY NIGHT'S VIDEO, NOT ONLY TONIGHT'S (look-back, 14 Nov 2026). The laptop
 * forgets a night 20 hours on, and sends only tonight's stream; the relay keeps
 * each night it was sent. One stream to work races out of: the club's switches
 * and lead-in from the latest document, every night's pieces (the latest
 * night's own copy first), and every night's juniors. Hidden races are the
 * latest document's plus those the relay remembers (hidden).
 */
export function mergedStreamBody(latest: unknown, nights: readonly unknown[], hidden: readonly string[]): Record<string, unknown> | undefined {
  if (typeof latest !== "object" || latest === null) return undefined;
  const top = latest as Record<string, unknown>;
  const seen = new Set<number>();
  const pieces: unknown[] = [];
  const juniors = new Set<string>();
  const hid = new Set<string>(hidden);

  for (const doc of [latest, ...nights]) {
    if (typeof doc !== "object" || doc === null) continue;
    const d = doc as Record<string, unknown>;
    for (const p of Array.isArray(d["pieces"]) ? d["pieces"].slice(0, STREAM_MAX_PIECES) : []) {
      const at = typeof p === "object" && p !== null ? Date.parse(String((p as Record<string, unknown>)["startedUtc"])) : NaN;
      if (!Number.isFinite(at) || seen.has(at)) continue;
      seen.add(at);
      pieces.push(p);
    }
    for (const s of Array.isArray(d["juniors"]) ? d["juniors"] : []) if (typeof s === "string") juniors.add(s);
  }

  for (const s of Array.isArray(top["hidden"]) ? top["hidden"] : []) if (typeof s === "string") hid.add(s);
  return { ...top, pieces, juniors: [...juniors], hidden: [...hid] };
}

/**
 * The races hidden past the night: what was remembered, plus every race the
 * latest document hides, less any the laptop has just shown again (hidden in
 * the document before, and not now).
 */
export function hiddenAfter(remembered: readonly string[], before: unknown, after: unknown): string[] {
  const list = (doc: unknown) => (typeof doc === "object" && doc !== null && Array.isArray((doc as Record<string, unknown>)["hidden"])
    ? ((doc as Record<string, unknown>)["hidden"] as unknown[]).filter((s): s is string => typeof s === "string" && SID.test(s))
    : []);
  const now = new Set(list(after));
  // Only within one night: the laptop starts each night with no hidden
  // races, which is not the club showing last night's again.
  // WHY (23 Nov 2026, bug hunt 24): the old rule needed the document before
  // to name a night, so a race hidden and then unticked after the laptop had
  // let the night's pieces go (no pieces, so no night) stayed hidden for
  // good. A document with no pieces only loses a hidden race when the
  // director unticks it - the laptop's own let-go needs pieces - so it
  // counts as the same night.
  const was = streamNightId(before);
  const sameNight = was === undefined || was === streamNightId(after);
  const shownAgain = sameNight ? list(before).filter((s) => !now.has(s)) : [];
  const out = new Set(remembered.filter((s) => !shownAgain.includes(s)));
  for (const s of now) out.add(s);
  return [...out].slice(-STREAM_HIDDEN_KEPT);
}
