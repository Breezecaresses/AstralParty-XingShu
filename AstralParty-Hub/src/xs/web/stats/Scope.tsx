import { useEffect, useRef, type ReactNode } from 'react';
import { handFocus } from '../focus';
import { Pick } from '../Pick';
import { useZh } from '../shell';
import { SMALL, useMedia } from '../useMedia';
import { DEFAULT_MODE, filtersOf, LEVELS, type Level, type Mode, type Slot, type View } from './address';
import { levelName, mapChoices, mapName, monthChoices, monthName, seatName } from './facts';
import type { GameMap, Stats } from './types';

/** 先是四个位子，再是前后两个合起来的。 */
const SEATS: readonly Exclude<Slot, 'all'>[] = ['0', '1', '2', '3', 'front', 'back'];

/** 这张地图上有没有那种对局。旧接口不分的，都当有。 */
const played = ({ coopMatchCount, pvpMatchCount }: GameMap, mode: Mode) => {
  if (mode === 'all') return true;
  if (mode === 'coop') return coopMatchCount !== 0;
  if (mode === 'pvp') return pvpMatchCount !== 0;
  return (coopMatchCount ?? 0) === 0 && (pvpMatchCount ?? 0) === 0;
};

/** 地图的下拉框里有哪些：只列有那种对局的。地址里写着、清单里没有的也放进去，不然下拉框选不中。 */
function mapsFor(known: Stats | undefined, { mode, level, map }: Pick<View, 'mode' | 'level' | 'map'>, zh: boolean) {
  if (!known) return map ? [{ id: map, name: zh ? '选中的地图' : 'Selected map' }] : [];
  const all = known.mapDifficultyMatrix ?? known.maps;
  const list = mapChoices({ maps: all.filter((one) => played(one, mode)) }, level);
  if (!map || list.some(({ id }) => id === map)) return list;
  const name = all.find(({ arenaId }) => arenaId === map)?.name;
  return [...list, { id: map, name: name ? mapName(name) : zh ? `编号 ${map} 的地图` : `Map ${map}` }];
}

/**
 * 一排条件，现在这一格用得上的才放。known 是最近读到的一份：正在读新的时候，也有地图和月份可以选。
 * lead 放在最前面，tail 放在最后面；手机上一排条件是横着滑的，tail 另占一行，不藏在滑出去的地方。
 */
export function Scope({ view, known, go, lead, tail }: { view: View; known?: Stats; go: (change: Partial<View>) => void; lead?: ReactNode; tail?: ReactNode }) {
  const zh = useZh();
  const box = useRef<HTMLDivElement>(null);
  const small = useMedia(SMALL);
  const use = new Set(filtersOf(view));
  const { mode, level, map, month, days, slot } = view;
  const months = monthChoices(known?.availableMonths, month);
  const narrowed = (use.has('mode') && mode !== DEFAULT_MODE) || (use.has('level') && level !== 'all') || (use.has('map') && map > 0) || Boolean(month || days) || (use.has('slot') && slot !== 'all');

  /** 清完以后按钮就没有了，焦点交给它旁边的下拉框。地址要过一会儿才变，等按钮真的没了再交。 */
  const cleared = useRef(false);
  useEffect(() => {
    if (narrowed || !cleared.current) return;
    cleared.current = false;
    const all = box.current?.querySelectorAll('select');
    handFocus(all?.[all.length - 1]);
  }, [narrowed]);

  const setTime = (value: string) => go(/^\d{4}-/u.test(value) ? { month: value } : { month: '', days: Number(value) });
  const setMode = (value: string) => {
    const next = value as Mode;
    const chosen = (known?.mapDifficultyMatrix ?? known?.maps)?.find(({ arenaId }) => arenaId === map);
    // 选中的地图上没有那种对局：留着就什么都看不到了。
    go({ mode: next, ...(chosen && !played(chosen, next) && { map: 0 }) });
  };

  const row = (
    <div ref={box} className="xst-scope" role="group" aria-label={zh ? '看哪些对局' : 'Which matches'}>
      {lead}
      {use.has('mode') && (
        <Pick boxed label={zh ? '模式' : 'Mode'} value={mode} onChange={setMode}>
          <option value="coop">{zh ? '合作局' : 'Co-op'}</option>
          <option value="pvp">{zh ? '玩家对战' : 'Player vs player'}</option>
          <option value="other">{zh ? '其他模式' : 'Other modes'}</option>
          <option value="all">{zh ? '全部模式' : 'All modes'}</option>
        </Pick>
      )}
      {use.has('level') && mode !== 'pvp' && mode !== 'other' && (
        <Pick boxed label={zh ? '难度' : 'Difficulty'} value={level} onChange={(value) => go({ level: value as Level | 'all' })}>
          <option value="all">{zh ? '全部难度' : 'All difficulties'}</option>
          {LEVELS.map((one) => <option key={one} value={one}>{levelName(one, zh)}</option>)}
        </Pick>
      )}
      {use.has('map') && (
        <Pick boxed label={zh ? '地图' : 'Map'} value={map ? String(map) : ''} onChange={(value) => go({ map: Number(value) })}>
          <option value="">{zh ? '全部地图' : 'All maps'}</option>
          {mapsFor(known, { map, mode: use.has('mode') ? mode : 'all', level: use.has('level') ? level : 'all' }, zh).map(({ id, name }) => <option key={id} value={id}>{name}</option>)}
        </Pick>
      )}
      <Pick boxed label={zh ? '时间' : 'Time'} value={month || String(days)} onChange={setTime}>
        <option value="0">{zh ? '全部时间' : 'All time'}</option>
        {[7, 30, 90].map((n) => <option key={n} value={n}>{zh ? `近 ${n} 天` : `Last ${n} days`}</option>)}
        {months.length > 0 && (
          <optgroup label={zh ? '按月份' : 'By month'}>
            {months.map((one) => <option key={one} value={one}>{monthName(one, zh)}</option>)}
          </optgroup>
        )}
      </Pick>
      {use.has('slot') && (
        <Pick boxed label={zh ? '号位' : 'Seat'} value={slot} onChange={(value) => go({ slot: value as Slot })}>
          <option value="all">{zh ? '全部号位' : 'All seats'}</option>
          {SEATS.map((one) => <option key={one} value={one}>{seatName(one, zh)}</option>)}
        </Pick>
      )}
      {narrowed && (
        <button
          type="button"
          className="xs-btn xs-btn--quiet"
          onClick={() => {
            cleared.current = true;
            go({ mode: DEFAULT_MODE, level: 'all', map: 0, month: '', days: 0, ...(use.has('slot') && { slot: 'all' }) });
          }}
        >
          {zh ? '清除筛选' : 'Clear filters'}
        </button>
      )}
      {!small && tail}
    </div>
  );
  return <>{row}{small && tail}</>;
}
