import { rankCareerHeroes, type CareerHero } from './heroUsage.ts';
import type { ProfilePeriod } from './playerProfile.ts';
import { careerTotals, type CareerSummary, type CareerTotals, type Outcome } from './personalStats.ts';

export interface ShareFields {
  name: boolean;
  gameNick?: boolean;
  gameUid?: boolean;
  results: boolean;
  heroes: boolean;
  calendar: boolean;
}

// This is the entire public payload. Do not spread an account, binding, match
// or raw stats object here. A recipient can read every byte of the fragment.
export interface ProfileCard {
  start: number;
  end: number;
  filtered?: true;
  name?: string;
  game?: { nick?: string; uid?: string };
  // Lifetime figures are independent of the dates, trend and daily counts below.
  career?: CareerTotals;
  // Older cards may have only the calendar or neither source for active days.
  results?: { total: number; wins: number; decided: number; best: number; form: Outcome[];
    formHeroIds?: (number | null)[]; active?: number };
  // Recorded-only and older cards contain just IDs. Never promote those
  // rankings to career data when reading a previously shared link.
  heroes?: number[];
  careerHeroes?: CareerHero[];
  days?: number[];
}

function cardName(value: string) {
  // Truncation can turn an interior space into trailing whitespace. Keep the
  // normalized value stable when the recipient validates it a second time.
  return Array.from(value.replace(/[\u0000-\u001f\u007f\u202a-\u202e\u2066-\u2069]/g, '').trim()).slice(0, 32).join('').trimEnd();
}

const count = (n: unknown): n is number => typeof n === 'number' && Number.isInteger(n) && n >= 0 && n <= 1_000_000;
const validHero = (id: unknown): id is number => count(id) && id > 0;
export const validCardUid = (uid: unknown): uid is string => typeof uid === 'string' && /^\d{1,18}$/.test(uid) && /[1-9]/.test(uid);

// Only these two explicitly selected values may leave the game binding.
function sharedGame(fields: ShareFields, game: ProfileCard['game']) {
  const nick = fields.gameNick && game?.nick && cardName(game.nick);
  const uid = fields.gameUid && validCardUid(game?.uid) && game.uid;
  if (!nick && !uid) return;
  return { ...(nick && { nick }), ...(uid && { uid }) };
}

export function createCard(
  period: ProfilePeriod, displayName: string, fields: ShareFields, filtered = false, career?: CareerSummary,
  careerHeroes?: readonly CareerHero[], game?: ProfileCard['game'],
): ProfileCard {
  const { start, end, stats } = period;
  const card: ProfileCard = { start, end };
  if (filtered) card.filtered = true;
  const name = fields.name && cardName(displayName);
  if (name) card.name = name;
  const identity = sharedGame(fields, game);
  if (identity) card.game = identity;
  if (fields.results) {
    const lifetime = !filtered && careerTotals(career);
    if (lifetime) card.career = lifetime;
    if (stats.total) card.results = {
      total: stats.total, wins: stats.wins, decided: stats.decided,
      best: stats.longestWinStreak, form: stats.recentForm, active: period.active,
    };
    // Keep per-match heroes with the form. The separate ranking remains optional.
    if (card.results && stats.recentHeroIds.some(id => id != null)) {
      card.results.formHeroIds = stats.recentHeroIds.slice();
    }
  }
  if (fields.heroes) {
    const lifetime = !filtered && rankCareerHeroes(careerHeroes);
    // Sharing just the portraits and counts must not also disclose wins.
    if (lifetime) card.careerHeroes = fields.results ? lifetime
      : lifetime.map(({ id, fightCount }) => ({ id, fightCount }));
    else {
      const heroes = period.heroes.filter(hero => validHero(hero.id)).slice(0, 5);
      if (heroes.length) card.heroes = heroes.map(hero => hero.id);
    }
  }
  if (fields.calendar && stats.total) card.days = period.days.map(d => d.count);
  return card;
}

export function cardActiveDays(card: ProfileCard) {
  return card.results?.active ?? card.days?.filter(Boolean).length;
}

function cardVersion(card: ProfileCard) {
  if (card.game !== undefined) return '#v7.';
  if (card.results?.formHeroIds !== undefined) return '#v6.';
  if (Array.isArray(card.careerHeroes) && card.careerHeroes.some(hero => hero?.winCount !== undefined)) return '#v5.';
  if (card.careerHeroes !== undefined) return '#v4.';
  return card.results?.active !== undefined ? '#v3.' : card.career ? '#v2.' : '#v1.';
}

