import type { AskPicked, PickFn } from "./ask.js";
import type { ListenTokenFn } from "./listen.js";
import { mkdir, readFile, stat } from "node:fs/promises";
import { AutoTopUps } from "./autotopup.js";
import { dirname, join } from "node:path";
import {
  monthOf,
  readTopUps,
  readUsageRecord,
  resetOf,
  VOICE_HISTORY_MONTHS,
  writeFileAtomically,
  type MeterUsage,
} from "./voice.js";

/**
 * The commentary brain: the words, where voice.ts is the speaking.
 *
 * HeatCaller's announcer has always been able to write colour commentary -
 * a "coming up" line before a round, a recap after the flag, an interview
 * with the winner's mechanic - and until now that writing happened on the
 * club's own laptop through Ollama. That worked, and it is kept (see
 * LocalLlmClient in the app), but it asked a club volunteer to install a
 * second program from a command prompt, and the small model it could
 * afford to run beside a race wrote like a small model.
 *
 * This moves the writing here, for the same reason the voice is here: the
 * account is HeatCaller's, the key is on the relay and nowhere else, and
 * the club needs nothing but the publish token it already has.
 *
 * WHY THIS IS AFFORDABLE WHERE THE VOICE IS NOT
 *
 * These two look alike and cost nothing alike. Speaking a line is priced
 * per character and a race night of it is real money, which is why
 * voice.ts counts every character and refuses past an allowance. Writing
 * the same line is priced per token at a few dollars a million, and a
 * whole race night of commentary is a few cents. The allowance here is
 * therefore a guard against a runaway loop rather than a budget: generous
 * by default, and counted in LINES rather than characters because one
 * request costs about the same as the next whatever comes back.
 *
 * NOTHING HERE MAY STOP A RACE
 *
 * Every refusal is a sentence, and the app treats all of them the same
 * way: it falls back to the club's own Ollama if it has one, and to the
 * template lines if it does not. Commentary is the garnish. A relay that
 * is down, out of allowance, or never configured must cost a club nothing
 * but the colour.
 */

/** What a club may do with the commentary brain. */
export interface BrainPlan {
  readonly enabled: boolean;
  /**
   * Lines this club may have written in a calendar month.
   *
   * Lines, not characters: the cost of a request is dominated by the
   * facts sent up with it, which are much the same size every time, so
   * counting requests is both cheaper to explain and closer to the truth
   * than counting what comes back.
   */
  readonly monthlyLines: number;
}

/** The brain block of the relay config: the model, and the defaults every club inherits. */
export interface BrainConfig {
  /** The model asked to write. Empty switches the brain off for the whole relay. */
  readonly model: string;
  readonly monthlyLines: number;
  /** The longest answer the brain will ask for, whatever a laptop requests. */
  readonly maxWords: number;
  /**
   * The longest a LONG piece may be - a night recap or a preview, which
   * the laptop asks for at more than maxWords. Used only for a request
   * over maxWords; a normal line is still held to maxWords. Absent means
   * BRAIN_DEFAULT_MAX_LONG_WORDS, and never less than maxWords.
   */
  readonly maxLongWords?: number;
}

/**
 * Claude Haiku: the cheapest current model, and the one this is sized for.
 *
 * Deliberately pinned rather than floating on an alias. The announcer's
 * voice - its register, how long its sentences run - is a product
 * decision, and a model that changed under a club mid-season would change
 * how their race nights sound without anyone choosing that.
 *
 * WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to
 * phase without seeking approval"; co-announcer plan section 3 and phase 3
 * step 1): moved from Claude Haiku 4.5 to Claude Haiku 5.5. It costs a tenth
 * as much ($0.10 / $0.50 per million tokens against $1 / $5). Haiku 5.5
 * refuses a temperature, so anthropicWriter doesn't send it one. A relay
 * whose config still names Haiku 4.5 keeps it, with the request it always
 * had (see anthropicRequest).
 */
export const BRAIN_DEFAULT_MODEL = "claude-haiku-5-5";

/**
 * How hard the model thinks before picking lookups for a question (ask.ts).
 * Lines don't think at all since 3 Dec 2026 (see anthropicRequest).
 */
export const BRAIN_EFFORT = "low";

/**
 * Room for thinking on top of a question's token cap (ask.ts). Haiku 5.5 may think
 * even at low effort, and its thinking counts against max_tokens: a cap
 * sized only for the line could be spent before a word of it was written.
 */
export const BRAIN_THINKING_ROOM = 1024;

/**
 * 1,000 lines a month (raised from 400 on 19 Oct 2026). The commentary
 * now writes far more than an intro and a recap per round - driver
 * introductions, battles, the night's bookends, the show - so a full club
 * night can take well over a hundred lines, and 400 ran out within a
 * month of race nights. At Haiku prices 1,000 lines is still a few
 * dollars a month; this is a runaway guard, not a budget.
 */
export const BRAIN_DEFAULT_MONTHLY_LINES = 1000;

/** Long enough for a broadcast recap, short enough that nothing blocks the announcer's queue behind it. */
export const BRAIN_DEFAULT_MAX_WORDS = 120;

/**
 * A night recap or a preview runs to three or four hundred words, and
 * every one of them used to be cut to maxWords - the laptop got the first
 * paragraph and nothing after it. Long pieces get this cap instead.
 */
