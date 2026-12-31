import { useEffect, useRef, useState } from 'react';
import { useDot } from '../../web/figures/Figure';
import { sceneNow } from './dockFigures';
import { BEAT, POKE, type Scene } from './scene';
import { scenesOn } from './scenes';
import { HIGH, Stage, WIDE } from './stage';
import './dockScene.css';

function paint(canvas: HTMLCanvasElement, scene: Scene, beat: number, poke?: number) {
  const ink = canvas.getContext('2d');
  if (!ink) return;
  const stage = new Stage();
  scene.draw(stage, beat, poke);
  ink.clearRect(0, 0, WIDE, HIGH);
  stage.cells.forEach((cell, i) => {
    if (!cell) return;
    ink.fillStyle = cell;
    ink.fillRect(i % WIDE, Math.floor(i / WIDE), 1, 1);
  });
}

/**
 * 一个会动的小场景。点一下，里面的人有个反应。
 * 游戏开着（resting）、窗口看不见、系统设置了减少动态效果时停在一个画面上，不占用电脑。
 */
export function SceneView({ scene, resting, zh }: { scene: Scene; resting: boolean; zh: boolean }) {
  const canvas = useRef<HTMLCanvasElement>(null);
  // 走到第几拍、点了以后第几拍。重新开始计时时接着走，不从头来。
  const at = useRef<{ beat: number; poke?: number }>({ beat: scene.still });
  const ticking = useRef(false);
  const [pokes, setPokes] = useState(0);
  const dot = useDot();
  // 一格占整数个屏幕上的点，每一格才一样宽。平常是三个像素。
  const cell = Math.max(1, Math.floor(3 / dot + 0.01)) * dot;

  useEffect(() => {
    const box = canvas.current;
    if (!box) return undefined;
    const now = at.current;
    const still = resting || window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    const show = () => paint(box, scene, now.beat, now.poke);
    if (still && now.poke === undefined) now.beat = scene.still;
    show();
    if (still && now.poke === undefined) return undefined;
    const timer = window.setInterval(() => {
      if (document.hidden) return;
      if (now.poke !== undefined) now.poke = now.poke + 1 < POKE ? now.poke + 1 : undefined;
      if (!still) now.beat = (now.beat + 1) % scene.beats;
      // 停着的时候点的，演完那一下就停。
      const done = still && now.poke === undefined;
      if (done) now.beat = scene.still;
      show();
      if (done) stop();
    }, BEAT);
    ticking.current = true;
    const stop = () => {
      window.clearInterval(timer);
      ticking.current = false;
    };
    return stop;
  }, [scene, resting, pokes]);

  const name = zh ? scene.name.zh : scene.name.en;
  return (
    <button
      type="button"
      className="xs-dock-scene"
      tabIndex={-1}
      aria-label={name}
      title={name}
      onClick={() => {
        at.current.poke = 0;
        // 已经在走就接着走。每点一下都重新计时的话，点得快时画面会停住。
        if (!ticking.current) setPokes((count) => count + 1);
      }}
    >
      <canvas ref={canvas} width={WIDE} height={HIGH} style={{ width: WIDE * cell, height: HIGH * cell }} />
    </button>
  );
}

/** 过年的时候，底栏空着的地方有个小场景，每次打开启动器换一个。 */
export default function DockScene({ resting, zh }: { resting: boolean; zh: boolean }) {
  const [scene] = useState(() => sceneNow(scenesOn(new Date())));
  return scene ? <SceneView scene={scene} resting={resting} zh={zh} /> : null;
}
