import {
  Children,
  Fragment,
  isValidElement,
  useCallback,
  useEffect,
  useId,
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
  type CSSProperties,
  type KeyboardEvent,
  type ReactElement,
  type ReactNode,
} from 'react';
import { createPortal } from 'react-dom';
import { Mark } from '../launcher/Glyph';
import { useScheme } from '../scheme';

interface PickOption {
  kind: 'option';
  value: string;
  label: string;
  disabled?: boolean;
}

interface PickGroup {
  kind: 'group';
  label: string;
  options: PickOption[];
}

type PickEntry = PickOption | PickGroup;

function textOf(node: ReactNode): string {
  if (typeof node === 'string' || typeof node === 'number') return String(node);
  if (Array.isArray(node)) return node.map(textOf).join('');
  if (isValidElement<{ children?: ReactNode }>(node)) return textOf(node.props.children);
  return '';
}

function collectEntries(children: ReactNode): PickEntry[] {
  const entries: PickEntry[] = [];
  Children.forEach(children, (child) => {
    if (!isValidElement(child)) return;
    const el = child as ReactElement<{ value?: string | number; label?: string; disabled?: boolean; children?: ReactNode }>;
    if (el.type === Fragment) {
      entries.push(...collectEntries(el.props.children));
      return;
    }
    if (el.type === 'option') {
      const label = textOf(el.props.children);
      const value = el.props.value !== undefined ? String(el.props.value) : label;
      entries.push({ kind: 'option', value, label, disabled: el.props.disabled });
      return;
    }
    if (el.type === 'optgroup') {
      const nested = collectEntries(el.props.children).filter((one): one is PickOption => one.kind === 'option');
      if (nested.length) entries.push({ kind: 'group', label: el.props.label ?? '', options: nested });
    }
  });
  return entries;
}

