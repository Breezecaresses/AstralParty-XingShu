import { mark } from '../props.ts';
import type { Scene } from '../scene.ts';
import { figureInks, HIGH, SIDE, Stage, WIDE } from '../stage.ts';
import { asUsual, backdrop, blend, ease, luck } from './tricks.ts';

const BEATS = 160;
/** 平常的那段从这一拍接着演，这样停住的时候她正好跳到最高，收尾的时候正好落地。 */
const AHEAD = 36;
const FREEZE = 21;
const WINGS = 73;
const LAND = 106;
const CLOSE = 142;
const MIDDLE = 30;
const SHORE = 19;
const ICE = { white: '#ffffff', light: '#c4f3ff', mid: '#6cc0f2', line: '#0f1c4a', violet: '#b993ff' };
const TAU = Math.PI * 2;

/** 三幅极光：颜色、下边垂到第几行、什么时候落下来、条纹多密、飘得多快。 */
const CURTAINS = [
  { ink: '#8f5bff', low: 9, from: 48, tight: 0.72, pace: 0.05 },
  { ink: '#2fc9f0', low: 12, from: 38, tight: 0.88, pace: -0.07 },
  { ink: '#3df59a', low: 15, from: 29, tight: 1.05, pace: 0.09 },
];

/** 镜头：地平线在第几行，她脚下的冰面在第几行。落地时镜头抬高，冰面铺满画面。 */
function camera(beat: number) {
  const over = ease(beat, 97, LAND) - ease(beat, 133, CLOSE);
  return { shore: Math.round(SHORE - over * 14), floor: Math.round(24 - over * 6) };
}

function skyAt(x: number, y: number, beat: number) {
  let ink = blend('#070a26', '#1c3a78', Math.floor((y / SHORE) * 5) / 5);
  const star = luck(x * 7.3 + y * 61.7);
  if (star > 0.955) ink = blend(ink, '#ffffff', 0.45 + 0.4 * Math.sin(beat * 0.16 + star * 900));
  for (const { ink: glow, low, from, tight, pace } of CURTAINS) {
    const fall = ease(beat, from, from + 16);
    const hem = -6 + (low + 6) * fall + Math.sin(x * 0.14 + beat * pace) * 2.4 + Math.sin(x * 0.31 - beat * pace * 0.6) * 1.2;
    const up = hem - y;
    if (up < 0 || fall === 0) continue;
    const ray = 0.62 + 0.38 * Math.sin(x * tight + Math.sin(x * 0.21 + beat * pace) * 3 + beat * pace);
    const shine = Math.round(Math.max(0, 1 - up / 15) * ray * (up < 1.2 ? 7 : 6)) / 7;
    if (shine) ink = blend(ink, up < 1.2 ? blend(glow, '#ffffff', 0.35) : glow, shine);
  }
  const peak = 2.4 + Math.sin(x * 0.37 + 1) * 1.6 + Math.abs(((x * 0.23) % 2) - 1) * 2.2;
  const rise = SHORE - y;
  if (rise <= peak) return rise > peak - 1 ? '#8fc6ee' : blend('#22407e', '#152a5c', rise / 5);
  return ink;
}

/** 离落点有几圈远。圈是六角的，按冰面的斜度压扁。 */
function ringOf(across: number, down: number) {
  const fold = Math.abs(((Math.atan2(down, across) / TAU) * 6 + 6.5) % 1 - 0.5) * (TAU / 6);
  return Math.hypot(across, down) * (Math.cos(fold) + Math.sin(fold) * 0.58);
}

function iceAt(x: number, y: number, beat: number, poke = 99) {
  const { shore, floor } = camera(beat);
  if (y < shore) return skyAt(x, y + SHORE - shore, beat);
  if (y === shore) return '#8cc4ee';
  const deep = y - shore;
  const sway = Math.round(Math.sin(y * 0.6 + beat * 0.14) * Math.min(1.4, deep / 4));
  const ink = blend(skyAt(x + sway, SHORE - deep * (SHORE / (HIGH - shore)), beat), '#123268', 0.32);
  const far = ringOf((x - MIDDLE) / 28, (y - floor) / 12);
  // 落地以前是轻轻的波纹，落地以后光环一圈圈往外。点一下也多一圈。
  for (const from of [36, 52, 68, LAND, LAND + 6, LAND + 12, LAND + 18, LAND + 24, beat - poke]) {
    const wide = (beat - from) / 13;
    if (wide > 0 && wide < 1.4 && Math.abs(far - wide) < 0.06) return blend(ink, ICE.light, (from < LAND && poke > 15 ? 0.5 : 0.9) * (1 - wide / 1.5));
  }
  return ink;
}

