/**
 * Pure wire-format and matching rules for per-card custom artwork (`card-art-choice`).
 * Kept byte-for-byte compatible with C# `CardArtChoicePolicy` / `CardArtChoiceList`
 * and Rust `customize.rs` (`xingshu/custom_cards/xingshu_card_art.json`).
 */

export const CARD_ART_MODE_FOLLOW = 0 as const;
export const CARD_ART_MODE_VANILLA = 1 as const;
export const CARD_ART_MODE_CUSTOM = 2 as const;

export const CARD_ART_CROP_FOLLOW = 0 as const;
export const CARD_ART_CROP_COVER = 1 as const;
export const CARD_ART_CROP_FIT = 2 as const;

export type CardArtMode = typeof CARD_ART_MODE_FOLLOW | typeof CARD_ART_MODE_VANILLA | typeof CARD_ART_MODE_CUSTOM;
export type CardArtCrop = typeof CARD_ART_CROP_FOLLOW | typeof CARD_ART_CROP_COVER | typeof CARD_ART_CROP_FIT;

export interface CardArtChoiceEntry {
  mode: CardArtMode;
  crop: CardArtCrop;
  file: string;
}

export interface CardArtStoredItem {
  key: string;
  entry: CardArtChoiceEntry;
}

const DEFAULT_ENTRY: CardArtChoiceEntry = Object.freeze({
  mode: CARD_ART_MODE_FOLLOW,
  crop: CARD_ART_CROP_FOLLOW,
  file: '',
});

const textEncoder = new TextEncoder();
const textDecoder = new TextDecoder('utf-8', { fatal: false });

export function isKnownCrop(crop: number): crop is CardArtCrop {
  return crop === CARD_ART_CROP_FOLLOW || crop === CARD_ART_CROP_COVER || crop === CARD_ART_CROP_FIT;
}

export function effectiveCardCrop(cardCrop: CardArtCrop, globalCrop: number): 1 | 2 {
  if (cardCrop === CARD_ART_CROP_COVER || cardCrop === CARD_ART_CROP_FIT) return cardCrop;
  return globalCrop === 1 ? CARD_ART_CROP_FIT : CARD_ART_CROP_COVER;
}

