import { careerTotals } from './personalStats.ts';

export interface CareerHero { id: number; fightCount: number; doneCount?: number; winCount?: number }
type HeroCounter = Partial<CareerHero> & { id: number };

// The game tracks appearances separately from completed games. The Bot
// ranks by appearances and uses completed games for each hero's win rate.
export function heroCareerResults({ fightCount, doneCount, winCount }: HeroCounter) {
  if (fightCount == null || !Number.isSafeInteger(fightCount) || fightCount <= 0) return;
  const result = careerTotals({ matches: doneCount === undefined ? fightCount : doneCount, wins: winCount });
  return result && result.matches <= fightCount ? result : undefined;
}

// Each counter is cumulative. A role card and a task counter may both describe
// the same hero, as may the cloud and the device. Never add those counts.
export function rankCareerHeroes(...lists: (readonly HeroCounter[] | undefined)[]) {
  const counts = new Map<number, CareerHero>();
  for (const list of lists) {
    if (!Array.isArray(list)) continue;
    for (const row of list) {
      const { id, fightCount } = row ?? {};
      if (!Number.isSafeInteger(id) || id <= 0 || id > 1_000_000 ||
          !Number.isSafeInteger(fightCount) || fightCount <= 0) continue;
      const previous = counts.get(id);
      const result = heroCareerResults(row);
      // Keep the two counters from one observation. A device role card can
      // have a newer total but no wins. Never reuse wins from a smaller total.
      if (previous && (previous.fightCount > fightCount ||
          (previous.fightCount === fightCount && !result))) continue;
      const hero: CareerHero = { id, fightCount };
      if (result) {
        hero.winCount = result.wins;
        if (row.doneCount !== undefined) hero.doneCount = result.matches;
      }
      counts.set(id, hero);
    }
  }
  if (!counts.size) return;
  return Array.from(counts.values())
    .sort((a, b) => b.fightCount - a.fightCount || a.id - b.id).slice(0, 5);
}
