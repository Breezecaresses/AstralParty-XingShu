import { INKS } from '../props.ts';
import type { Scene } from '../scene.ts';
import { EDGE, HIGH, Stage, WIDE } from '../stage.ts';
import { asUsual, backdrop, blend, dither, ease, luck } from './tricks.ts';

const SIX = 129;
/** 雪在这一拍停住，恢复的那一拍正好是平常场景的同一个画面。 */
const FREEZE = 22;
const THAW = 150;

const DEEP = ['#1a5470', '#143f5e', '#0f2d4b', '#0a1e38', '#071329'];
const GLOW = '#3afffc';
const GOLD = ['#fff6b8', '#ffdf4f', '#ffb52b', '#ee7a1c', '#a83c18', '#5a1c1c'];

/** 赛克斯的两只眼睛亮起来，和触须尖是同一种光。 */
const LIT = { '5,7': '#00b8e6', '9,7': '#00b8e6', '5,8': GLOW, '9,8': GLOW };

/** 海面在这一列有多高。先从中间的裂缝鼓上来，再漫过顶。 */
function surface(x: number, beat: number) {
  const full = beat < 100 ? ease(beat, 28, 44) : 1 - ease(beat, 135, THAW);
  const far = Math.abs(x - WIDE / 2) / (WIDE / 2);
  const swell = full * (1 - full) * 4;
  return 29.5 - full * 34 + swell * (far * 7 - 5 + Math.sin(x / 3.5 + beat * 0.55) * 1.4);
}

/** 海水：上面透一点光，越往下越黑，水纹慢慢横着走。 */
function water(x: number, y: number, beat: number) {
  const level = y / 6.4 + Math.sin(x / 9 + beat / 14) * 0.5 + Math.sin(x / 5 - y / 4 - beat / 11) * 0.3;
  const band = Math.floor(level);
  const at = Math.min(DEEP.length - 1, Math.max(0, band + (dither(x, y, level - band) ? 1 : 0)));
  return DEEP[at];
}

/** 黑暗里先睁开的一群小眼睛，一只接一只，再一起闭上。 */
function watchers(stage: Stage, beat: number) {
  const spots = [[21, 9], [40, 5], [13, 4], [47, 10], [30, 3], [52, 5], [8, 12], [35, 10]];
  spots.forEach(([x, y], i) => {
    const open = ease(beat, 47 + i * 2, 51 + i * 2) - ease(beat, 67, 71);
    if (open <= 0.05) return;
    if (open < 0.6) stage.box(x - 2, y, 5, 1, GOLD[4]);
    else stage.art(x - 3, y - 1, ['..ooo..', '.oykyo.', '..ooo..'], { o: GOLD[2], y: GOLD[0], k: EDGE });
    if (open > 0.9) stage.dot(x, y - 1, EDGE);
  });
}

interface Gaze { open: number; x: number; slit: number; near: number }

/** 大眼睛这一拍睁多大、看哪边、瞳孔多宽。 */
function gazeAt(beat: number, poke?: number): Gaze {
  const open = ease(beat, 70, 84) - ease(beat, 130, 137);
  const x = -7 * (ease(beat, 83, 88) - ease(beat, 91, 98)) + 7 * (ease(beat, 91, 98) - ease(beat, 101, 105));
  const slit = 3.4 - 2 * ease(beat, 84, 88) + 2.8 * ease(beat, 107, 114) - 2.8 * ease(beat, 121, 128);
  const near = 1 + 0.16 * (ease(beat, 104, 113) - ease(beat, 120, 130));
  const shy = poke === undefined ? 0 : Math.sin((poke / 15) * Math.PI);
  return { open, x, slit: slit * near * (1 - shy * 0.5), near };
}

