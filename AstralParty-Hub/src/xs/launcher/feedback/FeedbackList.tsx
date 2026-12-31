import { useRef, useState } from 'react';
import type { PluginFeedbackKind, PluginFeedbackPlatform } from '../../../shared/platformAccountClient';
import { FB_KINDS, FB_PLATFORMS, FB_STATUSES, fbKindName, fbPlatformName, fbStatusName } from '../../feedback/facts';
import { targetOptions, type TargetMod } from '../../feedback/targets';
import type { FeedbackBoard, FeedbackRow } from '../../feedback/useFeedbackBoard';
import { Mark } from '../Glyph';
import { SearchBox } from '../SearchBox';
import { Looks, MineNote, Pages, Row } from './listParts';

/** 清单这一步：进度、搜索、收起来的筛选，然后是一条一条的。 */
export function FeedbackList({ board, mods, zh, onOpen }: {
  board: FeedbackBoard;
  mods: readonly TargetMod[];
  zh: boolean;
  onOpen: (row: FeedbackRow) => void;
}) {
  const { data, rows, showMine, trouble, loading, page, pages } = board;
  const list = useRef<HTMLUListElement>(null);
  const chosen = [board.modFilter, board.platform !== 'all', board.kind !== 'all'].filter(Boolean).length;
  const [filters, setFilters] = useState(false);
  const clear = () => {
    board.setModFilter('');
    board.setPlatform('all');
    board.setKind('all');
    board.setQ('');
    if (!showMine && board.status !== 'all') board.look('all');
  };

  /** 一条都没有、没有读到时，没有东西可筛，也没有东西可找。 */
  const bare = !rows.length && !board.filtered && (data !== null || Boolean(trouble));

  return (
    <>
      {(!bare || board.mine.rows.length > 0) && (
        <Looks board={board} steps={FB_STATUSES} statusName={fbStatusName} own={zh ? '我提交的' : 'Mine'} zh={zh} />
      )}

      {showMine ? (
        <MineNote zh={zh} />
      ) : !bare && (
        <div className="xs-fb-find">
          <SearchBox
            value={board.q}
            label={zh ? '搜索反馈' : 'Search reports'}
            hint={zh ? '搜索反馈' : 'Search reports'}
            onChange={board.setQ}
            onInto={() => list.current?.querySelector<HTMLElement>('.xs-fb-open')?.focus()}
          />
          <button type="button" className="xs-btn xs-btn--quiet" aria-expanded={filters} onClick={() => setFilters(!filters)}>
            {zh ? '筛选' : 'Filter'}
            {chosen > 0 && <b className="xs-fb-count">{chosen}</b>}
            <Mark name="down" />
          </button>
          {filters && (
            <div className="xs-fb-filters">
              <select className="xs-select" aria-label={zh ? '按哪里有问题筛选' : 'What has the problem'} value={board.modFilter} onChange={(event) => board.setModFilter(event.target.value)}>
                <option value="">{zh ? '全部模组' : 'All mods'}</option>
                {targetOptions(mods, zh)}
              </select>
              <select className="xs-select" aria-label={zh ? '按在哪里遇到的筛选' : 'Where it happened'} value={board.platform} onChange={(event) => board.setPlatform(event.target.value as 'all' | PluginFeedbackPlatform)}>
                <option value="all">{zh ? '全部平台' : 'All platforms'}</option>
                {FB_PLATFORMS.map((one) => <option key={one} value={one}>{fbPlatformName(one, zh)}</option>)}
              </select>
              <select className="xs-select" aria-label={zh ? '按类型筛选' : 'Issue type'} value={board.kind} onChange={(event) => board.setKind(event.target.value as 'all' | PluginFeedbackKind)}>
                <option value="all">{zh ? '全部类型' : 'All types'}</option>
                {FB_KINDS.map((one) => <option key={one} value={one}>{fbKindName(one, zh)}</option>)}
              </select>
            </div>
          )}
        </div>
      )}

      {!data && !showMine && (trouble ? (
        <div className="xs-fb-none" role="alert">
          <strong className="xs-h-section">{zh ? '没有读到反馈。' : 'The reports did not load.'}</strong>
          <p>{trouble.text}</p>
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-disabled={loading || undefined} onClick={() => !loading && void board.load()}>
            {zh ? '重试' : 'Try again'}
          </button>
        </div>
      ) : (
        <p className="xs-fb-none" role="status">{zh ? '正在读取反馈…' : 'Loading reports…'}</p>
      ))}

      {data && !rows.length && (
        <div className="xs-fb-none">
          <strong className="xs-h-section">{board.filtered ? (zh ? '没有找到符合条件的反馈。' : 'No matching reports.') : zh ? '暂无反馈。' : 'No reports yet.'}</strong>
          {board.filtered ? (
            <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={clear}>{zh ? '查看全部' : 'Show all'}</button>
          ) : (
            <p>{zh ? '遇到问题时点击“写反馈”，处理进度和官方回复会显示在这里。不登录也可以写。' : 'When something goes wrong, choose “Report”. Progress and replies show up here. No sign-in needed.'}</p>
          )}
        </div>
      )}

      {rows.length > 0 && (
        <ul ref={list} className="xs-fb-rows" data-old={(loading && !showMine) || undefined}>
          {rows.map((row) => (
            <Row
              key={row.id}
              row={row}
              statusName={fbStatusName}
              about={row.item?.targetModName}
              busy={board.isBusy(row.id)}
              me={zh ? '我也是' : 'Me too'}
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
