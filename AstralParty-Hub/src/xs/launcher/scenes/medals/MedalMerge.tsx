import { useEffect, useRef } from 'react';
import { createPortal } from 'react-dom';
import { useScheme } from '../../../scheme';
import type { Medal } from './books';
import { coinSide } from './coin';
import { coinSheet, fit, putCoin, raysSheet, stamp, stampTurned } from './draw';
import { fireworksAt, flyAt, MERGE, mergeAt } from './parade';
import './medals.css';

/** 先让人看清架子上的，再飞起来，毫秒。 */
const WAITS = 500;

/** 一段字折成了哪几行，x、y 是每一行的正中间。 */
function linesOf(one: HTMLElement): Array<{ text: string; x: number; y: number }> {
  const lines: Array<{ text: string; left: number; right: number; top: number; bottom: number }> = [];
  const text = one.firstChild;
  if (!(text instanceof Text)) return [];
  const range = document.createRange();
  for (let i = 0; i < text.length; i += 1) {
    range.setStart(text, i);
    range.setEnd(text, i + 1);
    const [box] = range.getClientRects();
    if (!box?.width) continue;
    const last = lines[lines.length - 1];
    // 字的框比行高还高，上下两行的框叠着一点，所以看中间。
    if (last && (box.top + box.bottom) / 2 < last.bottom) Object.assign(last, { text: last.text + text.data[i], right: box.right });
    else lines.push({ text: text.data[i], left: box.left, right: box.right, top: box.top, bottom: box.bottom });
  }
  return lines.map(({ text: words, left, right, top, bottom }) => ({ text: words, x: (left + right) / 2, y: (top + bottom) / 2 }));
}

/**
 * 一批集齐：架子上的飞起来，绕着合成右边那枚大的。盖在页面上面，不挡点击，点一下、按一下键就收掉。
 * 架子上的换成了剪影，飞的是画在这里的；shelf 是那块台子，stage 是右边放大奖章的深色块。
 * 合到一起的那一下叫 onMeet，闪白正好盖住架子上的亮回来。
 */
