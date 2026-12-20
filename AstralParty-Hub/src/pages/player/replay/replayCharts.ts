// Use the same horizontal scale for the labels, marks and pointer hit areas.
// The parent scrolls when the natural width is larger than the screen.
export function roundChartLayout(count: number, lastRound: number, players = 0) {
  const gap = 2;
  const gaps = Math.max(0, players - 1) * gap;
  const label = 14 + String(lastRound).length * 7;
  const column = Math.max(32, label, players * 5 + gaps + 8);
  const left = 44;
  const right = players ? 16 : 24;
  const minWidth = Math.max(520, left + right + column * count);
  const width = Math.max(players ? 800 : 680, minWidth);
  const group = (width - left - right) / Math.max(1, count);
  const bar = players ? Math.min(16, (group - gaps - 8) / players) : 0;
  return { left, right, minWidth, width, group, gap, bar, barsWidth: players * bar + gaps };
}

// Both rectangles are viewport-relative, including any horizontal scrolling.
// With translateX(-p%), the final left edge is p% of the free space.
export function chartTooltipPosition(stage: { left: number; width: number }, hit: { left: number; width: number }) {
  const fraction = (hit.left + hit.width / 2 - stage.left) / Math.max(1, stage.width);
  const percent = Math.max(0, Math.min(1, fraction)) * 100;
  return { left: percent + '%', transform: 'translateX(-' + percent + '%)' };
}

export function sumKnown(values: readonly (number | null | undefined)[]) {
  if (!values.length) return null;
  let total = 0;
  for (const value of values) {
    if (value == null || !Number.isFinite(value)) return null;
    total += value;
  }
  return total;
}

export function trendPath(points: { round: number; x: number; y: number }[]) {
  // Start a new line after a missing round or an unknown value.
  return points.map(({ round, x, y }, i) =>
    (i && points[i - 1].round + 1 === round ? 'L' : 'M') + x + ',' + y,
  ).join(' ');
}
