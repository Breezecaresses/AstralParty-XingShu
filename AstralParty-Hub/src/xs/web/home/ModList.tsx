import { memo, useEffect, useMemo, useRef, useState, type MouseEvent, type ReactNode, type RefObject } from 'react';
import { useLocation } from 'react-router-dom';
import { WORKSHOP_CHANNEL_FILTER_OPTIONS } from '../../../shared/workshopClient';
import { Mark } from '../../launcher/Glyph';
import { ModArt } from '../mods/Face';
import { EVERYTHING, formatName, ORDERS, updatedOf, type ModSort } from '../mods/filters';
import { channelName } from '../mods/platforms';
import { Flip, grouped, ModRows, ModTold, Types, usePointed, useStuck, type LookAt } from '../mods/Rows';
import { paintOf } from '../mods/types';
import type { WebMod } from '../mods/webMod';
import { Pick } from '../Pick';
import { useZh } from '../shell';
import type { Asked } from './board/Stage';
import { kept, lookAt } from './kept';
import { listCalendar, listData, type Part } from './listData';
import './list.css';

const look: LookAt = (mod) => lookAt(mod, 'list');

interface ModListProps {
  mods: readonly WebMod[];
  asked: Asked;
  /** 没读到最新的，现在看到的是上次的。 */
  stale: boolean;
  /** 正在重新读。 */
  busy: boolean;
  reload: () => void;
}

/** 完整的清单，和棋盘用同一份筛选：上面换了类别、搜了什么，这里跟着变，反过来也一样。 */
export const ModList = memo(function ModList({ mods, asked, stale, busy, reload }: ModListProps) {
  const zh = useZh();
  const box = useRef<HTMLDivElement>(null);
  const barWatch = useRef<HTMLDivElement>(null);
  const stuck = useStuck(barWatch);
  const { filters, change, hits, found, wider } = asked;
  const { q, category, channel, tag, format, sort } = filters;

  const dated = !q && sort === 'updated';
  const groups = useMemo<Part[]>(() => {
    const shown = hits ? hits.map((k) => mods[k]) : [...mods];
    // 搜到的照对得上的先后排，别的办法都不如它。
    if (q) return [{ name: '', mods: shown }];
    shown.sort((a, b) => ORDERS[sort](a.item, b.item));
    if (sort === 'kind') return grouped(shown, zh);
    if (!dated) return [{ name: '', mods: shown }];
    // 官方模组没有各自的日期：另放一段，说清楚为什么。
    const whole = (mod: WebMod) => mod.official && !updatedOf(mod.item);
    return [
      { name: '', mods: shown.filter((mod) => !whole(mod)) },
      { name: zh ? '官方模组' : 'Official mods', lead: zh ? '官方模组随星枢一起更新，没有各自的日期。' : 'These are updated together with XingShu, so they have no dates of their own.', mods: shown.filter(whole) },
    ].filter((part) => part.mods.length);
  }, [dated, hits, mods, q, sort, zh]);
  const total = hits ? hits.length : mods.length;

  // 退回来的才回到刚才那一行。从顶栏点“模组”新打开的，从最上面看起。
  const { key } = useLocation();
  const [back] = useState(() => {
    const { row } = kept;
    if (row.key && row.key !== key) return '';
    row.key = key;
    return row.id;
  });

  /* -- 有几个按钮按下去自己就没了（“清空搜索”“重新载入”）：焦点交给“全部”，不掉回整页的开头 -- */
  const first = useRef<HTMLButtonElement>(null);
  const pressed = useRef<HTMLElement | null>(null);
  const press = (go: () => void) => (event: MouseEvent<HTMLElement>) => {
    pressed.current = event.currentTarget;
    go();
  };
  useEffect(() => {
    if (!pressed.current || pressed.current.isConnected) return;
    pressed.current = null;
    if (document.activeElement === document.body) first.current?.focus({ preventScroll: true });
  });

  /** 按过一次“重新载入”。再没读到，要说清是又没读到，不是没有反应。 */
  const [tried, setTried] = useState(false);
  useEffect(() => {
    if (!stale) setTried(false);
  }, [stale]);

  const more = ([['tag', tag, tag], ['format', format, formatName(format, zh)]] as const).filter(([, value]) => value);
  const sorts: ReadonlyArray<readonly [ModSort, string]> = [
    ['kind', zh ? '按类别排列' : 'By type'],
    ['updated', zh ? '按更新时间排列' : 'Recently updated'],
    ['downloads', zh ? '按下载次数排列' : 'Most downloaded'],
    ['heat', zh ? '按热度排列' : 'Most popular'],
    // 旧地址里有、界面上不再给出的两种，地址里写了才出现。
    ...(sort === 'created' ? [['created', zh ? '按提交时间排列' : 'Newest'] as const] : []),
    ...(sort === 'size' ? [['size', zh ? '按文件大小排列' : 'Smallest'] as const] : []),
  ];

  return (
    <div ref={box} className="xsw-wrap xsl" onBlur={() => { pressed.current = null; }}>
      <div ref={barWatch} className="xsl-bar-watch" aria-hidden="true" />
      <div className="xsl-bar" data-stuck={stuck || undefined}>
        <Types first={first} value={category} counts={found} onChange={(value) => change({ category: value })} />
        {more.map(([key, , text]) => (
          <button key={key} type="button" className="xsl-only" aria-label={zh ? `不再只看${text}` : `Stop showing only ${text}`} onClick={press(() => change({ [key]: '' }))}>{text}<Mark name="close" /></button>
        ))}
        <Pick label={zh ? '适用的平台' : 'Platform'} value={channel} onChange={(value) => change({ channel: value })}>
          <option value="">{zh ? '全部平台' : 'Any platform'}</option>
          {channel === 'PC' && <option value="PC">{channelName('PC', zh)}</option>}
          {WORKSHOP_CHANNEL_FILTER_OPTIONS.map(({ id }) => <option key={id} value={id}>{channelName(id, zh)}</option>)}
        </Pick>
        {!q && (
          <Pick label={zh ? '排列的先后' : 'Order'} value={sort} onChange={(value) => change({ sort: value as ModSort })}>
            {sorts.map(([id, text]) => <option key={id} value={id}>{text}</option>)}
          </Pick>
        )}
      </div>

      {stale && (
        <p className="xsl-stale" role="status">
          <span>
            {tried && !busy
              ? zh ? '还是没有读到最新的清单，请检查网络后再试。' : 'It still did not load. Check your connection, then try again.'
              : zh ? '没有读到最新的清单，现在显示的是上次的。' : 'The latest list did not load. This is the one from last time.'}
          </span>
          <button type="button" className="xs-btn xs-btn--outline" aria-busy={busy || undefined} onClick={press(() => { if (busy) return; setTried(true); reload(); })}>
            {busy ? (zh ? '正在载入…' : 'Loading…') : zh ? '重新载入' : 'Reload'}
          </button>
        </p>
      )}

      <PointedList box={box} back={back} parts={groups} dated={dated} zh={zh}>
        {q ? (
          <div className="xsl-found">
            <h2 className="xs-serif">{total ? (zh ? `找到 ${total} 个和“${q}”有关的模组` : `${total} ${total === 1 ? 'mod' : 'mods'} for “${q}”`) : zh ? `没有找到“${q}”` : `Nothing for “${q}”`}</h2>
            {wider > 0
              ? <button type="button" className="xs-btn xs-btn--quiet" onClick={press(() => change({ ...EVERYTHING, q }))}>{zh ? '在全部模组里找' : 'Search every mod'}</button>
              : <button type="button" className="xs-btn xs-btn--quiet" onClick={press(() => change({ q: '' }))}>{zh ? '清空搜索' : 'Clear the search'}</button>}
          </div>
        ) : !total ? (
          <div className="xsl-found">
            <h2 className="xs-serif">{zh ? '没有符合条件的模组' : 'No matching mods'}</h2>
            <button type="button" className="xs-btn xs-btn--quiet" onClick={press(() => change(EVERYTHING))}>{zh ? '查看全部模组' : 'See every mod'}</button>
          </div>
        ) : (
          sort !== 'kind' && <h2 className="xs-sr">{zh ? '全部模组' : 'All mods'}</h2>
        )}
      </PointedList>
    </div>
  );
});

