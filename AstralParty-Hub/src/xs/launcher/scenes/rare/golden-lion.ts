import { coin, packet, toss } from '../props.ts';
import type { Scene } from '../scene.ts';
import { HIGH, Stage, WIDE } from '../stage.ts';
import { asUsual, backdrop, blend, dither, ease, luck } from './tricks.ts';

/** 红包在半空的位置：从这里炸开，最后也收回这里。 */
const HUB = [30, 15] as const;
const [PALE, LINE] = ['#fff3c4', '#5a1420'];
/** 金狮用的颜色：g 金、Y 亮金、o 橙影、r 红、R 暗红、P 亮红、w 绒毛、s 镜面、k 眼珠、x 描边。 */
const GOLD: Record<string, string> = {
  g: '#ffc132', Y: '#ffe680', o: '#f0861c', r: '#e8322a', R: '#a51a26', P: '#ff7a4a',
  w: '#fff8e0', W: '#f3cf94', s: '#bfeaf5', S: '#6fb4dc', k: '#24101c', x: LINE,
};

/** 狮头的左半边，最后一列是正中间，右半边照着翻过去。 */
const FACE = [
  '..........xrP', '...xxx...xrrP', '..xrrPx..xRrr', '..xrwwPxxxxRR', '..xRrgYYgxxxx', '...xgggYxSSSS', '..xxxxxgxSsss',
  '.xwwwwwxxSssw', 'xwWwwWwwxxSSS', '..xxxxxwwgxxx', '.xwwwwwxgxggY', 'xwwwwwwwxxgYY', 'xwwwwwwwxxrrP', 'xwwwwwwwxrrrP',
  '.xwwwwwxxRrrr', '.gxxxxxgxxRxR', 'xggggggggYxxx', 'xwwwwggwwwwww', 'xwWwwwwWwwwww',
];
const JAW = ['.xwWwwWwwWwwW', '..xwWxwWxwWwW', '...xx.xx.xwWw', '..........xWw', '...........xx'];
const [HEAD, CHIN] = [FACE, JAW].map((rows) => rows.map((row) => row + [...row].slice(0, -1).reverse().join('')));

/** 屋顶，a 是会亮的窗户。 */
const ROOFS = [
  ['.........xx.........', 'x......xxttxx......x', 'xxx..xxtTtTtTxx..xxx', '.xtxxtTtTtTtTtTxxtx.', '..xtTtTtTtTtTtTtTx..', '...xxxxxxxxxxxxxx...', '...xaax.xaax.xaax...', '...xaax.xaax.xaax...', '...xxxxxxxxxxxxxx...'],
  ['.....xx.....', 'x...xttx...x', '.xxxtTtTxxx.', '...xaaaax...', 'x..xxxxxx..x', '.xxtTtTtTxx.', '...xaaaax...', '...xaaaax...', 'x.xxxxxxxx.x', '.xttTtTtTtx.', '..xaaxxaax..', '..xaaxxaax..'],
  ['................', 'x....xxxxxx....x', 'xxxxxTtTtTtxxxxx', '.xtTtTtTtTtTtTx.', '..xxxxxxxxxxxx..', '..xaax.aa.xaax..', '..xaax.aa.xaax..', '..xxxxxxxxxxxx..'],
];
const CLOUD = ['.....lllll..........', '....lcccccl...lll...', '..lllclllccl.lcccl..', '.lcccclclcccllclccl.', 'lcccccccllccccllcccl', 'CCcCCcccCCccCCccccCC'];
const BIG = ['....x....', '....x....', 'xxxxxxxxx', '....x....', '....x....', '...x.x...', '..x...x..', '.x.....x.', 'x.......x'];
const LUCK = ['....x....', 'xxxxxxxxx', '....x....', '.xxxxxxx.', '.........', '.xxxxxxx.', '.x.....x.', '.x.....x.', '.xxxxxxx.'];
const GAIN = ['..xx....x', 'xxx...x.x', '..x...x.x', 'xxxxx.x.x', '..x...x.x', '.xxx..x.x', 'x.x.x...x', '..x.....x', '..x...xxx'];

/** 主戏里放的烟花：第几拍、在哪、多大、什么颜色。 */
const SHOWS: readonly (readonly [number, number, number, number, string])[] = [
  [66, 47, 9, 9, '#ff6a8a'], [73, 33, 7, 11, '#ffd54a'], [80, 50, 8, 9, '#7ee0ff'], [88, 12, 6, 9, '#ff8a3a'],
  [96, 52, 6, 8, '#ff7ac8'], [104, 9, 7, 9, '#ffd54a'], [112, 48, 7, 10, '#8af0b0'], [117, 30, 12, 34, '#ffc132'], [136, 30, 6, 30, '#ffd54a'],
];

