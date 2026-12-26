import { useEffect, useId, useRef, useState, type ReactNode } from 'react';
import { useZh } from '../shell';
import { TwoStep } from '../TwoStep';
import { lengthOf } from './edits';
import type { Said } from './useSaving';
import { handFocus } from '../focus';
import './form.css';

/** 要填写的东西都用这一套：一项一项的输入框、保存的那一排、选文件的地方、能收起来的清单。 */

interface Control {
  id: string;
  'aria-invalid': true | undefined;
  'aria-describedby': string | undefined;
}

/** 一项：名字、能填多少字、哪里没填对、说明。输入框自己画，把 control 展开放在它身上。 */
export function Field({ label, text = '', most, trouble, hint, children }: {
  label: string;
  /** 和 most 一起用，名字右边写“12/240”。 */
  text?: string;
  most?: number;
  trouble?: string;
  hint?: ReactNode;
  children: (control: Control) => ReactNode;
}) {
  const id = useId();
  const used = most ? lengthOf(text) : 0;
  return (
    <div className="xsw-field xsf-field">
      <span className="xsf-label">
        <label htmlFor={id}>{label}</label>
        {most !== undefined && <span className="xsf-count" data-over={used > most || undefined}>{used}/{most}</span>}
      </span>
      {children({ id, 'aria-invalid': trouble ? true : undefined, 'aria-describedby': [trouble && `${id}-bad`, hint && `${id}-hint`].filter(Boolean).join(' ') || undefined })}
      {trouble && <small id={`${id}-bad`} className="xsf-bad" role="alert">{trouble}</small>}
      {hint && <small id={`${id}-hint`}>{hint}</small>}
    </div>
  );
}

/** 保存的结果。读屏软件要求这一行先在页面上，话是后写进去的，所以没有话时也留着。 */
export function Result({ said }: { said: Said | null }) {
  return (
    <>
      <p className="xsf-said" role="status">{said?.good ? said.text : ''}</p>
      {said && !said.good && <p className="xsw-error xsf-failed" role="alert">{said.text}</p>}
    </>
  );
}

/**
 * 表单最后一排：保存、撤销改动、结果。
 * 没有改动时按钮不能用，但不用 disabled：那样按钮一变灰，键盘的焦点就丢了。
 */
export function SaveRow({ label, busyLabel, dirty, busy, said, onUndo, children }: {
  label: string;
  busyLabel?: string;
  dirty: boolean;
  busy: boolean;
  said: Said | null;
  onUndo?: () => void;
  children?: ReactNode;
}) {
  const zh = useZh();
  const main = useRef<HTMLButtonElement>(null);
  return (
    <div className="xsf-save">
      <button ref={main} type="submit" className="xs-btn xs-btn--primary" aria-disabled={!dirty || busy || undefined} aria-busy={busy || undefined}>
        {busy ? (busyLabel ?? (zh ? '正在保存…' : 'Saving…')) : label}
      </button>
      {onUndo && dirty && !busy && <TwoStep className="xs-btn xs-btn--quiet" label={zh ? '撤销改动' : 'Undo changes'} sure={zh ? '确定撤销？' : 'Undo them?'} onSure={() => { onUndo(); main.current?.focus(); }} />}
      {children}
      <Result said={said} />
    </div>
  );
}

/** 长的清单先列这么多，其余点开看。 */
const FEW = 5;

/** 一行一行的清单。keep：排在后面也不收起来的，比如正在修改的。点了“显示全部”，焦点放到新出现的第一条上。 */
export function Rows<T>({ list, more, keep, children }: { list: readonly T[]; more: string; keep?: (entry: T) => boolean; children: (entry: T, i: number) => ReactNode }) {
  const [all, setAll] = useState(false);
  const box = useRef<HTMLUListElement>(null);
  useEffect(() => {
    const next = all && box.current?.children[FEW];
    if (!(next instanceof HTMLElement)) return;
    next.tabIndex = -1;
    handFocus(next);
  }, [all]);
  const shown = all ? list : list.filter((entry, i) => i < FEW || keep?.(entry));
  return (
    <>
      <ul ref={box} className="xsf-rows">{shown.map(children)}</ul>
      {shown.length < list.length && <button type="button" className="xs-btn xs-btn--outline" onClick={() => setAll(true)}>{more}</button>}
    </>
  );
}

interface Pick {
  accept: string;
  multiple?: boolean;
  disabled?: boolean;
  onPick: (files: File[]) => void;
}

/** 真正的文件选择框看不见，但键盘和读屏软件用的就是它。选完清空，再选同一个文件也有反应。正在上传时点了没有反应，但焦点还留在这里。 */
function PickInput({ accept, multiple, disabled, onPick, trouble }: Pick & { trouble?: string }) {
  return (
    <input
      type="file"
      className="xs-sr"
      accept={accept}
      multiple={multiple}
      aria-disabled={disabled || undefined}
      aria-invalid={trouble ? true : undefined}
      aria-describedby={trouble || undefined}
      onClick={(event) => disabled && event.preventDefault()}
      onChange={(event) => {
        const files = Array.from(event.target.files ?? []);
        event.target.value = '';
        if (files.length) onPick(files);
      }}
    />
  );
}

/** 选文件的按钮。main 是这一屏里最主要的那个；trouble 是写着哪里不对的那一行的 id。 */
export function PickButton({ children, main = false, trouble, ...pick }: Pick & { children: ReactNode; main?: boolean; trouble?: string }) {
  return (
    <label className={`xs-btn ${main ? 'xs-btn--primary' : 'xs-btn--outline'} xsf-pick`} data-off={pick.disabled || undefined}>
      <PickInput {...pick} trouble={trouble} />
      {children}
    </label>
  );
}

/** 放文件的一块地方：点一下选择，也可以把文件拖进来。trouble 是写着哪里不对的那一行的 id。 */
export function PickArea({ children, className = 'xsf-drop', full = false, trouble, ...pick }: Pick & { children: ReactNode; className?: string; full?: boolean; trouble?: string }) {
  const [over, setOver] = useState(false);
  return (
    <label
      className={className}
      data-full={full || undefined}
      data-over={over || undefined}
      data-off={pick.disabled || undefined}
      onDragOver={(event) => {
        event.preventDefault();
        if (!pick.disabled) setOver(true);
      }}
      onDragLeave={(event) => {
        // 从外框移到里面的字上也会收到一次，那不算离开。
        if (!event.currentTarget.contains(event.relatedTarget as Node | null)) setOver(false);
      }}
      onDrop={(event) => {
        event.preventDefault();
        setOver(false);
        const files = Array.from(event.dataTransfer.files);
        if (files.length && !pick.disabled) pick.onPick(files);
      }}
    >
      <PickInput {...pick} trouble={trouble} />
      {children}
    </label>
  );
}
