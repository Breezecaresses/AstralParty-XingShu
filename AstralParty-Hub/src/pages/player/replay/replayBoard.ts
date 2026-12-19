import type { ReplayAnalysisReport, ReplayPlayerReport, ReplayStep } from '../../../shared/webCloudClient.ts';
import { gameCatalog, isPreviewCharacter } from '../../../shared/gameLibrary.ts';
import { assetUrl, installedArtworkUrl } from '../../../shared/runtime.ts';
import { playerSeatColor, replayActor } from './replayShared.ts';
import monsterPortraits from './replayMonsterPortraits.generated.json' with { type: 'json' };

type BoardSeat = { label: string; color: string; player?: ReplayPlayerReport; portrait?: string; name?: string };
export const TEMP_SEAT_COLOR = '#64748b';

// Account headshots are the game's fixed pixel sprites. The installed
// launcher strips the web asset manifest and resolves artwork by key.
export function boardPortrait(heroId: number) {
  const hero = gameCatalog.characters.find(c => c.id === heroId);
  if (!hero?.image || isPreviewCharacter(hero)) return;
  return installedArtworkUrl(hero.image) || assetUrl(gameCatalog.assets[hero.image] || '') || undefined;
}

// Monster.Infos / STRMonster, 3.3.0. "id" in a replay identifies a spawn,
// not the species. Only catalog keys can enter an artwork URL. Some older
// replays have names but no heroId, and several forms share the same art.
const monstersByHero = new Map(monsterPortraits.map(m => [m.id, m.image]));
const monstersByName = new Map(monsterPortraits.map(m => [m.name, m.image]));
declare const __REPLAY_PNGS__: string[];
const availablePngs = new Set(typeof __REPLAY_PNGS__ === 'undefined' ? [] : __REPLAY_PNGS__);

export function monsterPortrait(m: { heroId?: number | string; name: string }, pngs: ReadonlySet<string> = availablePngs) {
  const id = typeof m.heroId === 'string' && /^\d+$/.test(m.heroId) ? Number(m.heroId) : m.heroId;
  const image = (typeof id === 'number' ? monstersByHero.get(id) : undefined) ?? monstersByName.get(m.name.trim());
  if (!image) return;
  const file = image + '.png';
  return installedArtworkUrl(image) || assetUrl(gameCatalog.assets[image] || (pngs.has(file) ? 'catalog/' + file : '')) || undefined;
}

const GRID_CELL = 82;
const GRID_PAD = 56;
export const GRID_PATTERN = { cell: GRID_CELL, start: GRID_PAD - GRID_CELL / 2 };

// Keep the full token footprint in the viewport, including legacy boards
// whose coordinates touch an edge and grids with a non-zero origin.
export function boardGeometry({ nodes, layoutMode, minSpacing }: Pick<ReplayAnalysisReport['board'], 'nodes' | 'layoutMode' | 'minSpacing'>) {
  const isOfficialGrid = layoutMode === 'official_grid' && nodes.length > 0 &&
    nodes.every(n => Number.isFinite(n.gx) && Number.isFinite(n.gy));
  const pad = isOfficialGrid ? GRID_PAD : 28;
  const unit = isOfficialGrid ? GRID_CELL : 1;
  const xs = nodes.map(n => isOfficialGrid ? n.gx! : n.x);
  const ys = nodes.map(n => isOfficialGrid ? n.gy! : n.y);
  const startX = isOfficialGrid ? Math.min(...xs) : Math.min(pad, ...xs);
  const startY = isOfficialGrid ? Math.min(...ys) : Math.min(pad, ...ys);
  const coords = new Map<number, { cx: number; cy: number }>();
  const offset = (v: number, start: number) => Math.round((pad + (v - start) * unit) * 10) / 10;
  let vbW = isOfficialGrid ? 380 : 1000;
  let vbH = isOfficialGrid ? 340 : 760;
  nodes.forEach((n, i) => {
    const cx = offset(xs[i], startX);
    const cy = offset(ys[i], startY);
    coords.set(n.id, { cx, cy });
    vbW = Math.max(vbW, cx + pad);
    vbH = Math.max(vbH, cy + pad);
  });
  const tileSize = isOfficialGrid ? GRID_CELL * Math.min(0.9, Math.max(0.68, (minSpacing ?? 1) * 0.88)) : 36;
  return { isOfficialGrid, coords, vbW: Math.round(vbW), vbH: Math.round(vbH), tileSize };
}

