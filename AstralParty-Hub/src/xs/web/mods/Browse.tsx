import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { Lens } from '../shapes';
import { useZh } from '../shell';
import { useSettled } from '../useSettled';
import { useRise } from '../useRise';
import { useStay } from '../useStay';
import { countTypes, ofType } from './filters';
import { grouped, ModRows, Types, useStuck, type LookAt, type StateOf } from './Rows';
import { findAll } from './search';
import { TYPES } from './types';
import { useFilters } from './useFilters';
import type { WebMod } from './webMod';

/** 某一个人的一份清单：作者发布的、我的、我收藏的。多了才分组、才给筛选和搜索，少的一眼就看完了。 */
export const MANY = 12;

export interface Group {
  name: string;
  mods: readonly WebMod[];
  /** 名字下面的一句说明。 */
  lead?: ReactNode;
  /** 先只列这么多个，其余点开看。 */
  few?: number;
}

/** 怎么分组。每次都要是同一个函数。 */
export type Split = (mods: readonly WebMod[], many: boolean) => Group[];

/** split 是平时怎么分组，found 是搜到的怎么分：不写就不分，照对得上的先后排。typed：能不能按类别筛选。收藏那一页放的是收藏夹，不再筛类别。 */
export function useBrowse(mods: readonly WebMod[], { split, found, typed = true }: { split?: Split; found?: Split; typed?: boolean } = {}) {
  const zh = useZh();
  const [{ q, category: asked }, change] = useFilters();
  const category = typed ? asked : '';
  const many = mods.length > MANY;
  const counts = useMemo(() => countTypes(mods), [mods]);
  const matched = useMemo(() => (many && q ? findAll(mods, q).map(({ item }) => item) : mods), [many, mods, q]);
  const shown = useMemo(() => (many && category ? ofType(matched, category) : matched), [category, many, matched]);
  const groups = useMemo<Group[]>(() => {
    if (many && q) return found ? found(shown, many) : [{ name: '', mods: shown }];
    if (split) return split(shown, many);
    return many ? grouped(shown, zh) : [{ name: '', mods: shown }];
  }, [found, many, q, shown, split, zh]);
  return {
    many,
    q: many ? q : '',
    category: many ? category : '',
    change,
    types: useMemo(() => TYPES.filter((type) => counts[type.id]), [counts]),
    /** 筛选按钮上写的个数：点下去就是看到的个数。 */
    counts: useMemo(() => (many && q ? countTypes(matched) : counts), [counts, many, matched, q]),
    /** 现在列出来的。 */
    shown,
    groups,
  };
}

function Section({ group, on, slim, look, state }: { group: Group; on: string; slim: boolean; look: LookAt; state?: StateOf }) {
  const zh = useZh();
  const { name, mods, lead, few = 0 } = group;
  // 看完介绍回来，刚看过的那一个在收起来的里面：直接展开。
  const [all, setAll] = useState(() => few > 0 && mods.findIndex(({ id }) => id === on) >= few);
  const box = useRef<HTMLElement>(null);
  // 用键盘展开的，焦点到新出来的第一行：它们排在按钮前面，不然要倒着找回去。
  const jump = useRef(false);
  const { ref, stay } = useStay<HTMLButtonElement>();
  useEffect(() => {
    if (!all || !jump.current) return;
    jump.current = false;
    box.current?.querySelectorAll<HTMLElement>('.xsl-row')[few]?.focus();
  }, [all, few]);
  const some = few && !all && mods.length > few ? mods.slice(0, few) : mods;
  return (
    <section ref={box}>
      {name && <h3 className="xs-serif xsl-group">{name}</h3>}
      {lead && <p className="xsl-lead">{lead}</p>}
      <ModRows mods={some} on={on} slim={slim} look={look} state={state} />
      {few > 0 && mods.length > few && (
        <button ref={ref} type="button" className="xs-btn xs-btn--quiet xsl-more" aria-expanded={all} onClick={({ detail }) => { jump.current = !detail; if (all) stay(); setAll(!all); }}>
          {all ? (zh ? '收起' : 'Show fewer') : zh ? `查看全部 ${mods.length} 个` : `Show all ${mods.length}`}
        </button>
      )}
    </section>
  );
}

/**
 * list 是 useBrowse 给的那一份。title 是给读屏软件听的：这是谁的清单；search 是搜索框的名字。
 * bar 代替按类别筛选的那一排，children 接在它下面。
 */
export function Browse({ list, on, slim, look, state, title, search, bar, children }: {
  list: ReturnType<typeof useBrowse>;
  on: string;
  slim: boolean;
  look: LookAt;
  state?: StateOf;
  title: string;
  search: string;
  bar?: ReactNode;
  children?: ReactNode;
}) {
  const zh = useZh();
  const first = useRef<HTMLButtonElement>(null);
  const input = useRef<HTMLInputElement>(null);
  const barWatch = useRef<HTMLDivElement>(null);
  const stuck = useStuck(barWatch);
  const { row, rise } = useRise<HTMLLabelElement>();
  const { many, q, category, change, types, counts, shown, groups } = list;
  const found = shown.length ? (zh ? `找到 ${shown.length} 个` : `${shown.length} found`) : zh ? '没有找到符合条件的模组' : 'No matching mods';
  const told = useSettled(many && (q || category) ? found : '');
  return (
    <>
      {(bar || many) && (
        <>
          <div ref={barWatch} className="xsl-bar-watch" aria-hidden="true" />
          <div className="xsl-bar xsl-bar--own" data-bar={bar ? '' : undefined} data-stuck={stuck || undefined}>
          {bar || (types.length > 1 && <Types first={first} value={category} counts={counts} types={types} onChange={(value) => change({ category: value })} />)}
          {many && (
            <label ref={row} className="xsl-search">
              <Lens />
              <input
                ref={input}
                type="search"
                value={q}
                enterKeyHint="search"
                placeholder={zh ? '搜索这些模组' : 'Search these mods'}
                aria-label={search}
                onFocus={rise}
                onChange={(event) => change({ q: event.target.value })}
              />
            </label>
          )}
        </div>
        </>
      )}
      {children}
      {many && (q || !shown.length) ? (
        <div className="xsl-found">
          <h2 className="xs-serif">{found}</h2>
          <button
            type="button"
            className="xs-btn xs-btn--quiet"
            onClick={() => {
              change({ q: '', category: '' });
              // 这个按钮按下去自己就没了，焦点要有个去处。
              (first.current ?? input.current)?.focus({ preventScroll: true });
            }}
          >
            {zh ? '查看全部' : 'Show all'}
          </button>
        </div>
      ) : (
        shown.length > 0 && <h2 className="xs-sr">{title}</h2>
      )}
      {groups.map((group) => <Section key={group.name} group={group} on={on} slim={slim} look={look} state={state} />)}
      {/* 放在最后：各页的样式按前面有什么来留空。 */}
      <p className="xs-sr" role="status">{told}</p>
    </>
  );
}
