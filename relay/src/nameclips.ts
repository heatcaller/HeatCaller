import { mkdir, readdir, readFile, rm, unlink } from "node:fs/promises";
import { join } from "node:path";
import { writeFileAtomically } from "./voice.js";

/**
 * A DRIVER'S NAME, AS HEATCALLER SAYS IT (3 Dec 2026, co-announcer plan
 * phase 3c: families confirm names).
 *
 * WHY (3 Dec 2026, Asher: "Start the next phase and move from phase to
 * phase without seeking approval"; co-announcer plan phase 3c): the room
 * hears a child's name said wrong and nobody at the desk can tell, because
 * the desk doesn't know how the family says it. So the club's PC renders
 * the words the room hears for one driver, in the room's own voice, and
 * leaves the clip here; the driver's own night page plays it, and the
 * family taps "That's right" or "Not quite".
 *
 * MODELLED ON TWO STORES THAT ALREADY WORK. The laptop lists what is here
 * and sends only what is missing or changed, as crew samples do (keyed by
 * badge, with the laptop's 12-hex key saying which words and voice the clip
 * holds). Everything else is copied from the drivers' race clips
 * (clips.ts): a folder outside the club's published tree, atomic writes,
 * the mp3 before its meta, an address of 128 random bits that is itself
 * the credential, nothing that lists them publicly, and deletion when
 * nights close or the club deletes everything.
 *
 * ONE PER BADGE. A new clip for a badge replaces the old one, file and all.
 *
 * KEPT FOR A WEEK at most: a clip is somebody's name in a voice, and the
 * family only needs it on the night. The hourly sweep deletes older ones,
 * and anything older is already hidden from the night answer and the
 * served address, swept or not (see nameClipStale).
 */

/** A clip's own name: 32 hex characters, 128 random bits the relay makes. */
export const NAME_CLIP_ID = /^[0-9a-f]{32}$/;

/** The laptop's key for the words and voice (NameClips.Key): 12 lowercase hex. */
export const NAME_CLIP_KEY = /^[0-9a-f]{12}$/;

/** A driver's badge id (RelayCheckIn.IdFor), as clips.ts and server.ts have it. */
export const NAME_CLIP_BADGE = /^[0-9a-f]{20}$/;

/** The biggest clip taken. A name said once is a few seconds: well under 100 KB. */
export const NAME_CLIP_MAX_BYTES = 256 * 1024;

/** The most clips one club keeps at once - more drivers than any club night checks in. */
export const NAME_CLIP_MAX_PER_CLUB = 500;

/** How long a clip is kept. */
export const NAME_CLIP_KEEP_MS = 7 * 24 * 60 * 60 * 1000;

/** The folder under dataDir, with a dot so no club id can name it. */
export const NAME_CLIP_DIR = ".nameclips";

/** What is known about one clip - everything but the bytes. */
export interface NameClipMeta {
  readonly id: string;
  readonly badge: string;
  readonly key: string;
  /** When it arrived, ISO 8601. */
  readonly at: string;
}

/** Where name clips are kept. Disk in a running relay, memory in the tests. */
export interface NameClipVault {
  put(club: string, meta: NameClipMeta, bytes: Buffer): Promise<void>;
  list(club: string): Promise<NameClipMeta[]>;
  meta(club: string, id: string): Promise<NameClipMeta | undefined>;
  /** The whole clip, or undefined when it is gone. */
  read(club: string, id: string): Promise<Buffer | undefined>;
  remove(club: string, id: string): Promise<void>;
  /** Every one of a club's clips - when nights close, the club is deleted, or the laptop asks. */
  removeClub(club: string): Promise<void>;
  /** The clubs holding clips, for the hourly sweep. */
  listClubs(): Promise<string[]>;
}

/** Whether a parsed document is a clip's meta, field by field - a hand-edited file must not be trusted. */
export function asNameClipMeta(value: unknown): NameClipMeta | undefined {
  if (typeof value !== "object" || value === null || Array.isArray(value)) {
    return undefined;
  }

  const v = value as Record<string, unknown>;
  const { id, badge, key, at } = v;

  if (
    typeof id !== "string" || !NAME_CLIP_ID.test(id)
    || typeof badge !== "string" || !NAME_CLIP_BADGE.test(badge)
    || typeof key !== "string" || !NAME_CLIP_KEY.test(key)
    || typeof at !== "string" || Number.isNaN(Date.parse(at))
  ) {
    return undefined;
  }

  return { id, badge, key, at };
}

/** Whether a clip is past its week, and so hidden and swept. */
export function nameClipStale(meta: NameClipMeta, now: number): boolean {
  return now - Date.parse(meta.at) > NAME_CLIP_KEEP_MS;
}

/**
 * Each badge's one clip, newest kept if a crash ever left two, and none
 * past its week - what the laptop's listing and the night answer read.
 */
export function nameClipsHeld(held: readonly NameClipMeta[], now: number): Map<string, NameClipMeta> {
  const byBadge = new Map<string, NameClipMeta>();

  for (const clip of held) {
    if (nameClipStale(clip, now)) {
      continue;
    }

    const kept = byBadge.get(clip.badge);

    if (kept === undefined || Date.parse(clip.at) > Date.parse(kept.at)) {
      byBadge.set(clip.badge, clip);
    }
  }

  return byBadge;
}

