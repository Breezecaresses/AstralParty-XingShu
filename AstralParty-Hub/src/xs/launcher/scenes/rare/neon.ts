import { digits, mark, toss } from '../props.ts';
import type { Scene } from '../scene.ts';
import { EDGE, figureInks, HIGH, SIDE, Stage, WIDE } from '../stage.ts';
import { asUsual, backdrop, blend, dither, ease, giant, luck } from './tricks.ts';

const [REN, GAWU] = [107, 1003];
const [PINK, CYAN, GOLD, WHITE] = ['#ff3d9e', '#35e6ff', '#ffd84a', '#ffffff'];

/** 电视屏幕在房间里的位置：左、上、宽、高。 */
const SCREEN = [4, 14, 15, 9] as const;
/** 巨兽在哪一拍被打碎，和它站定以后左上角的位置。 */
const BREAK = 142;
const BEAST = [14, -1] as const;
type Ink = (x: number, y: number) => string;

/** 每一格问一次颜色，空字不画。 */
const each = (stage: Stage, inkAt: Ink) =>
  stage.cells.forEach((_, cell) => stage.dot(cell % WIDE, Math.floor(cell / WIDE), inkAt(cell % WIDE, Math.floor(cell / WIDE))));
/** 到了 at 那一拍跳得最高，前后各 half 拍落地。 */
const hop = (beat: number, at: number, high: number, half: number) => Math.max(0, high * (1 - ((beat - at) / half) ** 2));
/** 巨兽出场时镜头抬高，地平线往下沉，天空让给它。 */
const horizon = (beat: number) => 15 + Math.round(6 * (ease(beat, 88, 102) - ease(beat, 146, 156)));
const sway = (beat: number) => 3 * Math.sin(beat / 9);
const anger = (beat: number) => ease(beat, 88, 100) - ease(beat, 143, 152);
const renAt = (beat: number) => Math.round(17 + 26 * ease(beat, 62, 80) + 6 * ease(beat, 92, 104) + 1.5 * Math.sin(beat / 5));
const gawuAt = (beat: number) => Math.round(43 - 26 * ease(beat, 63, 81) - 6 * ease(beat, 92, 104) + 1.5 * Math.sin(beat / 6 + 2));
/** 开炮的劲头，从 0 到 1，打碎以后很快收掉。 */
const charge = (beat: number) => ease(beat, 124, 136) * (1 - ease(beat, BREAK, BREAK + 5));
/** 迎面来的方块：第几拍撞到跟前，在哪条道上。 */
const BLOCKS = [[55, 17], [60, 43], [86, 17], [86, 43], [114, 48], [120, 12]] as const;
const SKY = ['#10072a', '#1d0c42', '#381060', '#651777', '#a3227f'];
const RAGE = ['#0b0418', '#1a0626', '#360a30', '#610f35', '#a01c3a'];
const PEAKS = [[3, 9], [13, 6], [21, 3], [40, 4], [48, 7], [58, 10]] as const;

function sky(beat: number): Ink {
  const [level, mad, power, flash] = [horizon(beat), anger(beat), charge(beat), hop(beat, BREAK, 0.8, 2)];
  const [sunX, sunY] = [30 - sway(beat) * 0.4, 11 + 16 * mad];
  return (x: number, y: number) => {
    const deep = (y / level) * 4;
    const band = Math.min(4, Math.floor(deep) + (dither(x, y, deep % 1) ? 1 : 0));
    let ink = blend(SKY[band], RAGE[band], mad);
    const star = luck(x * 31 + y * 7);
    if (star > 0.955 && y < level - 4) ink = blend(ink, WHITE, 0.45 + 0.4 * Math.sin(beat / 5 + star * 900));
    // 开炮时从巨兽身后射出来的一道道光。
    const turn = (Math.atan2(y - 12, x - 30) * 9) / Math.PI + beat / 9;
    if (power > 0 && turn - Math.floor(turn) < 0.5) ink = blend(ink, Math.floor(turn) % 2 ? CYAN : PINK, power * 0.75);
    // 落日：越往下切得越开，切口慢慢往下走。
    const down = y - sunY;
    const lit = (x + 0.5 - sunX) ** 2 + down ** 2 < 126 && (down < -1 || (y + 40 - beat / 5) % 4 > 0.6 + down * 0.16);
    if (lit) ink = down < -3 ? blend('#fff07a', '#ffb03b', (down + 11) / 8) : blend('#ffb03b', '#ff2f8e', (down + 3) / 9);
    return blend(ink, WHITE, flash);
  };
}

