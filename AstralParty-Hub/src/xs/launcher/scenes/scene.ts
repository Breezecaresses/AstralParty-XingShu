import type { Season } from './season.ts';
import type { Stage } from './stage.ts';

export interface Scene {
  id: string;
  /** 画的是什么。鼠标停在上面、读屏软件念的都是它。 */
  name: { zh: string; en: string };
  season: Season;
  /** 只属于某一天的，写成“月-日”。那天先放它，别的日子不放。 */
  day?: string;
  /** 只有隐藏款有：是哪个平常的场景变来的。从它接过去演一遍，再接回来，走得比平常快一倍。 */
  from?: string;
  /** 从平常那个的第几拍接过去，没写就是第 0 拍。 */
  joins?: number;
  /** 演完接回平常那个的第几拍，没写就和 joins 一样。 */
  returns?: number;
  /** 一圈有几拍。 */
  beats: number;
  /** 不动的时候停在第几拍。隐藏款不会停，写的是最好看的那一拍。 */
  still: number;
  /** 画第几拍。poke 是点了一下以后的第几拍，没点是空的。 */
  draw: (stage: Stage, beat: number, poke?: number) => void;
}

const BEAT = 230;
const POKE = 8;
/** 一拍多少毫秒。 */
export const beatOf = (scene: Scene) => (scene.from ? BEAT / 2 : BEAT);
/** 点一下以后演几拍，都是不到两秒。 */
export const pokesOf = (scene: Scene) => (scene.from ? POKE * 2 : POKE);
