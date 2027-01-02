import { Fragment, memo, useMemo, type CSSProperties, type RefObject } from 'react';
import { Link } from 'react-router-dom';
import { Clauses } from '../Clauses';
import { HeroTile } from '../figures/Hero';
import { MutatorStrip } from '../figures/Mutator';
import {
  EXTREME_ACADEMY_MAP_ID,
  EXTREME_ACADEMY_TURN_LIMIT,
  mutatorName,
  poolMutatorsFor,
  variantName,
} from '../figures/mutators';
import { PlaceBig } from '../figures/Place';
import { Flip, usePointed } from '../mods/Rows';
import { Pick } from '../Pick';
import { useZh } from '../shell';
import { EXTREME_DEFAULT_MAP, type Sort } from './address';
import { ChipShelf } from './Chips';
import { City } from './City';
import {
  byPair,
  counted,
  cutSaid,
  isCount,
  mapName,
  matchesOf,
  mean,
  notesOf,
  pct,
  ranked,
  say,
  scaleOf,
  seatName,
  shortName,
  sortName,
  sortNoun,
  told,
  unitOf,
  valueOf,
} from './facts';
import { Frame, type Now } from './Frame';
import type { FromList } from './Heroes';
import { ActiveMutatorBanner, MutatorShelf } from './Mutators';
import { Axis, Key, LevelTile, Order, Squares, Track, useMost } from './parts';
import { PosterButton } from './poster/PosterButton';
import type { Hero, Pair } from './types';
import { useFold } from './useFold';
import { useWent } from './went';

const EXTREME_SORTS: readonly Sort[] = [
  'picks',
  'winRate',
  'avgDamage',
  'avgHealing',
  'avgKills',
  'avgDeaths',
  'avgTurns',
  'avgTaken',
  'avgTransfer',
  'avgGold',
  'avgMaxHit',
  'giveUpRate',
];

const HeroRow = memo(function HeroRow({
  hero,
  few,
  rough,
  sort,
  unit,
  line,
  average,
  on,
  to,
  from,
}: {
  hero: Hero;
  few: boolean;
  rough: boolean;
  sort: Sort;
  unit: number;
  line: readonly [number, number];
  average: number | null;
  on: boolean;
  to: string;
  from: FromList;
}) {
  const zh = useZh();
  const value = valueOf(hero, sort);
  const more = sort === 'picks' || sort === 'winRate' ? null : value;
  const small = zh ? '（样本少）' : ' (few samples)';
  const label = [
    hero.name,
    zh ? `出场 ${say(hero.picks)} 次` : `picked ${counted(hero.picks, 'time')}`,
    hero.winRate !== null && `${zh ? '胜率' : 'win rate'} ${pct(hero.winRate)}${rough ? small : ''}`,
    more !== null && `${zh ? sortName(sort, false, true) : sortNoun(sort, false)} ${told(more, sort)}${few ? small : ''}`,
  ].filter(Boolean).join(zh ? '，' : ', ');

  return (
    <li>
      <Link className="xst-row xst-hero" to={{ search: to }} state={from} data-id={hero.heroId} data-on={on || undefined} aria-label={label}>
        <HeroTile id={hero.heroId} name={hero.name} />
        <strong>{shortName(hero.name)}</strong>
        {isCount(sort) ? <Squares n={value ?? 0} unit={unit} /> : <Track value={value} average={average} line={line} few={few} />}
        <span className="xst-n xst-picks">{say(hero.picks)}</span>
        <span className="xst-n xst-rate" data-few={(rough && hero.winRate !== null) || undefined}>{hero.winRate === null ? '—' : pct(hero.winRate)}</span>
        {sort !== 'picks' && sort !== 'winRate' && <span className="xst-n xst-more">{more === null ? '—' : told(more, sort)}</span>}
      </Link>
    </li>
  );
});

