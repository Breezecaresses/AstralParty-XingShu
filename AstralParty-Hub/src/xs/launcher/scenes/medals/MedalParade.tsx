import { useCallback, useEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { useScheme } from '../../../scheme';
import { useDot } from '../../../web/figures/Figure';
import { CALM, useMedia } from '../../../web/useMedia';
import { facing, watchHands } from '../watching';
import { type Medal, tellingOf } from './books';
import { medalCase, tallyOf, tell, untell, useMedalCase } from './case';
import { coinSide, tierInk } from './coin';
import { cellOf, ShelfCoin } from './MedalCoin';
import { coinSheet, fit, putCoin, raysSheet, stampCoin, stampTurned } from './draw';
import { PARADE, paradeAt, POP, popAt, popLeaves, popPlace, popSizes } from './parade';
import { useMedalPops } from './waiting';
import './medals.css';

interface News {
  medal: Medal;
  line: string;
}

/** 人看着、没有别的挡着，连着几次都是才演。先让场景把点一下的反应演完。 */
const [LOOKS, EVERY] = [5, 300];
/** 启动器刚打开时多等一会儿：看满三秒才记下今天这个场景，等它记完，和补发的一起演。 */
const [OPENING, LONGER] = [10_000, 14];
/** 手停了这么久才演，毫秒。正在点小场景的人，会把刚开演的点掉。 */
const PAUSE = 1000;
/** 安静的那一行留多久，毫秒。 */
const STAYS = 7000;

const clear = () => facing() && !document.querySelector('.pcl-splash-overlay, .xs-spot[data-open]');
/** 演着的时候打开了对话框，或者小猫的面板。 */
const covered = () => document.querySelector('dialog[open], [aria-modal="true"], .xs-spot[data-open]') !== null;

/** 拿到了奖章，在启动栏所在的页面上演一次。waits 是现在不合适，先留着。 */
export default function MedalParade({ waits, zh }: { waits: boolean; zh: boolean }) {
  const { untold } = useMedalCase();
  const { scheme } = useScheme();
  const calm = useMedia(CALM);
  const [pops] = useMedalPops();
  const [news, setNews] = useState<News>();
  // 取走了，还没让人看清。
  const unread = useRef(false);
  const due = pops && untold.length > 0 && !waits && !news;
  const read = useCallback(() => { unread.current = false; }, []);
  const end = useCallback(() => {
    if (unread.current) untell();
    unread.current = false;
    setNews(undefined);
  }, []);
  // 换到没有启动栏的页面，也是演到这里为止。
  useEffect(() => end, [end]);

  useEffect(() => {
    if (!due) return undefined;
    const enough = performance.now() < OPENING ? LONGER : LOOKS;
    const hands = watchHands();
    let looks = 0;
    const timer = window.setInterval(() => {
      looks = clear() ? looks + 1 : 0;
      if (looks < enough || hands.busy(PAUSE)) return;
      const told = tell();
      if (!told) return;
      unread.current = true;
      const { all, had } = tallyOf(medalCase());
      const { tier } = tellingOf(told.medal, true, zh);
      const rest = told.others ? (zh ? `另有 ${told.others} 枚` : `and ${told.others} more`) : zh ? `第 ${had} 枚` : `Medal ${had} of ${all}`;
      setNews({ medal: told.medal, line: `${tier} · ${rest}` });
    }, EVERY);
    return () => {
      window.clearInterval(timer);
      hands.stop();
    };
  }, [due, zh]);

  // 收起窗口时时间照走，回来就演完了，所以没看清的先放回去。
  useEffect(() => {
    if (!news) return undefined;
    const hide = () => { if (document.hidden && unread.current) end(); };
    document.addEventListener('visibilitychange', hide);
    return () => document.removeEventListener('visibilitychange', hide);
  }, [news, end]);

  const name = news && tellingOf(news.medal, true, zh).name;
  // 普通和稀有的，只在启动栏上方跳出来；传说和大奖章才演满整个窗口。
  const Play = news && news.medal.tier < 3 ? Pop : Show;
  return (
    <>
      <span className="xs-sr" role="status">{news && (zh ? `获得奖章：${name}。${news.line}` : `Medal earned: ${name}. ${news.line}`)}</span>
      {news && name && createPortal(
        calm
          ? <Quiet news={news} name={name} hurry={waits} scheme={scheme} onRead={read} onDone={end} />
          : <Play news={news} name={name} hurry={waits} scheme={scheme} onRead={read} onDone={end} />,
        document.body,
      )}
    </>
  );
}

interface Showing {
  news: News;
  name: string;
  hurry: boolean;
  scheme: 'light' | 'dark';
  /** 看得清了。 */
  onRead: () => void;
  onDone: () => void;
}

/** 系统设置了减少动态效果：启动栏上方安静的一行。 */
function Quiet({ news, name, hurry, scheme, onRead, onDone }: Showing) {
  useEffect(() => { if (hurry) onDone(); }, [hurry, onDone]);
  useEffect(() => {
    const timers = [window.setTimeout(onRead, PARADE.named), window.setTimeout(onDone, STAYS)];
    return () => timers.forEach((timer) => window.clearTimeout(timer));
  }, [onRead, onDone]);
  const dot = useDot();
  const [bottom] = useState(() => window.innerHeight - (document.querySelector('.xs-dock')?.getBoundingClientRect().top ?? window.innerHeight) + 12);
  return (
    <div className="xs-portal" data-xs-scheme={scheme} aria-hidden="true">
      <div className="xs-medal-quiet" style={{ bottom }}>
        <ShelfCoin medal={news.medal} lit cell={cellOf(1, dot)} />
        <span>
          <strong style={{ color: tierInk(news.medal.tier) }}>{name}</strong>
          {news.line}
        </span>
      </div>
    </div>
  );
}

const [EDGE, PANEL, YELLOW, WHITE, DARK, DEEP] = ['#0e0b15', '#221e2e', '#ffc83d', '#ffffff', '#14111c', '#a3154f'];

/** 画布上写字的字体。 */
function fontsOf(box: HTMLCanvasElement) {
  const { fontFamily } = getComputedStyle(box);
  return (size: number, weight = 900) => `${weight} ${size}px ${fontFamily}`;
}

/** 名字板由外到里三层：颜色，比板大出多少，圆角。 */
const LAYERS = [[EDGE, 3, 14], ['#4a4262', 1.5, 13], [PANEL, 0, 12]] as const;

/** 从启动栏后面跳出来，报上名字，再沉回去。只占启动栏上方的一小块，不挡点击，点别处也照样演完；要启动游戏了，或者上面要放对话框了，才提前走。 */
function Pop({ news, name, hurry, scheme, onRead, onDone }: Showing) {
  const canvas = useRef<HTMLCanvasElement>(null);
  const leave = useRef<() => void>(undefined);
  useEffect(() => { if (hurry) leave.current?.(); }, [hurry]);

  useEffect(() => {
    const box = canvas.current;
    const ink = box?.getContext('2d');
    if (!box || !ink) return onDone();
    const { medal, line } = news;
    const fontOf = fontsOf(box);
    const linesOf = (side: number) => {
      const { name: large, nameY, line: small, lineY } = popSizes(side);
      return [
        { text: name, size: large, weight: 900, fill: tierInk(medal.tier), y: nameY },
        { text: line, size: small, weight: 400, fill: WHITE, y: lineY },
      ];
    };
    for (const { text, size, weight } of linesOf(0)) document.fonts?.load(fontOf(size, weight), text).catch(() => {});
    const coin = coinSheet(medal);
    const start = performance.now();
    let frame = 0;
    let marked = false;
    let leaves: number = POP.leaves;
    leave.current = () => { leaves = Math.min(leaves, popLeaves(performance.now() - start)); };

    const draw = () => {
      const t = performance.now() - start;
      if (covered()) leave.current?.();
      // 每次都重新量，窗口大小变了也跟得上。
      const dock = document.querySelector('.xs-dock')?.getBoundingClientRect();
      if (!dock || t >= leaves + POP.ends - POP.leaves) return onDone();
      if (!marked && t >= POP.named && leaves >= POP.named) {
        marked = true;
        onRead();
      }
      frame = requestAnimationFrame(draw);
      if (dock.width <= 0 || dock.height <= 0) return;
      const dpr = window.devicePixelRatio || 1;
      // 一格取整数个点，每一格才一样宽。
      const cell = Math.max(1, Math.round((window.innerHeight < 700 ? 1.2 : 1.6) * dpr));
      const side = (coin.width * cell) / dpr;
      const lines = linesOf(side);
      const wides = lines.map(({ text, size, weight }) => {
        ink.font = fontOf(size, weight);
        return ink.measureText(text).width;
      });
      const place = popPlace(dock, side, Math.max(...wides));
      const { medal: pose, board, words } = popAt(t, place, leaves);

      // 画布的四边都在整个的点上；下边就是启动栏的上沿，奖章像从它后面出来。
      const [left, top] = [place.stop - place.full - 6, dock.top - side - POP.up - 6].map((v) => Math.floor(v * dpr));
      const [wide, high] = [Math.ceil((place.stop + POP.from + side * 0.6) * dpr) - left, Math.round(dock.top * dpr) - top];
      if (wide <= 0 || high <= 0) return;
      if (box.width !== wide || box.height !== high) Object.assign(box, { width: wide, height: high });
      Object.assign(box.style, { left: `${left / dpr}px`, top: `${top / dpr}px`, width: `${wide / dpr}px`, height: `${high / dpr}px` });
      ink.setTransform(1, 0, 0, 1, 0, 0);
      ink.clearRect(0, 0, wide, high);
      ink.imageSmoothingEnabled = false;

      if (board.w > 1) {
        ink.save();
        ink.setTransform(dpr, 0, 0, dpr, -left, -top);
        const [x, y] = [board.right - board.w, board.y - place.high / 2];
        ink.beginPath();
        ink.rect(x - 6, y - 6, board.w + 6, place.high + 12);
        ink.clip();
        for (const [fill, out, round] of LAYERS) {
          ink.fillStyle = fill;
          ink.beginPath();
          // 右边的圆角在奖章后面，伸出去让上面那一刀切掉。
          ink.roundRect(x - out, y - out, board.w + 40, place.high + 2 * out, round);
          ink.fill();
        }
        ink.globalAlpha = words;
        ink.textBaseline = 'middle';
        lines.forEach(({ text, size, weight, fill, y: down }, i) => {
          const fitRatio = wides[i] > 0 ? Math.min(1, place.words / wides[i]) : 1;
          ink.font = fontOf(size * fitRatio, weight);
          ink.fillStyle = fill;
          ink.fillText(text, board.left, board.y + down);
        });
        ink.restore();
      }
      putCoin(coin, medal, pose);
      stampCoin(ink, coin, pose.x * dpr - left, pose.y * dpr - top, cell, pose);
    };
    draw();
    return () => {
      cancelAnimationFrame(frame);
      leave.current = undefined;
    };
  }, [news, name, onRead, onDone]);

  return (
    <div className="xs-portal" data-xs-scheme={scheme} aria-hidden="true">
      <canvas ref={canvas} className="xs-medal-pop" />
    </div>
  );
}

/** 斜着的横条扫进来，奖章砸在上面。盖住整个窗口，不挡点击；点一下、按一下键就提前收场。 */
function Show({ news, name, hurry, scheme, onRead, onDone }: Showing) {
  const canvas = useRef<HTMLCanvasElement>(null);
  const leave = useRef<() => void>(undefined);
  useEffect(() => { if (hurry) leave.current?.(); }, [hurry]);

  useEffect(() => {
    const box = canvas.current;
    const ink = box?.getContext('2d');
    if (!box || !ink) return onDone();
    const { medal, line } = news;
    const fontOf = fontsOf(box);
    // 字是一小包一小包取的，先取来，不然落下来的那一下还是别的字体。
    document.fonts?.load(fontOf(PARADE.name), name).catch(() => {});
    document.fonts?.load(fontOf(PARADE.line, 700), line).catch(() => {});
    const coin = coinSheet(medal);
    const rays = raysSheet();
    let start = performance.now();
    let frame = 0;
    let cut = false;
    let marked = false;
    leave.current = () => {
      const now = performance.now();
      cut ||= now - start < PARADE.named;
      // 奖章还没出来就点了，直接收掉；已经出来的，走收场那一段。
      if (now - start < 700) onDone();
      else start = Math.min(start, now - PARADE.leaves);
    };
    const quit = () => leave.current?.();

    const write = (text: string, x: number, y: number, size: number, scale: number, alpha: number, fill: string, edge: number, room: number, weight?: number) => {
      if (!alpha) return;
      ink.save();
      ink.font = fontOf(size, weight);
      ink.globalAlpha = alpha;
      ink.translate(x, y);
      ink.rotate((-PARADE.nameTilt * Math.PI) / 180);
      const fits = Math.min(1, room / ink.measureText(text).width) * scale;
      ink.scale(fits, fits);
      ink.textAlign = 'center';
      ink.textBaseline = 'middle';
      ink.lineJoin = 'round';
      ink.lineWidth = edge;
      ink.strokeStyle = EDGE;
      ink.strokeText(text, 0, 0);
      ink.fillStyle = fill;
      ink.fillText(text, 0, 0);
      ink.restore();
    };

    const draw = () => {
      const t = performance.now() - start;
      if (t >= PARADE.ends) return onDone();
      if (t >= PARADE.named && !cut && !marked) {
        marked = true;
        onRead();
      }
      frame = requestAnimationFrame(draw);
      const dpr = fit(box);
      if (!box.width || !box.height) return;
      const k = box.height / 1080;
      const width = box.width / k;
      const now = paradeAt(t, width, coin.width);
      ink.setTransform(k, 0, 0, k, 0, 0);
      ink.clearRect(0, 0, width, 1080);
      ink.imageSmoothingEnabled = false;
      const fill = (colour: string, x: number, y: number, w: number, h: number) => {
        ink.fillStyle = colour;
        ink.fillRect(x, y, w, h);
      };
      ink.globalAlpha = now.dim;
      fill(DARK, 0, 0, width, 1080);
      ink.globalAlpha = 1;

      const { bar } = now;
      if (bar.w > 1) {
        ink.save();
        ink.translate(bar.x, bar.y);
        ink.rotate((-PARADE.barTilt * Math.PI) / 180);
        const [left, top, high] = [-bar.w / 2, -bar.h / 2, bar.h];
        fill(EDGE, left, top - 24, bar.w, high + 48);
        fill(YELLOW, left, top - 18, bar.w, high + 36);
        fill(PANEL, left, top, bar.w, high);
        ink.beginPath();
        ink.rect(left, top, bar.w, high);
        ink.clip();
        for (let x = left - 120 + ((t / 2) % 120); x < -left; x += 120) for (const y of [top + 14, top + high - 30]) fill(DEEP, x, y, 60, 16);
        ink.restore();
      }
      if (now.rays.size > 1) stampTurned(ink, rays, now.rays.x, now.rays.y, now.rays.size, now.rays.turn);
      for (const spark of now.sparks) if (spark.alpha) fill(spark.ink, spark.x - spark.w / 2, spark.y - spark.h / 2, spark.w, spark.h);
      if (now.medal.cell) {
        putCoin(coin, medal, now.medal);
        // 一格取整数个点，每一格才一样宽。
        const cell = Math.max(1, Math.round(now.medal.cell * k));
        ink.setTransform(1, 0, 0, 1, 0, 0);
        // 大奖章高几格，往上长，底边不压到名字。
        stampCoin(ink, coin, now.medal.x * k, now.medal.y * k - ((coin.height - coinSide()) / 2) * cell, cell, now.medal);
        ink.setTransform(k, 0, 0, k, 0, 0);
      }
      write(name, now.name.x, now.name.y, now.name.size, now.name.scale, now.name.alpha, tierInk(medal.tier), 16, width * 0.86);
      // 窗口小的时候跟着缩，也不小过看得清的大小。
      write(line, now.line.x, now.line.y, Math.max(now.line.size, (15 * dpr) / k), 1, now.line.alpha, WHITE, 10, width * 0.86, 700);
      if (now.flash) {
        ink.globalAlpha = now.flash;
        fill(WHITE, 0, 0, width, 1080);
        ink.globalAlpha = 1;
      }
    };
    draw();
    window.addEventListener('pointerdown', quit, { capture: true });
    window.addEventListener('keydown', quit, { capture: true });
    return () => {
      cancelAnimationFrame(frame);
      leave.current = undefined;
      window.removeEventListener('pointerdown', quit, { capture: true });
      window.removeEventListener('keydown', quit, { capture: true });
    };
  }, [news, name, onRead, onDone]);

  return (
    <div className="xs-portal" data-xs-scheme={scheme} aria-hidden="true">
      <canvas ref={canvas} className="xs-medal-sky" />
    </div>
  );
}
