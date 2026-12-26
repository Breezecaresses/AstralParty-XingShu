import { useMemo, useState, type KeyboardEvent, type ReactNode } from 'react';
import { trendCounter, trendGains } from '../../pages/player/replay/replayCounters';
import { economyNet } from '../../pages/player/replay/replayOverview';
import { formatInt, formatSignedInt } from '../../pages/player/replay/replayShared';
import type { ReplayRoundTrendPlayerStats } from '../../shared/webCloudClient';
import { useCast } from './cast';
import { Stand } from './Face';
import type { Report } from './parts';

export type TrendMetric = keyof ReplayRoundTrendPlayerStats;

export const TREND_METRICS: Array<[TrendMetric, string]> = [
  ['totalDamage', '输出伤害'],
  ['killCount', '击倒数'],
  ['totalGold', '累计星币'],
  ['movePoint', '移动点数'],
  ['totalInjured', '承受伤害'],
  ['totalDie', '倒下次数'],
  ['treatmentScore', '结算治疗'],
];

interface Sheet {
  label: string;
  rounds: readonly number[];
  /** 没有记录的是空的，画成一道短横。 */
  value: (id: string, round: number) => number | null | undefined;
  /** 行尾那个数。 */
  total?: { head: string; value: (id: string) => ReactNode };
  signed?: boolean;
  /** 指着一格时，下面那一行写什么。 */
  tell: (round: number) => ReactNode;
  /** 点一格，回看那一轮。 */
  onRound?: (round: number) => void;
}

/**
 * 一行一个人，一列一轮，数越大格子越显眼。指着一格，下面写出这一轮所有人的数；点一格去回看那一轮。
 * 整张表只占一次 Tab，里面用方向键走。
 */
