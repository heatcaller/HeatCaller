// Asking HeatCaller a question (co-announcer plan, phase 3 step 3).
//
// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
// without seeking approval"): the announcer asks something the app's fixed
// answers don't cover ("how's Mia done against Jake tonight?"). The model is
// never trusted with a figure, so asking is two stateless legs. In this one
// the model reads the question and picks which lookups would answer it, from
// a fixed list; the app runs them on its own timing and history. The second
// leg is the ordinary brain/write: the facts the lookups found go in, one
// line comes out, and the app checks every name and figure in it before it
// can reach the room. Nothing is kept between the legs, so no model's
// reasoning is ever replayed and the relay holds no state.

import { BrainUpstreamError, BRAIN_EFFORT, BRAIN_THINKING_ROOM, isClaude5 } from "./brain.js";

/** A lookup the model may pick. The app runs it; the relay only checks it was asked for properly. */
export interface AskPick {
  readonly tool: AskToolName;
  readonly args: Readonly<Record<string, string | number>>;
}

export type AskToolName =
  | "where_is"
  | "gap_between"
  | "best_lap"
  | "who_is_at"
  | "head_to_head"
  | "race_state"
  | "next_race"
  | "last_result"
  | "driver_tonight";

/** What the first leg found: the lookups to run, or that nothing in the list answers it. */
export type AskPicked =
  | { readonly kind: "picks"; readonly picks: readonly AskPick[]; readonly inputTokens?: number; readonly outputTokens?: number }
  | { readonly kind: "cant-answer"; readonly inputTokens?: number; readonly outputTokens?: number };

/** Asks the model which lookups answer a question. Separated so the tests run without a key. */
export type PickFn = (question: string, names: readonly string[]) => Promise<AskPicked>;

/** The longest question taken. A spoken question is a sentence. */
export const ASK_MAX_QUESTION = 300;

/** The most names sent: tonight's race and the grids coming up. */
export const ASK_MAX_NAMES = 80;

/** The most lookups one question may run. */
export const ASK_MAX_PICKS = 3;

const driver = (what: string) => ({ type: "string", description: `${what}, written exactly as it appears under Drivers.` });

/**
 * The lookups, in a fixed order and wording: with the rules below they are
 * the part of every request that never changes, so Claude 5 models read it
 * from the cache. Names are never put in a schema - that would change it
 * on every question and the cache would never be read.
 */
export const ASK_TOOLS = Object.freeze([
  {
    name: "where_is",
    description: "Where one driver is in the race on track now: their place, and the gap to the car ahead.",
    input_schema: { type: "object", properties: { driver: driver("The driver") }, required: ["driver"], additionalProperties: false },
  },
  {
    name: "gap_between",
    description: "The gap on track now between two drivers in the race, or that one is a lap or more behind the other.",
    input_schema: {
      type: "object",
      properties: { driver_a: driver("The first driver"), driver_b: driver("The second driver") },
      required: ["driver_a", "driver_b"],
      additionalProperties: false,
    },
  },
  {
    name: "best_lap",
    description: "One driver's best lap in the race on track now.",
    input_schema: { type: "object", properties: { driver: driver("The driver") }, required: ["driver"], additionalProperties: false },
  },
  {
    name: "who_is_at",
    description: "Which driver is in a given place in the race on track now. Place 1 is the leader.",
    input_schema: {
      type: "object",
      properties: { place: { type: "integer", minimum: 1, maximum: 60, description: "The place, 1 for the leader." } },
      required: ["place"],
      additionalProperties: false,
    },
  },
  {
    name: "head_to_head",
    description:
      "How two drivers have done against each other in the club's saved races: how many races together, and how many times each finished ahead. Use for questions about a rivalry, about tonight or about history between two drivers.",
    input_schema: {
      type: "object",
      properties: { driver_a: driver("The first driver"), driver_b: driver("The second driver") },
      required: ["driver_a", "driver_b"],
      additionalProperties: false,
    },
  },
  {
    name: "race_state",
    description: "The race on track as a whole: who leads, the time or laps left, and the fastest lap so far.",
    input_schema: { type: "object", properties: {}, additionalProperties: false },
  },
  // WHY (3 Dec 2026, co-announcer plan phase 4, revised after its lookback):
  // between races the announcer asks about the race coming up and the one
  // just run, and the only lookup that wasn't about the race on track was
  // head_to_head - so "who's on pole?" had nothing to answer it, or the
  // race just finished answered it wrongly.
  {
    name: "next_race",
    description: "The next race to run: its name and its grid in order, pole first. Use for questions about the next race, who is in it, or who starts where.",
    input_schema: { type: "object", properties: {}, additionalProperties: false },
  },
  {
    name: "last_result",
    description: "The race that finished last: its name and the finishing order, winner first. Use for questions about who won or how the last race finished.",
    input_schema: { type: "object", properties: {}, additionalProperties: false },
  },
  {
    name: "driver_tonight",
    description: "One driver's races tonight: where they finished in each, and their best lap in each.",
    input_schema: { type: "object", properties: { driver: driver("The driver") }, required: ["driver"], additionalProperties: false },
  },
  {
    name: "cant_answer",
    description:
      "Call this, and nothing else, when none of the lookups above would answer the question: it is about something they don't cover, it names a driver who isn't under Drivers, or it isn't a question about the racing.",
    input_schema: { type: "object", properties: {}, additionalProperties: false },
  },
]);

