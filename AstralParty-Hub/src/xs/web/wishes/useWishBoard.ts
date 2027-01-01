import { useCallback, useState } from 'react';
import {
  deleteModWish,
  fetchModWishes,
  toggleModWishVote,
  type ModWishCategory,
  type ModWishItem,
  type ModWishListResponse,
  type ModWishSort,
  type ModWishStatus,
} from '../../../shared/platformAccountClient';
import { useItems, type ItemRow } from '../../feedback/useItems';
import { wishBook } from '../../feedback/useMine';
import { useZh } from '../shell';

const PAGE_SIZE = 15;

export type WishRow = ItemRow<ModWishItem>;

/** 上面最想要的几个和下面的清单里可能是同一条，一起改。 */
const each = (list: ModWishListResponse, change: (item: ModWishItem) => ModWishItem): ModWishListResponse =>
  ({ ...list, items: list.items.map(change), topWishes: list.topWishes.map(change) });

/** 许愿台的清单，网页和启动器共用。 */
export function useWishBoard({ startMine = false } = {}) {
  const zh = useZh();
  const [category, setCategory] = useState<'all' | ModWishCategory>('all');
  const [sort, setSort] = useState<ModWishSort>('hot');
  const read = useCallback(
    async (options: { status: 'all' | ModWishStatus; q: string; page: number }) => {
      const list = await fetchModWishes({ ...options, category, sort, limit: PAGE_SIZE });
      return { ...list, topWishes: list.topWishes ?? [] };
    },
    [category, sort],
  );
  const board = useItems<ModWishItem, ModWishListResponse>({
    book: wishBook,
    read,
    vote: toggleModWishVote,
    remove: deleteModWish,
    each,
    early: true,
    startMine,
    lost: zh ? '许愿单暂时没有读到，请稍后重试。' : 'Could not load the wishlist.',
  });
  return {
    ...board,
    category,
    setCategory: board.fromFirst(setCategory),
    sort,
    setSort: board.fromFirst(setSort),
    /** 有没有加条件。排序不算。 */
    filtered: Boolean(board.q || board.status !== 'all' || category !== 'all'),
    /** 刚许好一个愿：按最新的排，让它出现在最前面。 */
    sent: () => {
      setCategory('all');
      setSort('latest');
      board.sent();
    },
  };
}

export type WishBoardState = ReturnType<typeof useWishBoard>;
