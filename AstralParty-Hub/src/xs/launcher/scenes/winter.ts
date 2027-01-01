import { coin, confetti, cup, digits, ground, INKS, mark, parcel, snowfall, steam, stick, toss } from './props.ts';
import type { Scene } from './scene.ts';
import { EDGE, type Stage } from './stage.ts';

/** 雅央在游戏里的样子，和她本人。 */
const GAWU = 1003;
const MASAO = 1011;

/** 照闭上眼睛。 */
const TERU_ASLEEP = { '5,7': '#ffe3e1', '9,7': '#ffe3e1', '5,8': '#c9585a', '9,8': '#c9585a' };

function kotatsu(stage: Stage, x: number) {
  const wide = 34;
  for (let y = 18; y < 28; y += 1) {
    const out = Math.max(0, 2 - (y - 18));
    for (let at = x + out; at < x + wide - out; at += 1) {
      const edge = at === x + out || at === x + wide - out - 1;
      const dotted = (at + y) % 6 === 0 && (at - y) % 6 === 0;
      stage.dot(at, y, edge ? EDGE : y === 26 ? INKS.Y : y === 27 ? INKS.R : dotted ? INKS.Y : INKS.r);
    }
  }
  stage.box(x, 14, wide, 4, EDGE);
  stage.box(x, 15, wide, 1, INKS.n);
  stage.box(x, 16, wide, 1, INKS.b);
  stage.dot(x - 1, 15, EDGE);
  stage.dot(x - 1, 16, EDGE);
  stage.dot(x + wide, 15, EDGE);
  stage.dot(x + wide, 16, EDGE);
}

/** 照从神社溜出来躲在被炉里打盹，美咲找过来，她就往下缩。 */
const teru: Scene = {
  id: 'teru',
  name: { zh: '照溜出神社，躲在被炉里打盹', en: 'Teru slips away from the shrine to nap at the kotatsu' },
  season: 'winter',
  beats: 28,
  still: 4,
  draw(stage, beat, poke) {
    ground(stage, '#9fb26b', '#6f8246');
    const seek = beat - 14;
    const hidden = seek >= 1 && seek <= 11;
    const up = poke !== undefined && poke < 6 && !hidden;
    const y = hidden ? 9 : up ? (poke % 2 ? -1 : 0) : beat % 6 < 3 ? 1 : 2;
    stage.figure(124, 14, y, { rows: 14 - y, swap: up ? undefined : TERU_ASLEEP });
    kotatsu(stage, 6);
    const hop = up && poke < 2 ? 2 : 0;
    stage.art(8, 7 - hop, ['...#g#...', '..#oOo#..', '..#ooo#..'], INKS);
    stage.art(7, 10, ['.##g#.##g#.', '#oOo##oOo#.', '#ooo##ooo#.', '.###..###..'], INKS);
    cup(stage, 32, 10);
    steam(stage, 34, 8, beat);
    if (up) mark(stage, 31, 1, '!');
    else if (!hidden && beat % 14 > 3) {
      mark(stage, 30, 5 - (beat % 2), 'z');
      if (beat % 14 > 6) mark(stage, 35, beat % 2, 'Z');
    }
    if (seek >= 0 && seek < 13) {
      const x = seek < 3 ? 60 - seek * 5 : seek > 9 ? 44 + (seek - 9) * 5 : 44;
      stage.figure(115, x, 12 - (seek < 4 || seek > 9 ? seek % 2 : 0), { flip: seek > 5 });
      if (seek > 3 && seek < 9) mark(stage, 50, 5, '?');
    }
  },
};

/** 米米打工捣年糕，急救兔兔负责翻面。 */
const mochi: Scene = {
  id: 'mochi',
  name: { zh: '米米打工捣年糕，急救兔兔帮忙翻面', en: 'Mimi pounds rice cakes, and the bunny turns them' },
  season: 'winter',
  beats: 16,
  still: 2,
  draw(stage, beat, poke) {
    ground(stage, '#c9a27a', '#8e6a48');
    const stuck = poke !== undefined && poke < 6;
    // 捣三下，歇一口气，兔兔趁这时候洒点水。
    const rest = beat >= 12 && !stuck;
    const at = rest ? 0 : beat % 4;
    const down = !stuck && at === 2;
    stage.figure(108, 8 + (down ? 1 : 0), stuck && poke % 2 ? 11 : at === 1 && !stuck ? 11 : 12);
    stage.figure(1075, 40, rest ? 12 - (beat % 2) * 2 : at === 0 && !stuck ? 13 : 12, { flip: true });
    stage.art(25, 18, ['.##########.', '#nnnnnnnnnn#', '#bbbbbbbbbb#', '#bBbbbbbbBb#', '.#bbbbbbbb#.', '..#bbbbbb#..', '..#bBbbBb#..', '.#bbbbbbbb#.', '#bbbbbbbbbb#', '############'], INKS);
    const head = stuck ? 5 + (poke % 2) : down ? 10 : at === 1 ? 2 : 4;
    // 粘住了：年糕被槌子拉得老高。
    if (stuck) {
      for (let y = head + 5; y < 18; y += 1) {
        const half = y > 15 ? 4 : y > 13 ? 3 : 2;
        stage.box(30 - half, y, half * 2 + 1, 1, INKS.w);
        stage.dot(29 - half, y, EDGE);
        stage.dot(31 + half, y, EDGE);
      }
    } else if (down) stage.art(26, 16, ['.########.', '#wwwwssww#'], INKS);
    else stage.art(26, 14, ['...####...', '.##wwww##.', '#wwwwwwww#', '#wwwwssww#'], INKS);
    stick(stage, 21, down ? 17 : 15, 27, head + 2, INKS.n);
    stage.art(26, head, ['.#######.', '#nnnnnnn#', '#bbbbbbb#', '#bbbbbbb#', '.#######.'], INKS);
    if (down) for (const [x, y] of [[22, 12], [24, 9], [37, 12], [39, 9]]) stage.dot(x, y, INKS.w);
    if (at === 3 && !stuck) stage.art(37, 13, ['.##', '#ww', '.##'], INKS);
    if (rest) {
      stage.box(5, 8 + (beat - 12), 1, 2, INKS.c);
      for (let i = 0; i < 3; i += 1) stage.behind(33 + i * 2, 9 + ((beat + i * 2) % 5), INKS.c);
    }
    if (stuck) mark(stage, 14, 5, '!');
  },
};

