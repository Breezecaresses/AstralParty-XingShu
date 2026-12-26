import { createContext, useContext } from 'react';
import { boardSeats } from '../../pages/player/replay/replayBoard';
import { heroDisplayName } from '../../pages/player/replay/replayShared';
import { gameCatalog } from '../../shared/gameLibrary';
import { plainRichGameName } from '../../shared/richGameName';
import type { ReplayAnalysisReport, ReplayPlayerReport } from '../../shared/webCloudClient';
import { gifOf, pictureOf, type Picture } from '../web/figures/draw';
import { heroPicture } from '../web/figures/heroes';
import { foeImage } from './foes.ts';
import monsterRows from './monsters.generated.json' with { type: 'json' };
import { nameOf } from './names.ts';

/** 这一局里的一个人。 */
export interface Actor {
  id: string;
  /** 只有结算里有的人才有。 */
  player?: ReplayPlayerReport;
  /** 角色名。两个人用同一个角色时带上几号位。 */
  name: string;
  /** 只写角色名，旁边已经有小人和标号的地方用。 */
  hero: string;
  nick: string;
  picture?: Picture;
  /** 没有小人时写的字：新角色名字的前两个字，没有列入结算的写“临1”。 */
  sign: string;
  /** 两个人用同一个角色时，小人旁边标的几号位。 */
  mark: string;
}

const STRANGER: Actor = { id: '', name: '未列出的玩家', hero: '未列出的玩家', nick: '', sign: '？', mark: '' };

export function castOf(report: Pick<ReplayAnalysisReport, 'players' | 'steps'>): ReadonlyMap<string, Actor> {
  const { players } = report;
  return new Map(
    Array.from(boardSeats(report), ([id, seat]) => {
      const { player } = seat;
      if (!player) return [id, { id, name: seat.label, hero: '未列入结算的玩家', nick: '', sign: seat.label, mark: '' }];
      const hero = heroDisplayName(player);
      const twins = players.filter((one) => one.heroId === player.heroId).length > 1;
      return [
        id,
        {
          id,
          player,
          name: nameOf(player, players),
          hero,
          nick: plainRichGameName(player.nick),
          picture: heroPicture(player.heroId),
          sign: [...hero].slice(0, 2).join(''),
          mark: twins ? player.label.replace(/^P/, '') : '',
        },
      ];
    }),
  );
}

export const CastContext = createContext<ReadonlyMap<string, Actor>>(new Map());

/** 按编号找人。找不到的写“未列出的玩家”。 */
export function useCast() {
  const cast = useContext(CastContext);
  return (id: string | undefined): Actor => cast.get(id ?? '') ?? STRANGER;
}

/** 转账这些表里写的名字：不在结算名单里的，写明是谁都没有列入，不然“临1”看不出是什么。 */
export const nameInTable = ({ id, player, name }: Actor) => (id && !player ? `${name}（未列入结算）` : name);

// —— 怪物 ——

const foes = new Map<string, Picture>();
/** 来帮忙的角色也记在怪物里，用的是角色自己的头像。 */
const heroesByImage = new Map(gameCatalog.characters.map((one) => [one.image, one.id]));

/** 一种怪物的小方格画。 */
export function foePicture(foe: { heroId?: number | string; name: string }): Picture | undefined {
  const image = foeImage(foe);
  const text = image && (monsterRows as Record<string, string>)[image];
  if (!text) {
    const hero = image && heroesByImage.get(image);
    return hero ? heroPicture(hero) : undefined;
  }
  if (!foes.has(image)) foes.set(image, pictureOf(text));
  return foes.get(image);
}

const drawn = new Map<Picture, [light?: string, dark?: string]>();

/** 小方格画的图片地址，画在棋盘上时用。先放大到 128 点左右：早几年的 Safari 会把棋盘上放大的小图抹糊。 */
export function sourceOf(picture: Picture, dark: boolean): string {
  const both = drawn.get(picture) ?? [];
  drawn.set(picture, both);
  return (both[dark ? 1 : 0] ??= gifOf(picture, dark, Math.ceil(128 / picture.side)));
}
