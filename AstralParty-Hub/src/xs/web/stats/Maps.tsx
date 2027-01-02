import { memo, useMemo, type CSSProperties, type RefObject } from 'react';
import { Link } from 'react-router-dom';
import { Clauses } from '../Clauses';
import { Pick } from '../Pick';
import { HeroTile } from '../figures/Hero';
import { PlaceBig, PlaceTile } from '../figures/Place';
import { Flip, usePointed } from '../mods/Rows';
import { useZh } from '../shell';
import { MAP_SORTS, type Level, type MapSort, type View } from './address';
import { cellOf, FEW_MATCHES, HARD_FIRST, hardestMap, isFightMap, levelName, LOST_LINES, mapName, mapSaid, matchesOf, mapsTitle, mean, notesOf, often, pct, rankMaps, say, shade, shortName, splitMaps, unitOf } from './facts';
import { Frame, type Now } from './Frame';
import { Key, Order, Squares, useMost } from './parts';
import type { GameMap } from './types';
import { useWent } from './went';

type At = (change: Partial<View>) => string;

/** 一张图在一种难度下：写着胜率和局数，输得越多颜色越深。 */
function Cell({ map, level, at }: { map: GameMap; level: Level; at: At }) {
  const zh = useZh();
  const cell = cellOf(map, level);
  if (!cell) return <span className="xst-cell" data-none="">{zh ? '没有' : 'None'}</span>;
  const few = cell.matchCount < FEW_MATCHES || cell.winRate === null;
  const rate = cell.winRate === null ? '—' : pct(cell.winRate);
  const target = level === 'extreme'
    ? at({ tab: 'extreme', map: map.arenaId })
    : at({ tab: 'heroes', map: map.arenaId, level });
  return (
    <Link
      className="xst-cell"
      to={{ search: target }}
      data-few={few || undefined}
      data-heat={few ? undefined : shade(100 - (cell.winRate ?? 0), LOST_LINES)}
      aria-label={zh
        ? `${mapName(map.name)}，${levelName(level, true)}，${say(cell.matchCount)} 局，胜率 ${rate}${few ? '（样本少）' : ''}。查看角色`
        : `${mapName(map.name)}, ${levelName(level, false)}, ${matchesOf(cell.matchCount)}, win rate ${rate}${few ? ' (few samples)' : ''}. See characters`}
    >
      <b>{rate}</b>
      <small>{zh ? `${say(cell.matchCount)} 局` : say(cell.matchCount)}</small>
    </Link>
  );
}

const Row = memo(function Row({ map, levels, unit, on, at }: { map: GameMap; levels: readonly Level[]; unit: number; on: boolean; at: At }) {
  const zh = useZh();
  const name = mapName(map.name);
  return (
    <li className="xst-row xst-map" data-id={map.arenaId} data-on={on || undefined}>
      <PlaceTile id={map.arenaId} name={name} />
      <strong><Link className="xst-cover" to={{ search: at({ tab: 'heroes', mode: 'coop', map: map.arenaId }) }} aria-label={zh ? `${name}，${say(map.matchCount)} 局。查看这张地图上的角色` : `${name}, ${say(map.matchCount)} matches. See characters on this map`}>{name}</Link></strong>
      <Squares n={map.matchCount} unit={unit} />
      {levels.map((level) => <Cell key={level} map={map} level={level} at={at} />)}
    </li>
  );
});

/** 不分难度的地图：玩家对战和限时玩法。 */
const Other = memo(function Other({ map, on, at }: { map: GameMap; on: boolean; at: At }) {
  const zh = useZh();
  const name = mapName(map.name);
  const mode = isFightMap(map) ? 'pvp' : 'other';
  return (
    <li className="xst-row xst-other" data-id={map.arenaId} data-on={on || undefined}>
      <PlaceTile id={map.arenaId} name={name} />
      <strong><Link className="xst-cover" to={{ search: at({ tab: 'heroes', mode, map: map.arenaId }) }} aria-label={zh ? `${name}，${say(map.matchCount)} 局。查看这张地图上的角色` : `${name}, ${say(map.matchCount)} matches. See characters on this map`}>{name}</Link></strong>
      <span className="xst-n xst-wide-only">{isFightMap(map) ? (zh ? '玩家对战' : 'Player vs player') : map.winRate !== null && (zh ? `胜率 ${pct(map.winRate)}` : `${pct(map.winRate)} won`)}</span>
      <span className="xst-n xst-wide-only">{map.avgTurns != null && (zh ? `平均 ${mean(map.avgTurns)} 轮` : `${mean(map.avgTurns)} rounds`)}</span>
      <span className="xst-n xst-main">{zh ? `${say(map.matchCount)} 局` : say(map.matchCount)}</span>
    </li>
  );
});

