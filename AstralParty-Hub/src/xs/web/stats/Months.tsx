import { memo, useMemo, type CSSProperties } from 'react';
import { Link } from 'react-router-dom';
import { useZh } from '../shell';
import { SMALL, useMedia } from '../useMedia';
import type { View } from './address';
import { isRated, matchesOf, monthName, pct, say, unitOf } from './facts';
import { Key, Squares, useMost } from './parts';
import type { Month } from './types';
import { useFold } from './useFold';

/** 每个月打了多少局，点一行就只看那个月。chosen 是现在看着的那个月。mixed 是里面可能有玩家对战：只有玩家对战的月份不写胜率。 */
export const Months = memo(function Months({ months = [], mixed, chosen, at }: { months?: readonly Month[]; mixed: boolean; chosen: string; at: (change: Partial<View>) => string }) {
  const zh = useZh();
  const small = useMedia(SMALL);
  const most = useMost(56, 28, 13);
  const list = useMemo(() => months.filter(({ matches }) => matches > 0).sort((a, b) => (a.month < b.month ? 1 : -1)), [months]);
  const { list: box, count, guard, button } = useFold('months', list.length, 6, zh ? `查看全部 ${list.length} 个月` : `Show all ${list.length} months`);
  if (list.length < 2) return null;
  const top = Math.max(...list.map(({ matches }) => matches));
  const unit = unitOf(top, most);
  return (
    <section className="xst-sec xst-months" onClickCapture={guard} style={{ '--of': Math.ceil(top / unit), '--name': zh || small ? undefined : '136px' } as CSSProperties}>
      <header>
        <h2 className="xs-serif">{zh ? '每个月打了多少局' : 'Matches per month'}</h2>
        <Key>{zh ? `一格是 ${say(unit)} 局` : `One square is ${matchesOf(unit)}`}</Key>
      </header>
      <ul ref={box}>
        {list.slice(0, count).map(({ month, matches, winRate, difficultyBreakdown }) => {
          const rate = winRate === null || !isRated(difficultyBreakdown, mixed) ? '' : pct(winRate);
          return (
            <li key={month}>
              <Link
                className="xst-row xst-month"
                to={{ search: at({ month }) }}
                aria-current={month === chosen || undefined}
                aria-label={zh
                  ? `${monthName(month, true)}，${say(matches)} 局${rate && `，胜率 ${rate}`}。只看这个月`
                  : `${monthName(month, false)}, ${matchesOf(matches)}${rate && `, win rate ${rate}`}. Show this month only`}
              >
                <strong>{monthName(month, zh, small)}</strong>
                <Squares n={matches} unit={unit} />
                <span className="xst-n">{zh ? `${say(matches)} 局` : say(matches)}</span>
                <span className="xst-n xst-wide-only">{rate && (zh ? `胜率 ${rate}` : `${rate} won`)}</span>
              </Link>
            </li>
          );
        })}
      </ul>
      {button}
    </section>
  );
});
