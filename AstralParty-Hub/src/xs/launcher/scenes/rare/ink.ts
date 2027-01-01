import { ground, INKS, stick } from '../props.ts';
import type { Scene } from '../scene.ts';
import { EDGE, Stage, WIDE } from '../stage.ts';
import { asUsual, backdrop, ease, luck } from './tricks.ts';

const BEATS = 176;
const USUAL = 48;

/** 从宣纸到浓墨，一共六档。 */
const WASH = ['#f1e9d6', '#ded5c1', '#bfb7a6', '#8f8a82', '#57535a', '#1c191f'] as const;
const [PAPER, MIST, PALE, GRAY, DEEP, BLACK] = WASH;
const RED = '#cf3a24';
const DARK = '#93251b';
const LOOK: Record<string, string> = { d: BLACK, D: DEEP, g: GRAY, l: PALE, w: PAPER, r: RED, R: DARK };

const wash = (thick: number) => WASH[Math.min(5, Math.max(0, Math.round(thick * 5)))];
const mix = (a: number, b: number, part: number) => a + (b - a) * part;

const CRANE = [
  [
    '....dd..............', '....dDd.............', '.....dDDd...........', '.....dDgDd..........', '......dggwd.....rr..', '......dgwwwd...ddddg',
    '.dd...dwwwwwdddd....', '..dddwwwwwwwd.......', 'gggggdwwwwdd........', '......dddd..........',
  ],
  [
    '................rr..', '...............ddddg', '.dd..ddddddddddd....', '..dddwwwwwwwwd......', 'gggggdwwwwwdd.......', '.....dgwwgd.........',
    '.....dDggd..........', '....dDDgd...........', '....dDDd............', '...dddd.............', '...dd...............',
  ],
];

const GATE = [
  'd.................d', 'dd...ddddddddd...dd', '.ddddDgDgDgDgDdddd.', '...ddddddddddddd...', '....d.rrrrrrr.d....', 'd...d.rwrwrwr.d...d',
  'dd..d.rrrrrrr.d..dd', '.ddddddddddddddddd.', '..dDgDgDgDgDgDgDd..', '...ddddddddddddd...', '...drd.......drd...', '...drd.......drd...',
  '...drd.......drd...', '...drd.......drd...', '..ddddd.....ddddd..', '..dDDDd.....dDDDd..',
];

const HEAD = [
  '....dd....dd.............', '...dlld..dlld............', 'dd.dlld.ddlld............', 'dlldlldddldlld...........', '.dlllld.dlldld...........',
  '..ddlllddlldd............', '....dlllllld..ddd........', 'dd.dddddllddddlllddd.....', '.ddgggdddldRRRddlllldddd.', 'ddgDDDgggddwwdddggllllldd',
  '.dDDdDDgggdwrdgggggglddld', 'ddDDDDdDgggdddgggggggllld', '.dDdDDDDdggggggggddddddd.', 'ddDDDdDDDdggggddwddwdd...', '.dDDDDdDDdggddrrrrrrrd...',
  'ddDdDDDDDDdggdrrrrrrd....', '.ddDDDdDDDdgggddwddwdd...', 'dd.ddDDDdDddggglllllgd...', '...dd.dDDdd.dddddddddd...', '......dd.dd..dlddld......',
];

/** 小一号的龙头，鲤鱼刚化成龙的时候用。 */
const YOUNG = [
  '.dd..dd......', '..dl..dl.....', 'd..dlddld.dd.', '.dddddddddlgd', 'ddgddwrdggggd', '.ddgdddgddddd', 'dddggggdrrrd.', '.dddggggddd..',
  'd..ddddd.....',
];

const LUCKY = ['...w...', 'wwwwwww', '...w...', '.wwwww.', '.......', '.wwwww.', '.w...w.', '.wwwww.'];
const BLOOM = ['..rr..', 'rrrrrr', 'rrwwrr', '.rwwr.', '.rrrr.', '.r..r.'];

