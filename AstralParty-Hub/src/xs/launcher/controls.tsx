import { Fragment, useEffect, useId, useState, type CSSProperties, type ReactNode } from 'react';

/**
 * 设置类页面共用的几种行：带开关的一行、几选一、滑块。
 * 都是列表行，行与行之间一条细线。
 */

/** 会换字的按钮文字：几种说法叠在同一处，按钮按最长的那句占宽，换字时旁边的东西不动。 */
export function Swap({ words, now }: { words: string[]; now: string }) {
  const all = words.includes(now) ? words : [...words, now];
  return (
    <span className="xs-swap">
      {all.map((word) => (
        <span key={word} data-on={word === now || undefined}>
          {word}
        </span>
      ))}
    </span>
  );
}

/**
 * 一两行的说明：放不下一行时，从最靠中间的逗号或句号断开，不把一个词拆成两半。
 * 标点离中间太远（“开启后，……”）就照常折行，免得头一行只剩几个字；长的、自己分了行的不管。
 */
export function Halves({ text }: { text: string }) {
  const middle = text.length / 2;
  const cut = [...text.matchAll(/[，。；：！？](?!$)/g)]
    .map((mark) => mark.index + 1)
    .sort((a, b) => Math.abs(a - middle) - Math.abs(b - middle))[0];
  if (!cut || text.length > 70 || text.includes('\n') || Math.abs(cut - middle) > text.length * 0.17) return <>{text}</>;
  return (
    <>
      <span className="xs-half">{text.slice(0, cut)}</span>
      <span className="xs-half">{text.slice(cut)}</span>
    </>
  );
}

/**
 * 几句连着的说明：先从两句之间换行，一句太长再从标点处断开，句子里的模组名不会拆成两半。
 * 标点之间还是放不下时，从“……后”的后面、“暂不支持”的前面断开，免得标点单独占一行。
 */
export function Sentences({ texts, zh }: { texts: string[]; zh: boolean }) {
  return texts.map((text, index) => (
    <Fragment key={text}>
      {index > 0 && !zh && ' '}
      <span className="xs-half">
        {text.split(/(?<=(?:更新|适配|插件)后)|(?=暂不支持)/).map((part, at) => (
          <Fragment key={at}>
            {at > 0 && <wbr />}
            {part}
          </Fragment>
        ))}
      </span>
    </Fragment>
  ));
}

export function SettingRow({
  title,
  note,
  children,
  stack = false,
}: {
  title: ReactNode;
  note?: ReactNode;
  children?: ReactNode;
  /** 右边的东西太宽时，放到说明下面一行。 */
  stack?: boolean;
}) {
  return (
    <div className={`xs-row xs-set-row${stack ? ' is-stack' : ''}`}>
      <div className="xs-row-main">
        <span className="xs-row-title">{title}</span>
        {note && <span className="xs-row-note">{typeof note === 'string' ? <Halves text={note} /> : note}</span>}
      </div>
      {children && <div className="xs-set-side">{children}</div>}
    </div>
  );
}

/** 带开关的一行。不能点时不用 disabled：那样刚点完的开关会丢掉键盘焦点，也没说为什么不能点。 */
export function SwitchRow({
  title,
  note,
  why = '',
  held = '',
  checked,
  disabled,
  onChange,
}: {
  title: string;
  note?: ReactNode;
  /** 不能点的原因，写了就不能点，说明换成它。 */
  why?: string;
  /** 只是这一会儿不能点的原因，指着时才说，不去换掉说明。 */
  held?: string;
  checked: boolean;
  /** 正在处理，不用说原因。 */
  disabled?: boolean;
  onChange: (next: boolean) => void;
}) {
  const id = useId();
  const say = why || note;
  const off = Boolean(why || held || disabled);
  return (
    <SettingRow title={title} note={say ? <span id={id}>{typeof say === 'string' ? <Halves text={say} /> : say}</span> : undefined}>
      <button
        type="button"
        className="xs-switch"
        role="switch"
        aria-checked={checked}
        aria-label={title}
        aria-describedby={say ? id : undefined}
        aria-disabled={off || undefined}
        title={why ? undefined : held || undefined}
        onClick={() => {
          if (!off) onChange(!checked);
        }}
      >
        <span className="xs-switch-track" />
      </button>
    </SettingRow>
  );
}

/**
 * 几选一：一个框里排几项，选中的那项和导航一样，前面一个粉色方点。第三个值是跟在后面的灰色小字，比如“限时”。
 * disabled 是这一会儿不能换，键盘焦点还留在原处。
 */
export function Choice<T extends string>({
  label,
  value,
  options,
  disabled,
  onChange,
}: {
  label: string;
  value: T;
  options: Array<[T, string, string?]>;
  disabled?: boolean;
  onChange: (next: T) => void;
}) {
  return (
    <div className="xs-seg" role="group" aria-label={label}>
      {options.map(([id, text, hint]) => (
        <button
          key={id}
          type="button"
          aria-pressed={value === id}
          aria-disabled={disabled || undefined}
          onClick={() => {
            if (!disabled && value !== id) onChange(id);
          }}
        >
          <span className="xs-dot" aria-hidden="true" />
          <span className="xs-hold" data-label={text}>
            {text}
          </span>
          {hint && <small className="xs-seg-hint">{hint}</small>}
        </button>
      ))}
    </div>
  );
}

/** 拖动时只改显示的数字，松手才保存，不会拖一下存几十次。 */
export function Range({
  label,
  value,
  min,
  max,
  unit = '%',
  text,
  disabled,
  live = false,
  onCommit,
}: {
  label: string;
  value: number;
  min: number;
  max: number;
  unit?: string;
  /** 滑块上的数不是给人看的那个时，显示成什么。 */
  text?: (value: number) => string;
  disabled?: boolean;
  /** 改动只影响本机界面、很便宜时，拖动过程中就生效。 */
  live?: boolean;
  onCommit: (next: number) => void;
}) {
  const [draft, setDraft] = useState(value);
  useEffect(() => setDraft(value), [value]);
  const commit = () => {
    if (draft !== value) onCommit(draft);
  };
  return (
    <span className="xs-range">
      <input
        type="range"
        className="xs-slider"
        aria-label={label}
        min={min}
        max={max}
        value={draft}
        aria-valuetext={text?.(draft)}
        disabled={disabled}
        style={{ '--xs-range-fill': `calc(9px + (100% - 18px) * ${max > min ? (draft - min) / (max - min) : 0})` } as CSSProperties}
        onChange={(event) => {
          const next = Number(event.target.value);
          setDraft(next);
          if (live) onCommit(next);
        }}
        onPointerUp={commit}
        onKeyUp={commit}
        onBlur={commit}
      />
      <span className="xs-range-value">
        {text ? text(draft) : `${draft}${unit}`}
      </span>
    </span>
  );
}

export function formatBytes(bytes: number): string {
  if (!Number.isFinite(bytes) || bytes <= 0) return '0 B';
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  if (bytes < 1024 * 1024 * 1024) return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
  return `${(bytes / (1024 * 1024 * 1024)).toFixed(2)} GB`;
}