/** 屋顶一共退了多远，点了以后小人往上蹦多高。 */
const travel = (beat: number) => 84 * ease(beat, 66, 118);
const leap = (poke?: number) => (poke === undefined ? 0 : Math.round(4 * Math.sin((poke / 15) * Math.PI)));

/** 一朵烟花，一圈圈往外开，尾巴暗一点，最后一粒粒灭掉。 */
function bloom(stage: Stage, x: number, y: number, age: number, size: number, ink: string) {
  if (age < 0 || age > 18) return;
  const [part, tails] = [age / 18, size > 20 ? 7 : 3];
  for (let i = 0; i < size * 2.4; i += 1) {
    if (luck(i + size) < (part - 0.55) * 2.3) continue;
    const [turn, reach] = [(i / Math.ceil(size * 2.4)) * Math.PI * 2, i % 2 ? 0.55 : 1];
    for (let tail = tails; tail >= 0; tail -= 1) {
      const away = size * reach * (1 - (1 - part) ** 3) - tail * 1.1;
      if (away > 0) stage.dot(Math.round(x + Math.cos(turn) * away), Math.round(y + Math.sin(turn) * away * 0.8 + part * part * 4), blend(tail ? ink : PALE, '#3a1b4e', Math.max(0, part - 0.35) + tail / tails / 2));
    }
  }
}

/** 夜空：上深下暖，狮子正对着人的时候背后转着一圈光。 */
function sky(stage: Stage, beat: number, open: number) {
  const shine = Math.max(ease(beat, 38, 50) - ease(beat, 62, 72), ease(beat, 116, 126));
  backdrop(stage, (x, y) => {
    const deep = y / HIGH + (dither(x, y, 0.5) ? 0.03 : -0.03);
    const ink = deep < 0.25 ? '#160f34' : deep < 0.5 ? '#231549' : deep < 0.68 ? '#451d5e' : deep < 0.78 ? '#752a62' : deep < 0.86 ? '#a03c5e' : '#2a1644';
    const turn = ((Math.atan2(y - 15, x - 30) / Math.PI) * 8 + beat * 0.05 + 16) % 2;
    return turn < 1 && Math.hypot(x - 30, y - 15) > 6 ? blend(ink, '#c0403a', shine * 0.42) : ink;
  }, open);
  for (let i = 0; open === 1 && i < 16; i += 1) stage.dot(4 + Math.floor(luck(i) * 52), Math.floor(luck(i + 50) * 14), (beat + i * 5) % 24 < 4 ? PALE : '#7a68b8');
}

/** 一片屋顶。狮子跑过哪间，哪间的灯就亮。 */
function town(stage: Stage, beat: number, head: number) {
  for (let i = 0; i < 24; i += 1) {
    const near = i < 12 ? 0 : 1;
    const rows = ROOFS[((i % 12) * 2 + near + ((i % 12) >> 2)) % ROOFS.length];
    const x = Math.round((i % 12) * 17 - 6 + near * 9 - travel(beat) * (near ? 1 : 0.55));
    const lit = Math.min(1, Math.max(0, (head + 56 * ease(beat, 66, 82) - x) / 6));
    const [wall, dim, tile, lamp] = near ? ['#140c2a', '#2f4488', '#4a68b4', '#ffd45a'] : ['#22103c', '#2e194c', '#2e194c', '#f09a3c'];
    stage.art(x, HIGH - rows.length - (near ? 0 : 4), rows, { x: wall, t: blend(dim, '#237a80', lit * near), T: blend(tile, '#4fb8a0', lit * near), a: blend('#2a1846', lamp, lit) });
  }
}

/** 一圈往外烧的火苗，从外到里一层比一层亮。wind 是往左飘多少。 */
function mane(own: Stage, x: number, y: number, beat: number, flare: number, wind: number) {
  const layers = [[7.5, '#a51a26'], [6, '#e8431f'], [4.2, '#ff8a1f'], [2.4, '#ffc132'], [0.8, '#ffe680']] as const;
  own.cells.forEach((_, cell) => {
    const [along, down] = [(cell % WIDE) - x, Math.floor(cell / WIDE) - y];
    const far = Math.hypot(along, down * 1.12);
    const pull = Math.max(0, far - 11);
    const spot = ((Math.atan2(down + pull * wind * 0.25, along) / Math.PI) * 8 + 16 + Math.sin(beat * 0.24 + pull * 0.4) * 0.35) % 16;
    const lean = flare * (1 - wind * (along / Math.max(far, 1)) * 0.6);
    layers.forEach(([long, ink], layer) => {
      const at = spot + layer * 0.5;
      const tongue = (1 - Math.abs((at % 1) * 2 - 1)) ** 1.2;
      const lick = lean * (0.85 + 0.15 * Math.sin(beat * 0.6 + Math.floor(at) * 2.4));
      if (far < 11.5 + long * lick * (0.3 + 0.9 * tongue)) own.dot(x + along, y + down, ink);
    });
  });
}