export const BRAIN_DEFAULT_MAX_LONG_WORDS = 450;

/** The most any config may set maxLongWords to, and what the relay's route clamps a request to before the service clamps it further. */
export const BRAIN_LONG_WORDS_CEILING = 1000;

/** The plan a club has when the config says nothing: the brain is not included. */
export const BRAIN_PLAN_OFF: BrainPlan = Object.freeze({ enabled: false, monthlyLines: 0 });

/** Where the brain keeps its counts. Beside the voice's folder, not inside it: different money, different file. */
export const BRAIN_DIR = ".brain";

/** A club's standing with the brain, as the app shows it: "37 of 1,000 lines this month". */
export interface BrainUsage {
  readonly used: number;
  readonly allowance: number;
  /** When the count goes back to nothing, ISO-8601. */
  readonly resetsAt: string;
  /** False when the count could not be read and `used` is a stand-in 0. Absent means known. */
  readonly known?: boolean;
}

export interface BrainCatalogueView {
  readonly enabled: boolean;
  readonly model: string;
  readonly usage: BrainUsage;
}

export type BrainRefusal =
  /** This relay has no key, or no model: the brain is not switched on at all. */
  | "off"
  /** The relay has a brain, but this club's plan does not include it. */
  | "not-included"
  /** The club has written its allowance of lines for the month. */
  | "allowance"
  /** The club has used the day's questions or talkback presses (CAP_WINDOW_MS); the month is untouched. */
  | "day-cap"
  /** The prompt was empty, or longer than the brain will take at once. */
  | "text"
  /** The brain or the model was busy. Worth trying again later. */
  | "busy"
  /** The model answered with something unusable, or did not answer. */
  | "upstream";

export interface WriteOk {
  readonly ok: true;
  readonly text: string;
  readonly usage: BrainUsage;
  /** Anthropic's count for this line, when it gave one - for the usage log, never sent to the club. */
  readonly tokens?: { readonly input: number; readonly output: number };
}

export interface WriteNo {
  readonly ok: false;
  readonly refusal: BrainRefusal;
  readonly status: number;
  readonly message: string;
  readonly usage?: BrainUsage;
  /**
   * Anthropic itself refused or failed (a 429 or 5xx it may get over),
   * though the club is told "busy" so it tries again. For the usage log
   * only (round C, relay admin): there it is "upstream", so the admin
   * app's Health page tells Anthropic failing from the relay's own limit.
   */
  readonly fromModel?: true;
}

export type WriteResult = WriteOk | WriteNo;

/**
 * A written line with what it cost, as Anthropic reported it (24 Oct
 * 2026, relay admin round 3): the tokens go to the usage log, where the
 * admin app turns them into money.
 */
export interface WrittenLine {
  readonly text: string;
  readonly inputTokens?: number;
  readonly outputTokens?: number;
}

/**
 * What actually asks the model. Separated so the tests can run the whole
 * service without a key or a network. A plain string is still a line -
 * every test writer returns one - just one with no token counts.
 */
export type WriteFn = (
  system: string,
  user: string,
  maxTokens: number,
  temperature: number,
) => Promise<string | WrittenLine>;

/** The most talkback presses one club may make in a day (CAP_WINDOW_MS). */
export const LISTENS_PER_CLUB_PER_DAY = 300;

/** The most questions one club may ask in a day (CAP_WINDOW_MS). */
export const ASKS_PER_CLUB_PER_DAY = 600;

/**
 * The window the day's caps are counted over: the last 20 hours, not the
 * calendar day.
 *
 * WHY (3 Dec 2026, review of phase 3): counted per UTC day, a US club's
 * cap reset mid race night (UTC midnight is 7pm in New York), so the cap
 * could be spent twice in one evening. A rolling window has no reset to
 * land in the middle of anything.
 */
export const CAP_WINDOW_MS = 20 * 60 * 60 * 1000;

/** What minting a talkback token came to. */
export type ListenOutcome =
  | { readonly ok: true; readonly token: string }
  | { readonly ok: false; readonly refusal: BrainRefusal; readonly status: number; readonly message: string; readonly fromModel?: true };

/** What asking came to: the lookups picked, or a refusal like a line's. */
export type AskOutcome =
  | { readonly ok: true; readonly picked: AskPicked }
  | { readonly ok: false; readonly refusal: BrainRefusal; readonly status: number; readonly message: string; readonly fromModel?: true };

/** Thrown by a WriteFn when the model itself failed, so the service can tell "busy" from "broken". */
export class BrainUpstreamError extends Error {
  constructor(
    message: string,
    readonly retryable: boolean,
  ) {
    super(message);
    this.name = "BrainUpstreamError";
  }
}

export interface BrainServiceOptions {
  readonly config: BrainConfig;
  readonly dataDir: string;
  /** Absent means no key: the brain answers "off" to everything rather than failing. */
  readonly write?: WriteFn | undefined;
  /** The ask's first leg (ask.ts). Absent means asking answers "off". */
  readonly pick?: PickFn | undefined;
  /** Mints talkback's single-use speech-to-text tokens (listen.ts). Absent: talkback uses the laptop's own speech recognition. */
  readonly listen?: ListenTokenFn | undefined;
  readonly log?: ((line: string) => void) | undefined;
  readonly now?: (() => Date) | undefined;
  /** File ownership for the counts, when the relay has given up root. */
  readonly owner?: { readonly uid: number; readonly gid: number } | undefined;
}

