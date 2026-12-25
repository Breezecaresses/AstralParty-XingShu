import { useEffect, useLayoutEffect, useRef, useState, useSyncExternalStore, type WheelEvent } from 'react';
import { useLocation, useNavigationType } from 'react-router-dom';
import { pageStop, type PageStop } from './routeMeta';

/**
 * 返回键记得来路：从哪一页进来的就回哪一页，而且停在离开时的那个位置。
 *
 * 一级页面（主页、模组、数据、工具与记录、设置）是起点，到了那里，来路就清空。
 * 同一页里换地址参数（换个筛选、换个角色）不算换页；模组页的工坊和方案、点开的角色算（见 routeMeta 的 MODS_VIEWS、DETAILS）。
 * 不写进地址、只在页面里打开的一层（比如回放页里打开了一局），用 useBackLayer 登记，返回键先关掉它。
 */

interface Stop extends PageStop {
  state: unknown;
}

const CONTENT = '.xs-shell-content';
const content = () => document.querySelector<HTMLElement>(CONTENT);

/** 每一页离开时滚到了哪里。只在这次打开期间记着。 */
const scrolled = new Map<string, number>();

/** 滚回上次的位置。内容可能还在读、不够高，所以一小段时间里每一帧都试；人一动手就停。 */
function scrollBack(target: number): () => void {
  const page = content();
  if (!page || target <= 0) return () => {};
  const giveUp = performance.now() + 1500;
  const hands = ['wheel', 'pointerdown', 'keydown'] as const;
  let frame = 0;
  const stop = () => {
    cancelAnimationFrame(frame);
    hands.forEach((type) => window.removeEventListener(type, stop, true));
  };
  const step = () => {
    page.scrollTop = target;
    if (Math.abs(page.scrollTop - target) < 2 || performance.now() > giveUp) stop();
    else frame = requestAnimationFrame(step);
  };
  hands.forEach((type) => window.addEventListener(type, stop, { capture: true, passive: true }));
  // 换页时外壳会先把页面滚到最上面，等它做完再滚回去。
  frame = requestAnimationFrame(step);
  return stop;
}

/** 这一次是不是“返回”过来的：点了返回键，或者按了鼠标侧键。 */
export function useCameBack(): boolean {
  const { state } = useLocation();
  const kind = useNavigationType();
  return kind === 'POP' || Boolean((state as { xsReturn?: boolean } | null)?.xsReturn);
}

/** 顶栏用：返回键该回哪里。没有来路时是 null，由顶栏按固定的上一级走。 */
export function useTrail(): Stop | null {
  const { pathname, search, state } = useLocation();
  const cameBack = useCameBack();
  const swapped = useNavigationType() === 'REPLACE';
  const here = pageStop(pathname, search);
  const current = useRef<Stop | null>(null);
  const trail = useRef<Stop[]>([]);
  const [, redraw] = useState(0);

  useEffect(() => {
    const page = content();
    if (!page) return;
    const note = () => {
      if (current.current) scrolled.set(current.current.id, page.scrollTop);
    };
    page.addEventListener('scroll', note, { passive: true });
    return () => page.removeEventListener('scroll', note);
  }, []);

  useLayoutEffect(() => {
    const from = current.current;
    current.current = { ...here, state };
    if (!from || from.id === here.id) return undefined;
    const known = trail.current.findIndex((stop) => stop.id === here.id);
    // 替换过来的（换一本图鉴，旧地址自动转到新地址）不算往里走：换掉的那一页不留在来路里。
    trail.current = here.top ? [] : known >= 0 ? trail.current.slice(0, known) : swapped ? trail.current : [...trail.current, from];
    redraw((value) => value + 1);
    if (known >= 0 && cameBack) return scrollBack(scrolled.get(here.id) ?? 0);
    // 往里走了一步：从最上面看起。外壳只在换了地址的路径时才滚回去，同一路径里的由这里来。
    scrolled.set(here.id, 0);
    content()?.scrollTo(0, 0);
    return undefined;
    // 只看换没换页；同一页里地址参数变了，由下面那个记住新地址。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [here.id]);

  useLayoutEffect(() => {
    current.current = { ...here, state };
  });

  return trail.current[trail.current.length - 1] ?? null;
}

interface Layer {
  zh: string;
  en: string;
  close: () => void;
}

let layer: Layer | null = null;
const layerWatchers = new Set<() => void>();
function setLayer(next: Layer | null) {
  layer = next;
  layerWatchers.forEach((tell) => tell());
}

/**
 * 页面里又打开了一层（比如在回放页里打开了一局）：开着的时候，左上角的返回键先关掉这一层，不离开这一页。
 * 打开时从最上面看起，关掉时回到原来滚到的位置。名字写返回哪里，例如“返回回放分析”。
 */
export function useBackLayer(open: boolean, zh: string, en: string, close: () => void) {
  const { pathname, search } = useLocation();
  const { id } = pageStop(pathname, search);
  const latest = useRef(close);
  const before = useRef<number | null>(null);
  useLayoutEffect(() => {
    latest.current = close;
  });
  useLayoutEffect(() => {
    if (!open) {
      const at = before.current;
      before.current = null;
      return at === null ? undefined : scrollBack(at);
    }
    before.current = scrolled.get(id) ?? 0;
    content()?.scrollTo(0, 0);
    const mine: Layer = { zh, en, close: () => latest.current() };
    setLayer(mine);
    return () => {
      if (layer === mine) setLayer(null);
    };
    // 开着的时候地址里换了参数，还是同一层。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open, zh, en]);
}

/** 顶栏用：现在开着的那一层。 */
export function useOpenLayer(): Layer | null {
  return useSyncExternalStore(
    (tell) => {
      layerWatchers.add(tell);
      return () => layerWatchers.delete(tell);
    },
    () => layer,
  );
}

/**
 * 鼠标侧键的“后退”和左上角的返回键是一回事：页面里开着一层时，先关掉那一层。
 * 开着对话框时不理它，免得对话框还在、后面的页面先换了。
 */
export function useMouseBack() {
  useEffect(() => {
    const onUp = (event: MouseEvent) => {
      if (event.button !== 3) return;
      const dialog = document.querySelector('.xs-dialog-backdrop');
      if (!dialog && !layer) return;
      event.preventDefault();
      if (!dialog) layer?.close();
    };
    window.addEventListener('mouseup', onUp, true);
    return () => window.removeEventListener('mouseup', onUp, true);
  }, []);
}

/** 顶栏和启动栏自己不滚动：指针停在上面时，滚轮照样滚中间的页面。 */
export function forwardWheel(event: WheelEvent) {
  content()?.scrollBy({ top: event.deltaY });
}