/** 一片冰棱：尖头，描着边，一面亮一面暗。glint 是一道反光扫到哪，tip 是尖上的颜色。 */
function shard(stage: Stage, x: number, y: number, angle: number, long: number, half: number, glint = -1, tip = ICE.violet) {
  if (long < 2) return;
  const [cos, sin] = [Math.cos(angle), Math.sin(angle)];
  const reach = Math.ceil(long + 2);
  for (let v = -reach; v <= reach; v += 1) {
    for (let u = -reach; u <= reach; u += 1) {
      const part = (u * cos + v * sin) / long;
      const side = v * cos - u * sin;
      const wide = half * Math.min(1, 0.45 + part * 1.6, (1 - part) * 2.6);
      if (part < 0 || part > 1.04 || Math.abs(side) > Math.max(0, wide) + 0.9) continue;
      const face = Math.abs(side) > wide ? ICE.line : side * Math.sign(cos || 1) < -wide * 0.3 ? ICE.white : side * Math.sign(cos || 1) < wide * 0.4 ? ICE.light : ICE.mid;
      stage.dot(Math.round(x) + u, Math.round(y) + v, face === ICE.line ? face : Math.abs(part + side * 0.05 - glint) < 0.05 ? ICE.white : blend(face, tip, part * part * 0.8));
    }
  }
}

/** 一对冰翼：长羽从翅骨上往下往外挂，根上再盖一层短羽。open 是展开多少。 */
function wings(stage: Stage, y: number, open: number, beat: number) {
  const flap = Math.sin((beat - WINGS) * 0.42);
  for (const way of [-1, 1]) {
    const feather = (part: number, long: number, half: number) => {
      const lean = 1.5 - part * (1.75 + flap * 0.2) * open;
      const lift = Math.sin(part * 2.1) * (6.5 + flap * 1.5) * open;
      shard(stage, MIDDLE - 0.5 + way * (5 + part * 12 * open), y + 8 - lift, way > 0 ? lean : Math.PI - lean, long * Math.min(1, open * 1.4), half);
    };
    for (let i = 6; i >= 0; i -= 1) feather(i / 6, 9 + Math.sin((i / 6) * 2.2) * 7, 2);
    for (let i = 4; i >= 0; i -= 1) feather(i / 6 + 0.06, 6, 1.5);
  }
}

/** 六瓣冰花，一瓣一根冰晶，前两瓣伸到她脚前。里外两层，外层先开，瓣尖映着流动的极光。 */
const PETALS = [[-23, -15, 0], [23, -15, 0], [-28, -3, 1], [28, -3, 1], [-13, 11, 2], [13, 11, 2]] as const;
function flower(stage: Stage, floor: number, beat: number) {
  const fade = ease(beat, 132, CLOSE - 1);
  for (const [size, half, late] of [[1, 3.4, 0], [0.62, 2.2, 6]] as const) {
    for (const [across, down, order] of PETALS) {
      const from = LAND + late + order;
      const open = ease(beat, from - 1, from + 7) * (1 - fade) * size * (1 + Math.sin(beat * 0.4 + order) * 0.04);
      const tip = blend(ICE.violet, '#37f0a0', ease(beat, LAND + 6, LAND + 14) * (0.5 + 0.5 * Math.sin(beat * 0.3 - order * 1.6)));
      const tilt = late ? 0.24 * Math.sign(across) * (down > 0 ? -1 : 1) : 0;
      shard(stage, MIDDLE - 0.5, floor - 1, Math.atan2(down, across) + tilt, Math.hypot(across, down) * open, half * Math.min(1, open * 2), ((beat - from) % 14) / 9 - 0.2, tip);
    }
  }
}

