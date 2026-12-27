import { useCallback, useEffect, useRef, useState, type RefObject } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import {
  deletePluginFeedback,
  fetchPluginFeedback,
  togglePluginFeedbackVote,
  usePlatformAccount,
  type PluginFeedbackItem,
  type PluginFeedbackKind,
  type PluginFeedbackListResponse,
  type PluginFeedbackPlatform,
  type PluginFeedbackStatus,
} from '../../../shared/platformAccountClient';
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
  FB_KINDS,
  FB_PLATFORMS,
  FB_STATUSES,
  fbKindName,
  fbLeadOf,
  fbPlatformName,
  fbStatusName,
  pagesOf,
  SYSTEM_TARGETS,
} from './facts';
import { HandleFeedback } from './HandleFeedback';
import { WriteFeedback } from './WriteFeedback';

const LINES = { zh: ['哪个插件不对，', '集中写这里。'], en: ['Plugin issue?', 'Report it here.'] };
const PAGE_SIZE = 15;

function FeedbackDetail({
  item,
  busy,
  onVote,
  onHandle,
  onDelete,
  hasModPage,
}: {
  item: PluginFeedbackItem;
  busy: boolean;
  onVote: () => void;
  onHandle: () => void;
  onDelete: () => void;
  hasModPage: boolean;
}) {
  const zh = useZh();
  return (
    <>
      <div className="xsws-ins-head">
        <span className="xsws-badge" data-status={item.status}>
          <i className="xsws-step" data-status={item.status} aria-hidden="true" />
          {fbStatusName(item.status, zh)}
        </span>
        <span className="xsws-badge">{fbKindName(item.kind, zh)}</span>
      </div>
      <h3 className="xs-serif">{item.title}</h3>
      <div className="xsws-ins-author">
        <span className="xsws-ins-author-who">
          <Avatar name={item.authorName} url={item.authorAvatarUrl} size={22} />
          {item.authorName}
          {item.canManage && item.authorUid !== null && <span>UID {item.authorUid}</span>}
        </span>
        <span>{fbPlatformName(item.platform, zh)}</span>
        {item.appVersion && <span>{item.appVersion}</span>}
        <Ago at={item.createdAt} />
      </div>
      {item.targetModName && (
        <div className="xsws-ins-ref">
          <strong>{zh ? '涉及插件' : 'Plugin'}</strong>
          {hasModPage && item.targetModId ? (
            <Link className="xs-link" to={`/mod/${encodeURIComponent(item.targetModId)}`}>
              {item.targetModName}
              <Mark name="go" />
            </Link>
          ) : (
            item.targetModName
          )}
        </div>
      )}
      <p className="xsws-ins-detail">{item.detail}</p>
      {item.adminReply ? (
        <div className="xsws-ins-reply">
          <div className="xsws-ins-reply-head">
            <span>{item.repliedBy || (zh ? '星枢官方' : 'XingShu')}</span>
            {item.repliedAt > 0 && <Ago at={item.repliedAt} />}
          </div>
          <p>{item.adminReply}</p>
        </div>
      ) : (
        <div className="xsws-ins-ref">
          {item.status === 'open'
            ? zh ? '已收到这条反馈，等待排查回复。' : 'Received. Waiting for investigation.'
            : zh ? `当前状态：${fbStatusName(item.status, zh)}。` : `Status: ${fbStatusName(item.status, zh)}.`}
        </div>
      )}
      {item.canManage && item.contact && (
        <div className="xsws-ins-contact">
          <strong>{zh ? '联系方式（仅管理员可见）：' : 'Contact (admins only): '}</strong>
          {item.contact}
        </div>
      )}
      <div className="xsws-ins-acts">
        <Once className="xsws-vote" aria-pressed={item.viewerVoted} aria-busy={busy || undefined} onPick={onVote}>
          <Mark name={item.viewerVoted ? 'check' : 'plus'} />
          {item.viewerVoted ? (zh ? '已标记同感' : 'Me too') : zh ? '我也是' : 'Me too'}
          <b>{item.upvotes}</b>
        </Once>
        {item.canManage && (
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={onHandle}>
            {item.adminReply ? (zh ? '修改回复' : 'Edit reply') : zh ? '处理这一条' : 'Respond'}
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

export function PluginFeedbackBoard({ box }: { box: RefObject<HTMLElement | null> }) {
  const zh = useZh();
  const { user, token } = usePlatformAccount();
  const authKey = `${user?.id ?? ''}:${token ? '1' : '0'}`;
  const [params, setParams] = useSearchParams();
  const { items: catalogMods } = useCatalog();
  const initMod = params.get('mod') ?? '';
  const initWrite = params.get('write') === '1';

  const [data, setData] = useState<PluginFeedbackListResponse | null>(null);
  const [status, setStatus] = useState<'all' | PluginFeedbackStatus>('all');
  const [kind, setKind] = useState<'all' | PluginFeedbackKind>('all');
  const [platform, setPlatform] = useState<'all' | PluginFeedbackPlatform>('all');
  const [modFilter, setModFilter] = useState<string>(initMod);
  const [q, setQ] = useState('');
  const [page, setPage] = useState(1);
  const [loading, setLoading] = useState(true);
  const [trouble, setTrouble] = useState('');
  const [busyIds, setBusyIds] = useState<readonly string[]>([]);
  const [writing, setWriting] = useState(initWrite);
  const [handling, setHandling] = useState<PluginFeedbackItem | null>(null);
  const [sent, setSent] = useState(false);
  const [expanded, setExpanded] = useState('');
  const [pickedId, setPickedId] = useState('');
  const barWatch = useRef<HTMLDivElement>(null);
  const stuck = useStuck(barWatch);
  const reqSeq = useRef(0);

  useEffect(() => {
    if (initWrite) {
      const next = new URLSearchParams(params);
      next.delete('write');
      setParams(next, { replace: true });
    }
    // Only clear ?write=1 once on entry
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const load = useCallback(async () => {
    const seq = ++reqSeq.current;
    setLoading(true);
    setTrouble('');
    try {
      const res = await fetchPluginFeedback({
        status,
        kind,
        platform,
        mod: modFilter,
        q,
        page,
        limit: PAGE_SIZE,
      });
      if (seq !== reqSeq.current) return;
      setData(res);
    } catch (err) {
      if (seq !== reqSeq.current) return;
      setTrouble(whyNot(err, zh, zh ? '插件反馈列表暂时没有读到，请稍后重试。' : 'Could not load feedback reports.'));
    } finally {
      if (seq === reqSeq.current) setLoading(false);
    }
  }, [status, kind, platform, modFilter, q, page, zh, authKey]);

  useEffect(() => {
    const timer = window.setTimeout(() => void load(), q ? 220 : 0);
    return () => window.clearTimeout(timer);
  }, [load, q]);

  const { at, wide, hear, cross } = usePointed(box, '');
  const items = data?.items ?? [];
  const activeId = at || pickedId || items[0]?.id || '';
  const selected = items.find((fb) => fb.id === activeId) ?? items[0];
  const pages = data ? pagesOf(data.total, data.pageSize) : 1;

  const markBusy = (id: string, on: boolean) =>
    setBusyIds((cur) => (on ? (cur.includes(id) ? cur : [...cur, id]) : cur.filter((x) => x !== id)));

  const vote = async (item: PluginFeedbackItem) => {
    if (busyIds.includes(item.id)) return;
    markBusy(item.id, true);
    try {
      const res = await togglePluginFeedbackVote(item.id);
      setData((cur) =>
        cur
          ? {
              ...cur,
              items: cur.items.map((it) =>
                it.id === item.id ? { ...it, upvotes: res.upvotes, viewerVoted: res.viewerVoted } : it,
              ),
            }
          : cur,
      );
    } catch (err) {
      setTrouble(whyNot(err, zh, zh ? '操作失败，请稍后重试。' : 'Vote failed.'));
    } finally {
      markBusy(item.id, false);
    }
  };

  const remove = async (item: PluginFeedbackItem) => {
    if (busyIds.includes(item.id)) return;
    markBusy(item.id, true);
    try {
      await deletePluginFeedback(item.id);
      await load();
    } catch (err) {
      setTrouble(whyNot(err, zh, zh ? '删除失败，请稍后重试。' : 'Delete failed.'));
    } finally {
      markBusy(item.id, false);
    }
  };

  const hasCatalogMod = (modId: string) => Boolean(modId && catalogMods.some((m) => m.id === modId || m.slug === modId));
  const initialModName = catalogMods.find((m) => m.id === modFilter || m.slug === modFilter)?.name;

  return (
    <>
      <div className="xsl-main" {...hear} onKeyDown={(event) => cross(event, selected?.id)}>
        <div data-id="">
          <Head lines={LINES[zh ? 'zh' : 'en']}>
            <p className="xsa-lead">
              <Clauses text={fbLeadOf(data?.counts, zh)} />
            </p>
            <div className="xsw-acts">
              <button type="button" className="xs-btn xs-btn--primary" onClick={() => { setSent(false); setWriting(true); }}>
                <Mark name="plus" />
                {zh ? '提交插件问题' : 'Report an issue'}
              </button>
            </div>
          </Head>
          <p className="xsws-fine" role="status">
            {sent ? (zh ? '问题反馈已提交，处理进度和回复会显示在列表里。' : 'Report submitted. Updates will appear here.') : ''}
          </p>
        </div>

        <div className="xsws-board" aria-busy={loading || undefined}>
          <div ref={barWatch} className="xsl-bar-watch" aria-hidden="true" />
          <div className="xsl-bar" data-stuck={stuck || undefined} data-id="">
            <div className="xsl-types" role="group" aria-label={zh ? '按处理进度筛选' : 'Filter by status'}>
              <button
                type="button"
                aria-pressed={status === 'all'}
                onClick={() => {
                  setStatus('all');
                  setPage(1);
                }}
              >
                {zh ? '全部' : 'All'}
                <b>{data?.counts?.all ?? 0}</b>
              </button>
              {FB_STATUSES.map((st) => (
                <button
                  key={st}
                  type="button"
                  aria-pressed={status === st}
                  onClick={() => {
                    setStatus((cur) => (cur === st ? 'all' : st));
                    setPage(1);
                  }}
                >
                  <i className="xsws-step" data-status={st} aria-hidden="true" />
                  {fbStatusName(st, zh)}
                  <b>{data?.counts?.[st] ?? 0}</b>
                </button>
              ))}
            </div>
          </div>

          <div className="xsws-filters" data-id="">
            <Pick
              boxed
              label={zh ? '按插件筛选' : 'Plugin'}
              value={modFilter}
              onChange={(val) => {
                setModFilter(val);
                setPage(1);
              }}
            >
              <option value="">{zh ? '全部插件' : 'All plugins'}</option>
              <optgroup label={zh ? '星枢本体' : 'XingShu Core'}>
                {SYSTEM_TARGETS.map((s) => (
                  <option key={s.id} value={s.id}>
                    {zh ? s.zh : s.en}
                  </option>
                ))}
              </optgroup>
              {catalogMods.length > 0 && (
                <optgroup label={zh ? '工坊模组与官方模块' : 'Workshop mods & modules'}>
                  {catalogMods.map((m) => (
                    <option key={m.id} value={m.id}>
                      {m.name}
                    </option>
                  ))}
                </optgroup>
              )}
            </Pick>

            <Pick
              boxed
              label={zh ? '按端别筛选' : 'Platform'}
              value={platform}
              onChange={(val) => {
                setPlatform(val as 'all' | PluginFeedbackPlatform);
                setPage(1);
              }}
            >
              <option value="all">{zh ? '全部端别' : 'All platforms'}</option>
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
              onChange={(val) => {
                setKind(val as 'all' | PluginFeedbackKind);
                setPage(1);
              }}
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
                placeholder={zh ? '搜插件或现象' : 'Search reports'}
                aria-label={zh ? '搜索插件问题' : 'Search reports'}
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
              {q || status !== 'all' || kind !== 'all' || platform !== 'all' || modFilter
                ? zh ? '没有找到符合条件的反馈记录。' : 'No matching reports found.'
                : zh ? '还没有人提交插件问题，遇到异常可以随时写第一条。' : 'No plugin issues reported yet.'}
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
                    <span className="xsws-step-box" aria-hidden="true">
                      <i className="xsws-step" data-status={item.status} />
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
                          {fbStatusName(item.status, zh)}
                        </span>
                        {item.targetModName && (
                          <span className="xsws-badge xsws-badge--mod" data-type="tool">
                            {item.targetModName}
                          </span>
                        )}
                        <span>{fbPlatformName(item.platform, zh)}</span>
                        <span>{fbKindName(item.kind, zh)}</span>
                        {item.adminReply && <span className="xsws-replied-dot">{zh ? '官方已回复' : 'Official reply'}</span>}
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
                        {zh ? '我也是' : 'Me too'}
                        {item.upvotes > 0 && <b>{item.upvotes}</b>}
                      </Once>
                    ) : (
                      <Mark name="down" />
                    )}
                  </div>
                  {isOpen && (
                    <div className="xsws-inline">
                      <FeedbackDetail
                        item={item}
                        busy={busyIds.includes(item.id)}
                        hasModPage={hasCatalogMod(item.targetModId)}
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
            <nav className="xsws-pages" aria-label={zh ? '反馈页码' : 'Feedback pages'}>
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
        <aside className="xsl-side" aria-label={zh ? '正在看的反馈' : 'Selected report'} onKeyDown={(event) => cross(event, selected?.id)}>
          <div className="xsws-inspector">
            {selected ? (
              <FeedbackDetail
                item={selected}
                busy={busyIds.includes(selected.id)}
                hasModPage={hasCatalogMod(selected.targetModId)}
                onVote={() => void vote(selected)}
                onHandle={() => setHandling(selected)}
                onDelete={() => void remove(selected)}
              />
            ) : (
              <div className="xsws-ins-empty">
                <h3 className="xs-serif" style={{ fontSize: 22, marginBottom: 8 }}>
                  {zh ? '这样写，修起来最快' : 'How to get issues fixed faster'}
                </h3>
                <p>{zh ? '提交插件或启动器异常时，带上这三项最省排查时间：' : 'Including these three details helps us reproduce quickly:'}</p>
                <ul>
                  <li>{zh ? '出问题的具体插件名称与运行端别（PC 四渠 / 安卓 PE）' : 'Exact plugin name and platform (PC channel or Android PE)'}</li>
                  <li>{zh ? '启动器与核心版本号（如 v0.3.4 / r8.95）' : 'Launcher and runtime version (e.g. v0.3.4 / r8.95)'}</li>
                  <li>{zh ? '触发步骤、局内模式以及是否有报错弹窗或画面错位' : 'Steps to reproduce, game mode, and visible error or overlap'}</li>
                </ul>
                <p style={{ marginTop: 14 }}>
                  <Link className="xs-link" to="/bot?section=feedback">
                    {zh ? '如果是 QQ 机器人指令问题，前往 Bot 反馈' : 'For QQ Bot command issues, use Bot Feedback'}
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
          initialModId={modFilter || undefined}
          initialModName={initialModName}
          onClose={() => setWriting(false)}
          onSent={() => {
            setWriting(false);
            setSent(true);
            setStatus('all');
            setPage(1);
            void load();
          }}
        />
      )}

      {handling && (
        <HandleFeedback
          item={handling}
          onClose={() => setHandling(null)}
          onDone={(patch) => {
            const id = handling.id;
            setData((cur) =>
              cur ? { ...cur, items: cur.items.map((it) => (it.id === id ? { ...it, ...patch } : it)) } : cur,
            );
            setHandling(null);
            void load();
          }}
        />
      )}
    </>
  );
}