/** 一条腿，从胯到脚，脚上一圈绒毛。 */
function leg(own: Stage, x: number, y: number, step: number, dark: boolean) {
  const [footX, footY] = [x + Math.cos(step) * 6, y + 8 + Math.min(0, Math.sin(step) * 4)];
  for (const [grow, ink] of [[1, LINE], [0, dark ? '#c0621c' : GOLD.g]] as const) {
    for (let i = 0; i <= 8; i += 1) own.box(Math.round(x + ((footX - x) * i) / 8) - grow, Math.round(y + ((footY - y) * i) / 8) - grow, 4 + grow * 2, 2 + grow * 2, ink);
  }
  own.box(Math.round(x + (footX - x) * 0.5), Math.round(y + (footY - y) * 0.2), 1, 4, dark ? GOLD.o : GOLD.Y);
  own.box(Math.round(footX) - 1, Math.round(footY), 6, 1, dark ? GOLD.W : GOLD.w);
  own.box(Math.round(footX) - 1, Math.round(footY) + 1, 7, 1, dark ? GOLD.R : GOLD.r);
}

/** 拖在头后面的身子：背上一溜火，披着鳞片，下摆是红边白绒。long 从 0 到 1 是伸出来多少。 */
function body(own: Stage, x: number, y: number, beat: number, long: number) {
  const size = Math.round(30 * long);
  const topAt = (i: number) => Math.round(y - Math.sin((i / 30) * Math.PI) * 2 + Math.sin(beat * 0.5 + i * 0.16) * 1.3);
  for (const [i, late] of [[9, 0.6], [size - 5, 2.6]]) leg(own, x - i, topAt(i) + 7, beat * 0.5 + late, true);
  for (let i = 0; i < 9; i += 1) {
    const top = topAt(size) - i + Math.round(Math.sin(beat * 0.45 - i * 0.5) * 1.6);
    own.box(x - size - i, top, 3, 6 - (i >> 1), ['#e8431f', '#ff8a1f', '#ffc132'][i % 3]);
    own.box(x - size - i, top + 1, 2, 2, GOLD.Y);
  }
  for (let i = 0; i <= size; i += 1) {
    const fire = 2 + Math.round(1.5 * Math.sin(i * 1.7 + beat * 0.5));
    own.box(x - i, topAt(i) - fire, 1, fire, '#e8431f');
    own.box(x - i, topAt(i) - (fire >> 1), 1, fire >> 1, '#ffc132');
    [...'xYYgggowrwx'].forEach((sign, row) => own.dot(x - i, topAt(i) + row, GOLD[row % 2 && row < 7 && (i + (row >> 1) * 2) % 4 === 0 ? 'o' : row === 9 && i % 3 === 0 ? 'W' : sign]));
  }
  for (const [i, late] of [[5, 0], [size - 2, 2]]) leg(own, x - i, topAt(i) + 7, beat * 0.5 + late, false);
}

/** 狮头。gape 是嘴张开几格，shut 是闭着眼，gaze 是往右看几格。 */
function head(own: Stage, x: number, y: number, gape: number, shut: boolean, gaze: number, beat: number) {
  const lip = y + HEAD.length;
  own.art(x, lip + gape, CHIN, GOLD);
  own.box(x + 1, lip, 23, gape, '#7a0f1c');
  if (gape > 1) {
    own.box(x + 8, lip + gape - 1, 9, 1, GOLD.P);
    for (const along of [3, 6, 9, 14, 17, 20]) own.box(x + along, lip, 2, along === 3 || along === 20 ? 2 : 1, GOLD.w);
  }
  own.art(x, y, HEAD, GOLD);
  // 镜子上滑过去的一道亮光。
  const glint = (beat % 20) - 6;
  if (glint >= 0 && glint < 5) for (let row = 0; row < 3; row += 1) own.dot(x + 11 + glint - row, y + 5 + row, '#ffffff');
  for (const along of [1, 17]) {
    own.box(x + along + (shut ? 0 : 2 + gaze), y + 10, shut ? 7 : 4, 5, shut ? GOLD.g : GOLD.k);
    if (shut) own.box(x + along, y + 14, 7, 1, LINE);
    else own.box(x + along + 2 + gaze, y + 11, 2, 2, '#ffffff');
  }
  for (let i = 0; i < 6; i += 1) for (const side of [x - 1 - i, x + 25 + i]) own.box(side, y + 17 + (i >> 1) + Math.round(Math.sin(beat * 0.3 - i * 0.7) * 1.2), 1, 2, i % 2 ? GOLD.W : GOLD.w);
}

