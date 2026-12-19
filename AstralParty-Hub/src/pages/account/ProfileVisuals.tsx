import { memo, useEffect, useRef, useState, type CSSProperties, type KeyboardEvent, type Ref } from 'react';
import { CalendarDays, Crown, Play, TrendingUp } from 'lucide-react';
import { Link } from 'react-router-dom';
import { useTranslation } from '../../i18n';
import { characterName } from '../../shared/gameLibrary';
import { profileEmotes, profileIcon } from '../../shared/profileArt';
import type { Outcome } from '../../shared/personalStats';
import { DAY_MS, profileReplayPath } from '../../shared/playerProfile';
import { GameImage } from '../player/LibraryUI';

export function dayText(day: number) {
  return new Date(day * DAY_MS).toISOString().slice(0, 10);
}

export const percent = (wins: number, decided: number) =>
  decided ? Math.round(wins * 1000 / decided) / 10 + '%' : '—';

export function ProfileSky() {
  return (
    <svg className="pp-sky" viewBox="0 0 1060 108" preserveAspectRatio="xMidYMid slice" aria-hidden="true">
      <g fill="none" stroke="currentColor">
        <path opacity=".24" d="M75 132Q383 -54 800 6T1102 44M229 134Q517 -39 888 124" />
        <path opacity=".34" strokeDasharray="2 6" d="M253 125Q530 -27 847 123" />
        <path opacity=".5" d="M355 4l64 47 56 -22 43 32 54 -13 45 45 63 -18" />
        <circle cx="518" cy="61" r="13" opacity=".36" />
        <circle cx="518" cy="61" r="22" opacity=".16" />
      </g>
      <g fill="currentColor">
        <path d="M518 50q1 10 10 11-9 1-10 11-1-10-10-11 9-1 10-11 M331 66l2 6 6 2-6 2-2 6-2-6-6-2 6-2z M723 13l1.5 4.5L729 19l-4.5 1.5L723 25l-1.5-4.5L717 19l4.5-1.5z" />
        <circle cx="419" cy="51" r="2.5" /><circle cx="475" cy="29" r="3" />
        <circle cx="572" cy="48" r="2" /><circle cx="617" cy="93" r="3" />
        <circle cx="680" cy="75" r="1.5" /><circle cx="626" cy="18" r="1.5" />
      </g>
    </svg>
  );
}

export function ProfileTrend({ form, heroIds, replayIds, onReplay, trendRef }: {
  form: Outcome[]; heroIds?: (number | null)[]; replayIds?: (string | undefined)[];
  onReplay?: () => void; trendRef?: Ref<HTMLElement>;
}) {
  const zh = useTranslation().locale === 'zh-CN';
  const [active, setActive] = useState<number>();
  const showHeroes = heroIds?.length === form.length && heroIds.some(id => id != null);
  const replays = replayIds?.length === form.length ? replayIds.map(profileReplayPath) : [];
  const hasReplay = replays.some(Boolean);
  // Form is displayed oldest first, opposite to the match list.
  const emotes = showHeroes ? profileEmotes([...heroIds].reverse()).reverse() : [];
  const wins = form.filter(o => o === 'win').length;
  const label = (index: number) => {
    const hero = heroIds?.[index];
    const name = hero ? characterName(hero) : showHeroes ? (zh ? '未知角色' : 'Unknown hero') : '';
    const result = form[index] === 'win' ? (zh ? '胜' : 'Win') : (zh ? '负' : 'Loss');
    const action = replays[index] ? (zh ? '查看回放分析' : 'Analyze replay')
      : replayIds ? (zh ? '暂无回放' : 'No replay') : '';
    return [zh ? '第 ' + (index + 1) + ' 场' : 'Match ' + (index + 1), name, result, action].filter(Boolean).join(' · ');
  };
  return (
    <section className="pp-section pp-trend" ref={trendRef} tabIndex={-1}>
      <header>
        <h3><TrendingUp />{zh ? '近期走势' : 'Recent form'}
          {!!form.length && <small>{zh ? '近 ' + form.length + ' 场' : 'Last ' + form.length}</small>}
        </h3>
        {!!form.length && <div className="pp-trend-head">
          <span className="pp-win">{wins}{zh ? ' 胜' : 'W'}</span>
          <span className="pp-loss">{form.length - wins}{zh ? ' 负' : 'L'}</span>
          <strong>{percent(wins, form.length)}</strong>
        </div>}
      </header>
      {form.length ? <>
        <ol className={'pp-results' + (showHeroes ? ' has-heroes' : '')}
          style={{ '--pp-steps': form.length } as CSSProperties}
          onMouseLeave={() => setActive(undefined)} onBlur={() => setActive(undefined)}>
          {form.map((outcome, i) => {
            const hero = heroIds?.[i];
            const replay = replays[i];
            const content = <>
              {showHeroes && (hero ? <HeroIcon id={hero} emote={emotes[i]} />
                : <span className="pp-face" aria-hidden="true">?</span>)}
              <span className="pp-result">
                {replay && <Play size={10} fill="currentColor" aria-hidden="true" />}
                {outcome === 'win' ? (zh ? '胜' : 'W') : (zh ? '负' : 'L')}
              </span>
            </>;
            const hint = label(i);
            return <li key={i} className={'pp-' + outcome} onMouseEnter={() => setActive(i)} onFocus={() => setActive(i)}>
              {replay ? <Link to={replay} state={{ fromProfile: true }} aria-label={hint} title={hint} onClick={event => {
                if (!event.defaultPrevented && event.button === 0 && !event.altKey && !event.ctrlKey &&
                    !event.metaKey && !event.shiftKey && event.currentTarget.target !== '_blank') onReplay?.();
              }}>{content}</Link>
                : showHeroes ? <button type="button" aria-label={hint} onClick={() => setActive(i)}>{content}</button>
                : content}
            </li>;
          })}
        </ol>
        <div className="pp-trend-end">
          <span>{zh ? '较早' : 'Earlier'}</span>
          {active != null && active < form.length ? <span>{label(active)}</span>
            : hasReplay && <span>{zh ? '点击带 ▶ 的对局查看回放分析' : 'Select a match marked ▶ to analyze it'}</span>}
          <span>{zh ? '最近' : 'Latest'}</span>
        </div>
      </> : <p>{zh ? '还没有已知结果。' : 'No results yet.'}</p>}
    </section>
  );
}

