import { replayActor } from '../../pages/player/replay/replayShared.ts';
import type { ReplayPlayerReport } from '../../shared/webCloudClient.ts';

/** 认不出角色、也不知道坐在几号位时，算数的那边写的。 */
const UNKNOWN = '未识别角色';

/**
 * 一个人怎么称呼：角色名，两个人用同一个角色时带上几号位。
 * 刚出的新角色，资料里还没有这个编号，但回放里写了名字：照样写名字，不写“3 号位”。
 */
export function nameOf(player: ReplayPlayerReport, players: readonly ReplayPlayerReport[]): string {
  const known = replayActor(player, players);
  const hero = player.heroName?.trim();
  const seat = /^\d+ 号位$/.test(known) ? known : '';
  if (!hero || (!seat && known !== UNKNOWN)) return known;
  return seat && players.filter(({ heroId }) => heroId === player.heroId).length > 1 ? `${hero}（${seat}）` : hero;
}

/** 名场面和回顾是写好的句子，里面的新角色写成了“3 号位”，也换成名字。跟在角色名后面、写在括号里的不动。 */
export const withNames = (text: string, players: readonly ReplayPlayerReport[]) =>
  text.replace(/(（?)(\d+) 号位/gu, (all, inside: string, seat: string) => {
    const one = inside ? undefined : players.find(({ label }) => label === `P${seat}`);
    return one ? nameOf(one, players) : all;
  });