/** 前景走了多远。先是踩着墨线滑，到龙门前停下，骑上龙再走。 */
const gone = (beat: number) => 104 * ease(beat, 36, 88) + 130 * ease(beat, 122, 190);
/** 骑龙飞起来，山水往下沉。 */
const lifted = (beat: number) => ease(beat, 124, 142);
/** 横扫那一大笔的笔头到哪了。 */
const sweep = (beat: number) => 15 + (beat - 28) * 8;
const inkLine = (x: number, beat: number) => 25 + 2.4 * Math.sin((x + gone(beat)) / 8.5) + lifted(beat) * 14;
const spine = (x: number, beat: number) => 26 + 1.6 * Math.sin(x / 6 - beat / 3.5);

/** 姬梦朝在哪：跟着大笔跳出去，落到墨线上，再被龙托起来。 */
function spot(beat: number): [number, number] {
  const swung = Math.min(34, Math.max(1, sweep(beat) - 15));
  const x = beat < 37 ? swung : mix(mix(34, 14, ease(beat, 37, 52)), 7, ease(beat, 76, 86)) + 10 * ease(beat, 126, 144);
  const line = inkLine(x + 8, beat) - 16;
  const riding = spine(x + 8, beat) - 20;
  const y = beat < 37 ? mix(12, 6, ease(beat, 25, 29)) : beat < 124 ? mix(6, line, ease(beat, 37, 47)) : mix(inkLine(x + 8, 124) - 16, riding, ease(beat, 124, 136));
  return [Math.round(x), Math.round(y)];
}

/** 先单独画好，再贴上去，外面留一圈边，压在浓墨上也分得开。 */
function cutout(stage: Stage, paint: (own: Stage) => void, rim: string = PAPER) {
  const own = new Stage();
  paint(own);
  own.cells.forEach((shade, cell) => {
    const [x, y] = [cell % WIDE, Math.floor(cell / WIDE)];
    if (shade) for (const [a, b] of [[-1, 0], [1, 0], [0, -1], [0, 1]]) if (!own.cells[cell + a + b * WIDE]) stage.dot(x + a, y + b, rim);
  });
  own.cells.forEach((shade, cell) => stage.dot(cell % WIDE, Math.floor(cell / WIDE), shade));
}

function zhao(stage: Stage, x: number, y: number, beat: number, tip: readonly [number, number]) {
  const ear = beat % 12 < 6 ? 0 : 1;
  cutout(stage, (own) => {
    own.figure(123, x, y);
    // 发梢是隔一格一点的，中间补上墨色，不然边会碎。
    const bare = own.cells.map((shade, cell) => !shade && Boolean(own.cells[cell - 1] && own.cells[cell + 1]));
    bare.forEach((hole, cell) => { if (hole) own.cells[cell] = EDGE; });
    own.art(x + 3 + ear, y - 6, ['.#.....#.', '#w#...#w#', '#P#...#P#', '#P#...#P#', '#P#...#P#', '#w#...#w#'], INKS);
  }, beat < 28 ? '' : PAPER);
  if (beat >= 28) stage.box(x + 7 + ear, y - 7, 1, 7, PAPER);
  stick(stage, x + 14, y + 10, tip[0], tip[1] - 2, RED);
  stage.art(tip[0] - 2, tip[1] - 3, ['.ddd.', 'dlldd', 'dDDDd', '.dDd.', '..d..'], LOOK);
}

/** 山尖都朝上，左边受光，往下淡成雾。 */
function hill(x: number, y: number, top: number, next: number, thick: number, fade: number) {
  const down = y - top;
  if (down < 0) return -1;
  return (thick - (next < top ? 0.16 : 0)) * (1 - down / fade) + (luck(x * 3 + (y >> 1) * 17) > 0.86 ? 0.12 : 0);
}
const farTop = (x: number) => Math.round(21 - 11 * (1 - Math.abs(Math.sin(x / 13))) - 4 * (1 - Math.abs(Math.sin(x / 4.3 + 1))));
const midTop = (x: number) => Math.round(26 - 14 * (1 - Math.abs(Math.sin(x / 10 + 2))) - 4 * (1 - Math.abs(Math.sin(x / 3.1))));

