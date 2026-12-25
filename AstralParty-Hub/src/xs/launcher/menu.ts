import { useEffect, useRef, useState } from 'react';

/**
 * 点按钮弹出来的小菜单，几处共用同一套手感：
 * 打开后焦点进第一项，上下键移动，按 Esc 或点别处收起，焦点回到按钮上。
 */
export function useMenu() {
  const [open, setOpen] = useState(false);
  const host = useRef<HTMLDivElement>(null);
  /** 收起来，焦点回到按钮上。选了一项以后用。 */
  const close = () => {
    setOpen(false);
    host.current?.querySelector<HTMLElement>('[aria-haspopup]')?.focus({ preventScroll: true });
  };

  useEffect(() => {
    if (!open) return;
    const box = host.current;
    const items = () => [...(box?.querySelectorAll<HTMLElement>('[role="menuitem"]') ?? [])].filter((item) => !item.matches(':disabled'));
    items()[0]?.focus({ preventScroll: true });
    const onPointerDown = (event: PointerEvent) => {
      if (box && !box.contains(event.target as Node)) setOpen(false);
    };
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        event.preventDefault();
        setOpen(false);
        box?.querySelector<HTMLElement>('[aria-haspopup]')?.focus({ preventScroll: true });
        return;
      }
      if (event.key === 'Tab') {
        setOpen(false);
        return;
      }
      const list = items();
      const at = list.indexOf(document.activeElement as HTMLElement);
      const next = { ArrowDown: (at + 1) % list.length, ArrowUp: (at - 1 + list.length) % list.length, Home: 0, End: list.length - 1 }[event.key];
      if (next === undefined || !list.length) return;
      event.preventDefault();
      list[next]?.focus();
    };
    document.addEventListener('pointerdown', onPointerDown);
    window.addEventListener('keydown', onKeyDown);
    return () => {
      document.removeEventListener('pointerdown', onPointerDown);
      window.removeEventListener('keydown', onKeyDown);
    };
  }, [open]);

  return { open, setOpen, close, host };
}