/** 占满背后的竖瞳眼睛。 */
function giantEye(stage: Stage, beat: number, gaze: Gaze) {
  if (gaze.open < 0.02) return;
  const [middle, down] = [30, 12];
  for (let y = 0; y < HIGH; y += 1) {
    for (let x = 0; x < WIDE; x += 1) {
      const along = (x - middle) / (28 * gaze.near);
      const lid = 12.5 * gaze.near * gaze.open * (1 - along * along) ** 0.8;
      const out = Math.abs(along) < 1 ? Math.abs(y - down) - lid : 99;
      if (out > 2.6) continue;
      if (out > 0) {
        stage.dot(x, y, out > 1 ? blend('#2b1a4a', '#5b3a86', out > 1.8 ? 0 : 1) : EDGE);
        continue;
      }
      const [ax, ay] = [(x - middle - gaze.x) / gaze.near, (y - down) / gaze.near];
      const far = Math.hypot(ax, ay);
      const pupil = gaze.slit * Math.max(0, 1 - (ay / 11.5) ** 2) ** 0.7;
      if (Math.abs(ax) < pupil / gaze.near) {
        const star = luck(x * 7 + y * 61) > 0.88 && gaze.slit > 4;
        stage.dot(x, y, star ? blend('#0d0a14', GLOW, 0.65 + 0.35 * Math.sin(beat / 4 + x)) : EDGE);
      } else if (far < 14) {
        // 虹膜：一圈圈由亮到暗，再按角度分出一丝一丝的纹路。
        const ray = luck(Math.floor(((Math.atan2(ay, ax) + Math.PI) / Math.PI) * 17)) - 0.5;
        const ring = Math.min(5, Math.max(0, Math.floor(((Math.abs(ax) - pupil) * 0.5 + far * 0.5) / 2.3 + ray * 1.5)));
        stage.dot(x, y, far > 12.8 ? GOLD[5] : GOLD[ring]);
      } else stage.dot(x, y, out > -2 ? '#1c4a63' : dither(x, y, 0.4) ? '#3f8f9c' : '#2f7486');
    }
  }
  if (gaze.open > 0.6) stage.box(middle + Math.round(gaze.x) - 8, down - 6, 3, 2, '#ffffff');
}

interface Arm { x: number; lean: number; long: number; thick: number; curl: number; phase: number; skin: readonly [string, string, string] }
const PLUM = ['#4a2a80', '#7440a8', '#d67fc4'] as const;
const DARK = ['#10203f', '#1a3158', '#2f5f86'] as const;

/** 一条触手，从画面底下往上长，越到尖越细越卷。curl 的正负是往哪边卷，吸盘长在卷的里侧。 */
function tentacle(stage: Stage, beat: number, arm: Arm, grow: number, glow: number) {
  const steps = Math.round(arm.long * grow);
  const drawn = new Map<number, number>();
  const side = Math.sign(arm.curl);
  let [x, y, turn] = [arm.x, HIGH + 3, -Math.PI / 2 + arm.lean];
  for (let i = 0; i < steps; i += 1) {
    const part = i / arm.long;
    turn += arm.curl * part ** 3 + Math.sin(beat * 0.13 - i * 0.2 + arm.phase) * 0.035;
    x += Math.cos(turn);
    y += Math.sin(turn);
    const thick = Math.max(0.8, arm.thick * (1 - i / steps) ** 0.65);
    const reach = Math.ceil(thick + 1);
    // 光一节一节往尖上跑。
    const bright = (i - beat * 1.5 + 600) % 30 < 7 ? glow : 0;
    for (let cy = Math.round(y) - reach; cy <= Math.round(y) + reach; cy += 1) {
      for (let cx = Math.round(x) - reach; cx <= Math.round(x) + reach; cx += 1) {
        const [ox, oy] = [cx - x, cy - y];
        const far = Math.hypot(ox, oy);
        const key = cy * 200 + cx;
        const last = drawn.get(key);
        if (far > thick) {
          if (far < thick + 0.9 && (last === undefined || last < i - thick * 2 - 4)) stage.dot(cx, cy, EDGE);
          continue;
        }
        if (last !== undefined && Math.abs(ox * Math.cos(turn) + oy * Math.sin(turn)) > 0.9 && last > i - thick * 2 - 4) continue;
        drawn.set(key, i);
        const across = ((oy * Math.cos(turn) - ox * Math.sin(turn)) * side) / thick;
        const sucker = across > 0.25 && i % 4 < 2;
        stage.dot(cx, cy, across < -0.55 ? blend('#1fa3b8', GLOW, 0.35 + bright) : sucker ? blend(arm.skin[2], '#ffffff', bright) : blend(across < 0.1 ? arm.skin[1] : arm.skin[0], GLOW, bright * 0.4));
      }
    }
  }
}

