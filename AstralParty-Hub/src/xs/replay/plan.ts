import type { ReplayAnalysisReport, ReplayStep, ReplayStepMonsterState } from '../../shared/webCloudClient.ts';
import { boardGeometry } from '../../pages/player/replay/replayBoard.ts';

/**
 * 棋盘上的东西各放在哪、这一步走过了哪几格。只算位置，怎么画在 Board.tsx 里。
 * 一格宽 100，和地图是多大没有关系。
 */

type Plan = ReplayAnalysisReport['board'];
export type Spot = readonly [x: number, y: number];
export const CELL = 100;

export interface Lay {
  spots: ReadonlyMap<number, Spot>;
  /** 每一格画多大。 */
  tile: number;
  /** 整张棋盘的画框：左、上、宽、高。 */
  box: readonly [number, number, number, number];
  near: ReadonlyMap<number, readonly number[]>;
  roads: string;
  /** 游戏里原本的格子位置。早先的回放没有，只能按相连的关系摆。 */
  official: boolean;
}

const middle = (list: number[]) => [...list].sort((a, b) => a - b)[Math.floor(list.length / 2)] ?? 1;

export function layOf(board: Plan): Lay | null {
  if (!board.nodes.length) return null;
  const { coords, isOfficialGrid: official } = boardGeometry(board);
  const points = [...coords];
  // 没有官方位置的地图：各格离最近那一格有多远，取中间那个数当一格宽。
  const unit = official
    ? 82
    : middle(points.map(([id, one]) => Math.min(...points.filter(([other]) => other !== id).map(([, two]) => Math.max(Math.abs(one.cx - two.cx), Math.abs(one.cy - two.cy)))))) || 1;
  const left = Math.min(...points.map(([, { cx }]) => cx));
  const top = Math.min(...points.map(([, { cy }]) => cy));
  const spots = new Map<number, Spot>(points.map(([id, { cx, cy }]) => [id, [Math.round(((cx - left) / unit) * CELL), Math.round(((cy - top) / unit) * CELL)]]));
  const tile = official ? 84 : 62;
  const width = Math.max(...Array.from(spots.values(), ([x]) => x));
  const height = Math.max(...Array.from(spots.values(), ([, y]) => y));
  const near = new Map<number, number[]>(board.nodes.map(({ id }) => [id, []]));
  let roads = '';
  for (const [a, b] of board.edges ?? []) {
    const from = spots.get(a);
    const to = spots.get(b);
    if (!from || !to) continue;
    near.get(a)?.push(b);
    near.get(b)?.push(a);
    roads += `M${from.join(' ')}L${to.join(' ')}`;
  }
  return { spots, tile, box: [-tile / 2 - 14, -tile / 2 - 32, width + tile + 28, height + tile + 50], near, roads, official };
}

/** 只有一条最短的路，长度又正好等于走的格数，才说得准走过哪几格。说不准时只有从哪出发、停在哪。 */
export function routeOf(near: Lay['near'], start: number, end: number, length: number): number[] {
  const far = new Map([[start, 0]]);
  const ways = new Map([[start, 1]]);
  const back = new Map<number, number>();
  const queue = [start];
  for (const here of queue) {
    for (const next of near.get(here) ?? []) {
      if (!far.has(next)) {
        far.set(next, far.get(here)! + 1);
        ways.set(next, 0);
        back.set(next, here);
        queue.push(next);
      }
      if (far.get(next) === far.get(here)! + 1) ways.set(next, ways.get(next)! + ways.get(here)!);
    }
  }
  if (ways.get(end) !== 1 || far.get(end) !== length) return [start, end];
  const path = [end];
  while (path[0] !== start) path.unshift(back.get(path[0])!);
  return path;
}

/** 这一步行动的人走过的格子，从出发的那格到停下的那格。没有动的是空的。 */
export function trailOf(lay: Lay, step: ReplayStep, before: ReplayStep | undefined): number[] {
  const now = step.players.find(({ pid }) => pid === step.actorPid);
  const was = before?.players.find(({ pid }) => pid === step.actorPid);
  if (!now || !was || now.node === was.node || !lay.spots.has(now.node) || !lay.spots.has(was.node)) return [];
  const length = Number(/走了 (\d+) 格/.exec(step.detail)?.[1]) || 0;
  return length ? routeOf(lay.near, was.node, now.node, length) : [was.node, now.node];
}

export interface Place {
  x: number;
  y: number;
  /** 想画多大。画的时候再按屏幕上的点取整。 */
  size: number;
  /** 让到后面去的，画淡一点。 */
  back: boolean;
}
export interface FoePlace extends Place {
  foe: ReplayStepMonsterState;
  node: number;
  /** 这一格一共几只。只画最前面的那只。 */
  many: number;
}

/**
 * 回放里没有人动的两步，前后写的先后也可能不一样。人按座位、怪按 Boss、编号、名字排好，
 * 不然两个小人会左右互换，露在前面的那只怪也会换成另一只。
 */