/** 天、太阳、远山近山、瀑布，一格一格算出来。 */
function landscape(stage: Stage, beat: number) {
  const walk = gone(beat);
  const [farBy, midBy, sink] = [Math.round(walk * 0.12), Math.round(walk * 0.35), Math.round(lifted(beat) * 8)];
  const cliff = Math.round(33 + (104 - Math.min(104, walk)) * 0.8);
  const drop = Math.round(lifted(beat) * 34);
  const sun = { x: mix(mix(46, 28, ease(beat, 40, 90)), 43, ease(beat, 124, 146)), y: mix(mix(16, 8, ease(beat, 36, 56)), 11, ease(beat, 124, 140)) - 2 * ease(beat, 137, 149), r: mix(6.4, 13.4, ease(beat, 124, 146)) };
  backdrop(stage, (x, y) => {
    let thick = y > 26 ? 0.1 : 0;
    let ink = '';
    if (Math.hypot(x - sun.x, y - sun.y) < sun.r) ink = RED;
    const far = hill(x + farBy, y - sink, farTop(x + farBy), farTop(x + farBy + 1), 0.52, 13);
    if (far > 0.08) { thick = far; ink = ''; }
    const mid = hill(x + midBy, y - sink, midTop(x + midBy), midTop(x + midBy + 1), 0.86, 14);
    if (mid > 0.08) { thick = mid; ink = ''; }
    const along = x - cliff;
    const edge = Math.max(-3, 24 - along * 7) + Math.round(luck(along + 40) * 3) + drop;
    if (along >= 0 && y >= edge) {
      const wet = along >= 5 && along < 18 && y >= drop - 2;
      thick = wet ? (luck(x * 31 + Math.floor((y + luck(along) * 9 - beat * 1.5) / 4) * 7) > 0.72 ? 0.36 : 0) : 0.9 - (y - drop) / 45 - (luck(along * 5 + (y >> 2) * 3) > 0.6 ? 0.3 : 0);
      if (wet && (along === 5 || along === 17)) thick = 0.6;
      if (y - drop > 24 + 2 * Math.sin(along + beat / 2)) thick = 0.05;
      ink = '';
    }
    // 刚扫过的地方是一片浓墨，一行一行干得有快有慢，干出山水来。
    const age = beat - 28 - Math.abs(x - 15) / 8;
    const soak = 1.35 - age / (5 + 6 * luck(y * 3 + 1)) - luck(y * 9 + (x >> 2)) * 0.3;
    return soak > 0.25 && soak > thick ? wash(soak) : ink || wash(thick);
  });
}

/** 沿着一条线画粗细不同的一笔，side 从 -1 到 1 是从这一边到那一边。 */
function stroke(stage: Stage, at: (t: number) => readonly [number, number], to: number, wide: (t: number) => number, inkOf: (t: number, side: number) => string) {
  for (let t = to; t >= 0; t -= 0.4) {
    const [[x, y], [x2, y2]] = [at(t), at(t + 0.5)];
    const long = Math.hypot(x2 - x, y2 - y) || 1;
    const half = wide(t);
    for (let k = -half; k <= half; k += 0.5) stage.dot(Math.round(x - ((y2 - y) / long) * k), Math.round(y + ((x2 - x) / long) * k), inkOf(t, half ? k / half : 0));
  }
}

/** 脚下的墨线，越往后越干，露出飞白。 */
function trail(stage: Stage, beat: number, tip: number) {
  for (let x = 0; x <= tip; x += 1) {
    const y = Math.round(inkLine(x, beat));
    const dry = (tip - x) / 46;
    const world = x + Math.round(gone(beat));
    for (let row = 0; row < 4; row += 1) if (luck((world >> 2) + row * 53) > dry * (row ? 1.1 : 0.3)) stage.dot(x, y + row, row === 3 ? GRAY : BLACK);
  }
}