/** The longest prompt a laptop may send. The facts for a recap are a few hundred characters; this is far above that and well below anything that costs real money. */
const MAX_PROMPT_CHARS = 8_000;

/**
 * At most two lines being written for one club at a time.
 *
 * A race night asks for these one at a time with gaps between, so two is
 * already slack. The cap exists because a laptop in a retry loop should
 * cost a club its allowance slowly enough to notice, not in a burst.
 */
const MAX_IN_FLIGHT_PER_CLUB = 2;

/**
 * How many times a count file write is attempted before giving up. Three
 * tries at 20ms and 40ms covers the brief window a Windows virus scanner
 * holds a file it has just seen written; anything past that is a real
 * problem with the disk and should be reported rather than waited on.
 */
const SAVE_ATTEMPTS = 3;

export class BrainService {
  private readonly config: BrainConfig;
  private readonly dataDir: string;
  private readonly writeFn: WriteFn | undefined;
  private readonly pickFn: PickFn | undefined;
  private readonly listenFn: ListenTokenFn | undefined;
  private readonly log: (line: string) => void;
  private readonly now: () => Date;
  private readonly owner: { readonly uid: number; readonly gid: number } | undefined;

  /** Lines being written right now, by club. */
  private readonly inFlight = new Map<string, number>();
  /** Asks being picked right now, by club - kept apart from lines, so a question isn't "busy" because two lines are being written. */
  private readonly askInFlight = new Map<string, number>();
  /** When each recent talkback token and ask was given, by "kind|club", for the day's caps. */
  private readonly recent = new Map<string, number[]>();

  /**
   * One write of a club's count at a time.
   *
   * Two lines finishing together would otherwise both read the same count,
   * both add one, and both save - and the club would have spent two lines
   * off an allowance that only moved by one. Same reasoning as voice.ts.
   */
  private readonly counting = new Map<string, Promise<unknown>>();

  /** Each club's top-up file, as last read, by its modification time - see topUpFor. */
  private readonly topUpCache = new Map<string, { mtimeMs: number; months: Readonly<Record<string, number>> }>();

  constructor(options: BrainServiceOptions) {
    this.config = options.config;
    this.dataDir = options.dataDir;
    this.writeFn = options.write;
    this.pickFn = options.pick;
    this.listenFn = options.listen;
    this.log = options.log ?? (() => {});
    this.now = options.now ?? (() => new Date());
    this.owner = options.owner;
  }

  /** The model lines are written with, for the usage log. */
  get model(): string {
    return this.config.model;
  }

  /** The longest a normal line may be; anything asked for over this is a long piece. */
  get maxWords(): number {
    return this.config.maxWords;
  }

  /** True when this relay could write a line for somebody - a model and a key. */
  get available(): boolean {
    return this.writeFn !== undefined && this.config.model.length > 0;
  }

  /** What the app shows on the Commentary page: whether the brain is on for this club, and where its month stands. */
  async catalogue(club: string, plan: BrainPlan): Promise<BrainCatalogueView> {
    const on = this.available && plan.enabled;

    return {
      enabled: on,
      model: on ? this.config.model : "",
      usage: await this.usageFor(club, plan),
    };
  }

  /**
   * Where this club's month stands, for the usage route and the manager's
   * phone - read, never spent. A club whose plan does not include the
   * brain, or a relay with no key, reads enabled:false with no allowance,
   * and still shows what it used.
   */
  async usage(club: string, plan: BrainPlan): Promise<MeterUsage> {
    const enabled = this.available && plan.enabled;
    const read = await this.usageFor(club, plan);
    const topUp = enabled ? await this.topUpFor(club, monthOf(this.now())) : 0;

    return {
      enabled,
      used: read.used,
      allowance: enabled ? plan.monthlyLines + topUp : 0,
      topUp,
      resetsAt: read.resetsAt,
      known: read.known !== false,
    };
  }