/** 远山和公路。空字是天，不画。 */
function road(beat: number): Ink {
  const [level, mad, drift, middle] = [horizon(beat), anger(beat), sway(beat), 30 - sway(beat)];
  return (x: number, y: number) => {
    const deep = y - level;
    if (deep <= 0) {
      const along = x + Math.round(drift * 0.7);
      const [peak, high] = PEAKS.reduce<readonly [number, number]>((best, one) => (one[1] - Math.abs(along - one[0]) > best[1] - Math.abs(along - best[0]) ? one : best), PEAKS[0]);
      const [side, under] = [Math.abs(along - peak), high - Math.abs(along - peak) + deep];
      if (under <= 0) return under < 0 ? '' : mad > 0.5 ? '#ff5d6c' : CYAN;
      return side === 0 || under === side || deep % 4 === 0 ? '#28669e' : '#150b38';
    }
    if (deep < 2) return blend('#ff8ad0', '#ff6a5a', mad);
    const lane = (at: number) => Math.floor((at - middle) / (deep * 0.72) + 0.5);
    const across = Math.floor(14 / deep + beat / 4) !== Math.floor(14 / (deep + 1) + beat / 4);
    if (Math.abs(Math.abs(x + 0.5 - middle) - deep * 2.1) < 0.3 + deep * 0.06) return blend(CYAN, WHITE, deep / 28);
    if (across || lane(x) !== lane(x + 1)) return blend(blend(PINK, '#ff4a3d', mad), '#8a3cff', deep / 18);
    return blend('#3a1264', '#160a33', deep / 7);
  };
}

/** 方块带着顶面，越近越大，从车底下过去。 */
function blocks(stage: Stage, beat: number) {
  for (const [at, lane] of BLOCKS) {
    const far = 1.1 + (at - beat) / 4;
    if (far > 5 || far < 0.7) continue;
    const size = Math.max(2, Math.round(11 / far));
    const [x, y] = [Math.round(30 + (lane - 30) / far * 1.1 - size / 2), Math.round(horizon(beat) + ((28 - horizon(beat)) * 1.1) / far) - size];
    const [ink, lit] = at > 100 ? ['#ff4a3d', '#ffb0a0'] : ['#ff9a2e', '#fff0a0'];
    stage.box(x - 1, y - 1, size + 2, size + 2, EDGE);
    stage.box(x, y, size, size, ink);
    stage.box(x, y, size, Math.ceil(size / 4), lit);
    if (size > 4) stage.box(x + 1, y + Math.ceil(size / 4) + 1, size - 2, size - Math.ceil(size / 4) - 2, '#7a1f3a');
  }
}

const EYE = ['yy....', 'yyyy..', 'yRwyy.', '.yywy.'];
const JAW = ['rrrrrrrrrr', 'rwwrwwrwwr', 'r........r', 'r.w.ww.w.r', '.rrrrrrrr.'];
/** 巨兽是大只的嘎呜剪影，眼睛嘴巴发光，下半身在山后面。 */
function beast(stage: Stage, beat: number) {
  if (beat < 88 || beat >= BREAK) return;
  const hurt = ease(beat, 130, BREAK);
  const [x, y] = [BEAST[0] + Math.round(Math.sin(beat / 6)) + (hurt > 0.1 ? beat % 2 : 0), BEAST[1] + Math.round(26 * (1 - ease(beat, 89, 105)))];
  giant(stage, GAWU, x, y, 2, (ink, column, row) => {
    const skin = ink === EDGE ? '#ff3d6e' : ink === '#88ebd7' && row < 6 ? '#2fa9c9' : column + row < 11 ? '#6b3aa8' : column + row < 17 ? '#4a2480' : '#331560';
    return luck(column * 17 + row) < hurt * 0.7 ? blend(skin, WHITE, 0.85) : skin;
  });
  const inks = { y: GOLD, w: WHITE, R: '#ff4a3d', r: '#ff4a3d' };
  stage.box(x + 7, y + 11, 17, 9, '#1c0a38');
  for (const left of [8, 17]) stage.art(x + left, y + 10, EYE, inks, left > 8);
  stage.art(x + 10, y + 15, beat > 121 || beat % 12 < 7 ? JAW : JAW.slice(0, 2), inks);
}

