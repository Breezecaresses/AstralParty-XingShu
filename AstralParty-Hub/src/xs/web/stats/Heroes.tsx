import { Fragment, memo, useMemo, type CSSProperties, type RefObject } from 'react';
import { Link } from 'react-router-dom';
import { Clauses } from '../Clauses';
import { HeroBig, HeroTile } from '../figures/Hero';
import { useCame } from '../mod/came';
import { Flip, usePointed } from '../mods/Rows';
import { Pick } from '../Pick';
import { Lens } from '../shapes';
import { useZh } from '../shell';
import { useRise } from '../useRise';
import { useSettled } from '../useSettled';
import { type Sort } from './address';

const SORT_GROUPS: readonly { zh: string; en: string; items: readonly Sort[] }[] = [
  { zh: '基础', en: 'Core', items: ['picks', 'winRate', 'giveUpRate', 'careerFights'] },
  {
    zh: '战斗与结算',
    en: 'Match stats',
    items: ['avgDamage', 'avgMaxHit', 'avgKills', 'avgTaken', 'avgHealing', 'avgDeaths', 'avgTransfer', 'avgGold', 'avgMovement', 'avgDiceSix', 'avgTurns'],
  },
  { zh: '局内属性', en: 'In-match attributes', items: ['avgAttack', 'avgDefense', 'avgMaxHp'] },
];
import { counted, cutSaid, findHeroes, heroesTitle, heroSaid, isCount, isFight, matchesOf, notesOf, pct, ranked, rateWord, say, scaleOf, shortName, sortName, sortNoun, told, valueOf } from './facts';
import { Frame, type Now } from './Frame';
import { ActiveMutatorBanner } from './Mutators';
import { Axis, Key, Order, SeatShares, Squares, Track, useMost } from './parts';
import { PosterButton } from './poster/PosterButton';
import type { Hero } from './types';
import { useKept } from './useKept';
import { useWent } from './went';

/** 看一个角色的链接上带着：清单是历史里的第几条、那时的条件。条件没有变，“全部角色”就退回那一条。 */
export interface FromList {
  list?: number;
  search?: string;
}

/** 这一排怎么画，每一行都一样的。 */
interface Drawn {
  sort: Sort;
  fight: boolean;
  unit: number;
  line: readonly [number, number];
  average: number | null;
  /** 一个数都没有，刻度不画。 */
  empty: boolean;
}

const Row = memo(function Row({ hero, few, rough, called, on, drawn: { sort, fight, unit, line, average }, to, from }: { hero: Hero; few: boolean; rough: boolean; called?: string; on: boolean; drawn: Drawn; to: string; from: FromList }) {
  const zh = useZh();
  const value = valueOf(hero, sort);
  const more = sort === 'picks' || sort === 'winRate' ? null : value;
  const small = zh ? '（样本少）' : ' (few samples)';
  const label = [
    hero.name,
    zh ? `出场 ${say(hero.picks)} 次` : `picked ${counted(hero.picks, 'time')}`,
    hero.winRate !== null && `${zh ? rateWord(fight, true) : sortNoun('winRate', fight)} ${pct(hero.winRate)}${rough ? small : ''}`,
    more !== null && `${zh ? sortName(sort, fight, true) : sortNoun(sort, fight)} ${told(more, sort)}${few ? small : ''}`,
  ].filter(Boolean).join(zh ? '，' : ', ');
  return (
    <li>
      <Link className="xst-row xst-hero" to={{ search: to }} state={from} data-id={hero.heroId} data-on={on || undefined} aria-label={label}>
        <HeroTile id={hero.heroId} name={hero.name} />
        <strong>{shortName(hero.name)}{called && <small>{called}</small>}</strong>
        {isCount(sort) ? <Squares n={value ?? 0} unit={unit} /> : <Track value={value} average={average} line={line} few={few} />}
        <span className="xst-n xst-picks">{say(hero.picks)}</span>
        <span className="xst-n xst-rate" data-few={(rough && hero.winRate !== null) || undefined}>{hero.winRate === null ? '—' : pct(hero.winRate)}</span>
        {sort !== 'picks' && sort !== 'winRate' && <span className="xst-n xst-more">{more === null ? '—' : told(more, sort)}</span>}
      </Link>
    </li>
  );
});

