import type { PluginFeedbackItem } from '../../../shared/platformAccountClient';
import type { Mine } from '../../feedback/facts';

/**
 * 清单第一页里没有的，还要单独去问哪几条。已修复、已关闭的多半不会再变，留给打开面板时再读，
 * 不为它们每次打开启动器都去问一遍。
 */
export const leftToAsk = (mine: readonly Mine[], items: ReadonlyArray<Pick<PluginFeedbackItem, 'id'>>): Mine[] =>
  mine.filter((one) => (one.status === 'open' || one.status === 'investigating') && !items.some(({ id }) => id === one.id));
