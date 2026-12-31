import { coin, INKS, stick } from '../props.ts';
import type { Scene } from '../scene.ts';
import { EDGE, figureInks, HIGH, SIDE, Stage, WIDE } from '../stage.ts';
import { asUsual, backdrop, blend, dither, ease, luck } from './tricks.ts';

/** 海盗王嘎呜、海盗鲨鱼、宝藏桶。 */
const [GAWU, SHARK, BARREL] = [1004, 1002, 1059];
/** 开炮和打中月亮的那一拍。 */
const [FIRE, HIT] = [119, 124];

const SKY = ['#0b0f2e', '#131a48', '#1e2a66', '#2f3f86', '#5058a0', '#7d74b4'];
const GHOST = '#4fe0a0';
const FOAM = [INKS.w, '#bfeaf8', '#6fc4e4'];
const FLAG = ['#########', '##wwwww##', '##w#w#w##', '##wwwww##', '###w#w###', '#########'];
const EMBLEM = ['.kkkkkkk.', 'kkkkkkkkk', 'k..kkk..k', 'k..kkk..k', 'kkkk.kkkk', '.kkkkkkk.', '.k.k.k.k.'];
const GUN = ['.######...##', '#mmmmm####m#', '#llllllllll#', '#mmmmmmmmkk#', '#kkkkk####k#', '.######...##'];
const WISP = ['..g..', '.gg..', '.gwg.', 'gwwg.', '.gg..'];

type Spot = (u: number, v: number) => [number, number];

function over(left: number, right: number, top: number, bottom: number, paint: (u: number, v: number) => void) {
  for (let v = top; v <= bottom; v += 1) for (let u = left; u <= right; u += 1) paint(u, v);
}

/** 绕着一点转一个角度。错三次行代替旋转，一格还是一格，转多少都不会漏出窟窿。 */
function turning(x: number, y: number, turn: number): Spot {
  return (u, v) => {
    const first = u - Math.round(Math.tan(turn / 2) * v);
    const down = v + Math.round(Math.sin(turn) * first);
    return [x + first - Math.round(Math.tan(turn / 2) * down), y + down];
  };
}

/** 一团光，叠亮已经画好的格子，暗的地方照样看得清。 */
function shine(stage: Stage, x: number, y: number, far: number, ink: string, strong: number) {
  over(0, WIDE - 1, 0, HIGH - 1, (u, v) => {
    const cell = stage.cells[v * WIDE + u];
    const part = Math.round(strong * (1 - Math.hypot(u - x, v - y) / far) * 7) / 7;
    if (!cell || part <= 0) return;
    const sum = [1, 3, 5].map((i) => Math.min(255, Math.round(Number.parseInt(cell.slice(i, i + 2), 16) + Number.parseInt(ink.slice(i, i + 2), 16) * part)));
    stage.dot(u, v, `#${sum.map((one) => one.toString(16).padStart(2, '0')).join('')}`);
  });
}

/** 夜空和大月亮。ghost 是被鬼火染绿了多少。 */
function night(stage: Stage, mx: number, my: number, ghost: number) {
  over(0, WIDE - 1, 0, HIGH - 1, (x, y) => {
    const deep = Math.min(4.99, y / 4.6);
    const star = y < 15 && luck(y * WIDE + x) > 0.982;
    stage.dot(x, y, blend(star ? '#dfe8ff' : SKY[Math.floor(deep) + (dither(x, y, deep % 1) ? 1 : 0)], '#0c6a58', ghost * 0.55));
  });
  shine(stage, mx, my, 19, ghost ? GHOST : '#ffe9b0', 0.5);
  over(-10, 10, -10, 10, (u, v) => {
    const crater = Math.hypot(u + 3, v - 3) < 2.3 || Math.hypot(u - 4, v + 1) < 1.8 || Math.hypot(u + 2, v + 5) < 1.5;
    if (Math.hypot(u, v) < 9.8) stage.dot(mx + u, my + v, Math.hypot(u - 2, v + 2) > 9 ? '#e0b878' : crater ? '#ecca8c' : '#fff0bc');
  });
}

