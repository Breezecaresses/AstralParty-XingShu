import { useEffect, useRef, type ReactNode } from 'react';
import { handFocus } from '../focus';
import { Pick } from '../Pick';
import { useZh } from '../shell';
import { SMALL, useMedia } from '../useMedia';
import { mapHasMutators, mutatorName, poolMutatorsFor } from '../figures/mutators';
import { DEFAULT_MODE, EXTREME_DEFAULT_MAP, filtersOf, LEVELS, type Level, type Mode, type Slot, type View } from './address';
import { levelName, mapChoices, mapName, monthChoices, monthName, say, seatName } from './facts';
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

/** 地图的下拉框里有哪些：只列有那种对局的。极限页优先列已收录极限对局的地图（并保留魔法学院）。地址里写着、清单里没有的也放进去，不然下拉框选不中。 */
function mapsFor(known: Stats | undefined, { tab, mode, level, map }: Pick<View, 'tab' | 'mode' | 'level' | 'map'>, zh: boolean) {
  if (!known) return map ? [{ id: map, name: map === EXTREME_DEFAULT_MAP ? (zh ? '魔法学院' : 'Magic Academy') : zh ? '选中的地图' : 'Selected map' }] : [];
  const all = known.mapDifficultyMatrix ?? known.maps;
  if (tab === 'extreme') {
    const extremeMaps = all
      .filter((one) => (one.difficultyBreakdown?.extreme ?? 0) > 0 || one.arenaId === EXTREME_DEFAULT_MAP || one.arenaId === map)
      .sort((a, b) => (b.difficultyBreakdown?.extreme ?? 0) - (a.difficultyBreakdown?.extreme ?? 0) || a.arenaId - b.arenaId)
      .map(({ arenaId, name }) => ({ id: arenaId, name: mapName(name) }));
    if (!extremeMaps.some(({ id }) => id === EXTREME_DEFAULT_MAP)) {
      extremeMaps.unshift({ id: EXTREME_DEFAULT_MAP, name: zh ? '魔法学院' : 'Magic Academy' });
    }
    return extremeMaps;
  }
  const list = mapChoices({ maps: all.filter((one) => played(one, mode)) }, level);
  if (!map || list.some(({ id }) => id === map)) return list;
  const name = all.find(({ arenaId }) => arenaId === map)?.name;
  return [...list, { id: map, name: name ? mapName(name) : zh ? `编号 ${map} 的地图` : `Map ${map}` }];
}

/** 地图畸变下拉选项：优先展示该地图/难度畸变池与当前有样本的词条。 */
function mutatorsFor(known: Stats | undefined, { map, level, mutator }: Pick<View, 'map' | 'level' | 'mutator'>, zh: boolean) {
  const byStat = new Map<number, number>();
  for (const row of known?.mutators ?? []) {
    if (row.matches > 0) byStat.set(row.mutatorId, row.matches);
  }
  const targetMap = map || (level === 'extreme' ? EXTREME_DEFAULT_MAP : 0);
  const pool = targetMap ? poolMutatorsFor(targetMap, level === 'all' ? 'all' : level) : [];
  const ids: number[] = [];
  const seen = new Set<number>();
  for (const meta of pool) {
    seen.add(meta.id);
    ids.push(meta.id);
  }
  for (const id of byStat.keys()) {
    if (!seen.has(id)) {
      seen.add(id);
      ids.push(id);
    }
  }
  if (mutator > 0 && !seen.has(mutator)) ids.push(mutator);
  return ids.map((id) => {
    const count = byStat.get(id);
    const label = mutatorName(id, zh);
    return {
      id,
      name: count ? `${label} (${say(count)})` : label,
    };
  });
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
  const { tab, mode, level, map, mutator, month, days, slot } = view;
  const isExtreme = tab === 'extreme';
  const months = monthChoices(known?.availableMonths, month);
  const showMutator = use.has('mutator') && mode !== 'pvp' && (
    mutator > 0 || isExtreme || level === 'extreme' || mapHasMutators(map) || (known?.mutators?.length ?? 0) > 0
  );
  const mutatorOptions = showMutator ? mutatorsFor(known, { map, level, mutator }, zh) : [];
  const narrowed = (use.has('mode') && mode !== DEFAULT_MODE)
    || (use.has('level') && level !== 'all')
    || (use.has('map') && (isExtreme ? map !== EXTREME_DEFAULT_MAP : map > 0))
    || (use.has('mutator') && mutator > 0)
    || Boolean(month || days)
    || (use.has('slot') && slot !== 'all');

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
        <Pick boxed label={zh ? '地图' : 'Map'} value={map ? String(map) : ''} onChange={(value) => go({ map: Number(value), ...(mutator > 0 && !mapHasMutators(Number(value)) && { mutator: 0 }) })}>
          {!isExtreme && <option value="">{zh ? '全部地图' : 'All maps'}</option>}
          {mapsFor(known, { tab, map, mode: use.has('mode') ? mode : 'all', level: use.has('level') ? level : 'all' }, zh).map(({ id, name }) => <option key={id} value={id}>{name}</option>)}
        </Pick>
      )}
      {showMutator && mutatorOptions.length > 0 && (
        <Pick boxed label={zh ? '地图畸变' : 'Mutator'} value={mutator ? String(mutator) : ''} onChange={(value) => go({ mutator: Number(value) })}>
          <option value="">{zh ? '全部畸变' : 'All mutators'}</option>
          {mutatorOptions.map(({ id, name }) => <option key={id} value={id}>{name}</option>)}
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
            go({
              ...(isExtreme ? { map: EXTREME_DEFAULT_MAP, mutator: 0 } : { mode: DEFAULT_MODE, level: 'all', map: 0, mutator: 0 }),
              month: '',
              days: 0,
              ...(use.has('slot') && { slot: 'all' }),
            });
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