/** 每个角色一行，指着哪个，右边就是哪个。 */
export function Heroes({ now, box }: { now: Now; box: RefObject<HTMLElement | null> }) {
  const zh = useZh();
  const [query, setQuery] = useKept('query', '');
  const { view: { sort, up }, wire, stats, go, at } = now;
  const { overview, heroes } = stats;
  const { row, rise } = useRise<HTMLLabelElement>();
  const { back, leave } = useWent();
  const { here } = useCame();
  const most = useMost(48, 28, 12);
  const { at: pointed, hear, cross } = usePointed(box, back);
  const fight = isFight(wire, overview);
  const count = isCount(sort);
  const floor = overview.recommendedMinMatches;

  const rows = useMemo(() => ranked(heroes, sort, up, floor), [heroes, sort, up, floor]);
  const found = useMemo(() => findHeroes(rows, query), [rows, query]);
  const { drawn, of } = useMemo(() => {
    const { of: cells, ...scale } = scaleOf(rows, sort, overview, most);
    return { drawn: { sort, fight, ...scale }, of: cells };
  }, [rows, sort, fight, most, overview]);
  const from = useMemo<FromList>(() => ({ list: here, search: at({}) }), [here, at]);

  const on = (found.find(({ hero }) => String(hero.heroId) === pointed) ?? found[0] ?? rows[0])?.hero;
  /** 从第几行起是样本太少的。谁都没有数字的，标题已经说了，不用分。 */
  const cut = drawn.empty ? -1 : found.findIndex(({ few }) => few);
  const absent = heroes.length - rows.length;
  const order = (one: Sort) => go(sort === one ? { up: !up } : { sort: one });
  const searching = query.trim() !== '';
  const tally = useSettled(!searching ? '' : found.length ? (zh ? `找到 ${found.length} 个角色` : `${found.length} found`) : zh ? '没有找到这个角色' : 'No character matches');

  return (
    <Frame
      now={now}
      hold={[2350, 2450]}
      lines={heroesTitle(rows, overview.uniqueMatches, { sort, up, fight, slot: wire.slot }, zh)}
      notes={notesOf('heroes', stats, wire, zh)}
      foot={<PosterButton now={now} rows={rows} />}
      last={(
        <label ref={row} className="xsl-search xst-search">
          <Lens />
          <input type="search" value={query} enterKeyHint="search" placeholder={zh ? '搜索角色' : 'Search characters'} aria-label={zh ? '搜索角色，玩家的叫法也认' : 'Search characters by name or nickname'} onFocus={rise} onChange={(event) => setQuery(event.target.value)} />
        </label>
      )}
      beside={{ onKeyDown: (event) => cross(event, on && String(on.heroId)), onClickCapture: leave, 'data-id': on?.heroId }}
      side={on && (
        <>
          <Flip id={String(on.heroId)}><HeroBig heroes={[{ id: on.heroId, name: on.name }]} /></Flip>
          <h3 className="xs-serif">{on.name}</h3>
          <p><Clauses text={heroSaid(on, { average: overview.overallWinRate, fight, slot: wire.slot }, zh)} /></p>
          {on.picks > 0 && wire.slot === 'all' && <SeatShares hero={on} />}
          <div className="xsw-acts"><Link className="xs-btn xs-btn--primary" to={{ search: at({ hero: on.heroId }) }} state={from}>{zh ? '查看这个角色' : 'See this character'}</Link></div>
        </>
      )}
    >
      {(wire.mutator ?? 0) > 0 && (
        <ActiveMutatorBanner
          mutatorId={wire.mutator!}
          stat={stats.mutators?.find((m) => m.mutatorId === wire.mutator)}
          onClear={() => go({ mutator: 0 })}
        />
      )}
      {rows.length > 0 && (
        <div className="xst-list" data-sort={sort} data-moved={pointed !== '' || undefined} style={{ '--of': of, '--more': !zh && (sort === 'careerFights' || sort === 'avgTaken' || sort === 'avgGold' || sort === 'avgMaxHp') ? '116px' : undefined } as CSSProperties} {...hear} onKeyDown={(event) => cross(event, on && String(on.heroId))} onClickCapture={leave}>
          <div className="xst-row xst-hero xst-head">
            <Pick label={zh ? '排序方式' : 'Sort by'} value={sort} onChange={(next) => go({ sort: next as Sort })}>
              {SORT_GROUPS.map((group) => (
                <optgroup key={group.en} label={zh ? group.zh : group.en}>
                  {group.items.map((one) => <option key={one} value={one}>{zh ? `按${sortName(one, fight, true)}排` : `By ${sortNoun(one, fight)}`}</option>)}
                </optgroup>
              ))}
            </Pick>
            {count
              ? <Key>{sort === 'picks' ? (zh ? `一格是 ${say(drawn.unit)} 次出场` : `One square is ${counted(drawn.unit, 'pick')}`) : zh ? `一格是 ${say(drawn.unit)} 局` : `One square is ${matchesOf(drawn.unit)}`}</Key>
              : drawn.empty ? <span className="xst-axis" /> : <Axis average={drawn.average} line={drawn.line} told={(value) => told(value, sort)} />}
            <Order className="xst-picks" on={sort === 'picks'} up={up} onPick={() => order('picks')}>{zh ? '出场' : 'Picks'}</Order>
            <Order className="xst-rate" on={sort === 'winRate'} up={up} label={fight ? rateWord(true, zh) : undefined} onPick={() => order('winRate')}>{fight ? (zh ? '第一名' : 'First') : zh ? '胜率' : 'Won'}</Order>
            {sort !== 'picks' && sort !== 'winRate' && <Order className="xst-more" on up={up} onPick={() => order(sort)}>{sortName(sort, fight, zh)}</Order>}
          </div>
          <ol>
            {found.map(({ hero, few, rough, called }, i) => (
              <Fragment key={hero.heroId}>
                {i === cut && <li className="xst-part">{cutSaid(sort, floor, zh)}</li>}
                <Row hero={hero} few={few} rough={rough} called={called} on={hero === on} drawn={drawn} to={at({ hero: hero.heroId })} from={from} />
              </Fragment>
            ))}
          </ol>
          {searching && !found.length && <p className="xst-none">{zh ? '没有找到这个角色。可以换一个叫法再搜。' : 'No character matches. Try another name.'}</p>}
          {!searching && absent > 0 && <p className="xst-none">{zh ? `还有 ${absent} 个角色在这些条件下没有出场。` : `${absent} more ${absent === 1 ? 'was' : 'were'} not picked with these filters.`}</p>}
        </div>
      )}
      <p className="xs-sr" role="status">{tally}</p>
    </Frame>
  );
}
