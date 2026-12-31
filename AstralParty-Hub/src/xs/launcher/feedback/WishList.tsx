import { useRef, useState } from 'react';
import type { ModWishCategory, ModWishSort } from '../../../shared/platformAccountClient';
import { WISH_CATEGORIES, WISH_SORTS, WISH_STATUSES, wishCategoryName, wishSortName, wishStatusName } from '../../web/wishes/facts';
import type { WishBoardState, WishRow } from '../../web/wishes/useWishBoard';
import { Mark } from '../Glyph';
import { SearchBox } from '../SearchBox';
import { Looks, MineNote, Pages, Row } from './listParts';

/** 清单这一步：进度、搜索、收起来的筛选和排序，然后是一条一条的。 */
export function WishList({ board, zh, onOpen }: { board: WishBoardState; zh: boolean; onOpen: (row: WishRow) => void }) {
  const { data, rows, showMine, trouble, loading, page, pages } = board;
  const list = useRef<HTMLUListElement>(null);
  const [filters, setFilters] = useState(false);
  const clear = () => {
    board.setCategory('all');
    board.setQ('');
    if (!showMine && board.status !== 'all') board.look('all');
  };

  /** 一条都没有、没有读到时，没有东西可筛，也没有东西可找。 */
  const bare = !rows.length && !board.filtered && (data !== null || Boolean(trouble));

  return (
    <>
      {(!bare || board.mine.rows.length > 0) && (
        <Looks board={board} steps={WISH_STATUSES} statusName={wishStatusName} own={zh ? '我许的' : 'Mine'} zh={zh} />
      )}

      {showMine ? (
        <MineNote zh={zh} />
      ) : !bare && (
        <div className="xs-fb-find">
          <SearchBox
            value={board.q}
            label={zh ? '搜索愿望' : 'Search wishes'}
            hint={zh ? '搜愿望或角色名' : 'Search wishes'}
            onChange={board.setQ}
            onInto={() => list.current?.querySelector<HTMLElement>('.xs-fb-open')?.focus()}
          />
          <button type="button" className="xs-btn xs-btn--quiet" aria-expanded={filters} onClick={() => setFilters(!filters)}>
            {zh ? '筛选' : 'Filter'}
            {board.category !== 'all' && <b className="xs-fb-count">1</b>}
            <Mark name="down" />
          </button>
          {filters && (
            <div className="xs-fb-filters" data-pair>
              <select className="xs-select" aria-label={zh ? '按类别筛选' : 'Category'} value={board.category} onChange={(event) => board.setCategory(event.target.value as 'all' | ModWishCategory)}>
                <option value="all">{zh ? '全部类别' : 'All categories'}</option>
                {WISH_CATEGORIES.map((one) => <option key={one} value={one}>{wishCategoryName(one, zh)}</option>)}
              </select>
              <select className="xs-select" aria-label={zh ? '排序方式' : 'Sort'} value={board.sort} onChange={(event) => board.setSort(event.target.value as ModWishSort)}>
                {WISH_SORTS.map((one) => <option key={one} value={one}>{wishSortName(one, zh)}</option>)}
              </select>
            </div>
          )}
        </div>
      )}

      {!data && !showMine && (trouble ? (
        <div className="xs-fb-none" role="alert">
          <strong className="xs-h-section">{zh ? '没有读到许愿单。' : 'The wishes did not load.'}</strong>
          <p>{trouble.text}</p>
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-disabled={loading || undefined} onClick={() => !loading && void board.load()}>
            {zh ? '重试' : 'Try again'}
          </button>
        </div>
      ) : (
        <p className="xs-fb-none" role="status">{zh ? '正在读取许愿单…' : 'Loading wishes…'}</p>
      ))}

      {data && !rows.length && (
        <div className="xs-fb-none">
          <strong className="xs-h-section">{board.filtered ? (zh ? '没有找到符合条件的愿望。' : 'No matching wishes.') : zh ? '还没有人许愿。' : 'No wishes yet.'}</strong>
          {board.filtered ? (
            <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={clear}>{zh ? '查看全部' : 'Show all'}</button>
          ) : (
            <p>{zh ? '最想要什么模组，点击“许个愿”写下来。不登录也可以写。' : 'Choose “Wish” and describe the mod you want most. No sign-in needed.'}</p>
          )}
        </div>
      )}

      {rows.length > 0 && (
        <ul ref={list} className="xs-fb-rows" data-old={(loading && !showMine) || undefined}>
          {rows.map((row) => (
            <Row
              key={row.id}
              row={row}
              statusName={wishStatusName}
              about={row.item ? wishCategoryName(row.item.category, zh) : undefined}
              busy={board.isBusy(row.id)}
              me={zh ? '我也想要' : 'Want it'}
              zh={zh}
              onOpen={() => onOpen(row)}
              onVote={() => row.item && void board.vote(row.item)}
            />
          ))}
        </ul>
      )}

      {!showMine && <Pages page={page} pages={pages} zh={zh} onTurn={board.setPage} />}
    </>
  );
}
