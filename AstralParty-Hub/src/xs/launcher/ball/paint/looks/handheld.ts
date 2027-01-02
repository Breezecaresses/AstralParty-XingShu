import { FIGURE_SIDE, inksOf, mix, type Cells, type Inks, type Rows } from '../cells.ts';
import { COMMON, wornBy, type BallLook, type BallPose } from '../look.ts';
import type { BallFigure } from '../figures.ts';

/** 掌机，小人住在屏幕里。打开就是开机。 */
const INKS = inksOf('sCFC9DE e9992AE', COMMON);
/** 屏幕的底色：关着，刚亮，开着。 */
const OFF = 0xd6ebcb;
const FLASH = 0xfff4c4;
const ON = 0xffe28a;

/** 先画屏幕，再画外面一圈。 */
const BODY: Rows = [
  '....KKKKKKKKKKKKK....', '..KK1WW1111111111KK..', '.K11KKKKKKKKKKKKK12K.', '.K1K.............K2K.', ...Array<string>(9).fill('K1K...............K2K'), 'K12K.............K23K',
  'K122KKKKKKKKKKKKK223K', 'K1222222222222222223K', 'K1222KKK2KKK2KKK2223K', '.K222KdK2KdK2KdK223K.', '.K222KKK2KKK2KKK233K.', '..KK3333333333333KK..', '....KKKKKKKKKKKKK....',
];
const BODY_LOW: Rows = BODY.filter((_, i) => i !== 16);
/** 放倍率牌子的地方空着。按着时少一行，下边不动。 */
const SIDES = 'K1.................3K';
const ENDS = '.K.................K.';
const BODY_FAST: Rows = [...BODY.slice(0, 15), SIDES, SIDES, SIDES, SIDES, ENDS];
const FAST_LOW: Rows = [...BODY.slice(0, 15), SIDES, SIDES, SIDES, ENDS];
const SIGN: Rows = ['.KKKKKKKKKKKKKKK.', 'KhhhhhhhhhhhhhhhK', ...Array<string>(5).fill('KgggggggggggggggK'), 'KyyyyyyyyyyyyyyyK', '.KKKKKKKKKKKKKKK.'];
const BELL: Rows = ['.KK.', 'KHYK', 'KYyK', '.KK.'];

/** 换小人是换台。SLIPS 是每一行错开几格，9 是只剩雪花。 */
const SNOW_A: Rows = [
  'DDeeesseessDsee', 'eddsDDDsDDeDDes', 'DDeesseeesDssDD', 'eesseeDDdddeedd', 'DdsDDssseeDDDse', 'eeeddeDDDsssees', 'ddssDsssDdddDDe', 'ssDsddDDDsseedd',
  'eeDeeesseesssDe', 'ssddsdddDDeeDsd', 'eeDDeesssesssee',
];
const SNOW_B: Rows = [
  'seddDsdseesDesD', 'DDDeeDDsddDDDee', 'esssddeDsssesss', 'DDeeessseDDDses', 'sdsssDDssseedds', 'sDDDdddDDDssDDD', 'essdDeeesddeees', 'DDeessDDssDDddd',
  'sssDDeesdddssee', 'deeessDDsseedss', 'sssdeeesddDDsDD',
];
const SLIPS = [Array<number>(11).fill(0), [0, 9, 1, 1, 0, 9, -1, -1, 0, 9, 0], [9, 9, 2, 9, 9, -2, 9, 9, 3, 9, 9], Array<number>(11).fill(9)];

/** 按开了多少排，开和关共用：小人往下几格，屏幕（0 关着，1 一道亮线，2 亮了一半，3 刚亮，4 开着），亮了几个键，头一个键按没按下。 */
const STEPS = [[0, 0, 0, 0], [1, 0, 0, 1], [1, 0, 0, 0], [1, 1, 1, 0], [2, 2, 2, 0], [0, 3, 3, 0], [-2, 4, 3, 0], [0, 4, 3, 0]];

const DARK_INKS: Inks = { ...INKS, g: INKS.D, y: INKS.D, h: INKS.d };
const FLASH_INKS: Inks = { ...INKS, g: INKS.H, h: INKS.W };
const litInks = (low: number): Inks => ({ ...INKS, g: INKS.Y, h: low ? INKS.Y : INKS.H });

/** 歪着时上三分之一往一边错一格，下三分之一往另一边。 */
const skew = (row: number, lean: number) => (row < 7 ? lean : row > 13 ? -lean : 0);

