import { useEffect, useRef, useState, type RefObject } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { readFeedbackSeed, type FeedbackSeed } from '../../../shared/feedbackLink';
import type { PluginFeedbackItem, PluginFeedbackKind, PluginFeedbackPlatform } from '../../../shared/platformAccountClient';
import {
  FB_KINDS,
  FB_PLATFORMS,
  FB_STATUSES,
  fbKindName,
  fbLeadOf,
  fbPlatformName,
  fbStatusName,
  hasNews,
} from '../../feedback/facts';
import { FeedbackDetail } from '../../feedback/FeedbackDetail';
import { lostText, MineLost } from '../../feedback/MineLost';
import { NewDot } from '../../feedback/NewDot';
import { hushFailed, hushSent, useSending } from '../../feedback/sending';
import { modOf, targetOptions } from '../../feedback/targets';
import { useFeedbackBoard } from '../../feedback/useFeedbackBoard';
import { useFull, useSeen } from '../../feedback/useItems';
import type { MineRow } from '../../feedback/useMine';
import { writeWords } from '../../feedback/writeWords';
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
import { useShell, useZh } from '../shell';
import { HandleFeedback } from './HandleFeedback';
import { WriteFeedback } from './WriteFeedback';

const LINES = { zh: ['模组、启动器、网页，', '哪里不对写这里。'], en: ['Mods, launcher, site:', 'report it here.'] };
/** 回复画出来这么久才算看过：一换过去黄点就没了，会不知道是哪一条有新进展。 */
const READ = 1500;
/** 指着已经了结的一条这么久才去读全文，一扫而过的不读。 */
const REST = 300;

