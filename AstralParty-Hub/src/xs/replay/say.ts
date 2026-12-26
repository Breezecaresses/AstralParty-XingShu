import type { ReplayStep } from '../../shared/webCloudClient.ts';
import type { Actor } from './cast';
import { stepText } from './stepText.ts';

const quote = (text: string) => text.replace(/「/g, '“').replace(/」/g, '”').replace(/BOSS/g, 'Boss');

/** 回放里写的是“P4 掷出 5 点”。画面上认人靠小人，所以把“P4”换成角色名。 */
export function sayer(cast: ReadonlyMap<string, Actor>) {
  const everyone = [...cast.values()];
  const seated = new Map(everyone.flatMap((one) => (one.player ? [[one.player.label, one.name] as const] : [])));
  const guests = everyone.filter((one) => !one.player);
  const who = (step: ReplayStep, label: string, first: boolean) => {
    const known = seated.get(label);
    if (known) return known;
    // 没有列入结算的人，用这一步记的编号去认。
    const id = first ? step.actorPid : step.targetPid;
    return guests.find((one) => one.id === id)?.name ?? (guests.length === 1 ? guests[0].name : label);
  };
  const swap = (step: ReplayStep, text: string) => text.replace(/ ?(P\d) ?/g, (_, label: string) => who(step, label, false));

  return {
    /** 一句话里的“P1”换成角色名。 */
    words: (text: string) => text.replace(/(P\d) ?/g, (all, label: string) => seated.get(label) ?? all),
    title(step: ReplayStep) {
      return swap(
        step,
        quote(stepText(step).title)
          .replace(/^(P\d) \S+ → (P\d) \S+ (\d+) 星币$/, (_, from: string, to: string, coins: string) => `${who(step, from, true)}给${who(step, to, false)}转了 ${coins} 星币`)
          .replace(/^(P\d) 的回合$/, (_, label: string) => `轮到${who(step, label, true)}`)
          .replace(/^(P\d) 掷出 (\d+) 点$/, (_, label: string, dots: string) => `${who(step, label, true)}投出 ${dots} 点`)
          .replace(/^(P\d) (普通|远程)商店$/, (_, label: string, how: string) => `${who(step, label, true)}打开${how === '远程' ? '远程' : ''}商店`)
          .replace(/^(P\d) ?/, (_, label: string) => who(step, label, true)),
      );
    },
    /** 这一步的细节。 */
    detail: (step: ReplayStep) => swap(step, quote(step.detail ?? '')).replace(/ · /g, '，'),
  };
}
export type Sayer = ReturnType<typeof sayer>;