/** 赛克斯没有冷热的感觉，雪在头上越积越厚也不管，抖一下继续堆。 */
const snowman: Scene = {
  id: 'snowman',
  name: { zh: '赛克斯堆雪人，头上积了雪也不觉得冷', en: 'Building a snowman, too busy to notice the snow piling up' },
  season: 'winter',
  beats: 16,
  still: 10,
  draw(stage, beat, poke) {
    stage.box(2, 28, 56, 2, INKS.s);
    for (let x = 2; x < 58; x += 1) if ((x * 7) % 5 < 2) stage.dot(x, 29, INKS.S);
    const shaking = beat >= 14 || (poke !== undefined && poke < 4);
    const lean = shaking ? (beat % 2 ? 1 : -1) : 0;
    const y = beat % 8 < 4 ? 12 : 13;
    stage.figure(129, 12 + lean, y);
    const deep = shaking ? 0 : Math.min(3, 1 + Math.floor(beat / 4));
    for (let up = 0; up < deep; up += 1) stage.box(16 + up, y - up, 9 - up * 2, 1, up === deep - 1 ? INKS.w : INKS.s);
    if (shaking) for (const [x, at] of [[10, 10], [13, 7], [18, 5], [24, 6], [29, 9], [31, 12]]) stage.dot(x + lean, at, INKS.w);
    const jump = poke !== undefined && poke < 5 ? [2, 4, 4, 2, 1][poke] : 0;
    stage.art(33, 19, ['.#rrrrrrrrr#.', '#wwwwwwwrrww#', '#wwwwkwwRrww#', '#wwwwwwwwwww#', '#swwwkwwwwww#', '#sswwwwwwwss#', '.#sssswwsss#.', '..#########..'], INKS);
    stage.art(33, 10 - jump, ['...c.....c...', '..#c#...#c#..', '..#c#####c#..', '.#wwwwwwwww#.', '#wwwwwwwwwww#', '#wwkwwwwwkww#', '#wwkwwowwkww#', '#swwwwooowws#', '.#swwwwwwws#.'], INKS);
    stick(stage, 31, 19, 28, 16 - (beat % 4 < 2 ? 0 : 1), INKS.b);
    stick(stage, 47, 20, 50, 17, INKS.b);
    snowfall(stage, beat, 16);
  },
};

/** 赛克斯专挑冬天去别墅，就为了放肆地点壁炉。带来的箱子比人还高。 */
const hearth: Scene = {
  id: 'hearth',
  name: { zh: '赛克斯冬天去别墅，总算能尽情点壁炉', en: 'A winter villa, and at last a fire in the fireplace' },
  season: 'winter',
  beats: 16,
  still: 14,
  draw(stage, beat, poke) {
    ground(stage, '#a8323f', '#7a2231', 2, 40);
    const roar = (poke !== undefined && poke < 7) || (beat >= 7 && beat <= 10);
    // 行李箱，一只摞一只，最上面那只总要歪一下。
    const lean = beat >= 11 && beat <= 13 ? 1 : 0;
    const luggage = (x: number, y: number, wide: number, high: number, side: string, dark: string) => {
      stage.box(x, y, wide, high, EDGE);
      stage.box(x + 1, y + 1, wide - 2, high - 2, INKS[side]);
      stage.box(x + 2, y + 1, 1, high - 2, INKS[dark]);
      stage.box(x + wide - 3, y + 1, 1, high - 2, INKS[dark]);
      stage.box(x + (wide >> 1) - 1, y - 1, 3, 1, EDGE);
    };
    luggage(1, 19, 15, 9, 'u', 'U');
    luggage(2, 11, 13, 8, 'x', 'B');
    luggage(3 + lean, 4 - (poke !== undefined && poke < 2 ? 1 : 0), 10, 7, 'P', 'p');
    // 壁炉。
    stage.box(38, 5, 21, 3, EDGE);
    stage.box(39, 6, 19, 1, INKS.n);
    for (let y = 8; y < 28; y += 1) {
      for (let x = 39; x < 58; x += 1) {
        const mortar = y % 3 === 1 || (x + (Math.floor(y / 3) % 2) * 3) % 6 === 0;
        stage.dot(x, y, x === 39 || x === 57 ? EDGE : mortar ? '#7a3328' : '#b0503c');
      }
    }
    stage.box(42, 13, 13, 15, EDGE);
    stage.box(43, 14, 11, 14, '#1d0f12');
    stage.box(39, 28, 19, 2, INKS.m);
    const tall = roar ? 11 : 6;
    for (let x = 0; x < 9; x += 1) {
      const wave = Math.round(tall * (1 - Math.abs(x - 4) / 6)) - ((x * 5 + beat * 3) % 3);
      for (let up = 0; up < wave; up += 1) stage.dot(44 + x, 26 - up, up > wave * 0.66 ? INKS.r : up > wave * 0.3 ? INKS.o : INKS.y);
    }
    stage.box(43, 26, 11, 1, INKS.b);
    stage.box(44, 27, 9, 1, INKS.B);
    if (roar) for (const [x, y] of [[45, 12], [50, 10], [53, 12]]) stage.dot(x, y - (beat % 2), INKS.y);
    const joy = roar && beat % 2 ? 1 : 0;
    stage.figure(129, 19, 12 - joy * 2);
    // 触须卷着柴往里添。
    if (beat < 7 && !(poke !== undefined && poke < 7)) {
      const reach = [34, 34, 35, 37, 39, 41, 38][beat];
      const high = [24, 21, 19, 19, 20, 22, 22][beat];
      stick(stage, 32, 26, reach - 1, high + 1, '#6b6480');
      stage.dot(33, 25, INKS.c);
      stage.dot(reach - 1, high + 1, INKS.c);
      if (beat < 6) stage.art(reach - 1, high - 2, ['#####', '#bnb#', '#####'], INKS);
    }
    if (poke !== undefined && poke < 6) mark(stage, 24, 3 - (poke % 2), '★');
  },
};