/** 水母，伞一张一收往上漂。 */
function jelly(stage: Stage, x: number, y: number, beat: number, ink: string) {
  const inks = { a: ink, b: blend(ink, '#ffffff', 0.6), c: blend(ink, '#0a1e38', 0.45) };
  const shut = beat % 12 < 5;
  stage.art(x, y, shut ? ['..aaa..', '.abbaa.', '.abaaa.', '.aaaaa.', '.c.c.c.'] : ['..aaa..', '.abbaa.', 'abaaaaa', 'aaaaaaa', 'c.c.c.c'], inks);
  for (let i = 0; i < 3; i += 1) for (let down = 0; down < 6; down += 1) stage.dot(x + 1 + i * 2 + Math.round(Math.sin(down * 0.9 - beat * 0.35 + i)), y + 5 + down, down < 3 ? inks.a : inks.c);
}

/** 往上走的气泡，大的是个圈。 */
function bubbles(stage: Stage, beat: number, count: number, seed: number, fast: number) {
  for (let i = 0; i < count; i += 1) {
    const y = 32 - Math.floor((beat * fast * (0.7 + luck(i + seed) * 0.6) + luck(i * 3 + seed) * 36) % 36);
    const x = Math.floor(luck(i * 5 + seed) * 56) + 2 + Math.round(Math.sin(beat * 0.2 + i));
    if (i % 4) stage.dot(x, y, i % 2 ? '#8ff4ff' : '#4fa9c4');
    else stage.art(x, y, ['.aa.', 'ab.a', 'a..a', '.aa.'], { a: '#6fd3e8', b: '#ffffff' });
  }
}

/** 雪人的头留着，身子换成一圈小触手。 */
function snowOctopus(stage: Stage, x: number, y: number, beat: number) {
  for (let i = 0; i < 4; i += 1) {
    for (let down = 0; down < 9; down += 1) {
      const at = x + 1 + i * 3 + Math.round((i - 1.5) * down * 0.14 + Math.sin(down * 0.6 - beat * 0.3 + i) * (down / 6));
      stage.box(at - 1, y + 8 + down, down < 6 ? 4 : 3, 1, EDGE);
      stage.box(at, y + 8 + down, down < 6 ? 2 : 1, 1, down > 6 ? GLOW : (down + i) % 3 ? INKS.s : INKS.S);
    }
  }
  stage.art(x, y, ['...c.....c...', '..#c#...#c#..', '..#c#####c#..', '.#wwwwwwwww#.', '#wwwwwwwwwww#', '#wykwwwwwyKw#', '#wkkwwowwkkw#', '#swwwwooowws#', '.##swwwwws##.'], { ...INKS, y: GLOW, k: EDGE, K: EDGE });
}

/** 赛克斯：头发里的触须散开飘着，身子外面一圈亮边。 */
function heroine(stage: Stage, x: number, y: number, beat: number, wild: number) {
  for (let i = 0; i < 4; i += 1) {
    const [way, row] = [i < 2 ? -1 : 1, i % 2];
    const long = wild * (14 - row * 4);
    for (let far = 0; far < long; far += 1) {
      const ax = Math.round(x + 7.5 + way * (6 + far));
      const ay = Math.round(y + 6 + row * 6 + Math.sin(far * 0.5 - beat * 0.28 + i * 2) * Math.min(1.6, far * 0.25) - far * 0.3 * (1 - row) * wild);
      stage.box(ax, ay - 1, 1, 3, EDGE);
      stage.dot(ax, ay, far > long - 4 ? GLOW : '#5a6478');
    }
  }
  const body = new Stage();
  body.figure(SIX, x, y, { swap: LIT });
  body.cells.forEach((ink, cell) => {
    if (!ink) return;
    const [cx, cy] = [cell % WIDE, Math.floor(cell / WIDE)];
    for (const [a, b] of [[-1, 0], [1, 0], [0, -1], [0, 1]] as const) if (!body.cells[(cy + b) * WIDE + cx + a]) stage.dot(cx + a, cy + b, '#1c8ba3');
  });
  body.cells.forEach((ink, cell) => stage.dot(cell % WIDE, Math.floor(cell / WIDE), ink));
}

/** 点一下：从她身上荡开一圈声波。 */
function sonar(stage: Stage, x: number, y: number, poke: number) {
  const wide = 5 + poke * 2;
  for (let cy = 0; cy < HIGH; cy += 1) {
    for (let cx = 0; cx < WIDE; cx += 1) {
      const off = Math.abs(Math.hypot(cx - x, (cy - y) * 1.3) - wide);
      if (off < 1.6 && dither(cx, cy, 1.2 - poke / 18)) stage.dot(cx, cy, off < 0.8 ? '#ffffff' : GLOW);
    }
  }
}

