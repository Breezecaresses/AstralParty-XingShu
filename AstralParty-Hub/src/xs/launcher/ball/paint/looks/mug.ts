import { inksOf, reversed, type Rows } from '../cells.ts';
import { COMMON, wornBy, type BallLook } from '../look.ts';

/** 一杯热可可。打开时奶油涌上来，把小人顶高。杯子是硬的，晃的是里面的可可。 */
const INKS = inksOf('AFFFFFF aEAEAF7 eB9BDDC n7A4326 NA8653C SFFF3D6 zF3D09A qFFC2DA', COMMON);

const RIM: Rows = ['...KKKKKKKKKKK...', '.KKAAAAAAAAAAAKK.', 'KAAnnnnnnnnnnnAAK', 'KAnnnnnnnnnnnnnAK'];
const CUP: Rows = [
  'KaaAAAAAAAAAAAAeKKKK.', 'KAaaaaaaaaaaaaaeKAAeK', 'KAaaaaaaaaaaaaaeKKKaK', 'KAaaaaaaaaaaaaaeK.KaK', 'KAaaaaaaaaaaaaeeKKKeK', '.KaeeeeeeeeeeeeKeeeK.', '..KKKKKKKKKKKKKKKKK..',
];
const BAND: Rows = ['1A1111111111123', '2A2222222222233', '333333333333334'];

/** 小人前面的可可，从第 11 行起：平时，涨高，晃到一边。 */
const CALM: Rows = ['.................', 'KAnNNnnnnnnnNNnAK', 'KAAAnnnnnnnnnAAeK'];
const HIGH: Rows = ['KAAnNNnnnnnNNnAAK', 'KAnnnnnnnnnnnnnAK', CALM[2]];
const SLOP_RIGHT: Rows = ['.........nnnNNnAK', 'KAeennNNnnnnnnnAK', 'KAAAeennnnnnnnAeK'];
const SLOP_LEFT: Rows = ['KAnNNnnn.........', 'KAnnnnnnnNNnneeAK', 'KAAnnnnnnnneeAAeK'];

/** 奶油，从冒出一点到满出来。 */
const OOZE: Rows = ['....SS....SSS....', 'KAnSSSSnnSSSSSnAK', 'KAAAzzznnnzzzAAeK'];
const SWELL: Rows = ['.KKKK......KKKKK.', 'KSSSSKKKKKKSSSSSK', 'KSSSSSSSSSSSSSSSK', 'KzzzzzzzzzzzzzzzK'];
const LAP: Rows = ['..KK........KKK..', '.KSSKK....KKSSSK.', 'KSSSSSKKKKSSSSSSK', 'KSSSSSSSSSSSSSSSK', 'KzSSSzzSSSSSzzSzK', 'KzzzzzzzzzzzzzzzK'];
const DOME: Rows = [...LAP.slice(0, 4), ...LAP.slice(3)];
const DOME_DRIP: Rows = [...LAP.slice(0, 4), LAP[3], LAP[4], 'KzzzzKKzzzzzKKzzK', 'KKKKK..KKKKK..KKK'];
const PUFFED: Rows = [...LAP.slice(0, 5), 'KzzzzKKzzzzzKKzzK', 'KKzzK..KzzzK..KzK', '..KK....KKK....K.'];
const LAP_LOW: Rows = [...SWELL.slice(0, 3), ...LAP.slice(4)];
const PUFFED_LOW: Rows = [...SWELL.slice(0, 3), LAP[4], ...PUFFED.slice(5)];
/** 哪一种，写着倍率时用哪一种，从第几行起。 */
const CREAMS = [OOZE, SWELL, LAP, DOME_DRIP, PUFFED];
const CREAMS_FAST = [OOZE, SWELL, LAP, DOME, LAP];
const CREAM_AT = [11, 10, 8, 7, 8];

const HEARTS: readonly Rows[] = [
  ['.K.', 'KPK', '.K.'],
  ['.K.K.', 'KPKPK', 'KPPpK', '.KpK.', '..K..'],
  ['.KK.KK.', 'KqPKPPK', 'KPPPPPK', '.KPPpK.', '..KpK..', '...K...'],
];
const SPILL_RIGHT: Rows = ['.N.', 'n..'];
const SPRAY_RIGHT: Rows = ['..N', 'N..', '...', '.n.'];
const SPILL_LEFT = reversed(SPILL_RIGHT);
const SPRAY_LEFT = reversed(SPRAY_RIGHT);
const STEAM: readonly Rows[] = [[], ['.w', 'W.'], ['.w', '.W', 'W.', 'W.'], ['w.', 'W.', '.W', '.w'], ['.w', 'w.']];
const STEAM_AT = [0, 7, 4, 2, 1];