/** 从右边掠过去的松枝，针叶一团一团的。 */
function pine(stage: Stage, x: number, y: number) {
  stroke(stage, (t) => [x + t, y + 8 - t * 0.3 + 1.2 * Math.sin(t / 3)], 36, (t) => 0.5 + t / 18, (_, side) => (side < 0 ? DEEP : BLACK));
  for (const [a, b, big] of [[2, 5, 5], [13, 2, 6], [29, -3, 7]]) {
    for (let i = -big; i <= big; i += 1) {
      const tall = Math.round(Math.sqrt(1 - (i / (big + 1)) ** 2) * big * 0.7);
      for (let r = 0; r <= tall; r += 1) stage.dot(x + a + i, y + b - r, r === tall && i & 1 ? GRAY : r > tall / 2 ? DEEP : BLACK);
    }
  }
}

const LEAP = [[19, 32], [26, 21], [32, 10], [43, 5], [53, 11], [50, 21], [41, 25], [31, 22], [27, 12], [34, 4], [44, 1], [55, -2], [66, -5], [77, -8], [88, -11], [99, -14], [110, -17], [121, -20]] as const;
/** 鲤鱼和小龙走的线，两点之间差不多十一格。 */
function leap(far: number): readonly [number, number] {
  const i = Math.min(LEAP.length - 3, Math.max(1, Math.floor(far / 11) + 1));
  const u = far / 11 + 1 - i;
  const at = (axis: 0 | 1) => {
    const [a, b, c, d] = [LEAP[i - 1][axis], LEAP[i][axis], LEAP[i + 1][axis], LEAP[i + 2][axis]];
    return b + 0.5 * u * (c - a + u * (2 * a - 5 * b + 4 * c - d + u * (3 * (b - c) + d - a)));
  };
  return [at(0), at(1)];
}

/** 鱼头龙头走了多远。 */
const swum = (beat: number) => Math.max(0, beat - 84) * 3.2;

/** 墨鲤跃过龙门，身子拉长成龙，绕着龙门盘一圈。 */
function carp(stage: Stage, beat: number) {
  const far = swum(beat);
  const grown = ease(beat, 94, 102);
  const fish = (t: number) => (t < 15 ? 0.8 + 3.6 * Math.sin(((t + 1.5) / 16.5) * Math.PI) ** 0.7 : 0.8 + (t - 15) * 0.65);
  const snake = (t: number) => 2.4 * Math.max(0.1, 1 - t / 50) ** 0.7 + (Math.round(t) % 4 ? 0 : 0.8);
  stroke(stage, (t) => leap(far - t), Math.min(mix(21, 48, grown), far), (t) => mix(t > 22 ? 0.6 : fish(t), snake(t), grown), (t, side) => {
    if (grown > 0.5) return side > -0.2 ? BLACK : side > -0.6 ? GRAY : PAPER;
    if (t > 15.5) return Math.round(side * 4) % 2 ? GRAY : BLACK;
    if (Math.abs(side) > 0.82) return BLACK;
    if (t < 4) return side < -0.2 ? PAPER : BLACK;
    return side < -0.4 ? (side < -0.6 ? MIST : PAPER) : (t > 5 && t < 9) || (t > 12 && t < 14) ? RED : (Math.round(t) + Math.round(side * 3)) % 2 ? BLACK : DEEP;
  });
  const [[x, y], [bx, by]] = [leap(far), leap(far - 2)];
  if (grown > 0.5) {
    const flip = x < bx;
    stage.art(Math.round(x) - (flip ? 8 : 4), Math.round(y) - 5, YOUNG, LOOK, flip);
  } else if (far > 3) stage.dot(Math.round(x - (x - bx) + (y - by) * 0.8), Math.round(y - (y - by) - (x - bx) * 0.8), PAPER);
}

/** 从一点溅出去的墨点。 */
function splash(stage: Stage, x: number, y: number, step: number, many: number) {
  if (step < 0 || step > 8) return;
  for (let i = 0; i < many; i += 1) {
    const way = (i / many) * Math.PI * 2 + luck(i) * 0.6;
    const far = (4 + luck(i + 9) * 13) * ease(step, -2, 8);
    const big = step > 5 || i % 3 ? 1 : 2;
    stage.box(Math.round(x + Math.cos(way) * far * 1.4), Math.round(y + Math.sin(way) * far + step * step * 0.08), big, big, BLACK);
  }
}

