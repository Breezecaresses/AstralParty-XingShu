import { figureInks, HIGH, SIDE, WIDE, type Stage } from '../stage.ts';
import { SPRING } from '../spring.ts';
import { WINTER } from '../winter.ts';

/** 照平常那个场景演。隐藏款走得快一倍，所以两拍算它一拍。 */
export function asUsual(id: string, stage: Stage, beat: number, poke?: number) {
  const scene = [...WINTER, ...SPRING].find((one) => one.id === id);
  if (!scene) throw new Error(`没有 ${id} 这个场景`);
  scene.draw(stage, (beat >> 1) % scene.beats, poke === undefined ? undefined : poke >> 1);
}

/** 从 0 走到 1，两头慢中间快。 */
export function ease(beat: number, from: number, to: number) {
  const part = Math.min(1, Math.max(0, (beat - from) / (to - from)));
  return part * part * (3 - 2 * part);
}

/** 一个数对一个固定的 0 到 1 之间的数，看着是乱的，每次都一样。 */
export function luck(n: number) {
  const x = Math.sin(n * 127.1 + 311.7) * 43758.5453;
  return x - Math.floor(x);
}

/** 两种颜色按比例调到一起，part 是第二种占多少。 */
export function blend(a: string, b: string, part: number) {
  if (part <= 0) return a;
  if (part >= 1) return b;
  const [from, to] = [Number.parseInt(a.slice(1), 16), Number.parseInt(b.slice(1), 16)];
  const mix = (shift: number) => Math.round(((from >> shift) & 255) + (((to >> shift) & 255) - ((from >> shift) & 255)) * part) << shift;
  return `#${(0x1000000 | mix(16) | mix(8) | mix(0)).toString(16).slice(1)}`;
}

const GRAIN = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5];
/** 按一格一格的网点决定这一格画不画，part 越大画得越密。 */
export const dither = (x: number, y: number, part: number) => part > (GRAIN[(y & 3) * 4 + (x & 3)] + 0.5) / 16;

/** 换掉整个背景。左右两边用网点散开，不留一条硬边。open 从 0 到 1 是背景从中间往外打开。 */
export function backdrop(stage: Stage, inkAt: (x: number, y: number) => string, open = 1) {
  for (let y = 0; y < HIGH; y += 1) {
    for (let x = 0; x < WIDE; x += 1) {
      const edge = Math.min(1, (Math.min(x, WIDE - 1 - x) + 1) / 7);
      const wave = open >= 1 ? 1 : open * 1.6 - Math.abs(x - WIDE / 2) / (WIDE / 2) * 0.6;
      if (dither(x, y, Math.min(edge, wave))) stage.dot(x, y, inkAt(x, y));
    }
  }
}

/** 放大的小人，一格画成 zoom×zoom 格。tone 给每一格换颜色，返回空字就不画。 */
export function giant(stage: Stage, id: number, x: number, y: number, zoom: number, tone: (ink: string, column: number, row: number) => string = (ink) => ink, flip = false) {
  figureInks(id).forEach((ink, cell) => {
    if (!ink) return;
    const [column, row] = [cell % SIDE, Math.floor(cell / SIDE)];
    const shown = tone(ink, column, row);
    if (shown) stage.box(x + (flip ? SIDE - 1 - column : column) * zoom, y + row * zoom, zoom, zoom, shown);
  });
}