/** 按开了多少排，开和关共用：小人在第几行，杯子抬高几格，哪一种奶油，上面和下面的心各是哪一颗、在哪。-1 是没有。 */
const STEPS = [
  [1, 0, -1, -1, 0, 0, -1, 0, 0], [3, 0, -1, -1, 0, 0, -1, 0, 0], [3, 1, 0, -1, 0, 0, -1, 0, 0], [2, 0, 0, -1, 0, 0, -1, 0, 0],
  [2, 0, 1, -1, 0, 0, -1, 0, 0], [1, 0, 1, -1, 0, 0, -1, 0, 0], [0, 0, 2, -1, 0, 0, -1, 0, 0], [0, 0, 2, 1, 15, -2, 0, 17, 7],
  [-1, 0, 3, 1, 15, 4, -1, 0, 0], [0, 0, 4, 2, 14, 0, 0, 17, 10], [0, 0, 4, 2, 14, 1, 1, 16, 9],
];
const SUNK = [0, 4, 8, 16];

export const MUG: BallLook = {
  id: 'mug',
  name: { zh: '马克杯', en: 'Mug' },
  side: 21,
  margin: 3,
  opening: [1, 2, 4, 6, 8, 9, 10],
  closing: [7, 5, 3, 0],
  hopping: [1, 2],
  idling: [1, 2, 3, 4, 0, 5, 5],
  ms: { open: 62, close: 60, hop: 75, idle: 140 },
  draw(c, f, p) {
    const inks = { ...INKS, ...wornBy(f) };
    const fast = p.speed !== '';
    const down = p.press || p.land === 1;
    const [figureAt, lifted, cream, upper, upperX, upperY, lower, lowerX, lowerY] = STEPS[p.open];
    const y = p.carry ? -2 : p.land === 2 ? -1 : -lifted;
    let sits = figureAt + y + SUNK[p.hide];
    if (down) sits += 2;
    if (p.hop === 1 || p.idle === 5 || p.carry === 2) sits += 1;
    if (p.hop === 2 || p.land === 2) sits -= 1;

    if (p.idle > 0 && p.idle < 5) c.grid(STEAM[p.idle], inks, 17, STEAM_AT[p.idle]);
    c.grid(RIM, inks, 0, 9 + y);
    c.figure(f, p.lean, sits, 0, 12 + y - sits);
    // 拎着走时可可落在后面，停在手里时两边晃。
    const slop = p.carry ? p.lean || (p.carry === 1 ? 1 : -1) : 0;
    const rises = down || p.hop === 1 || p.hide || p.open === 1;
    c.grid(slop > 0 ? SLOP_RIGHT : slop < 0 ? SLOP_LEFT : rises ? HIGH : CALM, inks, 0, 11 + y);
    c.grid(CUP, inks, 0, 14 + y);
    if (cream >= 0) {
      const rows = (fast ? CREAMS_FAST : CREAMS)[cream];
      if (down && CREAM_AT[cream] === 8) c.grid(rows === LAP ? LAP_LOW : PUFFED_LOW, inks, 0, 9 + y);
      else c.grid(rows, inks, 0, CREAM_AT[cream] + y);
    }
    if (lower >= 0) c.grid(HEARTS[lower], inks, lowerX, lowerY + y);
    if (!fast) c.grid(BAND, inks, 1, 15 + y);
    if (cream < 0 && (p.land || p.carry === 2)) {
      // 溅出来几滴：刚放下时挨着杯口，之后飞得高一些。
      const near = p.land === 1;
      const at = (near ? 7 : 4) + y;
      if (p.land || p.lean > 0) c.grid(near ? SPILL_RIGHT : SPRAY_RIGHT, inks, 17, at);
      if (p.land || p.lean < 0) c.grid(near ? SPILL_LEFT : SPRAY_LEFT, inks, -3, at);
    }
    if (fast) c.text(p.speed, p.tick ? inks.P : inks.K, 2, 14 + y);
    if (upper >= 0) c.grid(HEARTS[upper], inks, upperX, upperY + y);
  },
};
