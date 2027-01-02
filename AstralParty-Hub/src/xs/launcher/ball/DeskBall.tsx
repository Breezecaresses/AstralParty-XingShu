import { useEffect, useLayoutEffect, useMemo, useRef, useState, type CSSProperties } from 'react';
import { isTauriRuntime } from '../../../shared/runtime';
import { figureOf, type LookId } from './paint';
import { deskBall, useBallEvent, useBallZh, useDeskBall, usePanelKind, type BallDrag } from './useDeskBall';
import { useLiveBall } from './useLiveBall';
import { roughSize } from './sizes';
import { speaksUp } from './words';
import './ball.css';

/** 球是 21 格，四周各留 4 格给烟、跳起来和探出来的部分。窗口的大小由后端定，一格几个点从窗口反推。 */
const SIDE = 21;
const ROOM = 4;
/** 停上来多久出提示。 */
const TIP_MS = 400;
/** 过了屏幕中间这么多才转身，免得在正中间来回翻。 */
const TURN_ROOM = 40;
/** 这么久没有新的位置，就是手停住了。 */
const STOPPED_MS = 120;
/** 点球的时候小窗会先因为失去焦点收起来。这么短时间里收起的，这一下算关上，不再打开。 */
const JUST_CLOSED_MS = 250;
/** 后端一直没说松手了（比如拖到一半窗口没了），自己放开。 */
const LET_GO_MS = 400;
/** 鼠标在透明边上动的时候，隔多久再告诉后端一次。 */
const EDGE_MS = 100;

const desktop = isTauriRuntime();

/** 一格几个实际的点。 */
function partNow(size: number): number {
  const scale = window.devicePixelRatio || 1;
  return Math.max(1, Math.round(desktop ? (window.innerWidth * scale) / (SIDE + 2 * ROOM) : (size * scale) / SIDE));
}

/** 球心在屏幕横向的哪里。后端发来之前先用窗口的位置算。 */
function middleNow(): number {
  const { availLeft = 0, width } = window.screen as Screen & { availLeft?: number };
  return desktop && width ? (window.screenX + window.innerWidth / 2 - availLeft) / width : 1;
}