/** 绕着她升起来的冰带，带着几颗冰晶。分两次画：身后的先画，身前的后画。挡着脸的那一段也放到身后。 */
function spiral(stage: Stage, beat: number, front: boolean, clear: number) {
  const spots: [number, number, number, boolean][] = [];
  for (let i = Math.floor(ease(beat, 62, WINGS + 5) * 300); i < ease(beat, 34, 62) * 300; i += 1) {
    const turn = (i / 300) * TAU * 2.4 - beat * 0.15;
    const sin = Math.sin(turn);
    const x = Math.round(MIDDLE - 0.5 + Math.cos(turn) * (18 - i / 75));
    const y = Math.round(25 - i / 13 + sin * 3);
    if ((sin > 0 && (y > clear || Math.abs(x - MIDDLE) > 11)) === front) spots.push([x, y, i, sin > 0]);
  }
  for (const [x, y, , near] of spots) stage.box(x - 1, y - 1, 3, near ? 4 : 3, ICE.line);
  for (const [x, y, i, near] of spots) {
    if (near) stage.box(x, y + 1, 1, 1, blend(ICE.mid, ICE.violet, i / 300));
    stage.dot(x, y, near ? ICE.white : blend('#93c8ff', ICE.violet, i / 300));
  }
  for (const [x, y, i, near] of spots) if (near && i % 50 === 25) stage.art(x - 2, y - 4, ['..#..', '.#w#.', '#wlm#', '#wlm#', '#wlm#', '#llm#', '.#m#.', '..#..'], { w: ICE.white, l: ICE.light, m: ICE.mid });
}

const SIDES = [[-1, 0], [1, 0], [0, -1], [0, 1]] as const;
/** 转着圈的她：转到侧面就画窄。外面留一圈亮边，凹进去的角补成深色，边才顺。 */
function skater(stage: Stage, x: number, y: number, turn: number) {
  const facing = Math.cos(turn * TAU);
  const wide = Math.max(3, Math.round(Math.abs(facing) * 8)) * 2;
  const ink = figureInks(126);
  const spots: [number, number, string][] = [];
  for (let row = 0; row < SIDE; row += 1) {
    for (let at = 0; at < wide; at += 1) {
      const column = Math.floor(((at + 0.5) * SIDE) / wide);
      const shown = ink[row * SIDE + (facing < 0 ? SIDE - 1 - column : column)];
      if (shown) spots.push([x + SIDE / 2 - wide / 2 + at, y + row, shown]);
    }
  }
  const beside = new Map<string, number>();
  for (const [a, b] of spots) for (const [u, v] of SIDES) beside.set(`${a + u},${b + v}`, (beside.get(`${a + u},${b + v}`) ?? 0) + 1);
  const filled = [...beside].filter(([, count]) => count > 1).map(([spot]) => spot.split(',').map(Number));
  for (const [a, b] of [...spots, ...filled]) for (const [u, v] of SIDES) stage.dot(Number(a) + u, Number(b) + v, ICE.light);
  for (const [a, b] of filled) stage.dot(a, b, '#1b183a');
  for (const [a, b, shown] of spots) stage.dot(a, b, shown);
}

/** 她在哪、转了几圈。 */
function pose(beat: number) {
  const slide = ease(beat, 30, 42) - ease(beat, 133, CLOSE);
  const up = ease(beat, 92, 99) - ease(beat, 99, LAND);
  const low = ease(beat, 66, 80) - ease(beat, 92, LAND);
  const y = 2 + low * 3 - up * 9 + ease(beat, 133, CLOSE) * 8;
  const spun = Math.min(1, Math.max(0, (beat - 29) / (WINGS - 29)));
  return { x: Math.round(25 - slide * 3), y: Math.round(y), turn: 0.5 + 3.5 * spun ** 1.35 + ease(beat, LAND + 3, LAND + 15) };
}

/** 画在冰面上方的一切。单独一张画布，好把倒影照着它画出来。 */
function onIce(beat: number) {
  const layer = new Stage();
  const { x, y, turn } = pose(beat);
  spiral(layer, beat, false, y + 14);
  if (beat >= LAND) flower(layer, camera(beat).floor, beat);
  if (beat >= WINGS && beat <= LAND) {
    const open = ease(beat, WINGS, WINGS + 8) * (1 - ease(beat, 94, 99) * 0.3);
    wings(layer, y, open, beat);
  }
  skater(layer, x, y, turn);
  spiral(layer, beat, true, y + 14);
  // 落地时冰翼碎成一片片，往外飞。
  const fly = beat - LAND;
  for (let i = 0; i < 18 && fly >= 0 && fly < 16; i += 1) {
    const at = MIDDLE + (i % 2 ? 1 : -1) * (10 + fly * (0.5 + luck(i) * 1.5));
    layer.box(Math.round(at), Math.round(14 - luck(i + 40) * 10 - fly * 0.9 + fly * fly * 0.09), 1, fly < 9 ? 2 : 1, i % 3 ? ICE.white : ICE.light);
  }
  // 冰花开了以后，花上一直有光点往上飘。
  for (let i = 0; i < 22; i += 1) {
    const up = (beat - LAND - 6 - i * 0.6) % 20;
    if (beat < LAND + 6 + i * 0.6 || beat - up > 128) continue;
    const at = Math.round(MIDDLE + (luck(i + 20) - 0.5) * 54 + Math.sin(up * 0.4 + i));
    if (Math.abs(at - MIDDLE) > 11) layer.box(at, Math.round(24 - up * 1.3), 1, 2, up > 14 ? ICE.light : i % 2 ? '#a8ffd8' : ICE.white);
  }
  return layer;
}