/** 托着姬梦朝的大龙，身子在下面起伏，头昂在太阳前面。 */
function dragon(stage: Stage, beat: number) {
  const x = Math.round(mix(-24, 33, ease(beat, 120, 147)));
  const y = Math.round(mix(14, 5, ease(beat, 131, 147)) + Math.sin(beat / 3.5));
  const at = (t: number) => {
    const along = x + 6 - t * 0.8;
    return [along, mix(y + 15, spine(along, beat), ease(t, 0, 15))] as const;
  };
  cutout(stage, (own) => {
    stroke(own, at, Math.max(0, x + 8) * 1.25, (t) => 4.4 + (Math.round(t) % 5 < 2 ? 0.9 : 0), (t, side) => {
      if (side > 0.62) return BLACK;
      if (side < -0.42) return Math.round(t) % 4 ? PAPER : GRAY;
      if (side < -0.25) return BLACK;
      return (Math.round(t) + Math.round(side * 4) * 2) % 4 ? DEEP : PALE;
    });
    own.art(x, y, HEAD, LOOK);
  });
  // 两根长须，一根从鼻子上往上卷，一根在下巴底下往后飘。
  for (let i = 0; i < 13; i += 1) {
    const sway = Math.sin(i / 3 - beat / 3) * Math.min(1, i / 4);
    stage.dot(x + 18 - Math.round(3 * Math.sin(i / 3.2) + sway), y + 10 - i, BLACK);
    stage.dot(x + 21 - i, y + 20 + Math.round(i * 0.4 + sway), BLACK);
  }
}

/** 盖在角上的红印“吉”。 */
function seal(stage: Stage, beat: number) {
  if (beat < 147) return;
  const y = 2 - Math.round(12 * (1 - ease(beat, 146, 150)));
  stage.box(7, y, 11, 12, RED);
  for (const [x, down] of [[7, 0], [17, 0], [7, 11], [17, 11], [17, 5]]) stage.dot(x, y + down, PAPER);
  stage.art(9, y + 2, LUCKY, LOOK);
}

/** 横扫的大笔，笔杆朝前倾，笔毛拖在后面。 */
function greatBrush(stage: Stage, beat: number) {
  const x = sweep(beat);
  stroke(stage, (t) => [x + 9 + t * 0.5, 9 - t], 12, () => 2.2, (_, side) => (Math.abs(side) > 0.7 ? BLACK : side > 0 ? RED : DARK));
  stroke(stage, (t) => [x + 9 - t * 0.55 - (t * t) / 45, 9 + t], 20, (t) => 6.4 * Math.sin(((t + 5) / 26) * Math.PI) ** 0.8, (t, side) => (t < 2.5 ? RED : Math.abs(side) > 0.8 ? BLACK : t < 8 && side > -0.3 && side < 0.2 ? PALE : Math.round(side * 5) % 2 ? DEEP : BLACK));
}