/** 水下的一整张画。 */
function abyssAt(beat: number, poke?: number) {
  const sea = new Stage();
  for (let y = 0; y < HIGH; y += 1) for (let x = 0; x < WIDE; x += 1) sea.dot(x, y, water(x, y, beat));
  const rise = ease(beat, 40, 62) * 0.72 + ease(beat, 102, 114) * 0.28 - ease(beat, 122, 138);
  const peak = ease(beat, 102, 112) - ease(beat, 120, 130);
  watchers(sea, beat);
  giantEye(sea, beat, gazeAt(beat, poke));
  jelly(sea, 16, Math.round(33 - (beat - 40) * 0.85), beat, '#d65fc0');
  jelly(sea, 37, Math.round(40 - (beat - 40) * 0.95), beat + 5, '#4a8fe8');
  bubbles(sea, beat, 12, 3, 0.5);
  tentacle(sea, beat, { x: 19, lean: -0.3, long: 30, thick: 2.6, curl: -0.75, phase: 1, skin: DARK }, rise, peak);
  tentacle(sea, beat, { x: 41, lean: 0.3, long: 30, thick: 2.6, curl: 0.75, phase: 4, skin: DARK }, rise, peak);
  tentacle(sea, beat, { x: 6, lean: -0.1, long: 43, thick: 4.4, curl: 0.55, phase: 0, skin: PLUM }, rise, peak);
  tentacle(sea, beat, { x: 54, lean: 0.1, long: 43, thick: 4.4, curl: -0.55, phase: 3, skin: PLUM }, rise, peak);
  const away = ease(beat, 37, 49) - ease(beat, 124, 136);
  snowOctopus(sea, Math.round(33 + away * 9), Math.round(10 + away * (5 + Math.sin(beat / 7) * 1.4)), beat);
  const hop = poke === undefined ? 0 : Math.round(Math.sin((poke / 15) * Math.PI) * 3);
  const [x, y] = [Math.round(12 + away * 10), Math.round(12 + away * (1.5 + Math.sin(beat / 6)) - peak * 2) - hop];
  if (poke !== undefined) sonar(sea, x + 7.5, y + 8, poke);
  bubbles(sea, beat, 5, 40, 1.1);
  heroine(sea, x, y, beat, away * 0.4 + peak * 0.6);
  return sea;
}

/** 裂开的雪地，缝里往上透光。 */
function crack(stage: Stage, beat: number) {
  const wide = 27 * (ease(beat, 25, 31) - ease(beat, 145, THAW));
  for (let x = Math.ceil(30 - wide); x < 30 + wide; x += 1) {
    const near = (1 - Math.abs(x - 30) / 28) * (wide / 27);
    const jag = [0, 0, 1, 1, 0, 1][x % 6];
    stage.dot(x, 28 + jag, '#071329');
    if (near > 0.45) stage.dot(x, 29 - jag, luck(x) > 0.5 ? GLOW : '#0f2d4b');
    const high = Math.max(0, luck(x >> 1) - 0.3) * near * 26;
    for (let up = 0; up < high; up += 1) if (dither(x, up, 1.2 - up / high)) stage.behind(x, 27 - up, up < high / 3 ? GLOW : '#1fa3b8');
  }
}

export const abyss: Scene = {
  id: 'abyss',
  name: { zh: '赛克斯堆雪人时雪地裂开，深海里的巨眼看了过来', en: 'The snow splits open, and a giant eye looks up from the deep sea' },
  season: 'winter',
  from: 'snowman',
  beats: 160,
  still: 110,
  draw(stage, beat, poke) {
    const strange = beat >= FREEZE && beat < THAW;
    // 水满了以后底下的雪地不用画，免得从两边的网点里漏出来。
    const drowned = beat >= 44 && beat <= 135;
    if (!drowned) asUsual('snowman', stage, strange ? FREEZE : beat, poke);
    if (!strange) return;
    if (!drowned) crack(stage, beat);
    if (beat < 29) return;
    const sea = abyssAt(beat, poke);
    const open = Math.min(ease(beat, 26, 37), 1 - ease(beat, 142, 153));
    backdrop(stage, (x, y) => {
      const top = Math.floor(surface(x, beat));
      return y < top ? '' : y === top ? '#c8ffff' : y === top + 1 ? GLOW : sea.cells[y * WIDE + x];
    }, open);
  },
};
