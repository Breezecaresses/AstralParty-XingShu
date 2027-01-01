import type { Scene } from '../scene.ts';
import { EDGE, HIGH, Stage, WIDE } from '../stage.ts';
import { asUsual, backdrop, blend, dither, ease, luck } from './tricks.ts';

const BEATS = 168;
/** 灯灭、入夜、狐狸起身、开尾巴、睁眼、收回来，各从第几拍起。 */
const DARK = 24;
const NIGHT = 32;
const RISE = 58;
const FAN = 70;
const WAKE = 108;
const HOME = 142;
const DAY = 154;

/** 狐狸的中线和尾巴的根。 */
const FOX = 30;
const ROOT = 24;
const TAILS = 9;

/** 最上面那只橘子在平常场景里的位置。 */
const ORANGE = [12, 9] as const;

/** 狐狸的脸，只写左半边和正中一列，右半边照着翻过来。l 亮、w 白、m 暗、p 耳朵里面、r 红纹、e 眼睛。NEAR 是凑近了的。 */
const FACE = [
  '.#......',
  '#l#.....',
  '#pl#....',
  '#ppl####',
  '#mpllrlm',
  '#l##llrl',
  '#lee##ll',
  '#wleee#l',
  '#wwlllll',
  '.#wrllww',
  '..##ww##',
  '....#ww#',
  '.....###',
];
const NEAR = [
  '.##........',
  '#ll#.......',
  '#lpl#......',
  '#lppl#.....',
  '#lpppl####.',
  '#mlppllllm#',
  '#mlllllllrl',
  '.#m##lllrrl',
  '.#l#e##llrl',
  '#wl#eee##ll',
  '#wwl##eee#l',
  '#wwrl####ww',
  '.#wwrlllwww',
  '..##wwllwww',
  '....##wlw##',
  '......##w##',
  '........###',
];
const FUR = { l: '#cfe6ff', w: '#ffffff', m: '#86aef0', p: '#3b62c8', r: '#e02848' };

/** 一朵狐火，y 是火底。 */
function flame(stage: Stage, x: number, y: number, tall: number, beat: number, seed: number) {
  for (let up = 0; up < tall; up += 1) {
    const part = up / tall;
    const half = tall * 0.36 * (part < 0.4 ? 0.7 + part * 0.9 : (1 - part) * 1.6);
    const sway = Math.round(Math.sin(beat * 0.7 + seed * 2 - part * 3) * part * 1.6);
    for (let out = -Math.floor(half); out <= half; out += 1) {
      const near = Math.abs(out) / (half + 0.6) + part * 0.45;
      stage.dot(Math.round(x) + out + sway, Math.round(y) - up, near < 0.34 ? '#f2ffff' : near < 0.75 ? '#5fe0ff' : '#2b7bff');
    }
  }
}

/** 夜空、月亮、星星。red 是月亮红了多少。 */
function sky(stage: Stage, beat: number, open: number, red: number) {
  const moon = 28 - 15 * ease(beat, NIGHT, RISE - 6);
  backdrop(stage, (x, y) => {
    const far = Math.hypot(x - FOX, y - moon);
    if (far < 14.4) {
      const pit = Math.hypot(x - FOX + 6, y - moon + 4) < 2.6 || Math.hypot(x - FOX - 5, y - moon - 5) < 3.2 || Math.hypot(x - FOX - 7, y - moon + 4) < 1.6;
      return blend(pit ? '#e8cf8a' : far > 13 ? '#fff6cf' : '#ffe9a8', pit ? '#96203f' : far > 13 ? '#ff7a7a' : '#c8304c', red);
    }
    const deep = Math.floor(y / 6) + (dither(x, y, (y % 6) / 6) ? 1 : 0);
    const night = blend('#0a0b2a', '#2b2a72', deep / 5);
    if (far < 18 && dither(x, y, (18 - far) / 6)) return blend(night, red > 0.5 ? '#a02a5a' : '#8a86b8', 0.45);
    return night;
  }, open);
  if (open < 1) return;
  for (let i = 0; i < 22; i += 1) {
    const [x, y] = [3 + Math.floor(luck(i) * 54), Math.floor(luck(i + 40) * 18)];
    if (Math.hypot(x - FOX, y - moon) > 15) stage.dot(x, y, Math.sin(beat * 0.12 + i * 2) > 0 ? '#c8d4ff' : '#5a62b0');
  }
}

