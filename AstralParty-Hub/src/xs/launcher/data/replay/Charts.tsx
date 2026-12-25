import { useMemo, useRef, useState, type CSSProperties, type PointerEvent, type UIEvent } from 'react';
import type { ReplayRoundTrendPlayerStats } from '../../../../shared/webCloudClient';
import { chartTooltipPosition, roundChartLayout, trendPath } from '../../../../pages/player/replay/replayCharts';
import { trendCounter, trendGains } from '../../../../pages/player/replay/replayCounters';
import { economyNet } from '../../../../pages/player/replay/replayOverview';
import { formatInt, formatSignedInt, heroDisplayName, playerSeatColor } from '../../../../pages/player/replay/replayShared';
import { SeatDot, type Report } from './parts';

export type TrendMetric = keyof ReplayRoundTrendPlayerStats;

export const TREND_METRICS: Array<[TrendMetric, string]> = [
  ['totalDamage', '输出伤害'],
  ['killCount', '击倒数'],
  ['totalGold', '累计星币'],
  ['movePoint', '移动点数'],
  ['totalInjured', '承受伤害'],
  ['totalDie', '倒下次数'],
];

/** 图下面的那排人名：点一个只看他，再点一次看全部。 */
function Legend({ players, focused, onFocus }: { players: Report['players']; focused: string | null; onFocus: (pid: string | null) => void }) {
  return (
    <div className="xs-chip-row" role="group" aria-label="只看某位玩家">
      {players.map((player) => (
        <button
          key={player.id}
          type="button"
          className="xs-btn xs-btn--outline xs-btn--sm"
          aria-pressed={focused === player.id}
          onClick={() => onFocus(focused === player.id ? null : player.id)}
        >
          <SeatDot color={playerSeatColor(player)} />
          {player.label} {heroDisplayName(player)}
        </button>
      ))}
    </div>
  );
}

/** 鼠标移到哪一轮、提示框摆在哪。触屏上点一下显示，再点一下收起。 */
function useRoundInspection() {
  const stage = useRef<HTMLDivElement>(null);
  const scroller = useRef<HTMLDivElement>(null);
  const [active, setActive] = useState<{ index: number; style: CSSProperties; scrollLeft: number } | null>(null);
  const clear = () => setActive(null);
  const hit = (index: number) => {
    const show = (event: PointerEvent<SVGRectElement>) => {
      if (!stage.current || !scroller.current) return;
      const style = chartTooltipPosition(stage.current.getBoundingClientRect(), event.currentTarget.getBoundingClientRect());
      setActive({ index, style, scrollLeft: scroller.current.scrollLeft });
    };
    return {
      onPointerEnter(event: PointerEvent<SVGRectElement>) {
        if (event.pointerType === 'mouse') show(event);
      },
      onPointerDown(event: PointerEvent<SVGRectElement>) {
        if (event.pointerType === 'mouse') return;
        if (active?.index === index) clear();
        else show(event);
      },
    };
  };
  const stageProps = {
    ref: stage,
    onPointerLeave(event: PointerEvent<HTMLDivElement>) {
      if (event.pointerType === 'mouse') clear();
    },
  };
  const scrollProps = {
    ref: scroller,
    onScroll(event: UIEvent<HTMLDivElement>) {
      const { scrollLeft } = event.currentTarget;
      setActive((prev) => (prev?.scrollLeft === scrollLeft ? prev : null));
    },
  };
  return { hoveredIdx: active?.index, style: active?.style, stageProps, hit, scrollProps };
}

