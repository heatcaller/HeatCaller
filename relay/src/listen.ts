// Talkback's ears (co-announcer plan, phase 3 step 4).
//
// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
// without seeking approval"): while the announcer holds talkback, the laptop
// streams the question straight to ElevenLabs' realtime speech to text. The
// key is HeatCaller's and never leaves the relay, so the relay mints a
// single-use token for each press instead: it opens one session, expires in
// 15 minutes if unused, and the session it opens closes itself after
// LISTEN_MAX_SECONDS, so a stuck pedal can't run up a bill. Nothing heard
// passes through the relay.

import { BrainUpstreamError } from "./brain.js";

/** Mints one single-use realtime speech-to-text token. Separated so the tests run without a key. */
export type ListenTokenFn = () => Promise<string>;

/** The longest one talkback session may stay open. A question is a sentence. */
export const LISTEN_MAX_SECONDS = 30;

/** The realtime model the app should ask for. */
export const LISTEN_MODEL = "scribe_v2_realtime";

/** The ElevenLabs request for a token: the URL, with the session's own time limit on it. */
export function listenTokenUrl(base = "https://api.elevenlabs.io"): string {
  return `${base}/v1/single-use-token/realtime_scribe?max_session_duration_seconds=${LISTEN_MAX_SECONDS}`;
}

/** Reads the token out of ElevenLabs' answer, or undefined when it isn't one. */
export function readListenToken(payload: unknown): string | undefined {
  const token = (payload as { token?: unknown } | null)?.token;
  return typeof token === "string" && /^[A-Za-z0-9_\-.]{8,512}$/.test(token) ? token : undefined;
}

/** Mints against ElevenLabs. Errors are BrainUpstreamError, as the brain's are. */
export function elevenLabsListenToken(apiKey: string, timeoutMs = 5_000): ListenTokenFn {
  return async () => {
    let response: Response;

    try {
      response = await fetch(listenTokenUrl(), {
        method: "POST",
        headers: { "xi-api-key": apiKey },
        signal: AbortSignal.timeout(timeoutMs),
      });
    } catch (error) {
      throw new BrainUpstreamError(`speech to text could not be reached (${String(error)})`, true);
    }

    if (!response.ok) {
      const body = (await response.text().catch(() => "")).slice(0, 300);
      throw new BrainUpstreamError(`speech to text answered ${response.status}: ${body}`, response.status === 429 || response.status >= 500);
    }

    const token = readListenToken(await response.json().catch(() => null));

    if (token === undefined) {
      throw new BrainUpstreamError("speech to text sent no token", false);
    }

    return token;
  };
}