  /**
   * One line of commentary, written to order.
   *
   * `system` is the announcer's character and the rules it writes under;
   * `user` carries the facts HeatCaller has already worked out. The model
   * is never asked to work anything out - only to phrase it - which is
   * what keeps a wrong lap time out of the PA.
   */
  async write(
    club: string,
    plan: BrainPlan,
    system: string,
    user: string,
    maxWords: number,
    temperature: number,
  ): Promise<WriteResult> {
    if (!this.available) {
      return {
        ok: false,
        refusal: "off",
        status: 503,
        message:
          "The HeatCaller commentary brain isn't switched on, so the model built into HeatCaller writes on the race laptop instead. " +
          "The announcer's normal lines are unaffected.",
      };
    }

    if (!plan.enabled) {
      return {
        ok: false,
        refusal: "not-included",
        status: 403,
        message: "Commentary isn't included for this club yet.",
        // WHY (20 Oct 2026): this used to carry usageFor's figures, whose
        // allowance is the default 1,000 lines even for a plan without the
        // brain - and the app showed it as a real meter, contradicting the
        // usage route's allowance of 0. Like voice's not-included refusals,
        // it now carries no figures at all.
      };
    }

    const prompt = user.trim();

    if (prompt.length === 0 || prompt.length > MAX_PROMPT_CHARS || system.length > MAX_PROMPT_CHARS) {
      return {
        ok: false,
        refusal: "text",
        status: 400,
        message: `A commentary request must carry facts, and no more than ${MAX_PROMPT_CHARS} characters of them.`,
      };
    }

    const running = this.inFlight.get(club) ?? 0;

    if (running >= MAX_IN_FLIGHT_PER_CLUB) {
      return {
        ok: false,
        refusal: "busy",
        status: 429,
        message: "Already writing for this club. The announcer carries on with its usual lines.",
        usage: await this.usageFor(club, plan),
      };
    }

    // The slot is taken here, before anything below waits. Taken after the
    // wait, every request that arrived together had read the same count
    // and passed the check above, and the cap held nothing back.
    this.inFlight.set(club, running + 1);

    const release = () => {
      const left = (this.inFlight.get(club) ?? 1) - 1;

      if (left <= 0) {
        this.inFlight.delete(club);
      } else {
        this.inFlight.set(club, left);
      }
    };

    // Spent before the model is asked, not after. Two requests arriving
    // together must not both read the same count, both pass, and both
    // spend - so the allowance moves first and is handed back below if
    // nothing came of it. It never throws - see reserve - so the returns
    // below are every way out, and each gives the slot back.
    const reserved = await this.reserve(club, plan);

    if (reserved === "unreadable") {
      release();

      return {
        ok: false,
        refusal: "busy",
        status: 503,
        message: "The commentary brain can't check this club's allowance just now.",
      };
    }

    if (reserved === "spent") {
      release();

      return {
        ok: false,
        refusal: "allowance",
        status: 429,
        message:
          "This club has used its commentary allowance for the month. The announcer's normal lines carry on as usual.",
        usage: await this.usageFor(club, plan),
      };
    }

    try {
      // A normal line is held to maxWords, as ever. A request for more than
      // that is a long piece - a recap, a preview - and gets maxLongWords,
      // so it is not cut off after its first paragraph. The token budget
      // below follows whichever cap applies.
      const longest = Math.max(this.config.maxWords, this.config.maxLongWords ?? BRAIN_DEFAULT_MAX_LONG_WORDS);
      const words = maxWords > this.config.maxWords
        ? Math.min(maxWords, longest)
        : Math.max(10, Math.min(maxWords, this.config.maxWords));

      // Roughly four tokens to three words, rounded up and given room:
      // the cap is a safety net against a model that will not stop, not
      // the length being asked for - the prompt asks for that in words.
      // Raised by a third on 2 Dec 2026: Haiku 5.5 counts the same text as
      // about 30% more tokens, so the old cap would cut a line short.
      const maxTokens = Math.ceil(words * 2.6) + 40;

      const answer = await (this.writeFn as WriteFn)(system, prompt, maxTokens, temperature);
      const line = (typeof answer === "string" ? answer : answer.text).trim();
      const tokens =
        typeof answer !== "string" && typeof answer.inputTokens === "number" && typeof answer.outputTokens === "number"
          ? { input: answer.inputTokens, output: answer.outputTokens }
          : undefined;

      if (line.length === 0) {
        await this.refund(club, reserved.month);

        return {
          ok: false,
          refusal: "upstream",
          status: 502,
          message: "The commentary brain answered with nothing.",
          usage: await this.usageFor(club, plan),
        };
      }

      return { ok: true, text: line, usage: await this.usageFor(club, plan), ...(tokens === undefined ? {} : { tokens }) };
    } catch (error) {
      // A line that was never written is a line the club keeps.
      await this.refund(club, reserved.month);

      const upstream = error instanceof BrainUpstreamError;
      const retryable = upstream && error.retryable;

      this.log(`[brain] "${club}": ${error instanceof Error ? error.message : String(error)}`);

      return {
        ok: false,
        refusal: retryable ? "busy" : "upstream",
        status: retryable ? 429 : 502,
        ...(upstream ? { fromModel: true as const } : {}),
        message: retryable
          ? "The commentary brain is busy. The announcer carries on with its usual lines."
          : "The commentary brain couldn't write that one.",
        usage: await this.usageFor(club, plan),
      };
    } finally {
      release();
    }
  }

