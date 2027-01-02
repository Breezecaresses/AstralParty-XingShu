import { useLayoutEffect, useRef } from 'react';
import { paint } from './paint';
import type { Scene } from './scene';
import { HIGH, WIDE } from './stage';
import './collection.css';

/** 场景的一个画面，不写第几拍就是它停着的那一个。hidden 是只看得出轮廓，用在还没看过的。 */
export default function ScenePicture({ scene, beat = scene.still, hidden }: { scene: Scene; beat?: number; hidden?: boolean }) {
  const canvas = useRef<HTMLCanvasElement>(null);
  useLayoutEffect(() => {
    if (canvas.current) paint(canvas.current, scene, beat);
  }, [scene, beat]);
  return <canvas ref={canvas} className="xs-scene-picture" data-hidden={hidden || undefined} width={WIDE} height={HIGH} aria-hidden="true" />;
}