/** 一幅红对联，从嘴里飞出来，到了地方往下展开。 */
function couplet(own: Stage, x: number, last: readonly string[], beat: number) {
  const fly = ease(beat, 122, 133);
  const [atX, atY] = toss([x < 30 ? 16 : 44, 26], [x + 5, 1], fly, 2);
  const [wide, long] = [5 + 2 * Math.round(3 * fly), Math.round(24 * ease(beat, 131, 142))];
  const left = atX - (wide >> 1);
  own.box(left, atY, wide, long + 3, LINE);
  own.box(left + 1, atY + 1, wide - 2, long + 1, GOLD.r);
  [...BIG, '', '', ...last].forEach((row, down) => [...row].forEach((on, along) => {
    if (on === 'x' && down + 2 < long) own.dot(left + 1 + along, atY + 3 + down, GOLD.Y);
  }));
  for (const end of [atY, atY + long + 1]) for (const side of [left, left + wide - 2]) own.box(side, end, 2, 2, GOLD.Y);
}

/** 把画好的东西打散成火星。part 是 0 时完整，到 1 时全收进红包那一点。 */
function embers(stage: Stage, own: Stage, part: number, beat: number) {
  own.cells.forEach((ink, cell) => {
    const [x, y] = [cell % WIDE, Math.floor(cell / WIDE)];
    const gone = ink ? Math.min(1, Math.max(0, part * 1.8 - luck(cell) * 0.8)) : 1;
    if (gone === 0) stage.dot(x, y, ink === GOLD.g && luck(cell + Math.floor(beat / 4) * 7) > 0.96 ? '#ffffff' : ink);
    else if (gone < 1 && luck(cell + 3000) < 0.45) {
      const [far, turn] = [Math.hypot(x - HUB[0], y - HUB[1]) * (1 - gone * gone), Math.atan2(y - HUB[1], x - HUB[0]) + gone * 1.6];
      stage.dot(Math.round(HUB[0] + Math.cos(turn) * far), Math.round(HUB[1] + Math.sin(turn) * far), blend(ink, luck(cell) < 0.5 ? '#ffb030' : PALE, gone * 1.5));
    }
  });
}

/** 嘴里喷出来的星币和红包。 */
function riches(stage: Stage, beat: number) {
  for (let i = 0; i < 26; i += 1) {
    const age = (beat - 117 - i * 1.15 + 60) % 30;
    if (beat - age < 117 || beat - age > 149) continue;
    const x = Math.round(30 + (i % 2 ? 1 : -1) * (11 + (0.25 + luck(i * 3) * 1.2) * age));
    const y = Math.round(25 - (1.4 + luck(i * 3 + 20) * 1.2) * age + 0.085 * age * age);
    (i % 3 ? coin : packet)(stage, x - 2, y - 2);
  }
}

/** 红包炸开的金光：先铺满，再从中间让出夜空。 */
function burst(stage: Stage, beat: number) {
  const [far, hole] = [ease(beat, 25, 31) * 38, ease(beat, 30, 38) * 42];
  backdrop(stage, (x, y) => {
    const away = Math.hypot(x - HUB[0], y - HUB[1]);
    if (away > far || away < hole) return '';
    const ray = ((Math.atan2(y - HUB[1], x - HUB[0]) / Math.PI) * 9 + 18 + beat * 0.08) % 2 < 1;
    const rim = Math.min(far - away, hole ? away - hole : 99);
    return rim < 2 ? '#f0591f' : rim < 5 ? '#ff9a26' : ray ? '#ffd860' : '#ffc132';
  });
}

/** 从火苗上掉下来的火星，跑起来就往后拖。 */
function sparks(stage: Stage, x: number, beat: number, run: number) {
  for (let i = 0; i < 34; i += 1) {
    const age = (beat + luck(i) * 22) % 22;
    stage.dot(Math.round(x - 5 + luck(i + 40) * 34 - run * (luck(i + 80) * 20 + age * 1.4) + Math.sin(age * 0.4 + i) * 1.5), Math.round(26 - luck(i + 120) * 14 - age * 0.8), age < 8 ? PALE : age < 15 ? '#ffc132' : '#f0591f');
  }
}

