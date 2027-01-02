/* 人是不是在看着启动器。程序看不见人的眼睛，只能从这些迹象猜。 */

/** 手停了这么久，就当人不一定在看。 */
const IDLE = 6000;
const HANDS = ['pointermove', 'pointerdown', 'wheel', 'keydown'] as const;

/** 窗口在最前面，也没有对话框挡着。 */
export const facing = () => !document.hidden && document.hasFocus() && !document.querySelector('dialog[open], [aria-modal="true"]');

/** 记着鼠标和键盘最后一次动是什么时候。busy 是刚刚还在动，within 是多少毫秒以内算刚刚；用完要 stop。 */
export function watchHands() {
  let last = -Infinity;
  const moved = () => { last = performance.now(); };
  HANDS.forEach((kind) => window.addEventListener(kind, moved, { capture: true, passive: true }));
  return {
    busy: (within = IDLE) => performance.now() - last < within,
    stop: () => HANDS.forEach((kind) => window.removeEventListener(kind, moved, { capture: true })),
  };
}