function RoundGrid({ report, sheet: { label, rounds, value, total, signed = false, tell, onRound } }: { report: Report; sheet: Sheet }) {
  const cast = useCast();
  const [at, setAt] = useState<number | null>(null);
  const [stop, setStop] = useState<readonly [row: number, column: number]>([0, 0]);
  const last = [report.players.length - 1, rounds.length - 1] as const;
  const [row, column] = [Math.min(stop[0], last[0]), Math.min(stop[1], last[1])];
  const walk = (event: KeyboardEvent<HTMLTableElement>) => {
    if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
    const to = {
      ArrowRight: [row, Math.min(last[1], column + 1)],
      ArrowLeft: [row, Math.max(0, column - 1)],
      ArrowDown: [Math.min(last[0], row + 1), column],
      ArrowUp: [Math.max(0, row - 1), column],
      Home: [row, 0],
      End: [row, last[1]],
    }[event.key];
    if (!to) return;
    event.preventDefault();
    event.currentTarget.tBodies[0].rows[to[0]]?.querySelectorAll('button')[to[1]]?.focus();
  };
  const top = Math.max(1, ...rounds.flatMap((round) => report.players.map((player) => Math.abs(value(player.id, round) ?? 0))));
  const level = (n: number) => (n === 0 ? 0 : n === top ? 4 : Math.min(3, 1 + Math.floor((Math.abs(n) / top) * 3)));
  return (
    <div className="xs-replay-chart">
      <div className="xs-replay-grid-wrap">
        <table className="xs-replay-grid" aria-label={label} data-many={rounds.length > 18 || undefined} data-go={onRound ? true : undefined} onPointerLeave={() => setAt(null)} onKeyDown={walk}>
          <thead>
            <tr>
              <th scope="col">轮次</th>
              {rounds.map((round) => (
                <th scope="col" key={round} data-on={at === round || undefined}>
                  {round}
                </th>
              ))}
              {total && (
                <th scope="col" className="xs-replay-grid-sum">
                  {total.head}
                </th>
              )}
            </tr>
          </thead>
          <tbody>
            {report.players.map((player, line) => {
              const one = cast(player.id);
              return (
                <tr key={player.id}>
                  <th scope="row">
                    <span>
                      <Stand of={one} />
                      <b>{one.hero}</b>
                    </span>
                  </th>
                  {rounds.map((round, place) => {
                    const n = value(player.id, round);
                    const words = n == null ? '—' : signed && n < 0 ? `−${-n}` : formatInt(n);
                    return (
                      <td key={round} data-on={at === round || undefined}>
                        <button
                          type="button"
                          data-level={n == null ? 'none' : level(n)}
                          data-minus={(n ?? 0) < 0 || undefined}
                          aria-label={`第 ${round} 轮，${one.name}，${words}${onRound ? '，回看这一轮' : ''}`}
                          onPointerEnter={() => setAt(round)}
                          tabIndex={line === row && place === column ? 0 : -1}
                          onFocus={() => {
                            setAt(round);
                            setStop([line, place]);
                          }}
                          onClick={() => onRound?.(round)}
                        >
                          {words}
                        </button>
                      </td>
                    );
                  })}
                  {total && <td className="xs-replay-grid-sum">{total.value(player.id)}</td>}
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      <p className="xs-replay-grid-tell xs-small" aria-live="off">
        {at == null ? (
          <span className="xs-muted">
            数字越大，格子越显眼{signed && '；描边的是亏损'}。{onRound && '点击格子，可回看那一轮。'}
          </span>
        ) : (
          tell(at)
        )}
      </p>
    </div>
  );
}

/** 逐轮走势。cumulative 是截至那一轮的累计，否则是那一轮多出来的。 */
export function TrendChart({ report, metric, cumulative, onRound }: { report: Report; metric: TrendMetric; cumulative: boolean; onRound?: (round: number) => void }) {
  const cast = useCast();
  const rows = useMemo(() => new Map((report.roundTrends || []).map((row) => [row.round, row])), [report.roundTrends]);
  const gains = useMemo(() => trendGains(report.roundTrends || [], report.players, metric), [report.roundTrends, report.players, metric]);
  // 第 0 轮是开局的底数，只拿来算第 1 轮多了多少，不占一列。
  const rounds = [...rows.keys()].filter((round) => round > 0);
  if (!rounds.length) return <p className="xs-muted">本局没有逐轮数据。</p>;
  const name = TREND_METRICS.find(([key]) => key === metric)![1];
  const upTo = (id: string, round: number) => trendCounter(rows.get(round)!, report.players.find((one) => one.id === id)!, metric);
  const gain = (id: string, round: number) => gains.get(id)?.get(round);
  const sheet: Sheet = {
    label: `逐轮走势：${name}`,
    rounds,
    value: cumulative ? upTo : gain,
    total: cumulative ? undefined : { head: '合计', value: (id) => formatInt(report.players.find((one) => one.id === id)?.[metric] ?? upTo(id, rounds[rounds.length - 1])) },
    onRound,
    tell: (round) => (
      <>
        <b>
          截至第 {round} 轮的{name}
        </b>
        {[...report.players]
          .sort((a, b) => (upTo(b.id, round) ?? -1) - (upTo(a.id, round) ?? -1))
          .map(({ id }) => (
            <span key={id} className="xs-replay-keep">
              {cast(id).name} <b>{formatInt(upTo(id, round))}</b>（本轮 {formatSignedInt(gain(id, round))}）
            </span>
          ))}
      </>
    ),
  };
  return <RoundGrid report={report} sheet={sheet} />;
}

/** 每轮净经济：赚的填色，亏的描边。 */
export function EconomyChart({ report, rows, onRound }: { report: Report; rows: Report['roundEconomy']; onRound?: (round: number) => void }) {
  const cast = useCast();
  if (!rows.length) return <p className="xs-muted">本局没有逐轮经济数据。</p>;
  const found = new Map(rows.map((row) => [row.round, row]));
  const value = (id: string, round: number) => economyNet(found.get(round)?.players?.[id]?.net);
  return (
    <RoundGrid
      report={report}
      sheet={{
        label: '每轮各玩家的净经济',
        rounds: [...found.keys()],
        value,
        signed: true,
        onRound,
        tell: (round) => (
          <>
            <b>{found.get(round)?.label || `第 ${round} 轮`}</b>
            {report.players.map(({ id }) => (
              <span key={id} className="xs-replay-keep">
                {cast(id).name} <b>{formatSignedInt(value(id, round))}</b>
              </span>
            ))}
          </>
        ),
      }}
    />
  );
}
