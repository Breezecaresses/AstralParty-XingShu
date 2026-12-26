import { useEffect, useRef, useState, type HTMLAttributes, type ReactNode } from 'react';
import { useLocation } from 'react-router-dom';
import { Head } from '../account/Head';
import { useLeft } from '../account/useLeft';
import { Wait } from '../account/Wait';
import { Clauses } from '../Clauses';
import { Big } from '../figures/Figure';
import { handFocus, mainSpot } from '../focus';
import { WIDE } from '../mods/Rows';
import { useZh } from '../shell';
import { tell } from '../tell';
import { useMedia } from '../useMedia';
import { useOnce } from '../useOnce';
import type { View, Wire } from './address';
import { madeAt } from './facts';
import { Scope } from './Scope';
import type { Trouble } from './trouble';
import type { Stats } from './types';

/** 每一格拿到的东西。 */
export interface Now {
  /** 地址里写着的条件。 */
  view: View;
  /** 手上的数字说的是哪些条件。条件刚换、新的还没有读到时，和 view 不一样。 */
  wire: Wire;
  /** 还没有读到时是一份空的，照常算，由 Frame 决定不画。 */
  stats: Stats;
  ready: boolean;
  old: boolean;
  busy: boolean;
  trouble: Trouble | null;
  known?: Stats;
  /** 重新问一次服务器。 */
  again: () => void;
  /** 换条件、换排法：留在这一页，不多出一条历史。 */
  go: (change: Partial<View>) => void;
  /** 换成那样以后的地址，给链接用。同一个样子给的是同一串字。 */
  at: (change: Partial<View>) => string;
  /** 刚按过东西，画好以后要念一下现在是什么。 */
  speak: { current: boolean };
}

/** 等人按的那一下，有结果了就念一遍标题；按的那个按钮没有了，把焦点交给正文。 */
function useSpoken({ speak, busy, old, ready, trouble }: Pick<Now, 'speak' | 'busy' | 'old' | 'ready' | 'trouble'>, text: string) {
  const { key } = useLocation();
  const settled = !busy && !old;
  const failed = !ready && trouble !== null;
  /** 上一次也没有读到：这是重试，还是不行时按钮下面自己会写、会念。 */
  const retried = useRef(false);
  useEffect(() => {
    if (!settled) {
      if (!failed) retried.current = false;
      return;
    }
    const quiet = failed && retried.current;
    retried.current = failed;
    if (!speak.current) return;
    speak.current = false;
    if (!quiet) tell(text);
    handFocus(mainSpot());
  }, [key, settled, failed, speak, text]);
}

/** 等了一会儿还没有到，才算慢：很快就到的，标题不用闪一下“正在读取”。 */
function useSlow(waiting: boolean) {
  const [slow, setSlow] = useState(false);
  useEffect(() => {
    if (!waiting) return undefined;
    const timer = window.setTimeout(() => setSlow(true), 400);
    return () => {
      window.clearTimeout(timer);
      setSlow(false);
    };
  }, [waiting]);
  return waiting && slow;
}

/** 没有读到。服务器说了等多久的，写着还要几秒，到时间由人来按，不自己重试。 */
function Failed({ trouble, busy, again }: { trouble: Trouble; busy: boolean; again: () => void }) {
  const zh = useZh();
  const left = useLeft(trouble.until);
  const [tried, setTried] = useState(false);
  const retry = useOnce(() => {
    if (busy || left) return;
    setTried(true);
    again();
  });
  return (
    <>
      <p className="xsa-lead">{trouble.kind === 'limit' ? (zh ? '这个页面每分钟能查询的次数有限。' : 'This page can only be asked so often each minute.') : zh ? '请检查网络连接，然后重试。' : 'Check your connection, then try again.'}</p>
      <div className="xsw-acts">
        <button type="button" className="xs-btn xs-btn--primary" aria-disabled={busy || left > 0 || undefined} aria-busy={busy || undefined} {...retry}>
          {busy ? (zh ? '正在重试…' : 'Trying again…') : <>{zh ? '重试' : 'Try again'}<Wait seconds={left} /></>}
        </button>
      </div>
      {tried && !busy && <p className="xsw-error" role="alert">{zh ? '重试后仍未成功。' : 'Still did not work.'}</p>}
    </>
  );
}