/** 每年年末都来陪雅央：凛煮咖喱，雅央说不要放洋葱，美咲从外面赶来，头上还落着雪。 */
const curry: Scene = {
  id: 'curry',
  name: { zh: '每年年末，凛和美咲都来雅央家吃咖喱', en: 'Rin and Misaki come for the year-end curry at Masao’s' },
  season: 'winter',
  beats: 24,
  still: 14,
  draw(stage, beat, poke) {
    ground(stage, '#c9a27a', '#8e6a48');
    const no = poke !== undefined && poke < 7;
    // 灯。
    stage.box(29, 0, 1, 2, INKS.m);
    stage.art(25, 2, ['..#####..', '.#yyyyy#.', '#YYYYYYY#'], INKS);
    const glad = beat % 8 === 3 || beat % 8 === 5;
    stage.figure(MASAO, 1, glad || (no && poke % 2) ? 11 : 12);
    stage.figure(121, 20, 6 + (beat % 4 < 2 ? 0 : 1), { rows: 15 });
    stage.box(24, 17 + (beat % 4 < 2 ? 0 : 1), 8, 1, INKS.r);
    const hop = beat % 12 === 7 ? 1 : 0;
    stage.figure(115, 43, 12 - hop, { flip: true });
    stage.box(47, 23 - hop, 7, 1, INKS.r);
    // 刚进门，雪还没化。
    const snowy = beat < 4 ? 3 : beat < 8 ? 2 : beat < 11 ? 1 : 0;
    if (snowy) stage.box(48 - snowy, 12 - hop, 3 + snowy * 2, 1, INKS.w);
    stage.box(16, 20, 28, 3, EDGE);
    stage.box(17, 21, 26, 1, INKS.n);
    stage.box(18, 23, 3, 5, EDGE);
    stage.box(39, 23, 3, 5, EDGE);
    stage.box(19, 23, 1, 5, INKS.b);
    stage.box(40, 23, 1, 5, INKS.b);
    // 芝士蓝莓蛋糕。
    stage.art(17, 15, ['.u.u.u..', '########', '#YYYYYY#', '#nnnnnn#', '########'], INKS);
    // 咖喱锅和勺子。
    stage.art(32, 14, ['.xxxxxxxx.', '##########', '#rrrrrrrr#', '#rRRRRRRr#', '#rrrrrrrr#', '.########.'], INKS);
    stage.box(34, 14, 2, 1, INKS.O);
    const ladle = 36 + [0, 1, 2, 1][beat % 4];
    stick(stage, ladle, 13, ladle + 1, 9, INKS.l);
    steam(stage, 34, 12, beat);
    steam(stage, 41, 13, beat + 4);
    if (no) {
      const [x, y] = toss([37, 12], [9, 5], Math.min(1, poke / 6), 2);
      stage.art(x - 2, y - 3, ['..g..', '.###.', '#wPw#', '#PwP#', '.###.'], INKS);
      mark(stage, 1, 5, '!');
    }
  },
};

