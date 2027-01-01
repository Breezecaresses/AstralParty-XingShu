import { isDone, type Mine, type Told } from './facts.ts';

/**
 * 清单第一页里没有的，还要单独去问哪几条。已经了结的多半不会再变，留给打开清单时再读，
 * 不为它们每次打开都去问一遍。
 */
export const leftToAsk = <T extends Told>(mine: readonly Mine<T>[], items: ReadonlyArray<{ id: string }>): Mine<T>[] =>
  mine.filter((one) => !isDone(one) && !items.some(({ id }) => id === one.id));
