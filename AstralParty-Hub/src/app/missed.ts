/**
 * 一页的代码没有取到以后怎么办。由 web_addresses.test.ts 看住。
 *
 * 路由会一直记着每一类页面头一次载入的结果，没取到也一样记着：网络恢复以后再进同一类页面，拿到的还是那个旧的错。
 * 只有整页重新载入，才会真的再取一次。
 */

/** 不用再试了，直接整页重新载入。 */
export class Reopen extends Error {}

/** 每个错头一次出现，是走到哪里的时候。 */
const first = new WeakMap<object, object>();

/**
 * 是不是以前出过的错。是就替人重新载入，不用再点一次。
 * 头一次出错的不自动重新载入：多半是断网了，一重新载入，连现在这一页的说明也看不到。
 * at 是路由给的 location。要比的是不是同一个对象，不能比里面的 key：用浏览器后退、前进回到同一条历史，key 是一样的。
 */
export function isOld(error: unknown, at: object): boolean {
  if (error instanceof Reopen) return true;
  if (typeof error !== 'object' || error === null) return false;
  const before = first.get(error);
  if (!before) first.set(error, at);
  return before !== undefined && before !== at;
}
