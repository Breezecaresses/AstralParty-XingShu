/**
 * 代表角色和地图的小方格画。格子由 tools/export_web_figures.py 从图鉴的图里读出来，
 * 这里把它变成小图，或者放大成一格一格的方块。
 */

export interface Picture {
  /** 一行几格，也是一共几行。 */
  side: number;
  colours: string[];
  /** 每一格是第几种颜色，从 0 数起。空着的和描边的见下面两个。 */
  cells: number[];
}
export const EMPTY = -1;
export const EDGE = -2;

export function pictureOf(text: string): Picture {
  const [colours, body] = text.split('|');
  return {
    side: Math.sqrt(body.length),
    colours: colours.match(/.{6}/gu) ?? [],
    cells: Array.from(body, (sign) => (sign === '.' ? EMPTY : sign === '#' ? EDGE : sign.charCodeAt(0) - 48)),
  };
}

const parts = (colour: string) => [0, 2, 4].map((at) => parseInt(colour.slice(at, at + 2), 16));

/** 放在深色底上时，太暗的颜色提亮一点，黑头发才看得出来。 */
export function lift(colour: string): string {
  const [red, green, blue] = parts(colour);
  const light = (0.299 * red + 0.587 * green + 0.114 * blue) / 255;
  if (light >= 0.34) return colour;
  const more = (0.34 - light) * 0.62;
  return [red, green, blue].map((value) => Math.round(value + (255 - value) * more).toString(16).padStart(2, '0')).join('');
}

/** 描边的颜色：浅色底上和正文一样，深色底上要更深。 */
const edgeOf = (dark: boolean) => (dark ? '0d0a14' : '221e2e');

/** 每一格是什么颜色，空着的是空的。画到画布上时用。 */
export const inksOf = ({ colours, cells }: Picture, dark: boolean): string[] =>
  cells.map((cell) => (cell === EMPTY ? '' : `#${cell === EDGE ? edgeOf(dark) : dark ? lift(colours[cell]) : colours[cell]}`));

/**
 * 小图。直接写成 GIF，不用画布：有的浏览器为了防追踪，会把画布读出来的颜色打乱。
 * 颜色从 0 起依次是透明、描边、各种颜色。times 是一格画成几个点宽。
 */
export function gifOf({ side, colours, cells }: Picture, dark: boolean, times = 1): string {
  const wide = side * times;
  const size = [wide & 255, wide >> 8];
  const table = ['000000', edgeOf(dark), ...(dark ? colours.map(lift) : colours)];
  const data: number[] = [];
  for (let i = 0; i < wide * wide; i += 1) {
    const cell = cells[Math.floor(i / wide / times) * side + Math.floor((i % wide) / times)];
    // 隔一段就清空一次编码表，每个编码一直是 8 位，一格正好一个字节。128 是清空，129 是结束。
    if (i % 120 === 0) data.push(128);
    data.push(cell === EMPTY ? 0 : cell === EDGE ? 1 : cell + 2);
  }
  data.push(129);
  const bytes = [
    ...Array.from('GIF89a', (sign) => sign.charCodeAt(0)), ...size, ...size, 0xf6, 0, 0,
    ...Array.from({ length: 128 }, (_, i) => parts(table[i] ?? '000000')).flat(),
    0x21, 0xf9, 4, 1, 0, 0, 0, 0,
    0x2c, 0, 0, 0, 0, ...size, ...size, 0, 7,
  ];
  for (let i = 0; i < data.length; i += 255) {
    const part = data.slice(i, i + 255);
    bytes.push(part.length, ...part);
  }
  bytes.push(0, 0x3b);
  return `data:image/gif;base64,${btoa(String.fromCharCode(...bytes))}`;
}

export interface Placed {
  picture: Picture;
  /** 左上角放在第几列、第几行。 */
  x: number;
  y: number;
}

/** 一格：每边留二十分之一的缝，四个角圆一点。和“一百格胜率”是同一种格子。 */
export const CELL = 'h.58q.16 0 .16.16v.58q0 .16-.16.16h-.58q-.16 0-.16-.16v-.58q0-.16.16-.16z';
export const cellAt = (x: number, y: number) => `M${x}.21 ${y}.05${CELL}`;

/** 放大以后的样子，总是画在深色的大方块上。一种颜色一段；后面的盖住前面的。 */
export function pathsOf(placed: readonly Placed[]): [colour: string, path: string][] {
  const at = new Map<string, string>();
  for (const { picture: { side, colours, cells }, x, y } of placed) {
    cells.forEach((cell, i) => {
      if (cell !== EMPTY) at.set(`${x + (i % side)},${y + Math.floor(i / side)}`, cell === EDGE ? edgeOf(true) : lift(colours[cell]));
    });
  }
  const paths = new Map<string, string>();
  for (const [spot, colour] of at) {
    const [x, y] = spot.split(',').map(Number);
    paths.set(colour, (paths.get(colour) ?? '') + cellAt(x, y));
  }
  return [...paths];
}
