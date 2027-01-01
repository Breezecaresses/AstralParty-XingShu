import { INKS, mark, toss } from '../props.ts';
import type { Scene } from '../scene.ts';
import { EDGE, HIGH, Stage, WIDE } from '../stage.ts';
import { asUsual, backdrop, blend, dither, ease, luck } from './tricks.ts';

const [MASAO, TOY] = [1011, 1072];
/** 机械恐龙的颜色，绿、蓝、黄照着玩具来。 */
const SKIN: Record<string, string> = {
  h: '#8fe08c', g: '#499f60', G: '#2b6b4a', d: '#1d4238', D: '#2c5c4c', k: '#2a2440', y: '#f3e87c', Y: '#c4a24c', e: '#7ec8ef', E: '#4683b8', w: '#ffffff',
};
const [HOT, PALE, BLUE, DEEP] = ['#eaffff', '#b8f8ff', '#4fe3f5', '#1c7fb8'];
/** 远处炸开的那一拍，和玩具在柜子上的位置。 */
const BOOM = 100;
const HOME = [11, 15] as const;
/** 从 from 起亮起来，到 to 又灭掉，中间一直亮着，两头各走 soft 拍。 */
const during = (beat: number, from: number, to: number, soft: number) => ease(beat, from, from + soft) * (1 - ease(beat, to - soft, to));
/** 恐龙往左走了多远。 */
const walked = (beat: number) => 32 * Math.min(1, Math.max(0, (beat - 50) / 24));
/** 镜头往左摇了多远，喷激光的时候给左边让出地方。 */
const panned = (beat: number) => Math.round(15 * during(beat, 72, 124, 11));
/** 落地时整个画面往下震几格。 */
const quake = (beat: number) => [2, 1, 1][beat - 41] ?? 0;
type InkAt = (x: number, y: number) => string;
const cellOf = (layer: Stage, x: number, y: number) => (x < 0 || x >= WIDE || y < 0 || y >= HIGH ? '' : layer.cells[y * WIDE + x]);
/** 每一格问一遍 inkAt，空字不画。 */
function paint(stage: Stage, inkAt: InkAt) {
  for (let y = 0; y < HIGH; y += 1) for (let x = 0; x < WIDE; x += 1) stage.dot(x, y, inkAt(x, y));
}
/** 照 inkAt 画，再描一圈边。 */
function outlined(stage: Stage, inkAt: InkAt, edgeAt: (x: number, y: number) => boolean = () => true) {
  const near = (x: number, y: number) => inkAt(x - 1, y) || inkAt(x + 1, y) || inkAt(x, y - 1) || inkAt(x, y + 1);
  paint(stage, (x, y) => inkAt(x, y) || (edgeAt(x, y) && near(x, y) ? EDGE : ''));
}
/** 沿着几个关节画一条有粗细的身子。across 从背上的 -1 到肚子的 1，along 是离第一个关节多远。 */
function limb(layer: Stage, joints: readonly (readonly [x: number, y: number, thick: number])[], inkAt: (across: number, along: number) => string) {
  paint(layer, (x, y) => {
    let [near, ink, passed] = [0.2, '', 0];
    joints.slice(1).forEach(([bx, by, b], i) => {
      const [ax, ay, a] = joints[i];
      const [wide, high, length] = [bx - ax, by - ay, Math.hypot(bx - ax, by - ay)];
      const part = Math.min(1, Math.max(0, ((x - ax) * wide + (y - ay) * high) / (length * length)));
      const thick = a + (b - a) * part;
      const gap = Math.hypot(x - ax - wide * part, y - ay - high * part) - thick;
      if (gap < near) [near, ink] = [gap, inkAt((wide * (y - ay) - high * (x - ax)) / length / thick, passed + part * length)];
      passed += length;
    });
    return ink;
  });
}