/** 恋和嘎呜通宵打游戏，嘎呜一输就嗷嗷叫。 */
const games: Scene = {
  id: 'games',
  name: { zh: '年末陪嘎呜通宵打游戏，她又输了', en: 'Gaming all night with Gawu, who lost again' },
  season: 'winter',
  beats: 24,
  still: 5,
  draw(stage, beat, poke) {
    ground(stage, '#7a6fa8', '#564d7d');
    const lost = (beat >= 13 && beat < 19) || (poke !== undefined && poke < 7);
    // 电视。
    stage.box(2, 12, 19, 13, EDGE);
    stage.box(3, 13, 17, 11, INKS.m);
    stage.box(4, 14, 8, 9, '#2f4f9e');
    stage.box(12, 14, 7, 9, '#8d2338');
    if (lost) {
      mark(stage, 5, 16, '★');
      stage.box(14, 20, 3, 1, INKS.P);
    } else {
      const go = [0, 1, 2, 1][beat % 4];
      stage.box(5 + go, 19 - (beat % 3), 2, 3, INKS.c);
      stage.box(15 - go, 19 - ((beat + 1) % 3), 2, 3, INKS.O);
      stage.box(4, 14, 8 - Math.min(3, Math.floor(beat / 4)), 1, INKS.y);
      stage.box(12, 14, 7 - Math.min(6, Math.floor(beat / 2)), 1, INKS.y);
    }
    stage.box(6, 25, 2, 3, EDGE);
    stage.box(15, 25, 2, 3, EDGE);
    stage.box(4, 27, 15, 1, EDGE);
    const cheer = lost && beat % 2;
    stage.figure(107, 24 - (lost ? 0 : beat % 4 < 2 ? 0 : 1), cheer ? 10 : 12);
    const roll = lost && beat % 2 ? 1 : 0;
    stage.figure(GAWU, 43 + (lost ? roll : beat % 6 < 3 ? 0 : -1), lost ? 11 - roll : 12);
    const pad = (x: number, y: number) => stage.art(x, y, ['.####.', '#lkkl#', '#llll#', '.#..#.'], INKS);
    pad(29, 23 - (cheer ? 2 : 0));
    if (!lost) pad(47, 23);
    // 薯片。
    const chips = lost ? 2 + roll : 0;
    stage.art(39, 20 - chips, ['#####', '#yyy#', '#yry#', '#ooo#', '#yyy#', '#####'], INKS);
    if (lost) {
      for (const [x, y] of [[37, 15], [40, 12], [44, 9], [42, 16]]) stage.box(x, y - roll * 2, 2, 1, INKS.Y);
      mark(stage, 57, 5 + roll, '!');
      mark(stage, 41, 3 - roll, '!');
    }
    // 年历停在 31 号。
    stage.art(25, 0, ['###########', '#rrrrrrrrr#', '#wwwwwwwww#', '#wwwwwwwww#', '#wwwwwwwww#', '#wwwwwwwww#', '#wwwwwwwww#', '###########'], INKS);
    digits(stage, 27, 2, '31', EDGE);
  },
};

const MOUSE = ['.##...##.', '#mm###mm#', '#mPmmmPm#', '.#mkmkm#.', '.#mmpmm#.'];

/** 恋和米米说好的雪仗。鼠鼠趴在恋头上，替她挡一球。 */
const snowfight: Scene = {
  id: 'snowfight',
  name: { zh: '恋和米米说好的雪仗，鼠鼠帮忙挡了一球', en: 'The snowball fight Ren and Mimi promised' },
  season: 'winter',
  beats: 16,
  still: 3,
  draw(stage, beat, poke) {
    stage.box(2, 28, 56, 2, INKS.s);
    for (let x = 2; x < 58; x += 1) if ((x * 7) % 5 < 2) stage.dot(x, 29, INKS.S);
    const rolling = poke !== undefined;
    const ball = (x: number, y: number) => stage.art(x, y, ['.##.', '#ww#', '#ws#', '.##.'], INKS);
    // 米米躲在雪墙后面。
    const duck = beat >= 4 && beat <= 6;
    stage.figure(108, 43, duck ? 18 : beat === 9 ? 10 : 11, { flip: true, rows: duck ? 10 : 16 });
    stage.art(38, 20, ['.####..####...####..', '#wwww##wwww###wwww#.', '#wwwwwwwwwwwwwwwwww#', '#wwswwwwwswwwwswwww#', '#wwwwwswwwwwwwwwwsw#', '#swwwwwwwwswwwwwwww#', '#sswwwswwwwwwswwwss#', '####################'], INKS);
    if (rolling) {
      stage.figure(107, 3 + [0, 2, 4, 6, 6, 4, 2, 0][poke], 12, { turn: poke < 4 ? poke : 8 - poke });
      for (let i = 0; i < 6; i += 1) stage.dot(4 + ((i * 5 + poke * 3) % 24), 27 - ((i + poke) % 4), INKS.w);
      stage.art(24, 23, MOUSE, INKS);
    } else {
      const block = beat === 13 || beat === 14;
      stage.figure(107, 4, beat === 1 ? 11 : 12);
      stage.art(block ? 13 : 7, block ? 7 : beat === 1 ? 7 : 8, MOUSE, INKS);
      if (beat === 14) stage.art(14, 6, ['.www.ww', 'wwwwwww'], INKS);
      if (beat >= 13 && beat <= 15) for (const [x, y] of [[21, 5], [24, 8], [23, 11], [20, 3]]) stage.dot(x + beat - 13, y + (beat - 13), INKS.w);
      if (beat === 0) ball(19, 18);
      if (beat >= 1 && beat <= 5) ball(...toss([20, 14], [54, 6], (beat - 1) / 4, 6));
      if (beat >= 9 && beat <= 12) ball(...toss([40, 12], [21, 7], (beat - 9) / 3, 5));
    }
    // 两杯咖啡。
    cup(stage, 27, 23, 'x');
    steam(stage, 29, 21, beat);
    snowfall(stage, beat, 16, 10);
  },
};

