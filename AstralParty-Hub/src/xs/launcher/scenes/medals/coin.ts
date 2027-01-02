import { ART, type Art, type ArtId, CAPSULES, LETTERS, MARK } from './art.ts';
import type { Tier } from './books.ts';

/* 一枚奖章，画成一格一格的：扭蛋连壳带图案是一整颗，大奖章没有壳，都像一枚有厚度的立牌，整个绕竖轴转。颜色是 0xRRGGBB，空着的格子是 -1。 */

const [INK, WHITE] = [0x0e0b15, 0xffffff];
/** 一样东西的颜色，从亮到暗。 */
const PURPLE = [0xf3eeff, 0xcdbbff, 0xa78bfa, 0x7f63d2, 0x5b43a8, 0x35245f];
const PINK = [0xffe6f0, 0xff9cc4, 0xff4f93, 0xd42c72, 0xa3154f, 0x5e0a30];
const GOLD = [0xfff8d2, 0xffe27a, 0xffc83d, 0xe39a1c, 0xb06a10, 0x6e3d0c];
const BLUE = [0xe8fbff, 0x7ee8ff, 0x3fa9f0, 0x2f6ccb, 0x254190];
const TONES: Record<Tier, readonly number[]> = { 1: PURPLE, 2: PINK, 3: GOLD, 4: GOLD };

/** 这一等级的颜色，写名字、画进度也用它。 */
export const tierInk = (tier: Tier) => `#${TONES[tier][2].toString(16).padStart(6, '0')}`;

/** 装在扭蛋里的宽高多少格，大奖章多少格。 */
const SMALL = 64;
export const GRAND = 72;
const isGrand = (id?: ArtId) => id !== undefined && !('glow' in ART[id]);
export const coinSide = (id?: ArtId) => (isGrand(id) ? GRAND : SMALL);

// 正好落在两格中间的，浮点数会差一点点，推过去，每台电脑上才画得一样。
const SLIP = 1e-6;
const near = (v: number) => Math.floor(v + 0.5 + SLIP);

const inksOf = (text: string) => (text.match(/.{6}/g) ?? []).map((ink) => Number.parseInt(ink, 16));

/** 写法见 art.ts。 */
function unpack(text: string, inks: readonly number[], side = SMALL): Int32Array {
  const cells = new Int32Array(side * side).fill(-1);
  let at = 0;
  for (const [, count, letter] of text.matchAll(/(\d*)(\D)/g)) {
    const next = at + Number(count || 1);
    if (letter !== '.') cells.fill(inks[LETTERS.indexOf(letter)], at, next);
    at = next;
  }
  return cells;
}

type Mask = Uint8Array;
const maskOf = (inks: Int32Array): Mask => Uint8Array.from(inks, (ink) => Number(ink >= 0));

/** 每一格和上下左右四格，any 是有一个就算，不然要五格都有。 */
function around(mask: Mask, any: boolean): Mask {
  const len = mask.length;
  const side = Math.sqrt(len);
  const out = new Uint8Array(len);
  if (any) {
    for (let at = 0; at < len; at += 1) {
      const x = at % side;
      if (
        mask[at]
        || (x > 0 && mask[at - 1])
        || (x < side - 1 && mask[at + 1])
        || (at >= side && mask[at - side])
        || (at + side < len && mask[at + side])
      ) out[at] = 1;
    }
  } else {
    for (let at = 0; at < len; at += 1) {
      const x = at % side;
      if (
        mask[at]
        && x > 0 && mask[at - 1]
        && x < side - 1 && mask[at + 1]
        && at >= side && mask[at - side]
        && at + side < len && mask[at + side]
      ) out[at] = 1;
    }
  }
  return out;
}
const grow = (mask: Mask) => around(mask, true);
const shrink = (mask: Mask) => around(mask, false);

/** 奖章的一面。edge 是去掉墨线以后的外形，侧过来时的厚度照它画。 */
interface Face {
  inks: Int32Array;
  edge: Mask;
}
interface Drawn {
  front: Face;
  back: Face;
}
const faceOf = (inks: Int32Array): Face => ({ inks, edge: shrink(maskOf(inks)) });

/** 整颗奖章的正反两面，扭蛋的连壳带亮点都画好了。每枚只画一次。 */
const drawn = new Map<string, Drawn>();
function drawnOf(id: ArtId, tier: Tier): Drawn {
  const key = `${id} ${tier}`;
  let kept = drawn.get(key);
  if (!kept) {
    const { glow, back }: Art = ART[id];
    const [front, behind] = [motifOf(id), unpack(back, [INK, ...TONES[tier]], coinSide(id))];
    kept = { front: faceOf(glow ? encased(front, tier, glow) : front), back: faceOf(glow ? encased(behind, tier, glow, true) : behind) };
    drawn.set(key, kept);
  }
  return kept;
}
/** 图案的正面，没有壳。 */
function motifOf(id: ArtId): Int32Array {
  const { inks, front }: Art = ART[id];
  return unpack(front, inksOf(inks), coinSide(id));
}