export function HeroIcon({ id, emote }: { id: number; emote?: string }) {
  const icon = profileIcon(id, emote);
  const [failedSrc, setFailedSrc] = useState('');
  const name = characterName(id);
  return <span className="pp-face" aria-hidden="true">
    <span>{icon ? name.slice(0, 1) : '?'}</span>
    {icon && (failedSrc !== icon.src
      ? <img className="library-image" src={icon.src} alt={name} loading="lazy" decoding="async" onError={() => setFailedSrc(icon.src)} />
      : <GameImage asset={icon.fallback} name={name} />)}
  </span>;
}

export function HeroHeading({ career }: { career: boolean }) {
  const zh = useTranslation().locale === 'zh-CN';
  return <h3><Crown />{career ? (zh ? '常用角色' : 'Favorite heroes') : (zh ? '时段出场排行' : 'Heroes in this period')}
    <small>{career ? (zh ? '生涯场次' : 'Career matches') : (zh ? '星枢记录' : 'XingShu records')} · TOP 5</small>
  </h3>;
}

interface CalendarProps {
  start: number;
  counts: number[];
  selected?: number;
  select?: (day: number) => void;
  results?: { wins: number; decided: number }[];
}

const intensity = (n: number) => n === 0 ? 0 : n < 3 ? 1 : n < 6 ? 2 : n < 10 ? 3 : 4;

// Keep a single Tab stop in a year of matches, skipping inactive days.
function browseDays(event: KeyboardEvent<HTMLDivElement>) {
  if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey || !(event.target instanceof HTMLButtonElement)) return;
  const buttons = Array.from(event.currentTarget.querySelectorAll<HTMLButtonElement>('button.pp-cell'));
  const index = buttons.indexOf(event.target);
  let next: number;
  switch (event.key) {
    case 'Home': next = 0; break;
    case 'End': next = buttons.length - 1; break;
    case 'ArrowLeft': case 'ArrowUp': next = index - 1; break;
    case 'ArrowRight': case 'ArrowDown': next = index + 1; break;
    default: return;
  }
  event.preventDefault();
  buttons[next]?.focus();
}