/** 真梦梓溜冰还停在两周跳。照看得像个孩子一样高兴，苍鲤拿着毛巾等她。 */
const skating: Scene = {
  id: 'skating',
  name: { zh: '真梦梓练两周跳，姑姑苍鲤和照在旁边看', en: 'Mamushi’s double jump, with Teru and Souri watching' },
  season: 'winter',
  beats: 20,
  still: 7,
  draw(stage, beat, poke) {
    stage.box(14, 26, 32, 1, '#e6f6ff');
    stage.box(12, 27, 36, 2, '#bfe3f5');
    stage.box(12, 29, 36, 1, '#8cc4e0');
    const cheering = (beat >= 13 && beat <= 17) || (poke !== undefined && poke < 7);
    stage.figure(124, 0, cheering && beat % 2 ? 9 : 11, { rows: 13 });
    stage.figure(130, 44, cheering && beat % 2 ? 11 : 12, { flip: true });
    // 栏杆。
    stage.box(0, 21, 15, 2, EDGE);
    stage.box(0, 22, 14, 1, INKS.n);
    for (const x of [1, 7, 12]) {
      stage.box(x, 23, 2, 7, EDGE);
      stage.box(x, 23, 1, 7, INKS.b);
    }
    // 毛巾，落稳了就递出去。
    const give = beat >= 14 && beat <= 17 ? 2 : 0;
    stage.art(40 - give, 20, ['######', '#wPww#', '#wPww#', '#wPww#', '######'], INKS);
    let x = 14;
    let y = 10;
    let flip = false;
    if (beat < 5) x = 14 + beat * 2;
    else if (beat < 11) {
      x = 22 + Math.min(3, beat - 5);
      y = [7, 4, 2, 2, 4, 8][beat - 5];
      flip = beat % 2 === 0;
    } else if (beat < 13) x = 25 + (beat % 2 ? 1 : -1);
    else if (beat < 17) x = 25;
    else {
      x = 25 - (beat - 16) * 3;
      flip = true;
    }
    if (poke !== undefined && poke < 7) flip = poke % 2 === 0;
    stage.figure(126, x, y, { flip });
    if (y === 10 && beat < 17) stage.box(x - 5, 28, 6, 1, '#ffffff');
    if (beat > 5 && beat < 10) {
      stage.box(x - 3, y + 9, 2, 1, INKS.s);
      stage.box(x + 17, y + 5, 2, 1, INKS.s);
    }
    if (beat === 11 || beat === 12) mark(stage, x + 14, 5, '!');
    if (poke !== undefined && poke < 7) {
      stage.box(6, 1, 11, 9, EDGE);
      stage.box(7, 2, 9, 7, INKS.w);
      digits(stage, 8, 3, '10', INKS.r);
      stage.box(11, 10, 1, 4, INKS.n);
    }
    snowfall(stage, beat, 20, 9);
  },
};

const CART = ['###########', '#uwwwwwwww#', '#wuuuuuuww#', '#wwuuuuuww#', '#wwuuuuwww#', '#wwwwwwwww#', '#wwuwwuwww#', '###########', '..##.......'];

/** 帕露南远程网购，买都买了；米米用搬运魔法送货，再大一点的就吃力了。 */
const parcels: Scene = {
  id: 'parcels',
  name: { zh: '帕露南又下单了，米米负责送货', en: 'Parunan ordered again, and Mimi delivers' },
  season: 'winter',
  beats: 16,
  still: 5,
  draw(stage, beat, poke) {
    ground(stage, '#d9b45a', '#9c7a2e');
    const falling = poke !== undefined;
    const shake = falling && (poke === 3 || poke === 4) ? 1 : 0;
    stage.figure(101, 1, 12 - (beat === 11 || beat === 13 ? 1 : 0) - shake);
    stage.art(14, 19 - (beat % 8 < 2 ? 1 : 0), ['####', '#cc#', '#cc#', '#cc#', '####'], INKS);
    parcel(stage, 21, 19, 13, 9);
    parcel(stage, 33, 21, 9, 7, 'b', 'n');
    parcel(stage, 23, 12, 11, 7, 'b', 'n');
    stage.figure(108, 43, 12 + (beat >= 1 && beat <= 5 ? beat % 2 : 0) - shake, { flip: true });
    if (falling) {
      const y = [-12, -6, -1, 1, 1, 1, 1, 1][poke];
      parcel(stage, 19, y, 19, 11, 'P', 'r');
      if (poke > 2) for (const [x, at] of [[17, 13], [39, 13], [16, 10], [41, 10]]) stage.box(x, at, 2, 1, INKS.l);
      mark(stage, 56, 5, '!');
      return;
    }
    if (beat < 3) stage.art(13, 6 - beat, CART, INKS);
    if (beat <= 7) {
      const [x, y] = toss([44, 3], [25, 6], Math.min(1, Math.max(0, beat - 1) / 5), 2);
      parcel(stage, x, y, 8, 6, 'n', 'r');
      if (beat < 7) for (let i = 0; i < 4; i += 1) stage.behind(x + i * 3 - 1, y + 7 + ((beat + i) % 2), i % 2 ? INKS.c : INKS.w);
    } else if (beat < 14) {
      // 打开一看，是个不知道有什么用的金摆件。
      stage.art(25, 8, ['#......#', '#nnnnnn#', '#nnrrnn#', '########'], INKS);
      const up = Math.min(3, beat - 8);
      stage.art(26, 8 - up * 2, ['.y##y.', '#yyyy#', '#kyyk#', '#yppy#', '.####.', '#yYYy#'].slice(0, 2 + up * 2), INKS);
      if (beat > 10) {
        stage.dot(23, 3 + (beat % 2), INKS.Y);
        stage.dot(34, 4 - (beat % 2), INKS.Y);
      }
      if (beat > 10) mark(stage, 38, 4, '?');
    }
  },
};

