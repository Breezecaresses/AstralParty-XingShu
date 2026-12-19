import { CalendarDays, Flame, Gamepad2, Target } from 'lucide-react';
import { useTranslation } from '../../i18n';
import type { CareerTotals } from '../../shared/personalStats';
import { percent } from './ProfileVisuals';

interface MetricsProps {
  total: number;
  wins: number;
  decided: number;
  best: number;
  active?: number;
  // Omit comparison for cards that only share recorded matches.
  overview?: { career?: CareerTotals; loading: boolean };
}

export function ProfileMetrics({ total, wins, decided, best, active, overview }: MetricsProps) {
  const zh = useTranslation().locale === 'zh-CN';
  const career = overview?.career;
  const empty = overview?.loading ? '…' : '—';
  const recorded = zh ? '仅星枢记录' : 'XingShu records only';
  const winCount = (value: number) => zh ? value + ' 胜' : value + (value === 1 ? ' win' : ' wins');
  const lifetime = {
    countLabel: zh ? '生涯总场次' : 'Career matches',
    rateLabel: zh ? '生涯总胜率' : 'Career win rate',
    count: career?.matches ?? empty,
    rate: career ? percent(career.wins, career.matches) : empty,
    wins: career && winCount(career.wins),
  };
  const period = {
    countLabel: overview ? (zh ? '星枢记录场次' : 'XingShu matches') : (zh ? '记录场次' : 'Matches'),
    rateLabel: overview ? (zh ? '星枢记录胜率' : 'XingShu win rate') : (zh ? '记录胜率' : 'Recorded win rate'),
    count: total,
    rate: percent(wins, decided),
    wins: decided > 0 && winCount(wins),
  };
  // Keep the career slots stable during lookup, then promote records if no totals are available.
  const [main, detail] = career || overview?.loading ? [lifetime, period] : [period, lifetime];
  return (
    <dl className="pp-metrics pp-comparison">
      <div>
        <dt><Gamepad2 />{main.countLabel}</dt>
        <dd>{main.count}</dd>
        {overview && <dd className="pp-scope-note">
          <span>{detail.countLabel}</span> <b>{detail.count}</b>
        </dd>}
      </div>
      <div>
        <dt><Target />{main.rateLabel}</dt>
        <dd>{main.rate}{main.wins && <small>{main.wins}</small>}</dd>
        {overview && <dd className="pp-scope-note">
          <span>{detail.rateLabel}</span> <b>{detail.rate}</b>{detail.wins && <small>{detail.wins}</small>}
        </dd>}
      </div>
      <div>
        <dt><Flame />{zh ? '最长连胜' : 'Best streak'}</dt>
        <dd>{decided ? best : '—'}{decided > 0 && <small>{zh ? '场' : 'wins'}</small>}</dd>
        {overview && <dd className="pp-scope-note">{recorded}</dd>}
      </div>
      <div>
        <dt><CalendarDays />{zh ? '活跃天数' : 'Active days'}</dt>
        <dd>{active ?? '—'}{zh && active != null && <small>天</small>}</dd>
        {overview && <dd className="pp-scope-note">{recorded}</dd>}
      </div>
    </dl>
  );
}