  /**
   * The ask's first leg (co-announcer plan, phase 3 step 3): which of the
   * app's lookups answer the announcer's question. Gated like a line - the
   * brain on, the plan including it, at most two at once for a club - but
   * not counted against the month: the line written from the lookups'
   * facts (brain/write) is the one that counts.
   */
  async ask(club: string, plan: BrainPlan, question: string, names: readonly string[]): Promise<AskOutcome> {
    if (!this.available || this.pickFn === undefined) {
      return { ok: false, refusal: "off", status: 503, message: "Asking isn't switched on for this relay." };
    }

    if (!plan.enabled) {
      return { ok: false, refusal: "not-included", status: 403, message: "Commentary isn't included for this club yet." };
    }

    // WHY (3 Dec 2026, review of phase 3): the pick costs HeatCaller a
    // model call, and with the month's lines spent the second leg can't
    // write anything anyway - so it is refused up front, and capped per
    // club for the day like talkback.
    const usage = await this.usageFor(club, plan);

    if (usage.known !== false && usage.used >= usage.allowance) {
      return { ok: false, refusal: "allowance", status: 429, message: "This month's lines are used up." };
    }

    if (this.recentCount(`ask|${club}`) >= ASKS_PER_CLUB_PER_DAY) {
      return { ok: false, refusal: "day-cap", status: 429, message: "That's today's questions for this club." };
    }

    const running = this.askInFlight.get(club) ?? 0;

    if (running >= MAX_IN_FLIGHT_PER_CLUB) {
      return { ok: false, refusal: "busy", status: 429, message: "Already working for this club." };
    }

    this.askInFlight.set(club, running + 1);

    try {
      const picked = await this.pickFn(question, names);
      this.noteRecent(`ask|${club}`);
      return { ok: true, picked };
    } catch (error) {
      const upstream = error instanceof BrainUpstreamError;
      const retryable = upstream && error.retryable;
      this.log(`[brain] "${club}" ask: ${error instanceof Error ? error.message : String(error)}`);

      return {
        ok: false,
        refusal: retryable ? "busy" : "upstream",
        status: retryable ? 429 : 502,
        ...(upstream ? { fromModel: true as const } : {}),
        message: retryable ? "The brain is busy." : "The brain couldn't pick that one.",
      };
    } finally {
      const left = (this.askInFlight.get(club) ?? 1) - 1;

      if (left <= 0) {
        this.askInFlight.delete(club);
      } else {
        this.askInFlight.set(club, left);
      }
    }
  }

  /** How many talkback tokens or asks this key had in the cap window. */
  private recentCount(key: string): number {
    const since = this.now().getTime() - CAP_WINDOW_MS;
    const kept = (this.recent.get(key) ?? []).filter((at) => at > since);

    if (kept.length === 0) {
      this.recent.delete(key);
    } else {
      this.recent.set(key, kept);
    }

    return kept.length;
  }

  private noteRecent(key: string): void {
    const list = this.recent.get(key) ?? [];
    list.push(this.now().getTime());
    this.recent.set(key, list);
  }

  /**
   * A single-use token for one talkback press (listen.ts), on the same plan
   * gate as asking: talkback is how a question is asked. Not counted against
   * the month's lines - a question costs a fraction of a cent of listening.
   */
  async listen(club: string, plan: BrainPlan): Promise<ListenOutcome> {
    if (!this.available || this.listenFn === undefined) {
      return { ok: false, refusal: "off", status: 503, message: "Talkback isn't switched on for this relay." };
    }

    if (!plan.enabled) {
      return { ok: false, refusal: "not-included", status: 403, message: "Commentary isn't included for this club yet." };
    }

    // WHY (2 Dec 2026, review of phase 3): each token is up to
    // LISTEN_MAX_SECONDS on HeatCaller's own speech-to-text bill, and the
    // traffic limit alone would let a stuck macro pad mint all night. A
    // race night asks a few dozen questions; past the cap the laptop hears
    // them itself. Counted over the last 20 hours, in memory: a restart
    // only forgives. Only tokens actually given count (3 Dec 2026, review
    // of phase 3): a run of failed mints used to spend the cap.
    if (this.recentCount(`listen|${club}`) >= LISTENS_PER_CLUB_PER_DAY) {
      return { ok: false, refusal: "day-cap", status: 429, message: "That's today's talkback for this club; the laptop hears questions itself until tomorrow." };
    }

    try {
      const token = await this.listenFn();
      this.noteRecent(`listen|${club}`);
      return { ok: true, token };
    } catch (error) {
      const upstream = error instanceof BrainUpstreamError;
      const retryable = upstream && error.retryable;
      this.log(`[brain] "${club}" talkback token: ${error instanceof Error ? error.message : String(error)}`);

      return {
        ok: false,
        refusal: retryable ? "busy" : "upstream",
        status: retryable ? 429 : 502,
        ...(upstream ? { fromModel: true as const } : {}),
        message: "Speech to text couldn't be reached.",
      };
    }
  }

  // --- The allowance --------------------------------------------------------

  private async usageFor(club: string, plan: BrainPlan): Promise<BrainUsage> {
    const month = monthOf(this.now());
    const read = await this.readCount(club, month);

    return {
      used: read === "unreadable" ? 0 : read.used,
      allowance: plan.monthlyLines + (await this.topUpFor(club, month)),
      resetsAt: resetOf(this.now()),
      ...(read === "unreadable" ? { known: false } : {}),
    };
  }

  /**
   * Takes one line off this club's month, or says why it cannot.
   *
   * "unreadable" is its own answer rather than being treated as nothing
   * used: a count file that will not read must never hand a club a fresh
   * allowance by accident. The brain would rather write nothing than spend
   * against a number it does not trust.
   */
  private async reserve(club: string, plan: BrainPlan): Promise<{ month: string } | "spent" | "unreadable"> {
    try {
      return await this.reserveOrThrow(club, plan);
    } catch (error) {
      // A disk that would not take the count. Answered as "cannot check
      // just now" rather than thrown: this is called from write(), and an
      // exception there would reach the request handler as a 500 for what
      // is only a line of colour nobody is waiting on.
      this.log(`[brain] "${club}": could not take a line off the month (${String(error)}).`);
      return "unreadable";
    }
  }

