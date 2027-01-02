import { useRef, useState, type RefObject } from 'react';
import type { ModWishItem, ModWishSort, ModWishStatus } from '../../../shared/platformAccountClient';
import { freshItem, hasNews } from '../../feedback/facts';
import { lostText, MineLost } from '../../feedback/MineLost';
import { NewDot } from '../../feedback/NewDot';
import { useFull, useSeen } from '../../feedback/useItems';
import { Mark } from '../../launcher/Glyph';
import { Head } from '../account/Head';
import { Clauses } from '../Clauses';
import { mainSpot, useHandOver } from '../focus';
import { Ago } from '../mod/Ago';
import { useCatalog } from '../mods/catalog';
import { usePointed, useStuck } from '../mods/Rows';
import { Once } from '../Once';
import { Pick } from '../Pick';
import { Lens } from '../shapes';
import { useZh } from '../shell';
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
import { useWishBoard, type WishRow } from './useWishBoard';
import { wishWords } from './useWriteWish';
import { WishDetail } from './WishDetail';
import { WriteWish } from './WriteWish';

const LINES = { zh: ['你最想要什么，', '写进许愿台。'], en: ['What mod do you want?', 'Make a wish.'] };
/** 回复画出来这么久才算看过：一换过去黄点就没了，会不知道是哪一条有新进展。 */
const READ = 1500;
/** 指着已经了结的一条这么久才去读全文，一扫而过的不读。 */
const REST = 300;