const order = (a: string | number, b: string | number) => (a < b ? -1 : a > b ? 1 : 0);
const foesFirst = (a: ReplayStepMonsterState, b: ReplayStepMonsterState) =>
  order(Number(b.isBoss), Number(a.isBoss)) || order(String(a.id ?? ''), String(b.id ?? '')) || order(a.name, b.name);

/** 同一格站了几个：正在行动的人在最前面、不缩小，别的往两边让，小一点、淡一点。 */
export function placesOf(lay: Lay, step: ReplayStep, seats: readonly string[] = []): { men: ReadonlyMap<string, Place>; foes: FoePlace[] } {
  type One = { pid?: string; foe?: ReplayStepMonsterState };
  const on = new Map<number, One[]>();
  const put = (node: number, one: One) => on.set(node, [...(on.get(node) ?? []), one]);
  for (const { node, pid } of [...step.players].sort((a, b) => order(seats.indexOf(a.pid), seats.indexOf(b.pid)))) put(node, { pid });
  for (const foe of [...step.monsters].sort(foesFirst)) put(foe.node, { foe });

  const men = new Map<string, Place>();
  const foes: FoePlace[] = [];
  for (const [node, all] of on) {
    const spot = lay.spots.get(node);
    if (!spot) continue;
    const [x, y] = spot;
    const herd = all.filter(({ foe }) => foe);
    const shown = all.filter((one) => one.pid || one === herd[0]);
    const actor = shown.find(({ pid }) => pid && pid === step.actorPid);
    const rest = shown.filter((one) => one !== actor);
    const set = ({ pid, foe }: One, dx: number, size: number, back: boolean) => {
      if (pid) men.set(pid, { x: x + dx, y, size, back });
      else if (foe) foes.push({ foe, node, x: x + dx, y, size: foe.isBoss ? size * 1.4 : size, back, many: herd.length });
    };
    if (actor) {
      // 怪往右让，人往左让。
      const right = rest.filter(({ foe }) => foe);
      const left = rest.filter(({ pid }) => pid);
      while (left.length > right.length + 1) right.push(left.pop()!);
      set(actor, rest.length === 1 ? (left.length ? 12 : -14) : 0, rest.length ? 88 : 96, false);
      left.forEach((one, i) => set(one, -30 - i * 16, 64, true));
      right.forEach((one, i) => set(one, 32 + i * 16, 64, true));
    } else {
      const each = rest.length > 2 ? 30 : 42;
      rest.forEach((one, i) => set(one, (i - (rest.length - 1) / 2) * each, rest.length === 1 ? (one.pid ? 96 : 84) : rest.length === 2 ? 74 : 60, false));
    }
  }
  return { men, foes };
}

/**
 * 上一步的每只怪，这一步是哪一只。先按编号认。早先的回放里怪没有编号，按名字认：
 * 先找还在原来那一格的，剩下的再到别的格子上找，走开的不会当成被打倒。
 */
function foesAfter(before: readonly ReplayStepMonsterState[], now: readonly ReplayStepMonsterState[]) {
  const named = (a: ReplayStepMonsterState, b: ReplayStepMonsterState) => (a.id == null || b.id == null) && a.name === b.name;
  const rules: ((a: ReplayStepMonsterState, b: ReplayStepMonsterState) => boolean)[] = [
    (a, b) => a.id != null && a.id === b.id,
    (a, b) => named(a, b) && a.node === b.node && a.hp === b.hp,
    (a, b) => named(a, b) && a.node === b.node,
    (a, b) => named(a, b) && a.hp === b.hp,
    named,
  ];
  const left = [...now];
  const found = new Map<ReplayStepMonsterState, ReplayStepMonsterState>();
  for (const same of rules) {
    for (const foe of before) {
      const at = found.has(foe) ? -1 : left.findIndex((one) => same(foe, one));
      if (at >= 0) found.set(foe, left.splice(at, 1)[0]);
    }
  }
  return found;
}

/** 这一步谁掉了血、谁回了血，写在头顶上。 */
export function hitsOf(lay: Lay, step: ReplayStep, before: ReplayStep | undefined, men: ReadonlyMap<string, Place>) {
  const hits: { x: number; y: number; change: number; up: number }[] = [];
  const used = new Map<string, number>();
  const add = (x: number, y: number, change: number) => {
    const key = `${Math.round(x / 50)},${y}`;
    const up = used.get(key) ?? 0;
    used.set(key, up + 1);
    hits.push({ x, y, change, up });
  };
  for (const one of step.players) {
    const old = before?.players.find(({ pid }) => pid === one.pid);
    const place = men.get(one.pid);
    if (old && place && old.hp !== one.hp) add(place.x, place.y, one.hp - old.hp);
  }
  const after = foesAfter(before?.monsters ?? [], step.monsters);
  for (const foe of before?.monsters ?? []) {
    const now = after.get(foe);
    const spot = lay.spots.get(foe.node);
    const change = (now ? now.hp : 0) - foe.hp;
    if (change && spot) add(spot[0], spot[1], change);
  }
  return hits;
}
