import type { PlatformGameBinding } from './platformAccountClient.ts';
import type { MatchFilters } from './playerProfile.ts';
import type { ShareFields } from './profileCard.ts';
import { profileRequests } from './profileRequests.ts';

export type ShareRange = 'career' | 'all' | 'filtered';
export type ProfileSection = 'list' | 'trend' | 'card';
export interface ProfileView {
  year: number | null;
  selected?: number;
  expanded: boolean;
  filters: MatchFilters;
  page: number;
  section: ProfileSection;
  range?: ShareRange;
  fields: ShareFields;
  preview?: { start: number; end: number };
}

// Keep only navigation choices, never results, tokens or a public URL parameter.
// React Router's entry key distinguishes Back from a new visit to the same URL.
type Binding = Pick<PlatformGameBinding, 'id' | 'platform' | 'gameUid' | 'verified'>;
type ReturnPoint = { owner: string; binding: Binding; view: ProfileView };
const returns = new Map<string, ReturnPoint>();
profileRequests.subscribePrivate(change => { if (change === 'session') returns.clear(); });

export function rememberProfileView(entry: string, owner: string, binding: Binding, view: ProfileView) {
  const { id, platform, gameUid, verified } = binding;
  returns.delete(entry);
  if (returns.size >= 6) returns.delete(returns.keys().next().value!);
  returns.set(entry, { owner, binding: { id, platform, gameUid, verified }, view });
}

export function profileReturn(entry: string, owner: string, bindings: Binding[]) {
  const saved = returns.get(entry);
  if (!saved || owner !== saved.owner) return;
  const { id, platform, gameUid, verified } = saved.binding;
  if (bindings.some(b => b.id === id && b.platform === platform && b.gameUid === gameUid && b.verified === verified)) {
    return { id, view: saved.view };
  }
}

// Never silently broaden a filtered card when the last predicate disappears.
// The preview will require an explicit choice when 'filtered' is unavailable.
export function openingRange(previous: ShareRange | undefined, filtered: boolean, hasCareer: boolean): ShareRange {
  if (filtered) return 'filtered';
  return previous ?? (hasCareer ? 'career' : 'all');
}