/** 统一的自绘下拉选择器：兼容原有 <option>/<optgroup> 写法，避免各浏览器内核原生 select 出现双箭头与样式割裂。 */
export function Pick({
  label,
  value,
  boxed = false,
  upward = false,
  inline = false,
  onChange,
  children,
}: {
  label: string;
  value: string;
  boxed?: boolean;
  upward?: boolean;
  inline?: boolean;
  onChange: (value: string) => void;
  children: ReactNode;
}) {
  const { scheme } = useScheme();
  const listId = useId();
  const entries = useMemo(() => collectEntries(children), [children]);
  const flat = useMemo(
    () => entries.flatMap((entry) => (entry.kind === 'option' ? [entry] : entry.options)),
    [entries],
  );
  const current = flat.find((opt) => opt.value === value) ?? flat[0];
  const [open, setOpen] = useState(false);
  const [menuStyle, setMenuStyle] = useState<CSSProperties | null>(null);
  const [side, setSide] = useState<'down' | 'up'>(upward ? 'up' : 'down');
  const triggerRef = useRef<HTMLButtonElement>(null);
  const menuRef = useRef<HTMLDivElement>(null);

  const place = useCallback(() => {
    const btn = triggerRef.current;
    if (!btn) return;
    const rect = btn.getBoundingClientRect();
    const pad = 8;
    const gap = 6;
    const vw = window.innerWidth;
    const vh = window.innerHeight;
    const spaceBelow = vh - rect.bottom - pad - gap;
    const spaceAbove = rect.top - pad - gap;
    const openUp = upward ? spaceAbove >= 140 || spaceAbove > spaceBelow : spaceBelow < 180 && spaceAbove > spaceBelow;
    const availH = Math.max(120, Math.min(320, openUp ? spaceAbove : spaceBelow));
    const minWidth = Math.max(Math.round(rect.width), inline ? 116 : 138);
    const maxWidth = Math.min(280, vw - pad * 2);
    const alignRight = rect.left + minWidth > vw - pad && rect.right - minWidth >= pad;
    const style: CSSProperties = {
      minWidth,
      maxWidth,
      maxHeight: availH,
      ...(alignRight
        ? { right: Math.max(pad, Math.round(vw - rect.right)) }
        : { left: Math.max(pad, Math.min(Math.round(rect.left), vw - minWidth - pad)) }),
      ...(openUp
        ? { bottom: Math.max(pad, Math.round(vh - rect.top + gap)) }
        : { top: Math.max(pad, Math.round(rect.bottom + gap)) }),
    };
    setSide(openUp ? 'up' : 'down');
    setMenuStyle(style);
  }, [inline, upward]);

  useLayoutEffect(() => {
    if (!open) {
      setMenuStyle(null);
      return undefined;
    }
    place();
    return undefined;
  }, [open, place]);

  useLayoutEffect(() => {
    if (!open || !menuStyle) return;
    const menu = menuRef.current;
    const selected = menu?.querySelector<HTMLButtonElement>('[aria-selected="true"]');
    if (menu && selected) {
      menu.scrollTop = Math.max(0, selected.offsetTop - Math.floor((menu.clientHeight - selected.offsetHeight) / 2));
      selected.focus({ preventScroll: true });
    }
  }, [open, menuStyle]);

  useEffect(() => {
    if (!open) return undefined;
    const onPointerDown = (event: PointerEvent) => {
      const target = event.target as Node;
      if (triggerRef.current?.contains(target) || menuRef.current?.contains(target)) return;
      setOpen(false);
    };
    const onKeyDown = (event: globalThis.KeyboardEvent) => {
      if (event.key !== 'Escape') return;
      event.preventDefault();
      event.stopPropagation();
      setOpen(false);
      triggerRef.current?.focus({ preventScroll: true });
    };
    const onScroll = (event: Event) => {
      if (menuRef.current && event.target instanceof Node && menuRef.current.contains(event.target)) return;
      setOpen(false);
    };
    const onResize = () => setOpen(false);
    document.addEventListener('pointerdown', onPointerDown);
    document.addEventListener('keydown', onKeyDown, true);
    window.addEventListener('scroll', onScroll, true);
    window.addEventListener('resize', onResize);
    return () => {
      document.removeEventListener('pointerdown', onPointerDown);
      document.removeEventListener('keydown', onKeyDown, true);
      window.removeEventListener('scroll', onScroll, true);
      window.removeEventListener('resize', onResize);
    };
  }, [open]);

  const choose = (next: string) => {
    setOpen(false);
    triggerRef.current?.focus({ preventScroll: true });
    if (next !== value) onChange(next);
  };

  const onMenuKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    const items = [...(menuRef.current?.querySelectorAll<HTMLButtonElement>('[role="option"]:not(:disabled)') ?? [])];
    if (!items.length) return;
    const at = items.indexOf(document.activeElement as HTMLButtonElement);
    if (event.key === 'ArrowDown') {
      event.preventDefault();
      items[(at + 1 + items.length) % items.length]?.focus();
    } else if (event.key === 'ArrowUp') {
      event.preventDefault();
      items[(at - 1 + items.length) % items.length]?.focus();
    } else if (event.key === 'Home') {
      event.preventDefault();
      items[0]?.focus();
    } else if (event.key === 'End') {
      event.preventDefault();
      items[items.length - 1]?.focus();
    } else if (event.key === 'Tab') {
      setOpen(false);
    }
  };

  const renderOption = (opt: PickOption) => {
    const active = opt.value === value;
    return (
      <button
        key={opt.value}
        type="button"
        role="option"
        aria-selected={active}
        disabled={opt.disabled}
        className="xsw-pick-opt"
        onClick={() => choose(opt.value)}
      >
        <span>{opt.label}</span>
        {active && <Mark name="check" />}
      </button>
    );
  };

  return (
    <span className="xsw-pick" data-boxed={boxed || undefined} data-inline={inline || undefined} data-open={open || undefined}>
      <button
        ref={triggerRef}
        type="button"
        className="xsw-pick-btn"
        aria-label={label}
        aria-haspopup="listbox"
        aria-expanded={open}
        aria-controls={open ? listId : undefined}
        onClick={() => setOpen((was) => !was)}
        onKeyDown={(event) => {
          if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
            event.preventDefault();
            setOpen(true);
          }
        }}
      >
        <span className="xsw-pick-text">{current?.label ?? ''}</span>
        <Mark name="down" />
      </button>
      {open &&
        typeof document !== 'undefined' &&
        createPortal(
          <div
            ref={menuRef}
            id={listId}
            role="listbox"
            aria-label={label}
            className="xs-portal xsw-pick-menu"
            data-xs-scheme={scheme}
            data-side={side}
            style={menuStyle ?? { visibility: 'hidden', top: 0, left: 0 }}
            onKeyDown={onMenuKeyDown}
          >
            {entries.map((entry, idx) =>
              entry.kind === 'option' ? (
                renderOption(entry)
              ) : (
                <div key={`${entry.label}-${idx}`} className="xsw-pick-group" role="group" aria-label={entry.label}>
                  {entry.label && <div className="xsw-pick-group-label">{entry.label}</div>}
                  {entry.options.map(renderOption)}
                </div>
              ),
            )}
          </div>,
          triggerRef.current?.closest('dialog') ?? document.body,
        )}
    </span>
  );
}