export function WishBoard({ box }: { box: RefObject<HTMLElement | null> }) {
  const zh = useZh();
  const { items: catalogMods } = useCatalog();
  const board = useWishBoard();
  const { data, rows, mine, mineNews, showMine, status, category, sort, q, page, pages, loading, trouble, load, vote, remove } = board;
  const [writing, setWriting] = useState(false);
  const [handling, setHandling] = useState<ModWishItem | null>(null);
  const [sent, setSent] = useState(false);
  const [expanded, setExpanded] = useState<string>('');
  const [pickedId, setPickedId] = useState<string>('');
  const barWatch = useRef<HTMLDivElement>(null);
  const stuck = useStuck(barWatch);
  const hand = useHandOver();

  const { at, wide, hear, cross } = usePointed(box, '');
  const topWishes = (data?.topWishes ?? []).slice(0, 3);
  /** 最想要的几个不一定在这一页清单里。 */
  const all: WishRow[] = [
    ...rows,
    ...topWishes
      .filter((wish) => !rows.some(({ id }) => id === wish.id))
      .map((item) => {
        const own = mine.rows.find((one) => one.mine.id === item.id);
        return { id: item.id, item: own ? freshItem(own.mine, item, own.item) : item, own };
      }),
  ];
  const activeId = at || pickedId || rows[0]?.id || '';
  const selected = all.find(({ id }) => id === activeId) ?? all[0];

  // 看过了：右边正写着它，或者手机上展开了它。看全部时默认写着的第一条不算，不是自己要看的。
  const reading = wide ? (showMine || (at || pickedId) === selected?.id ? selected : undefined) : all.find(({ id }) => id === expanded);
  const expandedPodium = !wide && expanded && !rows.some(({ id }) => id === expanded)
    ? all.find(({ id }) => id === expanded)
    : undefined;
  useSeen(reading, mine.see, READ);
  useFull(wide ? selected : reading, mine.want, REST);

  const modNameOf = (id: string) => catalogMods.find((m) => m.id === id || m.slug === id)?.name;

  const detailOf = ({ id, item, own }: WishRow) =>
    item ? (
      <WishDetail
        item={item}
        busy={board.isBusy(id)}
        linkedModName={item.implementedModId ? modNameOf(item.implementedModId) : undefined}
        onVote={() => void vote(item)}
        onHandle={() => setHandling(item)}
        onDelete={() => void remove(item)}
      />
    ) : (
      own && <MineLost row={own} statusName={wishStatusName} onAgain={() => mine.again(id)} onForget={() => { mine.forget(id); hand(mainSpot); }} />
    );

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
            {sent ? wishWords(zh).sent : ''}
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
                      if (!wide) setExpanded((cur) => (cur === wish.id ? '' : wish.id));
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
            {expandedPodium && <div className="xsws-inline">{detailOf(expandedPodium)}</div>}
          </section>
        )}

        <div className="xsws-board" aria-busy={loading || undefined}>
          <div ref={barWatch} className="xsl-bar-watch" aria-hidden="true" />
          <div className="xsl-bar" data-stuck={stuck || undefined} data-id="">
            <div className="xsl-types" role="group" aria-label={zh ? '按类别筛选愿望' : 'Filter wishes by category'}>
              <button
                type="button"
                aria-pressed={!showMine && category === 'all'}
                onClick={() => {
                  board.setCategory('all');
                  if (showMine) board.look('mine');
                }}
              >
                {zh ? '全部' : 'All'}
                <b>{data?.categoryCounts?.all ?? 0}</b>
              </button>
              {mine.rows.length > 0 && (
                <button type="button" className="xsws-own" aria-pressed={showMine} onClick={() => board.look('mine')}>
                  {zh ? '我许的' : 'Mine'}
                  <b>{mine.rows.length}</b>
                  {mineNews && <NewDot />}
                </button>
              )}
              {WISH_CATEGORIES.map((cat) => (
                <button
                  key={cat}
                  type="button"
                  data-type={cat}
                  aria-pressed={!showMine && category === cat}
                  onClick={() => {
                    board.setCategory(!showMine && category === cat ? 'all' : cat);
                    if (showMine) board.look('mine');
                  }}
                >
                  <i />
                  {wishCategoryName(cat, zh)}
                  <b>{data?.categoryCounts?.[cat] ?? 0}</b>
                </button>
              ))}
            </div>
          </div>

          {/* 自己写的没有几条，不用筛。 */}
          {!showMine && <div className="xsws-filters" data-id="">
            <Pick
              boxed
              label={zh ? '按进度筛选' : 'Status'}
              value={status}
              onChange={(val) => val !== status && board.look(val as 'all' | ModWishStatus)}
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
              onChange={(val) => board.setSort(val as ModWishSort)}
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
                onChange={(e) => board.setQ(e.target.value)}
              />
            </label>
          </div>}

          {trouble && (
            <p className="xsw-error" role="alert" style={{ marginTop: 12 }}>
              {trouble.text}
            </p>
          )}

          {data && !rows.length && !trouble && (
            <p className="xsws-empty">
              {board.filtered
                ? zh ? '没有找到符合条件的愿望，换个筛选条件试试，或直接写下你的点子。' : 'No matching wishes. Try clearing filters or post your own.'
                : zh ? '许愿台还是空的，来写下第一个最想实装的 Mod 吧！' : 'No wishes yet — post the first one!'}
            </p>
          )}

          <ul className="xsws-list" data-old={(loading && !showMine && rows.length > 0) || undefined}>
            {rows.map((row) => {
              const { id, item, own } = row;
              const isOpen = !wide && expanded === id;
              const now = item?.status ?? own?.mine.status ?? 'open';
              return (
                <li
                  key={id}
                  className="xsws-row"
                  data-id={id}
                  data-on={(wide && selected?.id === id) || undefined}
                >
                  <div className="xsws-row-head">
                    <span className="xsws-tile" data-type={item?.category} aria-hidden={own && hasNews(own.mine) ? undefined : true}>
                      {item && <b aria-hidden="true">{item.upvotes}</b>}
                      {item && <small aria-hidden="true">{zh ? '想要' : 'votes'}</small>}
                      {own && hasNews(own.mine) && <NewDot />}
                    </span>
                    <div className="xsws-row-body">
                      <button
                        type="button"
                        className="xsws-row-btn"
                        aria-expanded={wide ? undefined : isOpen}
                        onClick={() => {
                          setPickedId(id);
                          if (!wide) setExpanded((cur) => (cur === id ? '' : id));
                        }}
                      >
                        {item?.title ?? own?.mine.title}
                      </button>
                      <p className="xsws-row-brief">{item ? item.detail : own && lostText(own, zh)}</p>
                      <div className="xsws-row-meta">
                        <span className="xsws-badge" data-status={now}>
                          {wishStatusName(now, zh)}
                        </span>
                        {item && <span>{wishCategoryName(item.category, zh)}</span>}
                        {item && <span>{wishPlatformName(item.platform, zh)}</span>}
                        {item?.adminReply && <span className="xsws-replied-dot">{zh ? '官方已回复' : 'Official note'}</span>}
                        <Ago at={item?.createdAt ?? own?.mine.at ?? 0} />
                      </div>
                    </div>
                    {wide ? item && (
                      <Once
                        className="xsws-vote"
                        aria-pressed={item.viewerVoted}
                        aria-busy={board.isBusy(id) || undefined}
                        onPick={() => void vote(item)}
                      >
                        <Mark name={item.viewerVoted ? 'check' : 'plus'} />
                        {item.viewerVoted ? (zh ? '已想要' : 'Voted') : zh ? '我也想要' : 'Want'}
                      </Once>
                    ) : (
                      <Mark name="down" />
                    )}
                  </div>
                  {isOpen && <div className="xsws-inline">{detailOf(row)}</div>}
                </li>
              );
            })}
          </ul>

          {!showMine && pages > 1 && (
            <nav className="xsws-pages" aria-label={zh ? '许愿页码' : 'Wishlist pages'}>
              <button
                type="button"
                className="xs-btn xs-btn--outline"
                aria-disabled={page <= 1 || undefined}
                onClick={() => page > 1 && board.setPage(page - 1)}
              >
                {zh ? '上一页' : 'Previous'}
              </button>
              <span>{zh ? `第 ${page} 页，共 ${pages} 页` : `Page ${page} of ${pages}`}</span>
              <button
                type="button"
                className="xs-btn xs-btn--outline"
                aria-disabled={page >= pages || undefined}
                onClick={() => page < pages && board.setPage(page + 1)}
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
              detailOf(selected)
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
            board.sent();
          }}
        />
      )}

      {handling && (
        <HandleWish
          item={handling}
          onClose={() => setHandling(null)}
          onDone={(patch) => {
            board.patch(handling.id, patch);
            setHandling(null);
            void load();
          }}
        />
      )}
    </>
  );
}