/** 打碎以后，每一块往外飞，越飞越散。 */
function shards(stage: Stage, beat: number) {
  const step = beat - BREAK;
  figureInks(GAWU).forEach((ink, cell) => {
    if (!ink || step < 0 || step > 18) return;
    const [x, y] = [BEAST[0] + (cell % SIDE) * 2, BEAST[1] + Math.floor(cell / SIDE) * 2];
    const push = (1 - (1 - step / 18) ** 2) * (1 + 2 * luck(cell));
    const size = Math.round(2 + 2.4 * luck(cell + 300) - step / 7);
    stage.box(Math.round(x + (x - 29) * push), Math.round(y + (y - 13) * push + step * step * 0.07), size, size, [PINK, CYAN, GOLD, '#8a3cff', WHITE][Math.floor(luck(cell + 600) * 5)]);
  });
}

/** 一道有粗细的光，外面是颜色，中间是白的。 */
function beam(stage: Stage, from: readonly [number, number], to: readonly [number, number], thick: number, ink: string) {
  for (const [wide, tone] of [[thick, ink], [thick * 0.65, blend(ink, WHITE, 0.55)], [thick * 0.35, WHITE]] as const) {
    for (let i = 0; i <= 40; i += 1) {
      const size = Math.round(wide * (1 - i / 80));
      stage.box(Math.round(from[0] + ((to[0] - from[0]) * i) / 40 - size / 2), Math.round(from[1] + ((to[1] - from[1]) * i) / 40 - size / 2), size, size, tone);
    }
  }
}

/** 从背后看的飞行摩托：两边把手，中间一只发光的大轮子。 */
const BIKE = [
  '##................##', '#AA##..........##AA#', '.#aaD##########Daa#.', '..##DDDDDDDDDDDD##..', '.##aDDaaaaaaaaDDa##.', '#waDDd#AwwwwA#dDDaw#',
  '#aDDd#aAwwwwAa#dDDa#', '.###d#a######a#d###.', '....#.#aDDDDa#.#....', '......#aAAAAa#......', '.......######.......',
];
const MOUSE = ['.##...##.', '#mm###mm#', '#mPmmmPm#', '.#mkmkm#.', '.#mmpmm#.'];
const FUR = { m: '#a5a5a5', P: '#f7a8c4', k: '#0d0a14', p: '#ff5c9a' };
/** 骑着车的小人。at 是它的走法，用来算车身往哪边歪、光轨往哪边弯。 */
function rider(stage: Stage, id: number, at: (beat: number) => number, beat: number, up: number, ink: string) {
  const x = at(beat);
  const lean = Math.max(-1, Math.min(1, x - at(beat - 2)));
  // 从画面底下冲进来；巨兽和 WIN 出场时往下让一让。
  const floor = 28 + Math.round(3 * ease(beat, 92, 104) + 7 * ease(beat, 144, 152) + 34 * (1 - ease(beat, 40, 52)));
  for (let row = floor - 5; row < HIGH; row += 1) {
    const back = at(beat - (row - floor + 5) * 0.8);
    for (const side of [-8, 5]) stage.box(back + side, row, 3, 1, blend(ink, WHITE, 0.3));
    stage.box(back - 2, row, 4, 1, row % 2 ? ink : WHITE);
  }
  const [y, left, top] = [floor - Math.round(up), x - 8 + lean, floor - Math.round(up) - 20];
  figureInks(id).forEach((has, cell) => {
    if (!has || cell >= 11 * SIDE) return;
    for (const [a, b] of [[-1, 0], [1, 0], [0, -1]] as const) stage.dot(left + (cell % SIDE) + a, top + Math.floor(cell / SIDE) + b, ink);
  });
  stage.figure(id, left, top, { rows: 11 });
  const inks: Record<string, string> = { '#': EDGE, a: ink, A: blend(ink, WHITE, 0.6), w: WHITE, D: '#4b4a86', d: '#2b2858' };
  BIKE.forEach((row, down) => [...row].forEach((sign, along) => stage.dot(x - 10 + along, y - 10 + down + Math.round((lean * (along - 9.5)) / 8), inks[sign] ?? '')));
  if (id === REN) stage.art(left + 3, top - 4, MOUSE, FUR);
}