interface Capsule {
  /** 壳在图案后面的部分，底色照图案换。 */
  shell: Int32Array;
  /** 挡在图案前面的。 */
  bowl: Mask;
  shines: readonly Mask[];
}
const capsules = new Map<string, Capsule>();
function capsuleOf(tier: Tier, glow: string): Capsule {
  const key = `${tier} ${glow}`;
  let kept = capsules.get(key);
  if (!kept) {
    const { inks, back, bowl, shine } = CAPSULES[tier - 1];
    const mask = (text: string, ...on: number[]) => maskOf(unpack(text, on));
    kept = { shell: unpack(back, [...inksOf(glow), ...inksOf(inks)]), bowl: mask(bowl, 1), shines: [mask(shine, 1, -1), mask(shine, -1, 1)] };
    capsules.set(key, kept);
  }
  return kept;
}

/** 每一列从第几行起，图案被碗口挡掉。 */
const CUT = Array.from({ length: SMALL }, (_, x) => {
  const lip = 44.5 + 2.2 * (1 - ((x + 0.5 - SMALL / 2) / 27) ** 2);
  let y = 0;
  while (y + 0.5 <= lip) y += 1;
  return y;
});

/** 整颗转过 spin 弧度：一列一列地取。 */
function turned({ front, back }: Drawn, tones: readonly number[], spin: number): Int32Array {
  const [cos, sin] = [Math.cos(spin), Math.sin(spin)];
  const face = cos > 0 ? front : back;
  const side = Math.sqrt(face.inks.length);
  const [thick, lit] = side === SMALL ? [5, 1] : [8, 2];
  const layers = near(thick * Math.abs(sin));
  if (!layers) return face.inks.slice();
  const cells = new Int32Array(side * side).fill(-1);
  const half = ((sin * cos > 0 ? 1 : -1) * thick * Math.abs(sin)) / 2;
  const wide = Math.abs(cos);
  const middle = side / 2;
  const column = (x: number, shift: number, scale: number) => {
    const at = Math.floor((x + 0.5 - middle + shift) / scale + middle + SLIP);
    return at >= 0 && at < side ? at : undefined;
  };
  for (let x = 0; x < side; x += 1) {
    // 厚度：同一个外形一层层挪过去，越往后越靠前。
    for (let i = 0; i < layers; i += 1) {
      const from = column(x, half - Math.sign(half) * i, Math.max(wide, 0.12));
      if (from === undefined) continue;
      for (let y = 0; y < side; y += 1) if (face.edge[y * side + from]) cells[y * side + x] = tones[i < lit ? 4 : 3];
    }
    const from = wide < 0.12 ? undefined : column(x, -half, wide);
    if (from === undefined) continue;
    for (let y = 0; y < side; y += 1) {
      const ink = face.inks[y * side + from];
      if (ink >= 0) cells[y * side + x] = ink;
    }
  }
  const body = maskOf(cells);
  grow(body).forEach((on, at) => { if (on && !body[at]) cells[at] = INK; });
  return cells;
}

/** 装进扭蛋里。motif 是空的，就只有壳；behind 是背对着人的那一面。 */
function encased(motif: Int32Array, tier: Tier, glow: string, behind = false): Int32Array {
  for (let x = 0; x < SMALL; x += 1) for (let y = CUT[x]; y < SMALL; y += 1) motif[y * SMALL + x] = -1;
  const { shell, bowl, shines } = capsuleOf(tier, glow);
  const cells = shell.map((ink, at) => (motif[at] >= 0 && !bowl[at] ? motif[at] : ink));
  // 玻璃上的光被挡到一点，整道就不画了，不然像缺了一块。
  for (const shine of shines) if (!shine.some((on, at) => on && motif[at] >= 0)) shine.forEach((on, at) => { if (on) cells[at] = WHITE; });
  badges(cells, tier, behind);
  return cells;
}

const STAR = ['....#....', '...###...', '...###...', '#########', '.#######.', '..#####..', '..#####..', '.###.###.', '.#.....#.'];

