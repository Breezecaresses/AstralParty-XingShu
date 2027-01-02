import type { Cells } from './cells.ts';
import { PARTS } from './look.ts';

/** 一个 CSS 像素是几个实际像素。 */
export const pixelsPerCss = () => window.devicePixelRatio || 1;
export const sizeOf = (part: number) => Math.max(1, Math.round(part));

export interface Fit {
  /** 一格几个实际像素。even 时是整数，不然要先放大再缩小，每一格才一样宽。 */
  cell: number;
  even: boolean;
  /** 画布比球的左上角偏多少，和一边多长，都是整数个实际像素。 */
  left: number;
  top: number;
  wide: number;
  /** 格子纸在画布里从哪里画起。 */
  inset: number;
}

/** 21 份那一格有 part 个实际像素时，这张格子纸怎么放。 */
export function fitOf({ side, margin, wide }: Pick<Cells, 'side' | 'margin' | 'wide'>, part: number): Fit {
  const exact = (part * PARTS) / side;
  const whole = Math.max(1, Math.round(exact));
  if (Math.abs(whole - exact) <= exact * 0.05) {
    // 格子加起来差一点到 21 份：左右居中，下边对齐。
    const over = part * PARTS - side * whole;
    return { cell: whole, even: true, left: Math.round(over / 2) - margin * whole, top: over - margin * whole, wide: wide * whole, inset: 0 };
  }
  const from = -Math.ceil(margin * exact);
  const inset = -from - margin * exact;
  return { cell: exact, even: false, left: from, top: from, wide: Math.ceil(inset + wide * exact), inset };
}

/** 一个点一格的小图，和它放大以后的。只在画的那一下用，大家共用。 */
let small: HTMLCanvasElement | undefined;
let large: HTMLCanvasElement | undefined;

function pictureOf(cells: Cells): HTMLCanvasElement {
  const canvas = (small ??= document.createElement('canvas'));
  canvas.width = canvas.height = cells.wide;
  const data = new ImageData(cells.wide, cells.wide);
  cells.ink.forEach((colour, i) => {
    if (colour < 0) return;
    data.data.set([colour >> 16, (colour >> 8) & 255, colour & 255, 255], i * 4);
  });
  canvas.getContext('2d')?.putImageData(data, 0, 0);
  return canvas;
}

function draw(canvas: HTMLCanvasElement, from: HTMLCanvasElement, at: number, wide: number, smooth: boolean) {
  const ctx = canvas.getContext('2d');
  if (!ctx) return;
  ctx.imageSmoothingEnabled = smooth;
  ctx.imageSmoothingQuality = 'high';
  ctx.drawImage(from, at, at, wide, wide);
}

/** 画到画布上，画布上一个点就是屏幕上一个点。 */
export function blit(canvas: HTMLCanvasElement, cells: Cells, part: number) {
  const { cell, even, wide, inset } = fitOf(cells, part);
  // 改大小也会清空。
  canvas.width = canvas.height = wide;
  let picture = pictureOf(cells);
  if (!even) {
    large ??= document.createElement('canvas');
    large.width = large.height = cells.wide * Math.ceil(cell);
    draw(large, picture, 0, large.width, false);
    picture = large;
  }
  draw(canvas, picture, inset, cells.wide * cell, !even);
}
