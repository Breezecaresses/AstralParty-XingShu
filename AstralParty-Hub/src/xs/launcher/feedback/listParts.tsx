import { useEffect, useRef } from 'react';
import { openPlatformAuthModal, usePlatformAccount } from '../../../shared/platformAccountClient';
import { hasNews, type Told } from '../../feedback/facts';
import { lostText } from '../../feedback/MineLost';
import { NewDot } from '../../feedback/NewDot';
import type { ItemRow, Look } from '../../feedback/useItems';
import { Ago } from '../../web/mod/Ago';
import { Once } from '../../web/Once';
import { Mark } from '../Glyph';

/** 问题反馈和许愿台的清单里一样的几样。 */

type StatusName<T extends Told> = (status: T['status'], zh: boolean) => string;

/** 按进度看。横着放不下，滚轮也能左右滚。 */
export function Looks<T extends Told>({ board, steps, statusName, own, zh }: {
  board: {
    data: { counts: Record<string, number> } | null;
    status: 'all' | T['status'];
    showMine: boolean;
    mine: { rows: readonly unknown[] };
    mineNews: boolean;
    look: (next: Look<T>) => void;
  };
  steps: ReadonlyArray<T['status']>;
  statusName: StatusName<T>;
  /** 自己写的那一格叫什么。 */
  own: string;
  zh: boolean;
}) {
  const box = useRef<HTMLDivElement>(null);
  const on: Look<T> = board.showMine ? 'mine' : board.status;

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
  const looks: Array<[Look<T>, string, number | undefined]> = [
    ['all', zh ? '全部' : 'All', counts && (counts.all ?? 0)],
    ...(board.mine.rows.length > 0 ? [['mine', own, board.mine.rows.length] as [Look<T>, string, number]] : []),
    ...steps.map((step): [Look<T>, string, number | undefined] => [step, statusName(step, zh), counts && (counts[step] ?? 0)]),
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

/** 清单里的一条。about 是关于什么的，me 是投票按钮上的字。 */
export function Row<T extends Told>({ row: { id, item, own }, statusName, about, busy, me, zh, onOpen, onVote }: {
  row: ItemRow<T>;
  statusName: StatusName<T>;
  about?: string;
  busy: boolean;
  me: string;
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
            {statusName(now, zh)}
          </span>
          {item?.adminReply && <span className="xsws-replied-dot">{zh ? '官方已回复' : 'Replied'}</span>}
          {about && <span className="xs-fb-mod" title={about}>{about}</span>}
          <Ago at={item?.createdAt ?? own?.mine.at ?? 0} />
        </span>
      </button>
      {item && (
        <Once className="xs-fb-me" aria-pressed={item.viewerVoted} aria-busy={busy || undefined} onPick={onVote}>
          <span>
            <Mark name={item.viewerVoted ? 'check' : 'plus'} />
            {item.upvotes}
          </span>
          <small>{me}</small>
        </Once>
      )}
    </li>
  );
}

/** 自己写的那一格里列着哪些，没有登录和登录了不一样。 */
export function MineNote({ zh }: { zh: boolean }) {
  const { user, token } = usePlatformAccount();
  if (user || token) {
    return <p className="xs-fb-fine">{zh ? '在网页和别的设备上写的也在这里，有官方回复时会提醒你。' : 'Includes what you wrote on the website and other devices. You will be told when there is a reply.'}</p>;
  }
  return (
    <p className="xs-fb-fine">
      {zh ? '没有登录，只列出在这台电脑的启动器里写的。' : 'You are not signed in, so this only lists what was written in the launcher on this PC. '}
      <button type="button" className="xs-link" onClick={() => openPlatformAuthModal('login')}>{zh ? '登录' : 'Sign in'}</button>
    </p>
  );
}

export function Pages({ page, pages, zh, onTurn }: { page: number; pages: number; zh: boolean; onTurn: (page: number) => void }) {
  if (pages <= 1) return null;
  return (
    <nav className="xs-fb-pages" aria-label={zh ? '页码' : 'Pages'}>
      <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-disabled={page <= 1 || undefined} onClick={() => page > 1 && onTurn(page - 1)}>
        {zh ? '上一页' : 'Previous'}
      </button>
      <span>{zh ? `第 ${page} 页，共 ${pages} 页` : `Page ${page} of ${pages}`}</span>
      <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-disabled={page >= pages || undefined} onClick={() => page < pages && onTurn(page + 1)}>
        {zh ? '下一页' : 'Next'}
      </button>
    </nav>
  );
}
