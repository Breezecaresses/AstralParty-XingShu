import { EDGE, HIGH, WIDE, type Stage } from './stage.ts';

/** 道具用的颜色，一个字一种。 */
export const INKS: Record<string, string> = {
  r: '#d9263c', R: '#a81830', y: '#ffc83d', Y: '#ffe9a0', o: '#ff8a1f', O: '#ffb45a',
  g: '#3e9b4f', G: '#2f7a45', w: '#ffffff', s: '#d8e6f5', S: '#b4c8e0', b: '#b5713a',
  B: '#86502a', n: '#e0a066', t: '#7ec8a0', T: '#5aa882', c: '#4fd8e8', k: '#4a4458',
  m: '#8a829e', l: '#cfc8e0', p: '#ff5c9a', P: '#f7a8c4', v: '#a13ed1', u: '#4a7be8',
  U: '#2f4f9e', q: '#f3e3c8', Q: '#d8bf98', x: '#c9732e',
};

/** 脚下的一条地。 */
export function ground(stage: Stage, top: string, under: string, from = 2, wide = WIDE - 4) {
  stage.box(from, HIGH - 2, wide, 1, top);
  stage.box(from, HIGH - 1, wide, 1, under);
}

/** 飘雪，走满一圈正好接上。loop 是场景一圈几拍，要是 4 的倍数。 */
export function snowfall(stage: Stage, beat: number, loop: number, thick = 14) {
  for (let i = 0; i < thick; i += 1) {
    const x = (i * 23 + 5) % (WIDE - 4) + 2;
    const y = Math.floor((i * 11 + (beat * 32) / loop * (loop > 16 ? 2 : 1)) % 32) - 2;
    stage.behind(x, y, i % 3 ? INKS.w : INKS.s);
  }
}

/** 往上冒的热气。 */
export function steam(stage: Stage, x: number, y: number, beat: number) {
  for (let i = 0; i < 3; i += 1) {
    const up = (beat + i * 3) % 8;
    if (up < 7) stage.behind(x + ((up + i) >> 1) % 2, y - up, up < 4 ? INKS.l : INKS.m);
  }
}

/** 从一点往外飞的彩纸。step 从 0 数起，越来越远。 */
export function confetti(stage: Stage, x: number, y: number, step: number, inks = 'ypcwor') {
  if (step < 0 || step > 6) return;
  const ways = [[-5, -4], [5, -4], [-3, -6], [3, -6], [-6, -1], [6, -1], [0, -7], [-2, -3], [2, -3]];
  ways.forEach(([along, up], i) => {
    const far = (step + 1) / 3;
    const fall = step > 2 ? step - 2 : 0;
    stage.box(Math.round(x + along * far), Math.round(y + up * far + fall * 1.6), i % 2 ? 2 : 1, 1, INKS[inks[i % inks.length]]);
  });
}

const MARKS: Record<string, readonly string[]> = {
  '!': ['yy', 'yy', 'yy', '..', 'yy'],
  '?': ['yyy.', '...y', '.yy.', '....', '.y..'],
  '…': ['l.l.l'],
  z: ['www', '.w.', 'www'],
  Z: ['wwww', '..w.', '.w..', 'wwww'],
  '♪': ['..p..', '..pp.', '..p.p', 'ppp..', 'ppp..'],
  '★': ['..y..', '.yyy.', 'yyyyy', '.yyy.', '.y.y.'],
};
/** 头顶上冒的小记号。 */
export const mark = (stage: Stage, x: number, y: number, sign: keyof typeof MARKS) => stage.art(x, y, MARKS[sign], INKS);

const DIGITS = ['iiiiiiiiiiiiiii', '.i..i..i..i..i.', 'ii...i.i.i..iii', 'ii...i.i...iii.', 'i.ii.iiii..i..i', 'iiii..ii...iii.', '.iii..iiii.iiii', 'iii..i.i.i..i..', 'iiii.iiiii.iiii', 'iiii.iiii..iii.'];
DIGITS[0] = 'iiii.ii.ii.iiii';
/** 3×5 格的数字。 */
export function digits(stage: Stage, x: number, y: number, text: string, ink: string) {
  let at = x;
  for (const sign of text) {
    if (sign === ':') {
      stage.dot(at, y + 1, ink);
      stage.dot(at, y + 3, ink);
      at += 2;
    } else if (sign === ' ') at += 2;
    else {
      [...DIGITS[Number(sign)]].forEach((on, i) => { if (on === 'i') stage.dot(at + (i % 3), y + Math.floor(i / 3), ink); });
      at += 4;
    }
  }
}

/** 挂着的灯笼，10×10 格。 */
export function lantern(stage: Stage, x: number, y: number, sway = 0) {
  stage.box(x + 4, 0, 1, y, INKS.b);
  stage.art(x, y, ['..yyyyy..', '.#######.', '#rRrrrRr#', '#rRryrRr#', '#rRrrrRr#', '.#######.', '..yyyyy..'], INKS);
  stage.box(x + 4 + sway, y + 7, 1, 2, INKS.y);
}

/** 红包。 */
export const packet = (stage: Stage, x: number, y: number) =>
  stage.art(x, y, ['#######', '#rrrrr#', '#rYyYr#', '#rryrr#', '#rrrrr#', '#######'], INKS);

/** 一枚星币。 */
export const coin = (stage: Stage, x: number, y: number) => stage.art(x, y, ['.###.', '#yYy#', '#yOy#', '#yyy#', '.###.'], INKS);

/** 一杯热饮。 */
export const cup = (stage: Stage, x: number, y: number, ink = 't') =>
  stage.art(x, y, ['######.', '#aaaa##', '#aaaa.#', '#aaaa##', '.####..'], { a: INKS[ink] });

/** 一只箱子，描着边，中间一条胶带。 */
export function parcel(stage: Stage, x: number, y: number, wide: number, high: number, side = 'n', tape = 'q') {
  stage.box(x, y, wide, high, EDGE);
  stage.box(x + 1, y + 1, wide - 2, high - 2, INKS[side]);
  stage.box(x + (wide >> 1) - 1, y + 1, 2, high - 2, INKS[tape]);
}

/** 描着边的一条斜线，比如木槌的柄、扫帚的把。 */
export function stick(stage: Stage, x0: number, y0: number, x1: number, y1: number, ink: string) {
  const steps = Math.max(Math.abs(x1 - x0), Math.abs(y1 - y0), 1);
  const spots = Array.from({ length: steps + 1 }, (_, i) => [Math.round(x0 + ((x1 - x0) * i) / steps), Math.round(y0 + ((y1 - y0) * i) / steps)]);
  for (const [x, y] of spots) for (const [a, b] of [[-1, 0], [1, 0], [0, -1], [0, 1]]) stage.dot(x + a, y + b, EDGE);
  for (const [x, y] of spots) stage.dot(x, y, ink);
}

/** 抛出去的东西第几步在哪，high 是中间鼓起多高。 */
export function toss(from: readonly [number, number], to: readonly [number, number], part: number, high: number): [number, number] {
  return [Math.round(from[0] + (to[0] - from[0]) * part), Math.round(from[1] + (to[1] - from[1]) * part - 4 * high * part * (1 - part))];
}
