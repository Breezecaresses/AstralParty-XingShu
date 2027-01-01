import heroes from '../../web/figures/heroes.generated.json' with { type: 'json' };
import monsters from '../../replay/monsters.generated.json' with { type: 'json' };
import portraits from '../../../pages/player/replay/replayMonsterPortraits.generated.json' with { type: 'json' };
import { inksOf, pictureOf } from '../../web/figures/draw.ts';

/** 底栏上的小场景有多少格：正好和启动栏一样高，一格三个像素。 */
export const WIDE = 60;
export const HIGH = 30;
/** 小人是 16×16 格。 */
export const SIDE = 16;

/** 描边。和小人自己的描边同一种颜色。 */
export const EDGE = '#0d0a14';

const known = new Map<number, string[]>();

/** 小人每一格的颜色，空着的是空字。底栏在浅色和夜间都是深色的，所以总用深色底上的那一份。 */
export function figureInks(id: number): string[] {
  const kept = known.get(id);
  if (kept) return kept;
  const image = portraits.find((one) => one.id === id)?.image;
  const text = (heroes as Record<string, string>)[id] ?? (image ? (monsters as Record<string, string>)[image] : undefined);
  if (!text) throw new Error(`没有 ${id} 的小人`);
  const inks = inksOf(pictureOf(text), true);
  known.set(id, inks);
  return inks;
}

export interface FigureLook {
  /** 只画上面几行，下面的被桌子之类的挡住。 */
  rows?: number;
  flip?: boolean;
  /** 向右倒几个四分之一圈：1 是躺下，连着转就是打滚。 */
  turn?: number;
  /** 换掉几格，比如闭上眼睛。键是“列,行”，按没有翻转时的位置数。 */
  swap?: Record<string, string>;
}

/** 一张 60×30 格的画布，后画的盖住先画的。画到外面的不算。 */
export class Stage {
  readonly cells: string[] = new Array<string>(WIDE * HIGH).fill('');

  dot(x: number, y: number, ink: string) {
    if (ink && x >= 0 && x < WIDE && y >= 0 && y < HIGH) this.cells[y * WIDE + x] = ink;
  }

  /** 只画在还空着的地方，雪花、热气这些不盖住别的东西。 */
  behind(x: number, y: number, ink: string) {
    if (x >= 0 && x < WIDE && y >= 0 && y < HIGH && !this.cells[y * WIDE + x]) this.dot(x, y, ink);
  }

  box(x: number, y: number, wide: number, high: number, ink: string) {
    for (let row = 0; row < high; row += 1) for (let column = 0; column < wide; column += 1) this.dot(x + column, y + row, ink);
  }

  /** 照着几行字画：一个字一格，点是空着的，# 是描边，其余的查 inks。 */
  art(x: number, y: number, rows: readonly string[], inks: Record<string, string>, flip = false) {
    rows.forEach((row, down) => {
      const signs = flip ? [...row].reverse() : [...row];
      signs.forEach((sign, along) => {
        if (sign !== '.') this.dot(x + along, y + down, sign === '#' ? EDGE : inks[sign]);
      });
    });
  }

  figure(id: number, x: number, y: number, { rows = SIDE, flip = false, turn = 0, swap }: FigureLook = {}) {
    figureInks(id).forEach((ink, cell) => {
      const column = cell % SIDE;
      const row = Math.floor(cell / SIDE);
      if (row >= rows) return;
      let [along, down] = [flip ? SIDE - 1 - column : column, row];
      for (let i = 0; i < turn % 4; i += 1) [along, down] = [SIDE - 1 - down, along];
      this.dot(x + along, y + down, swap?.[`${column},${row}`] ?? ink);
    });
  }
}