const WIN = ['X...X.XXX.X...X', 'X...X..X..XX..X', 'X.X.X..X..X.X.X', 'XXXXX..X..X..XX', '.X.X..XXX.X...X'];
/** 一格放大成三格的 WIN，外面一圈黑边再一圈亮边。 */
function win(stage: Stage, beat: number) {
  const grown = ease(beat, 147, 153) * (1 + 0.12 * hop(beat, 153, 1, 3));
  const on = (x: number, y: number) => WIN[Math.floor(((y - 9) / grown + 7.5) / 3)]?.[Math.floor(((x - 30) / grown + 22.5) / 3)] === 'X';
  const near = (x: number, y: number, by: number) => [-by, 0, by].some((a) => [-by, 0, by].some((b) => on(x + a, y + b)));
  // 笔画之间的空当全涂黑，亮边只留在外面。
  const between = (x: number, y: number) => (on(x - 2, y) && on(x + 2, y)) || (on(x, y - 2) && on(x, y + 2));
  each(stage, (x, y) => {
    if (grown < 0.3 || !on(x, y)) return grown < 0.3 ? '' : near(x, y, 1) || between(x, y) ? EDGE : near(x, y, 2) ? CYAN : '';
    if (Math.abs(x + y - (beat - 153) * 7) < 3) return WHITE;
    return y < 9 ? blend('#fffbd0', GOLD, (y - 1) / 7) : blend('#ff8a3c', PINK, (y - 9) / 6);
  });
}

/** 霓虹世界。whole 是连左右两边都画满，缩在电视里的时候用。 */
function world(stage: Stage, beat: number, poke: number | undefined, whole: boolean) {
  const lay = whole ? each : backdrop;
  lay(stage, sky(beat));
  beast(stage, beat);
  lay(stage, road(beat));
  blocks(stage, beat);
  win(stage, beat);
  const [extra, power] = [poke === undefined ? 0 : hop(poke, 6, 4, 7), charge(beat)];
  for (const [at, side, ink] of [[renAt(beat), 31, PINK], [gawuAt(beat), 29, CYAN]] as const) {
    // 点一下，两辆车各往前多打一道光。
    if (extra > 0) beam(stage, [at, 16], [30, horizon(beat) - 3], 4, ink);
    if (power > 0) beam(stage, [at, 20], [side, 12], power * 9, ink);
  }
  each(stage, (x, y) => {
    const far = Math.hypot(x - 30, y - 12) / (1 + power * 4 + 5 * ease(beat, 136, BREAK));
    return far > 1 || !power ? '' : far < 0.6 ? WHITE : far < 0.82 ? '#fff0a0' : GOLD;
  });
  shards(stage, beat);
  const score = beat < 96 ? BLOCKS.filter(([at]) => beat > at).length : 0;
  for (const [x, y] of [[23, 1], [25, 1], [24, 0], [24, 2], [24, 1]] as const) if (score) digits(stage, x, y, `${score}00`, x === 24 && y === 1 ? WHITE : EDGE);
  if (beat > 160) return;
  const [renUp, gawuUp] = [[55, 86, 114], [60, 72, 87, 120]].map((ats) => Math.max(...ats.map((at) => hop(beat, at, at === 72 ? 8 : 6, 7))));
  const cheer = extra + (beat > 152 ? 2 * Math.abs(Math.sin((beat - 152) / 3)) : 0);
  rider(stage, GAWU, gawuAt, beat, gawuUp + cheer, CYAN);
  rider(stage, REN, renAt, beat, renUp + cheer, PINK);
}

