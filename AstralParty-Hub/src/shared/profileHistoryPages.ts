import { sameProfileChannel, type ProfileAccount, type ProfileBinding, type ProfileMatch } from './playerProfile.ts';
import { checkMatchList } from './profileRequests.ts';

interface Cursor { playedAt: number; recordKey: string; channel?: string }
function earlier(next: Cursor, before: Cursor) {
  if (next.playedAt !== before.playedAt) return next.playedAt < before.playedAt;
  if (next.recordKey !== before.recordKey) return next.recordKey < before.recordKey;
  return (next.channel ?? '') < (before.channel ?? '');
}

export interface HistoryPage {
  platform: string;
  playerId: string;
  name: string;
  level: number;
  observedAt: string;
  revision?: number;
  heroes?: ProfileAccount['snapshot']['heroes'];
  matches: ProfileMatch[];
  next: Cursor | null;
}

type PageReader = (params: { platform: string; playerId: string; before: Cursor | null }) => Promise<HistoryPage | null>;

// Keep completed pages when a later IPC call times out. A change in the
// account or server, on the other hand, invalidates the entire local result.
export async function readProfilePages(binding: ProfileBinding, read: PageReader, signal: AbortSignal) {
  if (binding.verified !== true) return { account: null, partial: false };
  const { platform, gameUid } = binding;
  let before: Cursor | null = null;
  let account: ProfileAccount | null = null;
  let revision: string | number | undefined;
  let restarted = false;
  let incomplete = false;
  const matches: ProfileMatch[] = [];
  let stop!: () => void;
  const cancelled = new Promise<null>(resolve => { stop = () => resolve(null); });
  signal.addEventListener('abort', stop, { once: true });
  try {
    while (!signal.aborted) {
      let page: HistoryPage | null;
      try {
        page = await Promise.race([read({ platform, playerId: gameUid, before }), cancelled]);
      } catch {
        return { account, partial: true };
      }
      if (!page) return { account, partial: !!before || signal.aborted };
      if (page.playerId !== gameUid || !sameProfileChannel(platform, page.platform)
          || (account && page.platform !== account.platform)) {
        throw new Error('PROFILE_ID_MISMATCH');
      }
      const current = page.revision ?? page.observedAt;
      if (account && current !== revision) {
        // A save between IPC calls can change both sides of the cursor.
        // Retry locally once, then let the caller use a prior consistent view.
        if (restarted) return { account: null, partial: true };
        restarted = true;
        incomplete = false;
        matches.length = 0;
        before = null;
        account = null;
        continue;
      }
      if (!account) {
        revision = current;
        account = {
          platform: page.platform, observedAt: page.observedAt,
          snapshot: { playerId: gameUid, name: page.name, level: page.level, matches, heroes: page.heroes },
        };
      }
      if (!Array.isArray(page.matches) || page.matches.length > 500) return { account, partial: true };
      try {
        const valid = checkMatchList(page.matches);
        if (valid) incomplete = true;
        matches.push(...(valid ?? page.matches));
      } catch {
        // A corrupt page need not discard good rows on either side of it.
        incomplete = true;
      }
      const next: Cursor | null = page.next;
      if (!next) return { account, partial: incomplete };
      if (!page.matches.length || !Number.isSafeInteger(next.playedAt) || !next.recordKey ||
          (next.channel && !sameProfileChannel(platform, next.channel)) ||
          (before && !earlier(next, before))) {
        return { account, partial: true };
      }
      before = next;
    }
    return { account, partial: true };
  } finally {
    signal.removeEventListener('abort', stop);
  }
}