/** 跨年夜：雅央把小时候的猫头鹰钟拿出来，让它在零点再叫一次。 */
const owl: Scene = {
  id: 'owl',
  name: { zh: '跨年夜，雅央让旧猫头鹰钟再报一次时', en: 'Masao lets the old owl clock ring in the new year' },
  season: 'winter',
  day: '12-31',
  beats: 20,
  still: 14,
  draw(stage, beat, poke) {
    ground(stage, '#7a6fa8', '#564d7d');
    const zero = beat >= 8;
    const ring = (zero && beat < 18) || poke !== undefined;
    // 点一下，它高兴得从盒子里跳出来。
    stage.figure(1074, 1, poke !== undefined ? [3, 0, -1, 0, 2, 1, 3, 4][poke] : ring ? 5 - (beat % 2) * 2 : beat % 8 < 4 ? 10 : 11);
    // 装着它的旧盒子。
    stage.box(0, 19, 19, 9, EDGE);
    stage.box(1, 20, 17, 8, INKS.n);
    stage.box(1, 20, 17, 1, INKS.q);
    stage.box(8, 21, 3, 7, INKS.Q);
    if (ring) {
      mark(stage, 19, 6 - (beat % 2), '♪');
      if (beat % 4 > 1) mark(stage, 24, 1, '♪');
    }
    stage.figure(MASAO, 21, poke !== undefined && poke < 6 ? 10 + (poke % 2) : ring && beat % 2 ? 11 : 12);
    stage.art(34, 20, ['#####', '#yyy#', '#yry#', '#ooo#', '#yyy#', '#####'], INKS);
    // 矮柜上的电子钟。
    stage.box(38, 20, 22, 8, EDGE);
    stage.box(39, 21, 20, 7, INKS.b);
    stage.box(39, 21, 20, 1, INKS.n);
    stage.box(48, 22, 1, 6, EDGE);
    stage.box(46, 24, 1, 2, INKS.y);
    stage.box(50, 24, 1, 2, INKS.y);
    stage.box(39, 10, 20, 10, EDGE);
    stage.box(40, 11, 18, 8, '#201a30');
    digits(stage, 41, 12, zero ? '00' : '23', zero ? INKS.y : INKS.c);
    digits(stage, 51, 12, zero ? '00' : '59', zero ? INKS.y : INKS.c);
    if (beat % 2 === 0 || zero) {
      stage.dot(49, 13, zero ? INKS.y : INKS.c);
      stage.dot(49, 15, zero ? INKS.y : INKS.c);
    }
    if (zero) confetti(stage, 49, 8, beat - 8);
    if (poke !== undefined) confetti(stage, 29, 9, poke);
  },
};

/** 邦妮的生日就是元旦。芬妮送来苹果派，邦妮的苹果会炸，不过炸出来的是彩纸。 */
const bonnie: Scene = {
  id: 'bonnie',
  name: { zh: '元旦是邦妮的生日，芬妮送来苹果派', en: 'New Year’s Day is Bonnie’s birthday, and Fanny brought a pie' },
  season: 'winter',
  day: '1-1',
  beats: 16,
  still: 6,
  draw(stage, beat, poke) {
    ground(stage, '#c9a27a', '#8e6a48');
    const burst = poke !== undefined && poke >= 2;
    const push = beat >= 4 && beat <= 11 ? 2 : 0;
    stage.figure(102, 3 + push, burst && poke < 6 ? 9 + (poke % 2) : 12);
    stage.figure(127, 42 - (beat === 7 || beat === 8 ? 2 : 0), beat === 9 || beat === 11 ? 11 : 12, { flip: true });
    stage.box(20, 22, 20, 3, EDGE);
    stage.box(21, 23, 18, 1, INKS.n);
    stage.box(28, 25, 4, 3, EDGE);
    stage.box(29, 25, 2, 3, INKS.b);
    // 苹果派和一根蜡烛。
    const pie = 21 + push;
    stage.art(pie, 17, ['.#########.', '#OnOnOnOnO#', '#nOnOnOnOn#', '.#xxxxxxx#.', '..#######..'], INKS);
    stage.box(pie + 5, 13, 1, 4, INKS.w);
    // 吹灭了又自己点着，邦妮只好再吹一次。
    if (beat >= 9 && beat <= 12) steam(stage, pie + 5, 11, beat);
    else {
      stage.box(pie + 5, 11 + (beat % 2), 1, 2 - (beat % 2), INKS.y);
      stage.dot(pie + 5, 12, INKS.o);
    }
    if (beat === 7 || beat === 8) for (let x = 0; x < 3; x += 1) stage.dot(35 + push - x * 2, 13 - (x % 2), INKS.l);
    if (beat >= 13) mark(stage, 38, 8, '?');
    // 彩旗。
    for (let x = 0; x < 60; x += 1) stage.dot(x, 1 + Math.round(Math.sin((x / 59) * Math.PI) * 2), INKS.m);
    for (let i = 0; i < 9; i += 1) {
      const x = 3 + i * 6;
      const y = 2 + Math.round(Math.sin(((x + 1) / 59) * Math.PI) * 2);
      stage.art(x, y, ['aaa', '.a.'], { a: INKS['rycpgouyr'[i]] });
    }
    if (poke === undefined || poke < 2) stage.art(35, 16 - (poke === 1 ? 1 : 0), ['..#g.', '.#b#.', '#rrr#', '#rRr#', '#rrr#', '.###.'], INKS);
    else confetti(stage, 37, 17, poke - 2);
    if (burst && poke < 7) mark(stage, 14, 6, '!');
  },
};

