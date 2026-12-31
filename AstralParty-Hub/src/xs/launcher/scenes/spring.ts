import { confetti, ground, INKS, lantern, mark, packet, steam, stick, toss } from './props.ts';
import type { Scene } from './scene.ts';
import { EDGE, type Stage } from './stage.ts';

/** 一串小鞭炮，从下往上还剩几个。 */
function crackers(stage: Stage, x: number, y: number, left: number, beat: number) {
  stage.box(x + 2, y, 1, left * 2 + 1, INKS.y);
  for (let i = 0; i < left; i += 1) {
    const side = x + (i % 2 ? 3 : -1);
    stage.box(side, y + 1 + i * 2, 3, 1, INKS.r);
    stage.box(side, y + 2 + i * 2, 3, 1, INKS.R);
    stage.dot(side + (i % 2 ? 2 : 0), y + 1 + i * 2, INKS.y);
  }
  if (left > 0) {
    const end = y + left * 2 + 2;
    for (const [along, down] of beat % 2 ? [[0, 0], [4, 1], [2, 2]] : [[1, 1], [3, 0], [2, 2]]) stage.dot(x + along, end + down, along === 2 ? INKS.w : INKS.y);
  }
}

/** 爆竹呱呱把气氛炒热了，舞狮嘎呜就认真起来，跳起来叼红包。 */
const lion: Scene = {
  id: 'lion',
  name: { zh: '爆竹呱呱炒热气氛，舞狮嘎呜认真起来了', en: 'Cracker Croaks warm up, and Lion Gawu gets serious' },
  season: 'spring',
  beats: 20,
  still: 13,
  draw(stage, beat, poke) {
    ground(stage, INKS.r, INKS.R);
    lantern(stage, 2, 3, beat % 4 < 2 ? 0 : 1);
    lantern(stage, 49, 3, beat % 4 < 2 ? 0 : 1);
    const wild = beat >= 8 || poke !== undefined;
    const left = beat % 4 === 1 ? 10 : 12;
    const right = beat % 4 === 3 ? 10 : 12;
    if (poke !== undefined && poke < 7) {
      // 凑到一起就合体。
      stage.figure(1054, 1, 12 - (poke % 2));
      stage.figure(1054, 43, 11 + (poke % 2), { flip: true });
    } else {
      stage.figure(1016, 1, wild ? left : beat % 8 < 4 ? 11 : 12);
      stage.figure(1016, 43, wild ? right : beat % 8 < 4 ? 12 : 11, { flip: true });
    }
    const up = poke !== undefined ? [2, 6, 9, 9, 6, 3, 1, 0][poke] : beat < 10 ? 0 : [2, 6, 9, 9, 6, 3, 0, 0, 1, 0][beat - 10];
    const got = poke !== undefined ? poke >= 3 : beat >= 13;
    const sway = wild ? 0 : beat % 8 < 4 ? 0 : 1;
    stage.box(26, 0, 9, 1, INKS.b);
    if (!got) {
      stage.box(30, 1, 1, 1, INKS.y);
      packet(stage, 27, 1);
    }
    stage.figure(1013, 22 + sway, 12 - up);
    if (got) packet(stage, 27 + sway, 21 - up);
    if (up > 2) stage.box(25, 27, 11, 1, INKS.R);
    if (wild) {
      const step = poke ?? beat - 13;
      confetti(stage, 14, 12, step);
      confetti(stage, 45, 12, step, 'cypowr');
    } else if (beat % 4 < 2) for (const [x, y] of [[17, 11], [20, 9], [41, 10], [39, 8]]) stage.dot(x, y, beat % 2 ? INKS.y : INKS.o);
  },
};

/** “大吉”两个字，各 9×9 格，一行一行写出来。 */
const WORDS = [
  ['....x....', '....x....', 'xxxxxxxxx', '....x....', '....x....', '...x.x...', '..x...x..', '.x.....x.', 'x.......x'],
  ['....x....', 'xxxxxxxxx', '....x....', '.xxxxxxx.', '.........', '.xxxxxxx.', '.x.....x.', '.x.....x.', '.xxxxxxx.'],
];

