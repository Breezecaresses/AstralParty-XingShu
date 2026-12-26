import { fetchAdminSubmissions, type AdminOverviewResponse } from '../../../shared/platformAccountClient';
import type { WorkshopModItem } from '../../../shared/workshopClient';
import { Head } from '../account/Head';
import { catalogChanged } from '../mods/catalog';
import { useZh } from '../shell';
import { useNoted } from './desk';
import { Filter, Search, Told } from './parts';
import { Post } from './Post';
import { countOf, stateName, waitingOf } from './rules';
import { useCounts } from './useCounts';
import { useList } from './useList';
import { useRead, type Reading } from './useRead';

const SHOWN = ['pending', 'approved', 'rejected', 'unpublished'] as const;

/** 审核队列：投上来的模组和新版本，一件一件看过，通过、驳回、下架或者删除。 */
export function Queue({ round, overview }: { round: number; overview: Reading<AdminOverviewResponse> }) {
  const zh = useZh();
  const [status, setStatus] = useNoted('posts:status', 'pending');
  const [q, setQ] = useNoted('posts:q', '');
  const read = useRead(`posts|${status}|${q}`, () => fetchAdminSubmissions(status, q), round);
  const list = useList(read, (item) => (zh ? `“${item.name}”` : item.name));
  const { items, top, settledAt, onLost } = list;
  useCounts(overview, read, (one, workshop) => ({ ...one, workshop }));

  const todo = overview.data?.workshop.pendingQueueTotal;
  const line = todo === undefined ? (zh ? '审核队列。' : 'Reviews.') : todo ? (zh ? `有 ${countOf(todo)} 件投稿等你审核。` : `${countOf(todo)} submission${todo === 1 ? '' : 's'} to review.`) : zh ? '投稿都审核完了。' : 'The queue is clear.';
  /** 早就公开了、这次只是来了新版本的。标题里按件数算，这里按模组算，两个数对不上时靠这一句说清楚。 */
  const updated = items.filter((item) => item.status !== 'pending' && item.status !== 'deleted' && waitingOf(item).length > 0).length;
  const said = items.length
    ? (zh ? `${q ? '找到' : '共'} ${items.length} 个模组${updated ? `，其中 ${updated} 个有新版本等待审核` : ''}。` : `${items.length} mod${items.length === 1 ? '' : 's'}${updated ? `, ${updated} with a new version to review` : ''}.`)
    : q ? (zh ? '没有找到符合条件的投稿。' : 'No matching submissions.')
      : status === 'pending' ? (zh ? '现在没有等待审核的投稿。' : 'Nothing is waiting for review.') : zh ? '这一类现在没有投稿。' : 'Nothing here right now.';

  const settle = (next: WorkshopModItem) => {
    list.settle(next);
    overview.again();
    void catalogChanged(); // 首页的清单里也马上是新的
  };

  return (
    <>
      <Head lines={[line]} />
      <div className="xsl-bar xsg-bar">
        <Filter label={zh ? '按审核情况看' : 'Show by status'} value={status} onChange={setStatus} steps={[...SHOWN.map((id) => ({ id, label: stateName(id, zh) })), { id: 'all', label: zh ? '全部' : 'All' }]} />
        <Search value={q} label={zh ? '搜索投稿' : 'Search submissions'} placeholder={zh ? '名称、作者或编号' : 'Name, author or ID'} onSearch={setQ} />
      </div>
      <Told read={read} said={said} next={top} />
      {/* 换了一类却没有读到：上一类的不留在这一类下面。 */}
      {!(read.old && read.trouble) && (
        <ul ref={top} className="xsg-posts" tabIndex={-1} aria-label={zh ? '投稿' : 'Submissions'} data-old={read.old || undefined}>
          {items.map((item) => <Post key={item.id} item={item} settledAt={settledAt} onDone={settle} onLost={(why) => onLost(item, why)} />)}
        </ul>
      )}
    </>
  );
}