export function PluginFeedbackBoard({ box }: { box: RefObject<HTMLElement | null> }) {
  const zh = useZh();
  const { openContact } = useShell();
  const [params, setParams] = useSearchParams();
  const { items: catalogMods } = useCatalog();
  const initWrite = params.get('write') === '1';
  /** 从启动器、游戏或模组介绍页带来的，只在打开时读一次。 */
  const [seed, setSeed] = useState<FeedbackSeed>(() => (initWrite ? readFeedbackSeed(params) : {}));

  // 是来写反馈的，清单不跟着筛：要看得到别人写过的。
  const [startMod] = useState(() => (initWrite ? '' : (params.get('mod') ?? '')));
  const board = useFeedbackBoard({ startMod });
  const { data, rows, mine, mineNews, showMine, status, look, kind, platform, modFilter, q, page, pages, loading, trouble, load, patch } = board;
  const [writing, setWriting] = useState(initWrite);
  const [handling, setHandling] = useState<PluginFeedbackItem | null>(null);
  const [expanded, setExpanded] = useState('');
  const [pickedId, setPickedId] = useState('');
  const barWatch = useRef<HTMLDivElement>(null);
  const stuck = useStuck(barWatch);
  const hand = useHandOver();

  useEffect(() => {
    if (initWrite) {
      const next = new URLSearchParams(params);
      // 模组也一起去掉：留着的话，刷新以后清单就被它筛了。
      for (const name of ['write', 'mod', 'kind', 'on', 'v']) next.delete(name);
      setParams(next, { replace: true });
    }
    // 只在打开时去掉一次。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const { at, wide, hear, cross } = usePointed(box, '');
  const activeId = at || pickedId || rows[0]?.id || '';
  const selected = rows.find((row) => row.id === activeId) ?? rows[0];

  // 看过了：右边正写着它，或者手机上展开了它。看全部时默认写着的第一条不算，不是自己要看的。
  const reading = wide ? (showMine || (at || pickedId) === selected?.id ? selected : undefined) : rows.find((row) => row.id === expanded);
  useSeen(reading, mine.see, READ);
  useFull(wide ? selected : reading, mine.want, REST);

  // 接着再写一条时，版本和在哪里多半还是一样的；哪里有问题就不一定了。
  const forgetSeed = () => setSeed(({ platform: on, version }) => ({ platform: on, version }));
  const sending = useSending((done) => {
    if (done.at === 'failed') {
      // 说不准有没有交上去的，要去清单里看，清单得是新的。
      if (done.unsure) void load();
      return;
    }
    setWriting(false);
    forgetSeed();
    board.sent();
  });
  // 离开这一页，“已提交”就不再写着。
  useEffect(() => hushSent, []);

  const hasCatalogMod = (modId: string) => Boolean(modOf(catalogMods, modId));
  const detailOf = (id: string, item: PluginFeedbackItem | null, own: MineRow | undefined) =>
    item ? (
      <FeedbackDetail
        item={item}
        busy={board.isBusy(id)}
        hasModPage={hasCatalogMod(item.targetModId)}
        onVote={() => void board.vote(item)}
        onHandle={() => setHandling(item)}
        onDelete={() => void board.remove(item)}
      />
    ) : (
      own && <MineLost row={own} statusName={fbStatusName} onAgain={() => mine.again(id)} onForget={() => { mine.forget(id); hand(mainSpot); }} />
    );

  return (
    <>
      <div className="xsl-main" {...hear} onKeyDown={(event) => cross(event, selected?.id)}>
        <div data-id="">
          <Head lines={LINES[zh ? 'zh' : 'en']}>
            <p className="xsa-lead">
              <Clauses text={fbLeadOf(data?.counts, zh)} />
            </p>
            <div className="xsw-acts">
              <button type="button" className="xs-btn xs-btn--primary" onClick={() => { hushSent(); setWriting(true); }}>
                <Mark name="plus" />
                {zh ? '写问题反馈' : 'Report an issue'}
              </button>
              <button type="button" className="xs-btn xs-btn--quiet" onClick={openContact}>
                {zh ? '急着解决，可以加 QQ 群问' : 'In a hurry? Ask in the QQ groups'}
              </button>
            </div>
          </Head>
          <p className="xsws-fine" role="status">
            {sending.at === 'sent' ? writeWords(zh).sent : ''}
          </p>
        </div>

        <div className="xsws-board" aria-busy={loading || undefined}>
          <div ref={barWatch} className="xsl-bar-watch" aria-hidden="true" />
          <div className="xsl-bar" data-stuck={stuck || undefined} data-id="">
            <div className="xsl-types" role="group" aria-label={zh ? '按处理进度筛选' : 'Filter by status'}>
              <button
                type="button"
                aria-pressed={!showMine && status === 'all'}
                onClick={() => look('all')}
              >
                {zh ? '全部' : 'All'}
                <b>{data?.counts?.all ?? 0}</b>
              </button>
              {mine.rows.length > 0 && (
                <button type="button" className="xsws-own" aria-pressed={showMine} onClick={() => look('mine')}>
                  {zh ? '我提交的' : 'Mine'}
                  <b>{mine.rows.length}</b>
                  {mineNews && <NewDot />}
                </button>
              )}
              {FB_STATUSES.map((st) => (
                <button
                  key={st}
                  type="button"
                  aria-pressed={!showMine && status === st}
                  onClick={() => look(st)}
                >
                  <i className="xsws-step" data-status={st} aria-hidden="true" />
                  {fbStatusName(st, zh)}
                  <b>{data?.counts?.[st] ?? 0}</b>
                </button>
              ))}
            </div>
          </div>

          {/* 自己写的没有几条，不用筛。 */}
          {!showMine && <div className="xsws-filters" data-id="">
            <Pick
              boxed
              label={zh ? '按哪里有问题筛选' : 'What has the problem'}
              value={modFilter}
              onChange={board.setModFilter}
            >
              <option value="">{zh ? '全部模组' : 'All mods'}</option>
              {targetOptions(catalogMods, zh)}
            </Pick>

            <Pick
              boxed
              label={zh ? '按在哪里遇到的筛选' : 'Where it happened'}
              value={platform}
              onChange={(val) => board.setPlatform(val as 'all' | PluginFeedbackPlatform)}
            >
              <option value="all">{zh ? '全部平台' : 'All platforms'}</option>
              {FB_PLATFORMS.map((p) => (
                <option key={p} value={p}>
                  {fbPlatformName(p, zh)}
                </option>
              ))}
            </Pick>

            <Pick
              boxed
              label={zh ? '按类型筛选' : 'Issue type'}
              value={kind}
              onChange={(val) => board.setKind(val as 'all' | PluginFeedbackKind)}
            >
              <option value="all">{zh ? '全部类型' : 'All types'}</option>
              {FB_KINDS.map((k) => (
                <option key={k} value={k}>
                  {fbKindName(k, zh)}
                </option>
              ))}
            </Pick>

            <label className="xsl-search">
              <Lens />
              <input
                type="search"
                value={q}
                placeholder={zh ? '搜索反馈' : 'Search reports'}
                aria-label={zh ? '搜索反馈' : 'Search reports'}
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
                ? zh ? '没有找到符合条件的反馈记录。' : 'No matching reports found.'
                : zh ? '暂无反馈。遇到问题可以写下第一条。' : 'No reports yet. You can write the first one.'}
            </p>
          )}

          <ul className="xsws-list" data-old={(loading && !showMine && rows.length > 0) || undefined}>
            {rows.map(({ id, item, own }) => {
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
                    <span className="xsws-step-box">
                      <i className="xsws-step" data-status={now} aria-hidden="true" />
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
                          {fbStatusName(now, zh)}
                        </span>
                        {item?.targetModName && (
                          <span className="xsws-badge xsws-badge--mod" data-type="tool">
                            {item.targetModName}
                          </span>
                        )}
                        {item && <span>{fbPlatformName(item.platform, zh)}</span>}
                        {item && <span>{fbKindName(item.kind, zh)}</span>}
                        {item?.adminReply && <span className="xsws-replied-dot">{zh ? '官方已回复' : 'Official reply'}</span>}
                        <Ago at={item?.createdAt ?? own?.mine.at ?? 0} />
                      </div>
                    </div>
                    {wide ? item && (
                      <Once
                        className="xsws-vote"
                        aria-pressed={item.viewerVoted}
                        aria-busy={board.isBusy(item.id) || undefined}
                        onPick={() => void board.vote(item)}
                      >
                        <Mark name={item.viewerVoted ? 'check' : 'plus'} />
                        {zh ? '我也是' : 'Me too'}
                        {item.upvotes > 0 && <b>{item.upvotes}</b>}
                      </Once>
                    ) : (
                      <Mark name="down" />
                    )}
                  </div>
                  {isOpen && (
                    <div className="xsws-inline">{detailOf(id, item, own)}</div>
                  )}
                </li>
              );
            })}
          </ul>

          {!showMine && pages > 1 && (
            <nav className="xsws-pages" aria-label={zh ? '反馈页码' : 'Feedback pages'}>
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
        <aside className="xsl-side" aria-label={zh ? '正在看的反馈' : 'Selected report'} onKeyDown={(event) => cross(event, selected?.id)}>
          <div className="xsws-inspector">
            {selected ? (
              detailOf(selected.id, selected.item, selected.own)
            ) : (
              <div className="xsws-ins-empty">
                <h3 className="xs-serif" style={{ fontSize: 22, marginBottom: 8 }}>
                  {zh ? '这样写，修起来最快' : 'How to get it fixed faster'}
                </h3>
                <p>{zh ? '写上这三样：' : 'These three things help the most:'}</p>
                <ul>
                  <li>{zh ? '哪个模组，在电脑还是手机上，哪个游戏渠道' : 'Which mod, on PC or phone, and which game channel'}</li>
                  <li>{zh ? '版本号，在启动器“检查与反馈”页可以一键复制' : 'The version. Copy it in one click from “Checks & feedback” in the launcher'}</li>
                  <li>{zh ? '做了什么以后出现，有没有报错' : 'What you did before it happened, and any error shown'}</li>
                </ul>
                <p style={{ marginTop: 14 }}>
                  <Link className="xs-link" to="/bot?section=feedback">
                    {zh ? 'QQ 机器人的问题，前往 Bot 反馈' : 'For the QQ bot, use Bot feedback'}
                    <Mark name="go" />
                  </Link>
                </p>
              </div>
            )}
          </div>
        </aside>
      )}

      {writing && (
        <WriteFeedback
          seed={{ ...seed, mod: modFilter || seed.mod }}
          onVoted={patch}
          onClose={() => {
            setWriting(false);
            forgetSeed();
            if (hushFailed()) void load();
          }}
        />
      )}

      {handling && (
        <HandleFeedback
          item={handling}
          onClose={() => setHandling(null)}
          onDone={(next) => {
            patch(handling.id, next);
            setHandling(null);
            void load();
          }}
        />
      )}
    </>
  );
}