// Hover feedback only changes the caption, not all 365 cells.
const CalendarGrid = memo(function CalendarGrid({ start, counts, selected, select, results, setDetail }:
  CalendarProps & { setDetail: (text: string) => void }) {
  const zh = useTranslation().locale === 'zh-CN';
  const offset = (new Date(start * DAY_MS).getUTCDay() + 6) % 7;
  const weeks = Math.ceil((offset + counts.length) / 7);
  const scroll = useRef<HTMLDivElement>(null);
  const [cursor, setCursor] = useState<number>();
  const tabStop = cursor != null && counts[cursor - start] ? cursor
    : selected != null && counts[selected - start] ? selected
    : counts.reduce((last, count, i) => count ? start + i : last, -1);
  useEffect(() => {
    const el = scroll.current;
    if (el) el.scrollLeft = el.scrollWidth;
  }, [start]);
  const months = new Intl.DateTimeFormat(zh ? 'zh-CN' : 'en', { month: 'short', timeZone: 'UTC' });
  const first = new Date(start * DAY_MS);
  return (
    <div className="pp-calendar-body">
      <div className="pp-weekdays" aria-hidden="true">
        {(zh ? ['一', '三', '五', '日'] : ['Mo', 'We', 'Fr', 'Su']).map((label, i) =>
          <span key={label} style={{ gridRow: 2 + i * 2 }}>{label}</span>)}
      </div>
      <div className="pp-scroll" ref={scroll} role="group" onKeyDown={browseDays}
        aria-label={zh ? '每日场次，方向键切换活跃日期' : 'Matches per day. Use arrow keys to browse active days.'}
        onMouseLeave={() => setDetail('')} onBlur={() => setDetail('')}>
        <div className="pp-grid" style={{
          gridTemplateColumns: 'repeat(' + weeks + ', minmax(var(--pp-day-size), 1fr))',
          maxWidth: 'calc(' + weeks + ' * max(22px, var(--pp-day-size) + var(--pp-day-gap)))',
        }}>
          {counts.map((count, i) => {
            const day = start + i;
            const date = new Date(day * DAY_MS);
            const column = 1 + Math.floor((i + offset) / 7);
            const style = { gridColumn: column, gridRow: 2 + (i + offset) % 7 };
            const result = results?.[i];
            const title = dayText(day) + (zh ? ' · ' + count + ' 场' : ' · ' + count + ' matches') +
              (result && result.decided ? (zh ? ' · ' + result.wins + ' 胜 ' + (result.decided - result.wins) + ' 负'
                : ' · ' + result.wins + 'W ' + (result.decided - result.wins) + 'L') : '');
            const showMonth = (i === 0 && first.getUTCDate() <= 10) || date.getUTCDate() === 1;
            return [
              showMonth && column < weeks && <span key={'m' + day} className="pp-month" style={{ gridColumn: column, gridRow: 1 }}>{months.format(date)}</span>,
              count > 0
                ? <button type="button" className="pp-cell" key={day} style={style} data-heat={intensity(count)}
                    tabIndex={day === tabStop ? 0 : -1} aria-label={title} aria-pressed={select ? selected === day : undefined}
                    onMouseEnter={() => setDetail(title)} onFocus={() => { setCursor(day); setDetail(title); }}
                    onClick={() => select ? select(day) : setDetail(title)} />
                : <span className="pp-cell" key={day} style={style} data-heat={intensity(count)}
                    onMouseEnter={() => setDetail(dayText(day) + (zh ? ' · 无记录' : ' · No records'))} />,
            ];
          })}
        </div>
      </div>
    </div>
  );
});

export function ActivityCalendar(props: CalendarProps) {
  const zh = useTranslation().locale === 'zh-CN';
  const { start, counts, select } = props;
  const [detail, setDetail] = useState('');
  useEffect(() => setDetail(''), [start, counts, zh]);
  return (
    <section className="pp-section pp-calendar">
      <header>
        <h3><CalendarDays />{zh ? '战绩日历' : 'Match calendar'}</h3>
        <span>{dayText(start)} — {dayText(start + counts.length - 1)}</span>
      </header>
      <CalendarGrid {...props} setDetail={setDetail} />
      <footer>
        <span>{detail || (select ? (zh ? '点击有颜色的日期查看对局' : 'Select an active day to see matches')
          : (zh ? counts.filter(Boolean).length + ' 个活跃日 · 点按查看场次' : counts.filter(Boolean).length + ' active days · Select a day for counts'))}</span>
        <span className="pp-legend">{zh ? '场次' : 'Matches'}
          {['0', '1–2', '3–5', '6–9', '10+'].map((label, i) => <span key={label}><i data-heat={i} />{label}</span>)}
        </span>
      </footer>
    </section>
  );
}
