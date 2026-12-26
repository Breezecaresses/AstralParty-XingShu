import { useLayoutEffect, useRef, type MouseEvent, type ReactNode } from 'react';
import { Mark } from '../launcher/Glyph';
import { useScheme } from '../scheme';
import { handFocus, mainSpot } from './focus';
import { useZh } from './shell';
import { notYet } from './twice';

/** 旧一点的浏览器（iOS 15.3 及更早）不认识 dialog：当成普通的一块，盖在页面上面。 */
const plain = typeof HTMLDialogElement === 'undefined' || !('showModal' in HTMLDialogElement.prototype);

/** 是不是点在弹窗外面。弹窗自己的滚动条算里面。 */
function outside({ target, currentTarget, clientX, clientY }: MouseEvent<HTMLDialogElement>) {
  if (target !== currentTarget) return false;
  const { left, right, top, bottom } = currentTarget.getBoundingClientRect();
  return clientX < left || clientX > right || clientY < top || clientY > bottom;
}

/**
 * 弹窗。用浏览器自带的 dialog：背后的页面点不到，焦点出不去，按 Esc 关闭，关掉以后焦点回到原来的按钮上。
 * busy 时不让关，免得提交到一半把填的东西丢了。
 */
export function Dialog({ title, lead, busy = false, wide = false, onClose, children }: {
  title: string;
  lead?: ReactNode;
  busy?: boolean;
  wide?: boolean;
  onClose: () => void;
  children: ReactNode;
}) {
  const zh = useZh();
  const { scheme } = useScheme();
  const ref = useRef<HTMLDialogElement>(null);
  /** 是页面在收起它，不是浏览器自己关的。 */
  const leaving = useRef(false);
  /** 这一下是在弹窗外面按下的。 */
  const pressed = useRef(false);
  const opened = useRef(0);

  // 要在弹窗离开页面之前关掉它，浏览器才会把焦点还给原来的按钮。useEffect 的收尾太晚了。
  useLayoutEffect(() => {
    const dialog = ref.current;
    if (!dialog || dialog.open) return;
    leaving.current = false;
    opened.current = performance.now();
    if (plain) dialog.setAttribute('open', '');
    else dialog.showModal();
    return () => {
      leaving.current = true;
      if (dialog.open && !plain) dialog.close();
      // 原来的按钮可能已经没有了，比如登录以后的“登录”：下面还有弹窗的交给它，没有的交给正文。
      setTimeout(() => handFocus(document.querySelector<HTMLElement>('dialog[open] button') ?? mainSpot()));
    };
  }, []);

  return (
    <dialog
      ref={ref}
      className={`xs-portal xsw-dialog${wide ? ' xsw-dialog--wide' : ''}${plain ? ' xsw-dialog--plain' : ''}`}
      data-xs-scheme={scheme}
      aria-labelledby="xsw-dialog-title"
      aria-busy={busy || undefined}
      onCancel={(event) => {
        if (event.target !== event.currentTarget) return; // 选文件时点了“取消”，也会传到这里
        event.preventDefault();
        if (!busy) onClose();
      }}
      // 连着按两次 Esc，浏览器会不问一声就把它关掉。还在提交的重新打开，不然出了错也看不见。
      onClose={(event) => {
        if (leaving.current || event.target !== event.currentTarget || event.currentTarget.open) return;
        if (busy) event.currentTarget.showModal();
        else onClose();
      }}
      // 按下和松开都在外面才关：在输入框里选字，拖到外面才松手，弹窗不会关掉。
      // 要等到松开以后：按下就关的话，手机上这一下会点到后面的页面。
      onPointerDown={(event) => {
        pressed.current = outside(event);
      }}
      onClickCapture={(event) => notYet(event, opened.current)}
      onClick={(event) => {
        if (pressed.current && outside(event) && !busy) onClose();
        pressed.current = false;
      }}
    >
      <div className="xsw-dialog-body">
        <header className="xsw-dialog-head">
          <h2 id="xsw-dialog-title" className="xs-h-page">{title}</h2>
          <button type="button" className="xsw-icon-btn" disabled={busy} onClick={onClose} aria-label={zh ? '关闭' : 'Close'}>
            <Mark name="close" />
          </button>
        </header>
        {lead && <p className="xsw-dialog-lead">{lead}</p>}
        {children}
      </div>
    </dialog>
  );
}