/**
 * The rules for picking. Fixed, like the tools: the question and tonight's
 * names go in the user message, never here.
 */
export const ASK_RULES = [
  "You help the announcer at a radio-controlled car race. The announcer has asked a question out loud, during a race or between races, and needs a fact from the timing.",
  "You never answer the question yourself and never write a sentence for the room. Your only job is to choose which lookups would give the facts that answer it, by calling them.",
  "Rules:",
  "- Call between one and three lookups, all in one turn. Pick the fewest that answer the question.",
  "- Write every driver exactly as their name appears under Drivers. Speech to text may have misheard a name: pick the driver under Drivers it most plainly means. If it could mean two drivers, or none, call cant_answer.",
  "- A place may be said as a word (\"third\"), as \"P3\", or as \"the leader\" (place 1).",
  "- A question may be followed by \"Earlier question:\", the one asked just before it. Use it only to tell who \"him\", \"her\" or \"them\" means, or what \"and second?\" is about.",
  "- \"Him\", \"her\" or \"them\" with no name, here or in the earlier question, means you can't tell who: call cant_answer.",
  "- Questions about the track, the weather, the rules, the club, results from other nights that aren't between two drivers, or anything else the lookups don't cover: call cant_answer.",
  "- Never make up a lookup or an argument the lookup doesn't take.",
  "Examples of picking:",
  "- \"how far back is Mia from the lead\" -> where_is(driver: Mia ...).",
  "- \"what's between Jake and Lily\" -> gap_between(driver_a: Jake ..., driver_b: Lily ...).",
  "- \"has Tom ever beaten Sam\" -> head_to_head(driver_a: Tom ..., driver_b: Sam ...).",
  "- \"who's quickest and how long's left\" -> race_state().",
  "- \"who's on pole for the next one\" -> next_race().",
  "- \"who won that\" -> last_result().",
  "- \"how's Mia's night going\" -> driver_tonight(driver: Mia ...).",
  "- \"what's the lap record here\" -> cant_answer().",
].join("\n");

/** The user message: tonight's names, then the question. Everything that changes is here. */
export function askUserMessage(question: string, names: readonly string[]): string {
  return `Drivers:\n${names.map((n) => `- ${n}`).join("\n")}\n\nQuestion: ${question}`;
}

/**
 * The Messages API request for the first leg. A Claude 5 model gets low
 * effort, room for thinking, and the fixed tools and rules marked for the
 * cache (Haiku 5.5 caches from 512 tokens, which they pass). An older model
 * caches only from 4,096 tokens, which they don't reach, so it gets no cache
 * mark and no effort. tool_choice is left on auto: a forced tool is refused
 * with thinking on, and cant_answer gives the model its way out.
 */
export function askPickRequest(model: string, question: string, names: readonly string[]): Record<string, unknown> {
  const messages = [{ role: "user", content: askUserMessage(question, names) }];
  const claude5 = isClaude5(model);
  const system = claude5 ? [{ type: "text", text: ASK_RULES, cache_control: { type: "ephemeral" } }] : ASK_RULES;

  return claude5
    ? { model, max_tokens: 300 + BRAIN_THINKING_ROOM, output_config: { effort: BRAIN_EFFORT }, tools: ASK_TOOLS, system, messages }
    : { model, max_tokens: 300, temperature: 0, tools: ASK_TOOLS, system, messages };
}

/**
 * The picks in a model's answer, each checked: a known lookup, the
 * arguments it takes and no others, and every driver one of the names
 * sent. Anything else - or no pick at all, or cant_answer - is "can't
 * answer". The app never runs a lookup the relay didn't check.
 */