/** 姬梦朝戴着兔耳朵挥大笔写对联，姐姐姬梦枫怕被抓去换装，端着茶开溜。 */
const couplet: Scene = {
  id: 'couplet',
  name: { zh: '姬梦朝写超大对联，姬梦枫端着茶想溜', en: 'Zhao writes a giant couplet while Fen slips away' },
  season: 'spring',
  beats: 24,
  still: 15,
  draw(stage, beat, poke) {
    ground(stage, '#c9a27a', '#8e6a48');
    // 红纸。
    stage.box(21, 1, 17, 26, EDGE);
    stage.box(22, 2, 15, 24, INKS.r);
    stage.box(22, 2, 15, 1, INKS.y);
    stage.box(22, 25, 15, 1, INKS.y);
    const done = Math.min(18, Math.max(0, beat - 1) * 1.3);
    WORDS.forEach((word, part) => word.forEach((row, down) => {
      if (part * 9 + down < done) [...row].forEach((on, along) => { if (on === 'x') stage.dot(25 + along, 4 + part * 11 + down, EDGE); });
    }));
    // 蘸着墨的大笔。
    const writing = beat > 0 && done < 18;
    const at = Math.floor(done);
    const tip = writing ? 4 + (at < 9 ? at : at + 2) : 24;
    const hop = writing ? beat % 2 : 0;
    const x = writing ? 18 + (beat % 3) * 2 : 18;
    stage.figure(123, 1, 12 - hop);
    // 兔耳朵。
    const ear = beat % 6 < 3 ? 0 : 1;
    stage.art(4 + ear, 6 - hop, ['.#.....#.', '#w#...#w#', '#P#...#P#', '#P#...#P#', '#P#...#P#', '#w#...#w#'], INKS);
    stick(stage, writing ? 15 : 18, writing ? 22 : 6, x, writing ? tip : 22, INKS.n);
    stage.art(x - 1, tip - 1, ['.###.', '#ll##', '#kkk#', '.#k#.', '..#..'], INKS);
    // 姐姐。
    const caught = poke !== undefined;
    const away = caught ? 0 : beat < 12 ? 0 : beat < 20 ? Math.min(6, beat - 12) : Math.max(0, 23 - beat) * 2;
    const back = beat >= 20 && !caught;
    const y = 12 - (away && beat % 2 ? 1 : 0) - (caught && poke < 2 ? 2 : 0);
    stage.figure(113, 40 + away, y, { flip: back });
    if (!caught) {
      stage.art(38 + away, y + 9, ['#####', '#ttt#', '.###.'], INKS);
      if (away === 0) steam(stage, 40, y + 8, beat);
    } else {
      stage.art(43, y - 6, ['.#.....#.', '#w#...#w#', '#P#...#P#', '#P#...#P#', '#P#...#P#', '#w#...#w#'], INKS);
      if (poke < 6) mark(stage, 56, 3, '!');
    }
  },
};

/** 过年大扫除，茉莉又把璐璐当成有害垃圾，璐璐顶开盖子抗议。 */
const sweep: Scene = {
  id: 'sweep',
  name: { zh: '茉莉大扫除，又把璐璐当成有害垃圾', en: 'Jasmine tidies up, and Lulu lands in the bin again' },
  season: 'spring',
  beats: 16,
  still: 5,
  draw(stage, beat, poke) {
    ground(stage, '#7ec8a0', '#4c8f6b');
    // 门上的福。
    stage.art(22, 0, ['......#......', '.....#r#.....', '....#rrr#....', '...#rrYrr#...', '..#rYYYYYr#..', '.#rrrYYYrrr#.', '..#rYrYrYr#..', '...#rrYrr#...', '....#rrr#....', '.....#r#.....', '......#......'], INKS);
    const out = poke !== undefined;
    const peek = out ? [10, 5, 2, 1, 1, 3, 7, 12][poke] : beat < 2 ? 15 : beat < 4 ? 11 : beat < 10 ? 6 - (beat % 2) : beat < 11 ? 10 : 15;
    if (peek < 15) stage.figure(112, 40 + (!out && beat >= 4 && beat < 10 ? (beat % 4 < 2 ? 0 : 1) : 0), peek);
    // 垃圾桶。
    stage.box(39, 16, 18, 12, EDGE);
    stage.box(40, 17, 16, 11, INKS.r);
    stage.box(40, 17, 16, 1, INKS.P);
    for (const x of [43, 52]) stage.box(x, 19, 1, 8, INKS.R);
    stage.art(45, 19, ['..w..w', '.w.ww.', 'wwwwww', '.wwww.', 'w.ww.w', '.w..w.'], { w: INKS.w });
    // 盖子。
    const lid = peek < 15 ? Math.max(0, peek - 3) : 13;
    if (out && poke > 0 && poke < 7) stage.art(54, 9 + poke, ['####', '#mm#', '#ll#', '#mm#', '####'], INKS);
    else {
      stage.box(38, lid, 20, 3, EDGE);
      stage.box(39, lid + 1, 18, 1, INKS.m);
      stage.box(46, lid - 1, 4, 1, EDGE);
    }
    if (!out && beat >= 4 && beat < 10) mark(stage, 36, 4 + (beat % 2), '!');
    // 茉莉和扫帚。
    const push = !out && beat >= 10 && beat < 13;
    const step = push ? 8 : !out && beat >= 13 ? 8 - (beat - 12) * 2 : 0;
    stage.figure(117, 3 + step, out ? 12 - (poke % 2) : beat % 4 < 2 ? 12 : 13);
    if (out) {
      stage.art(19, 13 + (poke % 2), ['..#..', '.#y#.', '#yYy#', '#yYy#', '#####', '..#..'], INKS);
      mark(stage, 16, 5 - (poke % 2), '♪');
    } else if (push) {
      stick(stage, 26, 20, 36, 13, INKS.n);
      stage.art(34, 10, ['####.', '#yOy#', '#OyO#', '.####'], INKS);
    } else {
      const wipe = beat % 4 < 2 ? 0 : 3;
      stick(stage, 19 + step, 12, 22 + step + wipe, 22, INKS.n);
      stage.art(20 + step + wipe, 22, ['.#####.', '#yOyOy#', '#OyOyO#', '#y#y#y#', '.#.#.#.'], INKS);
      if (beat < 10) for (const [x, y] of [[30, 25], [32, 23], [29, 22]]) stage.dot(x + wipe, y, INKS.l);
    }
  },
};

