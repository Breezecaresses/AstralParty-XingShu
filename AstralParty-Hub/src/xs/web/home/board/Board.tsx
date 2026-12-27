import { memo, useEffect, useLayoutEffect, useMemo, useRef, useState, type CSSProperties, type MouseEvent, type RefObject } from 'react';
import { preloadPage } from '../../../../app/preload';
import { warmBoard } from '../../mods/warm';
import { EVERYTHING } from '../../mods/filters';
import { typeOf } from '../../mods/types';
import type { WebMod } from '../../mods/webMod';
import { useZh } from '../../shell';
import { kept } from '../kept';
import { CORNERS } from './corners';
import { Desk, deskStore, freshHand, spareSlots, type DeskStore } from './desk';
import { cornersOf, onPath } from './path';
import { planBoard, planStage, type BoardPlan } from './plan';
import { Stage, type Asked } from './Stage';
import { emptyTitle, type Status } from './status';
import { CornerSquare, Piece, Tile } from './Tile';
import { useDesk } from './useDesk';
import { useRoom } from './useRoom';
import './board.css';

/** 空着的格子：搜到的、某一类的摆不满一圈时露出来。清单还在读的时候，一段亮格子沿着它跑。 */
const Blanks = memo(function Blanks({ plan, store, status }: { plan: BoardPlan; store: DeskStore; status: Status }) {
  const laid = useDesk(store, 'laid');
  return (
    <div className="xsb-blanks" data-on={laid || status !== 'ready' || undefined} data-busy={status === 'loading' || undefined} aria-hidden="true">
      {spareSlots(plan).map((s) => {
        const [x, y] = onPath(plan, s);
        return <i key={s} style={{ transform: `translate(${x}px, ${y}px)`, '--i': s / plan.P } as CSSProperties} />;
      })}
    </div>
  );
});

export interface BoardProps {
  /** 照圈上的先后排好的。 */
  mods: readonly WebMod[];
  status: Status;
  reload: () => void;
  asked: Asked;
  input: RefObject<HTMLInputElement | null>;
}

/**
 * 首页的棋盘：外面一圈每格一个模组，一直慢慢转；四个角是四件别的事；中间说外圈停在哪一格。
 * 怎么转、怎么停、怎么选，都在 desk.ts 里。这里只把东西摆出来，再把搜索和筛选的结果告诉它。
 */