export function readPicks(content: unknown, names: readonly string[]): AskPicked {
  const uses = Array.isArray(content)
    ? content.filter((part): part is { type: string; name: unknown; input: unknown } => part?.type === "tool_use")
    : [];

  if (uses.length === 0 || uses.some((use) => use.name === "cant_answer")) {
    return { kind: "cant-answer" };
  }

  const known = new Map(names.map((n) => [n.trim().toLowerCase(), n.trim()]));
  const picks: AskPick[] = [];

  for (const use of uses.slice(0, ASK_MAX_PICKS)) {
    const tool = ASK_TOOLS.find((t) => t.name === use.name && t.name !== "cant_answer");
    const input = use.input;

    if (tool === undefined || typeof input !== "object" || input === null || Array.isArray(input)) {
      return { kind: "cant-answer" };
    }

    const wanted = Object.keys(tool.input_schema.properties);
    const given = input as Record<string, unknown>;

    if (Object.keys(given).some((k) => !wanted.includes(k)) || wanted.some((k) => !(k in given))) {
      return { kind: "cant-answer" };
    }

    const args: Record<string, string | number> = {};

    for (const key of wanted) {
      const value = given[key];

      if (key === "place") {
        if (typeof value !== "number" || !Number.isInteger(value) || value < 1 || value > 60) {
          return { kind: "cant-answer" };
        }

        args[key] = value;
        continue;
      }

      const name = typeof value === "string" ? known.get(value.trim().toLowerCase()) : undefined;

      if (name === undefined) {
        return { kind: "cant-answer" };
      }

      args[key] = name;
    }

    picks.push({ tool: tool.name as AskToolName, args });
  }

  return { kind: "picks", picks };
}

/** The first leg against Anthropic's API. Errors are BrainUpstreamError, as the writer's are. */
export function anthropicPicker(apiKey: string, model: string, timeoutMs = 8_000): PickFn {
  return async (question, names) => {
    let response: Response;

    try {
      response = await fetch("https://api.anthropic.com/v1/messages", {
        method: "POST",
        headers: { "content-type": "application/json", "x-api-key": apiKey, "anthropic-version": "2023-06-01" },
        body: JSON.stringify(askPickRequest(model, question, names)),
        signal: AbortSignal.timeout(timeoutMs),
      });
    } catch (error) {
      throw new BrainUpstreamError(`the model could not be reached (${String(error)})`, true);
    }

    if (!response.ok) {
      const body = (await response.text().catch(() => "")).slice(0, 300);
      throw new BrainUpstreamError(`the model answered ${response.status}: ${body}`, response.status === 429 || response.status >= 500);
    }

    const payload = (await response.json().catch(() => null)) as
      | {
          content?: unknown;
          stop_reason?: unknown;
          usage?: { input_tokens?: unknown; output_tokens?: unknown; cache_creation_input_tokens?: unknown; cache_read_input_tokens?: unknown };
        }
      | null;

    // A decline is "can't answer", not a failure: the same question would be declined again.
    if (payload?.stop_reason === "refusal") {
      return { kind: "cant-answer" };
    }

    const n = (v: unknown): number => (typeof v === "number" ? v : 0);
    const usage = payload?.usage;
    const tokens =
      typeof usage?.input_tokens === "number" && typeof usage.output_tokens === "number"
        ? {
            inputTokens: usage.input_tokens + n(usage.cache_creation_input_tokens) + n(usage.cache_read_input_tokens),
            outputTokens: usage.output_tokens,
          }
        : {};

    return { ...readPicks(payload?.content, names), ...tokens };
  };
}

/** The question and names from a request body, cleaned, or why they can't be used. */
export function readAskBody(body: Record<string, unknown>): { question: string; names: string[] } | string {
  const question = typeof body["question"] === "string" ? body["question"].trim() : "";
  const raw = Array.isArray(body["names"]) ? body["names"] : [];
  const names = [
    ...new Set(
      raw.filter((n): n is string => typeof n === "string").map((n) => n.trim()).filter((n) => n.length > 0 && n.length <= 60),
    ),
  ];

  if (question.length === 0 || question.length > ASK_MAX_QUESTION) {
    return `A question must be between 1 and ${ASK_MAX_QUESTION} characters.`;
  }

  if (names.length === 0 || names.length > ASK_MAX_NAMES) {
    return `A question must come with between 1 and ${ASK_MAX_NAMES} driver names.`;
  }

  return { question, names };
}
