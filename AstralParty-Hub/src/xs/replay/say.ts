import type { ReplayStep } from '../../shared/webCloudClient.ts';
import type { Actor } from './cast';
import { stepText } from './stepText.ts';

const quote = (text: string) => text.replace(/「/g, '“').replace(/」/g, '”').replace(/BOSS/g, 'Boss');
const BOUNDARY = /^(?:$|[\s→（(：:「“，,。·！!？?）)、])/u;

/** 回放里写的是“P4 掷出 5 点”或“P1 芬妮 移动至 33 格”。画面上认人靠小人，所以把“P4”和重复的角色名一并换成称呼。 */
export function sayer(cast: ReadonlyMap<string, Actor>) {
  const everyone = [...cast.values()];
  const seated = new Map(everyone.flatMap((one) => (one.player ? [[one.player.label, one.name] as const] : [])));
  const seatedHeroes = new Map(
    everyone.flatMap((one) => {
      if (!one.player) return [];
      const names = [...new Set([one.name, one.hero, one.player.heroName?.trim()].filter((v): v is string => Boolean(v)))];
      names.sort((a, b) => b.length - a.length);
      return [[one.player.label, names] as const];
    }),
  );
  const guests = everyone.filter((one) => !one.player);
  const who = (step: ReplayStep, label: string, first: boolean) => {
    const known = seated.get(label);
    if (known) return known;
    // 没有列入结算的人，用这一步记的编号去认。
    const id = first ? step.actorPid : step.targetPid;
    return guests.find((one) => one.id === id)?.name ?? (guests.length === 1 ? guests[0].name : label);
  };

  /** 把“P1 芬妮”里紧跟在座位号后的重复角色名先剥离，避免替换 P1 后拼成“芬妮芬妮”。 */
  const stripSeatHeroes = (text: string) =>
    text.replace(/(?<![A-Za-z0-9_])(P\d+)(?![0-9]) +/g, (whole, label: string, offset: number, source: string) => {
      const candidates = seatedHeroes.get(label);
      if (!candidates?.length) return whole;
      const after = source.slice(offset + whole.length);
      for (const hero of candidates) {
        if (after.startsWith(hero) && BOUNDARY.test(after.slice(hero.length))) {
          return `${label}\u0000${hero.length}\u0000`;
        }
      }
      return whole;
    }).replace(/(P\d+)\u0000(\d+)\u0000([\s\S]*)/g, function consume(all) {
      let out = '';
      let cursor = 0;
      const marker = /(P\d+)\u0000(\d+)\u0000/g;
      let match: RegExpExecArray | null;
      while ((match = marker.exec(all))) {
        if (match.index < cursor) continue;
        out += all.slice(cursor, match.index) + match[1];
        cursor = match.index + match[0].length + Number(match[2]);
      }
      return out + all.slice(cursor);
    });

  const swap = (step: ReplayStep, text: string) =>
    stripSeatHeroes(text).replace(/(?<![A-Za-z0-9_])(P\d+)(?![0-9])(?:\s+(?=[\p{Script=Han}“]))?/gu, (_, label: string) => who(step, label, false));

  return {
    /** 一句话里的“P1”换成角色名。 */
    words: (text: string) =>
      stripSeatHeroes(text).replace(/(?<![A-Za-z0-9_])(P\d+)(?![0-9])(?:\s+(?=[\p{Script=Han}“]))?/gu, (all, label: string) => seated.get(label) ?? all),
    title(step: ReplayStep) {
      return swap(
        step,
        stripSeatHeroes(quote(stepText(step).title))
          .replace(/^(P\d+)(?: \S+)? → (P\d+)(?: \S+)? (\d+) 星币$/, (_, from: string, to: string, coins: string) => `${who(step, from, true)}给${who(step, to, false)}转了 ${coins} 星币`)
          .replace(/^(P\d+) (?:的回合|行动)$/, (_, label: string) => `轮到${who(step, label, true)}`)
          .replace(/^(P\d+) 掷出 (\d+) 点$/, (_, label: string, dots: string) => `${who(step, label, true)}投出 ${dots} 点`)
          .replace(/^(P\d+) (普通|远程)商店$/, (_, label: string, how: string) => `${who(step, label, true)}打开${how === '远程' ? '远程' : ''}商店`)
          .replace(/ (攻击|反击|追击) /g, '$1')
          .replace(/^(P\d+)(?:\s+(?=[\p{Script=Han}“]))?/u, (_, label: string) => who(step, label, true)),
      );
    },
    /** 这一步的细节。 */
    detail: (step: ReplayStep) => swap(step, quote(step.detail ?? '')).replace(/ · /g, '，'),
  };
}
export type Sayer = ReturnType<typeof sayer>;
