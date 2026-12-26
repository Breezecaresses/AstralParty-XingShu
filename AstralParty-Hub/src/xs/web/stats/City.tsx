import { memo, useMemo, useState, type CSSProperties, type KeyboardEvent, type PointerEvent, type SyntheticEvent } from 'react';
import { Clauses } from '../Clauses';
import { Once } from '../Once';
import { useZh } from '../shell';
import { SMALL, useMedia } from '../useMedia';
import type { Wire } from './address';
import { cityOf, cityTitle, dateAt, dayName, daysOf, isRated, LAYERS, layersOf, levelName, matchesOf, noneName, pct, say, ticksOf, towerOf, type Layer } from './facts';
import type { Day } from './types';

/** 多于这么多天的，楼和楼挨得近一些，不然一座只剩几个点宽。 */
const MANY = 62;

function countSaid({ matches, winRate, difficulties }: Day, mixed: boolean, zh: boolean) {
  if (!matches) return zh ? '没有收录对局' : 'no matches';
  const rate = winRate === null || !isRated(difficulties, mixed) ? '' : zh ? `，胜率 ${pct(winRate)}` : `, win rate ${pct(winRate)}`;
  return `${zh ? `打了 ${say(matches)} 局` : matchesOf(matches)}${rate}`;
}

/** 一天一座楼，一格是几局，一种难度一种颜色。 */
const Tower = memo(function Tower({ day, mixed, unit, on }: { day: Day; mixed: boolean; unit: number; on: boolean }) {
  const zh = useZh();
  return (
    <button type="button" data-day={day.date} aria-pressed={on} tabIndex={on ? 0 : -1} aria-label={`${dayName(day.date, zh)}${zh ? '，' : ', '}${countSaid(day, mixed, zh)}`}>
      {towerOf(day, unit).map((layer, i) => <i key={i} data-level={layer} />)}
    </button>
  );
});

const dayOf = ({ target }: SyntheticEvent) => (target instanceof Element ? target.closest<HTMLElement>('[data-day]')?.dataset.day : undefined);

/** 手指按下以后，后面的动静都算在按下的那一座上：放开它，横着滑到哪一座才知道是哪一座。 */
const letGo = ({ target, pointerId }: PointerEvent) => {
  if (target instanceof Element && target.hasPointerCapture(pointerId)) target.releasePointerCapture(pointerId);
};

const KEYS: Record<string, (i: number, last: number) => number> = {
  ArrowLeft: (i) => i - 1,
  ArrowRight: (i) => i + 1,
  Home: () => 0,
  End: (_, last) => last,
};

/**
 * 每天打了多少局。指着哪一座，下面就写那一天。over 是上面的表里正指着的那种难度，楼也只亮它。
 * mixed 是这些对局里有玩家对战：只有玩家对战的日子不写胜率。
 */
export const City = memo(function City({ days, wire, mixed, over }: { days: readonly Day[]; wire: Pick<Wire, 'days' | 'month'>; mixed: boolean; over?: Layer }) {
  const zh = useZh();
  const small = useMedia(SMALL);
  const shown = useMemo(() => daysOf(days, wire.days), [days, wire.days]);
  const { wide, unit, rows } = useMemo(() => cityOf(shown, small), [shown, small]);
  const layers = useMemo(() => {
    const all = shown.map(layersOf);
    return LAYERS.filter((layer) => all.some((day) => day[layer] > 0)).map((layer) => ({ layer, name: layer === 'none' ? noneName(shown, zh) : levelName(layer, zh) }));
  }, [shown, zh]);
  const [only, setOnly] = useState<Layer>();
  const [at, setAt] = useState<string>();
  if (!shown.length) return null;

  const last = shown.length - 1;
  // 今天还没有过完，先说昨天。
  const plain = last > 0 && shown[last].date === dateAt(Date.now() / 1000) ? last - 1 : last;
  const day = shown.find(({ date }) => date === at) ?? shown[plain];
  const lit = [only, over].find((one) => layers.some(({ layer }) => layer === one));
  const point = (event: SyntheticEvent) => {
    const date = dayOf(event);
    if (date) setAt(date);
  };
  const keys = (event: KeyboardEvent<HTMLDivElement>) => {
    const step = KEYS[event.key];
    const i = shown.findIndex(({ date }) => date === dayOf(event));
    if (!step || i < 0 || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
    event.preventDefault();
    const next = shown[Math.min(last, Math.max(0, step(i, last)))];
    event.currentTarget.querySelector<HTMLElement>(`[data-day="${next.date}"]`)?.focus();
  };
  const parts = layersOf(day);

  return (
    <section className="xst-city" data-only={lit} style={{ '--days': shown.length, '--wide': wide, '--rows': rows, '--gap': shown.length > MANY ? '2px' : undefined } as CSSProperties}>
      <header>
        <h2 className="xs-serif"><Clauses text={cityTitle(shown, wire, zh)} /></h2>
        <div className="xst-legend" role="group" aria-label={zh ? '只看一种难度' : 'Show one difficulty'}>
          {layers.map(({ layer, name }) => (
            <Once key={layer} aria-pressed={only === layer} onPick={() => setOnly(only === layer ? undefined : layer)}><i data-level={layer} aria-hidden="true" />{name}</Once>
          ))}
          <span>{zh ? `一格是 ${say(unit)} 局` : `One square is ${matchesOf(unit)}`}</span>
        </div>
      </header>
      <div className="xst-street">
        <div className="xst-towers" role="group" aria-label={cityTitle(shown, wire, zh)} onPointerDown={letGo} onPointerOver={point} onFocus={point} onClick={point} onKeyDown={keys}>
          {shown.map((one) => <Tower key={one.date} day={one} mixed={mixed} unit={unit} on={one === day} />)}
        </div>
        <div className="xst-dates" aria-hidden="true">{ticksOf(shown, zh, small).map((name, i) => <span key={shown[i].date}>{name}</span>)}</div>
      </div>
      <p className="xst-tell">
        <b>{dayName(day.date, zh)}</b>
        <span>{countSaid(day, mixed, zh)}</span>
        {day.matches > 0 && layers.map(({ layer, name }) => <span key={layer} className="xst-layer" data-off={(lit && lit !== layer) || undefined}><i data-level={layer} aria-hidden="true" />{name} {say(parts[layer])}</span>)}
      </p>
    </section>
  );
});