// 仅首页各段的内容取决于这几项。作者页、账号页另有审核和收藏状态。
const HomeRows = memo(ModRows);

/** 指向变化只在这里更新，上面的搜索、分类和排序按钮不跟着重画。 */
function PointedList({ box, back, parts, dated, zh, children }: {
  box: RefObject<HTMLDivElement | null>;
  back: string;
  parts: readonly Part[];
  dated: boolean;
  zh: boolean;
  children: ReactNode;
}) {
  const { at, wide, slim, hear, cross } = usePointed(box, back);
  const calendar = dated ? listCalendar() : null;
  const { groups, pointed, last } = useMemo(() => listData(parts, calendar !== null, zh), [parts, calendar, zh]);
  const on = pointed(at);
  const selected = wide ? on?.id ?? '' : back;
  return (
    <div className="xsl-two" onKeyDown={(event) => cross(event, on?.id)}>
      <div {...hear}>
        {children}
        {groups.map(({ part, ids }) => (
          <section key={part.name}>
            {part.name && <h2 className="xs-serif xsl-group">{part.name}</h2>}
            {part.lead && <p className="xsl-lead">{part.lead}</p>}
            <HomeRows mods={part.mods} on={ids.has(selected) ? selected : ''} slim={slim} look={look} last={last} />
          </section>
        ))}
      </div>
      {wide && on && (
        <aside className="xsl-side" aria-label={zh ? '正在看的模组' : 'The mod you are pointing at'}>
          <Flip id={on.id} to={on.to} type={on.cover ? paintOf(on.kind) : undefined}><ModArt mod={on} /></Flip>
          <ModTold mod={on} by={on.author} look={look} />
        </aside>
      )}
    </div>
  );
}