// A snapshot can reorder its arrays even if nobody moved. Only sort the
// new per-tile lists; playback links and calculations use the original order.
function byNode<T extends { node: number }>(items: T[], compare: (a: T, b: T) => number) {
  const groups = new Map<number, T[]>();
  for (const item of items) {
    const list = groups.get(item.node);
    if (list) list.push(item);
    else groups.set(item.node, [item]);
  }
  for (const list of groups.values()) if (list.length > 1) list.sort(compare);
  return groups;
}

export function boardOccupants({ players, monsters }: Pick<ReplayStep, 'players' | 'monsters'>, seats: ReadonlyMap<string, BoardSeat>) {
  const order = new Map(Array.from(seats.keys(), (pid, i) => [pid, i]));
  return {
    playersByNode: byNode(players, (a, b) => order.get(a.pid)! - order.get(b.pid)!),
    monstersByNode: byNode(monsters, (a, b) => Number(!!b.isBoss) - Number(!!a.isBoss) ||
      String(a.id ?? '').localeCompare(String(b.id ?? '')) || a.name.localeCompare(b.name)),
  };
}

// Each monster owns a full row, including its HP, even for two copies on
// the same tile. Keep the tile number above and living/resting players below.
export function boardOccupancy(tileSize: number, showIds: boolean, monsters: number, players: number) {
  const span = Math.max(48, tileSize);
  const height = span - (showIds ? 18 : 0);
  const pitch = monsters ? Math.min(span / 2, height / (monsters + (players ? 1 : 0))) : 0;
  // The number plate is shorter than the portrait. In crowded rows shrink
  // the portrait first so three-digit HP remains readable with IDs on.
  const scale = Math.min(span / 72, pitch / 26);
  return {
    firstY: span / 2 - height + pitch / 2, pitch,
    scale, portraitScale: scale ? Math.min(1, pitch / (36 * scale)) : 1,
    playerHeight: height - pitch * monsters,
  };
}

// The player's 40-unit sprite reaches 29 units up with its arrow and 22
// down with its rest badge. Use a single row if a monster occupies the top.
export function boardTokenLayout(tileSize: number, count: number, index: number, showIds: boolean, monsters = 0) {
  const span = Math.max(48, tileSize);
  const { playerHeight: height } = boardOccupancy(tileSize, showIds, monsters, count);
  const bottom = span / 2;
  const columns = monsters && count <= 4 ? count : Math.min(count, Math.ceil(Math.sqrt(count * span / height)));
  const rows = Math.ceil(count / columns);
  const row = Math.floor(index / columns);
  const rowSize = Math.min(columns, count - row * columns);
  const size = Math.min(count === 1 ? span * 0.66 : span / columns * 0.9, height / rows * 40 / 52);
  return {
    x: count === 1 ? bottom - size * 0.55 : (index % columns - (rowSize - 1) / 2) * span / columns,
    y: bottom - (rows - row - 1) * height / rows - size * 0.55,
    size,
  };
}

// A missing settlement seat still has a stable board id. Assign a local label
// once per replay, independent of the order of tokens on each tile.
export function boardSeats({ players, steps }: Pick<ReplayAnalysisReport, 'players' | 'steps'>) {
  const seats = new Map<string, BoardSeat>();
  const reserved = new Set(players.map(p => p.label));
  players.forEach((player, i) => seats.set(player.id, {
    player, label: player.label, color: playerSeatColor(player, i + 1),
    portrait: boardPortrait(player.heroId), name: replayActor(player, players),
  }));
  let next = 1;
  for (const step of steps) {
    for (const { pid } of step.players) {
      if (seats.has(pid)) continue;
      while (reserved.has('临' + next)) next++;
      seats.set(pid, { label: '临' + next++, color: TEMP_SEAT_COLOR });
    }
  }
  return seats;
}

export function emptyEventText(filter: string, report: Pick<ReplayAnalysisReport, 'roundTrends' | 'players'>) {
  if (filter !== 'battle') return '本局未记录这类步骤。';
  const hasTrend = report.roundTrends.some(row => row.round > 0 &&
    report.players.some(p => row.players[p.id]?.totalDamage > 0));
  return hasTrend
    ? '本局未记录独立战斗步骤，可在数据总览查看伤害走势和名场面。'
    : '本局未记录独立战斗步骤。';
}
