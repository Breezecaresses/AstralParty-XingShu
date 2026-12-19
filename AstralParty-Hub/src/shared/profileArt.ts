import { characterStaticEmoteAssets, gameCatalog, isPreviewCharacter } from './gameLibrary.ts';
import { assetUrl, installedArtworkUrl } from './runtime.ts';

// Vite lists the optional web originals at startup. A source-only checkout
// goes straight to the catalog instead of issuing a failed request per icon.
declare const __PROFILE_PNGS__: string[];
const availablePngs = new Set(typeof __PROFILE_PNGS__ === 'undefined' ? [] : __PROFILE_PNGS__);

const heroes = new Map(gameCatalog.characters.filter(c => !isPreviewCharacter(c)).map(c => [
  c.id, {
    portrait: 'UT_Hero_ProfilePhoto_' + c.id,
    fallback: c.image,
    emotes: characterStaticEmoteAssets(c.id),
  },
]));

// Count appearances per hero, newest first. The card and profile reproduce the
// same sequence without putting timestamps, replay IDs or asset names in links.
export function profileEmotes(ids: readonly (number | null)[]): string[] {
  const seen = new Map<number, number>();
  return ids.map(id => {
    if (id == null) return '';
    const pool = heroes.get(id)?.emotes;
    if (!pool?.length) return '';
    const index = seen.get(id) ?? 0;
    seen.set(id, index + 1);
    return pool[(id + index) % pool.length];
  });
}

export function profileIcon(id: number, emote?: string, pngs: ReadonlySet<string> = availablePngs) {
  const hero = heroes.get(id);
  if (!hero) return null;
  const asset = emote && hero.emotes.includes(emote) ? emote : hero.portrait;
  const fallback = gameCatalog.assets[asset] ? asset : hero.fallback;
  const file = asset + '.png';
  const src = installedArtworkUrl(asset) || assetUrl(pngs.has(file)
    ? 'profile-art/' + file : gameCatalog.assets[fallback]);
  return { src, fallback };
}