/** 雅央柜子上的电池恐龙早就不响了，她还是想给它换电池。 */
const dinosaur: Scene = {
  id: 'dinosaur',
  name: { zh: '雅央给旧恐龙玩具换电池，它还是不响', en: 'New batteries, but Masao’s old toy dinosaur stays quiet' },
  season: 'winter',
  beats: 20,
  still: 14,
  draw(stage, beat, poke) {
    ground(stage, '#7a6fa8', '#564d7d');
    // 窗外在下雪。
    stage.box(43, 3, 15, 14, EDGE);
    stage.box(44, 4, 13, 12, '#2f4f9e');
    for (let i = 0; i < 7; i += 1) stage.dot(44 + ((i * 5 + 2) % 13), 4 + ((i * 5 + beat) % 12), i % 2 ? INKS.w : INKS.s);
    stage.box(44, 9, 13, 1, EDGE);
    stage.box(50, 4, 1, 12, EDGE);
    stage.box(42, 16, 17, 2, EDGE);
    stage.box(43, 16, 15, 1, INKS.n);
    // 柜子。
    stage.box(1, 16, 20, 12, EDGE);
    stage.box(2, 17, 18, 11, INKS.b);
    stage.box(2, 17, 18, 1, INKS.n);
    stage.box(2, 22, 18, 1, EDGE);
    stage.box(10, 19, 2, 1, INKS.y);
    stage.box(10, 25, 2, 1, INKS.y);
    const shake = poke !== undefined && poke < 5 ? (poke % 2 ? 1 : -1) : 0;
    stage.figure(1072, 3 + shake, 0);
    const battery = (x: number, y: number) => stage.art(x, y, ['.##.', '#ll#', '#kk#', '#oo#', '#oo#', '####'], INKS);
    const flying = beat >= 5 && beat <= 8 && poke === undefined;
    const back = beat >= 17 && poke === undefined;
    const held = poke !== undefined || beat < 5;
    const hop = poke !== undefined ? poke % 2 * 2 : flying ? 2 : 0;
    stage.figure(MASAO, 25, 12 - hop);
    if (held) battery(38, 14 - hop - (beat % 2));
    else if (flying) battery(...toss([35, 10], [17, 6], (beat - 5) / 3, 5));
    else if (back) battery(...toss([19, 8], [38, 22], (beat - 17) / 2, 3));
    if ((beat >= 11 && beat <= 16 && poke === undefined) || (poke !== undefined && poke > 2)) mark(stage, 20, 4, '…');
    if (beat >= 13 && beat <= 16 && poke === undefined) mark(stage, 34, 5, '?');
  },
};

const mushroom = (stage: Stage, x: number, y: number) => stage.art(x, y, ['.####.', '#rwrr#', '#rrrw#', '.#qq#.', '.####.'], INKS);

/** 采集小熊把到处收来的可爱蘑菇送来下锅。它的原型可能就是雅央沙发上那只旧小熊。 */
const mushrooms: Scene = {
  id: 'mushrooms',
  name: { zh: '采集小熊送来可爱的蘑菇，雅央煮了一锅', en: 'The gatherer bear brings cute mushrooms for Masao’s pot' },
  season: 'winter',
  beats: 24,
  still: 9,
  draw(stage, beat, poke) {
    ground(stage, '#c9a27a', '#8e6a48');
    // 沙发。
    stage.box(38, 10, 22, 18, EDGE);
    stage.box(39, 11, 20, 17, INKS.T);
    stage.box(39, 11, 20, 1, INKS.t);
    stage.figure(MASAO, 42, 10 - (beat >= 12 && beat <= 15 ? beat % 2 : 0));
    stage.box(38, 23, 22, 5, EDGE);
    stage.box(39, 24, 20, 4, INKS.t);
    stage.box(48, 24, 1, 4, INKS.T);
    // 小桌、炉子和锅。
    stage.box(19, 24, 18, 2, EDGE);
    stage.box(20, 24, 16, 1, INKS.n);
    stage.box(21, 26, 2, 2, EDGE);
    stage.box(33, 26, 2, 2, EDGE);
    stage.art(21, 17, ['.############.', '#OOwOOrOOwOOO#', '#############.', '.#kkkkkkkkkk#.', '.#kmkkkkkkkk#.', '..#kkkkkkkk#..', '...########...'], INKS);
    steam(stage, 25, 15, beat);
    steam(stage, 31, 15, beat + 4);
    const big = poke !== undefined;
    const x = big ? 2 : beat < 8 ? -14 + beat * 2 : beat < 17 ? 2 : 2 - (beat - 16) * 2;
    const y = 12 - (big ? (poke % 2) : beat < 8 || beat > 16 ? beat % 2 : beat >= 13 && beat <= 15 ? beat % 2 * 2 : 0);
    stage.figure(1073, x, y, { flip: !big && beat > 16 });
    if (big) {
      stage.art(1, y - 11, ['.....########.....', '...##rrrrwwrr##...', '..#rwwrrrwwrrrr#..', '.#rrwwrrrrrrrwwr#.', '#rrrrrrwwrrrrwwrr#', '#rwwrrrwwrrrrrrrr#', '.################.', '.....#qqqqqq#.....', '.....#qkqqkq#.....', '.....#qqppqq#.....', '......######......'], INKS);
      if (poke < 6) mark(stage, 38, 3, '★');
    } else if (beat < 9) mushroom(stage, x + 5, y - 4);
    else if (beat < 13) mushroom(stage, ...toss([8, 7], [25, 14], (beat - 9) / 3, 5));
    if (!big && beat === 13) for (const [a, b] of [[23, 14], [27, 12], [31, 13], [34, 15]]) stage.dot(a, b, INKS.O);
  },
};

