/** 谁能坐进球里：图鉴里的角色和怪物，每个是 16×16 格的小人。 */
import monsterPortraits from '../../../../pages/player/replay/replayMonsterPortraits.generated.json' with { type: 'json' };
import monsterRows from '../../../replay/monsters.generated.json' with { type: 'json' };
import { EDGE, EMPTY, pictureOf } from '../../../web/figures/draw.ts';
import heroRows from '../../../web/figures/heroes.generated.json' with { type: 'json' };
import { FIGURE_SIDE, hsl } from './cells.ts';

export interface BallFigure {
  id: number;
  monster: boolean;
  /** 角色和怪物没有官方的英文名资料，两种语言都写中文。 */
  name: { zh: string; en: string };
  /** 用到的颜色，0xRRGGBB。 */
  pal: number[];
  /** 每一格是第几种颜色，从左上角一行一行往下，-1 是空着的。 */
  px: Int16Array;
  /** 每一格的颜色，-1 是空着的。 */
  ink: Int32Array;
  /** 身上最显眼的颜色的色相，和它从亮到暗的四档。 */
  hue: number;
  light: number;
  mid: number;
  dark: number;
  darkest: number;
}

/** 名字和 gameCatalog.generated.json 一致。那份资料太大，球的窗口不整份载入。 */
const HEROES: readonly (readonly [id: number, name: string])[] = [
  [101, '帕露南'], [102, '芬妮'], [103, '阿兰娜'], [104, '小町'], [105, '派德曼'], [106, '帕帕拉'], [107, '恋'],
  [108, '米米'], [109, 'Z3000'], [110, '潘大猛'], [111, '墨影'], [112, '璐璐'], [113, '姬梦枫'], [114, '蓝海晴'],
  [115, '美咲'], [116, '娜蒂斯'], [117, '茉莉'], [118, '阿尔'], [119, '星魅琉华'], [120, '南希露'], [121, '凛'],
  [122, '梅加斯'], [123, '姬梦朝'], [124, '照'], [125, '摩西'], [126, '真梦梓'], [127, '邦妮'], [128, '玲玲'],
  [129, '赛克斯'], [130, '苍鲤'], [301, '超绝最可爱天使酱'], [302, '主播女孩'], [303, '吉尔·斯汀雷'], [304, '多萝西·海兹'],
  [305, '远野汉娜'], [306, '橘雪莉'], [307, '二阶堂希罗'], [308, '樱羽艾玛'],
];

/** 这里存的小人合并过相近的颜色，算出来的主色和游戏里不一样的，直接写上游戏里的。用 XingShu-Dev/tests/InGameHud/make_ball_paint.ps1 -Hues 算。 */
const HUES: Readonly<Record<number, number>> = {
  102: 29, 103: 262, 105: 278, 106: 347, 107: 230, 111: 50, 112: 164, 113: 308, 115: 347, 120: 177, 121: 31,
  124: 275, 125: 83, 127: 331, 128: 48, 130: 23, 301: 203, 302: 2, 305: 68, 306: 216, 307: 313, 308: 222,
  1071: 252,
};

const CELLS = FIGURE_SIDE * FIGURE_SIDE;
/** 恋，星枢的标志也是她。 */
const STANDBY = 107;

/** 占得最多的颜色。皮肤算得少，接近黑、白、灰的不算。 */
function mainHue(ink: Int32Array): number {
  const sums = new Map<number, [weight: number, hue: number]>();
  let best: [weight: number, hue: number] | undefined;
  for (const colour of ink) {
    if (colour < 0) continue;
    const r = ((colour >> 16) & 255) / 255;
    const g = ((colour >> 8) & 255) / 255;
    const b = (colour & 255) / 255;
    const high = Math.max(r, g, b);
    const low = Math.min(r, g, b);
    const l = (high + low) / 2;
    const d = high - low;
    if (d === 0 || l < 0.16 || l > 0.93) continue;
    const s = d / (1 - Math.abs(2 * l - 1));
    if (s < 0.22) continue;
    const sector = high === r ? (g - b) / d : high === g ? 2 + (b - r) / d : 4 + (r - g) / d;
    const h = (sector * 60 + 360) % 360;
    const weight = s * (1 - Math.abs(l - 0.55)) * (h > 8 && h < 42 && l > 0.7 ? 0.15 : 1);
    const part = Math.floor(h / 24 + 0.5) % 15;
    const sum = sums.get(part) ?? [0, 0];
    sums.set(part, sum);
    sum[0] += weight;
    sum[1] += h * weight;
    if (!best || sum[0] > best[0]) best = sum;
  }
  return best && best[0] > 1.2 ? Math.floor(best[1] / best[0] + 0.5) : 262;
}

function figure(id: number, name: string, ink: Int32Array, known?: number): BallFigure {
  const pal = [...new Set(ink)].filter((colour) => colour >= 0);
  const hue = known ?? mainHue(ink);
  return {
    id,
    monster: id >= 1000,
    name: { zh: name, en: name },
    pal,
    px: Int16Array.from(ink, (colour) => pal.indexOf(colour)),
    ink,
    hue,
    light: hsl(hue, 80, 78),
    mid: hsl(hue, 72, 62),
    dark: hsl(hue, 60, 46),
    darkest: hsl(hue, 55, 32),
  };
}

function stored(id: number, name: string, text: string): BallFigure {
  const { colours, cells } = pictureOf(text);
  const inks = colours.map((colour) => parseInt(colour, 16));
  return figure(id, name, Int32Array.from(cells, (cell) => (cell === EMPTY ? -1 : cell === EDGE ? 0 : inks[cell])), HUES[id]);
}

const heroes = HEROES.map(([id, name]) => stored(id, name, (heroRows as Record<string, string>)[id]));
/** 很多怪物只是数值不同，用同一张图的只留头一个。来帮忙的角色不在怪物的图里，前面已经有了。 */
const monsters = monsterPortraits.flatMap(({ id, name, image }, i) => {
  const text = (monsterRows as Record<string, string>)[image];
  return text && monsterPortraits.findIndex((one) => one.image === image) === i ? [stored(id, name, text)] : [];
});

/** 换小人时能选的：角色在前，怪物在后。 */
export const FIGURES: BallFigure[] = [...heroes, ...monsters];
const byId = new Map(FIGURES.map((one) => [one.id, one]));

const sent = new Map<number, { cells: string; figure: BallFigure }>();

/** 游戏发来了格子就照格子画，新出的小人也认得。一格六个十六进制数字，空着的是六个点。都认不出时是恋。 */
export function figureOf(id: number, cells?: string): BallFigure {
  const known = byId.get(id);
  if (cells && cells.length === CELLS * 6 && /^(?:[\da-f]{6}|\.{6})+$/iu.test(cells)) {
    const last = sent.get(id);
    if (last?.cells === cells) return last.figure;
    const ink = Int32Array.from({ length: CELLS }, (_, i) => (cells[i * 6] === '.' ? -1 : parseInt(cells.slice(i * 6, i * 6 + 6), 16)));
    const made = figure(id, known?.name.zh ?? '', ink);
    sent.set(id, { cells, figure: made });
    return made;
  }
  return known ?? byId.get(STANDBY)!;
}
