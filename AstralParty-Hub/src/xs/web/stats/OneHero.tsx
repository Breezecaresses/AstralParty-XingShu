import { useMemo, type CSSProperties } from 'react';
import { Link, useLocation } from 'react-router-dom';
import { Mark } from '../../launcher/Glyph';
import { Clauses } from '../Clauses';
import { HeroBig, HeroTile } from '../figures/Hero';
import { useBackTo } from '../mod/came';
import { Flip } from '../mods/Rows';
import { Pick } from '../Pick';
import { useZh } from '../shell';
import { isPlain } from '../twice';
import { ChipCard } from './Chips';
import { ActiveMutatorBanner } from './Mutators';
import type { Level, Mode, View } from './address';
import { careerSaid, counted, HARD_FIRST, heroSaid, heroTitle, isFight, levelName, matchesOf, matesOf, mean, MOST_PAIRS, nicknames, notesOf, pct, placeOf, say, SEAT_LINES, seatName, seatPercents, seatsOf, shade, shortName, unitOf, type Fact } from './facts';
import { Frame, type Now } from './Frame';
import type { FromList } from './Heroes';
import { Key, LevelTile, Squares, useMost } from './parts';
import type { Hero } from './types';

/** 名字和“我的战绩”里单局结算的一样。 */
const FACTS: readonly { key: Fact; zh: string; en: string }[] = [
  { key: 'avgDamage', zh: '输出伤害', en: 'Damage' },
  { key: 'avgMaxHit', zh: '单次最高', en: 'Best hit' },
  { key: 'avgKills', zh: '击倒', en: 'Knockouts' },
  { key: 'avgTaken', zh: '承受伤害', en: 'Damage taken' },
  { key: 'avgHealing', zh: '治疗评分', en: 'Healing' },
  { key: 'avgDeaths', zh: '被击倒', en: 'Downed' },
  { key: 'avgTransfer', zh: '转出星币', en: 'Coins sent' },
  { key: 'avgGold', zh: '结算时的星币', en: 'Coins at the end' },
  { key: 'avgMovement', zh: '移动步数', en: 'Steps' },
  { key: 'avgDiceSix', zh: '投出 6 点', en: 'Sixes' },
  { key: 'avgTurns', zh: '平均轮数', en: 'Rounds' },
  { key: 'avgAttack', zh: '攻击力', en: 'Attack' },
  { key: 'avgDefense', zh: '防御力', en: 'Defense' },
  { key: 'avgMaxHp', zh: '生命值上限', en: 'Max health' },
];

/** 平均每局的十三项，和其他角色比。一条细线是一个角色，粗的是这一个。 */
function Compared({ hero, heroes, floor }: { hero: Hero; heroes: readonly Hero[]; floor: number }) {
  const zh = useZh();
  const rows = useMemo(() => FACTS.flatMap((fact) => {
    const found = placeOf(heroes, hero, fact.key, floor);
    if (!found) return [];
    const value = hero[fact.key] as number;
    const [low, high] = [Math.min(value, ...found.all), Math.max(value, ...found.all)];
    return [{ ...fact, ...found, value, spot: (one: number) => ((one - low) / (high - low || 1)) * 100 }];
  }), [hero, heroes, floor]);
  if (!rows.length) return null;
  return (
    <section className="xst-sec">
      <h2 className="xs-serif">{zh ? '每局平均，和其他角色比' : 'Per match, next to the others'}</h2>
      <p className="xst-key xst-key--ticks">
        <span><i data-tick="" aria-hidden="true" />{zh ? '一条细线是一个角色' : 'Each thin line is a character'}</span>
        <span><i data-me="" aria-hidden="true" />{shortName(hero.name)}</span>
        <span>{zh ? '右边是名次，从高到低' : 'Rank, highest first'}</span>
      </p>
      <ul>
        {rows.map(({ key, zh: name, en, value, place, all, spot }) => (
          <li key={key} className="xst-strip">
            <span>{zh ? name : en}</span>
            <b>{mean(value)}</b>
            <span className="xst-ticks" aria-hidden="true">
              {all.map((one, i) => <i key={i} style={{ left: `${spot(one)}%` }} />)}
              <em style={{ left: `${spot(value)}%` }} />
            </span>
            <span className="xst-n">{place ? <>{place}<span aria-hidden="true">/</span><span className="xs-sr">{zh ? ' 名，一共 ' : ' of '}</span>{all.length}</> : all.length < 2 ? '—' : zh ? '样本少' : 'Few'}</span>
          </li>
        ))}
      </ul>
    </section>
  );
}

