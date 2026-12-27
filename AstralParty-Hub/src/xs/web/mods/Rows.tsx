import { memo, useEffect, useLayoutEffect, useRef, useState, type FocusEvent, type KeyboardEvent, type MouseEventHandler, type PointerEvent, type ReactNode, type Ref, type RefObject } from 'react';
import { Link, type LinkProps } from 'react-router-dom';
import { useFlying } from '../flight';
import { installableOf, onPhone } from '../install';
import { InstallButton } from '../InstallButton';
import { Once } from '../Once';
import { useZh } from '../shell';
import { isCalm, SMALL, useMedia } from '../useMedia';
import { ModFace } from './Face';
import type { Counts } from './filters';
import { paintOf, TYPES, type ModType } from './types';
import { kindName, type ModKind, type WebMod } from './webMod';
import { sentence } from './words';
import './rows.css';

/** 一行一个模组，指着哪一行，右边的大方块就翻到哪一个。首页的清单和作者的主页都用它。 */

/** 右边放得下大方块的宽度。和 rows.css 里的那一条正好相反：缩放以后宽度会带小数，两边不能都不算。 */
export const WIDE = 'not all and (max-width: 1180px)';
/** 窄到名字和说明要排成两行。 */
const SLIM = '(max-width: 900px)';

const KINDS: readonly ModKind[] = ['info', 'combat', 'utility', 'media', 'skin', 'card', 'voice'];

/** 按类别分成几组，空的不要。每一组里的先后不变。 */
export const grouped = (mods: readonly WebMod[], zh: boolean) =>
  KINDS.map((kind) => ({ name: kindName(kind, zh), mods: mods.filter((mod) => mod.kind === kind) })).filter((group) => group.mods.length);

/** 去看一个模组的链接上带什么，由放清单的那一页定：从哪儿点的、回来时怎么找到它。 */
export type LookAt = (mod: WebMod) => Pick<LinkProps, 'to' | 'state' | 'viewTransition' | 'onClick'>;

/** 这一个现在有什么要说的：等待审核、已经下架。写在最后一格，窄的时候代替说明。没有就写空的。mild 是只说明一下，不用处理。 */
export type StateOf = (mod: WebMod) => { text: string; mild?: boolean } | null;

const times = (n: number, zh: boolean) => (zh ? `${n.toLocaleString()} 次下载` : `${n.toLocaleString()} downloads`);

/** 最后一格平时写下载次数；清单照别的排的时候，写它照着排的那一样。返回空的，那一格就空着。 */
export type LastOf = (mod: WebMod) => string;

/** 手机上一排按钮放不下，选中的可能在屏幕外面：换了一个（value 变了）就把它带到中间来。 */
export function useMiddle(box: RefObject<HTMLElement | null>, value: string) {
  useEffect(() => {
    const row = box.current;
    const chosen = row?.querySelector('[aria-pressed="true"]')?.getBoundingClientRect();
    if (!row || !chosen || row.scrollWidth <= row.clientWidth) return;
    row.scrollBy({ left: chosen.left + chosen.width / 2 - row.getBoundingClientRect().left - row.clientWidth / 2, behavior: isCalm() ? 'auto' : 'smooth' });
  }, [box, value]);
}

/** 监听紧挨着吸顶栏上方的一像素哨兵：滚过视口顶边时返回 true，给吸顶栏亮出底部分隔线。 */
export function useStuck(watch: RefObject<HTMLElement | null>): boolean {
  const [stuck, setStuck] = useState(false);
  useEffect(() => {
    const el = watch.current;
    if (!el || typeof IntersectionObserver === 'undefined') return undefined;
    const io = new IntersectionObserver(
      (entries) => {
        const entry = entries[0];
        if (!entry) return;
        setStuck(!entry.isIntersecting && entry.boundingClientRect.top <= 0);
      },
      { threshold: 0 },
    );
    io.observe(el);
    return () => io.disconnect();
  }, [watch]);
  return stuck;
}