/** 一条往后跑的云，上沿被月亮照亮。 */
function clouds(stage: Stage, along: number, floor: number, ink: string, lit: string) {
  for (let x = 0; x < WIDE; x += 1) {
    const at = x + along;
    const tall = Math.round(2.6 * Math.sin(at * 0.17) + 1.7 * Math.sin(at * 0.41 + 1) + 0.9 * Math.sin(at * 0.9));
    for (let up = 0; up < tall; up += 1) stage.dot(x, floor - up, up === tall - 1 ? lit : ink);
  }
}

/** 月亮变成的大骷髅，浑身烧着鬼火。jaw 是嘴张开几格。 */
function skull(stage: Stage, x: number, y: number, beat: number, jaw: number) {
  const half = (v: number) => (v <= 3 ? Math.sqrt(Math.max(0, 96 - v * v)) : v <= 5 ? 7 : v <= 8 + jaw ? 5 : 14.5 + jaw - v);
  over(-14, 14, -14, 11 + jaw, (u, v) => {
    const out = Math.abs(u) - half(v);
    if (v < -9 || out > 0) {
      const lick = ease(beat, HIT, HIT + 6) * (2.4 + 1.9 * Math.sin(u * 1.3 + Math.sin(beat * 0.5)) + 1.6 * Math.sin(v * 0.8 + beat * 1.1 + u * 0.4));
      const away = v < 5 ? Math.hypot(u, v) - 9.8 : out;
      if (away <= lick) stage.dot(x + u, y + v, away <= lick * 0.45 ? '#9dffc4' : away <= lick * 0.75 ? GHOST : '#1c9a76');
      return;
    }
    const socket = Math.hypot((Math.abs(u) - 4.2) / 2.9, (v + 0.5) / 3) < 1;
    const gap = (v > 8 && v <= 8 + jaw) || ((v === 7 || v === 8 || v === 9 + jaw) && Math.abs(u) % 2 === 1);
    const nose = (v === 3 && u === 0) || (v === 4 && Math.abs(u) === 1);
    const pupil = Math.abs(Math.abs(u) - 4) + Math.abs(v + (beat % 4 < 2 ? 0 : 1)) < 2;
    const bone = out > -1.5 || v === 6 ? '#79cfa6' : u < -3 && v < -3 ? '#ffffff' : '#d8ffe6';
    stage.dot(x + u, y + v, pupil ? '#ffe25a' : socket || nose || gap ? '#08211f' : bone);
  });
}

/** 一层浪：平时的高度、起伏、波长、每拍往后跑几格，再加白沫、浪面、浪底三种颜色。 */
type Swell = readonly [base: number, tall: number, long: number, speed: number, foam: string, face: string, deep: string];
const FAR: Swell = [23, 0.8, 7, 0.4, '#7fa0d8', '#2c4c94', '#213c7c'];
const MIDDLE: Swell = [25, 1.6, 10, 1, '#8fd0ec', '#2a6cae', '#1f5590'];

function sea(stage: Stage, beat: number, [base, tall, long, speed, foam, face, under]: Swell, lift = 0) {
  for (let x = 0; x < WIDE; x += 1) {
    const at = (x + beat * speed) / long;
    const top = Math.round(base - lift - tall * (1 - 1.7 * Math.abs(Math.sin(at))) - Math.sin(at * 0.7 + beat * 0.12) * (0.7 + lift * 0.08));
    for (let y = Math.max(0, top); y < HIGH; y += 1) {
      const deep = y - top;
      const streak = deep % 6 === 4 && Math.sin(at * 3 + deep) > 0.2;
      stage.dot(x, y, deep === 0 || (deep === 1 && Math.abs(Math.sin(at)) < 0.25) ? foam : deep < 3 || streak ? face : under);
    }
  }
}

/** 最近的一层浪。涨起来的时候里面还叠着几层，成了一面大浪墙，墙里透出鬼火的光。 */
function surge(stage: Stage, beat: number, lift: number) {
  for (let i = 0; i < 4; i += 1) {
    const inks = i % 2 ? ['#a8e6f4', '#2a86b4', '#1a5c8a'] as const : ['#eafcff', '#2f97c4', '#1f6c9c'] as const;
    sea(stage, beat * (1 + i * 0.25) + i * 9, [27, 2 + i, 13 - i, 1.9, ...inks], lift - i * 9);
  }
  shine(stage, 26, 26, 24, GHOST, 0.6 * (ease(beat, 30, 38) - ease(beat, 38, 44)));
}