export const Board = memo(function Board({ mods, status, reload, asked, input }: BoardProps) {
  const zh = useZh();
  const room = useRoom();
  const plan = useMemo(() => planBoard(room), [room]);
  const at = useMemo(() => planStage(plan), [plan]);
  const { filters, change, hits } = asked;
  const { q } = filters;

  const board = useRef<HTMLElement>(null);
  const ring = useRef<HTMLDivElement>(null);
  const piece = useRef<HTMLDivElement>(null);
  const die = useRef<HTMLButtonElement>(null);
  const desk = useRef<Desk | null>(null);
  /** 一摆出来粉块就站在上面的：从介绍页回来是刚看过的那个，清单换了一份是正选着的那个。 */
  const stood = useRef(kept.id);
  const [store] = useState(() => {
    const k = mods.findIndex((mod) => mod.id === kept.id);
    return deskStore(k < 0 ? null : k);
  });
  const [hand] = useState(freshHand);
  /** 念给读屏软件听的。 */
  const [told, setTold] = useState('');

  const latest = useRef({ mods, hits, change, zh });
  useLayoutEffect(() => {
    latest.current = { mods, hits, change, zh };
  });
  useEffect(() => {
    kept.id = '';
  }, []);

  const ids = mods.map((mod) => mod.id).join();
  useLayoutEffect(() => {
    if (!board.current || !ring.current || !piece.current || !die.current) return undefined;
    const now = new Desk({
      board: board.current,
      ring: ring.current,
      piece: piece.current,
      die: die.current,
      tiles: [...ring.current.querySelectorAll<HTMLElement>('[data-m]')],
      store,
      kept,
      hand,
      back: mods.findIndex((mod) => mod.id === stood.current),
      onReset: () => latest.current.change(EVERYTHING),
      onTell: (what, spot) => {
        const { mods: all, hits: list, zh: chinese } = latest.current;
        const mod = all[spot];
        if (what === 'rolled') setTold(chinese ? `转到了${mod.name}：${mod.say}` : `Stopped at ${mod.name}: ${mod.say}`);
        else {
          const n = list ? list.indexOf(spot) + 1 : 0;
          setTold(`${n ? (chinese ? `第 ${n} 个，共 ${list!.length} 个：` : `${n} of ${list!.length}: `) : ''}${mod.name}${chinese ? '，' : ', '}${mod.brief}`);
        }
      },
    });
    desk.current = now;
    now.open(plan, at.pointer);
    return () => {
      const { hot } = store.get();
      stood.current = hot !== null && hot >= 0 ? mods[hot].id : '';
      now.dispose();
      desk.current = null;
    };
  }, [ids]);
  useLayoutEffect(() => {
    desk.current?.measure(plan, at.pointer);
  }, [plan, at]);
  const asking = JSON.stringify([q, filters.category, filters.channel, filters.tag, filters.format]);
  // 搜到了就先选中最对得上的那个；只看某一类时不替人选。
  useLayoutEffect(() => {
    if (status === 'ready') desk.current?.deal(hits, q !== '', asking);
  }, [hits, q, ids, status, asking]);

  // 清单读到了没有，说一声：中间的字换了，读屏软件自己不会念。
  const stage = useRef(status);
  useEffect(() => {
    if (stage.current === status) return;
    stage.current = status;
    if (status === 'loading') setTold(zh ? '正在读取模组清单' : 'Loading the mods');
    else if (status === 'empty') setTold(emptyTitle(zh));
    else if (status === 'failed') setTold(zh ? '模组清单没有读到' : 'The list of mods did not load');
    else setTold(zh ? `已读到 ${mods.length} 个模组` : `${mods.length} mods loaded`);
  }, [status, mods.length, zh]);

  // 换了要找的东西，说一声找到几个。
  const said = useRef(asking);
  useEffect(() => {
    if (said.current === asking || status !== 'ready') return;
    said.current = asking;
    const type = typeOf(filters.category);
    const n = hits?.length ?? 0;
    if (!hits) setTold(zh ? '已显示全部模组' : 'Showing every mod');
    else if (!n) setTold(zh ? '没有找到' : 'Nothing found');
    else if (q) setTold(zh ? `找到 ${n} 个，第 1 个是${mods[hits[0]].name}` : `${n} found. The first is ${mods[hits[0]].name}`);
    else setTold(zh ? `只看${type ? type.zh : '符合条件的'}，一共 ${n} 个` : `Showing ${n}${type ? ` in ${type.en}` : ''}`);
  }, [asking, filters.category, hits, mods, q, status, zh]);

  // 等棋盘摆好，再照当时露在外面的格子分批取大字和封面。筛选后旧的队列就不用了。
  useEffect(() => {
    if (!mods.length) return;
    return warmBoard(() => {
      if (latest.current.mods !== mods || latest.current.hits !== hits) return [];
      const circle = desk.current?.ring;
      return circle ? circle.list.filter((_, i) => circle.seen(i)).map((k) => mods[k]) : [];
    }, () => preloadPage(mods[0].to));
  }, [mods, hits]);

  // 整页都认的两个键：/ 去搜索，Esc 什么都不选。搜索框里的键在 Stage.tsx。
  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      const { target } = event;
      if (event.defaultPrevented || event.ctrlKey || event.metaKey || event.altKey || event.isComposing || document.querySelector('dialog[open]')) return;
      if (target instanceof HTMLElement && (target.matches('input, textarea, select') || target.isContentEditable)) return;
      if (event.key === '/') {
        event.preventDefault();
        window.scrollTo({ top: 0 });
        input.current?.focus({ preventScroll: true });
        input.current?.select();
      } else if (event.key === 'Escape') {
        if (!latest.current.hits) desk.current?.clear();
        else if (target instanceof Node && board.current?.contains(target)) latest.current.change(EVERYTHING);
        // 刚才按的那个按钮跟着没了：焦点移到骰子上，不掉回整页的开头。
        window.setTimeout(() => {
          if (target instanceof Node && !target.isConnected) desk.current?.rescue();
        }, 0);
      }
    };
    document.addEventListener('keydown', onKey);
    return () => document.removeEventListener('keydown', onKey);
  }, [input]);

  /** 点中间的空白处：放下选中的那一格。正在选文字时不算。 */
  const onClick = ({ target }: MouseEvent) => {
    if (hits || !(target instanceof Element) || !(target.matches('.xsb-stage') || target.closest('.xsb-say')) || window.getSelection()?.toString()) return;
    desk.current?.clear();
  };

  const { small, t } = plan;
  const dpr = window.devicePixelRatio || 1;
  // 角落在整数个屏幕像素上：它外面留的那道缝，边沿才不会露出一条灰线。
  const corners = cornersOf(plan).map((s) => onPath(plan, s).map((n) => Math.round(n * dpr) / dpr));
  const px = (n: number) => `${n}px`;
  return (
    <section
      ref={board}
      className="xsb"
      aria-label={zh ? '模组棋盘' : 'Mod board'}
      data-small={small || undefined}
      data-narrow={at.narrow || undefined}
      data-low={at.low || undefined}
      onClick={onClick}
      style={{
        width: plan.W,
        height: plan.H + (small ? 0 : 6),
        marginLeft: Math.round((room.width - plan.W) / 2),
        '--t': px(t),
        // 最小的格子里，英文单词要再小一号才放得下。
        '--nm': px(t >= 104 ? 15 : t >= 84 ? 14 : zh || t >= 76 ? 13 : 12),
        '--ix': px(plan.ix),
        '--iy': px(plan.iy),
        '--iw': px(plan.iw),
        '--ih': px(plan.ih),
        '--px': px(at.px),
        '--py': px(at.py),
        '--gy': px(at.gy),
        '--k': at.k.toFixed(3),
        '--row': px(at.row),
        '--h': px(at.h),
        '--big': px(at.big),
      } as CSSProperties}
    >
      <Blanks plan={plan} store={store} status={status} />
      <Stage mods={mods} status={status} reload={reload} asked={asked} plan={plan} at={at} store={store} desk={desk} die={die} input={input} board={board} />
      <div ref={ring} className="xsb-ring">
        {!small && CORNERS.map((corner, c) => <CornerSquare key={corner.act[1]} c={c} x={corners[c][0]} y={corners[c][1]} />)}
        {mods.map((mod, k) => <Tile key={mod.id} mod={mod} k={k} />)}
        <Piece store={store} mods={mods} at={piece} />
      </div>
      <i className="xsb-grab" aria-hidden="true" />
      <p className="xs-sr" role="status">{told}</p>
    </section>
  );
});
