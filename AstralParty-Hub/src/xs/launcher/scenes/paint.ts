import type { Scene } from './scene';
import { HIGH, Stage, WIDE } from './stage';

/** 把场景的一拍画到画布上，一格一个点。 */
export function paint(canvas: HTMLCanvasElement, scene: Scene, beat: number, poke?: number) {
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
