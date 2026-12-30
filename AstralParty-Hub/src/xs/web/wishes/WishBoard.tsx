import { useCallback, useEffect, useRef, useState, type RefObject } from 'react';
import { Link } from 'react-router-dom';
import {
  deleteModWish,
  fetchModWishes,
  toggleModWishVote,
  usePlatformAccount,
  type ModWishCategory,
  type ModWishItem,
  type ModWishListResponse,
  type ModWishSort,
  type ModWishStatus,
} from '../../../shared/platformAccountClient';
import { pagesOf } from '../../feedback/facts';
import { Mark } from '../../launcher/Glyph';
import { Head } from '../account/Head';
import { Avatar } from '../Avatar';
import { Clauses } from '../Clauses';
import { Ago } from '../mod/Ago';
import { useCatalog } from '../mods/catalog';
import { usePointed, useStuck } from '../mods/Rows';
import { Once } from '../Once';
import { Pick } from '../Pick';
import { Lens } from '../shapes';
import { useZh } from '../shell';
import { TwoStep } from '../TwoStep';
import { whyNot } from '../whyNot';
import {
  WISH_CATEGORIES,
  WISH_SORTS,
  WISH_STATUSES,
  wishCategoryName,
  wishLeadOf,
  wishPlatformName,
  wishSortName,
  wishStatusName,
} from './facts';
import { HandleWish } from './HandleWish';
import { WriteWish } from './WriteWish';

const LINES = { zh: ['你最想要什么，', '写进许愿台。'], en: ['What mod do you want?', 'Make a wish.'] };
const PAGE_SIZE = 15;

function WishDetail({
  item,
  busy,
  onVote,
  onHandle,
  onDelete,
  linkedModName,
}: {
  item: ModWishItem;
  busy: boolean;
  onVote: () => void;
  onHandle: () => void;
  onDelete: () => void;
  linkedModName?: string;
}) {
  const zh = useZh();
  return (
    <>
      <div className="xsws-ins-head">
        <span className="xsws-ins-cat" data-type={item.category}>
          {wishCategoryName(item.category, zh)}
        </span>
        <span className="xsws-badge" data-status={item.status}>
          <i className="xsws-step" data-status={item.status} aria-hidden="true" />
          {wishStatusName(item.status, zh)}
        </span>
      </div>
      <h3 className="xs-serif">{item.title}</h3>
      <div className="xsws-ins-author">
        <span className="xsws-ins-author-who">
          <Avatar name={item.authorName} url={item.authorAvatarUrl} size={22} />
          {item.authorName}
        </span>
        <span>{wishPlatformName(item.platform, zh)}</span>
        <Ago at={item.createdAt} />
      </div>
      <p className="xsws-ins-detail">{item.detail}</p>
      {item.referenceNote && (
        <div className="xsws-ins-ref">
          <strong>{zh ? '灵感参考' : 'Reference'}</strong>
          {item.referenceNote}
        </div>
      )}
      {item.adminReply && (
        <div className="xsws-ins-reply">
          <div className="xsws-ins-reply-head">
            <span>{item.repliedBy || (zh ? '星枢官方' : 'XingShu')}</span>
            {item.repliedAt > 0 && <Ago at={item.repliedAt} />}
          </div>
          <p>{item.adminReply}</p>
        </div>
      )}
      {item.implementedModId && (
        <Link className="xs-btn xs-btn--primary" to={`/mod/${encodeURIComponent(item.implementedModId)}`}>
          {linkedModName ? (zh ? `去装已实装模组：${linkedModName}` : `Open shipped mod: ${linkedModName}`) : zh ? '查看已实装模组' : 'Open shipped mod'}
          <Mark name="go" />
        </Link>
      )}
      <div className="xsws-ins-acts">
        <Once className="xsws-vote" aria-pressed={item.viewerVoted} aria-busy={busy || undefined} onPick={onVote}>
          <Mark name={item.viewerVoted ? 'check' : 'plus'} />
          {item.viewerVoted ? (zh ? '已想要' : 'Voted') : zh ? '我也想要' : 'Want this'}
          <b>{item.upvotes}</b>
        </Once>
        {item.canManage && (
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={onHandle}>
            {zh ? '更新进度' : 'Update'}
          </button>
        )}
        {item.canDelete && (
          <TwoStep
            className="xs-btn xs-btn--quiet xs-btn--sm"
            label={zh ? '删除' : 'Delete'}
            sure={zh ? '确定删除？' : 'Delete?'}
            busy={busy}
            onSure={onDelete}
          />
        )}
      </div>
    </>
  );
}

