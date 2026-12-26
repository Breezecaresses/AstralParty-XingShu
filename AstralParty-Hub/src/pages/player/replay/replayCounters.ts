import type { ReplayPlayerReport, ReplayRoundTrendItem, ReplayRoundTrendPlayerStats } from '../../../shared/webCloudClient.ts';

const count = (n: unknown): n is number => typeof n === 'number' && Number.isSafeInteger(n) && n >= 0;

// Keep valid cumulative observations even across gaps. Check the original series
// separately in increments so filtering a bad point cannot hide a counter reset.
export function trendCounter(row: ReplayRoundTrendItem, player: ReplayPlayerReport, metric: keyof ReplayRoundTrendPlayerStats) {
  const value = row.players?.[player.id]?.[metric];
  const settled = player[metric];
  if (count(value) && (!count(settled) || value <= settled)) return value;
}

// Preserve the distinction between an absent setup row and an unknown setup counter.
export function roundValues<T>(
  rows: { round: number; players: Record<string, T> }[], id: string, select: (stats: T) => number | undefined,
) {
  const values = new Map<number, number | undefined>();
  for (const row of rows) {
    const stats = row.players?.[id];
    if (stats || row.round === 0) values.set(row.round, stats ? select(stats) : undefined);
  }
  return values;
}

// Rows arrive sorted here. A reset makes even a later rebound suspect, so discard that
// counter alone. Gaps only prevent calculating deltas across the missing boundaries.
export function increments(values: Map<number, number | undefined>, settled: number | undefined) {
  const gains = new Map<number, number>();
  if (settled != null && !count(settled)) return gains;
  let last = 0;
  for (const [round, value] of values) {
    if (!count(value)) continue;
    // Missing final rounds can explain a smaller counter, but never a larger one.
    if (value < last || (settled != null && value > settled)) {
      gains.clear();
      break;
    }
    last = value;
    const previous = round === 1 && !values.has(0) ? 0 : values.get(round - 1);
    if (round > 0 && count(previous)) gains.set(round, value - previous);
  }
  return gains;
}

// Use the very same baselines and gap rules for tooltips and highlights.
export function trendGains(rows: ReplayRoundTrendItem[], players: ReplayPlayerReport[], metric: keyof ReplayRoundTrendPlayerStats) {
  return new Map(players.map(p => [p.id, increments(roundValues(rows, p.id, s => s[metric]), p[metric])]));
}
