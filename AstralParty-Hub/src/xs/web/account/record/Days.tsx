import { memo, useLayoutEffect, useMemo, useRef, useState, type CSSProperties, type KeyboardEvent, type SyntheticEvent } from 'react';
import { useZh } from '../../shell';
import { oncePerPress, pacer } from '../../twice';
import { columnsOf, dateOf, dayTold, leadIn, levelOf, monthsOf, stepFrom, weekOf } from './facts';

export interface OneDay {
  count: number;
  /** 名片上只有局数，没有输赢。 */
  wins?: number;
  decided?: number;
}

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** 事件落在哪一天的格子上。 */
const dayAt = ({ target }: SyntheticEvent) => {
  const cell = target instanceof Element ? target.closest<HTMLElement>('[data-d]') : null;
  return cell ? Number(cell.dataset.d) : null;
};

/** 横着滑的时候，被左边切掉一截的月份名不显示。写名字的那一格没有宽度，只看左边。 */
function hideCut(box: HTMLElement) {
  const edge = box.getBoundingClientRect().left;
  const names = Array.from(box.querySelectorAll('.xsr-months > span'), (name) => ({ name, cut: name.getBoundingClientRect().left < edge }));
  for (const { name, cut } of names) name.toggleAttribute('data-cut', cut);
}

/**
 * 一年的日历：一天一格，一列一个星期，打得越多颜色越深。
 * onDay 有值时，有对局的日子是按钮，整张日历只占一个 Tab 位，方向键在有对局的日子之间走。
 * 指着哪一天由 onPoint 交出去：三百多个格子不跟着重画。
 */
export const Days = memo(function Days({ start, days, day, today, label, onDay, onPoint }: {
  /** 第一天是哪一天（playerProfile 的日序号）。 */
  start: number;
  days: readonly OneDay[];
  /** 选中的那一天。 */
  day?: number;
  today: number;
  /** 念出来的名字。 */
  label: string;
  onDay?: (day: number) => void;
  onPoint: (day: number | null) => void;
}) {
  const zh = useZh();
  const pan = useRef<HTMLDivElement>(null);
  const [cursor, setCursor] = useState<number>();
  // 手机和平板上横着滑：先停在选中的那一天，没有选的停在最后一天。只在换了时段时停一次，点日子的时候不跟着动。
  useLayoutEffect(() => {
    const box = pan.current;
    if (!box) return;
    const edge = box.getBoundingClientRect();
    const held = box.querySelector('[aria-pressed="true"]')?.getBoundingClientRect();
    const last = box.querySelector('.xsr-grid > :last-child')?.getBoundingClientRect();
    if (held) box.scrollLeft += held.left + held.width / 2 - edge.left - box.clientWidth / 2;
    else if (last) box.scrollLeft += last.right + parseFloat(getComputedStyle(box).paddingRight) - edge.right;
    hideCut(box);
  }, [start]);
  const on = useMemo(() => days.flatMap(({ count }, i) => (count ? [start + i] : [])), [days, start]);
  const months = useMemo(() => monthsOf(start, days.length), [start, days.length]);
  const stop = cursor !== undefined && on.includes(cursor) ? cursor : day ?? on[on.length - 1];
  const lead = leadIn(start);
  /** 再点一下是取消。双击的第二下不算，不然等于没有选。 */
  const [soon] = useState(pacer);
  const pressed = useRef<number | null>(null);

  const keys = (event: KeyboardEvent<HTMLDivElement>) => {
    oncePerPress(event);
    const from = dayAt(event);
    if (from === null || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
    const next = stepFrom(from, event.key, on);
    if (next === undefined) {
      if (/^(?:Arrow|Home$|End$)/u.test(event.key)) event.preventDefault();
      return;
    }
    event.preventDefault();
    event.currentTarget.querySelector<HTMLElement>(`[data-d="${next}"]`)?.focus();
  };

  return (
    <div className="xsr-days" style={{ '--weeks': columnsOf(start, days.length) } as CSSProperties}>
      <div className="xsr-week" aria-hidden="true">{(zh ? ['一', '三', '五', '日'] : ['Mon', 'Wed', 'Fri', 'Sun']).map((name) => <span key={name}>{name}</span>)}</div>
      <div ref={pan} className="xsr-pan" onScroll={(event) => hideCut(event.currentTarget)}>
        <div className="xsr-months" aria-hidden="true">
          {months.map(({ col, month }) => <span key={col} style={{ gridColumn: col + 1 }}>{zh ? `${month + 1} 月` : MONTHS[month]}</span>)}
        </div>
        <div
          className="xsr-grid"
          role={onDay ? 'group' : 'img'}
          aria-label={label}
          onPointerOver={(event) => onPoint(dayAt(event))}
          onPointerLeave={() => onPoint(null)}
          onFocus={(event) => {
            const at = dayAt(event);
            onPoint(at);
            if (at !== null) setCursor(at);
          }}
          onBlur={() => onPoint(null)}
          onKeyDown={onDay && keys}
          onClick={onDay && ((event) => {
            const at = dayAt(event);
            if (at === null || !days[at - start]?.count) return;
            const again = soon(event.timeStamp) && pressed.current === at;
            pressed.current = at;
            if (!again) onDay(at);
          })}
        >
          {days.map((one, i) => {
            const at = start + i;
            const common = { 'data-d': at, 'data-l': levelOf(one.count) || undefined, style: i ? undefined : { gridRow: lead + 1 } };
            return one.count && onDay ? (
              <button
                key={at}
                type="button"
                {...common}
                tabIndex={at === stop ? 0 : -1}
                aria-pressed={at === day}
                aria-label={`${dateOf(at, today, zh)}${zh ? '，' : ', '}${weekOf(at, zh)}${zh ? '，' : ', '}${dayTold(one, zh)}`}
              />
            ) : <i key={at} {...common} />;
          })}
        </div>
      </div>
    </div>
  );
});

/** 颜色深浅怎么看。 */
export function Legend() {
  const zh = useZh();
  return (
    <span className="xsr-legend" aria-hidden="true">
      {zh ? '少' : 'Fewer'}
      {[0, 1, 2, 3, 4].map((level) => <i key={level} data-l={level || undefined} />)}
      {zh ? '多' : 'More'}
    </span>
  );
}