export function WishBoard({ box }: { box: RefObject<HTMLElement | null> }) {
  const zh = useZh();
  const { user, token } = usePlatformAccount();
  const authKey = `${user?.id ?? ''}:${token ? '1' : '0'}`;
  const { items: catalogMods } = useCatalog();
  const [data, setData] = useState<ModWishListResponse | null>(null);
  const [category, setCategory] = useState<'all' | ModWishCategory>('all');
  const [status, setStatus] = useState<'all' | ModWishStatus>('all');
  const [sort, setSort] = useState<ModWishSort>('hot');
  const [q, setQ] = useState('');
  const [page, setPage] = useState(1);
  const [loading, setLoading] = useState(true);
  const [trouble, setTrouble] = useState('');
  const [busyIds, setBusyIds] = useState<readonly string[]>([]);
  const [writing, setWriting] = useState(false);
  const [handling, setHandling] = useState<ModWishItem | null>(null);
  const [sent, setSent] = useState(false);
  const [expanded, setExpanded] = useState<string>('');
  const [pickedId, setPickedId] = useState<string>('');
  const barWatch = useRef<HTMLDivElement>(null);
  const stuck = useStuck(barWatch);
  const reqSeq = useRef(0);

  const load = useCallback(async () => {
    const seq = ++reqSeq.current;
    setLoading(true);
    setTrouble('');
    try {
      const res = await fetchModWishes({ category, status, sort, q, page, limit: PAGE_SIZE });
      if (seq !== reqSeq.current) return;
      setData(res);
    } catch (err) {
      if (seq !== reqSeq.current) return;
      setTrouble(whyNot(err, zh, zh ? '许愿单暂时没有读到，请稍后重试。' : 'Could not load the wishlist.'));
    } finally {
      if (seq === reqSeq.current) setLoading(false);
    }
  }, [category, status, sort, q, page, zh, authKey]);

  useEffect(() => {
    const timer = window.setTimeout(() => void load(), q ? 220 : 0);
    return () => window.clearTimeout(timer);
  }, [load, q]);

  const { at, wide, hear, cross } = usePointed(box, '');
  const items = data?.items ?? [];
  const topWishes = (data?.topWishes ?? []).slice(0, 3);
  const activeId = at || pickedId || items[0]?.id || topWishes[0]?.id || '';
  const selected = items.find((w) => w.id === activeId) ?? topWishes.find((w) => w.id === activeId) ?? items[0] ?? topWishes[0];
  const pages = data ? pagesOf(data.total, data.pageSize) : 1;

  const markBusy = (id: string, on: boolean) =>
    setBusyIds((cur) => (on ? (cur.includes(id) ? cur : [...cur, id]) : cur.filter((x) => x !== id)));

  const vote = async (wish: ModWishItem) => {
    if (busyIds.includes(wish.id)) return;
    markBusy(wish.id, true);
    try {
      const res = await toggleModWishVote(wish.id);
      const patchOne = (list: ModWishItem[]) =>
        list.map((it) => (it.id === wish.id ? { ...it, upvotes: res.upvotes, viewerVoted: res.viewerVoted } : it));
      setData((cur) => (cur ? { ...cur, items: patchOne(cur.items), topWishes: patchOne(cur.topWishes) } : cur));
    } catch (err) {
      setTrouble(whyNot(err, zh, zh ? '投票没有成功，请稍后再试。' : 'Vote failed.'));
    } finally {
      markBusy(wish.id, false);
    }
  };

  const remove = async (wish: ModWishItem) => {
    if (busyIds.includes(wish.id)) return;
    markBusy(wish.id, true);
    try {
      await deleteModWish(wish.id);
      await load();
    } catch (err) {
      setTrouble(whyNot(err, zh, zh ? '删除失败，请稍后重试。' : 'Delete failed.'));
    } finally {
      markBusy(wish.id, false);
    }
  };

  const modNameOf = (id: string) => catalogMods.find((m) => m.id === id || m.slug === id)?.name;

  return (
    <>
      <div className="xsl-main" {...hear} onKeyDown={(event) => cross(event, selected?.id)}>
        <div data-id="">
          <Head lines={LINES[zh ? 'zh' : 'en']}>
            <p className="xsa-lead">
              <Clauses text={wishLeadOf(data?.counts, zh)} />
            </p>
            <div className="xsw-acts">
              <button type="button" className="xs-btn xs-btn--primary" onClick={() => { setSent(false); setWriting(true); }}>
                <Mark name="plus" />
                {zh ? '写下我的愿望' : 'Make a wish'}
              </button>
            </div>
          </Head>
          <p className="xsws-fine" role="status">
            {sent ? (zh ? '愿望已经放进许愿台，你也自动投上了第一票！' : 'Your wish is live with your first vote.') : ''}
          </p>
        </div>

        {topWishes.length > 0 && (
          <section className="xsws-podium" aria-label={zh ? '玩家最想要榜' : 'Most wanted mods'}>
            <div className="xsws-podium-head">
              <h2 className="xs-serif">{zh ? '玩家呼声最高' : 'Most wanted right now'}</h2>
              <span>{zh ? '按“我也想要”票数实时排序' : 'Live by community votes'}</span>
            </div>
            <div className="xsws-podium-grid">
              {topWishes.map((wish, idx) => (
                <div
                  key={wish.id}
                  className="xsws-podium-card"
                  data-type={wish.category}
                  data-id={wish.id}
                  data-on={(selected?.id === wish.id) || undefined}
                  role="button"
                  tabIndex={0}
                  onClick={() => {
                    setPickedId(wish.id);
                    if (!wide) setExpanded((cur) => (cur === wish.id ? '' : wish.id));
                  }}
                  onKeyDown={(e) => {
                    if (e.key === 'Enter' || e.key === ' ') {
                      e.preventDefault();
                      setPickedId(wish.id);
                    }
                  }}
                >
                  <div className="xsws-podium-top">
                    <span className="xsws-podium-rank">{String(idx + 1).padStart(2, '0')}</span>
                    <span className="xsws-podium-cat">{wishCategoryName(wish.category, zh)}</span>
                  </div>
                  <strong>{wish.title}</strong>
                  <div className="xsws-podium-foot">
                    <span className="xsws-podium-status">{wishStatusName(wish.status, zh)}</span>
                    <button
                      type="button"
                      className="xsws-podium-vote"
                      aria-pressed={wish.viewerVoted}
                      onClick={(e) => {
                        e.stopPropagation();
                        void vote(wish);
                      }}
                    >
                      <Mark name={wish.viewerVoted ? 'check' : 'plus'} />
                      {wish.upvotes}
                    </button>
                  </div>
                </div>
              ))}
            </div>
          </section>
        )}

        <div className="xsws-board" aria-busy={loading || undefined}>
          <div ref={barWatch} className="xsl-bar-watch" aria-hidden="true" />
          <div className="xsl-bar" data-stuck={stuck || undefined} data-id="">
            <div className="xsl-types" role="group" aria-label={zh ? '按类别筛选愿望' : 'Filter wishes by category'}>
              <button
                type="button"
                aria-pressed={category === 'all'}
                onClick={() => {
                  setCategory('all');
                  setPage(1);
                }}
              >
                {zh ? '全部' : 'All'}
                <b>{data?.categoryCounts?.all ?? 0}</b>
              </button>
              {WISH_CATEGORIES.map((cat) => (
                <button
                  key={cat}
                  type="button"
                  data-type={cat}
                  aria-pressed={category === cat}
                  onClick={() => {
                    setCategory((cur) => (cur === cat ? 'all' : cat));
                    setPage(1);
                  }}
                >
                  <i />
                  {wishCategoryName(cat, zh)}
                  <b>{data?.categoryCounts?.[cat] ?? 0}</b>
                </button>
              ))}
            </div>
          </div>

          <div className="xsws-filters" data-id="">
            <Pick
              boxed
              label={zh ? '按进度筛选' : 'Status'}
              value={status}
              onChange={(val) => {
                setStatus(val as 'all' | ModWishStatus);
                setPage(1);
              }}
            >
              <option value="all">{zh ? '全部进度' : 'All statuses'}</option>
              {WISH_STATUSES.map((st) => (
                <option key={st} value={st}>
                  {wishStatusName(st, zh)} ({data?.counts?.[st] ?? 0})
                </option>
              ))}
            </Pick>

            <Pick
              boxed
              label={zh ? '排序方式' : 'Sort'}
              value={sort}
              onChange={(val) => {
                setSort(val as ModWishSort);
                setPage(1);
              }}
            >
              {WISH_SORTS.map((s) => (
                <option key={s} value={s}>
                  {wishSortName(s, zh)}
                </option>
              ))}
            </Pick>

            <label className="xsl-search">
              <Lens />
              <input
                type="search"
                value={q}
                placeholder={zh ? '搜愿望或角色名' : 'Search wishes'}
                aria-label={zh ? '搜索愿望' : 'Search wishes'}
                onChange={(e) => {
                  setQ(e.target.value);
                  setPage(1);
                }}
              />
            </label>
          </div>

          {trouble && (
            <p className="xsw-error" role="alert" style={{ marginTop: 12 }}>
              {trouble}
            </p>
          )}

          {data && !items.length && !trouble && (
            <p className="xsws-empty">
              {q || category !== 'all' || status !== 'all'
                ? zh ? '没有找到符合条件的愿望，换个筛选条件试试，或直接写下你的点子。' : 'No matching wishes. Try clearing filters or post your own.'
                : zh ? '许愿台还是空的，来写下第一个最想实装的 Mod 吧！' : 'No wishes yet — post the first one!'}
            </p>
          )}

          <ul className="xsws-list" data-old={(loading && items.length > 0) || undefined}>
            {items.map((item) => {
              const isOpen = !wide && expanded === item.id;
              return (
                <li
                  key={item.id}
                  className="xsws-row"
                  data-id={item.id}
                  data-on={(wide && selected?.id === item.id) || undefined}
                >
                  <div className="xsws-row-head">
                    <span className="xsws-tile" data-type={item.category} aria-hidden="true">
                      <b>{item.upvotes}</b>
                      <small>{zh ? '想要' : 'votes'}</small>
                    </span>
                    <div className="xsws-row-body">
                      <button
                        type="button"
                        className="xsws-row-btn"
                        aria-expanded={wide ? undefined : isOpen}
                        onClick={() => {
                          setPickedId(item.id);
                          if (!wide) setExpanded((cur) => (cur === item.id ? '' : item.id));
                        }}
                      >
                        {item.title}
                      </button>
                      <p className="xsws-row-brief">{item.detail}</p>
                      <div className="xsws-row-meta">
                        <span className="xsws-badge" data-status={item.status}>
                          {wishStatusName(item.status, zh)}
                        </span>
                        <span>{wishCategoryName(item.category, zh)}</span>
                        <span>{wishPlatformName(item.platform, zh)}</span>
                        {item.adminReply && <span className="xsws-replied-dot">{zh ? '官方已回复' : 'Official note'}</span>}
                        <Ago at={item.createdAt} />
                      </div>
                    </div>
                    {wide ? (
                      <Once
                        className="xsws-vote"
                        aria-pressed={item.viewerVoted}
                        aria-busy={busyIds.includes(item.id) || undefined}
                        onPick={() => void vote(item)}
                      >
                        <Mark name={item.viewerVoted ? 'check' : 'plus'} />
                        {item.viewerVoted ? (zh ? '已想要' : 'Voted') : zh ? '我也想要' : 'Want'}
                      </Once>
                    ) : (
                      <Mark name="down" />
                    )}
                  </div>
                  {isOpen && (
                    <div className="xsws-inline">
                      <WishDetail
                        item={item}
                        busy={busyIds.includes(item.id)}
                        linkedModName={item.implementedModId ? modNameOf(item.implementedModId) : undefined}
                        onVote={() => void vote(item)}
                        onHandle={() => setHandling(item)}
                        onDelete={() => void remove(item)}
                      />
                    </div>
                  )}
                </li>
              );
            })}
          </ul>

          {pages > 1 && (
            <nav className="xsws-pages" aria-label={zh ? '许愿页码' : 'Wishlist pages'}>
              <button
                type="button"
                className="xs-btn xs-btn--outline"
                aria-disabled={page <= 1 || undefined}
                onClick={() => page > 1 && setPage(page - 1)}
              >
                {zh ? '上一页' : 'Previous'}
              </button>
              <span>{zh ? `第 ${page} 页，共 ${pages} 页` : `Page ${page} of ${pages}`}</span>
              <button
                type="button"
                className="xs-btn xs-btn--outline"
                aria-disabled={page >= pages || undefined}
                onClick={() => page < pages && setPage(page + 1)}
              >
                {zh ? '下一页' : 'Next'}
              </button>
            </nav>
          )}
        </div>
      </div>

      {wide && (
        <aside className="xsl-side" aria-label={zh ? '正在看的愿望' : 'Selected wish'} onKeyDown={(event) => cross(event, selected?.id)}>
          <div className="xsws-inspector">
            {selected ? (
              <WishDetail
                item={selected}
                busy={busyIds.includes(selected.id)}
                linkedModName={selected.implementedModId ? modNameOf(selected.implementedModId) : undefined}
                onVote={() => void vote(selected)}
                onHandle={() => setHandling(selected)}
                onDelete={() => void remove(selected)}
              />
            ) : (
              <div className="xsws-ins-empty">
                <h3 className="xs-serif" style={{ fontSize: 22, marginBottom: 8 }}>
                  {zh ? '好愿望更容易被做出来' : 'How to make a great wish'}
                </h3>
                <p>{zh ? '写清楚这三件事，官方和社区作者一眼就能看明白：' : 'Including these details helps creators build it faster:'}</p>
                <ul>
                  <li>{zh ? '在什么场景下用（选人页 / 局内 / 结算 / 大厅）' : 'Where it helps (lobby, hero select, in-match, settlement)'}</li>
                  <li>{zh ? '具体想解决什么痛点，或想要什么风格的皮肤/语音' : 'What problem it solves or what theme you imagine'}</li>
                  <li>{zh ? '支持 PC、安卓 PE 还是双端都需要' : 'Whether you play on Windows PC, Android PE, or both'}</li>
                </ul>
              </div>
            )}
          </div>
        </aside>
      )}

      {writing && (
        <WriteWish
          onClose={() => setWriting(false)}
          onSent={() => {
            setWriting(false);
            setSent(true);
            setStatus('all');
            setCategory('all');
            setSort('latest');
            setPage(1);
            void load();
          }}
        />
      )}

      {handling && (
        <HandleWish
          item={handling}
          onClose={() => setHandling(null)}
          onDone={(patch) => {
            const id = handling.id;
            const apply = (list: ModWishItem[]) => list.map((it) => (it.id === id ? { ...it, ...patch } : it));
            setData((cur) => (cur ? { ...cur, items: apply(cur.items), topWishes: apply(cur.topWishes) } : cur));
            setHandling(null);
            void load();
          }}
        />
      )}
    </>
  );
}