export default function MedalMerge({ medals, large, shelf, stage, onMeet, onDone }: { medals: readonly Medal[]; large: Medal; shelf: HTMLElement; stage: HTMLElement; onMeet: () => void; onDone: () => void }) {
  const { scheme } = useScheme();
  const canvas = useRef<HTMLCanvasElement>(null);
  const done = useRef(onDone);
  const meet = useRef(onMeet);
  useEffect(() => {
    done.current = onDone;
    meet.current = onMeet;
  });

  useEffect(() => {
    const box = canvas.current;
    const ink = box?.getContext('2d');
    const big = stage.querySelector('canvas');
    const page = shelf.closest('.xs-shell-content');
    if (!box || !ink || !big || !page) return done.current();
    const words = [...stage.querySelectorAll<HTMLElement>('h2, p')];
    const flying = medals.flatMap((medal) => {
      const from = shelf.querySelector(`[data-coin="${medal.id}"]`);
      return from ? [{ from, face: coinSheet(medal) }] : [];
    });
    const coin = coinSheet(large);
    const rays = raysSheet();
    const start = performance.now();
    let frame = 0;
    let met = false;
    let cachedWords: Array<{ color: string; fontWeight: string; fontSize: number; fontFamily: string; lines: Array<{ text: string; dx: number; dy: number }> }> | undefined;
    // 整块台子都要在眼前，不然第一层是从顶栏底下飞出来的。换页时外壳会先滚回最上面，所以晚一帧。
    const rolls = requestAnimationFrame(() => {
      const [view, own] = [page.getBoundingClientRect(), shelf.getBoundingClientRect()];
      if (own.top < view.top || own.bottom > view.bottom) shelf.scrollIntoView({ block: 'center' });
    });
    const finish = (event?: Event) => {
      if (event instanceof KeyboardEvent && event.repeat) return;
      done.current();
    };
    const onHide = () => {
      if (document.hidden) done.current();
    };
    const draw = () => {
      const t = performance.now() - start - WAITS;
      if (t >= MERGE.ends) return finish();
      frame = requestAnimationFrame(draw);
      const dpr = fit(box);
      if (!box.width || !box.height) return;
      ink.setTransform(1, 0, 0, 1, 0, 0);
      ink.clearRect(0, 0, box.width, box.height);
      ink.save();
      // 只画在能滚动的这一块里，不画到顶栏上。
      const view = page.getBoundingClientRect();
      ink.beginPath();
      ink.rect(view.left * dpr, view.top * dpr, view.width * dpr, view.height * dpr);
      ink.clip();
      ink.imageSmoothingEnabled = false;
      put(t, dpr);
      ink.restore();
    };
    const put = (t: number, dpr: number) => {
      // 页面可能正在滚，每次都重新量。
      const middle = (one: Element) => {
        const { left, top, width, height } = one.getBoundingClientRect();
        return { x: (left + width / 2) * dpr, y: (top + height / 2) * dpr, size: width * dpr };
      };
      const to = middle(big);
      big.style.visibility = t < MERGE.meets ? '' : 'hidden';
      if (t < MERGE.meets) {
        flying.forEach(({ from, face }, i) => {
          const at = middle(from);
          const { x, y, size, turn } = flyAt(Math.max(0, t), i, flying.length, at, to, box.height * 0.24);
          stampTurned(ink, face, x, y, at.size * size, turn);
        });
        return;
      }
      if (!met) {
        met = true;
        // 字改由这里画，页面上的先藏起来。只是看不见，读屏的人还念得到。
        for (const one of words) one.style.opacity = '0';
        meet.current();
      }
      const now = mergeAt(t);
      const cell = to.size / coinSide(large.art);
      const field = (one: HTMLElement) => {
        const { left, top, width, height } = one.getBoundingClientRect();
        ink.beginPath();
        ink.roundRect(left * dpr, top * dpr, width * dpr, height * dpr, parseFloat(getComputedStyle(one).borderTopLeftRadius) * dpr);
      };
      ink.save();
      field(stage);
      ink.clip();
      if (now.rays) stampTurned(ink, rays, to.x, to.y, rays.width * cell * now.rays, t * 0.038);
      ink.restore();
      putCoin(coin, large, { spin: now.spin });
      stamp(ink, coin, to.x, to.y, to.size * now.size);
      const stageRect = stage.getBoundingClientRect();
      const { width, height } = stageRect;
      for (const spark of fireworksAt(t, width * 0.62 * dpr, height * 0.6 * dpr, cell)) {
        if (!spark.alpha) continue;
        ink.fillStyle = spark.ink;
        ink.fillRect(Math.round(to.x + spark.x - spark.w / 2), Math.round(to.y + spark.y - spark.h / 2), Math.round(spark.w), Math.round(spark.h));
      }
      // 光从名字后面过：照页面上折好的几行再写一遍，描一圈边（按 stage 相对偏移缓存，避免每帧触发布局重算）。
      if (!cachedWords) {
        cachedWords = words.map((one) => {
          const { color, fontWeight, fontSize, fontFamily } = getComputedStyle(one);
          const lines = linesOf(one).map(({ text, x, y }) => ({ text, dx: x - stageRect.left, dy: y - stageRect.top }));
          return { color, fontWeight, fontSize: parseFloat(fontSize), fontFamily, lines };
        });
      }
      for (const one of cachedWords) {
        ink.font = `${one.fontWeight} ${one.fontSize * dpr}px ${one.fontFamily}`;
        ink.textAlign = 'center';
        ink.textBaseline = 'middle';
        ink.lineJoin = 'round';
        ink.lineWidth = 8 * dpr;
        ink.strokeStyle = '#0e0b15';
        ink.fillStyle = one.color;
        // 先描完所有的边，上一行的字才不会被下一行的边压住。
        for (const { text, dx, dy } of one.lines) ink.strokeText(text, (stageRect.left + dx) * dpr, (stageRect.top + dy) * dpr);
        for (const { text, dx, dy } of one.lines) ink.fillText(text, (stageRect.left + dx) * dpr, (stageRect.top + dy) * dpr);
      }
      if (!now.flash) return;
      ink.globalAlpha = now.flash;
      ink.fillStyle = '#ffffff';
      for (const one of [stage, shelf]) {
        field(one);
        ink.fill();
      }
      ink.globalAlpha = 1;
    };
    draw();
    window.addEventListener('pointerdown', finish, { capture: true });
    window.addEventListener('keydown', finish, { capture: true });
    document.addEventListener('visibilitychange', onHide);
    return () => {
      cancelAnimationFrame(frame);
      cancelAnimationFrame(rolls);
      window.removeEventListener('pointerdown', finish, { capture: true });
      window.removeEventListener('keydown', finish, { capture: true });
      document.removeEventListener('visibilitychange', onHide);
      big.style.visibility = '';
      for (const one of words) one.style.opacity = '';
    };
  }, [medals, large, shelf, stage]);

  return createPortal(
    <div className="xs-portal" data-xs-scheme={scheme} aria-hidden="true">
      <canvas ref={canvas} className="xs-medal-sky" />
    </div>,
    document.body,
  );
}