/** 碗上的亮点：普通是星星，往上是宝石。 */
function badges(cells: Int32Array, tier: Tier, behind: boolean) {
  const tones = TONES[tier];
  const dot = (x: number, y: number, ink: number) => { cells[y * SMALL + x] = ink; };
  if (tier === 1) {
    for (const [down, ink] of [[1, tones[4]], [0, tones[1]]]) {
      STAR.forEach((row, j) => [...row].forEach((on, i) => { if (on === '#') dot(28 + i, 50 + down + j, ink); }));
    }
    return;
  }
  // 正面时右边的小宝石挪一格，左右才对称。
  const gems: Array<[x: number, y: number, inks: readonly number[], size: number]> = tier === 2 ? [[31, 50, BLUE, 3]] : [[31, 50, PINK, 4], [17, 48, BLUE, 2], [behind ? 45 : 46, 48, BLUE, 2]];
  for (const [x, y, inks, size] of gems) {
    for (let dy = -size - 1; dy <= size + 1; dy += 1) {
      for (let dx = -size - 1; dx <= size + 1; dx += 1) {
        const far = Math.abs(dx) + Math.abs(dy);
        if (far > size + 1) continue;
        const side = dx + dy;
        dot(x + dx, y + dy, far > size ? INK : side > 1 ? inks[4] : side < -1 ? inks[1] : inks[2]);
      }
    }
    dot(x, y - 1, inks[0]);
  }
}

export interface Pose {
  /** 转过了多少，弧度。 */
  spin?: number;
  /** 扫过去的那道光到哪里了，0 到 1，没有就不画。 */
  sheen?: number;
}

export function coinInks(id: ArtId, tier: Tier, { spin = 0, sheen }: Pose = {}): Int32Array {
  const cells = turned(drawnOf(id, tier), TONES[tier], spin);
  if (sheen !== undefined) shine(cells, sheen);
  return cells;
}

const BAND = 6;
/** 一道斜的光，和白色对半混。墨线不变。 */
function shine(cells: Int32Array, at: number) {
  const side = Math.sqrt(cells.length);
  for (let y = 0; y < side; y += 1) {
    const from = Math.floor(at * (1.5 * side + 2 * BAND)) - BAND - (y >> 1);
    for (let x = Math.max(0, from); x < Math.min(side, from + BAND); x += 1) {
      const ink = cells[y * side + x];
      if (ink >= 0 && ink !== INK) cells[y * side + x] = ((ink >> 1) & 0x7f7f7f) + 0x7f7f7f;
    }
  }
}

/** 亮度，整数算，每台电脑上才一样。 */
const light = (ink: number) => (ink >> 16) * 3 + ((ink >> 8) & 255) * 5 + (ink & 255) * 2;
const [BRIGHT, PALE, DIM] = [2220, 1500, 500];
/** 空位子里没有底色。 */
const UNLIT = '0'.repeat(18);

/** 还没拿到的，只剩暗色的影子。不给 id 是空位子，壳里什么都没有；secret 只有问号。 */
export function lockedInks(id?: ArtId, tier: Tier = 1, secret = false): Int32Array {
  if (id && isGrand(id)) {
    const { inks, edge } = drawnOf(id, tier).front;
    return inks.map((ink, at) => {
      if (!edge[at]) return ink < 0 ? -1 : INK;
      const lum = light(ink);
      return lum > BRIGHT ? 0x6e6392 : lum > PALE ? 0x554c74 : lum < DIM ? 0x352e4a : 0x4a4266;
    });
  }
  const motif = !id ? new Int32Array(SMALL * SMALL).fill(-1) : secret ? unpack(MARK, [0]) : motifOf(id);
  const { glow = UNLIT }: Partial<Art> = id ? ART[id] : {};
  const cells = encased(motif, tier, glow);
  const within = shrink(maskOf(cells));
  const rim = shrink(within);
  const inside = within.map((on, at) => Number(on && motif[at] >= 0));
  const halo = grow(inside);
  const core = shrink(inside);
  return cells.map((ink, at) => {
    if (!within[at]) return ink < 0 ? -1 : INK;
    const lum = light(ink);
    if (inside[at]) {
      if (secret) return 0x8a7fb0;
      return core[at] && lum > BRIGHT ? 0x6e6392 : core[at] && lum < DIM ? 0x352e4a : 0x554c74;
    }
    const y = Math.floor(at / SMALL);
    if (halo[at] && y < 44) return 0x17131f;
    const bowl = y >= 43;
    if (!rim[at] && !bowl) return 0x4a4266;
    if (ink === INK) return INK;
    return !bowl ? 0x2c2640 : lum > PALE ? 0x4a4266 : 0x3a3352;
  });
}

/** 换成画布认的像素，一格一个点：ctx.putImageData(new ImageData(pixelsOf(inks), side), 0, 0)。 */
export function pixelsOf(inks: Int32Array) {
  const pixels = new Uint8ClampedArray(inks.length * 4);
  for (let i = 0; i < inks.length; i += 1) {
    const ink = inks[i];
    if (ink >= 0) {
      const off = i * 4;
      pixels[off] = ink >> 16;
      pixels[off + 1] = (ink >> 8) & 255;
      pixels[off + 2] = ink & 255;
      pixels[off + 3] = 255;
    }
  }
  return pixels;
}