/** 按类别筛选的那一排。value 是选中的那一类在工坊里的名字，空的是全部。 */
export function Types({ value, counts, types = TYPES, first, onChange }: { value: string; counts: Counts; types?: readonly ModType[]; first?: Ref<HTMLButtonElement>; onChange: (category: string) => void }) {
  const zh = useZh();
  const all = useRef<HTMLDivElement>(null);
  const [fade, setFade] = useState<{ left: boolean; right: boolean }>({ left: false, right: false });
  useMiddle(all, value);

  useEffect(() => {
    const row = all.current;
    if (!row) return undefined;
    const check = () => {
      const overflow = row.scrollWidth - row.clientWidth;
      if (overflow <= 2) {
        setFade((was) => (was.left || was.right ? { left: false, right: false } : was));
        return;
      }
      const left = row.scrollLeft > 4;
      const right = row.scrollLeft < overflow - 4;
      setFade((was) => (was.left === left && was.right === right ? was : { left, right }));
    };
    check();
    row.addEventListener('scroll', check, { passive: true });
    const ro = typeof ResizeObserver !== 'undefined' ? new ResizeObserver(check) : null;
    ro?.observe(row);
    return () => {
      row.removeEventListener('scroll', check);
      ro?.disconnect();
    };
  }, [counts, types.length]);

  const sum = types.reduce((acc, type) => acc + counts[type.id], 0);
  const overlapHint = sum > counts.all
    ? (zh ? '部分模组同时属于多个分类，按分类查看时会分别计入' : 'Some mods belong to multiple categories and are counted in each')
    : undefined;

  return (
    <div
      ref={all}
      className="xsl-types"
      role="group"
      aria-label={zh ? '按类别筛选' : 'Filter by type'}
      data-fade-left={fade.left || undefined}
      data-fade-right={fade.right || undefined}
    >
      <button ref={first} type="button" aria-pressed={!value} title={overlapHint} onClick={() => onChange('')}>{zh ? '全部' : 'All'}<b>{counts.all}</b></button>
      {types.map((type) => (
        <Once key={type.id} data-type={type.id} aria-pressed={value === type.category} title={overlapHint} onPick={() => onChange(value === type.category ? '' : type.category)}>
          <i />{zh ? type.zh : type.en}<b>{counts[type.id]}</b>
        </Once>
      ))}
    </div>
  );
}

/** 一行：整行都能点。 */
const Row = memo(function Row({ mod, on, slim, look, state, mild, last }: { mod: WebMod; on: boolean; slim: boolean; look: LookAt; state?: string; mild?: boolean; last?: string }) {
  const zh = useZh();
  return (
    <li>
      <Link {...look(mod)} className="xsl-row" data-id={mod.id} data-on={on || undefined} data-state={state ? '' : undefined} data-last={last ? '' : undefined}>
        <span className="xsl-face" data-type={paintOf(mod.kind)} aria-hidden="true"><ModFace mod={mod} /></span>
        <strong data-sub={!slim && mod.sub ? '' : undefined}><b>{slim ? mod.title : mod.head}</b>{!slim && mod.sub && <small>{mod.sub}</small>}</strong>
        <span className="xsl-brief">{mod.brief || mod.author}</span>
        {state ? <span className="xsl-state"><em className={`xs-tag ${mild ? 'xs-tag--plain' : ''}`}>{state}</em></span> : <span className="xsl-times">{last ?? times(mod.downloads, zh)}</span>}
      </Link>
    </li>
  );
});

/** on 是哪一行亮着。look 每次都要是同一个，不然每一行都会跟着重画。 */
export function ModRows({ mods, on, slim, look, state, last }: { mods: readonly WebMod[]; on: string; slim: boolean; look: LookAt; state?: StateOf; last?: LastOf }) {
  return (
    <ul className="xsl-rows">
      {mods.map((mod) => {
        const now = state?.(mod);
        return <Row key={mod.id} mod={mod} on={mod.id === on} slim={slim} look={look} state={now?.text} mild={now?.mild} last={last?.(mod)} />;
      })}
    </ul>
  );
}

/**
 * 右边的大方块。里面换了一样东西（id 不同），就翻一下。to 是点开以后它要飞过去的那一页。
 * onClick 只是给鼠标的一块大地方，同样的按钮在下面另有一个。
 */
export function Flip({ id, to = '', type, onClick, children }: { id: string; to?: string; type?: string; onClick?: MouseEventHandler; children: ReactNode }) {
  const art = useRef<HTMLDivElement>(null);
  const flying = useFlying(to, 'list');
  const shown = useRef(id);
  useLayoutEffect(() => {
    if (shown.current === id) return;
    shown.current = id;
    if (!isCalm()) art.current?.animate([{ transform: 'perspective(1100px) rotateY(-46deg) scale(.97)' }, {}], { duration: 170, easing: 'cubic-bezier(.2,0,0,1)' });
  }, [id]);
  return <div ref={art} className="xsl-art" data-type={type} style={{ viewTransitionName: flying ? 'xsw-card' : undefined, cursor: onClick && 'pointer' }} aria-hidden="true" onClick={onClick}>{children}</div>;
}

/** 大方块下面：名字、一句说明，直接能装。by 写在名字下面：首页写作者，作者的主页写类别。children 是排在后面的别的按钮。 */
export function ModTold({ mod, by, look, children }: { mod: WebMod; by: string; look: LookAt; children?: ReactNode }) {
  const zh = useZh();
  const install = onPhone() ? null : installableOf(mod.item, mod.name);
  const { version } = mod.item;
  return (
    <>
      <h3 className="xs-serif">{mod.head}{mod.sub && <small>{mod.sub}</small>}</h3>
      <div className="xsl-by"><span>{by}</span>{version && <span>{zh ? `版本 ${version}` : `Version ${version}`}</span>}</div>
      <p>{mod.brief ? sentence(mod.brief, zh) : mod.text}</p>
      <div className="xsw-acts">
        {install && <InstallButton key={mod.id} mod={install} />}
        <Link {...look(mod)} className={`xs-btn ${install ? 'xs-btn--outline' : 'xs-btn--primary'}`}>{zh ? '查看介绍' : 'Read more'}</Link>
        {children}
      </div>
    </>
  );
}

