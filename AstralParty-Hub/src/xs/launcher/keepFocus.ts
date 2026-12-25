/**
 * 用键盘操作时，有些按钮做完就没有了：保存修改、更新、解绑、退出登录……它一走，焦点就掉到整页上，粉色的框不见了，
 * 看不出停在哪。这里统一接住，交给它旁边、原来就在画面上的按钮或链接。
 *
 * - 只管键盘。用鼠标点的不管，不在别处冒出一个框。
 * - 先交给原来就在的。做完“应用改动”，那里换成了“开始对局”，落在它上面再按一次回车就是另一件事了。
 *   整页都换了一批（退出登录、换了账号），一个不剩，才交给新内容里的第一个。
 *   要按两次才做的（卸载、删除）跳过；下拉框和滑块也跳过，它们一按方向键就改了。
 *   刚接住的一小会儿里，按着不放和连着按的回车不算数。
 * - 页面自己已经把焦点放好，或者已经换了页面，就不插手。对话框关掉时由 modal.ts 交回打开它的按钮。
 */

const CONTROLS = 'a[href], button, input, select, textarea, summary, [tabindex]';
/** 找到这一层为止，不跑到别的地方去。 */
const BOUNDS = 'main, .xs-topbar, .xs-dock, .xs-dialog-backdrop';
/** 按钮没了以后，隔这么久看一次有没有人接手。整页换了一批的，新内容要过一会儿才出来，所以多看几次，前后约一秒。 */
const SETTLE = [60, 200, 300, 400];
/** 刚接住以后，这么久之内再按的回车和空格还是冲着原来那个按钮去的。 */
const STALE = 400;

/** 最近一次操作用的是不是键盘。 */
let byKey = false;
/** 焦点最后停在哪，以及当时它旁边有哪些能按的、在哪一页。 */
let last: HTMLElement | null = null;
let around: HTMLElement[] = [];
let page = '';
let moved = -STALE;
let held = false;

export const usedKeyboard = () => byKey;

/** 旁边能按的，近的在前：同一块里，后面的先于前面的；都没有就再往外一层。 */
export function nearby(from: Element): HTMLElement[] {
  const found = new Set<HTMLElement>();
  for (let at = from.parentElement; at; at = at.parentElement) {
    const before: HTMLElement[] = [];
    for (const each of at.querySelectorAll<HTMLElement>(CONTROLS)) {
      if (each === from || found.has(each)) continue;
      if (from.compareDocumentPosition(each) & Node.DOCUMENT_POSITION_FOLLOWING) found.add(each);
      else before.unshift(each);
    }
    before.forEach((each) => found.add(each));
    if (at.matches(BOUNDS)) break;
  }
  return [...found];
}

const usable = (each: HTMLElement) =>
  each.isConnected &&
  each.tabIndex >= 0 &&
  !each.matches(':disabled, [data-twice], select, [type="range"]') &&
  !each.closest('[inert]') &&
  each.checkVisibility({ checkVisibilityCSS: true });

/** 这一页现在能按的，按顺序。开着对话框时，页面被挡住了，剩下的就是对话框里的。 */
const onPage = () => [...document.querySelectorAll<HTMLElement>(`:is(main, .xs-dialog-backdrop) :is(${CONTROLS})`)];

/**
 * 焦点没人接手时，交给这一串里第一个还在、还能按的。
 * 一个不剩时先放在这一页第一个能按的上（stand）。这时画面往往还没换完，焦点没被挪走的话，后面几次照当时的画面重新放。
 */
export function handOver(list: HTMLElement[], turn = 0, stand?: HTMLElement) {
  const here = window.location.href;
  window.setTimeout(() => {
    const now = document.activeElement;
    if (!byKey || (now && now !== document.body && now !== stand) || window.location.href !== here) return;
    const near = list.find(usable);
    const next = near ?? onPage().find(usable);
    if (next && next !== now) {
      next.focus();
      moved = performance.now();
      held = true;
    }
    if (!near && turn + 1 < SETTLE.length) handOver(list, turn + 1, next);
  }, SETTLE[turn]);
}

function remember(target: EventTarget | null) {
  if (!(target instanceof HTMLElement) || target === document.body) return;
  last = target;
  if (!byKey) return;
  around = nearby(target);
  page = window.location.href;
}

if (typeof document !== 'undefined') {
  const watch = new MutationObserver(() => {
    if (!last || last.isConnected) return;
    last = null;
    if (byKey && window.location.href === page) handOver(around);
  });

  window.addEventListener(
    'keydown',
    (event) => {
      if (/^(Shift|Control|Alt|Meta)$/.test(event.key)) return;
      const press = event.key === 'Enter' || event.key === ' ';
      if (press && (event.repeat ? held : event.timeStamp - moved < STALE)) {
        event.preventDefault();
        event.stopImmediatePropagation();
        return;
      }
      if (!event.repeat) held = false;
      if (!byKey) {
        byKey = true;
        watch.observe(document.body, { childList: true, subtree: true });
      }
      // 从点过鼠标换成键盘，或者隔了一会儿才按：旁边的东西可能已经变了，重新看一遍。
      if (press || last !== document.activeElement) remember(document.activeElement);
    },
    true,
  );
  window.addEventListener(
    'pointerdown',
    () => {
      byKey = false;
      watch.disconnect();
    },
    true,
  );
  document.addEventListener('focusin', (event) => remember(event.target));
}