/** 从一点炸开、再落下来的水花或火星。 */
function spray(stage: Stage, x: number, y: number, age: number, count: number, wide: number, high: number, inks: readonly string[]) {
  for (let i = 0; i < count && age >= 0 && age < 16; i += 1) {
    const down = y - (0.4 + luck(i + 40) * 0.6) * high * age + 0.16 * age * age;
    stage.box(Math.round(x + (luck(i) - 0.5) * wide * age), Math.round(down), i % 3 ? 1 : 2, i % 4 ? 1 : 2, inks[i % inks.length]);
  }
}

const rail = (u: number) => (u < -15 ? -13 : u < 12 ? -8 : -8 - Math.round((u - 12) * 0.3));
const inHull = (u: number, v: number) => v >= rail(u) && v < 6 && u >= -26 + (v + 13) * 0.2 && u <= 25 - Math.max(0, v + 11) * 0.7;

function hull(stage: Stage, at: Spot) {
  over(-28, 26, -13, 5, (u, v) => {
    if (!inHull(u, v)) return;
    const deep = v - rail(u);
    const rim = deep === 1 || !inHull(u - 1, v) || !inHull(u + 1, v);
    const seam = (v + 30) % 3 === 0 || (u + 60 + ((v + 30) % 6 > 2 ? 4 : 0)) % 9 === 0;
    const slime = deep < 2 + luck(u + 90) * 4 && luck(u) > 0.55;
    stage.dot(...at(u, v), deep === 0 ? '#e0b488' : rim ? EDGE : slime ? '#3fae86' : seam ? '#3d2738' : v < -5 ? '#94685e' : v < -1 ? '#784f56' : '#5c3c4c');
  });
  // 炮窗和船尾的窗，里面亮着鬼火。
  for (const [left, top] of [[-23, -10], [-19, -10], [-11, -4], [-4, -4], [3, -4], [10, -4]]) {
    over(0, 3, 0, 3, (u, v) => stage.dot(...at(left + u, top + v), u % 3 === 0 || v % 3 === 0 ? EDGE : v === 1 ? '#baffd2' : GHOST));
  }
}

/** 一面兜着风的破帆：中间鼓、下边碎，还有几个洞。 */
function sail(stage: Stage, at: Spot, left: number, top: number, wide: number, high: number, beat: number, inkAt: (u: number, v: number) => string) {
  const inside = (u: number, v: number) => u >= 0 && u < wide && v >= 0 && v < high - Math.floor(luck(u + wide) * 4) && luck(Math.floor(u / 2) * 7 + v * 13 + wide) < 0.965;
  over(0, wide - 1, 0, high - 1, (u, v) => {
    const puff = Math.round(3 * Math.sin((Math.PI * v) / high) + 0.5 * Math.sin(beat * 0.6 + v * 0.5));
    const rim = !inside(u - 1, v) || !inside(u + 1, v) || !inside(u, v - 1) || !inside(u, v + 1);
    if (inside(u, v)) stage.dot(...at(left + u + puff, top + v), rim ? EDGE : inkAt(u, v));
  });
}

/** 桅杆、帆、骷髅旗。后面那面帆就是他床上的被子。 */
function rigging(stage: Stage, at: Spot, beat: number) {
  for (const mast of [-8, -21]) over(-1, 2, -27, -9, (u, v) => stage.dot(...at(mast + u, v), [EDGE, '#c08a68', '#6e4650', EDGE][u + 1]));
  for (let i = 0; i <= 26; i += 1) stage.dot(...at(-6 + i, -25 + Math.round(i * 0.55)), '#8d86a8');
  sail(stage, at, -17, -22, 17, 15, beat, (u, v) => (EMBLEM[v - 3]?.[u - 5] === 'k' ? '#2a2038' : u < 3 ? '#7f9fa6' : u > 12 || v < 3 ? '#e9f7ea' : '#b9d6cd'));
  sail(stage, at, -27, -20, 11, 8, beat, (u, v) => (v < 2 ? INKS.w : u % 4 === 2 && v % 3 === 0 ? INKS.y : INKS.u));
  over(0, 8, 0, 5, (u, v) => stage.dot(...at(-20 + u, -25 + v + Math.round(Math.sin(beat * 0.6 - u * 0.3) * 0.55)), FLAG[v][u] === 'w' ? INKS.w : EDGE));
}

