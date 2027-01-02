import { inksOf, type Rows } from '../cells.ts';
import { DOWN, type BallLook } from '../look.ts';

/** 小黄鸭。打开时伸长脖子叫两声，拎起来会蹬脚。 */
const INKS = inksOf('K0E0B15 WFFFFFF HFFF3AE YFFDB4D yFFBE2B oE8901C b9A4A0E RFF8B3D rDB4F1B pB01858 qFF9EB0');

const HEAD: Rows = ['...KKKK..', '..KWHYYK.', '.KHYYKYYK', '.KYYYKYYK', 'KRRRYYYyK', 'KrrrYqYyK', '.KKKYYyoK'];
const WINK: Rows = ['...KKKK..', '..KWHYYK.', '.KHYYYYYK', '.KYYKKKYK', 'KRRRYYYyK', 'KrrrYqYyK', '.KKKYYyoK'];
const QUACK: Rows = ['...KKKK..', '..KWHYYK.', '.KHYYKYYK', 'KRRYKYKYK', 'KrRRYYYyK', '.KppYqYyK', 'KRRRYYyoK', '.KKKYYyoK'];
const NECK = '..KYYYyoK';
const BODY: Rows = [
  '...................KK', '..KYYYyobbbbbbbbbbKYK', '.KHYYYYYHHHHHHHHHYYYK', 'KHYYYYYYYYYYYYYYYYYyK', 'KHYYYYYYYYYYYYYYYYYyK',
  'KYYYYYYYYYYYYYYYYYyyK', 'KYYYYYYYYYYYYYYYYYyoK', 'KyyyYYYYYYYYYYYyyyyoK', '.KoyyyyyyyyyyyyyyooK.', '..KKKKKKKKKKKKKKKKK..',
];
const FLAT: Rows = BODY.filter((_, i) => i !== 5);
const WING: Rows = ['.oooooooo.', 'oHHYYYYYyo', 'oYYYYYyyo.', '.oYyyyoo..', '..oooo....'];
const WING_HALF: Rows = ['....KKK', '..KKHHK', '.KHYYYK', 'KHYYYoK', 'KYYYoK.', '.KKKK..'];
const WING_UP: Rows = ['...KK.', '..KHHK', '.KHYYK', '.KYYYK', '.KYYK.', 'KHYYYK', 'KYYYoK', 'KYYoK.', '.KKK..'];
const FOOT: Rows = ['..KRK', '..KRK', 'KRRrK', '.KKKK'];

/** 打开的每一步：头在第几行，脖子多长，张不张嘴，小人在第几行，翅膀抬多高。先压低，再伸长，然后叫两声。 */
const STEPS = [[5, 0, 0, 1, 0], [7, 0, 0, 2, 0], [3, 2, 0, 1, 1], [1, 4, 0, -1, 2], [2, 2, 1, 0, 2], [2, 3, 0, 0, 1], [2, 2, 1, 0, 2]];

export const DUCK: BallLook = {
  id: 'duck',
  name: { zh: '小黄鸭', en: 'Rubber duck' },
  side: 21,
  margin: 3,
  opening: [1, 2, 3, 4, 5, 6],
  closing: [2, 1, 0],
  hopping: [1, 2],
  idling: [1, 0, 1, 0, 0, 2, 0, 2],
  ms: { open: 65, close: 65, hop: 75, idle: 110 },
  draw(c, f, p) {
    const fast = p.speed !== '';
    const [headAt, neck, quacks, figureAt, wingAt] = STEPS[p.open];
    const flat = p.press || p.land === 1 || p.hop === 1 || p.open === 1;
    const up = p.land === 2 || p.hop === 2 || p.carry ? -1 : 0;
    const low = p.open >= 3 && !fast ? 1 : 0;
    if (p.carry) {
      c.grid(FOOT, INKS, 5, p.carry === 1 ? 20 : 19);
      c.grid(FOOT, INKS, 12, p.carry === 1 ? 19 : 20);
    }
    const body = 11 + up;
    const squash = flat && p.open !== 1 ? 1 : 0;
    const sits = figureAt + up * 2 + squash + DOWN[p.hide];
    if (p.hide < 3) {
      // 往后歪时，尾巴外面只看得见头发。
      c.clip(-3, -3, 24, p.lean > 0 ? 8 : body + 3);
      c.figure(f, 5 + p.lean, sits);
      if (p.lean > 0) {
        c.clip(-3, 8, 21, body + 3);
        c.figure(f, 5 + p.lean, sits);
      }
      c.clip();
    }

    const lower = flat || low ? 1 : 0;
    c.grid(lower ? FLAT : BODY, INKS, 0, body + lower);
    const head = headAt + up + squash;
    const face = quacks ? QUACK : p.idle === 1 ? WINK : HEAD;
    for (let i = 0; i <= neck; i += 1) c.row(NECK, INKS, 0, head + face.length + i);
    c.grid(face, INKS, Math.min(0, p.lean), head);

    const wing = p.carry || wingAt;
    if (wing === 2) c.grid(WING_UP, INKS, 15, 4 + low + up);
    else if (wing === 1) c.grid(WING_HALF, INKS, 14, 8 + low + up);
    if (fast) c.text(p.speed, p.tick ? INKS.W : INKS.K, 5, 14 + up);
    else if (!wing) c.grid(WING, INKS, 8, 14 + lower + up - (p.idle === 2 ? 1 : 0));
  },
};
