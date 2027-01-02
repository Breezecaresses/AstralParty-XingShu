import { inksOf, mix, type Cells, type Inks, type Rows } from '../cells.ts';
import { COMMON, DOWN, wornBy, type BallLook } from '../look.ts';

/** 棋盘上的一个方格，前面有一块托盘。它的格子比别的样式大，小人和球一样大。 */
const INKS = inksOf('o2A1B00', COMMON);

const BOX: Rows = [
  '...KKKKKKKKKK...', '.KKL11111111KKK.', '.KL1111n1111n1K.', 'KL1n111111n1112K', 'K11111n1111111nK', 'K1n111111n11112K', 'K111n111111n112K', 'K1111111n111112K', 'K2n2222222n2222K',
];
/** 托盘，暗的和亮的。a、b、c 是上面三个点。 */
const DARK: Rows = ['KKKKKKKKKKKKKKKK', 'KddddddddddddddK', 'KDDDaaDbbDccDDDK', 'KDDDaaDbbDccDDDK', '.KDDDDDDDDDDDDK.', '..KKKKKKKKKKKK..'];
const LIT: Rows = ['KKKKKKKKKKKKKKKK', 'KhhhhhhhhhhhhhhK', 'KgggoogoogoogggK', 'KgggoogoogoogggK', '.KyyyyyyyyyyyyK.', '..KKKKKKKKKKKK..'];
const DARK_LOW: Rows = DARK.filter((_, i) => i !== 3);
const LIT_LOW: Rows = LIT.filter((_, i) => i !== 3);
/** 写着倍率时托盘是一块牌子，也有暗的和亮的。 */
const SIGN: Rows = ['.KKKKKKKKKKKKKKKK.', 'KhhhhhhhhhhhhhhhhK', ...Array<string>(5).fill('KggggggggggggggggK'), 'KyyyyyyyyyyyyyyyyK', '.KKKKKKKKKKKKKKKK.'];
const FEET = 'KdK....KdK';

/** 按开了多少排，开和关共用：小人往下几格，托盘亮到第几列，哪个点在闪，是不是整块都闪，是不是压扁。 */
const STEPS = [[0, 0, 0, 0, 0], [2, 0, 1, 0, 0], [2, 6, 2, 0, 1], [0, 10, 3, 0, 0], [1, 10, 3, 0, 0], [-2, 16, 0, 1, 0], [-1, 16, 0, 0, 1], [-1, 16, 0, 0, 0]];

const DARK_INKS: Inks = { ...INKS, g: INKS.D, y: INKS.D, h: INKS.d };
const FLASH_INKS: Inks = { ...INKS, g: INKS.H, h: INKS.W };
/** 亮的上沿：平时再亮一档，压扁时和中间一样。 */
const litInks = (low: number): Inks => ({ ...INKS, g: INKS.Y, h: low ? INKS.Y : INKS.H });

/** 牌子从第 from 列到第 to 列（不含）。数字的颜色跟着底色换。 */
function part(c: Cells, speed: string, top: number, from: number, to: number, inks: Inks) {
  if (from >= to) return;
  c.clip(from, top, to, top + 9);
  c.grid(SIGN, inks, -1, top);
  c.text(speed, inks === DARK_INKS ? INKS.Y : INKS.K, 1, top + 2);
}

export const TILE: BallLook = {
  id: 'tile',
  name: { zh: '方格', en: 'Tile' },
  side: 16,
  margin: 2,
  opening: [1, 2, 3, 5, 6, 7],
  closing: [6, 4, 2, 1, 0],
  hopping: [1, 2],
  idling: [1, 2, 3, 0, 0, 0, 4, 4],
  ms: { open: 65, close: 50, hop: 75, idle: 110 },
  draw(c, f, p) {
    const fast = p.speed !== '';
    const [figureAt, lit, dot, flash, squats] = STEPS[p.open];
    const low = p.press || p.land === 1 || squats ? 1 : 0;
    const up = p.carry || p.land === 2 ? -1 : 0;
    // 拎着时托盘上下晃一点。牌子下面没有地方晃，换成小人晃。
    const sag = p.carry === 2 && !fast ? 1 : 0;
    const sink = p.carry === 2 && fast ? 1 : 0;
    const hop = p.hop === 1 || p.idle === 4 ? 1 : p.hop === 2 ? -1 : 0;
    const sits = Math.max(-2, figureAt + low + up + hop - (fast ? 1 : 0)) + sink + DOWN[p.hide];
    const top = fast ? 9 + up : 11 + low + up + sag;
    c.clip(-2, -2, 18, top);
    c.grid(BOX, { ...INKS, ...wornBy(f), n: mix(f.light, INKS.K, 0.14), L: mix(f.light, INKS.W, 0.55) }, p.lean, (fast ? 2 : 3) + low + up + sink);
    c.figure(f, p.lean, sits);
    c.clip();
    if (p.carry) c.row(FEET, INKS, 3, top + (fast ? 9 : 6));

    if (fast) {
      // 从左往右亮起来，数字跟着换颜色。倍率闪的时候明暗对调。
      const until = lit === 0 ? -2 : lit > 15 ? 18 : lit;
      const blinks = p.tick !== 0;
      part(c, p.speed, top, -2, until, blinks ? DARK_INKS : litInks(low));
      part(c, p.speed, top, until, 18, blinks ? litInks(low) : DARK_INKS);
      if (!blinks && (flash || (lit > 0 && lit < 16))) {
        // 亮到哪里，哪里有一道光。
        const x = flash ? 10 : lit - 6;
        part(c, p.speed, top, x, x + 6, FLASH_INKS);
      } else if (!blinks && p.idle > 0 && p.idle < 4) {
        // 平时偶尔有一道光沿着上沿走。
        c.clip(p.idle * 5 - 5, top, p.idle * 5 + 1, top + 2);
        c.grid(SIGN, FLASH_INKS, -1, top);
      }
    } else {
      const shines = dot || (p.idle < 4 ? p.idle : 0);
      const [a, b, d] = [1, 2, 3].map((one) => (one === shines ? INKS.W : INKS.Y));
      c.grid(low ? DARK_LOW : DARK, { ...INKS, a, b, c: d }, 0, top);
      c.clip(0, top, lit, top + 6);
      c.grid(low ? LIT_LOW : LIT, flash ? FLASH_INKS : litInks(0), 0, top);
    }
    c.clip();
  },
};
