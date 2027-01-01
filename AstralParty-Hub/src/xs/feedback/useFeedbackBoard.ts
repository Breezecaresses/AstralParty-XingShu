import { useCallback, useState } from 'react';
import {
  deletePluginFeedback,
  fetchPluginFeedback,
  togglePluginFeedbackVote,
  type PluginFeedbackItem,
  type PluginFeedbackKind,
  type PluginFeedbackListResponse,
  type PluginFeedbackPlatform,
  type PluginFeedbackStatus,
} from '../../shared/platformAccountClient';
import { useZh } from '../web/shell';
import { useItems, type ItemRow } from './useItems';
import { feedbackBook } from './useMine';

const PAGE_SIZE = 15;

export type FeedbackRow = ItemRow<PluginFeedbackItem>;

/**
 * 问题反馈的清单，网页和启动器共用。怎么画、点了以后显示在哪，由两边自己定。
 * startMod 是一打开就按它筛的模组，startMine 是一打开就看自己写的。
 */
export function useFeedbackBoard({ startMod = '', startMine = false } = {}) {
  const zh = useZh();
  const [kind, setKind] = useState<'all' | PluginFeedbackKind>('all');
  const [platform, setPlatform] = useState<'all' | PluginFeedbackPlatform>('all');
  const [modFilter, setModFilter] = useState(startMod);
  const read = useCallback(
    (options: { status: 'all' | PluginFeedbackStatus; q: string; page: number }) => fetchPluginFeedback({ ...options, kind, platform, mod: modFilter, limit: PAGE_SIZE }),
    [kind, platform, modFilter],
  );
  const board = useItems<PluginFeedbackItem, PluginFeedbackListResponse>({
    book: feedbackBook,
    read,
    vote: togglePluginFeedbackVote,
    remove: deletePluginFeedback,
    startMine,
    lost: zh ? '反馈没有读到，请稍后重试。' : 'The feedback did not load. Please try again later.',
  });
  return {
    ...board,
    kind,
    setKind: board.fromFirst(setKind),
    platform,
    setPlatform: board.fromFirst(setPlatform),
    modFilter,
    setModFilter: board.fromFirst(setModFilter),
    /** 有没有加条件。没有找到和本来就没有，说法不一样。 */
    filtered: Boolean(board.q || board.status !== 'all' || kind !== 'all' || platform !== 'all' || modFilter),
  };
}

export type FeedbackBoard = ReturnType<typeof useFeedbackBoard>;
