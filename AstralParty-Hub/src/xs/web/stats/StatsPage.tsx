import { useCallback, useLayoutEffect, useMemo, useRef, useState, type CSSProperties } from 'react';
import { useLocation, useNavigationType, useSearchParams } from 'react-router-dom';
import { useDot } from '../figures/Figure';
import { handFocus, mainSpot } from '../focus';
import { Page } from '../Page';
import { useZh } from '../shell';
import { tell } from '../tell';
import { readView, toView, unseen, wireOf, type Tab, type View } from './address';
import { shortName } from './facts';
import type { Now } from './Frame';
import { Extreme } from './Extreme';
import { Heroes } from './Heroes';
import { Levels } from './Levels';
import { Maps } from './Maps';
import { OneHero } from './OneHero';
import { Pairs } from './Pairs';
import { Seats } from './Seats';
import { StatsWay } from './StatsWay';
import type { Stats } from './types';
import { useStats } from './useStats';
import './stats.css';

const TITLES: Record<Tab, readonly [string, string]> = {
  heroes: ['角色统计', 'Characters'],
  extreme: ['极限魔法学院统计', 'Extreme Magic Academy'],
  overview: ['难度统计', 'Difficulty'],
  maps: ['地图统计', 'Maps'],
  slots: ['号位统计', 'Seats'],
  synergy: ['组合和筹码', 'Pairs and chips'],
};

/** 还没有读到时用的一份：各格照常算，由外框写“正在读取”。 */
const NOTHING: Stats = {
  generatedAt: '',
  cacheTtlSeconds: 0,
  overview: {
    uniqueMatches: 0,
    deepSampleMatches: 0,
    liveRoomsCount: 0,
    chipSamplePlayers: 0,
    overallWinRate: 0,
    overallGiveUpRate: 0,
    avgTurns: null,
    avgDeaths: null,
    avgDamage: null,
    avgTransfer: null,
    avgAttack: null,
    earliestMatchAt: null,
    latestMatchAt: null,
    modeBreakdown: { coop: 0, pvp: 0, other: 0 },
    slotTotals: [],
    recommendedMinMatches: 0,
  },
  heroes: [],
  maps: [],
  chips: [],
  synergies: [],
  dailyTrend: [],
};

/** 全服的对局。看哪一格、哪些条件都写在地址里，以地址为准。 */
export function StatsPage() {
  const zh = useZh();
  const [params, setParams] = useSearchParams();
  const { key, state } = useLocation();
  const how = useNavigationType();
  const box = useRef<HTMLDivElement>(null);
  const speak = useRef(false);
  /** 这一次的地址是 go 换的。 */
  const mine = useRef(false);
  const dot = useDot();

  const view = useMemo(() => readView(params), [params]);
  const wire = useMemo(() => wireOf(view), [view]);
  const spot = `${view.tab}:${view.hero}`;
  const { read, old, busy, trouble, again, known } = useStats(wire, spot);

  // 从一行、一格点进另一格：这里看不见的条件不跟着走。
  const at = useCallback((change: Partial<View>) => toView(params, change.tab && change.tab !== view.tab ? { ...unseen(view), ...change } : change), [params, view]);
  const go = useCallback((change: Partial<View>) => {
    speak.current = true;
    mine.current = true;
    setParams((now) => new URLSearchParams(toView(now, change)), { replace: true, preventScrollReset: true, state });
  }, [setParams, state]);
  const now: Now = { view, wire: read?.wire ?? wire, stats: read?.stats ?? NOTHING, ready: read !== undefined, old, busy, trouble, known, again, go, at, speak };

  const hero = view.hero && known?.heroes.find(({ heroId }) => heroId === view.hero);
  const name = TITLES[view.tab][zh ? 0 : 1];
  const title = !view.hero ? name : hero ? (zh ? `${shortName(hero.name)}的数据` : shortName(hero.name)) : zh ? '一个角色的数据' : 'One character';

  /** 换过格子的，右边的大方块翻一下；刚打开、看一个角色再回来都不翻。 */
  const [seen, setSeen] = useState({ spot, tab: view.tab, turned: false });
  if (seen.spot !== spot) setSeen({ spot, tab: view.tab, turned: seen.tab !== view.tab });

  // 换了地址以后谁来念。换格由外壳念；用 go 换的，数字到了由 Frame 念。
  // 同一格里打开一个角色、退回清单：刚点的那一行已经没有了，把焦点交给正文，念一声现在是什么。
  // 点一个月、浏览器的前进后退换了条件：也请 Frame 念，所以要赶在它前面说好；点过去的已经回到最上面，焦点跟着上来。
  const asked = JSON.stringify(wire);
  const before = useRef({ key, spot, tab: view.tab, asked });
  useLayoutEffect(() => {
    const last = before.current;
    if (last.key === key) return;
    before.current = { key, spot, tab: view.tab, asked };
    const own = mine.current;
    mine.current = false;
    if (own || last.tab !== view.tab) return;
    if (last.spot !== spot) {
      handFocus(mainSpot());
      tell(title);
    } else if (last.asked !== asked) {
      speak.current = true;
      if (how === 'PUSH') handFocus(mainSpot(), box.current);
    }
    // 只看换没换地址。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key]);

  return (
    <Page title={title} className="xst xsl-thick">
      <div ref={box} className="xsw-wrap xsl-two xsl-deck" data-turned={seen.turned || undefined} style={{ '--dot': `${dot}px` } as CSSProperties}>
        <StatsWay on={view.tab} params={params} />
        {view.tab === 'heroes' && !view.hero && <Heroes now={now} box={box} />}
        {view.tab === 'heroes' && view.hero > 0 && <OneHero now={now} />}
        {view.tab === 'extreme' && <Extreme now={now} box={box} />}
        {view.tab === 'overview' && <Levels now={now} box={box} />}
        {view.tab === 'maps' && <Maps now={now} box={box} />}
        {view.tab === 'slots' && <Seats now={now} box={box} />}
        {view.tab === 'synergy' && <Pairs now={now} box={box} />}
      </div>
    </Page>
  );
}