const PairRow = memo(function PairRow({ pair, unit, at }: { pair: Pair; unit: number; at: Now['at'] }) {
  const zh = useZh();
  const both = [{ id: pair.heroA, name: pair.nameA }, { id: pair.heroB, name: pair.nameB }];
  return (
    <li className="xst-row xst-pair">
      {both.map(({ id, name }) => (
        <Link key={id} className="xst-one" to={{ search: at({ tab: 'heroes', hero: id }) }}>
          <HeroTile id={id} name={name} />
          <strong>{shortName(name)}</strong>
        </Link>
      ))}
      <Squares n={pair.matches} unit={unit} />
      <span className="xst-n xst-picks">{say(pair.matches)}<span className="xs-sr">{zh ? ' 局' : ' matches'}</span></span>
      <span className="xst-n xst-rate">{pct(pair.winRate)}</span>
    </li>
  );
});

/** 极限魔法学院（及后续开放的极限合作地图）详细数据专题页。 */
export function Extreme({ now, box }: { now: Now; box: RefObject<HTMLElement | null> }) {
  const zh = useZh();
  const { view, wire, stats, known, go, at } = now;
  const { overview, heroes, synergies, chips, dailyTrend, mutators } = stats;
  const { back, leave } = useWent();
  const most = useMost(44, 24, 12);
  const { at: pointed, hear, cross } = usePointed(box, back);

  const arenaId = view.map || EXTREME_DEFAULT_MAP;
  const mapRow = useMemo(
    () => (known?.mapDifficultyMatrix ?? known?.maps ?? stats.maps).find((m) => m.arenaId === arenaId),
    [known, stats.maps, arenaId],
  );
  const placeName = mapRow ? mapName(mapRow.name) : arenaId === EXTREME_ACADEMY_MAP_ID ? (zh ? '魔法学院' : 'Magic Academy') : zh ? `地图 #${arenaId}` : `Map #${arenaId}`;
  const activeMutator = wire.mutator ?? 0;
  const activeMutatorStat = useMemo(
    () => (activeMutator ? mutators?.find((m) => m.mutatorId === activeMutator) : undefined),
    [mutators, activeMutator],
  );

  const sort = EXTREME_SORTS.includes(view.sort) ? view.sort : 'picks';
  const up = view.up;
  const floor = overview.recommendedMinMatches;
  const rows = useMemo(() => ranked(heroes, sort, up, floor), [heroes, sort, up, floor]);
  const { drawn, of } = useMemo(() => {
    const { of: cells, ...scale } = scaleOf(rows, sort, overview, most);
    return { drawn: { sort, ...scale }, of: cells };
  }, [rows, sort, overview, most]);

  const cut = drawn.empty ? -1 : rows.findIndex(({ few }) => few);
  const on = (rows.find(({ hero }) => String(hero.heroId) === pointed) ?? rows[0])?.hero;
  const order = (one: Sort) => go(sort === one ? { up: !up } : { sort: one });
  const from = useMemo<FromList>(() => ({ search: at({}) }), [at]);

  const { list: heroList, count: heroCount, guard: heroGuard, button: heroMore } = useFold(
    'extreme-heroes',
    rows.length,
    16,
    zh ? `查看全部 ${rows.length} 个角色` : `Show all ${rows.length} characters`,
  );

  const coreMutatorIds = useMemo(
    () => poolMutatorsFor(arenaId, 'extreme').filter((m) => m.core).map((m) => m.id),
    [arenaId],
  );

  const topPairs = useMemo(() => byPair(synergies, false).slice(0, 8), [synergies]);
  const pairTop = Math.max(1, ...topPairs.map((p) => p.matches));
  const pairUnit = unitOf(pairTop, useMost(24, 14, 10));

  const lines: [string, string] = useMemo(() => {
    if (!overview.uniqueMatches) {
      return activeMutator
        ? [zh ? `极限${placeName} · ${mutatorName(activeMutator, true)}，` : `Extreme ${placeName} · ${mutatorName(activeMutator, false)},`, zh ? '暂无收录对局。' : 'no matches recorded yet.']
        : [zh ? `极限${placeName}，` : `Extreme ${placeName},`, zh ? '这些条件下尚未收录对局。' : 'no matches recorded with these filters.'];
    }
    if (activeMutator) {
      return zh
        ? [`${mutatorName(activeMutator, true)}下，`, `极限${placeName}胜率 ${pct(overview.overallWinRate)}。`]
        : [`With ${mutatorName(activeMutator, false)},`, `Extreme ${placeName} wins ${pct(overview.overallWinRate)}.`];
    }
    return zh
      ? [`极限${placeName} ${say(overview.uniqueMatches)} 局，`, `通关率 ${pct(overview.overallWinRate)}。`]
      : [`${matchesOf(overview.uniqueMatches)} in Extreme ${placeName},`, `${pct(overview.overallWinRate)} cleared.`];
  }, [overview.uniqueMatches, overview.overallWinRate, placeName, activeMutator, zh]);

  const lead = useMemo(() => {
    if (!overview.uniqueMatches) return undefined;
    const bits = [
      overview.avgTurns !== null && (zh
        ? `平均打 ${mean(overview.avgTurns)} 轮${arenaId === EXTREME_ACADEMY_MAP_ID ? `（上限 ${EXTREME_ACADEMY_TURN_LIMIT} 轮）` : ''}`
        : `${mean(overview.avgTurns)} rounds on average${arenaId === EXTREME_ACADEMY_MAP_ID ? ` (limit ${EXTREME_ACADEMY_TURN_LIMIT})` : ''}`),
      overview.avgDeaths !== null && (zh ? `每人平均被击倒 ${mean(overview.avgDeaths)} 次` : `${mean(overview.avgDeaths)} downs per player`),
      overview.overallGiveUpRate > 0 && (zh ? `中途离开 ${pct(overview.overallGiveUpRate)}` : `${pct(overview.overallGiveUpRate)} left early`),
    ].filter(Boolean);
    return bits.length ? `${bits.join(zh ? '，' : ', ')}${zh ? '。' : '.'}` : undefined;
  }, [overview, arenaId, zh]);

  const sideContent = (
    <>
      <Flip id={String(arenaId)}><PlaceBig id={arenaId} name={placeName} /></Flip>
      <div className="xst-ex-badge">
        <LevelTile level="extreme" />
        <h3 className="xs-serif">{zh ? `极限 · ${placeName}` : `Extreme · ${placeName}`}</h3>
      </div>
      {overview.uniqueMatches > 0 ? (
        <p>
          <Clauses text={zh
            ? `已收录 ${say(overview.uniqueMatches)} 局（含 ${say(overview.deepSampleMatches)} 局完整回放${overview.mutatorSampleMatches ? `、${say(overview.mutatorSampleMatches)} 局已解析畸变` : ''}）。`
            : `${matchesOf(overview.uniqueMatches)} recorded (${say(overview.deepSampleMatches)} full replays${overview.mutatorSampleMatches ? `, ${say(overview.mutatorSampleMatches)} with mutators` : ''}).`}
          />
        </p>
      ) : (
        <p>{zh ? '极限难度限时开放，切换时间范围或地图可查看历史数据。' : 'Extreme difficulty opens seasonally. Adjust time or map filters to browse past runs.'}</p>
      )}
      {coreMutatorIds.length > 0 && (
        <>
          <h4>{zh ? '极限核心畸变' : 'Extreme core mutators'}</h4>
          <MutatorStrip
            ids={coreMutatorIds}
            activeId={activeMutator}
            onSelect={(id) => go({ mutator: activeMutator === id ? 0 : id })}
          />
        </>
      )}
      {overview.slotTotals.length > 0 && (
        <>
          <h4>{zh ? '各号位胜率' : 'Win rate by seat'}</h4>
          <ul className="xst-ex-seats">
            {overview.slotTotals.map(({ slot, picks, winRate }) => (
              <li key={slot}>
                <span>{seatName(String(slot) as '0', zh)}</span>
                <b>{winRate === null ? '—' : pct(winRate)}</b>
                <small>{zh ? `${say(picks)} 次` : say(picks)}</small>
              </li>
            ))}
          </ul>
        </>
      )}
    </>
  );

  const variants = overview.mapDifficultyVariants?.filter((v) => v.matches > 0) ?? [];

  return (
    <Frame
      now={now}
      hold={[1700, 2100]}
      lines={lines}
      lead={lead}
      notes={notesOf('extreme', stats, wire, zh)}
      foot={rows.length > 0 ? <PosterButton now={now} rows={rows} /> : undefined}
      top={sideContent}
      side={sideContent}
      below={(
        <>
          <MutatorShelf
            mutators={mutators}
            sampleMatches={overview.mutatorSampleMatches ?? 0}
            arenaId={arenaId}
            difficulty="extreme"
            activeId={activeMutator}
            onPick={(id) => go({ mutator: id })}
            at={at}
          />
          {dailyTrend.length > 0 && <City days={dailyTrend} wire={wire} mixed={false} />}
          {topPairs.length > 0 && (
            <section className="xst-sec" onClickCapture={leave}>
              <header>
                <h2 className="xs-serif">{zh ? '极限热门组合' : 'Top Extreme pairs'}</h2>
                <Link className="xs-btn xs-btn--quiet" to={{ search: at({ tab: 'synergy', level: 'extreme', map: arenaId, mutator: activeMutator }) }}>
                  {zh ? '查看全部组合' : 'All pairs'}
                </Link>
              </header>
              <div className="xst-list" style={{ '--of': Math.ceil(pairTop / pairUnit) } as CSSProperties}>
                <div className="xst-row xst-pair xst-head" aria-hidden="true">
                  <span className="xst-name">{zh ? '两个角色' : 'Two characters'}</span>
                  <Key>{zh ? `一格是 ${say(pairUnit)} 局` : `One square is ${matchesOf(pairUnit)}`}</Key>
                  <span className="xst-n xst-picks">{zh ? '局数' : 'Matches'}</span>
                  <span className="xst-n xst-rate">{zh ? '胜率' : 'Won'}</span>
                </div>
                <ul>{topPairs.map((pair) => <PairRow key={`${pair.heroA}-${pair.heroB}`} pair={pair} unit={pairUnit} at={at} />)}</ul>
              </div>
            </section>
          )}
          {chips.length > 0 && <ChipShelf chips={chips} />}
        </>
      )}
    >
      {activeMutator > 0 && (
        <ActiveMutatorBanner
          mutatorId={activeMutator}
          stat={activeMutatorStat}
          onClear={() => go({ mutator: 0 })}
        />
      )}

      {overview.uniqueMatches > 0 && (
        <section className="xst-ex-kpis" aria-label={zh ? '极限关键指标' : 'Extreme key metrics'}>
          <div>
            <span>{zh ? '通关率' : 'Clear rate'}</span>
            <strong className="xs-serif">{pct(overview.overallWinRate)}</strong>
            <small>{zh ? `${say(overview.uniqueMatches)} 局去重样本` : matchesOf(overview.uniqueMatches)}</small>
          </div>
          <div>
            <span>{zh ? '平均轮数' : 'Avg rounds'}</span>
            <strong className="xs-serif">{overview.avgTurns === null ? '—' : mean(overview.avgTurns)}</strong>
            <small>
              {arenaId === EXTREME_ACADEMY_MAP_ID
                ? (zh ? `进度上限 ${EXTREME_ACADEMY_TURN_LIMIT} 轮` : `Limit ${EXTREME_ACADEMY_TURN_LIMIT} rounds`)
                : (zh ? `${say(overview.deepSampleMatches)} 局完整回放` : `${say(overview.deepSampleMatches)} replays`)}
            </small>
          </div>
          <div>
            <span>{zh ? '平均输出 / 治疗' : 'Damage / Healing'}</span>
            <strong className="xs-serif">
              {overview.avgDamage == null ? '—' : mean(overview.avgDamage)}
              {overview.avgHealing != null && <> / {mean(overview.avgHealing)}</>}
            </strong>
            <small>{overview.avgKills != null ? (zh ? `均击倒 ${mean(overview.avgKills)}` : `${mean(overview.avgKills)} KOs`) : (zh ? '每人每局平均' : 'Per player avg')}</small>
          </div>
          <div>
            <span>{zh ? '均倒 / 中途离开' : 'Downs / Left early'}</span>
            <strong className="xs-serif">
              {overview.avgDeaths === null ? '—' : mean(overview.avgDeaths)}
              {' / '}
              {pct(overview.overallGiveUpRate)}
            </strong>
            <small>{overview.avgTransfer !== null ? (zh ? `均转账 ${mean(overview.avgTransfer)} 星币` : `${mean(overview.avgTransfer)} coins sent`) : (zh ? '按人次统计' : 'Per player')}</small>
          </div>
        </section>
      )}

      {variants.length > 0 && (
        <section className="xst-ex-variants" aria-label={zh ? '地图路线分支' : 'Map route variants'}>
          <h2 className="xs-serif">{zh ? '地图配置分支' : 'Map variants'}</h2>
          <ul>
            {variants.map((v) => (
              <li key={v.mapDifficultyId}>
                <strong>{variantName(v.mapDifficultyId, zh)}</strong>
                <span className="xst-n">{zh ? `${say(v.matches)} 局` : matchesOf(v.matches)}</span>
                <span className="xst-n">{v.winRate === null ? '—' : (zh ? `胜率 ${pct(v.winRate)}` : `${pct(v.winRate)} won`)}</span>
                {v.avgTurns !== null && <span className="xst-n">{zh ? `均 ${mean(v.avgTurns)} 轮` : `${mean(v.avgTurns)} rds`}</span>}
                {v.avgDeaths !== null && <span className="xst-n">{zh ? `均倒 ${mean(v.avgDeaths)}` : `${mean(v.avgDeaths)} downs`}</span>}
              </li>
            ))}
          </ul>
        </section>
      )}

      {rows.length > 0 && (
        <section className="xst-sec xst-ex-heroes" onClickCapture={heroGuard}>
          <header>
            <h2 className="xs-serif">{zh ? '极限角色表现' : 'Character performance'}</h2>
            <Link className="xs-btn xs-btn--quiet" to={{ search: at({ tab: 'heroes', level: 'extreme', map: arenaId, mutator: activeMutator }) }}>
              {zh ? '在角色总表展开' : 'Open full table'}
            </Link>
          </header>
          <div className="xst-list" data-sort={sort} style={{ '--of': of } as CSSProperties} {...hear} onKeyDown={(event) => cross(event, on && String(on.heroId))} onClickCapture={leave}>
            <div className="xst-row xst-hero xst-head">
              <Pick label={zh ? '排序方式' : 'Sort by'} value={sort} onChange={(next) => go({ sort: next as Sort })}>
                {EXTREME_SORTS.map((one) => (
                  <option key={one} value={one}>{zh ? `按${sortName(one, false, true)}排` : `By ${sortNoun(one, false)}`}</option>
                ))}
              </Pick>
              {isCount(sort)
                ? <Key>{zh ? `一格是 ${say(drawn.unit)} 次出场` : `One square is ${counted(drawn.unit, 'pick')}`}</Key>
                : drawn.empty ? <span className="xst-axis" /> : <Axis average={drawn.average} line={drawn.line} told={(value) => told(value, sort)} />}
              <Order className="xst-picks" on={sort === 'picks'} up={up} onPick={() => order('picks')}>{zh ? '出场' : 'Picks'}</Order>
              <Order className="xst-rate" on={sort === 'winRate'} up={up} onPick={() => order('winRate')}>{zh ? '胜率' : 'Won'}</Order>
              {sort !== 'picks' && sort !== 'winRate' && <Order className="xst-more" on up={up} onPick={() => order(sort)}>{sortName(sort, false, zh)}</Order>}
            </div>
            <ul ref={heroList}>
              {rows.slice(0, heroCount).map(({ hero, few, rough }, i) => (
                <Fragment key={hero.heroId}>
                  {i === cut && <li className="xst-part">{cutSaid(sort, floor, zh)}</li>}
                  <HeroRow
                    hero={hero}
                    few={few}
                    rough={rough}
                    sort={sort}
                    unit={drawn.unit}
                    line={drawn.line}
                    average={drawn.average}
                    on={hero === on}
                    to={at({ tab: 'heroes', hero: hero.heroId, level: 'extreme', map: arenaId, mutator: activeMutator })}
                    from={from}
                  />
                </Fragment>
              ))}
            </ul>
          </div>
          {heroMore}
        </section>
      )}
    </Frame>
  );
}