const NOWHERE = { x: NaN, y: NaN, id: undefined as string | undefined, right: false };

const idOf = (target: EventTarget | null) => (target instanceof Element ? target.closest<HTMLElement>('[data-id]')?.dataset.id : undefined);

/** 一行里能停焦点的那一处：整行是一个链接的就是它自己，里面有好几个链接的是头一个。 */
const stopOf = (row: Element | null | undefined) => (row?.matches('a, button') ? row : row?.querySelector('a, button')) as HTMLElement | null | undefined;

/**
 * 右边说哪一个：指着的、焦点在的那一处。带着 data-id 的都算，不止是一行模组。
 * box 是两栏合起来的那一块；back 是刚看完介绍回来的那一个，没有就写空的。
 */
export function usePointed(box: RefObject<HTMLElement | null>, back: string) {
  const wide = useMedia(WIDE);
  const slim = useMedia(SLIM);
  const small = useMedia(SMALL);
  const [at, setAt] = useState(back);
  const wait = useRef(0);
  /** 正用着键盘：焦点带着页面滚，鼠标底下换了一行，浏览器会补发一个 over，那不是人指的。 */
  const keyed = useRef(false);
  /** 鼠标刚才在哪、指着哪一处、是不是正往右边走。 */
  const hand = useRef(NOWHERE);

  const point = (event: PointerEvent) => {
    if (event.pointerType === 'touch') return;
    if (event.type === 'pointermove') keyed.current = false;
    if (keyed.current) return;
    const { clientX: x, clientY: y } = event;
    const old = hand.current;
    const far = !(Math.hypot(x - old.x, y - old.y) < 4); // 刚进来时还没有上一处，也算走远了
    const right = far ? x - old.x > Math.abs(y - old.y) * 0.4 : old.right;
    const id = idOf(event.target);
    hand.current = { x: far ? x : old.x, y: far ? y : old.y, id, right };
    if (id === old.id && right === old.right) return;
    window.clearTimeout(wait.current);
    // 一扫而过的不算，不然右边一直在闪。正往右边走的再多等一会儿：那是要去按那边的按钮，
    // 路上经过的几行不能把它换成别的模组。
    if (id !== undefined) wait.current = window.setTimeout(() => setAt(id), right ? 300 : 50);
  };
  const away = () => {
    window.clearTimeout(wait.current);
    hand.current = NOWHERE;
  };
  const focus = (event: FocusEvent) => {
    const id = idOf(event.target);
    if (id !== undefined) setAt(id);
  };
  useEffect(() => () => window.clearTimeout(wait.current), []);

  // 看完介绍回来时，焦点在刚看过的那一行上。在介绍页换看过别的模组的，那一行可能不在眼前，滚过去。
  // 上面停着筛选的那一条，手机下面有一排去处：整行都被它们挡住的，也算不在眼前。
  const [head, foot] = small ? [60, 64] : [72, 0];
  useEffect(() => {
    const row = back ? box.current?.querySelector<HTMLElement>(`[data-id="${CSS.escape(back)}"]`) : null;
    if (!row) return;
    stopOf(row)?.focus({ preventScroll: true });
    const { top, bottom } = row.getBoundingClientRect();
    if (bottom <= head || top >= window.innerHeight - foot) row.scrollIntoView({ block: 'center' });
    // 只在刚回来时做一次。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  return {
    /** 最后指着的是哪一个。 */
    at,
    /** 右边放得下大方块。 */
    wide,
    slim: slim || small,
    /** 放在左边那一栏上。滚动时鼠标没动、底下的行换了，只有 over，没有 move：两个都要听。 */
    hear: {
      onPointerOver: point,
      onPointerMove: point,
      onPointerLeave: away,
      onFocus: focus,
      onWheel: () => {
        keyed.current = false;
      },
    },
    /** 键盘：在一行上按 →，到右边那个模组的按钮上；在右边按 ←，回到那一行。on 是右边正说着的那一个。 */
    cross: (event: KeyboardEvent, on: string | undefined) => {
      keyed.current = true;
      window.clearTimeout(wait.current);
      if (!wide || !on || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey || !(event.target instanceof Element)) return;
      // 清单最上面那一行列名里有下拉框，它自己要用左右键。
      const row = event.key === 'ArrowRight' && event.target.closest('.xsl-row, .xst-row:not(.xst-head), .xsbt-row');
      const side = event.key === 'ArrowLeft' && event.target.closest('.xsl-side');
      if (!row && !side) return;
      event.preventDefault();
      const to = row ? box.current?.querySelector<HTMLElement>('.xsl-side :is(a, button, [tabindex="0"])') : stopOf(box.current?.querySelector(`[data-id="${CSS.escape(on)}"]`));
      to?.focus();
    },
  };
}
