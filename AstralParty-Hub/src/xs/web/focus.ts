import { useCallback, useEffect, useRef, useState } from 'react';

type Spot = HTMLElement | null | undefined;

/**
 * 有的按钮点完就没有了，焦点会掉到网页最外面，用键盘的人要从头走一遍。这时把焦点交给 to。
 * from 是那个按钮，或者会和它一起消失的那一块，还没来得及消失时靠它认；人已经去了别处就不抢。
 */
export function handFocus(to: Spot, from?: Element | null) {
  const at = document.activeElement;
  if (!at || at === document.body || from?.contains(at)) to?.focus({ preventScroll: true });
}

/** 正文。哪里都没有合适的去处时，焦点交给它。 */
export const mainSpot = () => document.getElementById('xsw-main');

/** 刚按的东西没有了，把焦点交给顶栏上的账号；手机上顶栏没有它，就交给正文。账号页自己会接住，所以等它先来。 */
export const toEntry = () => window.setTimeout(() => {
  handFocus(document.querySelector<HTMLElement>('.xsw-top-account :is(a, button)'));
  handFocus(mainSpot());
});

/**
 * 和改状态写在一起用：页面按新的样子画好以后，再看焦点是不是没处去了，是就交给 find 找到的那个。
 * 不能等一帧再看：电脑忙的时候，一帧以后页面还没画好，那个按钮还在。
 */
export function useHandOver() {
  const wanted = useRef<(() => Spot) | null>(null);
  const [, draw] = useState(0);
  useEffect(() => {
    const find = wanted.current;
    if (!find) return;
    wanted.current = null;
    handFocus(find());
  });
  return useCallback((find: () => Spot) => {
    wanted.current = find;
    draw((n) => n + 1);
  }, []);
}