/** 头的位置、嘴张多大：蓄力时后仰，喷的时候低头，最后仰头大叫。 */
function headOf(beat: number) {
  const [rear, low, roar] = [during(beat, 74, 88, 4), during(beat, 85, 113, 4), during(beat, 116, 130, 4)];
  const [nod, kick] = [beat > 50 && beat < 74 && walked(beat) % 8 < 3 ? 1 : 0, beat >= 89 && beat < 102 ? beat % 2 : 0];
  return { x: Math.round(rear * 2 - low * 2 + roar) + kick, y: Math.round(low * 3 - rear * 2 - roar * 2 + 3 * ease(beat, 129, 133)) + nod, jaw: Math.round(Math.max(rear * 2, low * 5, roar * 4)) };
}

/** 一条腿。前半圈踩着地往后退，后半圈抬起来往前迈。 */
function leg(layer: Stage, hip: number, phase: number, far: boolean) {
  const [own, at] = [new Stage(), phase % 1];
  const lift = at < 0.5 ? 0 : Math.round(Math.sin((at - 0.5) * 2 * Math.PI) * 3);
  const step = Math.round(at < 0.5 ? at * 16 - 4 : 12 - at * 16);
  limb(own, [[hip + 1, 18, far ? 3.6 : 4.6], [hip - 1 + step * 0.6, 22.5 - lift * 0.6, 2.8], [hip + step + 1.5, 25.5 - lift, 1.8]], (across, along) =>
    SKIN[along > 4.6 && along < 6 ? (far ? 'k' : 'E') : far ? (across > 0.3 ? 'D' : 'd') : across > 0.4 ? 'h' : across > -0.4 ? 'g' : 'G']);
  own.art(hip + step - 4, 26 - lift, far ? ['..dddddd', '.ddddddd', 'YdYdYddd'] : ['..gggggg', '.ghhgggg', 'wgwgwggg'], SKIN);
  if (!far) own.art(hip - 1, 16, ['.www.', 'wEEEw', 'wEeEw', 'wEEEw', '.www.'], SKIN);
  // 露在身子外面的那一段，边留给整张图一起描。
  outlined(layer, (x, y) => cellOf(own, x, y), (x, y) => Boolean(cellOf(layer, x, y)));
}
/** 背鳍，从尾巴尖排到脖子：根在哪，露出几行。 */
const FIN = ['...f.', '..fF.', '..fFf', '.ffFf', 'fffFf', 'fffFf', 'fffff'];
const FINS = [[39, 14, 2], [36, 14, 4], [31, 13, 5], [25, 9, 7], [20, 8, 6], [15, 8, 4]] as const;
/** 身子、尾巴、背鳍和腿。画在自己的一张小画布上，脚底在第 28 行。 */
function bodyOf(beat: number) {
  const [layer, head, phase, swing] = [new Stage(), headOf(beat), walked(beat) / 16, Math.sin(beat * 0.26) * 2];
  leg(layer, 27, phase + 0.5, true);
  FINS.forEach(([x, y, rows], i) => {
    // 从尾到头一片片充满，最后又一片片灭掉。
    const lit = ease(beat, 55 + i * 3.4, 59 + i * 3.4) * (1 - ease(beat, 118 + i * 1.7, 121 + i * 1.7));
    const sway = i < 2 ? Math.round(swing * (0.9 - i * 0.4)) : 0;
    layer.art(x, y - rows + 3 + sway, FIN.slice(0, rows), { f: blend('#6a5a96', BLUE, lit), F: blend('#9484c0', HOT, lit) });
  });
  limb(layer, [[12 + head.x, 15 + head.y, 4], [17, 15.5, 5.4], [26, 16.5, 5.6], [33, 18.5, 3.8], [39, 17.5 + swing * 0.5, 2.3], [44, 13 + swing, 0.8]], (across, along) => {
    // 一道光沿着线路从尾巴往头上跑。
    if (Math.abs(across + 0.12) < 0.13 && along > 14) return (along + beat * 2) % 12 < 4 ? HOT : BLUE;
    if (across > 0.42 && along < 24) return Math.floor(along) % 3 ? SKIN.y : SKIN.Y;
    if (along > 4 && along < 13 && across > -0.62) return along < 5.2 || along > 12 || across < -0.45 ? SKIN.E : SKIN.e;
    if (along > 14 && Math.floor(along + across * 1.5) % 5 === 0) return SKIN.G;
    return across < -0.5 ? SKIN.h : across < 0.25 ? SKIN.g : SKIN.G;
  });
  layer.art(15, 13, ['.www.', 'wCCCw', 'wCHCw', 'wCCCw', '.www.'], { w: SKIN.w, C: BLUE, H: HOT });
  leg(layer, 25, phase, false);
  layer.art(9, 20, ['..#####', '.#hggg#', '#wgG##.', '#w#w#..', '.#.#...'], SKIN);
  return layer;
}
const SKULL = ['.......hhhhh....', '..hhhhhhhhhhhh..', '.hkhg####ggghhh.', 'hhggg#iii#gggggg', 'hgggggg###gggGgg', 'GgGgGgGgggkkgGgg', '.w.w.w.w..#kkGGG'];
const JAW = ['.w.w.w.w..kGGG', '.gggggggggGGG.', '..GGGGGGGGGG..'];
function headLayer(beat: number) {
  const [layer, { x, y, jaw }] = [new Stage(), headOf(beat)];
  for (let column = 1; column < 14; column += 1) {
    const drop = Math.round(jaw * (1 - column / 15));
    layer.box(x + column, y + 17, 1, drop + 1, blend('#6e2240', HOT, during(beat, 76, 106, 6)));
    JAW.forEach((row, down) => layer.dot(x + column, y + 17 + drop + down, SKIN[row[column]] ?? ''));
  }
  // 电快用完时眼睛先暗下去。
  layer.art(x, y + 11, SKULL, { ...SKIN, i: blend(HOT, '#5a4a78', ease(beat, 127, 131)) });
  return layer;
}