/** 金狮这一段。 */
function show(stage: Stage, beat: number, poke: number | undefined) {
  const run = ease(beat, 66, 76) - ease(beat, 110, 120);
  const shake = beat >= 54 && beat < 64 ? Math.sin((beat - 54) * 0.3 * Math.PI) * 2.8 : 0;
  const bob = Math.sin(beat * 0.5) * (0.6 + run * 0.8) * ease(beat, 50, 58);
  const x = Math.round(18 - 15 * ease(beat, 64, 74) + 30 * ease(beat, 76, 96) - 15 * ease(beat, 108, 120) + shake);
  const y = Math.round(16 - 12 * ease(beat, 36, 50) + 3 * ease(beat, 112, 122) + bob);
  const gape = Math.round(1 + 3 * ease(beat, 117, 121) + 2 * (ease(beat, 88, 92) - ease(beat, 96, 100)));
  if (beat > 154) asUsual('lion', stage, 26);
  sky(stage, beat, 1 - ease(beat, 155, 165));
  if (beat < 162) for (const [born, along, up, size, ink] of SHOWS) bloom(stage, along, up, beat - born, size, ink);
  if (poke !== undefined) bloom(stage, (beat - poke) % 2 ? 46 : 14, 9, poke + 2, 13, '#7ee0ff');
  if (beat < 158) town(stage, beat, x);
  for (let i = 0; i < 9; i += 1) if (beat < 156) stage.art(Math.round(i * 34 - 8 - travel(beat) * 1.2), 26 + (i % 2), CLOUD, { l: '#f3c6e6', c: '#8d62c4', C: '#5f419a' });
  if (beat > 44 && beat < 156) sparks(stage, x, beat, run);
  // 睁眼和张嘴的时候，火苗猛地一窜。
  const flare = 1 + leap(poke) * 0.08 + 0.45 * (ease(beat, 48, 52) - ease(beat, 53, 62) + ease(beat, 116, 121) - ease(beat, 123, 132));
  const own = new Stage();
  if (beat > 116 && beat < 156) riches(own, beat);
  if (run > 0.08) body(own, x + 4, y + 9, beat, run);
  mane(own, x + 12, y + 10, beat, flare, run);
  head(own, x, y, gape, beat < 50 || [57, 102, 140].some((one) => beat === one || beat === one + 1), Math.round(run), beat);
  if (beat > 122) for (const [at, last] of [[1, GAIN], [48, LUCK]] as const) couplet(own, at, last, beat);
  embers(stage, own, beat < 60 ? 1 - ease(beat, 32, 46) : ease(beat, 151, 164), beat);
  // 嘎呜先被顶上天，再落到背上，最后站到头上。
  const seat = ease(beat, 111, 121);
  const back = 3 - 20 * ease(beat, 38, 50) + 18 * ease(beat, 84, 94);
  const riderY = Math.round((beat < 60 ? back : back * (1 - seat) - 3 * seat + bob * ease(beat, 90, 95) * (1 - ease(beat, 151, 156))) - Math.sin(seat * Math.PI) * 3 + 6 * ease(beat, 150, 162)) - leap(poke);
  stage.figure(1013, beat < 60 ? 22 : Math.round((x - 17) * (1 - seat) + 22 * seat), riderY);
  if (beat > 156) packet(stage, 27, riderY + 9);
}

/** 嘎呜叼到红包，红包里奔出一头火星做的金狮。 */
export const goldenLion: Scene = {
  id: 'golden-lion',
  name: { zh: '嘎呜叼住红包，夜空里奔出一头金光闪闪的巨狮', en: 'Gawu bites the red packet and a giant golden lion charges across the night sky' },
  season: 'spring',
  from: 'lion',
  beats: 176,
  still: 143,
  draw(stage, beat, poke) {
    if (beat < 30) asUsual('lion', stage, Math.min(beat, 26), beat < 26 ? poke : undefined);
    else if (beat < 165) show(stage, beat, poke);
    else asUsual('lion', stage, beat - 136, poke);
    if (beat < 26 || beat >= 38) return;
    burst(stage, beat);
    if (poke !== undefined) bloom(stage, (beat - poke) % 2 ? 46 : 14, 9, poke + 2, 13, '#e8322a');
    stage.figure(1013, 22, 3 - leap(poke));
    if (beat < 30) packet(stage, 27, 12 - leap(poke));
  },
};