/** 逐轮走势：每人一条线，都是累计值。 */
export function TrendChart({ report, metric }: { report: Report; metric: TrendMetric }) {
  const rows = report.roundTrends || [];
  const gains = useMemo(() => trendGains(rows, report.players, metric), [rows, report.players, metric]);
  const { hoveredIdx, style, stageProps, hit, scrollProps } = useRoundInspection();
  const [focused, setFocused] = useState<string | null>(null);

  if (rows.length === 0) return <p className="xs-muted">本局没有逐轮数据。</p>;

  let maxVal = 1;
  for (const row of rows) {
    for (const player of report.players) {
      const value = trendCounter(row, player, metric);
      if (value != null && value > maxVal) maxVal = value;
    }
  }

  const { width: w, minWidth, left: padL, right: padR } = roundChartLayout(rows.length, rows[rows.length - 1].round);
  const h = 236;
  const padT = 18;
  const padB = 30;
  const innerW = w - padL - padR;
  const innerH = h - padT - padB;
  const xFor = (idx: number) => (rows.length <= 1 ? padL + innerW / 2 : padL + (idx / (rows.length - 1)) * innerW);
  const yFor = (value: number) => padT + innerH - (Math.max(0, value) / maxVal) * innerH;
  const colHalf = rows.length <= 1 ? innerW / 2 : innerW / Math.max(1, rows.length - 1) / 2;
  const activeRow = hoveredIdx != null ? rows[hoveredIdx] : null;
  const ordered = [...report.players].sort((a, b) => (a.id === focused ? 1 : b.id === focused ? -1 : a.slot - b.slot));
  const metricName = TREND_METRICS.find(([key]) => key === metric)?.[1];

  return (
    <div className="xs-replay-chart">
      <div className="xs-replay-chart-stage" {...stageProps}>
        <div className="xs-replay-chart-scroll" {...scrollProps}>
          <svg viewBox={`0 0 ${w} ${h}`} style={{ minWidth }} role="img" aria-label={`逐轮走势：${metricName}`}>
            {[0, 0.25, 0.5, 0.75, 1].map((t) => {
              const y = padT + innerH * (1 - t);
              return (
                <g key={t}>
                  <line className="xs-replay-grid" x1={padL} y1={y} x2={w - padR} y2={y} />
                  <text className="xs-replay-axis" x={padL - 6} y={y + 4} textAnchor="end">
                    {Math.round(maxVal * t)}
                  </text>
                </g>
              );
            })}
            {activeRow && <line className="xs-replay-cursor" x1={xFor(hoveredIdx!)} y1={padT} x2={xFor(hoveredIdx!)} y2={padT + innerH} />}
            {rows.map((row, i) => (
              <text key={row.round} className="xs-replay-axis" data-on={hoveredIdx === i} x={xFor(i)} y={h - 8} textAnchor="middle">
                {row.round}
              </text>
            ))}
            {ordered.map((player) => {
              const color = playerSeatColor(player);
              const points = rows.flatMap((row, i) => {
                const value = trendCounter(row, player, metric);
                return value == null ? [] : [{ x: xFor(i), y: yFor(value), idx: i, round: row.round }];
              });
              return (
                <g key={player.id} opacity={focused !== null && focused !== player.id ? 0.16 : 1}>
                  <path
                    fill="none"
                    stroke={color}
                    strokeWidth={focused === player.id ? 3 : 2.2}
                    strokeLinecap="round"
                    strokeLinejoin="round"
                    d={trendPath(points)}
                  />
                  {points.map((point) => (
                    <circle
                      key={point.round}
                      className="xs-replay-point"
                      cx={point.x}
                      cy={point.y}
                      r={hoveredIdx === point.idx ? 5 : 3.2}
                      fill={color}
                    />
                  ))}
                </g>
              );
            })}
            {rows.map((row, i) => {
              const cx = xFor(i);
              const rx = Math.max(padL, cx - colHalf);
              const rw = Math.min(w - padR, cx + colHalf) - rx;
              return <rect key={row.round} x={rx} y={padT} width={Math.max(8, rw)} height={innerH + 18} fill="transparent" {...hit(i)} />;
            })}
          </svg>
        </div>
        {activeRow && (
          <div className="xs-replay-tip" style={style}>
            <strong>
              截至第 {activeRow.round} 轮的{metricName}
            </strong>
            {(focused ? report.players.filter((player) => player.id === focused) : [...report.players])
              .sort((a, b) => (trendCounter(activeRow, b, metric) ?? -1) - (trendCounter(activeRow, a, metric) ?? -1))
              .map((player) => (
                <span key={player.id}>
                  <span>
                    <SeatDot color={playerSeatColor(player)} />
                    {player.label} {heroDisplayName(player)}
                  </span>
                  <b>{formatInt(trendCounter(activeRow, player, metric))}</b>
                  <span className="xs-muted">本轮 {formatSignedInt(gains.get(player.id)?.get(activeRow.round))}</span>
                </span>
              ))}
          </div>
        )}
      </div>
      <Legend players={report.players} focused={focused} onFocus={setFocused} />
    </div>
  );
}