/** 把小画布贴上来，描一圈边，左边迎着光。(x, y) 是两脚中间落在哪，tint 是整个染成亮青色的程度。 */
function stamp(stage: Stage, layer: Stage, x: number, y: number, size: number, light: string, tint: number) {
  const inkAt: InkAt = (column, row) => cellOf(layer, Math.round(24 + (column - x) / size), Math.round(28 + (row - y) / size));
  const lit = (ink: string, column: number, row: number) => ink && blend(inkAt(column - 1, row) ? ink : blend(ink, light, 0.5), BLUE, tint);
  outlined(stage, (column, row) => lit(inkAt(column, row), column, row));
}

/** 一层楼：每栋 wide 格宽，最高到 top，窗户亮着 lamps 这么多。不是楼的地方返回空字。 */
function tower(x: number, y: number, wide: number, top: number, wall: string, lamps: number, seed: number) {
  const [block, along] = [Math.floor(x / wide), ((x % wide) + wide) % wide];
  const roof = top + Math.floor(luck(block + seed) * 8);
  if (y < roof) return along === wide >> 1 && y === roof - 1 && luck(block * 3 + seed) > 0.5 ? wall : '';
  if (along === wide - 1) return blend(wall, '#000000', 0.35);
  if (along % 2 === 1 && (y - roof) % 2 === 1 && luck(x * 7 + y * 31 + seed) < lamps) return luck(x + y * 5) > 0.3 ? '#ffd76a' : '#ff9d5c';
  return y === roof ? blend(wall, '#8a6fc0', 0.4) : wall;
}
const FIRE = ['#ffffff', '#fff3b0', '#ffc83d', '#ff7a2e', '#d93a5c', '#7a2a68'];
const PUFFS = [[0, 4, 11], [-10, 2, 7], [10, 3, 7.5], [-8, 9, 6], [4, 12, 8], [-3, 15, 5]] as const;
/** 远处的火球，在楼后面。几团烟火挤成一朵，越往后越往上翻。 */
function fire(x: number, y: number, age: number) {
  if (age < 0 || age > 26 || !dither(x, y, (27 - age) / 13)) return '';
  const size = ease(age, -3, 9);
  const far = Math.min(...PUFFS.map(([along, up, thick], i) => Math.hypot(x - 13 - along * size, y - 19 + up * size + age * 0.2) / (thick * size + Math.sin(age * 0.5 + i * 2) * 0.6)));
  const core = Math.hypot(x - 13, y - 18 + age * 0.2) / (17 * size);
  return far > 1 ? '' : FIRE[Math.min(5, Math.floor(core * 2.4 + far * 2 + age * 0.11 + (dither(x, y, 0.5) ? 0.4 : 0)))];
}
const SKY = ['#17123a', '#231a52', '#38246a', '#5c2f7c', '#8f3f85', '#c8587f', '#c8587f'];
function city(stage: Stage, beat: number, open: number) {
  const [went, moon] = [walked(beat) + panned(beat), 13 + panned(beat) * 0.8];
  backdrop(stage, (x, row) => {
    const y = row - quake(beat);
    // 炸开以后停电，窗户过一阵才陆续亮回来。
    const outage = beat > BOOM + 2 && beat < 116 + luck(x * 3 + y) * 12;
    let ink = tower(x - Math.round(went * 0.6) + 200, y, 7, 17, '#1d1540', outage ? 0 : 0.5, 9) || fire(x, y, beat - BOOM)
      || tower(x - Math.round(went * 0.25) + 100, y, 5, 13, '#3a2a68', outage ? 0 : 0.22, 40);
    if (!ink) {
      const disc = Math.hypot(x - moon, y - 9);
      ink = SKY[Math.max(0, Math.floor(y / 5 + (dither(x, y, (y % 5) / 5) ? 1 : 0)))];
      if (disc < 10) ink = Math.hypot(x - moon - 4, y - 5) < 2.3 || Math.hypot(x - moon + 5, y - 11) < 1.8 ? '#cdb9dc' : disc > 8.8 ? '#d9c6e4' : '#f6ead8';
      else if (y < 14 && luck(luck(x + 7) * 91 + y * 3.7) > 0.972) ink = (x + (beat >> 3)) % 3 ? INKS.l : INKS.w;
      ink = blend(ink, '#ff8a4a', 0.5 * during(beat, BOOM, 134, 3) * (y / HIGH));
    }
    return blend(blend(ink, '#080618', 0.5 * during(beat, 74, 101, 8)), '#fff6e0', [0.35, 0.85, 0.6, 0.3][beat - BOOM + 2] ?? 0);
  }, open);
}