function inkWorld(stage: Stage, beat: number, hop: number) {
  landscape(stage, beat);
  if (beat < 92) pine(stage, Math.round(132 - gone(beat) * 1.65), 3);
  if (beat > 40 && beat < 90) for (const [x, y, from] of [[34, 2, 42], [47, 10, 48]]) {
    cutout(stage, (own) => own.art(Math.round(x + (beat - 62) * 0.5 + 34 * (1 - ease(beat, from, from + 20)) + 40 * ease(beat, 56, 76)), y + Math.round(Math.sin(beat / 5)), CRANE[(beat >> 2) % 2], LOOK));
  }
  stage.art(Math.round(33 + 104 - Math.min(104, gone(beat))), 13 + Math.round(lifted(beat) * 34), GATE, LOOK);
  const [x, y] = spot(beat);
  if (beat < 38) return;
  const tip = Math.round(x + mix(22, 17, ease(beat, 76, 86)));
  trail(stage, beat, tip + 2);
  if (beat >= 84 && beat < 144) cutout(stage, (own) => carp(own, beat));
  splash(stage, 45, 7, beat - 95, 16);
  if (beat > 118) dragon(stage, beat);
  seal(stage, beat);
  // 画完最后一笔，笔尖一直指着飞出去的鱼和龙；骑上龙以后举过头顶。
  const [ax, ay] = leap(swum(beat));
  const aim = Math.atan2(ay - y - 10, ax - x - 14);
  const led = [mix(x + 14 + 8 * Math.cos(aim), x + 17, ease(beat, 124, 132)), mix(y + 10 + 8 * Math.sin(aim), y + 3, ease(beat, 124, 132))];
  const hand = ease(beat, 82, 88);
  zhao(stage, x, y - hop, beat, [Math.round(mix(tip, led[0], hand)), Math.round(mix(inkLine(tip, beat), led[1], hand))]);
}

/** 点一下，从姬梦朝身上散开一圈朱砂梅花。 */
function blossoms(stage: Stage, x: number, y: number, poke: number) {
  for (let i = 0; i < 8; i += 1) {
    const way = (i / 8) * Math.PI * 2 + 0.3;
    const far = 9 + 13 * ease(poke, -3, 14);
    stage.art(Math.round(x + Math.cos(way) * far * 1.4) - 3, Math.round(y + Math.sin(way) * far * 0.8) - 3, poke > 12 ? BLOOM.slice(3) : BLOOM, LOOK);
  }
}

/** 姬梦朝写到最后一笔，把整个世界扫成了水墨画。 */
export const ink: Scene = {
  id: 'ink',
  name: { zh: '姬梦朝一笔扫出水墨山河，墨鲤跃过龙门化成飞龙', en: 'With one stroke Zhao paints an ink-wash world, and her carp leaps the gate to become a dragon' },
  season: 'spring',
  from: 'couplet',
  beats: BEATS,
  still: 154,
  draw(stage, beat, poke) {
    const closing = beat >= 164;
    if (beat < 26) return asUsual('couplet', stage, beat, poke);
    if (closing) asUsual('couplet', stage, beat - BEATS + USUAL, poke);
    const hop = poke === undefined ? 0 : Math.round(3 * Math.sin((Math.min(poke, 8) / 8) * Math.PI));
    const [x, y] = spot(beat);
    if (beat < 38) {
      asUsual('couplet', stage, 30, poke);
      // 她已经跳起来了，原来站着的那一个擦掉。
      for (let cell = 0; cell < stage.cells.length; cell += 1) if (cell % WIDE < 21) stage.cells[cell] = '';
      ground(stage, '#c9a27a', '#8e6a48');
      if (beat < 28) zhao(stage, x, y - hop, beat, [18, y + 12]);
    }
    if (beat >= 28) {
      const world = new Stage();
      inkWorld(world, beat, hop);
      const left = 15 - (beat - 27) * 7;
      const reach = 50 * (1 - ease(beat, 162, 175));
      world.cells.forEach((shade, cell) => {
        const [column, row] = [cell % WIDE, Math.floor(cell / WIDE)];
        const ragged = luck(row * 5 + 2) * 7;
        if (beat < 38 && (column < left + ragged || column > sweep(beat) + 2 - ragged)) return;
        // 收尾：墨往笔尖缩，边上一圈最浓。
        const away = Math.hypot(column - 19, (row - 24) * 1.3) + 3 * Math.sin(Math.atan2(row - 24, column - 19) * 5 + beat / 2);
        if (closing && away > reach) return;
        stage.dot(column, row, closing && shade && away > reach - 5 ? BLACK : shade);
      });
      if (beat < 38) {
        splash(stage, 24, 14, beat - 28, 18);
        cutout(stage, (own) => greatBrush(own, beat));
        zhao(stage, x, y - hop, beat, [x + 18, y + 14]);
      }
    }
    if (poke !== undefined && !closing) blossoms(stage, x + 8, y + 6, poke);
  },
};
