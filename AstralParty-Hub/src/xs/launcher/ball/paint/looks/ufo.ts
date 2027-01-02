import { FIGURE_SIDE, inksOf, type Cells, type Inks, type Rows } from '../cells.ts';
import { COMMON, PARTS, wornBy, type BallLook, type BallPose } from '../look.ts';
import type { BallFigure } from '../figures.ts';

/** 飞碟。打开时升上去，用一束光把小人放下来。 */
const INKS = inksOf('AFFFFFF aEAEAF7 eB9BDDC mB9ECFA M8FD9F2 LFFD95E lFFF3BF', COMMON);

/** 玻璃罩：先画玻璃，再画小人，最后画外面一圈。 */
const GLASS: Rows = [
  '.....KKKKKKK.....', '...KKmmmmmmmKK...', '..KmmmmmmmmmmmK..', '.KmmmmmmmmmmmmmK.', '.KmmmmmmmmmmmmmK.',
  ...Array<string>(7).fill('KmmmmmmmmmmmmmMMK'),
];
const RING: Rows = [
  '.....KKKKKKK.....', '...KK.......KK...', '..K.AA........K..', '.K.A...........K.', '.KA............K.', 'K.A.............K',
  ...Array<string>(6).fill('K...............K'),
];

/** 机身：平时，亮着灯，写着倍率。压扁时最下面两行换成一行。 */
const HULL: Rows = [
  '..KKKKKKKKKKKKKKKKK..', '.KAAAAAAAAAAAAAAAAaK.', 'KAAAaaaaaaaaaaaaaaaeK', 'K1HY11112HY22222HY23K', 'K2Yy22222Yy22222Yy33K', '.K22222222222222233K.',
  '..KK3333333333333KK..', '....KKK3334444KKK....', '.......KKKKKKK.......',
];
const LIT: Rows = [...HULL.slice(0, 3), 'K1HH11112HH22222HH23K', 'K2HY22222HY22222HY33K', ...HULL.slice(5)];
const PLATE: Rows = [
  ...HULL.slice(0, 3), 'KAaaaaaaaaaaaaaaaaaeK', 'KAaaaaaaaaaaaaaaaaeeK', '.KaaaaaaaaaaaaaaaeeK.', '..KK2222222222233KK..', ...HULL.slice(7),
];
const pressed = (rows: Rows): Rows => [...rows.slice(0, 7), '....KKKKKKKKKKKKK....'];
const HULL_FLAT = pressed(HULL);
const PLATE_FLAT = pressed(PLATE);

const BEAM: Rows = [
  '....LlllllllllllL....', '....LlllllllllllL....', '...LlllllllllllllL...', '...LlllllllllllllL...', '..LlllllllllllllllL..', '..LlllllllllllllllL..',
  '.LlllllllllllllllllL.', '.LlllllllllllllllllL.', ...Array<string>(7).fill('LlllllllllllllllllllL'), '.LLlllllllllllllllLL.',
];
const JETS: readonly Rows[] = [[], ['.LlllL.', '..LlL..'], ['.LlllL.', '.LlllL.', '..LLL..']];
const GLOW: Rows = ['HH', 'HH'];

/**
 * 按开了多少排，开和关共用：机身在第几行，玻璃罩露出几行，光有几行，小人在第几行，灯亮不亮，喷气。
 * 有玻璃罩时小人坐在里面，没有了就站在光里；-20 是看不见。
 */
const STEPS = [
  [12, 12, 0, 1, 0, 0], [13, 12, 0, 2, 0, 0], [10, 12, 0, 0, 1, 2], [5, 8, 0, 0, 1, 2], [-1, 2, 4, -20, 1, 0],
  [-1, 0, 8, -4, 1, 0], [-2, 0, 12, 1, 1, 0], [-2, 0, 16, 2, 1, 0], [-2, 0, 16, 5, 1, 0], [-2, 0, 16, 5, 1, 0],
];
const SUNK = [0, 4, 8, 12];
const DRAWN = [0, 5, 10, 20];
const INSET = [5, 3, 2, 1, 1];

/** 歪着时分成三段，一段高一格、一段低一格。从边上平的地方切开，轮廓才不断。 */
const cutAt = (lean: number) => (lean > 0 ? 8 : 7);
function third(c: Cells, i: number, cut: number, bottom: number) {
  if (i === 0) c.clip(-3, -4, cut, bottom);
  else if (i === 1) c.clip(cut, -4, cut + 6, bottom);
  else c.clip(cut + 6, -4, 24, bottom);
}

