import { BRAND_INK, inksOfHero, SIDE } from '../../brand/figure';
import { CAST, CELL, sceneAt, WINDOW } from './scene';

const INKS = new Map(CAST.map(([, hero]) => [hero, inksOfHero(hero)]));
const GOLD = '#ffc83d';
const GOLD_DEEP = '#d9941a';
const STAND_TOP = 200;

/** 把第 t 毫秒画到画布上。scale 是一个像素占屏幕上几个点。每一格的边都落在整点上，不会糊，也没有缝。 */
export function paintSplash(ctx: CanvasRenderingContext2D, t: number, scale: number) {
  const { alpha, stand, hero, x, y, width, height } = sceneAt(t);
  const at = (value: number) => Math.round(value * scale);
  const box = (colour: string, left: number, top: number, right: number, bottom: number) => {
    ctx.fillStyle = colour;
    ctx.fillRect(at(left), at(top), at(right) - at(left), at(bottom) - at(top));
  };
  ctx.clearRect(0, 0, ctx.canvas.width, ctx.canvas.height);

  if (stand) {
    const left = (WINDOW - stand * CELL) / 2;
    const right = WINDOW - left;
    const row = (n: number) => STAND_TOP + n * CELL;
    box(BRAND_INK, left + CELL, row(0), right - CELL, row(4));
    box(BRAND_INK, left, row(1), right, row(3));
    box(GOLD, left + CELL, row(1), right - CELL, row(2));
    box(GOLD_DEEP, left + CELL, row(2), right - CELL, row(3));
  }

  INKS.get(hero)?.forEach((ink, i) => {
    if (!ink) return;
    const column = i % SIDE;
    const line = Math.floor(i / SIDE);
    box(ink, x + (column * width) / SIDE, y + (line * height) / SIDE, x + ((column + 1) * width) / SIDE, y + ((line + 1) * height) / SIDE);
  });

  // 整张一起淡入，叠着的地方才不会透出来。
  if (alpha < 1) {
    ctx.save();
    ctx.globalCompositeOperation = 'destination-in';
    ctx.globalAlpha = alpha;
    ctx.fillRect(0, 0, ctx.canvas.width, ctx.canvas.height);
    ctx.restore();
  }
}