  private async reserveOrThrow(club: string, plan: BrainPlan): Promise<{ month: string } | "spent" | "unreadable"> {
    return (await this.serialise(club, async () => {
      const month = monthOf(this.now());
      const read = await this.readCount(club, month);

      if (read === "unreadable") {
        return "unreadable" as const;
      }

      // The plan and whatever brain-topup gave for this month, read fresh
      // (one stat) so a top-up given while the relay is up counts on the
      // club's very next line.
      if (read.used >= plan.monthlyLines + (await this.topUpFor(club, month))) {
        return "spent" as const;
      }

      await this.saveCount(club, month, read.used + 1, read.history);

      return { month };
    })) as { month: string } | "spent" | "unreadable";
  }

  /** Hands a line back when nothing came of it. Best effort: a failure here costs the club one line, not a race. */
  private async refund(club: string, month: string): Promise<void> {
    try {
      await this.serialise(club, async () => {
        // A line reserved just before midnight on the last of the month can
        // fail just after it. Its line came out of the old month, which has
        // gone - and the file now holds the new one, so counting it back
        // there would write the old month over the new month's count and
        // lose its history. Nothing is handed back then, as the voice does.
        if (monthOf(this.now()) !== month) {
          return;
        }

        const read = await this.readCount(club, month);

        if (read === "unreadable") {
          return;
        }

        await this.saveCount(club, month, Math.max(0, read.used - 1), read.history);
      });
    } catch (error) {
      this.log(`[brain] "${club}": could not hand back a line (${String(error)}).`);
    }
  }

  /**
   * Lines added to this club's allowance for <month> by whoever runs the
   * relay (`brain-topup`, see voiceadmin.ts) - nothing when there is none.
   *
   * The voice's arrangement exactly (VoiceService.topUpFor): a file of its
   * own that only the command writes and this only reads, so a top-up can
   * never be lost to a count being saved at the same moment, and kept in
   * memory against the file's modification time so asking costs one stat.
   * An unreadable file is no top-up, not no commentary.
   */
  private async topUpFor(club: string, month: string): Promise<number> {
    // The operator's top-ups and the relay's automatic ones (autotopup.ts),
    // each from the file only its own writer writes.
    this.autoTopUps ??= new AutoTopUps(this.dataDir);
    return (await this.operatorTopUpFor(club, month)) + (await this.autoTopUps.total(club, "commentary", month));
  }

  private autoTopUps: AutoTopUps | undefined;

  private async operatorTopUpFor(club: string, month: string): Promise<number> {
    const path = brainTopUpPath(this.dataDir, club);
    const info = await stat(path).catch(() => undefined);

    if (info === undefined || !info.isFile()) {
      this.topUpCache.delete(club);
      return 0;
    }

    let known = this.topUpCache.get(club);

    if (known === undefined || known.mtimeMs !== info.mtimeMs) {
      try {
        known = { mtimeMs: info.mtimeMs, months: readTopUps(JSON.parse(await readFile(path, "utf8")) as unknown) };
      } catch {
        this.topUpCache.delete(club);
        return 0;
      }

      this.topUpCache.set(club, known);
    }

    return known.months[month] ?? 0;
  }

  /** One count operation per club at a time - see the note on `counting`. */
  private async serialise<T>(club: string, work: () => Promise<T>): Promise<T> {
    const before = this.counting.get(club) ?? Promise.resolve();

    // `then(work, work)` on purpose: the next operation runs whether the
    // one before it worked or threw. A failed save must not wedge every
    // later line for that club behind a promise that never settles well.
    const mine = before.then(work, work);
    const guard = mine.then(
      () => {},
      () => {},
    );

    this.counting.set(club, guard);

    try {
      return await mine;
    } finally {
      // Only when nothing queued behind this one. Deleting unconditionally
      // would drop a chain another caller is already waiting on, and two
      // counts would run at once - the exact race this exists to stop.
      if (this.counting.get(club) === guard) {
        this.counting.delete(club);
      }
    }
  }

  private async readCount(
    club: string,
    month: string,
  ): Promise<{ used: number; history: Readonly<Record<string, number>> } | "unreadable"> {
    let raw: string;

    try {
      raw = await readFile(brainUsagePath(this.dataDir, club), "utf8");
    } catch (error) {
      // No file at all is a club that has never had a line written: zero
      // used, which is the truth. Anything else is a file that should be
      // readable and is not, and that is not something to spend against.
      if ((error as NodeJS.ErrnoException).code === "ENOENT") {
        return { used: 0, history: {} };
      }

      this.log(`[brain] "${club}": could not read the count (${String(error)}); not spending against it until it reads.`);
      return "unreadable";
    }

    try {
      const parsed: unknown = JSON.parse(raw);

      // readUsageRecord reads anything that is not an object as zero, and
      // the next save would then write a fresh count over the file - spent
      // against and erased. Refused instead, as the voice's readUsageFile
      // does. 17 Oct 2026, Bug Hunt 8, A22-2.
      if (typeof parsed !== "object" || parsed === null || Array.isArray(parsed)) {
        this.log(`[brain] "${club}": the count file does not hold a count; not spending against it until it is mended.`);
        return "unreadable";
      }

      return readUsageRecord(parsed, month);
    } catch (error) {
      this.log(`[brain] "${club}": the count is not readable JSON (${String(error)}); not spending against it.`);
      return "unreadable";
    }
  }