/** 页尾：这些数字怎么算，什么时候的，刷新。 */
function Notes({ now: { stats, busy, trouble, again, speak }, notes, children }: { now: Now; notes: readonly string[]; children?: ReactNode }) {
  const zh = useZh();
  const left = useLeft(trouble?.until ?? 0);
  const refresh = useOnce(() => {
    if (busy || left) return;
    speak.current = true;
    again();
  });
  const time = madeAt(stats.generatedAt, zh);
  return (
    <footer className="xst-notes">
      {notes.length > 0 && (
        <>
          <h2 className="xs-serif">{zh ? '这些数字怎么算' : 'How these numbers work'}</h2>
          <ul>{notes.map((note) => <li key={note}>{note}</li>)}</ul>
        </>
      )}
      <div className="xst-fresh">
        {time && <span>{zh ? `${time} 的数据` : `Data from ${time}`}</span>}
        <button type="button" className="xs-btn xs-btn--outline" aria-disabled={busy || left > 0 || undefined} aria-busy={busy || undefined} {...refresh}>
          {busy ? (zh ? '正在刷新…' : 'Refreshing…') : <>{zh ? '刷新' : 'Refresh'}<Wait seconds={left} /></>}
        </button>
        {children}
      </div>
      {trouble && !busy && <p className="xsw-error" role="alert">{zh ? '没有读到新的数据，上面还是刚才的数字。' : 'New data did not load. The numbers above are from before.'}</p>}
    </footer>
  );
}

/**
 * 每一格的外框：一句话的标题、一排条件、左边的内容、右边的大方块、下面占满两栏的内容、页尾的说明。
 * 不管有没有数字，画的都是这一个：一排条件一直在同一个地方，数字到了，正打开着的下拉框不会关掉。
 */
export function Frame({ now, lines, lead, top, side, beside, below, notes, hold, first, last, foot, children }: {
  now: Now;
  lines: readonly string[];
  lead?: string;
  /** 右边放不下大方块时，放在标题下面的。 */
  top?: ReactNode;
  side: ReactNode;
  /** 右边那一块听的键盘和点击，说的是哪一个。 */
  beside?: Pick<HTMLAttributes<HTMLDivElement>, 'onKeyDown' | 'onClickCapture'> & { 'data-id'?: string | number };
  below?: ReactNode;
  notes: readonly string[];
  /** 还没有数字的时候先占多高（像素），两栏的和一栏的：刷新以后能停回原来的地方，页脚也不会跳。 */
  hold: readonly [number, number];
  /** 一排条件的最前面和最后面。 */
  first?: ReactNode;
  last?: ReactNode;
  /** 页尾“刷新”后面的别的按钮。 */
  foot?: ReactNode;
  children: ReactNode;
}) {
  const zh = useZh();
  const wide = useMedia(WIDE);
  const { view, known, go, again, speak, ready, old, busy, trouble } = now;
  // 条件换了，上一份的结论就不作数了：大标题改说正在读，下面的旧数字淡着。
  const slow = useSlow(old);
  const title = ready && !slow
    ? lines
    : !trouble
      ? zh ? ['全服的对局，', '正在读取。'] : ['Loading matches', 'from every player.']
      : trouble.kind === 'limit' ? (zh ? ['查询过于频繁，', '请稍后再试。'] : ['Too many requests.', 'Try again shortly.']) : zh ? ['统计暂时', '没有读到。'] : ['The statistics', 'did not load.'];
  useSpoken(now, title.map((line) => line.trim()).join(zh ? '' : ' '));
  const fade = { 'aria-busy': old || undefined, 'data-old': old || undefined };
  return (
    <>
      <div className="xsl-main">
        <Head lines={title}>
          {ready && lead && <p className="xsa-lead" {...fade}><Clauses text={lead} /></p>}
          {!ready && trouble && <Failed trouble={trouble} busy={busy} again={() => { speak.current = true; again(); }} />}
        </Head>
        {ready && !wide && top && <div className="xst-top" {...fade}>{top}</div>}
        <Scope view={view} known={known} go={go} lead={first} tail={last} />
        {ready ? <div className="xst-body" {...fade}>{children}</div> : <div aria-hidden="true" style={{ minHeight: hold[wide ? 0 : 1] }} />}
      </div>
      {wide && (
        <aside className="xst-rail" {...fade}>
          <div className="xsl-side" {...(ready && beside)}>{(ready && side) || <div className="xsl-art" aria-hidden="true"><Big placed={EMPTY} side={18} /></div>}</div>
        </aside>
      )}
      {ready && below && <div className="xst-wide" {...fade}>{below}</div>}
      {ready && <Notes now={now} notes={notes}>{foot}</Notes>}
    </>
  );
}

const EMPTY: never[] = [];
