import { useEffect, useRef } from 'react';
import { handOver, nearby, usedKeyboard } from './keepFocus';

/**
 * 对话框打开时该有的规矩，几个对话框共用一份：
 * 后面的页面不能点、也不能用 Tab 走进去；关掉以后，键盘焦点回到打开它的那个按钮上。
 *
 * 几个叠在一起时，后打开的在最上面，只有它能用；它关掉，下面那个再接着用。
 *
 * 用法：写在最外层那块遮罩上，`<div className="xs-dialog-backdrop" ref={modalLayer}>`。
 * 按键（Esc 关闭等）用下面的 useModalKeys；打开时焦点落在哪由各个对话框自己挑，没挑的落在对话框本身。
 */

const LAYER = '.xs-dialog-backdrop';

/** 对话框外面最后一次拿到焦点的东西。输入框带 autoFocus 时，遮罩挂上的那一刻焦点已经在里面了，所以要一直记着。 */
let outside: HTMLElement | null = null;
if (typeof document !== 'undefined') {
  document.addEventListener('focusin', (event) => {
    const target = event.target as HTMLElement | null;
    if (target && target !== document.body && !target.closest(LAYER)) outside = target;
  });
}

interface Layer {
  node: HTMLElement;
  /** 打开它的按钮。 */
  opener: HTMLElement | null;
  /** 按钮旁边还有哪些能按的：关掉时按钮已经没有了，就交给它们。 */
  near: HTMLElement[];
}

/** 开着的对话框，后打开的在后面。 */
const stack: Layer[] = [];
/** 被最上面那一个挡住、现在不能用的东西。 */
let behind: Element[] = [];

/** 每打开一个、关掉一个，都按最上面那一个重新算一遍：它压在所有东西上面，它旁边的都不能用。 */
function restack() {
  behind.forEach((element) => element.removeAttribute('inert'));
  behind = [];
  stack.forEach(({ node }, index) => {
    // 第一个照样式表里写的层次，再打开的一个比一个高。
    node.style.zIndex = index ? String(9000 + index) : '';
  });
  let at: HTMLElement | null = stack[stack.length - 1]?.node ?? null;
  for (; at?.parentElement && at !== document.body; at = at.parentElement) {
    for (const sibling of at.parentElement.children) {
      if (sibling === at || sibling.hasAttribute('inert') || /^(SCRIPT|STYLE)$/.test(sibling.tagName)) continue;
      sibling.setAttribute('inert', '');
      behind.push(sibling);
    }
  }
}

export function modalLayer(node: HTMLElement | null) {
  if (!node) return undefined;
  const now = document.activeElement as HTMLElement | null;
  const opener = now && now !== document.body && !node.contains(now) ? now : outside;
  const layer: Layer = { node, opener, near: opener && usedKeyboard() ? nearby(opener) : [] };
  stack.push(layer);
  restack();
  const card = node.firstElementChild;
  // 没有自己挑焦点的，先落在对话框本身，读屏软件才会念出它来。
  if (card instanceof HTMLElement && !node.contains(now)) {
    if (!card.hasAttribute('tabindex')) card.tabIndex = -1;
    card.focus({ preventScroll: true });
  }
  return () => {
    stack.splice(stack.indexOf(layer), 1);
    // 压在上面的那个要是从这里打开的，等它关掉时，回到打开这里的按钮。
    stack.forEach((above) => {
      if (above.opener && node.contains(above.opener)) Object.assign(above, { opener: layer.opener, near: layer.near });
    });
    restack();
    const at = document.activeElement;
    // 关掉的同时已经去了别处（比如换了页面、又打开了另一个对话框），就不抢回来。
    if (at && at !== document.body && !node.contains(at)) return;
    if (layer.opener?.isConnected) layer.opener.focus({ preventScroll: true });
    else if (layer.near.length) handOver(layer.near);
  };
}

type OnKey = (event: KeyboardEvent) => void;

/** 开着的对话框各自怎么回应按键，后打开的在后面。 */
const layers: Array<{ current: OnKey }> = [];
const toTopLayer: OnKey = (event) => {
  if (event.isComposing) return;
  layers[layers.length - 1]?.current(event);
};

/** 对话框开着时按的键。几个叠在一起时只交给最上面那个，按一次 Esc 只关一层。 */
export function useModalKeys(open: boolean, onKey: OnKey) {
  const latest = useRef(onKey);
  latest.current = onKey;
  useEffect(() => {
    if (!open) return undefined;
    if (!layers.length) window.addEventListener('keydown', toTopLayer);
    layers.push(latest);
    return () => {
      layers.splice(layers.indexOf(latest), 1);
      if (!layers.length) window.removeEventListener('keydown', toTopLayer);
    };
  }, [open]);
}
