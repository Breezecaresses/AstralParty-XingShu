import { inksOf, reversed, type Rows } from '../cells.ts';
import { COMMON, isGolden, wornBy, type BallLook } from '../look.ts';

/** 纸箱。打开时小人在里面跳起来，四片盖子飞开。 */
const INKS = inksOf('CFCE3B4 cEAB76F bC4884B v8A5730 i5A3420', COMMON);
/** 心的颜色和箱子差不多时，换成红的。 */
const RED = inksOf('1FF9A9A 2EE4B5E 3B62C4B');

const BACK: Rows = ['.KKKKKKKKKKKKKKK.', 'KvvvvvvvvvvvvvvvK', 'KiiiiiiiiiiiiiiiK'];
const FACE: Rows = [
  'KiiiiiiiiiiiiiiiK', 'KCCCCCCCCCCCCCCCK', 'KCccccccccccccccK', 'KccccccccccccccbK', 'KccccccccccccccbK', 'KccccccccccccccbK', 'KcccccccccccccbbK',
  'KbbbbbbbbbbbbbbbK', '.KKKKKKKKKKKKKKK.',
];
const SQUAT: Rows = FACE.filter((_, i) => i !== 5);

/** 左边的盖子，从垂着到翻过去，绕着第 12 行的箱子边转。 */
const LEFT: readonly Rows[] = [
  ['..KKK', '.KCCK', 'KCccK', 'KccK.', 'KbK..', '.K...'],
  ['..KKKK', '.KCCCK', 'KCcccK', 'KccKK.', '.KK...'],
  ['.KKK...', 'KCCCKK.', 'KcccccK', '.KKbbbK', '...KKKK'],
  ['.KKK...', 'KCCcK..', 'KCcccK.', '.KccccK', '..KccbK', '...KbbK'],
  ['.KKK..', 'KCCcK.', 'KCcccK', 'KCcccK', '.KcccK', '.KcbbK', '..KbbK'],
  ['..KKK.', '.KCCcK', '.KCccK', '.KCccK', '.KcccK', '.KcccK', '.KcbbK', '..KbbK'],
];
const RIGHT = LEFT.map(reversed);
/** 每一种的左上角在哪。前两种垂在箱子前面。 */
const FLAP_AT = [[0, 12], [-1, 12], [-3, 9], [-2, 6], [0, 5], [0, 4]];
const IN_FRONT = 2;

const HEART: Rows = ['.22.22.', '2122223', '2222223', '.22233.', '..233..', '...3...'];
const HEART_LOW: Rows = HEART.filter((_, i) => i !== 2);
const STAR: Rows = ['..K..', '.KYK.', 'KYHYK', '.KYK.', '..K..'];
const SPARK: Rows = ['.K.', 'KHK', '.K.'];

/** 按开了多少排，开和关共用：小人在第几行，箱子压低几格，盖子抬到哪一种，左右两颗星星（1 小 2 大）。 */
const STEPS = [
  [1, 0, 0, 0, 0], [4, 1, 0, 0, 0], [1, 0, 1, 0, 0], [3, 1, 0, 0, 0], [1, 0, 2, 0, 0], [2, 0, 2, 0, 0],
  [-2, 0, 3, 0, 0], [1, 0, 3, 1, 0], [-1, 0, 5, 1, 0], [0, 0, 4, 2, 1], [0, 0, 4, 2, 2],
];
const SUNK = [0, 4, 9, 16];

export const CARTON: BallLook = {
  id: 'carton',
  name: { zh: '纸箱', en: 'Cardboard box' },
  side: 21,
  margin: 3,
  opening: [1, 4, 6, 8, 9, 10],
  closing: [7, 5, 3, 2, 0],
  hopping: [1, 2],
  idling: [1, 2, 2, 3, 2, 3, 2, 1],
  ms: { open: 65, close: 55, hop: 75, idle: 110 },
  draw(c, f, p) {
    const inks = { ...INKS, ...wornBy(f) };
    const fast = p.speed !== '';
    const [figureAt, squats, flaps, leftStar, rightStar] = STEPS[p.open];
    const lifted = p.carry ? -2 : p.land === 2 ? -1 : 0;
    const low = squats || p.press || p.land === 1 || p.hop === 1 ? 1 : 0;
    let sits = figureAt + lifted + SUNK[p.hide];
    if (p.press || p.land === 1) sits += 2;
    if (p.land === 2 || p.hop === 2) sits -= 1;
    if (p.hop === 1 || p.carry) sits += 1;
    if (p.idle) sits += p.idle === 1 ? 1 : 2;

    let left = flaps;
    let right = flaps;
    if (!p.open) {
      if (p.press || p.land === 2 || p.hop === 2) left = right = 1;
      if (p.idle === 3) left = 1;
      // 拎着走时风把后面那片掀起来；停在手里时两片一起扇。
      if (p.carry) {
        left = p.lean < 0 ? 3 - p.carry : p.lean > 0 ? 0 : p.carry - 1;
        right = p.lean > 0 ? 3 - p.carry : p.lean < 0 ? 0 : p.carry - 1;
      }
    }
    if (flaps === 4 && p.carry === 1) {
      if (p.lean < 0) left = 3;
      if (p.lean > 0) right = 3;
    }
    const flapsAt = (inFront: boolean) => {
      if (left < IN_FRONT === inFront) c.grid(LEFT[left], inks, FLAP_AT[left][0], FLAP_AT[left][1] + lifted + low);
      if (right < IN_FRONT === inFront) c.grid(RIGHT[right], inks, 21 - FLAP_AT[right][0] - RIGHT[right][0].length, FLAP_AT[right][1] + lifted + low);
    };

    if (leftStar === 2) c.grid(STAR, inks, 0, lifted);
    else if (leftStar) c.grid(SPARK, inks, 1, 2 + lifted);
    if (rightStar === 2) c.grid(STAR, inks, 16, 1 + lifted);
    else if (rightStar) c.grid(SPARK, inks, 17, 3 + lifted);
    c.grid(BACK, inks, 2, 10 + low + lifted);
    // 写数字要整个高度，不压扁。
    const front = low && !fast ? SQUAT : FACE;
    const top = 21 - front.length + lifted;
    c.figure(f, 2 + p.lean, sits, 0, top - sits);
    flapsAt(false);
    c.grid(front, inks, 2, top);
    flapsAt(true);
    if (fast) c.text(p.speed, p.tick ? inks.W : inks.K, 4, 14 + lifted);
    else c.grid(low ? HEART_LOW : HEART, isGolden(f) ? RED : inks, 7, 14 + lifted + low);
  },
};