/** 月亮前面的鸟居、山影，和一层慢慢飘的雾。 */
function shrine(stage: Stage, beat: number, down: number) {
  const top = 5 + down;
  const ink = '#1a0f2c';
  stage.box(FOX - 15, top, 31, 2, ink);
  stage.box(FOX - 13, top - 1, 27, 1, '#6b2a4e');
  for (const side of [-17, 13]) stage.box(FOX + side, top - 1, 5, 2, ink);
  stage.box(FOX - 12, top + 5, 25, 1, ink);
  stage.box(FOX - 1, top + 2, 3, 3, ink);
  for (const side of [-10, 9]) stage.box(FOX + side, top + 2, 2, 24, ink);
  for (let x = 1; x < WIDE - 1; x += 1) {
    const hill = Math.round(24 + down - 2.5 * Math.sin(x * 0.11 + 1) - (x % 5 < 2 ? 1 : 0));
    for (let y = hill; y < HIGH; y += 1) if (x > 5 && x < WIDE - 6 || dither(x, y, Math.min(x, WIDE - 1 - x) / 6)) stage.dot(x, y, '#15123a');
    const mist = Math.round(21 + down - 1.8 * Math.sin(x * 0.16 + beat * 0.07) - Math.sin(x * 0.31 - beat * 0.05));
    for (let y = mist; y < mist + 2; y += 1) if (dither(x, y, Math.min(x, WIDE - 1 - x) / 10)) stage.dot(x, y, '#3a3790');
  }
}

/** 第 i 条尾巴在 part 处的位置，part 从根部的 0 到尾尖的 1。 */
function along(i: number, part: number, beat: number, grown: number): [number, number] {
  // 正中那条藏在头后面，只露尾尖的火；两边的让开脸，每条都看得见。
  const aim = Math.PI * (0.5 - Math.sign(i - 4) * 0.07 - (i - 4) * 0.1);
  // 根部都朝上，越往外越散开，像喷泉。
  const lean = Math.PI / 2 + (aim - Math.PI / 2) * Math.min(1, 0.45 + part * 0.75);
  const angle = lean + Math.sin(beat * 0.13 + i * 0.8 - part * 2.6) * 0.1 * part;
  return [FOX + Math.cos(angle) * 27 * part * grown, ROOT - Math.sin(angle) * 20 * part * grown];
}

function tail(stage: Stage, i: number, beat: number, grown: number) {
  if (grown < 0.08) return;
  const steps = 36;
  const spots = Array.from({ length: steps + 1 }, (_, n) => {
    const part = n / steps;
    return [...along(i, part, beat, grown), (0.5 + 2.5 * Math.sin(Math.PI * part ** 1.5)) * Math.min(1, 0.4 + grown * 0.6), part] as const;
  });
  for (const pass of [1, 0]) {
    for (const [x, y, half, part] of spots) {
      const wide = half + pass;
      for (let v = Math.floor(y - wide); v <= y + wide; v += 1) {
        for (let u = Math.floor(x - wide); u <= x + wide; u += 1) {
          if (Math.hypot(u - x, v - y) > wide) continue;
          const lit = ((u - x) * (x < FOX ? 0.6 : -0.6) - (v - y)) / half;
          stage.dot(u, v, pass ? '#10123c' : part > 0.72 ? (lit < -0.35 ? '#a9d0ff' : '#ffffff') : lit > 0.35 ? '#a9ccff' : lit < -0.4 ? '#3a5cc4' : '#6d97ee');
        }
      }
    }
  }
}