/** 逐轮经济：每轮每人一根柱子，零线上面是赚、下面是亏。 */
export function EconomyChart({ report, rows }: { report: Report; rows: Report['roundEconomy'] }) {
  const { hoveredIdx, style, stageProps, hit, scrollProps } = useRoundInspection();
  const [focused, setFocused] = useState<string | null>(null);

  if (rows.length === 0) return <p className="xs-muted">本局没有逐轮经济数据。</p>;

  let maxNet = 10;
  let minNet = 0;
  for (const row of rows) {
    for (const player of report.players) {
      const value = economyNet(row.players?.[player.id]?.net);
      if (value == null) continue;
      if (value > maxNet) maxNet = value;
      if (value < minNet) minNet = value;
    }
  }
  const span = Math.max(1, maxNet - minNet);
  const { width: w, minWidth, left: padL, right: padR, group: groupW, bar: barW, gap, barsWidth } = roundChartLayout(
    rows.length,
    rows[rows.length - 1].round,
    report.players.length,
  );
  const h = 238;
  const padT = 18;
  const padB = 30;
  const innerH = h - padT - padB;
  const zeroY = padT + (maxNet / span) * innerH;
  const activeRow = hoveredIdx != null ? rows[hoveredIdx] : null;

  return (
    <div className="xs-replay-chart">
      <div className="xs-replay-chart-stage" {...stageProps}>
        <div className="xs-replay-chart-scroll" {...scrollProps}>
          <svg viewBox={`0 0 ${w} ${h}`} style={{ minWidth }} role="img" aria-label="每轮各玩家的净经济">
            <line className="xs-replay-zero" x1={padL} y1={zeroY} x2={w - padR} y2={zeroY} />
            <text className="xs-replay-axis" x={padL - 6} y={padT + 8} textAnchor="end">
              +{Math.round(maxNet)}
            </text>
            <text className="xs-replay-axis" x={padL - 6} y={zeroY + 4} textAnchor="end">
              0
            </text>
            {minNet < 0 && (
              <text className="xs-replay-axis" x={padL - 6} y={padT + innerH} textAnchor="end">
                {Math.round(minNet)}
              </text>
            )}
            {activeRow && (
              <rect className="xs-replay-band" x={padL + hoveredIdx! * groupW + 2} y={padT} width={Math.max(4, groupW - 4)} height={innerH} rx="4" />
            )}
            {rows.map((row, ri) => {
              const cx = padL + ri * groupW + groupW / 2;
              const startX = cx - barsWidth / 2;
              return (
                <g key={row.round}>
                  {report.players.map((player, pi) => {
                    const net = economyNet(row.players?.[player.id]?.net);
                    if (net == null) return null;
                    const yVal = padT + ((maxNet - net) / span) * innerH;
                    return (
                      <rect
                        key={player.id}
                        x={startX + pi * (barW + gap)}
                        y={Math.min(zeroY, yVal)}
                        width={barW}
                        height={Math.max(2, Math.abs(zeroY - yVal))}
                        rx="2"
                        fill={playerSeatColor(player)}
                        opacity={focused !== null && focused !== player.id ? 0.16 : 1}
                      />
                    );
                  })}
                  <text className="xs-replay-axis" data-on={hoveredIdx === ri} x={cx} y={h - 8} textAnchor="middle">
                    {row.round}
                  </text>
                  <rect x={padL + ri * groupW} y={padT} width={groupW} height={innerH + 18} fill="transparent" {...hit(ri)} />
                </g>
              );
            })}
          </svg>
        </div>
        {activeRow && (
          <div className="xs-replay-tip" style={style}>
            <strong>{activeRow.label || `第 ${activeRow.round} 轮`}的净经济</strong>
            {(focused ? report.players.filter((player) => player.id === focused) : report.players).map((player) => (
              <span key={player.id}>
                <span>
                  <SeatDot color={playerSeatColor(player)} />
                  {player.label} {heroDisplayName(player)}
                </span>
                <b>{formatSignedInt(economyNet(activeRow.players?.[player.id]?.net))}</b>
              </span>
            ))}
          </div>
        )}
      </div>
      <Legend players={report.players} focused={focused} onFocus={setFocused} />
    </div>
  );
}
