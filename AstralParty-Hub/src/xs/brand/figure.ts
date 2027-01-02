import heroes from '../web/figures/heroes.generated.json' with { type: 'json' };
import { EDGE, EMPTY, pictureOf } from '../web/figures/draw.ts';

/** 星枢的标志：恋的像素小人，16 格见方，透明底。图标文件由 tools/export_brand_icons.py 照同一份数据画。 */
export const BRAND_HERO = 107;
/** 标志的描边。不管放在什么底色上都是这一种，和图标文件一致。 */
export const BRAND_INK = '#15121f';
export const SIDE = 16;

/** 一个角色每一格的颜色，从左上角一行一行往下，空着的是空的。 */
export function inksOfHero(id: number): string[] {
  const { colours, cells } = pictureOf((heroes as Record<string, string>)[id]);
  return cells.map((cell) => (cell === EMPTY ? '' : cell === EDGE ? BRAND_INK : `#${colours[cell]}`));
}

/** 标志画成 SVG 路径，一种颜色一段。 */
export const BRAND_PATHS: readonly [colour: string, path: string][] = (() => {
  const paths = new Map<string, string>();
  inksOfHero(BRAND_HERO).forEach((ink, i) => {
    if (ink) paths.set(ink, `${paths.get(ink) ?? ''}M${i % SIDE} ${Math.floor(i / SIDE)}h1v1h-1z`);
  });
  return [...paths];
})();