/** 倒影：越往下越淡，跟着水纹左右晃。 */
function reflect(stage: Stage, layer: Stage, floor: number, beat: number) {
  for (let y = floor; y < HIGH; y += 1) {
    const from = floor - 1 - Math.floor((y - floor) * 1.35);
    const sway = Math.round(Math.sin(y * 1.1 + beat * 0.35) * Math.min(1.3, (y - floor) / 4));
    for (let x = 0; x < WIDE; x += 1) {
      const ink = from >= 0 ? layer.cells[from * WIDE + x + sway] : '';
      const ice = stage.cells[y * WIDE + x];
      if (ink && ice) stage.dot(x, y, blend(ice, ink, 0.62 - (y - floor) * 0.025));
    }
  }
}

/** 停在半空的雪花，近处的大、远处的小，几乎不动。 */
function stillSnow(stage: Stage, beat: number) {
  for (let i = 0; i < 16; i += 1) {
    const x = Math.floor(luck(i + 3) * WIDE);
    const y = Math.floor(luck(i + 70) * 26 + (beat - FREEZE) / (i % 4 ? 26 : 13)) % HIGH;
    if (i % 4 === 0) stage.art(x - 1, y - 1, ['.l.', 'lwl', '.l.'], { w: ICE.white, l: ICE.light });
    else stage.dot(x, y, ICE.light);
  }
}

/** 给已经画好的整张画面罩一层颜色。 */
function wash(stage: Stage, ink: string, part: number) {
  stage.cells.forEach((kept, at) => { if (kept) stage.cells[at] = blend(kept, ink, part); });
}

export const aurora: Scene = {
  id: 'aurora',
  name: { zh: '真梦梓跳起来的那一刻，极光落满了冰面', en: 'Mamushi leaps, and the aurora falls across the ice' },
  season: 'winter',
  from: 'skating',
  joins: 18,
  beats: BEATS,
  still: 129,
  draw(stage, beat, poke) {
    const open = ease(beat, FREEZE + 4, 35) - ease(beat, CLOSE, 150);
    if (open < 1) asUsual('skating', stage, (beat > FREEZE && beat < CLOSE ? FREEZE : beat) + AHEAD, poke);
    if (beat > FREEZE && beat < CLOSE) wash(stage, '#4a7fe0', Math.min(0.32, (beat - FREEZE) * 0.08));
    if (beat > FREEZE && open <= 0 && beat < CLOSE) skater(stage, 25, 2, 0.5);
    if (open <= 0) return;
    // 冰面铺开和收起的时候，边上结着一圈发亮的霜。
    const frost = (x: number) => Math.max(0, 0.75 - Math.abs(open * 1.6 - (Math.abs(x - MIDDLE) / MIDDLE) * 0.6 - 0.5) * 2);
    backdrop(stage, (x, y) => {
      const ink = iceAt(x, y, beat, poke);
      return open < 1 ? blend(ink, ICE.light, frost(x)) : ink;
    }, open);
    const layer = onIce(beat);
    reflect(stage, layer, camera(beat).floor, beat);
    stillSnow(stage, beat);
    layer.cells.forEach((ink, at) => stage.dot(at % WIDE, Math.floor(at / WIDE), ink));
    const sink = Math.round((ease(beat, 36, 44) - ease(beat, 133, CLOSE)) * 9);
    const hop = poke === undefined ? 0 : Math.round(Math.sin((poke / 15) * Math.PI) * 4);
    stage.figure(124, 0, 11 + sink - hop, { rows: open < 1 ? 13 : SIDE });
    stage.figure(130, 44, 12 + sink - hop, { flip: true });
    if (beat > 33 && beat < 42) {
      mark(stage, 7, 4 + sink, '!');
      mark(stage, 51, 5 + sink, '!');
    }
    const flash = beat < LAND ? 0 : [0.3, 0.6, 0.35, 0.15][beat - LAND] ?? 0;
    if (flash) wash(stage, '#ffffff', flash);
  },
};