/** 牌子从第 from 列到第 to 列（不含）。数字的颜色跟着底色换。 */
function part(c: Cells, speed: string, x: number, y: number, from: number, to: number, inks: Inks) {
  if (from >= to) return;
  c.clip(from, -3, to, 24);
  c.grid(SIGN, inks, x, y);
  c.text(speed, inks === DARK_INKS ? INKS.Y : INKS.K, x + 2, y + 2);
}

/** 这一行整行都是一种颜色时是哪一种，不然是 -1。 */
function lineOf(shows: number, row: number): number {
  if (shows === 1) return row === 5 ? INKS.W : INKS.D;
  if (shows !== 2 || (row > 2 && row < 8)) return -1;
  return row === 2 || row === 8 ? INKS.W : INKS.D;
}

function screen(c: Cells, f: BallFigure, p: BallPose, down: number, shows: number, top: number) {
  const left = (p.idle === 6 ? -1 : p.idle === 7 ? 1 : 0) - p.lean;
  const sits = down + (p.hop === 1 ? 1 : p.hop === 2 ? -1 : 0);
  const back = shows === 4 ? ON : shows >= 2 ? FLASH : OFF;
  const line = mix(back, INKS.K, 0.06);
  const snow = p.hide === 2 ? SNOW_B : SNOW_A;
  for (let row = 0; row < 11; row += 1) {
    const slip = SLIPS[p.hide][row];
    const x = 3 + skew(row + 3, p.lean);
    const y = 3 + row + top;
    const all = lineOf(shows, row);
    if (all >= 0) {
      c.fill(x, y, 15, 1, all);
      continue;
    }
    if (slip === 9) {
      c.row(snow[row], INKS, x, y);
      continue;
    }
    const sweep = p.idle > 0 && p.idle < 6 && row >> 1 === p.idle - 1;
    for (let i = 0; i < 15; i += 1) {
      const column = i - left - slip;
      const of = row - sits;
      const skin = column >= 0 && column < FIGURE_SIDE && of >= 0 ? f.ink[of * FIGURE_SIDE + column] : -1;
      const ink = skin >= 0 ? skin : row % 2 ? line : back;
      c.put(x + i, y, sweep ? mix(ink, INKS.W, 0.25) : ink);
    }
  }
}

export const HANDHELD: BallLook = {
  id: 'handheld',
  name: { zh: '掌机', en: 'Handheld' },
  side: 21,
  margin: 3,
  opening: [1, 3, 4, 5, 6, 7],
  closing: [4, 3, 2, 0],
  hopping: [1, 2],
  idling: [1, 2, 3, 4, 5, 0, 0, 0, 6, 6, 0, 7, 7],
  ms: { open: 65, close: 55, hop: 75, idle: 110 },
  draw(c, f, p) {
    const inks = { ...INKS, ...wornBy(f) };
    const fast = p.speed !== '';
    const [figureAt, shows, keys, pushed] = STEPS[p.open];
    const low = p.press || p.land === 1 ? 1 : 0;
    const up = p.carry ? -2 : p.land === 2 || p.hop === 2 ? -1 : 0;
    const top = low + up;
    if (p.carry) {
      if (!fast) c.put(15 - p.lean, 19, INKS.K);
      c.grid(BELL, INKS, 13 + (p.carry === 2 ? 1 : 0), 20);
    }
    screen(c, f, p, figureAt, shows, top);
    const body = fast ? (low ? FAST_LOW : BODY_FAST) : low ? BODY_LOW : BODY;
    body.forEach((row, i) => c.row(row, inks, skew(i, p.lean), i + top));

    if (!fast) {
      for (let key = 0; key < keys; key += 1) {
        const left = 5 + key * 4 - p.lean;
        c.fill(left, 16 + top, 3, 1, INKS.H);
        c.fill(left, 17 + top, 3, 2 - low, INKS.Y);
      }
      if (pushed && !low) c.fill(5 - p.lean, 16 + top, 3, 1, f.mid);
      return;
    }
    // 从左往右亮起来，数字跟着换颜色。倍率闪的时候明暗对调。
    const x = 2 - p.lean;
    const y = 13 + up;
    const until = shows === 0 ? -3 : shows < 3 ? x + 1 + shows * 5 : 24;
    const blinks = p.tick !== 0;
    part(c, p.speed, x, y, -3, until, blinks ? DARK_INKS : litInks(low));
    part(c, p.speed, x, y, until, 24, blinks ? litInks(low) : DARK_INKS);
    // 亮到哪里，哪里有一道光。
    if (!blinks && shows > 0 && shows < 4) {
      const from = x + 1 + (shows - 1) * 5;
      c.clip(from, y, from + 5, y + 9);
      c.grid(SIGN, FLASH_INKS, x, y);
      c.text(p.speed, INKS.K, x + 2, y + 2);
    }
    c.clip();
  },
};