/** The clips in memory - for the tests, and nothing else. */
export class MemoryNameClipVault implements NameClipVault {
  private readonly clubs = new Map<string, Map<string, { meta: NameClipMeta; bytes: Buffer }>>();

  private of(club: string): Map<string, { meta: NameClipMeta; bytes: Buffer }> {
    let held = this.clubs.get(club);

    if (held === undefined) {
      held = new Map();
      this.clubs.set(club, held);
    }

    return held;
  }

  async put(club: string, meta: NameClipMeta, bytes: Buffer): Promise<void> {
    this.of(club).set(meta.id, { meta, bytes: Buffer.from(bytes) });
  }

  async list(club: string): Promise<NameClipMeta[]> {
    return [...this.of(club).values()].map((v) => v.meta);
  }

  async meta(club: string, id: string): Promise<NameClipMeta | undefined> {
    return this.of(club).get(id)?.meta;
  }

  async read(club: string, id: string): Promise<Buffer | undefined> {
    return this.of(club).get(id)?.bytes;
  }

  async remove(club: string, id: string): Promise<void> {
    this.of(club).delete(id);
  }

  async removeClub(club: string): Promise<void> {
    this.clubs.delete(club);
  }

  async listClubs(): Promise<string[]> {
    return [...this.clubs.entries()].filter(([, held]) => held.size > 0).map(([club]) => club);
  }
}

/** The clips on disk: dataDir/.nameclips/<club>/<id>.mp3 beside <id>.json, written atomically. */
export class DiskNameClipVault implements NameClipVault {
  private readonly root: string;

  // WHY (3 Dec 2026, review of phase 3c): every night answer looked up its
  // badge's clip by reading every clip's meta in the club's folder - up to
  // 500 files for each phone poll on a busy night. Only this relay writes
  // the folder, so the list is kept per club and dropped on every put,
  // remove and wipe.
  private readonly listed = new Map<string, NameClipMeta[]>();
  private changes = 0;

  private forget(club: string): void {
    this.changes++;
    this.listed.delete(club);
  }

  constructor(dataDir: string) {
    this.root = join(dataDir, NAME_CLIP_DIR);
  }

  private folder(club: string): string {
    return join(this.root, club);
  }

  private file(club: string, id: string, ext: "mp3" | "json"): string {
    if (!NAME_CLIP_ID.test(id)) {
      throw new Error("Not a name clip id.");
    }

    return join(this.folder(club), `${id}.${ext}`);
  }

  async listClubs(): Promise<string[]> {
    try {
      return (await readdir(this.root, { withFileTypes: true })).filter((d) => d.isDirectory()).map((d) => d.name);
    } catch {
      return [];
    }
  }

  async put(club: string, meta: NameClipMeta, bytes: Buffer): Promise<void> {
    this.forget(club);
    await mkdir(this.folder(club), { recursive: true, mode: 0o700 });

    // The audio before its meta, as clips.ts does: a meta with nothing
    // behind it would be offered and fail to play; audio with no meta is
    // never offered and never served.
    await writeFileAtomically(this.file(club, meta.id, "mp3"), bytes);
    await writeFileAtomically(this.file(club, meta.id, "json"), Buffer.from(JSON.stringify(meta), "utf8"));
    this.forget(club);
  }

  async list(club: string): Promise<NameClipMeta[]> {
    const cached = this.listed.get(club);

    if (cached !== undefined) {
      return [...cached];
    }

    const changesAtStart = this.changes;
    let names: string[];

    try {
      names = await readdir(this.folder(club));
    } catch {
      return [];
    }

    const found: NameClipMeta[] = [];

    for (const name of names) {
      const id = name.endsWith(".json") ? name.slice(0, -5) : "";

      if (!NAME_CLIP_ID.test(id)) {
        continue;
      }

      const meta = await this.meta(club, id);

      if (meta !== undefined) {
        found.push(meta);
      }
    }

    if (this.changes === changesAtStart) {
      this.listed.set(club, found);
    }

    return [...found];
  }

  async meta(club: string, id: string): Promise<NameClipMeta | undefined> {
    if (!NAME_CLIP_ID.test(id)) {
      return undefined;
    }

    try {
      const parsed = asNameClipMeta(JSON.parse(await readFile(this.file(club, id, "json"), "utf8")) as unknown);
      return parsed !== undefined && parsed.id === id ? parsed : undefined;
    } catch {
      return undefined;
    }
  }

  async read(club: string, id: string): Promise<Buffer | undefined> {
    if (!NAME_CLIP_ID.test(id)) {
      return undefined;
    }

    try {
      return await readFile(this.file(club, id, "mp3"));
    } catch {
      return undefined;
    }
  }

  async remove(club: string, id: string): Promise<void> {
    if (!NAME_CLIP_ID.test(id)) {
      return;
    }

    // The meta first, so a clip half removed is never offered.
    this.forget(club);
    await unlink(this.file(club, id, "json")).catch(() => {});
    await unlink(this.file(club, id, "mp3")).catch(() => {});
    this.forget(club);
  }

  async removeClub(club: string): Promise<void> {
    this.forget(club);
    await rm(this.folder(club), { recursive: true, force: true });
    this.forget(club);
  }
}
