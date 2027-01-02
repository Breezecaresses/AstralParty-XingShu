import { inksOf, type Cells, type Inks, type Rows } from '../cells.ts';
import { COMMON, DOWN, wornBy, type BallLook } from '../look.ts';

/** 写着今日菜单的小黑板。打开时小人把它翻过来顶在头上，黄色那面朝外。 */
const INKS = inksOf('CFCE3B4 cEAB76F bC4884B g173B33 G235246 AFFFFFF tFFE27A', COMMON);
const GOLD = { g: COMMON.y, G: COMMON.Y };

const BOARD: Rows = [
  '.KKKKKKKKKKKKKKKKKKK.', 'KCCCCCCCCCCCCCCCCCCcK', 'KCgggggggggggggggggbK', 'KCGGGGGGGGGGGGGGGGGbK', 'KcGGGGGGGGGGGGGGGGGbK', 'KcGGGGGGGGGGGGGGGGGbK',
  'KcGGGGGGGGGGGGGGGGGbK', 'KcbbbbbbbbbbbbbbbbbbK', '.KKKKKKKKKKKKKKKKKKK.',
];
const FLAT: Rows = BOARD.filter((_, i) => i !== 7);
/** 翻过来：上边先往后倒，只剩一条边，再露出另一面。写着倍率时不会扁成一条边。 */
const AWAY: Rows = ['..KKKKKKKKKKKKKKKKK..', '.KCCCCCCCCCCCCCCCCcK.', '.KcGG1GAAAAAAAAGGGbK.', 'KcGGGGGGGGGGGGGGGGGbK', 'KcGGG2GAAAAAAGGGGGGbK', '.KKKKKKKKKKKKKKKKKKK.'];
const EDGE: Rows = [BOARD[0], BOARD[1], BOARD[8]];
const OVER: Rows = [BOARD[0], BOARD[1], 'KCggggggKgggKggggggbK', '.KCGGGGGGKKKGGGGGGbK.', '.KcGGGGGKGGGKGGGGGbK.', '..KKKKKKKKKKKKKKKKK..'];
const AWAY_FAST: Rows = [AWAY[0], '.KCgggggggggggggggbK.', '.KCGGGGGGGGGGGGGGGbK.', ...BOARD.slice(3, 6), BOARD[0]];
const OVER_FAST: Rows = [...BOARD.slice(0, 5), '.KcGGGGGGGGGGGGGGGbK.', '.KcGGGGGGGGGGGGGGGbK.', '.KcbbbbbbbbbbbbbbbbK.', OVER[5]];
const BOARDS = [BOARD, FLAT, AWAY, EDGE, OVER, AWAY_FAST, OVER_FAST];

/** 板上写的字。最后一行写着写着会变长。 */
const MENU: Rows = ['1.AAAAAAAA..', '2.AAAAAA....'];
const LAST: Rows = ['1.AAAAAAA...', '1.AAAAAAAA..', '1.AAAAAAAAA.', '1.AAAAAAAAA.'];
const CROSS: Rows = ['K...K', '.K.K.', '..K..', '.K.K.', 'K...K'];
const LEG: Rows = ['KcK', 'KbK', 'KKK'];

/** 按开了多少排，开和关共用：小人在第几行，弯不弯腿；板在第几行、哪一种、是不是黄色那面；后三个是写着倍率时的。 */
const STEPS = [
  [0, 0, 12, 0, 0, 12, 0, 0], [-1, 0, 12, 0, 0, 12, 0, 0], [3, 0, 13, 1, 0, 13, 1, 0], [5, 1, 11, 2, 0, 11, 5, 0], [5, 1, 6, 3, 0, 5, 6, 1],
  [5, 1, 3, 4, 1, 3, 6, 1], [5, 0, 0, 4, 1, -1, 6, 1], [4, 0, -3, 0, 1, -3, 0, 1], [5, 1, -1, 0, 1, -1, 0, 1], [5, 0, -2, 0, 1, -2, 0, 1],
];
/** 换小人时板落下来几格。 */
const LOWERED = [0, 6, 11, 14];