/** near 是凑到照头顶上来，flick 是耳朵抖一下。 */
function fox(stage: Stage, y: number, eyes: number, near: boolean, flick: boolean) {
  for (let row = 0; row < 16; row += 1) {
    const half = 5 + Math.round(row * 0.6);
    stage.box(FOX - half - 1, y + 10 + row, half * 2 + 3, 1, EDGE);
    stage.box(FOX - half, y + 10 + row, half * 2 + 1, 1, '#6d97ee');
    stage.box(FOX - half + 2, y + 10 + row, half * 2 - 3, 1, (row + 1) % 4 ? '#a9ccff' : FUR.m);
  }
  const face = near ? NEAR : FACE;
  const rows = face.map((half) => half + [...half.slice(0, -1)].reverse().join(''));
  if (flick) rows[0] = rows[0].replace(/#/g, '.');
  stage.art(FOX - face[0].length + 1, near ? y - 4 : y, rows, { ...FUR, e: eyes > 0.6 ? '#ffd23d' : eyes > 0 ? '#c99a4a' : FUR.l });
}

/** 睁眼时荡开的一圈蓝光。 */
function ring(stage: Stage, step: number) {
  if (step < 0 || step > 12) return;
  for (let y = 0; y < HIGH; y += 1) {
    for (let x = 2; x < WIDE - 2; x += 1) {
      const off = Math.hypot(x - FOX, (y - 8) * 1.2) - 6 - step * 2.6;
      if (off < 0 && off > -2.2 && dither(x, y, 1.4 - step / 12)) stage.dot(x, y, off > -1.1 ? '#eaffff' : '#5fe0ff');
    }
  }
}

/** 往上飘的火星，飘在狐狸前面、照的后面。 */
function embers(stage: Stage, beat: number) {
  for (let i = 0; i < 12; i += 1) {
    const up = (beat * (0.35 + luck(i) * 0.4) + luck(i + 9) * 34) % 34;
    const x = 4 + Math.round(luck(i + 20) * 51 + Math.sin(beat * 0.1 + i) * 1.5);
    stage.box(x, 30 - Math.floor(up), 1, up < 16 ? 2 : 1, up < 22 ? '#8ff0ff' : '#3f8cff');
  }
}

/** 平常那个场景当前景：往下挪 lift 格，桌子以下染上夜色。 */
function room(stage: Stage, usual: number, lift: number, pan: number, dark: number, night: number, eye: number, poke?: number) {
  const front = new Stage();
  asUsual('teru', front, usual, poke);
  if (eye > 0) {
    // 只睁一只眼，眼角拖出一缕蓝光。
    const y = usual >> 1 === 3 ? 10 : 9;
    front.box(22, y - 2, 4, 1, EDGE);
    front.box(22, y - 1, 1, 2, EDGE);
    front.box(23, y - 1, 2, 2, '#18b4ff');
    front.dot(23, y - 1, '#ffffff');
    [[26, y - 2], [27, y - 3], [28, y - 3], [29, y - 4], [30, y - 5]].slice(0, Math.round(eye * 5)).forEach(([x, up], n) => front.dot(x, up, blend('#7beaff', '#2b7bff', n / 5)));
  }
  front.cells.forEach((ink, cell) => {
    const [x, y] = [cell % WIDE, Math.floor(cell / WIDE)];
    if (ink) stage.dot(x + pan, y + lift, blend(ink, '#0c0d2c', Math.max(dark, y > 13 ? night * 0.4 : 0)));
  });
}

export const foxfire: Scene = {
  id: 'foxfire',
  name: { zh: '照在被炉里睡着，背后的九尾狐影点起了狐火', en: 'Teru dozes at the kotatsu while a nine-tailed fox rises behind her in blue foxfire' },
  season: 'winter',
  from: 'teru',
  returns: 14,
  beats: BEATS,
  still: 134,
  draw(stage, beat, poke) {
    if (beat < DARK) return asUsual('teru', stage, beat, poke);
    const night = ease(beat, NIGHT, NIGHT + 14) - ease(beat, HOME + 4, DAY + 2);
    const lift = Math.round(night * 13);
    const pan = Math.round(night * 8);
    const [ox, oy] = [ORANGE[0] + pan, ORANGE[1] + lift];
    const touched = poke === undefined ? 0 : Math.sin((Math.PI * (poke + 1)) / 17);
    if (night > 0) {
      sky(stage, beat, night, ease(beat, RISE - 10, FAN));
      if (night > 0.6) shrine(stage, beat, Math.round((1 - night) * 20));
    }
    const tips = Array.from({ length: TAILS }, (_, i) => {
      const order = i === 4 ? 0 : i < 4 ? (4 - i) * 2 - 1 : (i - 4) * 2;
      const grown = ease(beat, FAN + order * 3, FAN + order * 3 + 12) - ease(beat, HOME, HOME + 10);
      // 火先等在尾巴要开到的地方，尾巴长到那里就接上。
      const [x, y] = along(i, 1, beat, 1);
      const rest = ease(beat, NIGHT + 2, NIGHT + 18);
      const back = ease(beat, HOME + i, HOME + i + 9);
      const at = [3 + i * 6.75 + (x - 3 - i * 6.75) * rest, 27 + (y - 26) * rest];
      const surge = ease(beat, WAKE, WAKE + 4) - ease(beat, WAKE + 6, WAKE + 14);
      const tall = 7 * ease(beat, DARK + 2 + i, DARK + 5 + i) * (1 - back * 0.5) + touched * 3 + surge * 3;
      return { i, grown, tall: back >= 1 ? 0 : tall, x: at[0] + (ox - at[0]) * back, y: at[1] + (oy + 2 - at[1]) * back };
    });
    for (const i of [0, 8, 1, 7, 2, 6, 3, 5, 4]) tail(stage, i, beat, tips[i].grown);
    const fires = () => tips.forEach((tip) => flame(stage, tip.x, tip.y, Math.round(tip.tall), beat, tip.i));
    const inFront = beat < NIGHT + 14;
    if (!inFront) fires();
    ring(stage, beat - WAKE);
    const up = ease(beat, RISE, RISE + 16) - ease(beat, HOME + 1, HOME + 13);
    const eyes = ease(beat, WAKE - 3, WAKE) - ease(beat, HOME - 4, HOME);
    // 先往下一伏，再凑上来。
    const crouch = beat < WAKE ? ease(beat, WAKE - 6, WAKE) : 1 - ease(beat, WAKE, WAKE + 4);
    if (up > 0) fox(stage, 2 + Math.round((1 - up) * 27 + crouch * 2), eyes, beat >= WAKE && beat < WAKE + 18, touched > 0.5);
    if (beat >= FAN && beat < HOME + 8) embers(stage, beat);
    const calm = Math.min(3, (beat % 16) >> 1) * 2;
    const dark = 0.7 * (ease(beat, DARK, DARK + 4) - ease(beat, DARK + 6, NIGHT + 10));
    room(stage, beat >= DAY ? beat - BEATS + 28 : beat < DARK + 2 ? beat : calm, lift, pan, dark, night, ease(beat, WAKE + 3, WAKE + 8) - ease(beat, HOME, HOME + 5), beat < NIGHT || beat >= HOME + 6 ? poke : undefined);
    if (inFront) fires();
    // 狐火收进去以后，橘子亮一会儿。
    const glow = ease(beat, HOME + 7, HOME + 13) - ease(beat, DAY + 4, DAY + 10);
    if (glow > 0) {
      stage.box(ox - 2, oy - 1, 5, 2, blend(EDGE, '#2b7bff', glow));
      stage.box(ox - 1, oy - 1, 3, 2, blend('#ff8a1f', '#a8f4ff', glow));
    }
  },
};
