import { useCallback, useEffect, useId, useRef, useState, type FormEvent, type KeyboardEvent, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { PlatformUserAvatar } from '../../../components/platform/PlatformUserAvatar';
import { plainRichGameName } from '../../../shared/richGameName';
import { Swap } from '../controls';
import { Mark } from '../Glyph';

export type Note = {
  text: string;
  tone: 'ok' | 'error' | 'info';
  /** 说的是哪件事，就是 useTask 里 run 的 name。 */
  of?: string;
};

/** 点第一下变成“再点一次”，几秒不点就恢复。给解绑、删除这类不好反悔的动作用。 */
export function ConfirmButton({
  label,
  confirmLabel,
  onConfirm,
  disabled,
  busy,
  className = 'xs-btn xs-btn--outline xs-btn--sm',
  steady = false,
}: {
  label: string;
  confirmLabel: string;
  onConfirm: () => void;
  disabled?: boolean;
  /** 正在做的就是这件事：只换字，不变淡。 */
  busy?: boolean;
  className?: string;
  /** 按钮一直按“再点一次”那句占宽，旁边还有别的按钮、不想让它们移位时用。 */
  steady?: boolean;
}) {
  const [armed, setArmed] = useState(false);
  useEffect(() => {
    if (!armed) return;
    const timer = window.setTimeout(() => setArmed(false), 4000);
    return () => window.clearTimeout(timer);
  }, [armed]);
  return (
    <button
      type="button"
      className={className}
      // 不用 disabled：点完就变成不能点的，键盘焦点会丢。
      aria-disabled={disabled || busy || undefined}
      aria-busy={busy || undefined}
      data-armed={armed || undefined}
      data-twice=""
      onClick={() => {
        if (disabled || busy) return;
        if (!armed) {
          setArmed(true);
          return;
        }
        setArmed(false);
        onConfirm();
      }}
    >
      {steady ? <Swap words={[label, confirmLabel]} now={armed ? confirmLabel : label} /> : armed ? confirmLabel : label}
    </button>
  );
}

/**
 * 会换字的按钮：正在做的就是它，换成“正在……”，不变淡；别处在忙，它只是不能点。
 * 不用 disabled：点完就变成不能点的，键盘焦点会丢。
 */
export function TaskButton({
  words,
  look = 'xs-btn--outline xs-btn--sm',
  off,
  working = false,
  submit = false,
  onClick,
}: {
  /** 平时的字，和正在做时的字。 */
  words: [string, string];
  look?: string;
  /** 现在不能点，自己正在做的时候也算。 */
  off: boolean;
  working?: boolean;
  /** 表单的提交按钮。按回车提交不经过这里，忙的时候由表单那边拦。 */
  submit?: boolean;
  onClick?: () => void;
}) {
  return (
    <button
      type={submit ? 'submit' : 'button'}
      className={`xs-btn ${look}`}
      aria-disabled={off || undefined}
      aria-busy={working || undefined}
      onClick={() => {
        if (!off) onClick?.();
      }}
    >
      <Swap words={words} now={words[working ? 1 : 0]} />
    </button>
  );
}

/**
 * 一节里的操作共用一个“正在忙”和一句结果。出错时原样显示服务器说的话。
 * name 是这件事的名字：doing 是正在做的那件，note.of 是结果说的那件，按钮和小表靠它认出是不是自己的。
 */
export function useTask() {
  const [doing, setDoing] = useState('');
  const [note, setNote] = useState<Note | null>(null);
  const running = useRef(false);
  const run = useCallback(async (action: () => Promise<unknown>, done: string, name = 'task'): Promise<boolean> => {
    // 按钮不用 disabled，忙的时候也点得到，表单还能按回车，都在这里拦住。
    if (running.current) return false;
    running.current = true;
    setDoing(name);
    setNote(null);
    try {
      await action();
      setNote({ text: done, tone: 'ok', of: name });
      return true;
    } catch (reason) {
      setNote({ text: reason instanceof Error ? reason.message : String(reason), tone: 'error', of: name });
      return false;
    } finally {
      running.current = false;
      setDoing('');
    }
  }, []);
  return { busy: doing !== '', doing, note, run, setNote };
}

export function NoteLine({ note }: { note: Note | null }) {
  if (!note) return null;
  return (
    <p className="xs-acct-notice" data-tone={note.tone} role={note.tone === 'error' ? 'alert' : 'status'}>
      {note.text}
    </p>
  );
}

/** 图块里的那个字。游戏昵称可能带颜色标签，也可能以符号开头，都跳过。 */
export function initialOf(name: string): string {
  const plain = plainRichGameName(name);
  return plain.match(/[\p{L}\p{N}]/u)?.[0] ?? Array.from(plain)[0] ?? '?';
}

/** 星枢账号的头像。和别处的图块一样是方的，字也用同一种。 */
export function Avatar({ of, color, size }: { of: { displayName?: string | null; username?: string | null; avatarUrl?: string | null; avatarColor?: string | null }; color?: string; size: number }) {
  return (
    <PlatformUserAvatar
      name={of.displayName || of.username || ''}
      avatarUrl={of.avatarUrl}
      avatarColor={color ?? of.avatarColor}
      size={size}
      style={{ borderRadius: Math.round(size * 0.26), fontFamily: 'var(--xs-font-serif)', fontWeight: 900 }}
    />
  );
}

/**
 * 账号、模组、收藏共用的一行：图块在左，名字和说明排在一起，操作在右边对齐成一条线。
 * 给了 to，整行都能点进去；给了 onToggle，点整行展开或收起。右边的按钮压在上面，点它不会跟着动。
 */
export function ItemRow({
  art,
  name,
  marks,
  line,
  to,
  open,
  onToggle,
  small = false,
  picked = false,
  children,
}: {
  art: ReactNode;
  name: ReactNode;
  marks?: ReactNode;
  line?: ReactNode;
  to?: string;
  open?: boolean;
  onToggle?: () => void;
  /** 模组、收藏这类清单用矮一些的行，和模组页一样。 */
  small?: boolean;
  /** 正在改这一行。 */
  picked?: boolean;
  children?: ReactNode;
}) {
  return (
    <div className={`xs-acct-item${small ? ' xs-acct-item--sm' : ''}`} data-picked={picked || undefined}>
      <span className="xs-acct-item-art" aria-hidden="true">
        {art}
      </span>
      <div className="xs-acct-item-text" title={small ? [name, line].filter((part) => typeof part === 'string').join('\n') || undefined : undefined}>
        <span className="xs-acct-item-name">
          {to ? (
            <Link className="xs-acct-go" to={to}>
              {name}
            </Link>
          ) : onToggle ? (
            <button type="button" className="xs-acct-go" aria-expanded={open} onClick={onToggle}>
              {name}
            </button>
          ) : (
            <span>{name}</span>
          )}
          {marks}
          {(to || onToggle) && <Mark name={to ? 'go' : 'down'} />}
        </span>
        {line && <span className="xs-acct-item-line">{line}</span>}
      </div>
      {children && <div className="xs-acct-item-side">{children}</div>}
    </div>
  );
}

/** 很长的清单先只列前几个，要看再展开。 */
export function MoreRows({ total, shown, all, onToggle, zh }: { total: number; shown: number; all: boolean; onToggle: () => void; zh: boolean }) {
  if (total <= shown) return null;
  return (
    <button type="button" className="xs-link xs-acct-more" aria-expanded={all} onClick={onToggle}>
      {all ? (zh ? '收起' : 'Show fewer') : zh ? `查看全部 ${total} 个` : `Show all ${total}`}
    </button>
  );
}

/** 还没读到时先占位，行高和真的一样，读到以后下面的东西不会跳。 */
export function BlankRows({ rows, label, small = false }: { rows: number; label: string; small?: boolean }) {
  return (
    <div className="xs-rows" role="status" aria-label={label}>
      {Array.from({ length: rows }, (_, index) => (
        <div className={`xs-acct-item xs-acct-item--blank${small ? ' xs-acct-item--sm' : ''}`} key={index} aria-hidden="true">
          <span className="xs-acct-item-art" />
          <i style={{ width: `${46 - index * 9}%` }} />
        </div>
      ))}
    </div>
  );
}

/** 浏览器查出来的问题，换成一句能照着改的话。标签里括号中的补充说明不念进去。 */
function problemOf(input: HTMLInputElement, label: string, zh: boolean): string {
  const { validity } = input;
  const name = label.replace(/\s*[（(].*$/, '');
  if (validity.valueMissing) return zh ? `请填写${name}。` : `${name}: this is needed.`;
  if (validity.tooShort) return zh ? `至少需要 ${input.minLength} 个字符，现在是 ${input.value.length} 个。` : `At least ${input.minLength} characters; there are ${input.value.length} now.`;
  if (validity.typeMismatch && input.type === 'email') return zh ? '邮箱的格式不正确，应类似 name@example.com。' : 'That is not an email address, such as name@example.com.';
  if (validity.typeMismatch) return zh ? '请填写完整的网址，以 https:// 开头。' : 'Give the full address, starting with https://.';
  return input.title || input.validationMessage;
}

/**
 * 表单里的一格：标签、输入框、说明。
 * 填错时原因写在这一格下面，不用浏览器自己的气泡；读屏软件念到输入框时会一起念出来。
 */
export function Field({
  label,
  hint,
  error,
  wide = false,
  zh,
  children,
}: {
  label: string;
  hint?: ReactNode;
  error?: string;
  /** 占满一整行。 */
  wide?: boolean;
  zh: boolean;
  children: (control: { id: string; 'aria-invalid': true | undefined; 'aria-describedby': string | undefined }) => ReactNode;
}) {
  const id = useId();
  const box = useRef<HTMLDivElement>(null);
  const [problem, setProblem] = useState('');
  const shown = problem || error;
  // 填好了，旧的提示就消失。值也可能是程序填的（页面网址跟着名称变），那时没有输入事件，所以每次画完都看一眼。
  useEffect(() => {
    if (problem && !box.current?.querySelector(':invalid')) setProblem('');
  });
  return (
    <div
      ref={box}
      className="xs-acct-field"
      data-wide={wide || undefined}
      onInvalidCapture={(event) => {
        event.preventDefault();
        const input = event.target as HTMLInputElement;
        setProblem(problemOf(input, label, zh));
        // 拦下气泡以后，浏览器不再帮忙把光标放到第一个有问题的格子里。
        if (!document.activeElement?.matches(':invalid') || !input.form?.contains(document.activeElement)) input.focus();
      }}
      onInput={() => setProblem('')}
    >
      <label htmlFor={id}>{label}</label>
      {children({ id, 'aria-invalid': shown ? true : undefined, 'aria-describedby': shown ? `${id}-problem` : hint ? `${id}-hint` : undefined })}
      {shown ? (
        <p className="xs-acct-problem" id={`${id}-problem`} role="alert">
          <span className="xs-preset-mark" aria-hidden="true" />
          {shown}
        </p>
      ) : (
        hint && <small id={`${id}-hint`}>{hint}</small>
      )}
    </div>
  );
}

/** 没通过时，光标回到有问题的那一格；说的不是哪一格，就停在提交按钮上，按回车可以再试。 */
export function useProblemFocus(error: string) {
  const form = useRef<HTMLFormElement>(null);
  useEffect(() => {
    const box = form.current;
    if (!error || !box) return;
    const wrong = box.querySelector<HTMLElement>('[aria-invalid="true"]');
    if (wrong) wrong.focus();
    // 对话框的按钮一直留在底边，不用滚；页面里的小表要滚到看得见按钮和它旁边的那句话。
    else box.querySelector<HTMLElement>('[type="submit"]')?.focus({ preventScroll: Boolean(box.closest('.xs-dialog')) });
  }, [error]);
  return form;
}

/** 在原处展开的一张小表：回车提交，Esc 收起。 */
export function InlineForm({ inset = false, error, onSubmit, onCancel, children }: { inset?: boolean; error: string; onSubmit: () => void; onCancel: () => void; children: ReactNode }) {
  const form = useProblemFocus(error);
  return (
    <form
      ref={form}
      className={`xs-acct-form${inset ? ' xs-acct-form--inset' : ''}`}
      data-update-form
      onSubmit={(event: FormEvent) => {
        event.preventDefault();
        onSubmit();
      }}
      onKeyDown={(event: KeyboardEvent) => {
        if (event.key !== 'Escape' || event.nativeEvent.isComposing) return;
        event.stopPropagation();
        onCancel();
      }}
    >
      {children}
    </form>
  );
}

/** 小表收起以后，把键盘焦点还给打开它的那个按钮。人已经走到别的按钮上了（比如改着名字去选另一个方案），就不抢回来。 */
export function useReturnFocus(open: boolean) {
  const opener = useRef<HTMLButtonElement>(null);
  const wasOpen = useRef(open);
  useEffect(() => {
    const now = document.activeElement;
    if (wasOpen.current && !open && (!now || now === document.body)) opener.current?.focus();
    wasOpen.current = open;
  }, [open]);
  return opener;
}
