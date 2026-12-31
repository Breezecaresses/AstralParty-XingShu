import type { FeedbackSeed } from '../../../shared/feedbackLink';
import { LIMITS } from '../../feedback/facts.ts';
import type { PluginFeedbackItem } from '../../../shared/platformAccountClient';
import type { Told } from '../../feedback/facts';
import type { ItemRow } from '../../feedback/useItems';

/** 面板里同一时间只有一步：看清单，看一条，写一条。row 是点开时的样子，清单换了一批以后还靠它画。 */
export type Step<T extends Told = PluginFeedbackItem> = { at: 'list' } | { at: 'one'; row: ItemRow<T> } | { at: 'write' };

export const LIST = { at: 'list' } as const;

/** 带着已经知道的来的，直接写。 */
export const firstStep = (seed: FeedbackSeed | null): Step => (seed ? { at: 'write' } : LIST);

/** 往回退一步。已经在清单上了是空的，再退就是关掉面板。 */
export const stepBack = <T extends Told>(step: Step<T>): Step<T> | null => (step.at === 'list' ? null : LIST);

/** 这一下 Esc 归不归面板。 */
export function escIsMine({ dialog, prevented, composing, inside }: {
  /** 按下的时候有对话框开着。 */
  dialog: boolean;
  /** 菜单、下拉框已经用掉了。 */
  prevented: boolean;
  /** 正在用输入法选字。 */
  composing: boolean;
  /** 焦点在面板或小猫上，或者哪里都不在。在后面的页面里时，Esc 是给那一页的。 */
  inside: boolean;
}): boolean {
  return inside && !dialog && !prevented && !composing;
}

/** 替人先填上的。版本还没有读到时，只用带来的；比那一格放得下的长，就截短，不让人一打开就看到报错。 */
export const seedOf = (seed: FeedbackSeed | null, mod: string, version: string): FeedbackSeed => ({
  ...seed,
  platform: seed?.platform ?? 'pc',
  mod: seed?.mod || mod || undefined,
  version: (version || seed?.version)?.slice(0, LIMITS.version.most),
});
