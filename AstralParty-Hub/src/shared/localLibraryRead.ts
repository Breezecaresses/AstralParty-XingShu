import type { LibraryAccount } from './gameLibrary.ts';

type Version = { profile: string; history: string; order?: string };
type Entry = { key: string; version: Version; account?: LibraryAccount; detailFlags?: string };
type Query = { view: 'library'; inventory: boolean; known: Record<string, Version>; detailFlags?: true };
type Response = LibraryAccount[] | { entries: Entry[] };

// Inventory pages still need the same account, role and ownership metadata.
// Avoid sorting and deduplicating the cloud history, without changing its shared copy.
export function inventorySnapshot(account: LibraryAccount): LibraryAccount {
  if (!account.snapshot.matches?.length) return account;
  return { ...account, snapshot: { ...account.snapshot, matches: null } };
}

/**
 * One reader per mounted view. Only local account data is reused; cloud
 * identity, permissions and actual cloud records stay with the caller.
 */
export function localLibraryReader(inventory: boolean, read: (query: Query) => Promise<Response>) {
  let latest = 0;
  let cache = new Map<string, { version: Version; account: LibraryAccount }>();
  let accounts: LibraryAccount[] | undefined;

  return async () => {
    const mine = ++latest;
    const before = cache;
    const known = Object.fromEntries(Array.from(before, ([key, item]) => [key, item.version]));
    const result = await read({ view: 'library', inventory, known, ...(!inventory && { detailFlags: true as const }) });
    // A previous host may ignore query and reply with the complete list.
    if (Array.isArray(result)) {
      const rows = inventory ? result.map(inventorySnapshot) : result;
      if (mine === latest) {
        cache = new Map();
        accounts = rows;
      }
      return rows;
    }

    const next = new Map<string, { version: Version; account: LibraryAccount }>();
    // Drop only the invalid token so the next refresh requests this account in full.
    // An obsolete reply must never discard a newer snapshot.
    function invalidate(key: string) {
      if (mine !== latest || !before.has(key)) return;
      cache = new Map(before);
      cache.delete(key);
    }
    const rows = result.entries.map(({ key, version, account, detailFlags }) => {
      const prior = before.get(key);
      if (detailFlags !== undefined) {
        const saved = prior?.account.snapshot.matches;
        if (inventory || !prior || !version.order || prior.version.order !== version.order ||
            (!account && prior.version.profile !== version.profile) ||
            typeof detailFlags !== 'string' || detailFlags.length !== (saved?.length ?? 0) || /[^01]/.test(detailFlags)) {
          invalidate(key);
          throw new Error('Invalid local match flags');
        }
        const base = account ?? prior.account;
        let changed: typeof saved;
        for (let i = 0; saved && i < saved.length; i++) {
          const available = detailFlags[i] === '1';
          if (Boolean(saved[i].detailAvailable) === available) continue;
          changed ??= saved.slice();
          changed[i] = { ...saved[i], detailAvailable: available };
        }
        const matches = changed ?? (saved?.length ? saved : base.snapshot.matches);
        account = matches === base.snapshot.matches ? base : { ...base, snapshot: { ...base.snapshot, matches } };
        next.set(key, { version, account });
        return account;
      }
      if (!account) {
        if (!prior || prior.version.profile !== version.profile || prior.version.history !== version.history) {
          invalidate(key);
          throw new Error('Missing local account snapshot');
        }
        next.set(key, prior);
        return prior.account;
      }
      // A loadout change need not resend a thousand matches. An empty list
      // after the first sync must still replace an earlier "not read" null.
      const matches = prior?.account.snapshot.matches;
      if (!inventory && matches?.length && prior?.version.history === version.history) {
        account = { ...account, snapshot: { ...account.snapshot, matches } };
      }
      next.set(key, { version, account });
      return account;
    });
    if (mine !== latest) return rows;
    cache = next;
    const previous = accounts;
    if (previous && previous.length === rows.length && rows.every((row, i) => row === previous[i])) {
      return previous;
    }
    accounts = rows;
    return rows;
  };
}
