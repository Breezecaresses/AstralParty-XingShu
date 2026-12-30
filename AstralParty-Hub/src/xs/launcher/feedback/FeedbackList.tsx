import { useEffect, useRef, useState } from 'react';
import type { PluginFeedbackKind, PluginFeedbackPlatform } from '../../../shared/platformAccountClient';
import { FB_KINDS, FB_PLATFORMS, FB_STATUSES, fbKindName, fbPlatformName, fbStatusName, hasNews } from '../../feedback/facts';
import { lostText } from '../../feedback/MineLost';
import { NewDot } from '../../feedback/NewDot';
import { targetOptions, type TargetMod } from '../../feedback/targets';
import type { FeedbackBoard, FeedbackRow, Look } from '../../feedback/useFeedbackBoard';
import { Ago } from '../../web/mod/Ago';
import { Once } from '../../web/Once';
import { Mark } from '../Glyph';
import { SearchBox } from '../SearchBox';

/** 按进度看。横着放不下，滚轮也能左右滚。 */
function Looks({ board, zh }: { board: FeedbackBoard; zh: boolean }) {
  const box = useRef<HTMLDivElement>(null);
  const on: Look = board.showMine ? 'mine' : board.status;

  useEffect(() => {
    const strip = box.current;
    if (!strip) return undefined;
    const wheel = (event: WheelEvent) => {
      if (!event.deltaY || strip.scrollWidth <= strip.clientWidth) return;
      event.preventDefault();
      strip.scrollLeft += event.deltaY;
    };
    // 要拦住面板跟着上下滚，只能这样挂。
    strip.addEventListener('wheel', wheel, { passive: false });
    return () => strip.removeEventListener('wheel', wheel);
  }, []);
  useEffect(() => {
    const strip = box.current;
    const chosen = strip?.querySelector<HTMLElement>('[aria-pressed="true"]');
    if (strip && chosen) strip.scrollLeft = chosen.offsetLeft - (strip.clientWidth - chosen.offsetWidth) / 2;
  }, [on]);

  const counts = board.data?.counts;
  /** 还没有读到时不写数字，写 0 会当成一条都没有。 */
  const looks: Array<[Look, string, number | undefined]> = [
    ['all', zh ? '全部' : 'All', counts && (counts.all ?? 0)],
    ...(board.mine.rows.length > 0 ? [['mine', zh ? '我提交的' : 'Mine', board.mine.rows.length] as [Look, string, number]] : []),
    ...FB_STATUSES.map((step): [Look, string, number | undefined] => [step, fbStatusName(step, zh), counts && (counts[step] ?? 0)]),
  ];
  return (
    <div ref={box} className="xs-fb-looks" role="group" aria-label={zh ? '按处理进度筛选' : 'Filter by status'}>
      {looks.map(([id, text, count]) => (
        <button key={id} type="button" aria-pressed={on === id} onClick={() => board.look(id)}>
          <span className="xs-hold" data-label={text}>{text}</span>
          {count !== undefined && <small>{count}</small>}
          {id === 'mine' && board.mineNews && <NewDot />}
        </button>
      ))}
    </div>
  );
}

function Row({ row: { id, item, own }, busy, zh, onOpen, onVote }: {
  row: FeedbackRow;
  busy: boolean;
  zh: boolean;
  onOpen: () => void;
  onVote: () => void;
}) {
  const now = item?.status ?? own?.mine.status ?? 'open';
  return (
    <li className="xs-fb-row">
      <button type="button" className="xs-fb-open" data-row={id} onClick={onOpen}>
        <span className="xs-fb-title">
          {own && hasNews(own.mine) && <NewDot />}
          {item?.title ?? own?.mine.title}
        </span>
        <span className="xs-fb-brief">{item ? item.detail : own && lostText(own, zh)}</span>
        <span className="xs-fb-meta">
          <span className="xsws-badge" data-status={now}>
            <i className="xsws-step" data-status={now} aria-hidden="true" />
            {fbStatusName(now, zh)}
          </span>
          {item?.adminReply && <span className="xsws-replied-dot">{zh ? '官方已回复' : 'Replied'}</span>}
          {item?.targetModName && <span className="xs-fb-mod" title={item.targetModName}>{item.targetModName}</span>}
          <Ago at={item?.createdAt ?? own?.mine.at ?? 0} />
        </span>
      </button>
      {item && (
        <Once className="xs-fb-me" aria-pressed={item.viewerVoted} aria-busy={busy || undefined} onPick={onVote}>
          <span>
            <Mark name={item.viewerVoted ? 'check' : 'plus'} />
            {item.upvotes}
          </span>
          <small>{zh ? '我也是' : 'Me too'}</small>
        </Once>
      )}
    </li>
  );
}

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
      {(!bare || board.mine.rows.length > 0) && <Looks board={board} zh={zh} />}

      {showMine ? (
        <p className="xs-fb-fine">
          {zh ? '只列出在这台电脑的启动器里写的，网页上写的请到网页查看。' : 'Written in the launcher on this PC. Website reports are listed there.'}
        </p>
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
            <Row key={row.id} row={row} busy={board.isBusy(row.id)} zh={zh} onOpen={() => onOpen(row)} onVote={() => row.item && void board.vote(row.item)} />
          ))}
        </ul>
      )}

      {!showMine && pages > 1 && (
        <nav className="xs-fb-pages" aria-label={zh ? '反馈页码' : 'Report pages'}>
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-disabled={page <= 1 || undefined} onClick={() => page > 1 && board.setPage(page - 1)}>
            {zh ? '上一页' : 'Previous'}
          </button>
          <span>{zh ? `第 ${page} 页，共 ${pages} 页` : `Page ${page} of ${pages}`}</span>
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-disabled={page >= pages || undefined} onClick={() => page < pages && board.setPage(page + 1)}>
            {zh ? '下一页' : 'Next'}
          </button>
        </nav>
      )}
    </>
  );
}