function Seating({ hero, fight }: { hero: Hero; fight: boolean }) {
  const zh = useZh();
  const seats = seatsOf(hero);
  const percents = seatPercents(seats);
  return (
    <section className="xst-sec">
      <h2 className="xs-serif">{zh ? '常坐号位' : 'Usual seats'}</h2>
      <ul className="xst-seats4 xst-seats4--big">
        {seats.map(({ slot, share, winRate }, i) => (
          <li key={slot} data-heat={shade(share, SEAT_LINES)}>
            <small>{seatName(String(slot) as '0', zh)}</small>
            <b className="xs-serif">{percents[i]}%</b>
            {winRate !== null && <small>{fight ? (zh ? '第一名' : 'First') : zh ? '胜率' : 'Won'} {pct(winRate)}</small>}
          </li>
        ))}
      </ul>
    </section>
  );
}

function Played({ hero, level, mode, go, at }: { hero: Hero; level: Level | 'all'; mode: Mode; go: (change: Partial<View>) => void; at: (change: Partial<View>) => string }) {
  const zh = useZh();
  const most = useMost(26, 16, 12);
  const rows = HARD_FIRST.flatMap((key) => hero.difficultyStats?.filter((row) => row.key === key && row.picks > 0) ?? []);
  if (!rows.length || mode === 'pvp' || mode === 'other') return null;
  const top = Math.max(...rows.map(({ picks }) => picks));
  const unit = unitOf(top, most);
  const listed = rows.reduce((sum, row) => sum + row.picks, 0);
  const unknown = hero.difficultyStats?.find((row) => row.key === 'unknown')?.picks ?? 0;
  const nonCoop = level === 'all' && mode === 'all' ? Math.max(0, hero.picks - listed - unknown) : 0;
  return (
    <section className="xst-sec" style={{ '--of': Math.ceil(top / unit), '--name': zh ? undefined : '88px' } as CSSProperties}>
      <h2 className="xs-serif">{zh ? '各难度出场' : 'Picks by difficulty'}</h2>
      <Key>
        {zh
          ? `一格是 ${say(unit)} 次出场${level !== 'all' ? ` · 当前看${levelName(level, true)}，点击可切换或取消` : ' · 点击任意难度可筛选'}`
          : `One square is ${counted(unit, 'pick')}${level !== 'all' ? ` · viewing ${levelName(level, false)}, click to switch` : ' · click any difficulty to filter'}`}
      </Key>
      <ul>
        {rows.map(({ key, picks, winRate }) => {
          const active = key === level;
          return (
            <li key={key}>
              <button
                type="button"
                className="xst-row xst-lv xst-lv--pick"
                data-on={active || undefined}
                aria-pressed={active}
                onClick={() => go({ level: active ? 'all' : key })}
              >
                <LevelTile level={key} />
                <strong>{levelName(key, zh)}</strong>
                <Squares n={picks} unit={unit} />
                <span className="xst-n">{zh ? `${say(picks)} 次` : say(picks)}</span>
                <span className="xst-n xst-wide-only">{winRate !== null && (zh ? `胜率 ${pct(winRate)}` : `${pct(winRate)} won`)}</span>
              </button>
            </li>
          );
        })}
      </ul>
      {level === 'all' && (unknown > 0 || nonCoop > 0) && (
        <p className="xst-none">
          {zh ? '另有 ' : 'Also: '}
          {unknown > 0 && <Link to={{ search: at({ mode: 'coop', level: 'unknown' }) }}>{zh ? `未记录难度的合作局 ${say(unknown)} 次` : `${counted(unknown, 'co-op pick')} without difficulty`}</Link>}
          {unknown > 0 && nonCoop > 0 && (zh ? '、' : ', ')}
          {nonCoop > 0 && (zh ? `非合作模式（玩家对战及其他）${say(nonCoop)} 次` : `${counted(nonCoop, 'non-co-op pick')} (PvP & other)`)}
          {zh ? '未列在上方。' : ' not listed above.'}
          {nonCoop > 0 && (
            <>
              {' '}
              <Link to={{ search: at({ mode: 'coop', level: 'all' }) }}>{zh ? '只看合作局' : 'Co-op only'}</Link>
            </>
          )}
        </p>
      )}
    </section>
  );
}

