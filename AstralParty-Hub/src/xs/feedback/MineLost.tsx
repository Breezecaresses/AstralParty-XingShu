import { Ago } from '../web/mod/Ago';
import { useZh } from '../web/shell';
import type { Told } from './facts';
import type { MineRow } from './useMine';

/** 自己写的这一条现在是什么情况：还在读，没有读到，没有找到，或者等点开再读。 */
export function lostText({ lost }: { lost?: MineRow['lost'] }, zh: boolean): string {
  if (lost === 'failed') return zh ? '没有读到最新进度，写着的是上次读到的。' : 'Could not load the latest progress. This is what was last seen.';
  if (lost === 'gone') return zh ? '没有读到最新进度，这一条可能已经删除。' : 'Could not find the latest progress. It may have been deleted.';
  if (lost === 'later') return zh ? '点开查看全文和官方回复。' : 'Open it to see the full text and the reply.';
  return zh ? '正在读取最新进度…' : 'Loading the latest progress…';
}

/** 自己写的、最新进度没有读到的那一条：只有本机记着的标题和进度。 */
export function MineLost<T extends Told>({ row, statusName, onAgain, onForget }: {
  row: MineRow<T>;
  statusName: (status: T['status'], zh: boolean) => string;
  onAgain: () => void;
  onForget: () => void;
}) {
  const zh = useZh();
  const { mine } = row;
  // 已经点开了，马上就去读。
  const lost = row.lost === 'later' ? undefined : row.lost;
  return (
    <>
      <div className="xsws-ins-head">
        <span className="xsws-badge" data-status={mine.status}>
          <i className="xsws-step" data-status={mine.status} aria-hidden="true" />
          {statusName(mine.status, zh)}
        </span>
      </div>
      <h3 className="xs-serif">{mine.title}</h3>
      {mine.at > 0 && <div className="xsws-ins-author"><Ago at={mine.at} /></div>}
      <div className="xsws-ins-ref" role="status">{lostText({ lost }, zh)}</div>
      {lost && (
        <div className="xsws-ins-acts">
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={onAgain}>{zh ? '重新读取' : 'Load again'}</button>
          {lost === 'gone' && <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={onForget}>{zh ? '不再显示' : 'Hide this one'}</button>}
        </div>
      )}
    </>
  );
}