/** 灯笼里的绿色鬼火，strong 越大烧得越旺。 */
function lamp(stage: Stage, [x, y]: [number, number], beat: number, strong: number) {
  shine(stage, x, y, 7 + strong * 3, GHOST, 0.45 + strong * 0.25 + (beat % 4 < 2 ? 0 : 0.08));
  stage.art(x - 2, y - 2, ['.###.', '#GGG#', '#GWG#', '#WWW#', '.###.'], { G: GHOST, W: '#eafff0' });
  for (let up = 0; up < 2 + strong * 2; up += 1) stage.dot(x - (beat % 4 < 2 ? 0 : 1) + (up % 2), y - 3 - up, up ? GHOST : '#eafff0');
}

/** 小人外面留一圈边，和背景分开。 */
function actor(stage: Stage, id: number, at: Spot, rim: string, flip = false) {
  const inks = figureInks(id);
  for (const [a, b] of [[-1, 0], [1, 0], [0, -1], [0, 1], [0, 0]]) {
    over(0, SIDE - 1, 0, SIDE - 1, (u, v) => {
      const ink = inks[v * SIDE + (flip ? SIDE - 1 - u : u)];
      const [x, y] = at(u - SIDE / 2, v - SIDE / 2);
      if (ink) stage.dot(x + a, y + b, a || b ? rim : ink);
    });
  }
}

/** 鲨鱼带着水花从浪里跃过船身，头先朝上再朝下。 */
function leap(stage: Stage, beat: number) {
  const part = (beat - 66) / 19;
  if (part < 0 || part > 1) return;
  for (let back = part - 0.03, i = 0; back > 0 && i < 12; back -= 0.02, i += 1) {
    stage.box(Math.round(-10 + back * 42 - luck(i) * 5), Math.round(40 - 100 * back * (1 - back) + luck(i + 9) * 6), 1 + (i % 2), 1, FOAM[i % 2]);
  }
  actor(stage, SHARK, turning(Math.round(-6 + part * 42), Math.round(38 - 100 * part * (1 - part)), (part - 0.5) * 1.5), '#a9dcf4', true);
}

/** 桶里喷出来的金币，冲到天上再像雨一样落下来。 */
function fountain(stage: Stage, x: number, y: number, beat: number) {
  const thick = 3.4 * ease(beat, 89, 92) * (1 - ease(beat, 99, 103));
  for (let v = 0; v < y && thick > 0.4; v += 1) {
    const half = Math.round(thick * (0.6 + (y - v) / 14) + Math.sin(v * 1.1 + beat * 2) * 0.6);
    for (let u = -half; u <= half; u += 1) stage.dot(x + u, v, Math.abs(u) === half ? INKS.o : (v + beat * 3 + u * u) % 5 < 2 ? INKS.w : INKS.y);
  }
  for (let i = 0; i < 64; i += 1) {
    const age = beat - 89 - i * 0.17;
    if (age < 0) return;
    const [along, down] = [Math.round(x + (luck(i + 200) - 0.42) * 4.6 * age), Math.round(y - (1.7 + luck(i) * 0.9) * age + 0.14 * age * age)];
    if (i % 9 === 0) coin(stage, along - 2, down - 2);
    else stage.box(along, down, (beat + i) % 4 < 2 ? 2 : 1, 2, [INKS.y, INKS.Y, INKS.o][i % 3]);
  }
}

/** 一团带尖角的火。 */
function burst(stage: Stage, x: number, y: number, size = 0) {
  over(-size, size, -size, size, (u, v) => {
    const part = Math.hypot(u, v) / (size * (0.5 + 0.5 * Math.abs(Math.cos(Math.atan2(v, u) * 3.5 + size)) ** 2));
    if (part < 1) stage.dot(x + u, y + v, part < 0.4 ? INKS.w : part < 0.62 ? INKS.Y : part < 0.82 ? INKS.y : INKS.o);
  });
}