/** Normalizes a card image key/URL (e.g. `UT_HandCard_10001_sfw.png` -> `UT_HandCard_10001`). */
export function canonicalCardKey(url: string): string {
  if (!url) return '';
  let clean = url.replace(/\\/g, '/').trim();
  const qIdx = clean.search(/[?#]/);
  if (qIdx >= 0) clean = clean.slice(0, qIdx);
  const slash = clean.lastIndexOf('/');
  if (slash >= 0) clean = clean.slice(slash + 1);
  const dot = clean.lastIndexOf('.');
  if (dot > 0) clean = clean.slice(0, dot);
  if (clean.length > 4 && clean.toLowerCase().endsWith('_sfw')) {
    clean = clean.slice(0, -4);
  }
  return clean.trim();
}

/** Validates a relative file path inside `xingshu/custom_cards/` (max 3 segments, no traversal). */
export function sanitizeRelativeCardFile(input: string): string {
  if (!input) return '';
  let clean = input.replace(/\\/g, '/').trim();
  while (clean.startsWith('/')) clean = clean.slice(1);
  if (!clean || clean.length > 260 || clean.includes(':')) return '';
  const rawParts = clean.split('/').filter((s) => s.length > 0);
  if (rawParts.length === 0 || rawParts.length > 3) return '';
  const parts: string[] = [];
  for (const raw of rawParts) {
    const seg = raw.trim();
    if (!seg || seg === '.' || seg === '..' || seg.startsWith('.') || seg.startsWith('~')) return '';
    if (/[<>:"/\\|?*\0]/.test(seg)) return '';
    parts.push(seg);
  }
  return parts.join('/');
}

/** Percent-encodes UTF-8 bytes matching `CardArtChoicePolicy.EncodeToken` (keeps `A-Za-z0-9-_./`). */
export function encodeCardToken(raw: string): string {
  if (!raw) return '';
  const bytes = textEncoder.encode(raw);
  let out = '';
  for (let i = 0; i < bytes.length; i++) {
    const b = bytes[i];
    const safe =
      (b >= 0x61 && b <= 0x7a) ||
      (b >= 0x41 && b <= 0x5a) ||
      (b >= 0x30 && b <= 0x39) ||
      b === 0x2d ||
      b === 0x5f ||
      b === 0x2e ||
      b === 0x2f;
    if (safe) out += String.fromCharCode(b);
    else out += `%${b.toString(16).toUpperCase().padStart(2, '0')}`;
  }
  return out;
}

function hexVal(ch: number): number {
  if (ch >= 0x30 && ch <= 0x39) return ch - 0x30;
  if (ch >= 0x61 && ch <= 0x66) return 10 + (ch - 0x61);
  if (ch >= 0x41 && ch <= 0x46) return 10 + (ch - 0x41);
  return -1;
}

/** Decodes percent-encoded UTF-8 tokens matching `CardArtChoicePolicy.DecodeToken`. */
export function decodeCardToken(encoded: string): string {
  if (!encoded) return '';
  const bytes: number[] = [];
  for (let i = 0; i < encoded.length; i++) {
    const code = encoded.charCodeAt(i);
    if (code === 0x25 && i + 2 < encoded.length) {
      const hi = hexVal(encoded.charCodeAt(i + 1));
      const lo = hexVal(encoded.charCodeAt(i + 2));
      if (hi >= 0 && lo >= 0) {
        bytes.push((hi << 4) | lo);
        i += 2;
        continue;
      }
    }
    if (code < 0x80) {
      bytes.push(code);
    } else {
      const utf = textEncoder.encode(encoded[i]);
      for (let j = 0; j < utf.length; j++) bytes.push(utf[j]);
    }
  }
  return textDecoder.decode(new Uint8Array(bytes));
}

export function parseCardArtChoices(saved: string): Map<string, CardArtStoredItem> {
  const map = new Map<string, CardArtStoredItem>();
  if (!saved) return map;
  for (const piece of saved.split(/[;\r\n]+/)) {
    const raw = piece.trim();
    if (!raw) continue;
    const eq = raw.indexOf('=');
    if (eq <= 0 || eq >= raw.length - 1) continue;
    const key = canonicalCardKey(decodeCardToken(raw.slice(0, eq)));
    if (!key) continue;
    const val = raw.slice(eq + 1).trim();
    if (val === 'V') {
      map.set(key.toLowerCase(), {
        key,
        entry: { mode: CARD_ART_MODE_VANILLA, crop: CARD_ART_CROP_FOLLOW, file: '' },
      });
    } else if (val.startsWith('C:')) {
      const rest = val.slice(2);
      const colon = rest.indexOf(':');
      if (colon <= 0 || colon >= rest.length - 1) continue;
      const parsedCrop = Number.parseInt(rest.slice(0, colon), 10);
      const crop: CardArtCrop = isKnownCrop(parsedCrop) ? parsedCrop : CARD_ART_CROP_FOLLOW;
      const file = sanitizeRelativeCardFile(decodeCardToken(rest.slice(colon + 1)));
      if (!file) continue;
      map.set(key.toLowerCase(), {
        key,
        entry: { mode: CARD_ART_MODE_CUSTOM, crop, file },
      });
    }
  }
  return map;
}

export function serializeCardArtChoices(map: Map<string, CardArtStoredItem>): string {
  if (map.size === 0) return '';
  const items = [...map.values()].sort((a, b) => {
    const al = a.key.toLowerCase();
    const bl = b.key.toLowerCase();
    return al < bl ? -1 : al > bl ? 1 : 0;
  });
  const parts: string[] = [];
  for (const { key, entry } of items) {
    if (entry.mode === CARD_ART_MODE_VANILLA) {
      parts.push(`${encodeCardToken(key)}=V`);
    } else if (entry.mode === CARD_ART_MODE_CUSTOM && entry.file) {
      parts.push(`${encodeCardToken(key)}=C:${entry.crop}:${encodeCardToken(entry.file)}`);
    }
  }
  return parts.join(';');
}

export function getCardArtEntry(choices: string, imageKey: string): CardArtChoiceEntry {
  const key = canonicalCardKey(imageKey);
  if (!key) return DEFAULT_ENTRY;
  return parseCardArtChoices(choices).get(key.toLowerCase())?.entry ?? DEFAULT_ENTRY;
}

export function setCardArtFollow(choices: string, imageKey: string): string {
  const key = canonicalCardKey(imageKey);
  if (!key) return choices;
  const map = parseCardArtChoices(choices);
  map.delete(key.toLowerCase());
  return serializeCardArtChoices(map);
}

export function setCardArtVanilla(choices: string, imageKey: string): string {
  const key = canonicalCardKey(imageKey);
  if (!key) return choices;
  const map = parseCardArtChoices(choices);
  map.set(key.toLowerCase(), {
    key,
    entry: { mode: CARD_ART_MODE_VANILLA, crop: CARD_ART_CROP_FOLLOW, file: '' },
  });
  return serializeCardArtChoices(map);
}

export function setCardArtCustom(
  choices: string,
  imageKey: string,
  relativeFile: string,
  crop: CardArtCrop = CARD_ART_CROP_FOLLOW,
): string {
  const key = canonicalCardKey(imageKey);
  const file = sanitizeRelativeCardFile(relativeFile);
  if (!key || !file) return choices;
  const map = parseCardArtChoices(choices);
  const prev = map.get(key.toLowerCase())?.entry;
  const finalCrop: CardArtCrop = crop !== CARD_ART_CROP_FOLLOW ? crop : prev?.mode === CARD_ART_MODE_CUSTOM ? prev.crop : CARD_ART_CROP_FOLLOW;
  map.set(key.toLowerCase(), {
    key,
    entry: { mode: CARD_ART_MODE_CUSTOM, crop: finalCrop, file },
  });
  return serializeCardArtChoices(map);
}

export function setCardArtCrop(choices: string, imageKey: string, crop: CardArtCrop): string {
  const key = canonicalCardKey(imageKey);
  if (!key || !isKnownCrop(crop)) return choices;
  const map = parseCardArtChoices(choices);
  const existing = map.get(key.toLowerCase());
  if (!existing || existing.entry.mode !== CARD_ART_MODE_CUSTOM) return choices;
  map.set(key.toLowerCase(), {
    key: existing.key,
    entry: { ...existing.entry, crop },
  });
  return serializeCardArtChoices(map);
}

export function countCardArtChoices(choices: string): number {
  return parseCardArtChoices(choices).size;
}

export function normalizeCardTitle(text: string): string {
  if (!text) return '';
  return text.replace(/\s+/g, '').replace(/（/g, '(').replace(/）/g, ')');
}

export function matchesCardAutoBind(relativeFile: string, imageKey: string, cardId: number, cardName: string): boolean {
  const clean = sanitizeRelativeCardFile(relativeFile);
  if (!clean || !imageKey) return false;
  const slash = clean.lastIndexOf('/');
  const name = slash >= 0 ? clean.slice(slash + 1) : clean;
  const dot = name.lastIndexOf('.');
  const stem = (dot > 0 ? name.slice(0, dot) : name).trim();
  if (!stem) return false;
  if (canonicalCardKey(stem).toLowerCase() === canonicalCardKey(imageKey).toLowerCase()) return true;
  if (cardId > 0 && stem === String(cardId)) return true;
  const bareName = normalizeCardTitle(cardName);
  if (bareName && normalizeCardTitle(stem).toLowerCase() === bareName.toLowerCase()) return true;
  return false;
}

export function autoBindCardArtChoices(
  choices: string,
  files: string[],
  cards: ReadonlyArray<{ imageKey: string; id: number; name: string }>,
): { choices: string; matched: number } {
  const map = parseCardArtChoices(choices);
  let matched = 0;
  for (const card of cards) {
    const key = canonicalCardKey(card.imageKey);
    if (!key) continue;
    for (const file of files) {
      if (matchesCardAutoBind(file, key, card.id, card.name)) {
        const cleanFile = sanitizeRelativeCardFile(file);
        if (!cleanFile) continue;
        const prev = map.get(key.toLowerCase())?.entry;
        const crop = prev?.mode === CARD_ART_MODE_CUSTOM ? prev.crop : CARD_ART_CROP_FOLLOW;
        map.set(key.toLowerCase(), {
          key,
          entry: { mode: CARD_ART_MODE_CUSTOM, crop, file: cleanFile },
        });
        matched++;
        break;
      }
    }
  }
  return { choices: serializeCardArtChoices(map), matched };
}
