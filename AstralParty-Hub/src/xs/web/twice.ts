/** 离上一下不到这么久的，算是同一次双击。 */
const SOON = 500;

/** 每点一下问一次：这一下是不是紧跟着上一下来的。at 是点的时刻，毫秒。 */
export function pacer(): (at: number) => boolean {
  let last = -Infinity;
  return (at) => {
    const soon = at - last < SOON;
    last = at;
    return soon;
  };
}

/** 按住回车不放，浏览器会一直当成在点。放在按钮的 onKeyDown 上，按一次只算一下。别的键不管：按住方向键、PageDown 是在翻页。 */
export const oncePerPress = (event: { key: string; repeat: boolean; preventDefault: () => void }) => {
  if (event.repeat && event.key === 'Enter') event.preventDefault();
};

/** 弹窗、大图刚打开时：双击的第二下正好落在它上面，会把它关掉，或者按到里面的按钮。这一下不算，键盘按的不管。 */
export function notYet(event: { detail: number; timeStamp: number; preventDefault: () => void; stopPropagation: () => void }, opened: number) {
  if (!event.detail || event.timeStamp - opened > SOON) return;
  event.preventDefault();
  event.stopPropagation();
}

/** 平常的一下左键。在新标签页里打开、别处已经处理过的都不算：这一页还在原处。 */
export const isPlain = (event: Pick<MouseEvent, 'defaultPrevented' | 'button' | 'metaKey' | 'ctrlKey' | 'shiftKey' | 'altKey'>) =>
  !(event.defaultPrevented || event.button || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey);