/** 炮弹拖着火飞向月亮，打中以后炸开，炮口留一团烟。 */
function shot(stage: Stage, beat: number, from: readonly [number, number], to: readonly [number, number]) {
  const age = beat - FIRE;
  for (let i = 0; i < 9 && age > 1 && age < 11; i += 1) {
    const size = Math.round(2.4 - Math.max(0, age - 4) * 0.35 + luck(i));
    const [x, y] = [from[0] + Math.round((luck(i) - 0.2) * age * 1.4), from[1] - Math.round(luck(i + 5) * age * 0.8)];
    over(-size, size, -size, size, (u, v) => { if (Math.hypot(u, v) <= size) stage.dot(x + u, y + v, v < 0 ? '#b9b2cc' : '#7f7899'); });
  }
  burst(stage, from[0], from[1], [8, 11, 8, 4][age]);
  for (let i = 5; i >= 0 && age >= 0 && beat < HIT; i -= 1) {
    const part = Math.max(0, (age + 1 - i * 0.35) / (HIT - FIRE));
    const [x, y, size] = [Math.round(from[0] + (to[0] - from[0]) * part), Math.round(from[1] + (to[1] - from[1]) * part), 2 - (i >> 1)];
    over(-size, size, -size, size, (u, v) => { if (Math.hypot(u, v) < size + 0.4) stage.dot(x + u, y + v, i ? [INKS.y, INKS.o, INKS.r][i >> 1] : INKS.w); });
  }
  burst(stage, to[0], to[1], [5, 11, 14, 12, 7][beat - HIT + 1]);
  spray(stage, to[0], to[1], beat - HIT, 46, 5, 2.6, [INKS.y, INKS.o, INKS.Y, '#9dffc4']);
}

/** 船在哪、翘多少：先从浪里斜着冲出来，拍下去，再随浪起伏，开炮前镜头推向月亮。 */
function sailing(beat: number): Spot {
  const [down, calm] = [ease(beat, 54, 62), ease(beat, 60, 68)];
  const kick = ease(beat, FIRE - 1, FIRE + 1) * (1 - ease(beat, FIRE + 2, FIRE + 10));
  const x = 23 + 6 * ease(beat, 48, 62) - 24 * ease(beat, 106, 118) - 3 * kick;
  const plunge = 2 * Math.sin(Math.PI * calm) + 3 * ease(beat, 84, 90) * (1 - ease(beat, 104, 112));
  const y = 60 - 30 * ease(beat, 37, 52) - 4 * down + plunge + calm * Math.sin(beat * 0.3);
  return turning(Math.round(x), Math.round(y), -0.58 * (1 - down) + calm * 0.05 * Math.sin(beat * 0.3 + 1) - 0.12 * kick);
}

function voyage(stage: Stage, beat: number, hop: number) {
  const ghost = ease(beat, HIT, HIT + 4);
  const [mx, my] = [Math.round(48 - 2 * ease(beat, 106, 118)), 11];
  const at = sailing(beat);
  night(stage, mx, my, ghost);
  clouds(stage, beat * 1.2, 9, blend('#3a4684', '#14705e', ghost), blend('#8f98d0', GHOST, ghost));
  clouds(stage, beat * 2.4 + 40, 19, blend('#27306a', '#0e5a4e', ghost), blend('#6d78b8', '#2fb088', ghost));
  sea(stage, beat, FAR);
  if (beat > HIT) skull(stage, mx, my, beat, [0, 1, 2, 3, 3, 2, 1, 0][beat % 8]);
  sea(stage, beat, MIDDLE);
  rigging(stage, at, beat);
  const [bx, by] = at(-5, -8);
  const pop = ease(beat, 84, 89) * (1 - ease(beat, 103, 108));
  if (beat < FIRE + 9) fountain(stage, bx, by - 9, beat);
  if (pop) {
    shine(stage, bx, by - 9, 22, '#ffb83a', 0.6 * ease(beat, 89, 93) * (1 - ease(beat, 99, 105)));
    actor(stage, BARREL, turning(bx, by + 9 - Math.round(pop * 11) + (beat > 89 && beat < 101 ? beat % 2 : 0), 0), '#ffe9a0');
  }
  stick(stage, ...at(22, -11), ...at(32, -15), '#c08a68');
  const flash = [0.2, 0.5, 0.55, 0.42, 0.3, 0.2, 0.1][beat - FIRE + 1] ?? 0;
  over(0, 11, 0, 5, (u, v) => { if (GUN[v][u] !== '.') stage.dot(...at((flash > 0.2 ? 14 : 16) + u, -8 + v), INKS[GUN[v][u]] ?? EDGE); });
  hull(stage, at);
  const charge = ease(beat, 108, 117) * (1 - ease(beat, 121, 126));
  lamp(stage, at(-15, -14), beat, charge);
  lamp(stage, at(32, -11), beat + 1, charge);
  const muzzle = at(29, -6);
  shine(stage, muzzle[0], muzzle[1], 46, '#ffb04a', flash);
  shot(stage, beat, muzzle, [mx, my]);
  // 骷髅笑着吐出来的一串鬼火，往船这边飘。
  for (let i = 0, age = beat - HIT - 5; i < 6 && age >= 0; i += 1, age -= 2.4) {
    stage.art(Math.round(mx - 8 - age * 2), Math.round(my + 5 - age * 0.3 + Math.sin(age * 0.5 + i) * 4), WISP, { g: GHOST, w: '#eafff0' }, i % 2 > 0);
  }
  const cheer = (beat > 90 && beat < 103) || (beat > 129 && beat < 142) ? [0, 1, 2, 1][beat % 4] : 0;
  const [fx, fy] = at(11, -8);
  const hand = fy - 6 - hop - cheer;
  actor(stage, GAWU, turning(fx, hand - 2, 0), flash ? '#ffd27a' : '#6a74bc');
  stick(stage, fx + 7, hand, fx + 14, hand - 5, INKS.w);
  stage.box(fx + 6, hand, 2, 2, INKS.y);
  spray(stage, 40, 26, beat - 44, 26, 3.4, 2.4, FOAM);
  spray(stage, 49, 26, beat - 60, 44, 4.4, 2.8, FOAM);
  leap(stage, beat);
}

