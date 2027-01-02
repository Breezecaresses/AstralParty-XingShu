import { BRAND_HERO } from '../../brand/figure.ts';

/** 窗口边长，和 tauri.conf.json 里的启动窗口一样。一格 10 个点。 */
export const WINDOW = 260;
export const CELL = 10;
/** 演到这里停住，和标志一样；再用 LEAVE_MS 淡掉。 */
export const PLAY_MS = 1200;
export const LEAVE_MS = 300;

/** 什么时候换成谁：越换越慢，最后停在恋身上。 */
export const CAST: readonly (readonly [at: number, hero: number])[] = [
  [0, 108], [90, 109], [155, 129], [220, 114], [295, 120], [385, 111], [515, BRAND_HERO],
];
const JUMP = 710;
const LAND = 880;
const FEET = 210;
const TALL = 160;

const part = (t: number, from: number, to: number) => Math.min(1, Math.max(0, (t - from) / (to - from)));
/** 从 from 起压扁 long 毫秒再弹回来，最扁时矮 deep。 */
const press = (t: number, from: number, long: number, deep: number) => 1 - deep * Math.sin(Math.PI * part(t, from, from + long));

export interface Scene {
  alpha: number;
  /** 站台有几格宽，0 是已经收掉了。 */
  stand: number;
  hero: number;
  x: number;
  y: number;
  width: number;
  height: number;
}

/** 第 t 毫秒的画面：像在游戏里选角色，一个接一个换过去，恋跳一下，站台收掉。 */
export function sceneAt(t: number): Scene {
  const turn = Math.max(0, CAST.filter(([at]) => t >= at).length - 1);
  const [since, hero] = CAST[turn];
  const stand = 2 * Math.round(CELL * (1 - part(t, JUMP + 20, LAND - 30) ** 2));
  const leap = part(t, JUMP, LAND);
  // 新的一个先高一格，再落到站台上，像转轮卡了一下。
  const feet = FEET - 34 * 4 * leap * (1 - leap) - (turn > 0 && t < since + 30 ? CELL : 0);
  const squeeze = press(t, 650, 80, 0.12) * press(t, LAND, 120, 0.13);
  const width = Math.round(TALL * (2 - squeeze));
  const height = Math.round(TALL * squeeze);
  return { alpha: part(t, 0, 50), stand: stand > 2 ? stand : 0, hero, x: Math.round((WINDOW - width) / 2), y: Math.round(feet - height), width, height };
}