/** 桌面上的悬浮球，单独一个透明的窗口，里面只有它。左键开小窗，右键打开星枢，按住可以拖走。 */
export function DeskBall() {
  const state = useDeskBall();
  const zh = useBallZh();
  const [kind, panel] = usePanelKind();
  const [hover, setHover] = useState(false);
  const [pressed, setPressed] = useState(false);
  const [moving, setMoving] = useState(false);
  const [part, setPart] = useState(3);
  const host = useRef<HTMLDivElement>(null);
  const open = kind === 'menu' || kind === 'picker';
  const closedAt = useRef(-1e9);
  const pressedAt = useRef({ at: 0, open: false });
  const motion = useRef({ vx: 0, at: 0, middle: 1 });

  const atDesk = Boolean(state?.atDesk);
  const urgent = Boolean(state) && speaksUp(state!);
  const size = state?.size ?? 64;

  // -- 画 --------------------------------------------------------------------
  // 还不知道最常用的是谁时，游戏里先坐着的那个。
  const id = state ? state.figure || state.usual || state.cells?.id || 0 : 0;
  const own = state?.cells?.id === id ? state.cells.cells : undefined;
  const figure = useMemo(() => figureOf(id, own), [id, own]);
  const mirror = useRef<boolean | null>(null);
  // 出来的时候先照窗口的位置定朝哪边，飞起来以后后端会一直说。
  useLayoutEffect(() => {
    if (!atDesk) return;
    motion.current.middle = middleNow();
    mirror.current = null;
  }, [atDesk]);
  const wake = useLiveBall(host, atDesk, (now) => {
    if (!state) return null;
    const { vx, at, middle } = motion.current;
    const off = (middle - 0.5) * window.screen.width;
    mirror.current ??= off < 0;
    if (mirror.current ? off > TURN_ROOM : off < -TURN_ROOM) mirror.current = !mirror.current;
    const each = partNow(size);
    const corner = (ROOM * each) / (window.devicePixelRatio || 1);
    return {
      want: {
        look: state.look as LookId,
        figure,
        open,
        press: pressed,
        drag: moving,
        // 手停住了后端就不再发，按停下算。
        vx: moving && now - at < STOPPED_MS ? vx : 0,
        hover,
        speed: state.phase === 'away' ? state.speed : '',
        mirror: mirror.current,
      },
      part: each,
      x: corner,
      y: corner,
      calls: urgent && !moving && !pressed && !open,
    };
  });
  useEffect(wake, [wake, state, figure, open, hover, pressed, moving]);

  // 换了屏幕、改了球的大小，能点的地方跟着变。
  useEffect(() => {
    const fit = () => {
      setPart(partNow(size));
      wake();
    };
    fit();
    window.addEventListener('resize', fit);
    return () => window.removeEventListener('resize', fit);
  }, [size, wake]);

  // -- 后端的消息 --------------------------------------------------------------
  useBallEvent<BallDrag>('desk-ball://drag', ({ moving: going, vx = 0, middle }) => {
    motion.current = { vx, at: performance.now(), middle: middle ?? motion.current.middle };
    setMoving(going);
    if (!going) setPressed(false);
  });
  useBallEvent('desk-ball://tap', () => tap());

  useEffect(() => {
    if (!open) return;
    return () => {
      closedAt.current = performance.now();
    };
  }, [open]);

  const tap = () => {
    const { at, open: was } = pressedAt.current;
    pressedAt.current = { at: 0, open: false };
    setPressed(false);
    if (!state) return;
    if (state.turn) void panel(null).then(deskBall.back);
    else if (open || was || closedAt.current > (at || performance.now()) - JUST_CLOSED_MS) void panel(null);
    else void panel('menu', ...roughSize('menu'));
  };
  const letGo = () => {
    if (!pressed) return;
    const { at } = pressedAt.current;
    if (!desktop) tap();
    else window.setTimeout(() => pressedAt.current.at === at && setPressed(false), LET_GO_MS);
  };

  const edgeAt = useRef(-1e9);
  const onEdge = () => {
    const now = performance.now();
    if (now - edgeAt.current < EDGE_MS) return;
    edgeAt.current = now;
    void deskBall.edge();
  };

  // -- 提示 --------------------------------------------------------------------
  const quiet = !atDesk || open || moving || pressed;
  const wants = quiet ? '' : urgent ? 'now' : hover ? 'soon' : '';
  const told = useRef(false);
  useEffect(() => {
    if (!wants) {
      if (told.current && !open) void panel(null);
      told.current = false;
      return;
    }
    if (told.current) return;
    const timer = setTimeout(
      () => {
        told.current = true;
        void panel('tip', ...roughSize('tip'));
      },
      wants === 'now' ? 0 : TIP_MS,
    );
    return () => clearTimeout(timer);
  }, [wants, open, panel]);
  // 球进了游戏，鼠标离开时不会再来消息。
  useEffect(() => {
    if (!atDesk) {
      setHover(false);
      setPressed(false);
      setMoving(false);
    }
  }, [atDesk]);

  if (!state) return null;
  const scale = window.devicePixelRatio || 1;
  const css = (parts: number) => `${(parts * part) / scale}px`;
  const box: CSSProperties = { left: css(ROOM), top: css(ROOM), width: css(SIDE), height: css(SIDE) };
  return (
    <div
      className="xs-desk-stage"
      lang={zh ? 'zh-CN' : 'en'}
      data-preview={!desktop || undefined}
      // 球外面那一圈是透明的，那里的点击要落到下面的窗口。
      onPointerMove={(event) => {
        if (event.target === event.currentTarget && event.pointerType === 'mouse' && !moving && !pressed) onEdge();
      }}
      style={{ width: css(SIDE + 2 * ROOM), height: css(SIDE + 2 * ROOM) }}>
      <div ref={host} className="xs-desk-art" style={{ opacity: state.alpha }} aria-hidden="true" />
      <div
        className="xs-desk-hit"
        style={box}
        role="button"
        tabIndex={0}
        aria-label={zh ? '悬浮球' : 'Floating ball'}
        aria-haspopup="dialog"
        aria-expanded={open}
        onPointerEnter={() => setHover(true)}
        onPointerLeave={() => setHover(false)}
        onPointerDown={(event) => {
          // 正在飞的时候不接。
          if (event.button !== 0 || moving) return;
          pressedAt.current = { at: performance.now(), open };
          setPressed(true);
          void deskBall.grab();
        }}
        onPointerUp={letGo}
        onPointerCancel={letGo}
        onContextMenu={(event) => {
          event.preventDefault();
          if (moving) return;
          void panel(null).then(deskBall.openHub);
        }}
        onKeyDown={(event) => {
          if (event.key !== 'Enter' && event.key !== ' ') return;
          event.preventDefault();
          tap();
        }}
      />
    </div>
  );
}
