import { useEffect, useLayoutEffect, useState } from 'react';
import { FINGER, SMALL } from '../../useMedia';
import type { Room } from './plan';

const is = (query: string) => window.matchMedia(query).matches;

/** 顶栏、手机底栏的高度和页面两边的留白，和 web.css 里写的一样。 */
function read(): Room {
  const small = is(SMALL);
  return {
    width: document.documentElement.clientWidth,
    height: window.innerHeight,
    dpr: window.devicePixelRatio || 1,
    small,
    pad: small ? 16 : is('(max-width: 1000px)') ? 24 : 56,
    top: small ? 56 : 72,
    bottom: small ? 64 : 0,
  };
}

/** 平板上正在打字：屏幕键盘弹出来，窗口可能跟着变矮。 */
const typing = () => is(FINGER) && document.activeElement instanceof HTMLInputElement;

/**
 * 棋盘有多大的地方可以摆。窗口变了就重新量，只有一种情况不理：宽度没变、只是高度在变，
 * 而且是在手机上（地址栏收起来了），或者正在用屏幕键盘打字。那时重摆，格子会在手指底下跳走。
 */
export function useRoom(): Room {
  const [room, setRoom] = useState(read);
  const measure = () => setRoom((old) => {
    const now = read();
    if (now.width !== old.width || now.small !== old.small || now.dpr !== old.dpr || now.pad !== old.pad) return now;
    return now.height === old.height || now.small || typing() ? old : now;
  });
  // 头一次画的时候，滚动条的位置可能还没有留出来，画上去之后再量一次。
  useLayoutEffect(measure, []);
  useEffect(() => {
    let timer = 0;
    // 打完字，等键盘收起来再量一次：打字的时候窗口可能真的变过。
    const done = () => {
      window.clearTimeout(timer);
      timer = window.setTimeout(measure, 600);
    };
    window.addEventListener('resize', measure);
    window.addEventListener('focusout', done);
    return () => {
      window.clearTimeout(timer);
      window.removeEventListener('resize', measure);
      window.removeEventListener('focusout', done);
    };
  }, []);
  return room;
}