/** 爆竹呱呱放鞭炮，客串消防员的蟹布罗提着水桶紧紧盯着。 */
const firewatch: Scene = {
  id: 'firewatch',
  name: { zh: '爆竹呱呱放鞭炮，蟹布罗提着水桶盯着', en: 'Firecrackers, with a bucket of water standing by' },
  season: 'spring',
  beats: 20,
  still: 6,
  draw(stage, beat, poke) {
    ground(stage, '#8a829e', '#5e5870');
    // 挑着鞭炮的竹竿。
    stick(stage, 15, 18, 25, 2, INKS.g);
    const wet = poke !== undefined && poke >= 3;
    const left = poke !== undefined ? 6 : Math.max(0, 8 - Math.floor(beat / 2));
    if (wet) {
      stage.box(26, 3, 1, 13, INKS.y);
      for (let i = 0; i < 6; i += 1) stage.box(23 + (i % 2 ? 4 : 0), 4 + i * 2, 3, 2, i % 3 ? INKS.k : INKS.m);
    } else crackers(stage, 24, 3, left, beat);
    if (left > 0 && !wet) confetti(stage, 26, 9 + left * 2, beat % 4, 'yoryYo');
    stage.figure(1016, 1, !wet && left && beat % 2 ? 11 : 12);
    const ready = !left || (beat >= 7 && beat <= 10);
    const tip = poke !== undefined && poke < 5;
    stage.figure(1028, 41, tip && poke < 3 ? 10 : ready ? 11 : beat % 4 < 2 ? 12 : 13, { flip: true });
    const [x, y] = tip ? [34, 10] : beat >= 7 && beat <= 10 ? [35, 15] : [35, 20];
    if (tip) stage.art(x, y, ['######..', '#uccc##.', '#ucccm##', '#ucccm##', '#uccc##.', '######..'], INKS);
    else stage.art(x, y, ['.#....#.', '#cccccc#', '#mlmlmm#', '#mlmlmm#', '.#mlmm#.', '..####..'], INKS);
    if (poke !== undefined && poke >= 1 && poke < 6) {
      for (let i = 0; i < 9; i += 1) {
        const [along, down] = toss([33, 12], [18 + (i % 3) * 4, 26], Math.min(1, Math.max(0, (poke - (i % 4) * 0.5) / 4)), 3);
        stage.box(along, down + (i % 2), 2, 1, i % 2 ? INKS.c : INKS.s);
      }
    }
    if (wet) {
      for (const [a, b] of [[4, 11], [9, 9], [13, 12]]) stage.dot(a, b + (poke % 2), INKS.c);
      mark(stage, 5, 6, '…');
    }
    if (poke === undefined && !left && beat > 16) mark(stage, 47, 5, '…');
  },
};

export const SPRING: readonly Scene[] = [lion, couplet, sweep, firewatch];