/** 平常那张床，跟着浪一起晃。 */
function bed(stage: Stage, beat: number, lift: number, poke?: number) {
  const usual = new Stage();
  const rough = ease(beat, 24, 32) - ease(beat, 151, 158);
  asUsual('pirates', usual, beat, poke);
  over(0, WIDE - 1, 0, HIGH - 1, (x, y) => stage.dot(x, y - Math.round(lift + rough * (1.6 + 2.2 * Math.sin(x * 0.09 + beat * 0.45))), usual.cells[y * WIDE + x]));
}

export const ghostship: Scene = {
  id: 'ghostship',
  name: { zh: '海盗王嘎呜梦见床变成幽灵船，一炮把月亮打成了大骷髅', en: 'King Gawu dreams his bed into a ghost ship and shoots the moon into a giant skull' },
  season: 'winter',
  from: 'pirates',
  beats: 160,
  still: 132,
  draw(stage, beat, poke) {
    if (beat < 24 || beat > 157) return asUsual('pirates', stage, beat, poke);
    // 两头各有一道大浪盖过来，床和船在浪后面换。
    const lift = 34 * (ease(beat, 30, 38) - ease(beat, 39, 50) + ease(beat, 141, 148) - ease(beat, 149, 156));
    const open = ease(beat, 24, 34) - ease(beat, 152, 158);
    const scene = new Stage();
    if (beat < 38 || beat > 148) {
      const sink = 5 * (1 - ease(beat, 25, 32) + ease(beat, 151, 158));
      const ride = beat < 38 ? lift * 0.5 : 0;
      night(scene, 48, 11, 0);
      sea(scene, beat, FAR, -sink);
      sea(scene, beat, MIDDLE, -sink);
      bed(scene, beat, ride, poke);
      surge(scene, beat, lift - sink);
      if (open < 1) bed(stage, beat, ride, poke);
    } else {
      voyage(scene, beat, [0, 2, 3, 4, 4, 3, 2, 0][(poke ?? 0) & 7]);
      surge(scene, beat, lift);
    }
    backdrop(stage, (x, y) => scene.cells[y * WIDE + x], open);
    // 点一下，海里窜起一排鬼火。
    for (let i = 0; i < 9 && poke !== undefined; i += 1) {
      const y = 27 - Math.round(poke * (1 + luck(i) * 0.9)) + (i % 3);
      stage.art(5 + i * 6 + Math.round(Math.sin(poke * 0.7 + i)), y, WISP, { g: GHOST, w: '#eafff0' }, (poke + i) % 4 < 2);
    }
  },
};