  private async saveCount(
    club: string,
    month: string,
    used: number,
    history: Readonly<Record<string, number>>,
  ): Promise<void> {
    const path = brainUsagePath(this.dataDir, club);

    await mkdir(dirname(path), { recursive: true });

    const kept = Object.entries(history)
      .filter(([key]) => key < month)
      .sort(([a], [b]) => (a < b ? 1 : -1))
      .slice(0, VOICE_HISTORY_MONTHS)
      .reduce<Record<string, number>>((all, [key, value]) => {
        all[key] = value;
        return all;
      }, {});

    const bytes = Buffer.from(JSON.stringify({ month, used, history: kept }), "utf8");

    // Windows refuses a rename onto a path something else still has open,
    // with EPERM, and "something else" is routinely a virus scanner that
    // opened the file a millisecond ago because it was just written. It
    // clears on its own in a few milliseconds. Writes here are already
    // serialised per club, so this is not a race of ours to fix - it is
    // the filesystem needing a moment, and the alternative is a club
    // losing a count to an antivirus.
    for (let attempt = 1; ; attempt++) {
      try {
        await writeFileAtomically(path, bytes, this.owner);
        return;
      } catch (error) {
        const code = (error as NodeJS.ErrnoException).code;
        const worthRetrying = code === "EPERM" || code === "EBUSY" || code === "EACCES";

        if (!worthRetrying || attempt >= SAVE_ATTEMPTS) {
          throw error;
        }

        await new Promise((done) => setTimeout(done, attempt * 20));
      }
    }
  }
}

/** Where a club's line count lives. */
export function brainUsagePath(dataDir: string, club: string): string {
  return join(dataDir, BRAIN_DIR, "usage", `${club}.json`);
}

/** Where the lines given to a club on top of its plan are kept, by month - see brain-topup in voiceadmin.ts. */
export function brainTopUpPath(dataDir: string, club: string): string {
  return join(dataDir, BRAIN_DIR, "topups", `${club}.json`);
}

/**
 * Asks Claude for the line, over the Messages API.
 *
 * Plain fetch rather than the SDK: one POST with no streaming and no tool
 * use is not worth a dependency on a relay that currently has none but
 * TypeScript itself.
 *
 * NO "DON'T TRAIN" FLAG TO SEND (15 Nov 2026, children's privacy, plan 2.3).
 * The Messages API has no per-request no-training or no-retention switch,
 * and none is needed: Anthropic does not train on commercial API data by
 * default. Its written answers on retention and training are filed with
 * the other vendors' in website/legal-drafts. Neither the facts nor the
 * line written are ever logged here - the error below carries Anthropic's
 * own answer, never the prompt - and usage logs keep counts only (see
 * Relay.brainWrite).
 */
export function anthropicWriter(apiKey: string, model: string, timeoutMs = 20_000): WriteFn {
  // The temperature is sent only to a model older than Claude 5: Haiku 5.5
  // answers 400 to it. See anthropicRequest.
  return async (system, user, maxTokens, temperature) => {
    const give = AbortSignal.timeout(timeoutMs);

    let response: Response;

    try {
      response = await fetch("https://api.anthropic.com/v1/messages", {
        method: "POST",
        headers: {
          "content-type": "application/json",
          "x-api-key": apiKey,
          "anthropic-version": "2023-06-01",
        },
        body: JSON.stringify(anthropicRequest(model, system, user, maxTokens, temperature)),
        signal: give,
      });
    } catch (error) {
      // A timeout or a dead network: worth trying again, so the app may
      // ask for the next line rather than giving up on the brain.
      throw new BrainUpstreamError(`the model could not be reached (${String(error)})`, true);
    }

    if (!response.ok) {
      const body = (await response.text().catch(() => "")).slice(0, 300);

      // 429 is rate limiting and 5xx is their end: both pass. 400 and 401
      // are this relay's mistake - a bad key, a model that does not exist
      // - and retrying those just spends the club's allowance on the same
      // failure, so they do not.
      const retryable = response.status === 429 || response.status >= 500;

      throw new BrainUpstreamError(`the model answered ${response.status}: ${body}`, retryable);
    }

    const payload = (await response.json().catch(() => null)) as
      | {
          content?: { type?: string; text?: string }[];
          stop_reason?: unknown;
          usage?: {
            input_tokens?: unknown;
            output_tokens?: unknown;
            cache_creation_input_tokens?: unknown;
            cache_read_input_tokens?: unknown;
          };
        }
      | null;

    // Haiku 5.5 can decline a request (a 200 with stop_reason "refusal").
    // Not worth retrying: the same facts would be declined again, and the
    // app's own model writes the line instead.
    if (payload?.stop_reason === "refusal") {
      throw new BrainUpstreamError("the model declined to write this line", false);
    }

    const text = (payload?.content ?? [])
      .filter((part) => part?.type === "text" && typeof part.text === "string")
      .map((part) => part.text as string)
      .join(" ")
      .trim();

    if (text.length === 0) {
      throw new BrainUpstreamError("the model answered with no text", false);
    }

    // What the line cost, as Anthropic counted it - for the usage log.
    // input_tokens leaves out any part read from or written to the cache,
    // which come back on their own; all three are what the model read.
    const cached = (n: unknown): number => (typeof n === "number" ? n : 0);
    const usage = payload?.usage;
    const input =
      typeof usage?.input_tokens === "number"
        ? usage.input_tokens + cached(usage.cache_creation_input_tokens) + cached(usage.cache_read_input_tokens)
        : undefined;
    const output = usage?.output_tokens;

    return typeof input === "number" && typeof output === "number"
      ? { text, inputTokens: input, outputTokens: output }
      : { text };
  };
}