/** 一团光，外面一圈网点。 */
const ball = (stage: Stage, x: number, y: number, size: number) => paint(stage, (column, row) => {
  const far = Math.hypot(column - x, row - y);
  return far < size * 0.6 ? INKS.w : far < size * 0.85 ? PALE : far < size ? BLUE : far < size + 1.6 && dither(column, row, 0.5) ? DEEP : '';
});
/** 往外扩的一圈光。flat 越小压得越扁，full 是网点有多密。 */
const ring = (stage: Stage, x: number, y: number, size: number, thick: number, flat: number, ink: string, full: number) => paint(stage, (column, row) => {
  const off = size - Math.hypot(column - x, (row - y) / flat);
  return off >= 0 && off < thick && dither(column, row, full) ? (off < thick / 2 ? INKS.w : ink) : '';
});
/** 激光打到左边缘的哪一行：先扫过街面，再抬起来扫过楼顶，最后停在天边。 */
const aim = (beat: number) => 31 - 25 * ease(beat, 87, 96) + 12 * ease(beat, 95, 100);
function laser(stage: Stage, x: number, y: number, beat: number) {
  const power = during(beat, 86, 108, 3) * (1 - 0.5 * ease(beat, 101, 107));
  ball(stage, x, y, beat < 90 ? 5 : power * 5);
  paint(stage, (column, row) => {
    if (column > x) return '';
    const off = (at: number) => Math.abs(row - y - (aim(at) - y) * (1 - column / x));
    const half = power * (3.4 + Math.sin(column * 0.8 + beat * 2.1) * 0.5 + ((column + beat * 3) % 14 < 3 ? 0.9 : 0));
    if (off(beat) < half) return off(beat) < half * 0.5 ? INKS.w : off(beat) < half * 0.75 ? PALE : BLUE;
    // 扫过去的地方留一片余辉。
    return [0, 1, 2, 3].some((ago) => off(beat - ago) < (ago ? half * 0.8 : half + 1.5) && dither(column, row, 0.6 - ago * 0.14)) ? DEEP : '';
  });
}
/** 快用完的电池。 */
function gauge(stage: Stage, beat: number) {
  const left = Math.max(0, 4 - Math.floor((beat - 114) / 4));
  stage.box(45, 1, 13, 7, EDGE);
  stage.art(46, 2, ['llllllllll.', 'lkkkkkkkkll', 'lkkkkkkkkll', 'lkkkkkkkkll', 'llllllllll.'], { l: INKS.l, k: '#201a30' });
  stage.box(47, 3, left * 2, 3, left > 2 ? '#7fe08c' : left > 1 ? INKS.y : INKS.r);
}

