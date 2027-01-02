import { useEffect, useRef, useState } from 'react';
import { useDot } from '../../web/figures/Figure';
import { momentOf } from './album';
import { rareSeen, sceneNow } from './dockFigures';
import { poked, saw } from './medals/case';
import { paint } from './paint';
import { beatOf, pokesOf, type Scene } from './scene';
import { scenesOn } from './scenes';
import { HIGH, WIDE } from './stage';
import { facing, watchHands } from './watching';
import './dockScene.css';

/** 看了这么多秒，就算看过平常的场景。 */
const ENOUGH = 3;

/**
 * 一个会动的小场景。点一下，里面的人有个反应。
 * 游戏开着（resting）、窗口看不见、系统设置了减少动态效果时停在一个画面上，不占用电脑。
 * 有隐藏款（rare）时先照常演，等人在看的时候变身一次，演完接着照常演。变着的时候，onChanged 说的是真。
 */
export function SceneView({ scene, rare, resting, zh, onChanged }: { scene: Scene; rare?: Scene; resting: boolean; zh: boolean; onChanged: (changed: boolean) => void }) {
  const canvas = useRef<HTMLCanvasElement>(null);
  // 走到第几拍、点了以后第几拍。重新开始计时时接着走，不从头来。
  const at = useRef<{ beat: number; poke?: number }>({ beat: scene.still });
  const ticking = useRef(false);
  // 正在演哪一个；隐藏款还没被看到时留在 waiting 里。
  const [on, setOn] = useState(scene);
  const waiting = useRef(rare);
  const [pokes, setPokes] = useState(0);
  const dot = useDot();
  // 一格占整数个屏幕上的点，每一格才一样宽。平常是三个像素。
  const cell = Math.max(1, Math.floor(3 / dot + 0.01)) * dot;

  useEffect(() => {
    const box = canvas.current;
    if (!box) return undefined;
    const now = at.current;
    const still = resting || window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    if (still && on !== scene) {
      // 演到一半要停下：先变回平常的，隐藏款留到下次。
      at.current = { beat: scene.still };
      setOn(scene);
      return undefined;
    }
    const show = () => paint(box, on, now.beat, now.poke);
    if (still && now.poke === undefined) now.beat = scene.still;
    show();
    if (still && now.poke === undefined) return undefined;
    const hands = waiting.current && !still ? watchHands() : undefined;
    const timer = window.setInterval(() => {
      if (document.hidden || !box.offsetWidth || !document.hasFocus()) return;
      if (now.poke !== undefined) now.poke = now.poke + 1 < pokesOf(on) ? now.poke + 1 : undefined;
      if (!still) now.beat = (now.beat + 1) % on.beats;
      const next = waiting.current;
      if (on === scene && next && !still && now.beat === (next.joins ?? 0) && hands?.busy() && box.offsetWidth && facing()) {
        at.current = { beat: 0, poke: now.poke === undefined ? undefined : now.poke * 2 };
        setOn(next);
        return;
      }
      if (on !== scene && now.beat === 0) {
        at.current = { beat: on.returns ?? on.joins ?? 0, poke: now.poke === undefined ? undefined : now.poke >> 1 };
        setOn(scene);
        return;
      }
      // 最好看的那一下人还在，才算看到了。
      if (on !== scene && now.beat === on.still && box.offsetWidth && facing()) {
        waiting.current = undefined;
        rareSeen();
        saw([scene.id, on.id]);
      }
      // 停着的时候点的，演完那一下就停。
      const done = still && now.poke === undefined;
      if (done) now.beat = scene.still;
      show();
      if (done) stop();
    }, beatOf(on));
    ticking.current = true;
    const stop = () => {
      window.clearInterval(timer);
      hands?.stop();
      ticking.current = false;
    };
    return stop;
  }, [scene, on, resting, pokes]);

  const changed = on !== scene;
  useEffect(() => {
    onChanged(changed);
    return () => onChanged(false);
  }, [changed, onChanged]);

  // 窗口在最前面，这个场景也露着，才算在看。窗口窄时它是收起来的。
  // 有的成就看是几点看到的，所以一直开着的，每到新的一个钟头再算一次。
  useEffect(() => {
    let seen = 0;
    // 带着日子：收进托盘过了一夜，第二天在同一个钟头打开，也要再算一次。
    let counted = '';
    const timer = window.setInterval(() => {
      if (document.hidden || !canvas.current?.offsetWidth || !facing()) return;
      const hour = momentOf(new Date()).slice(0, 13);
      if (hour === counted) return;
      seen += 1;
      if (seen < ENOUGH) return;
      seen = 0;
      counted = hour;
      saw([scene.id]);
    }, 1000);
    return () => window.clearInterval(timer);
  }, [scene]);

  const name = zh ? on.name.zh : on.name.en;
  return (
    <button
      type="button"
      className="xs-dock-scene"
      tabIndex={-1}
      aria-label={name}
      title={name}
      onClick={() => {
        at.current.poke = 0;
        poked(scene.id);
        // 已经在走就接着走。每点一下都重新计时的话，点得快时画面会停住。
        if (!ticking.current) setPokes((count) => count + 1);
      }}
    >
      <canvas ref={canvas} width={WIDE} height={HIGH} style={{ width: WIDE * cell, height: HIGH * cell }} />
    </button>
  );
}

/** 过年的时候，底栏空着的地方有个小场景，每次打开启动器换一个。 */
export default function DockScene({ resting, zh, onChanged }: { resting: boolean; zh: boolean; onChanged: (changed: boolean) => void }) {
  const [now] = useState(() => sceneNow(scenesOn(new Date())));
  return now ? <SceneView scene={now.scene} rare={now.rare} resting={resting} zh={zh} onChanged={onChanged} /> : null;
}
