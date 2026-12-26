import { MAX_RECENT, type ReplayHistoryRecord } from '../../pages/player/replay/replayHistory.ts';
import { gameCatalog } from '../../shared/gameLibrary.ts';
import { plainRichGameName } from '../../shared/richGameName.ts';

export type Shelf = 'recent' | 'favorite' | 'notes';

/** 本机的查看记录分三格：最近、收藏、有备注。 */
export const shelvesOf = (items: readonly ReplayHistoryRecord[]): Record<Shelf, ReplayHistoryRecord[]> => ({
  recent: items.slice(0, MAX_RECENT),
  favorite: items.filter((item) => item.favorite),
  notes: items.filter((item) => item.note.trim()),
});

/** 名字里自己就有间隔号的角色，比如“吉尔·斯汀雷”。 */
const dotted = gameCatalog.characters.map(({ name }) => name.trim()).filter((name) => name.includes('·'));

/**
 * 记录里存的是“P1 帕露南·玩家甲 / P2 芬妮·玩家乙”。昵称里可以有斜线和间隔号，角色也可能认不出来。
 * 角色名里有间隔号的先整个对上，对不上再从第一个间隔号分开。
 */
const seatsIn = (summary: string) =>
  summary
    .split(/ \/ (?=P\d+ [^·]*·)/u)
    .flatMap((one) => {
      const found = /^P(\d+) (.*)$/u.exec(one);
      if (!found) return [];
      const [, seat, both] = found;
      const cut = dotted.find((name) => both.startsWith(`${name}·`))?.length ?? both.indexOf('·');
      return cut < 0 ? [] : [{ seat, hero: both.slice(0, cut), name: both.slice(cut + 1) }];
    });

export const rosterOf = (summary: string) => seatsIn(summary).map(({ hero, name }) => ({ hero, name }));

/** 这一局有谁，写成一行。昵称里变颜色用的标记去掉；早先的记录写法不一样，认不出来就照原样写。 */
export const rosterLine = (summary = '') =>
  rosterOf(summary)
    .map(({ hero, name }) => {
      const nick = plainRichGameName(name);
      return hero && nick ? `${hero}（${nick}）` : hero || nick;
    })
    .filter(Boolean)
    .join('、') || plainRichGameName(summary);

/** 结果怎么写。记录里存的是“P1 夺冠”，画面上认人靠角色，换成那个位置上的角色名。 */
export function endingOf({ outcomeLabel, playersSummary = '' }: { outcomeLabel?: string; playersSummary?: string }) {
  const seat = /^P(\d+) 夺冠$/u.exec(outcomeLabel ?? '')?.[1];
  if (!seat) return outcomeLabel || '对局结束';
  const seats = seatsIn(playersSummary);
  const hero = seats.find((one) => one.seat === seat)?.hero.trim();
  if (!hero) return `${seat} 号位夺冠`;
  return seats.filter((one) => one.hero.trim() === hero).length > 1 ? `${hero}（${seat} 号位）夺冠` : `${hero}夺冠`;
}
