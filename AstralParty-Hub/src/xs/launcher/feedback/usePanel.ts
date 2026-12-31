import { useEffect, useLayoutEffect, useRef } from 'react';
import { escIsMine, type Step } from './steps';

/** 外框和小猫在 FeedbackSpot。 */
const SPOT = '.xs-spot';
const DIALOG = '.xs-dialog-backdrop';

/** 面板里换一步时焦点和滚动到哪里，还有 Esc。问题反馈和许愿台一样。 */
export function usePanel({ step, switched, page, data, back }: {
  step: Step['at'];
  /** 是点上面的切换换过来的：两块各画各的，焦点要还给切换。 */
  switched: boolean;
  /** 清单的第几页，和读到的那一份。 */
  page: number;
  data: unknown;
  back: () => void;
}) {
  const root = useRef<HTMLDivElement>(null);
  const title = useRef<HTMLHeadingElement>(null);
  const body = useRef<HTMLDivElement>(null);
  /** 清单滚到哪，点开的是哪一条：退回来时还在原处。 */
  const left = useRef({ top: 0, id: '' });
  const toTabs = useRef(switched);

  // 换了一步：清单回到原来的地方。焦点等外框记下是从哪里打开的以后再放，不然关掉时回不去。
  useLayoutEffect(() => {
    if (body.current) body.current.scrollTop = step === 'list' ? left.current.top : 0;
    const timer = window.setTimeout(() => {
      const find = (what: string) => root.current?.querySelector<HTMLElement>(what);
      const from = step !== 'list' ? null
        : toTabs.current ? find('.xs-fb-tabs > [aria-pressed="true"]')
          : left.current.id ? find(`[data-row="${CSS.escape(left.current.id)}"]`) : null;
      toTabs.current = false;
      (from ?? title.current)?.focus({ preventScroll: true });
    });
    return () => window.clearTimeout(timer);
  }, [step]);

  // 翻了页，从头看起。
  const turned = useRef(page);
  useEffect(() => {
    if (turned.current !== page && body.current) body.current.scrollTop = 0;
    turned.current = page;
  }, [page, data]);

  const latest = useRef(back);
  useEffect(() => {
    latest.current = back;
  });
  useEffect(() => {
    let dialog = false;
    // 对话框自己收到 Esc 就关掉了，轮到这里时已经看不出它开着过，所以在它之前先记下。
    const before = () => {
      dialog = Boolean(document.querySelector(DIALOG));
    };
    const press = (event: KeyboardEvent) => {
      if (event.key !== 'Escape') return;
      const at = document.activeElement;
      const inside = !at || at === document.body || Boolean(at.closest(SPOT)) || Boolean(root.current?.contains(at));
      if (escIsMine({ dialog, prevented: event.defaultPrevented, composing: event.isComposing, inside })) latest.current();
    };
    window.addEventListener('keydown', before, true);
    window.addEventListener('keydown', press);
    return () => {
      window.removeEventListener('keydown', before, true);
      window.removeEventListener('keydown', press);
    };
  }, []);

  return {
    root,
    title,
    body,
    /** 要离开清单了：记下滚到哪，点开的是哪一条。 */
    leave: (id: string) => {
      left.current = { top: body.current?.scrollTop ?? 0, id };
    },
    /** 回到清单时从头看起。 */
    toTop: () => {
      left.current = { top: 0, id: '' };
    },
  };
}