/** 电视。zoom 从 0 到 1，它越来越大，最后屏幕就是整张画。 */
function television(stage: Stage, beat: number, zoom: number, poke?: number) {
  const inside = new Stage();
  world(inside, beat, poke, true);
  const [left, top, wide, high] = [0, 0, WIDE, HIGH].map((to, i) => Math.round(SCREEN[i] + (to - SCREEN[i]) * zoom));
  const rim = 1 + Math.round(zoom * 2);
  for (const by of [rim + 1, rim]) stage.box(left - by, top - by, wide + by * 2, high + by * 2, by > rim ? EDGE : '#8a829e');
  each(stage, (x, y) => {
    const [along, down] = [(x + 0.5 - left) / wide, (y + 0.5 - top) / high];
    if (along < 0 || along > 1 || down < 0 || down > 1) return '';
    // 刚打开时屏幕先亮成一片白。
    return blend(inside.cells[Math.floor(down * HIGH) * WIDE + Math.floor(along * WIDE)], WHITE, 1 - ease(beat, 21, 27));
  });
}

/** 平常的房间。坐着的两个人和零食会被吸走，离电视近的先走，人就被拉成一长条；回来的时候另外画。 */
function room(stage: Stage, beat: number) {
  const usual = new Stage();
  asUsual('games', usual, beat < 42 ? 20 + (beat % 6) : Math.max(38, beat - 128));
  usual.cells.forEach((ink, cell) => {
    const [x, y] = [cell % WIDE, Math.floor(cell / WIDE)];
    const gone = x > 21 && y > 8 && y < 28 ? ease(beat, 27 + (x - 22) / 9, 34 + (x - 22) / 9) : 0;
    if (gone < 1) stage.box(Math.round(x + (12 - x) * gone), Math.round(y + (18 - y) * gone), ink && gone > 0.05 ? 2 : 1, 1, ink);
  });
}

/** 屏幕透出来的光。点一下，再往外荡开一圈。 */
function glow(stage: Stage, power: number, beat: number, poke?: number) {
  each(stage, (x, y) => {
    const far = Math.hypot(x - 11, (y - 18) * 1.4);
    if (poke !== undefined && Math.abs(far - 10.5 - poke * 2) < 1.5) return far < 10.5 + poke * 2 ? CYAN : PINK;
    return y < HIGH - 2 && dither(x, y, power * (1 - far / 46) * 0.9) ? (Math.floor(far / 5 - beat / 3) % 2 ? '#7a2a86' : '#2a5f9e') : '';
  });
}

/** 恋和嘎呜打着游戏，被吸进电视里骑摩托、打巨兽，赢了再被吐出来。 */
export const neon: Scene = {
  id: 'neon',
  name: { zh: '恋和嘎呜被吸进游戏里，骑着飞行摩托打赢了巨兽', en: 'Ren and Gawu get pulled into the game and beat the giant boss on hoverbikes' },
  season: 'winter',
  from: 'games',
  beats: 176,
  still: 133,
  draw(stage, beat, poke) {
    if (beat < 22 || beat > 173) asUsual('games', stage, beat < 22 ? beat : beat - 128, poke);
    else if (beat > 41 && beat < 161) world(stage, beat, poke, false);
    else {
      glow(stage, ease(beat, 21, 29) - ease(beat, 168, 174), beat, poke);
      room(stage, beat);
      if (beat < 28) for (const x of [39, 53]) mark(stage, x, 4, '!');
      television(stage, beat, ease(beat, 32, 42) - ease(beat, 160, 167), poke);
      for (const [id, from, x] of [[REN, 161, 24], [GAWU, 165, 43]] as const) {
        const part = Math.min(1, (beat - from) / 8);
        if (part > 0) stage.figure(id, ...toss([4, 10], [x, 12], part, 7), { turn: Math.floor(part * 4) });
      }
    }
  },
};