/** 左中右三段，正好不切开数字。 */
function third(c: Cells, i: number, across: number) {
  if (i === 0) c.clip(-3, -4, 7 + across, 24);
  else if (i === 1) c.clip(7 + across, -4, 14 + across, 24);
  else c.clip(14 + across, -4, 24, 24);
}

function write(c: Cells, inks: Inks, idle: number, x: number, y: number) {
  c.row(MENU[0], inks, x, y);
  c.row(MENU[1], inks, x, y + 2);
  c.row(LAST[idle], inks, x, y + 4);
}

export const SIGN: BallLook = {
  id: 'sign',
  name: { zh: '小黑板', en: 'Blackboard' },
  side: 21,
  margin: 4,
  opening: [2, 3, 4, 6, 7, 8, 9],
  closing: [5, 3, 2, 1, 0],
  hopping: [1, 2, 2],
  idling: [1, 2, 3, 3, 3, 2, 1],
  ms: { open: 62, close: 55, hop: 75, idle: 120 },
  draw(c, f, p) {
    const inks = { ...INKS, ...wornBy(f) };
    const fast = p.speed !== '';
    const step = STEPS[p.open];
    const under = p.open > 2;
    const down = p.press || p.land === 1;
    let [sits, bent, board, kind, gold] = step;
    if (fast) [board, kind, gold] = step.slice(5);
    let up = p.land === 2 ? -1 : 0;
    if (p.carry) up = p.open === 7 ? 0 : p.open > 0 ? 1 - p.carry : -p.carry;
    board += up;
    if (under) {
      // 站在板下面：按下去弯一下腿；换小人时板落下来挡住。
      sits += p.carry ? -1 : up;
      if (down && !bent) {
        board += 1;
        bent = 1;
      }
      board = Math.min(12, board + LOWERED[p.hide]);
      if (p.hide === 2) bent = 1;
    } else {
      // 站在板后面。
      if (down && !kind) {
        kind = 1;
        board = 13;
      }
      sits += DOWN[p.hide] + (p.carry ? p.carry - 3 : up);
      if (p.idle === 1 || p.idle === 2) sits += 1;
      if (down) sits += 1;
      if (p.hop) sits += p.hop === 1 ? 2 : -2;
    }

    // 拎着走时板一头高一头低，两条腿来回晃。
    const lean = p.carry ? p.lean : 0;
    const across = under ? lean : 0;
    if (!under) c.clip(-3, -3, 24, board + 2);
    if (p.hide !== 3 && bent) {
      c.figure(f, 2, sits + 1, 0, 12);
      c.figure(f, 2, sits, 13);
    } else if (p.hide !== 3) {
      c.figure(f, under ? 2 : 2 + lean, sits);
    }
    c.clip();
    if (p.carry && !under) {
      const swing = p.carry === 1 ? -1 : 1;
      c.grid(LEG, inks, 3 + swing, board + 9 - lean);
      c.grid(LEG, inks, 15 + swing, board + 9 + lean);
    }

    for (let i = 0; i < 3; i += 1) {
      const y = board + (i - 1) * lean;
      third(c, i, across);
      c.grid(BOARDS[kind], gold ? { ...inks, ...GOLD } : inks, across, y);
      if (kind > 1 || fast) continue;
      if (gold) c.grid(CROSS, inks, 8 + across, y + 2);
      else write(c, inks, p.idle, 5, y + 2);
    }
    if (fast) {
      const [lit, usual] = gold ? [inks.P, inks.K] : [inks.W, inks.t];
      for (let i = 0; i < 3; i += 1) {
        third(c, i, across);
        c.text(p.speed, p.tick ? lit : usual, 4 + across, board + (i - 1) * lean + (kind === 5 ? 1 : 2));
      }
    }
    c.clip();
  },
};