/** 休眠的海盗王在补觉，海盗鲨鱼只会往前拱，宝藏桶每次只肯蹦一枚金币。 */
const pirates: Scene = {
  id: 'pirates',
  name: { zh: '海盗王嘎呜放假赖床，鲨鱼还在拱宝藏桶', en: 'King Gawu sleeps in while the shark bumps the treasure barrel' },
  season: 'winter',
  beats: 16,
  still: 3,
  draw(stage, beat, poke) {
    ground(stage, '#4f7f9e', '#335a73');
    const awake = poke !== undefined;
    // 床铺和枕头。
    stage.box(0, 23, 27, 5, EDGE);
    stage.box(1, 24, 25, 4, INKS.b);
    stage.box(1, 24, 25, 1, INKS.n);
    if (awake) stage.figure(1004, 6, poke % 2 ? 6 : 7);
    else {
      stage.box(0, 16, 7, 8, EDGE);
      stage.box(1, 17, 5, 6, INKS.w);
      stage.figure(1004, 2, 9, { turn: 3 });
    }
    // 被子，睡着时一起一伏。
    const puff = awake ? 0 : beat % 8 < 4 ? 0 : 1;
    const from = awake ? 4 : 12;
    const top = awake ? 18 : 12 - puff;
    stage.box(from, top, 27 - from, 26 - top, EDGE);
    stage.box(from + 1, top + 1, 25 - from, 24 - top, INKS.u);
    stage.box(from + 1, top + 1, 2, 24 - top, INKS.w);
    for (let y = top + 3; y < 24; y += 4) for (let x = from + 6; x < 25; x += 5) stage.box(x, y, 2, 1, INKS.y);
    if (!awake) {
      mark(stage, 9, 6 - (beat % 2), 'z');
      if (beat % 8 > 2) mark(stage, 14, 2 - (beat % 2), 'Z');
    } else if (poke < 6) mark(stage, 23, 4, '!');
    // 鲨鱼拱一下，桶蹦一枚金币。
    const step = beat % 8;
    const push = [0, 0, 1, 3, 1, 0, -1, 0][step];
    const hit = step === 3;
    stage.figure(1002, 27 + push, 12 - (step === 5 ? 1 : 0), { flip: true });
    stage.figure(1059, 44 + (hit ? 1 : 0), 12);
    const up = awake ? poke : step - 3;
    if (up >= 0 && up < 5) coin(stage, 49 + (up > 2 ? up - 2 : 0), [7, 3, 1, 2, 6][up]);
  },
};

/** 芬妮顺着雪地上的脚印查谁偷吃了炸物，墨影就躲在雪堆后面。 */
const pawprints: Scene = {
  id: 'pawprints',
  name: { zh: '芬妮追查雪地上的爪印，墨影躲着偷吃', en: 'Fanny follows the paw prints; InkShadow hides with the snacks' },
  season: 'winter',
  beats: 24,
  still: 12,
  draw(stage, beat, poke) {
    stage.box(2, 28, 56, 2, INKS.s);
    for (let x = 2; x < 58; x += 1) if ((x * 7) % 5 < 2) stage.dot(x, 29, INKS.S);
    for (let x = 4; x < 40; x += 6) {
      stage.box(x, 28, 2, 1, INKS.m);
      stage.dot(x + (x % 4 ? 2 : -1), 28, INKS.m);
    }
    const found = poke !== undefined;
    const peek = found ? [9, 5, 3, 3, 4, 6, 9, 13][poke] : beat >= 10 && beat <= 21 ? [15, 13, 11, 10, 10, 11, 11, 10, 10, 11, 13, 16][beat - 10] : 20;
    if (peek < 20) {
      stage.figure(111, 42, peek, { rows: 27 - peek });
      if (peek < 13) stage.art(39, peek + 5, ['.###.', '#xOx#', '#OxO#', '.###.'], INKS);
    }
    // 雪堆。
    for (let y = 17; y < 28; y += 1) {
      const half = [4, 6, 8, 9, 10, 10, 11, 11, 11, 11, 11][y - 17];
      stage.box(48 - half, y, half * 2, 1, EDGE);
      if (y > 17) stage.box(49 - half, y, half * 2 - 2, 1, y > 25 ? INKS.S : y > 22 ? INKS.s : INKS.w);
    }
    if (peek >= 20) stage.art(55, 14 + (beat % 4 < 2 ? 0 : 1), ['.##.', '#yk#', '.#k#', '.#k#'], INKS);
    // 芬妮。
    const away = beat >= 16;
    const x = found ? 18 : beat < 10 ? 2 + Math.round(beat * 1.7) : beat < 16 ? 18 : 18 - (beat - 15) * 2;
    const y = found ? [10, 8, 9, 11, 12, 12, 12, 12][poke] : 12 - (beat < 10 || away ? beat % 2 : 0);
    stage.figure(102, x, y, { flip: away && !found });
    // 放大镜。
    const glass = away && !found ? x - 6 : x + 14;
    stage.art(glass, y + 6, ['.###.', '#ccw#', '#ccc#', '#ccc#', '.###.'], INKS);
    stick(stage, glass + (away && !found ? 5 : 0), y + 11, glass + (away && !found ? 6 : -1), y + 12, INKS.b);
    if (found) {
      if (poke < 6) mark(stage, 26, 2, '!');
      for (let i = 0; i < 3; i += 1) {
        const [a, b] = toss([x + 6, 10], [x - 12 + i * 11, 22], Math.min(1, poke / 6), 5);
        if (poke < 7) coin(stage, a, b);
      }
    } else if (beat >= 11 && beat < 16) mark(stage, 26, 5, '?');
    snowfall(stage, beat, 24, 9);
  },
};

export const WINTER: readonly Scene[] = [teru, mochi, snowman, hearth, curry, games, snowfight, skating, parcels, dinosaur, mushrooms, pirates, pawprints, owl, bonnie];
