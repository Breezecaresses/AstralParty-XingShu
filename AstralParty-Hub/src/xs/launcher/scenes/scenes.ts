import { RARE } from './rare/index.ts';
import type { Scene } from './scene.ts';
import { seasonOf } from './season.ts';
import { SPRING } from './spring.ts';
import { WINTER } from './winter.ts';

export const SCENES: readonly Scene[] = [...WINTER, ...SPRING];

/** 今天能放哪些。only 是只属于今天的那一个，没有就是空的；often 是要多放的，平常是空的。 */
export function scenesOn(date: Date): { only?: Scene; often: readonly Scene[]; others: readonly Scene[]; rare: readonly Scene[] } {
  const season = seasonOf(date);
  if (!season) return { often: [], others: [], rare: [] };
  const today = `${date.getMonth() + 1}-${date.getDate()}`;
  return {
    only: SCENES.find((one) => one.day === today),
    often: season === 'spring' ? SPRING.filter((one) => !one.day) : [],
    others: WINTER.filter((one) => !one.day),
    // 春节的隐藏款要到春节才放。
    rare: RARE.filter((one) => season === 'spring' || one.season === 'winter'),
  };
}