function slant(c: Cells, inks: Inks, rows: Rows, x: number, y: number, lean: number, cut: number, bottom: number) {
  if (lean) {
    for (let i = 0; i < 3; i += 1) {
      third(c, i, cut, bottom + (i - 1) * lean);
      c.grid(rows, inks, x, y + (i - 1) * lean);
    }
  } else {
    c.clip(-3, -4, 24, bottom);
    c.grid(rows, inks, x, y);
  }
  c.clip();
}

/** 玻璃罩上面几行窄一些，歪着时一行一行算，小人才不会露到外面。 */
const insetOf = (row: number) => (row < 0 ? 21 : (INSET[row] ?? 0));
function rider(c: Cells, f: BallFigure, x: number, y: number, top: number, lean: number, bottom: number) {
  if (lean) {
    for (let row = 0; row < FIGURE_SIDE; row += 1) {
      const down = y + row - top;
      c.clip(2 + insetOf(down + lean), -3, 19 - insetOf(down - lean), bottom);
      c.figure(f, x, y, row, row + 1);
    }
  } else {
    c.clip(2, -3, 19, bottom);
    c.figure(f, x, y);
  }
  c.clip();
}

function liftOf(p: BallPose): number {
  if (p.carry) return p.open > 0 ? 1 - p.carry : -p.carry;
  if (p.hop === 2) return -2;
  if (p.hop === 3 || p.land === 2) return -1;
  return (p.press || p.land === 1 || p.hop === 1) && p.open !== 1 ? 1 : 0;
}

export const UFO: BallLook = {
  id: 'ufo',
  name: { zh: '飞碟', en: 'Flying saucer' },
  side: 21,
  margin: 4,
  opening: [1, 2, 3, 4, 5, 7, 8, 9],
  closing: [6, 5, 3, 1, 0],
  hopping: [1, 2, 3],
  idling: [1, 2, 3, 2, 1],
  ms: { open: 60, close: 55, hop: 70, idle: 120 },
  draw(c, f, p) {
    const inks = { ...INKS, ...wornBy(f) };
    const fast = p.speed !== '';
    const [hullAt, dome, light, figureAt, lamps, jets] = STEPS[p.open];
    const seated = dome > 0 && !light;
    const flat = seated && (p.press || p.land === 1 || p.hop === 1 || p.open === 1);
    const up = liftOf(p);
    const hull = hullAt + up;
    const lean = p.carry ? p.lean : 0;
    if (seated) {
      const jet = JETS[p.carry ? 3 - p.carry : p.hop === 2 ? 1 : jets];
      jet.forEach((row, i) => c.row(row, inks, 7 + (i ? lean : 0), hull + 9 + i));
    } else {
      // 拎着走时，光的下半截和小人落在后面。
      for (let i = 0; i < light && hull + 7 + i < PARTS; i += 1) c.row(BEAM[i], inks, i > 5 ? lean : 0, hull + 7 + i);
      c.clip(-3, hull + 7, 24, PARTS);
      if (!p.hide && (p.open === 8 || (p.open === 9 && (p.press || p.land === 1)))) {
        // 落地时弯一下腿。
        c.figure(f, 2, 6, 0, 12);
        c.figure(f, 2, 5, 13);
      } else {
        c.figure(f, 2 + lean, figureAt + (p.carry ? -1 : up) - DRAWN[p.hide]);
      }
      c.clip();
    }
    if (dome) {
      slant(c, inks, GLASS, 2, hull - dome, lean, cutAt(-lean), hull + 1);
      if (seated) rider(c, f, 2 + lean, figureAt + up + SUNK[p.hide] + (p.carry === 2 ? 1 : 0), hull - dome, lean, hull + 1);
      slant(c, inks, RING, 2, hull - dome, lean, cutAt(-lean), hull + 1);
    }
    const plain = flat ? HULL_FLAT : lamps || p.carry || p.hop > 1 ? LIT : HULL;
    slant(c, inks, fast ? (flat ? PLATE_FLAT : PLATE) : plain, 0, hull, lean, cutAt(lean), 24);
    // 平时亮过去的灯。写着倍率时是一道光沿着机身走。
    if (p.idle && fast) c.row('111', inks, p.idle * 5 - 1, hull + 6);
    else if (p.idle) c.grid(GLOW, inks, p.idle * 7 - 5, hull + 3);
    if (!fast) return;
    for (let i = 0; i < 3; i += 1) {
      third(c, i, cutAt(lean), 24);
      c.text(p.speed, p.tick ? inks.P : inks.K, 4, hull + 1 + (i - 1) * lean);
    }
    c.clip();
  },
};
