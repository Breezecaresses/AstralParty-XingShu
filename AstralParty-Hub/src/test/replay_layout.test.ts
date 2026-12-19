import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { chartTooltipPosition, roundChartLayout, sumKnown, trendPath } from '../pages/player/replay/replayCharts.ts';

for (const count of [1, 5, 25, 40, 100, 1000, 10000]) {
  for (const players of [1, 4, 8]) {
    const grid = roundChartLayout(count, count, players);
    assert.ok(grid.minWidth <= grid.width);
    assert.ok(grid.bar >= 5);
    assert.equal(grid.barsWidth, grid.bar * players + grid.gap * (players - 1));
    assert.ok(grid.barsWidth + 8 <= grid.group + 1e-8, 'bar groups must be separated');
    assert.ok(grid.group > String('R' + count).length * 7, 'round labels must fit');
    assert.ok(Math.abs(grid.left + count * grid.group + grid.right - grid.width) < 1e-8);
  }
}
assert.ok(roundChartLayout(40, 40, 4).minWidth > 880);
assert.ok(roundChartLayout(40, 40).minWidth > 680);

// Inspect the final round in a horizontally scrolled chart. As in the CSS,
// the tooltip is no wider than its viewport and translates by its own width.
const chart = roundChartLayout(40, 40, 4);
for (const width of [176, 250, 300, 640, 1024]) {
  const stage = { left: 28, width };
  const tipWidth = Math.min(292, width);
  const scrollLeft = chart.width - width;
  for (const index of [0, 10, 25, 39]) {
    const hit = { left: stage.left + chart.left + index * chart.group - scrollLeft, width: chart.group };
    const style = chartTooltipPosition(stage, hit);
    const percent = parseFloat(style.left);
    assert.equal(style.transform, 'translateX(-' + percent + '%)');
    const left = (width - tipWidth) * percent / 100;
    assert.ok(left >= 0 && left + tipWidth <= width);
    if (index === 39) assert.ok(percent > 75, 'last round must be near the right edge');
  }
}

assert.equal(sumKnown([0, 0]), 0);
assert.equal(sumKnown([7, -9]), -2);
assert.equal(sumKnown([]), null);
assert.equal(sumKnown([7, null]), null);
assert.equal(sumKnown([undefined, 7]), null);
assert.equal(trendPath([
  { round: 1, x: 2, y: 1 }, { round: 2, x: 4, y: 0 }, { round: 4, x: 8, y: 7 },
]), 'M2,1 L4,0 M8,7');

const source = (file: string) => readFileSync(new URL('../pages/player/replay/' + file, import.meta.url), 'utf8');
const css = source('replay.css');
const board = source('ReplayBoardView.tsx');
const map = source('ReplayBoardCanvas.tsx');
assert.match(map, /aria-pressed=\{zoomed\}/);
assert.match(css, /\.replay-svg-frame\.is-zoomed\s*\{[^}]*overflow: auto/);
assert.match(css, /\.is-zoomed \.replay-board-svg\s*\{[^}]*width: max\(/);
const overview = source('ReplayOverviewTabs.tsx');
assert.match(board, /replay-round-select[\s\S]*?select\(roundFirstIndex\.get\(Number\(event\.target\.value\)\)\)/);
assert.match(css, /\.replay-playback \.replay-round-list,[^{}]*\{\s*display: none/);
assert.match(css, /\.replay-playback \.replay-round-select\s*\{\s*display: block/);
assert.match(css, /\.replay-moment-heading \.replay-pill-tabs\s*\{[^}]*flex-wrap: nowrap;[^}]*overflow-x: auto/);
assert.equal(overview.match(/<\/svg>\s*<\/div>\s*\{activeRow && \(\s*<div className="replay-chart-tooltip"/g)?.length, 2);
assert.equal(overview.match(/className="replay-chart-scroll" \{\.\.\.scrollProps\}/g)?.length, 2);
assert.match(overview, /prev\?\.scrollLeft === scrollLeft \? prev : null/, 'delayed scroll must keep a fresh tooltip');
assert.match(css, /\.replay-chart-scroll\s*\{[^}]*overflow-x: auto/);
const print = css.split('@media print')[1];
assert.match(print, /:has\(\.replay-print-report\)\s*\{[^}]*overflow: visible !important;[^}]*height: auto !important/);
assert.match(print, /\.replay-print-report \.replay-table\s*\{[^}]*table-layout: fixed/);
assert.match(print, /\.replay-print-report \.replay-table :is\(th, td\)\s*\{[^}]*min-width: 0 !important;[^}]*white-space: normal/);
console.log('PASS replay layouts: compact navigation, chart geometry, missing data and print rules');