/** 哪张地图打得最多，在每种难度下有多难。 */
export function Maps({ now, box }: { now: Now; box: RefObject<HTMLElement | null> }) {
  const zh = useZh();
  const { view, wire, stats, go, at } = now;
  const { overview, maps } = stats;
  const { back, leave } = useWent();
  const most = useMost(30, 14, 12);
  const { at: pointed, hear, cross } = usePointed(box, back);
  const { coop: byCount, other } = useMemo(() => splitMaps(maps), [maps]);
  const levels = useMemo(() => HARD_FIRST.filter((level) => byCount.some((map) => cellOf(map, level))), [byCount]);
  // 换了时间以后，正照着排的那种难度可能一局也没有。
  const rank = levels.some((level) => level === view.rank) ? view.rank : 'picks';
  const coop = useMemo(() => rankMaps(byCount, rank, rank === view.rank && view.up), [byCount, rank, view.rank, view.up]);
  const hard = useMemo(() => hardestMap(byCount), [byCount]);
  const all = useMemo(() => maps.reduce((sum, map) => sum + map.matchCount, 0), [maps]);
  const top = Math.max(1, ...coop.map((map) => map.matchCount));
  const unit = unitOf(top, most);
  const on = [...coop, ...other].find(({ arenaId }) => String(arenaId) === pointed) ?? coop[0] ?? other[0];
  const lost = hard && often(hard.lost);
  const order = (one: MapSort) => go(rank === one ? { rank: one, up: !view.up } : { rank: one });

  return (
    <Frame
      now={now}
      hold={[1300, 1950]}
      lines={mapsTitle(maps, overview.uniqueMatches, zh)}
      lead={!hard || !lost || !lost.n ? undefined : zh
        ? `最难通关的是${mapName(hard.map.name)}，${levelName(hard.level, true)}难度每 ${say(lost.of)} 局会输 ${say(lost.n)} 局。`
        : `The hardest is ${mapName(hard.map.name)}: on ${levelName(hard.level, false)}, players lose ${say(lost.n)} of every ${say(lost.of)} matches.`}
      notes={notesOf('maps', stats, wire, zh)}
      beside={{ onKeyDown: (event) => cross(event, on && String(on.arenaId)), onClickCapture: leave, 'data-id': on?.arenaId }}
      side={on && (
        <>
          <Flip id={String(on.arenaId)}><PlaceBig id={on.arenaId} name={mapName(on.name)} /></Flip>
          <h3 className="xs-serif">{on.name}</h3>
          <p><Clauses text={mapSaid(on, all, zh)} /></p>
          {on.topHeroes.length > 0 && (
            <>
              <h4>{zh ? '常见的角色' : 'Seen most often'}</h4>
              <ul className="xst-faces">
                {on.topHeroes.slice(0, 4).map(({ heroId, name }) => (
                  <li key={heroId}><Link to={{ search: at({ tab: 'heroes', hero: heroId, mode: on.coopMatchCount ? 'coop' : isFightMap(on) ? 'pvp' : 'other', map: on.arenaId }) }}><HeroTile id={heroId} name={name} /><span>{shortName(name)}</span></Link></li>
                ))}
              </ul>
            </>
          )}
        </>
      )}
    >
      <div className="xst-list" style={{ '--of': Math.ceil(top / unit), '--levels': levels.length } as CSSProperties} {...hear} onKeyDown={(event) => cross(event, on && String(on.arenaId))} onClickCapture={leave}>
        {coop.length > 0 && (
          <>
            <div className="xst-row xst-map xst-head">
              <Pick label={zh ? '排序方式' : 'Sort by'} value={rank} onChange={(next) => go({ rank: next as MapSort })}>
                {MAP_SORTS.filter((one) => one === 'picks' || levels.includes(one)).map((one) => (
                  <option key={one} value={one}>{one === 'picks' ? (zh ? '按局数排' : 'By matches') : zh ? `按${levelName(one, true)}胜率排` : `By ${levelName(one, false)}`}</option>
                ))}
              </Pick>
              <Key>{zh ? `一格是 ${say(unit)} 局` : `One square is ${matchesOf(unit)}`}</Key>
              {levels.map((level) => (
                <Order key={level} className="xst-c" on={rank === level} up={view.up} label={zh ? `${levelName(level, true)}胜率` : `${levelName(level, false)} win rate`} onPick={() => order(level as MapSort)}>{levelName(level, zh)}</Order>
              ))}
            </div>
            <ul>{coop.map((map) => <Row key={map.arenaId} map={map} levels={levels} unit={unit} on={map === on} at={at} />)}</ul>
            <p className="xst-scale">
              {zh ? '格子里是胜率' : 'Cells show the win rate'}
              <span>{zh ? '输得少' : 'Fewer losses'}{[0, 1, 2, 3, 4].map((heat) => <i key={heat} data-heat={heat} aria-hidden="true" />)}{zh ? '输得多' : 'more'}</span>
              <span><i data-few="" aria-hidden="true" />{zh ? `不到 ${FEW_MATCHES} 局，仅供参考` : `Fewer than ${FEW_MATCHES} matches`}</span>
            </p>
          </>
        )}
        {other.length > 0 && (
          <>
            {coop.length > 0 && <h2 className="xs-serif xst-sub">{zh ? '不分难度的地图' : 'Maps with no difficulty'}</h2>}
            <ul>{other.map((map) => <Other key={map.arenaId} map={map} on={map === on} at={at} />)}</ul>
          </>
        )}
      </div>
    </Frame>
  );
}