/** 玩具：先是眼睛亮了一下，再从电池仓往外把线路一格格点亮。 */
function toy(stage: Stage, lit: number, gleam: number) {
  const swap: Record<string, string> = {};
  for (let cell = 16; cell < 224; cell += 1) {
    const [column, row] = [cell % 16, cell >> 4];
    if ((row < 5 ? column > 0 && column < 9 : column > 4 && column < 11) && (row % 3 === 2 || column % 4 === 1) && Math.hypot(column - 7, row - 9) < lit * 13) swap[`${column},${row}`] = row % 3 === 2 ? HOT : BLUE;
  }
  stage.figure(TOY, 3, 0, { swap });
  if (gleam) stage.art(3, 2, ['bbbbwwwbbbb'.slice(5 - gleam, 6 + gleam).padStart(6 + gleam, '.')], { b: BLUE, w: INKS.w });
}
/** 雅央骑在头上，举着两只手。 */
function rider(stage: Stage, x: number, y: number, beat: number) {
  const glad = (beat > 54 && beat < 74) || beat > 102;
  const up = y - (glad ? Math.round(Math.abs(Math.sin(beat * 0.4)) * 2) : 0);
  stage.figure(MASAO, x, up);
  for (const side of [-3, 14]) stage.art(x + side, up + (glad ? 3 - (beat >> 2) % 2 : 8), ['.##.', '#ss#', '#ss#', '#cc#', '#cc#', '#cc#', '.##.'], { s: '#ffe3e1', c: '#89d7c4' });
}
/** 平常的屋子暗下来。玩具和雅央另外画，这里先擦掉。 */
function room(stage: Stage, beat: number) {
  if (beat >= 38 && beat <= 138) return;
  asUsual('dinosaur', stage, beat < 38 ? 24 : beat - 120);
  const dim = 0.65 * (beat < 38 ? ease(beat, 24, 31) : 1 - ease(beat, 142, 148));
  const apart = (x: number, y: number) => (x < 20 && y < 16) || (x > 24 && x < 42 && y > 11 && y < 28);
  stage.cells.forEach((ink, i) => { stage.cells[i] = !ink || apart(i % WIDE, Math.floor(i / WIDE)) ? '' : blend(ink, '#0b0820', dim); });
}

