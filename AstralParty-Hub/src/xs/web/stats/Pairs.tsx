import { memo, useMemo, type CSSProperties, type RefObject } from 'react';
import { Link } from 'react-router-dom';
import { Clauses } from '../Clauses';
import { HeroBig, HeroTile } from '../figures/Hero';
import { Flip, usePointed } from '../mods/Rows';
import { useZh } from '../shell';
import type { View } from './address';
import { byPair, isFight, matchesOf, notesOf, pairSaid, pairsTitle, pct, say, shortName, unitOf } from './facts';
import { ChipShelf } from './Chips';
import { Frame, type Now } from './Frame';
import { Key, Order, Squares, useMost } from './parts';
import type { Pair } from './types';
import { useWent } from './went';

const idOf = ({ heroA, heroB }: Pair) => `${heroA}-${heroB}`;
const heroAt = (id: number): Partial<View> => ({ tab: 'heroes', hero: id });

const Row = memo(function Row({ pair, on, unit, fight, at }: { pair: Pair; on: boolean; unit: number; fight: boolean; at: Now['at'] }) {
  const both = [{ id: pair.heroA, name: pair.nameA }, { id: pair.heroB, name: pair.nameB }];
  const zh = useZh();
  return (
    <li className="xst-row xst-pair" data-id={idOf(pair)} data-on={on || undefined}>
      {both.map(({ id, name }) => <Link key={id} className="xst-one" to={{ search: at(heroAt(id)) }}><HeroTile id={id} name={name} /><strong>{shortName(name)}</strong></Link>)}
      <Squares n={pair.matches} unit={unit} />
      <span className="xst-n xst-picks">{say(pair.matches)}<span className="xs-sr">{zh ? ' 局' : pair.matches === 1 ? ' match' : ' matches'}</span></span>
      {!fight && <span className="xst-n xst-rate"><span className="xs-sr">{zh ? '胜率 ' : 'Win rate '}</span>{pct(pair.winRate)}</span>}
    </li>
  );
});

/** 哪两个角色常一起打。下面是常用的筹码。 */
export function Pairs({ now, box }: { now: Now; box: RefObject<HTMLElement | null> }) {
  const zh = useZh();
  const { view, wire, stats, go, at } = now;
  const { overview, synergies, chips } = stats;
  const { back, leave } = useWent();
  const most = useMost(32, 20, 12);
  const { at: pointed, hear } = usePointed(box, back);
  const fight = isFight(wire, overview);
  // 玩家对战里两个人一起的胜率总是 0，只按局数排。
  const byRate = view.sort === 'winRate' && !fight;
  const rows = useMemo(() => byPair(synergies, byRate), [synergies, byRate]);
  const top = Math.max(1, ...rows.map(({ matches }) => matches));
  const unit = unitOf(top, most);
  const on = rows.find((pair) => idOf(pair) === pointed) ?? rows[0];

  return (
    <Frame
      now={now}
      hold={[1800, 2850]}
      lines={pairsTitle(rows[0], byRate, zh)}
      notes={notesOf('synergy', stats, wire, zh)}
      side={on && (
        <>
          <Flip id={idOf(on)}><HeroBig heroes={[{ id: on.heroA, name: on.nameA }, { id: on.heroB, name: on.nameB }]} /></Flip>
          <h3 className="xs-serif">{zh ? `${shortName(on.nameA)}和${shortName(on.nameB)}` : `${shortName(on.nameA)} and ${shortName(on.nameB)}`}</h3>
          <p><Clauses text={pairSaid(on, { average: overview.overallWinRate, fight }, zh)} /></p>
        </>
      )}
      below={chips.length > 0 && <ChipShelf chips={chips} />}
    >
      {rows.length > 0 && (
        <div className="xst-list" data-sort={byRate ? 'winRate' : 'picks'} data-plain={fight || undefined} data-moved={pointed !== '' || undefined} style={{ '--of': Math.ceil(top / unit) } as CSSProperties} {...hear} onClickCapture={leave}>
          <div className="xst-row xst-pair xst-head">
            <span className="xst-name">{zh ? '两个角色' : 'Two characters'}</span>
            <Key>{zh ? `一格是 ${say(unit)} 局` : `One square is ${matchesOf(unit)}`}</Key>
            <Order className="xst-picks" on={!byRate} up={false} onPick={() => go({ sort: 'picks' })}>{zh ? '局数' : 'Matches'}</Order>
            {!fight && <Order className="xst-rate" on={byRate} up={false} onPick={() => go({ sort: 'winRate' })}>{zh ? '胜率' : 'Won'}</Order>}
          </div>
          <ul>{rows.map((pair) => <Row key={idOf(pair)} pair={pair} on={pair === on} unit={unit} fight={fight} at={at} />)}</ul>
        </div>
      )}
    </Frame>
  );
}