export function encodeCard(card: ProfileCard): string {
  const bytes = new TextEncoder().encode(JSON.stringify(card));
  return cardVersion(card) + btoa(String.fromCharCode(...bytes)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

const onlyKeys = (obj: object, allowed: string[]) => Object.keys(obj).every(k => allowed.includes(k));

export function decodeCard(hash: string): ProfileCard | null {
  if (hash.length > 3000 || !/^#v[1-7]\.[A-Za-z0-9_-]+$/.test(hash)) return null;
  try {
    const raw = atob(hash.slice(4).replace(/-/g, '+').replace(/_/g, '/'));
    const data: ProfileCard = JSON.parse(new TextDecoder('utf-8', { fatal: true }).decode(Uint8Array.from(raw, c => c.charCodeAt(0))));
    const { start, end, name, game, results, heroes, careerHeroes, days, career } = data;
    if (!onlyKeys(data, ['start', 'end', 'name', 'game', 'results', 'heroes', 'careerHeroes', 'days', 'filtered', 'career'])) return null;
    if (!hash.startsWith(cardVersion(data))) return null;
    if (game !== undefined) {
      if (!game || typeof game !== 'object' || Array.isArray(game) || !onlyKeys(game, ['nick', 'uid'])
          || (game.nick === undefined && game.uid === undefined)) return null;
      if (game.nick !== undefined && (typeof game.nick !== 'string' || !game.nick || game.nick !== cardName(game.nick))) return null;
      if (game.uid !== undefined && !validCardUid(game.uid)) return null;
    }
    if (career !== undefined && (data.filtered || !careerTotals(career) || !onlyKeys(career, ['matches', 'wins'])
        || (!results && (days || heroes)))) return null;
    if (data.filtered !== undefined && data.filtered !== true) return null;
    if (!count(start) || !count(end) || end < start || end - start >= 366) return null;
    if (name !== undefined && (typeof name !== 'string' || !name || name !== cardName(name))) return null;
    if (days !== undefined && (!Array.isArray(days) || days.length !== end - start + 1 || !days.every(count))) return null;
    if (heroes !== undefined && (!Array.isArray(heroes) || heroes.length > 5 || new Set(heroes).size !== heroes.length
        || !heroes.every(validHero))) return null;
    if (careerHeroes !== undefined) {
      if (data.filtered || heroes !== undefined || !Array.isArray(careerHeroes)
          || !careerHeroes.length || careerHeroes.length > 5) return null;
      const ranked = rankCareerHeroes(careerHeroes);
      if (!ranked || ranked.length !== careerHeroes.length || careerHeroes.some((hero, index) =>
        !onlyKeys(hero, ['id', 'fightCount', 'winCount', 'doneCount']) || hero.id !== ranked[index].id
          || hero.fightCount !== ranked[index].fightCount || hero.winCount !== ranked[index].winCount
          || hero.doneCount !== ranked[index].doneCount)) return null;
    }
    if (results !== undefined) {
      const { total, wins, decided, best, form, formHeroIds, active } = results;
      if (!onlyKeys(results, ['total', 'wins', 'decided', 'best', 'form', 'formHeroIds', 'active'])
          || ![total, wins, decided, best].every(count) || total < 1 || best > wins || wins > decided || decided > total
          || (active !== undefined && (!count(active) || active < 1 || active > total || active > end - start + 1
            || (days && days.filter(Boolean).length !== active)))
          || !Array.isArray(form) || form.length !== Math.min(decided, 10)
          || !form.every(o => o === 'win' || o === 'loss')
          || (days && days.reduce((sum, n) => sum + n, 0) !== total)) return null;
      if (formHeroIds !== undefined && (!Array.isArray(formHeroIds) || formHeroIds.length !== form.length
          || !formHeroIds.some(id => id !== null) || !formHeroIds.every(id => id === null || validHero(id)))) return null;
      const recentWins = form.filter(o => o === 'win').length;
      if (recentWins > wins || form.length - recentWins > decided - wins) return null;
    }
    return career || results || careerHeroes || heroes?.length || days ? data : null;
  } catch {
    return null;
  }
}

// Use the very same size, version and field checks as the public route.
export function shareableCardHash(card: ProfileCard): string | null {
  // Avoid spreading oversized calendar data into String.fromCharCode.
  if (card.days && card.days.length > 366) return null;
  const hash = encodeCard(card);
  return decodeCard(hash) ? hash : null;
}
