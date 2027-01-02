/** 画球用的一张格子纸，和画的时候用的颜色、数字。 */

export type Inks = Readonly<Record<string, number>>;
export type Rows = readonly string[];

/** “K0E0B15 WFFFFFF”：一个字代表一种颜色。 */
export function inksOf(text: string, from: Inks = {}): Inks {
  const inks: Record<string, number> = { ...from };
  for (const one of text.split(' ')) inks[one[0]] = parseInt(one.slice(1), 16);
  return inks;
}

/** 色相按度，饱和度和亮度按百分比。 */
export function hsl(h: number, s: number, l: number): number {
  const light = l / 100;
  const a = (s / 100) * Math.min(light, 1 - light);
  const part = (n: number) => {
    const k = (n + h / 30) % 12;
    return Math.floor(255 * (light - a * Math.max(-1, Math.min(k - 3, Math.min(9 - k, 1)))) + 0.5);
  };
  return (part(0) << 16) | (part(8) << 8) | part(4);
}

export function mix(a: number, b: number, k: number): number {
  let mixed = 0;
  for (const shift of [16, 8, 0]) {
    const from = (a >> shift) & 255;
    const to = (b >> shift) & 255;
    mixed |= Math.floor(from + (to - from) * k + 0.5) << shift;
  }
  return mixed;
}

export const reversed = (rows: Rows): Rows => rows.map((row) => [...row].reverse().join(''));

const LETTERS: Readonly<Record<string, Rows>> = {
  0: ['###', '#.#', '#.#', '#.#', '###'], 1: ['.#.', '##.', '.#.', '.#.', '###'], 2: ['###', '..#', '###', '#..', '###'],
  3: ['###', '..#', '.##', '..#', '###'], 4: ['#.#', '#.#', '###', '..#', '..#'], 5: ['###', '#..', '###', '..#', '###'],
  6: ['###', '#..', '###', '#.#', '###'], 7: ['###', '..#', '.#.', '.#.', '.#.'], 8: ['###', '#.#', '###', '#.#', '###'],
  9: ['###', '#.#', '###', '..#', '###'], '.': ['.', '.', '.', '.', '#'], x: ['...', '#.#', '.#.', '#.#', '...'],
};
const letterOf = (letter: string): Rows => LETTERS[letter] ?? LETTERS.x;
export const textWidth = (text: string) => [...text].reduce((wide, letter) => wide + letterOf(letter)[0].length + 1, -1);

/** 小人一边有几格。 */
export const FIGURE_SIDE = 16;

/** 0, 0 是球的左上角；四周的 margin 格留给跳起来、伸出去的部分。一格一个颜色，-1 是空的。 */
export class Cells {
  readonly side: number;
  readonly margin: number;
  readonly wide: number;
  readonly ink: Int32Array;
  /** 除了数字都左右翻过来。 */
  mirror = false;
  private left = 0;
  private top = 0;
  private right = 0;
  private bottom = 0;

  constructor(side: number, margin: number) {
    this.side = side;
    this.margin = margin;
    this.wide = side + 2 * margin;
    this.ink = new Int32Array(this.wide * this.wide);
    this.clear();
  }

  clear() {
    this.ink.fill(-1);
    this.mirror = false;
    this.clip();
  }

  /** 以后只画这里面的，右边和下边的那一格不算。不写就是不限。 */
  clip(left = -this.margin, top = -this.margin, right = this.side + this.margin, bottom = this.side + this.margin) {
    this.left = Math.max(left, -this.margin);
    this.top = Math.max(top, -this.margin);
    this.right = Math.min(right, this.side + this.margin);
    this.bottom = Math.min(bottom, this.side + this.margin);
  }

  put(x: number, y: number, colour: number) {
    if (colour < 0 || x < this.left || y < this.top || x >= this.right || y >= this.bottom) return;
    const column = this.mirror ? this.side - 1 - x : x;
    this.ink[(y + this.margin) * this.wide + column + this.margin] = colour;
  }

  at(x: number, y: number): number {
    const column = (this.mirror ? this.side - 1 - x : x) + this.margin;
    const row = y + this.margin;
    return column < 0 || row < 0 || column >= this.wide || row >= this.wide ? -1 : this.ink[row * this.wide + column];
  }

  /** 一行一个字符串，一个字一格，点是空着的。 */
  grid(rows: Rows, inks: Inks, x: number, y: number) {
    rows.forEach((row, j) => this.row(row, inks, x, y + j));
  }

  row(row: string, inks: Inks, x: number, y: number) {
    for (let i = 0; i < row.length; i += 1) if (row[i] !== '.') this.put(x + i, y, inks[row[i]] ?? -1);
  }

  fill(x: number, y: number, wide: number, high: number, colour: number) {
    for (let j = 0; j < high; j += 1) for (let i = 0; i < wide; i += 1) this.put(x + i, y + j, colour);
  }

  /** 小人的第 from 行到第 until 行（不含）。y 是第 0 行在哪。 */
  figure({ ink }: { ink: Int32Array }, x: number, y: number, from = 0, until = FIGURE_SIDE) {
    for (let row = Math.max(0, from); row < Math.min(FIGURE_SIDE, until); row += 1) {
      for (let column = 0; column < FIGURE_SIDE; column += 1) this.put(x + column, y + row, ink[row * FIGURE_SIDE + column]);
    }
  }

  /** 数字不跟着翻，只换到翻过来以后的位置。 */
  text(text: string, colour: number, x: number, y: number) {
    let at = this.mirror ? this.side - x - textWidth(text) : x;
    for (const letter of text) {
      const rows = letterOf(letter);
      rows.forEach((row, j) => {
        for (let i = 0; i < row.length; i += 1) {
          if (row[i] === '#') this.put(this.mirror ? this.side - 1 - at - i : at + i, y + j, colour);
        }
      });
      at += rows[0].length + 1;
    }
  }

  /** 一个点占 cell 格的大字。turned 时先反着写，等会儿整块翻过来正好是正的。 */
  largeText(text: string, colour: number, x: number, y: number, cell: number, turned: boolean) {
    const wide = textWidth(text);
    let at = 0;
    for (const letter of text) {
      const rows = letterOf(letter);
      rows.forEach((row, j) => {
        for (let i = 0; i < row.length; i += 1) {
          if (row[i] === '#') this.fill(x + (turned ? wide - 1 - at - i : at + i) * cell, y + j * cell, cell, cell, colour);
        }
      });
      at += rows[0].length + 1;
    }
  }
}
