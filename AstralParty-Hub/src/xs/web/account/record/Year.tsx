import { memo, useState } from 'react';
import type { ProfilePeriod } from '../../../../shared/playerProfile';
import { Pick } from '../../Pick';
import { useZh } from '../../shell';
import { Days, Legend } from './Days';
import { dateOf, dayTold, say, weekOf, yearTold } from './facts';

/** 这一年：标题是一句话，下面一天一格。点一天，下面的清单只留那一天的。 */
export const Year = memo(function Year({ period, year, years, day, today, onDay, onYear }: {
  period: ProfilePeriod;
  /** 看的是哪一年，空的是最近一年。 */
  year?: number;
  years: readonly number[];
  day?: number;
  today: number;
  onDay: (day: number) => void;
  onYear: (year: number | null) => void;
}) {
  const zh = useZh();
  const [point, setPoint] = useState<number | null>(null);
  const { start, days, stats: { total }, active } = period;
  const at = point ?? day ?? null;
  const one = at === null ? undefined : days[at - start];
  const which = year ? (zh ? `${year} 年` : `In ${year}`) : zh ? '这一年' : 'In the last year';
  const title = total
    ? zh ? [`${which}打了 ${say(total)} 局，`, `有 ${active} 天在打`] : [`${which}, `, `${say(total)} ${total === 1 ? 'match' : 'matches'} on ${active} ${active === 1 ? 'day' : 'days'}`]
    : [zh ? `${which}没有对局` : `${which}, no matches`];
  const won = yearTold(period.stats, !year, zh);
  return (
    <section className="xsr-year">
      <header>
        <h2 className="xs-serif">{title.map((part) => <span key={part}>{part}</span>)}</h2>
        <Legend />
        <Pick boxed label={zh ? '查看哪段时间' : 'Which period'} value={String(year ?? '')} onChange={(value) => onYear(Number(value) || null)}>
          <option value="">{zh ? '最近一年' : 'Last 12 months'}</option>
          {years.map((one) => <option key={one} value={one}>{zh ? `${one} 年` : one}</option>)}
        </Pick>
      </header>
      <Days start={start} days={days} day={day} today={today} label={zh ? '每天打了几局，按方向键切换日期' : 'Matches per day. Use the arrow keys to move between days.'} onDay={onDay} onPoint={setPoint} />
      <div className="xsr-under">
        <p className="xsr-tell">
          {at !== null && one ? <><b>{dateOf(at, today, zh)}{zh ? '，' : ', '}{weekOf(at, zh)}</b>{dayTold(one, zh)}</>
            : zh ? '点击某一天，下面只列出当天的对局。' : 'Pick a day to list only its matches below.'}
        </p>
        {won && <p>{won}</p>}
      </div>
    </section>
  );
});
