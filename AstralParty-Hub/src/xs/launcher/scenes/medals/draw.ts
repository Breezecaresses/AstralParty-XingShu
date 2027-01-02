import type { Medal } from './books.ts';
import { coinInks, coinSide, lockedInks, type Pose, pixelsOf } from './coin.ts';
import { type Move, standAt } from './parade.ts';

/* 成就页、合成和拿到奖章的演出共用的几张图。画布上一格一个点，放多大由用它的地方定。 */

export const sheet = (wide: number, high = wide) => Object.assign(document.createElement('canvas'), { width: wide, height: high });

const put = (canvas: HTMLCanvasElement, inks: Int32Array) => canvas.getContext('2d')?.putImageData(new ImageData(pixelsOf(inks), canvas.width), 0, 0);

/** canvas 的宽高是 coinSide(medal.art)。 */
export const putCoin = (canvas: HTMLCanvasElement, medal: Medal, pose?: Pose) => put(canvas, coinInks(medal.art, medal.tier, pose));

/** 还没拿到的。空位子没有 medal，隐藏的连剪影都不给。 */
export const putLocked = (canvas: HTMLCanvasElement, medal?: Medal) => put(canvas, lockedInks(medal?.art, medal?.tier, medal?.hidden));

/** 拿到了的一枚，先画好，用的时候再放大。 */
export function coinSheet(medal: Medal): HTMLCanvasElement {
  const canvas = sheet(coinSide(medal.art));
  putCoin(canvas, medal);
  return canvas;
}

const [PINK, VIOLET] = ['#a3154f', '#5b43a8'];
/** 奖章后面的光：十二道，粉紫相间，外面一圈是镂空的。画一次，用的时候转它。 */
export function raysSheet(): HTMLCanvasElement {
  const radius = 60;
  const canvas = sheet(2 * radius);
  const ink = canvas.getContext('2d');
  for (let y = 0; ink && y < 2 * radius; y += 1) {
    for (let x = 0; x < 2 * radius; x += 1) {
      const [dx, dy] = [x + 0.5 - radius, y + 0.5 - radius];
      const far = Math.hypot(dx, dy);
      if (far > radius || (far > radius * 0.55 && (x + y) % 2)) continue;
      const along = ((Math.atan2(dy, dx) / (2 * Math.PI)) * 12 + 12) % 1;
      if (along >= 0.5) continue;
      ink.fillStyle = along < 0.25 ? PINK : VIOLET;
      ink.fillRect(x, y, 1, 1);
    }
  }
  return canvas;
}

/** 把一张小图放大了画，(x, y) 是它的正中间。 */
export function stamp(ink: CanvasRenderingContext2D, image: HTMLCanvasElement, x: number, y: number, size: number) {
  ink.drawImage(image, Math.round(x - size / 2), Math.round(y - size / 2), Math.round(size), Math.round(size));
}

/** 转了 turn 度再画。 */
export function stampTurned(ink: CanvasRenderingContext2D, image: HTMLCanvasElement, x: number, y: number, size: number, turn: number) {
  ink.save();
  ink.translate(x, y);
  ink.rotate((turn * Math.PI) / 180);
  ink.drawImage(image, -size / 2, -size / 2, size, size);
  ink.restore();
}

/** 把一枚奖章摆成某个姿势画。(x, y) 是它站正时的正中间，cell 是一格几个点，要是整数。 */
export function stampCoin(ink: CanvasRenderingContext2D, coin: HTMLCanvasElement, x: number, y: number, cell: number, move: Move) {
  const size = coin.width * cell;
  if (!move.tilt && !move.squash) return stamp(ink, coin, x, y, size);
  const at = standAt(move, coin.width);
  ink.save();
  // 和 stamp 一样从整个的点量起，晃起来、停下来时才不会跳一下。
  ink.translate(Math.round(x - size / 2) + size / 2 + at.x * cell, Math.round(y - size / 2) + size / 2 + at.y * cell);
  ink.rotate(move.tilt ?? 0);
  ink.scale(at.wide, at.high);
  ink.drawImage(coin, -size / 2, -size / 2, size, size);
  ink.restore();
}

/** 盖住整个窗口的画布，按屏幕上的点算大小。返回一格网页像素有几个点。 */
export function fit(canvas: HTMLCanvasElement): number {
  const dpr = window.devicePixelRatio || 1;
  const [wide, high] = [Math.round(window.innerWidth * dpr), Math.round(window.innerHeight * dpr)];
  if (canvas.width !== wide || canvas.height !== high) Object.assign(canvas, { width: wide, height: high });
  return dpr;
}