export const dinosaurAwake: Scene = {
  id: 'dinosaur-awake',
  name: { zh: '雅央换上新电池，旧恐龙玩具变成了巨大的机械恐龙', en: 'With new batteries, Masao’s old toy dinosaur wakes up as a giant robot' },
  season: 'winter',
  from: 'dinosaur',
  beats: 160,
  still: 105,
  draw(stage, beat, poke) {
    if (beat < 24 || beat >= 148) return asUsual('dinosaur', stage, beat < 24 ? beat : beat - 120, poke);
    room(stage, beat);
    const open = ease(beat, 30, 38) * (1 - ease(beat, 138, 148));
    if (open > 0) city(stage, beat, open);
    const age = beat - BOOM;
    // 冲击波：一个大圆，一圈贴着地。
    if (age > 0 && age < 18) ring(stage, 13, 19, age * 3.2, 4, 1, '#ffc83d', 1.2 - age / 18);
    if (age > 0 && age < 9) ring(stage, 13, 24, age * 5, 5, 0.2, '#ff9d5c', 1.1 - age / 12);
    if (beat > 40 && beat < 50) ring(stage, 38, 28, (beat - 40) * 5, 4, 0.22, '#cfa8e8', 1.1 - (beat - 41) / 9);
    // 变大时从柜子上跳过去，变小以后再从雅央头顶跳回来。
    const [early, big] = [beat < 60, beat >= 32 && beat < 145];
    const size = early ? 0.45 + 0.55 * ease(beat, 32, 41) : 1 - (0.55 * Math.floor(ease(beat, 130, 138) * 6)) / 6;
    const spot = early ? toss(HOME, [38, 28], Math.min(1, (beat - 32) / 9), 10) : beat < 137 ? [38 + Math.round(12 * ease(beat, 130, 136)), 28] : toss([50, 28], HOME, (beat - 137) / 8, 14);
    const [x, y] = [spot[0] + panned(beat), spot[1] + quake(beat)];
    const head = headOf(beat);
    const [seat, mouthX, mouthY] = [[x - 23 + head.x, y - 28 + head.y] as const, x - 24 + head.x, y - 9 + head.y];
    const hop = poke === undefined ? 0 : Math.round(Math.abs(Math.sin(((poke + 1) / 8) * Math.PI)) * 4);
    if (poke !== undefined) ring(stage, big ? x - 5 : 11, big ? y - 13 : 8, poke * 2.4 + 3, 3, 1, BLUE, 1.25 - poke / 11);
    if (!big) toy(stage, early ? ease(beat, 26, 33) : 1 - ease(beat, 144, 148), Math.round(5 * during(beat, 24, 31, 3)));
    // 蓄力：光圈从恐龙背后一圈圈往嘴里收，光球越来越大。
    if (beat >= 76 && beat < 87) ring(stage, mouthX, mouthY, 21 - ((beat - 76) * 3) % 18, 3, 1, BLUE, 0.6);
    const light = beat > 85 && beat < BOOM ? HOT : age >= 0 && age < 24 ? '#ffd08a' : '#cdb9f0';
    const tint = early ? 0.85 * (1 - ease(beat, 39, 46)) : 0.7 * ease(beat, 130, 133);
    if (big) stamp(stage, bodyOf(beat), x, y, size, light, tint);
    if (beat >= 50 && beat < 130) rider(stage, seat[0], seat[1] - hop, beat);
    if (big) stamp(stage, headLayer(beat), x, y, size, light, tint);
    if (beat >= 76 && beat < 87) ball(stage, mouthX, mouthY, ease(beat, 76, 87) * 5);
    if (beat >= 87 && beat < 108) laser(stage, mouthX, mouthY, beat);
    // 最前面的矮屋顶走得最快，挡住一点脚，显得恐龙更大。
    paint(stage, (column, row) => (dither(column, row, open) ? tower(column + 300 - Math.round((walked(beat) + panned(beat)) * 1.3), row - quake(beat), 11, 26, '#0e0a22', 0.4, 77) : ''));
    if (beat >= 112 && beat < 132) gauge(stage, beat);
    if (beat < 42) stage.figure(MASAO, 25 - Math.round(21 * ease(beat, 32, 41)), 12 - hop - (beat > 32 && beat < 41 ? beat % 2 : 0));
    else if (beat < 50) stage.figure(MASAO, ...toss([4, 12], seat, (beat - 41) / 9, 5 + hop), { turn: (beat - 41) >> 1 });
    else if (beat >= 130) stage.figure(MASAO, ...toss([15, 1 - hop], [25, 12 - hop], ease(beat, 130, 137), 3));
    if (beat > 27 && beat < 34) mark(stage, 32, 3 - hop, '!');
    // 恐龙和激光伸到两边的，也跟着背景散开。
    if (open >= 1) stage.cells.forEach((_, i) => { if (!dither(i % WIDE, Math.floor(i / WIDE), (Math.min(i % WIDE, WIDE - 1 - (i % WIDE)) + 1) / 7)) stage.cells[i] = ''; });
  },
};