function Mates({ now, hero, from }: { now: Now; hero: Hero; from: FromList | null }) {
  const zh = useZh();
  const { stats: { synergies, overview }, wire, at } = now;
  const mates = matesOf(synergies, hero.heroId).slice(0, 5);
  const fight = isFight(wire, overview);
  if (!mates.length) return null;
  return (
    <section className="xst-sec">
      <h2 className="xs-serif">{zh ? '常一起上场' : 'Often played with'}</h2>
      <ul>
        {mates.map(({ id, name, matches, winRate }) => (
          <li key={id}>
            <Link className="xst-row xst-mate" to={{ search: at({ hero: id }) }} state={from}>
              <HeroTile id={id} name={name} />
              <strong>{shortName(name)}</strong>
              <span className="xst-n">{zh ? `${say(matches)} 局` : matchesOf(matches)}</span>
              <span className="xst-n">{!fight && (zh ? `胜率 ${pct(winRate)}` : `${pct(winRate)} won`)}</span>
            </Link>
          </li>
        ))}
      </ul>
      <p className="xst-none">{zh ? `只在局数最多的 ${MOST_PAIRS} 对组合里找。` : `Taken from the ${MOST_PAIRS} pairs with the most matches.`}</p>
    </section>
  );
}

/** 只看一个角色。 */
export function OneHero({ now }: { now: Now }) {
  const zh = useZh();
  const { view, wire, stats, known, go, at } = now;
  const { overview, heroes } = stats;
  const from = useLocation().state as FromList | null;
  const backTo = useBackTo();
  const hero = heroes.find(({ heroId }) => heroId === view.hero);
  const fight = isFight(wire, overview);
  const names = useMemo(() => [...(known?.heroes ?? [])].sort((a, b) => b.picks - a.picks || a.heroId - b.heroId), [known]);
  const list = at({ hero: 0 });
  const called = hero ? nicknames(hero) : [];
  const said = hero && [
    hero.picks > 0 && heroSaid(hero, { average: overview.overallWinRate, fight, slot: 'front' }, zh),
    called.length > 0 && (zh ? `玩家也叫${called.map((name) => `“${name}”`).join('、')}。` : `Players also say ${called.map((name) => `“${name}”`).join(', ')}.`),
  ].filter(Boolean).join(zh ? '' : ' ');

  return (
    <Frame
      now={now}
      hold={[1450, 2550]}
      lines={hero ? heroTitle(hero, zh) : zh ? ['没有找到', '这个角色。'] : ['This character', 'was not found.']}
      lead={said}
      notes={hero ? notesOf('hero', stats, wire, zh, hero) : []}
      first={(
        <>
          <Link
            className="xs-btn xs-btn--quiet xst-back"
            to={{ search: list }}
            onClick={(event) => {
              // 从清单来的、条件没有变过：退回原来那一条，位置和刚才那一行都还在。
              if (!isPlain(event) || from?.list === undefined || from.search !== list) return;
              event.preventDefault();
              backTo(from.list, `/stats${list}`);
            }}
          >
            <Mark name="back" />{zh ? '全部角色' : 'All characters'}
          </Link>
          {names.length > 0 && (
            <Pick boxed label={zh ? '换一个角色' : 'Character'} value={String(view.hero)} onChange={(id) => go({ hero: Number(id) })}>
              {!names.some(({ heroId }) => heroId === view.hero) && <option value={view.hero}>{zh ? '请选择角色' : 'Choose a character'}</option>}
              {names.map(({ heroId, name }) => <option key={heroId} value={heroId}>{name}</option>)}
            </Pick>
          )}
        </>
      )}
      side={hero && (
        <>
          <Flip id={String(hero.heroId)}><HeroBig heroes={[{ id: hero.heroId, name: hero.name }]} /></Flip>
          <h3 className="xs-serif">{hero.name}</h3>
          <p><Clauses text={careerSaid(hero, zh)} /></p>
        </>
      )}
      top={hero && <p><Clauses text={careerSaid(hero, zh)} /></p>}
      below={hero && hero.picks > 0 && (
        <>
          <div className="xst-halves">
            <Compared hero={hero} heroes={heroes} floor={overview.recommendedMinMatches} />
            <div>
              <Played hero={hero} level={wire.difficulty} mode={wire.mode} go={go} at={at} />
              <Mates now={now} hero={hero} from={from} />
            </div>
          </div>
          {hero.topChips.length > 0 && (
            <section className="xst-sec">
              <h2 className="xs-serif">{zh ? '常用筹码' : 'Popular chips'}</h2>
              <ul className="xst-chips">{hero.topChips.map((chip) => <ChipCard key={chip.chipId} chip={chip} />)}</ul>
            </section>
          )}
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
      {hero && hero.picks > 0 && <Seating hero={hero} fight={fight} />}
    </Frame>
  );
}
