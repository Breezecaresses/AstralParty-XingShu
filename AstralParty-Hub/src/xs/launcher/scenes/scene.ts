import type { Season } from './season.ts';
import type { Stage } from './stage.ts';

export interface Scene {
  id: string;
  /** 画的是什么。鼠标停在上面、读屏软件念的都是它。 */
  name: { zh: string; en: string };
  season: Season;
  /** 只属于某一天的，写成“月-日”。那天先放它，别的日子不放。 */
  day?: string;
  /** 一圈有几拍。 */
  beats: number;
  /** 不动的时候停在第几拍。 */
  still: number;
  /** 画第几拍。poke 是点了一下以后的第几拍，没点是空的。 */
  draw: (stage: Stage, beat: number, poke?: number) => void;
}

/** 一拍多少毫秒。 */
export const BEAT = 230;
/** 点一下以后演几拍。 */
export const POKE = 8;