/**
 * Whether a model is from the Claude 5 family, which takes an effort level,
 * may think before it writes, and refuses a temperature. Older models
 * (Haiku 4.5, still named in a relay config written before 2 Dec 2026) are
 * the other way round: they answer 400 to an effort level, so they are sent
 * exactly what they were sent before.
 */
export function isClaude5(model: string): boolean {
  return /^(?:anthropic\.)?claude-(?:haiku|sonnet|opus|fable|mythos)-5(?:[-.@]|$)/i.test(model.trim());
}

/**
 * The Messages API request for one line.
 *
 * A Claude 5 model gets no temperature (it refuses one) and no thinking.
 * An older model gets the request it always had, with
 * its temperature. No prompt caching: the app's system prompt ends with
 * tonight's worn phrases and the race's terms, which change from line to
 * line, so a cached copy would never be read again and each line would pay
 * the cache-write premium instead. Caching waits for a prompt whose fixed
 * part arrives apart from what changes (co-announcer plan, phase 3 step 3).
 */
/**
 * WHY (3 Dec 2026, Asher: "yes", after timing the brain on Haiku 5.5): at
 * low effort Haiku 5.5 still thought before the long pieces - the night
 * ahead and the race summary - writing 400 to 700 tokens of thinking and
 * taking 2.4 to 3.8 s, where with thinking off every line came back in
 * about a second (slowest 1.2 s, 25 calls each) and read no worse. It also
 * cost 23 cents a thousand lines against 14. A line is phrasing, not
 * reasoning: the facts are worked out before the brain is asked. Picking
 * lookups for a question (ask.ts) keeps its low effort; it already came
 * back in under a second.
 */
export function anthropicRequest(
  model: string,
  system: string,
  user: string,
  maxTokens: number,
  temperature: number,
): Record<string, unknown> {
  const messages = [{ role: "user", content: user }];

  return isClaude5(model)
    ? { model, max_tokens: maxTokens, thinking: { type: "disabled" }, system, messages }
    : { model, max_tokens: maxTokens, temperature, system, messages };
}

/** Reads the brain block of the config, and refuses to start rather than starting wrong. */
export function readBrainConfig(value: unknown, source: string): BrainConfig {
  if (value === undefined || value === null) {
    return {
      model: "",
      monthlyLines: BRAIN_DEFAULT_MONTHLY_LINES,
      maxWords: BRAIN_DEFAULT_MAX_WORDS,
      maxLongWords: BRAIN_DEFAULT_MAX_LONG_WORDS,
    };
  }

  if (typeof value !== "object" || Array.isArray(value)) {
    throw new Error(`"brain" in ${source} must be an object.`);
  }

  const raw = value as Record<string, unknown>;
  const model = typeof raw["model"] === "string" ? raw["model"].trim() : BRAIN_DEFAULT_MODEL;

  return {
    model,
    monthlyLines: wholeNumber(
      raw["monthlyLines"],
      BRAIN_DEFAULT_MONTHLY_LINES,
      0,
      1_000_000,
      "brain.monthlyLines",
      source,
    ),
    maxWords: wholeNumber(raw["maxWords"], BRAIN_DEFAULT_MAX_WORDS, 10, 500, "brain.maxWords", source),
    maxLongWords: wholeNumber(
      raw["maxLongWords"],
      BRAIN_DEFAULT_MAX_LONG_WORDS,
      10,
      BRAIN_LONG_WORDS_CEILING,
      "brain.maxLongWords",
      source,
    ),
  };
}

/** Reads one club's brain plan. Opt-in, like the voice, and for the same reason: it spends money. */
export function readBrainPlan(value: unknown, defaults: BrainConfig, club: string, source: string): BrainPlan {
  if (value === undefined || value === null) {
    return { enabled: false, monthlyLines: defaults.monthlyLines };
  }

  if (typeof value !== "object" || Array.isArray(value)) {
    throw new Error(`"brain" for club "${club}" in ${source} must be an object.`);
  }

  const raw = value as Record<string, unknown>;

  return {
    enabled: raw["enabled"] === true,
    monthlyLines: wholeNumber(
      raw["monthlyLines"],
      defaults.monthlyLines,
      0,
      1_000_000,
      `brain.monthlyLines for club "${club}"`,
      source,
    ),
  };
}

function wholeNumber(value: unknown, fallback: number, low: number, high: number, what: string, source: string): number {
  if (value === undefined || value === null) {
    return fallback;
  }

  if (typeof value !== "number" || !Number.isInteger(value) || value < low || value > high) {
    throw new Error(`"${what}" in ${source} must be a whole number from ${low} to ${high}, not ${JSON.stringify(value)}.`);
  }

  return value;
}
