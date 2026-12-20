import React, { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import { Link, useLocation, useSearchParams } from 'react-router-dom';
import {
  ChevronDown,
  ChevronRight,
  Loader2,
  Sparkles,
  Star,
  Trash2,
  Upload,
} from 'lucide-react';
import {
  analyzeReplayById,
  uploadReplayFile,
  type ReplayAnalysisReport,
} from '../../shared/webCloudClient';
import { isTauriRuntime } from '../../shared/runtime';
import { REPLAY_DROP_HINT, replayFileError } from '../../shared/replayDrop';
import {
  DEFAULT_SERVER,
  formatDuration,
  formatTime,
  replayOutcome,
  replayReportPerspective,
  replayRoundLabel,
} from './replay/replayShared';
import {
  HISTORY_KEY,
  MAX_RECENT,
  ReplayHistoryWatch,
  ReplayNoteConflict,
  ReplaySession,
  historyKeyFor,
  readReplayHistory,
  removeReplayHistory,
  sameReplayRecord,
  toggleReplayFavorite,
  updateReplayNote,
  upsertReplayHistory,
  type ReplayHistoryRecord,
} from './replay/replayHistory';
import { ReplayNoteInput } from './replay/ReplayNoteInput';
import { ReplayOverviewTabs } from './replay/ReplayOverviewTabs';
import { ReplayBoardView } from './replay/ReplayBoardView';
import { findReplayMoments } from './replay/replayMoments';
import {
  buildReplayLink, readReplayRoute, requestForReplayRoute, resolveReplayStep, type ReplayPageRequest,
} from './replay/replayLink';
import { CopyReplayLink, ReplayMomentsPanel } from './replay/ReplayMomentsPanel';
import {
  ReplayChipsTab,
  ReplayExportsTab,
  ReplayFullReportTab,
} from './replay/ReplayChipsAndExports';
import './replay/replay.css';

type ReplayTabKey = 'overview' | 'board' | 'chips' | 'report' | 'export';

export const ReplayAnalyzerPage: React.FC = () => {
  const [searchParams, setSearchParams] = useSearchParams();
  const { state: routeState, key: routeKey } = useLocation();
  const tabsRef = useRef<HTMLElement>(null);
  const request = useRef<ReplayPageRequest | null>(null);
  const fileInputRef = useRef<HTMLInputElement | null>(null);
  const preservedRoute = useRef<{ baseKey: string; routeKey?: string; awaiting: boolean } | null>(null);
  const [session] = useState(() => new ReplaySession());
  const desktop = isTauriRuntime();
  const [pendingFile, setPendingFile] = useState<File | null>(null);
  const [uploadHint, setUploadHint] = useState('');
  const { mid: queryMid, privateLink, invalid: invalidLink } = readReplayRoute(searchParams);

  const [replayInput, setReplayInput] = useState(queryMid);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');
  const [loaded, setLoaded] = useState<{
    report: ReplayAnalysisReport; source: ReplayHistoryRecord['source']; saved?: ReplayHistoryRecord; revision: number;
  } | null>(null);
  const report = loaded?.report;
  const outcome = report && replayOutcome(report);
  const moments = useMemo(() => report ? findReplayMoments(report) : [], [report]);
  const shareUrl = report && loaded?.source === 'id' ? buildReplayLink(report) : null;
  const [activeTab, setActiveTab] = useState<ReplayTabKey>('overview');
  const [boardStepIndex, setBoardStepIndex] = useState(0);
  const [linkNotice, setLinkNotice] = useState('');
  const [dragging, setDragging] = useState(false);

  const [{ items: history, issue: historyIssue }, setHistory] = useState(readReplayHistory);
  const [historyOpen, setHistoryOpen] = useState(false);
  const [shareOpen, setShareOpen] = useState(false);
  const [historyTab, setHistoryTab] = useState<'recent' | 'favorite' | 'notes'>('recent');

  const changeHistory = useCallback((change: () => ReplayHistoryRecord[]) => {
    try {
      const items = change();
      session.retain(items);
      setHistory({ items, issue: '' });
      return items;
    } catch (error) {
      setHistory(prev => ({ ...prev, issue: error instanceof ReplayNoteConflict
        ? error.message : '本机历史更改未保存，请检查存储权限和剩余空间后重试。' }));
    }
  }, [session]);

  const saveNote = (key: string, value: string, original: string) =>
    !!changeHistory(() => updateReplayNote(key, value, original));

  useEffect(() => {
    const refresh = (event: StorageEvent) => {
      if (event.key !== HISTORY_KEY && event.key !== null) return;
      request.current?.watch?.observe(event);
      const snapshot = readReplayHistory();
      session.retain(snapshot.items);
      setHistory(snapshot);
    };
    const nativeDrop = () => {
      setPendingFile(null);
      setUploadHint('未上传文件。请点击「选择 .rep 文件」，确认后再上传。');
      fileInputRef.current?.parentElement?.scrollIntoView({ block: 'center' });
    };
    window.addEventListener('storage', refresh);
    window.addEventListener(REPLAY_DROP_HINT, nativeDrop);
    return () => {
      window.removeEventListener('storage', refresh);
      window.removeEventListener(REPLAY_DROP_HINT, nativeDrop);
    };
  }, [session]);

  const selectFile = (file: File) => {
    const issue = replayFileError(file);
    setError('');
    setUploadHint(issue);
    setPendingFile(issue ? null : file);
    setHistoryOpen(false);
    fileInputRef.current?.parentElement?.scrollIntoView({ block: 'center' });
  };

  const applyReport = useCallback((next: ReplayAnalysisReport, source: ReplayHistoryRecord['source'],
    watch: ReplayHistoryWatch | null) => {
    // Profile and moment links never write to shared-device history.
    let saved: ReplayHistoryRecord | undefined;
    if (watch) {
      const items = changeHistory(() => upsertReplayHistory(next, source, watch));
      saved = items && watch.saved;
      if (saved) session.remember(next, saved);
    }
    setLoaded(prev => ({ report: next, source, saved, revision: (prev?.revision ?? 0) + 1 }));
    setBoardStepIndex(0);
    setActiveTab('overview');
    setError('');
    setPendingFile(null);
    setUploadHint('');
    setShareOpen(false);
    setHistoryOpen(false);
  }, [changeHistory, session]);

  const runAnalysis = useCallback(async (input: File | string, fromLink = false) => {
    const mid = typeof input === 'string' ? input.trim() : null;
    if (mid === '') {
      setError('请输入对局回放编号，或导入本地 .rep 文件');
      return;
    }
    request.current?.controller.abort();
    const controller = new AbortController();
    const retryPrivate = privateLink && mid === queryMid;
    const watch = retryPrivate ? null : new ReplayHistoryWatch(history);
    request.current = { controller, watch, autoMid: fromLink ? mid : null };
    setLoading(true);
    setError('');
    try {
      const res = typeof input === 'string'
        ? await analyzeReplayById(input, DEFAULT_SERVER, controller.signal)
        : await uploadReplayFile(input, controller.signal);
      if (controller.signal.aborted) return;
      applyReport(res, mid ? 'id' : 'upload', watch);
      if (!mid) setReplayInput('');
      if (!fromLink && !retryPrivate) {
        setSearchParams(mid ? { mid, server: DEFAULT_SERVER } : {}, { replace: true, state: routeState });
      }
    } catch (err) {
      if (!controller.signal.aborted) setError(err instanceof Error ? err.message : String(err));
    } finally {
      if (request.current?.controller === controller) {
        request.current = null;
        setLoading(false);
      }
    }
  }, [applyReport, privateLink, queryMid, routeState, setSearchParams, history]);

  useLayoutEffect(() => () => {
    request.current?.controller.abort();
    request.current = null;
  }, []);

  if (preservedRoute.current?.awaiting && privateLink && queryMid) {
    preservedRoute.current = { baseKey: preservedRoute.current.baseKey, routeKey, awaiting: false };
  }

  useLayoutEffect(() => {
    if (preservedRoute.current && !preservedRoute.current.awaiting && preservedRoute.current.routeKey === routeKey) {
      return;
    }
    preservedRoute.current = null;
    request.current = requestForReplayRoute(request.current, queryMid, privateLink);
    setLoading(!!request.current);
    setLinkNotice('');
    setReplayInput(queryMid);
    setPendingFile(null);
    setUploadHint('');
    setError(invalidLink ? '链接中的回放编号或服务器无效，请输入国服回放编号。' : '');
    setHistoryOpen(false);
    setShareOpen(false);
    if (!queryMid) {
      // Removing a deep link must not leave the previous private ID in the form.
      // A file explicitly opened through the picker has no URL of its own.
      setLoaded(prev => !invalidLink && prev?.source === 'upload' ? prev : null);
      setActiveTab('overview');
      setBoardStepIndex(0);
    } else {
      setLoaded(prev => prev?.source === 'id' && prev.report.replayId === queryMid ? prev : null);
    }
  }, [routeKey, queryMid, privateLink, invalidLink]);

  // Schedule network work after passive effects. A layout-effect timer may fire
  // before Strict Mode has replayed and cleaned up the first mount.
  useEffect(() => {
    if (!queryMid || request.current || (loaded?.source === 'id' && report?.replayId === queryMid)) return;
    const timer = window.setTimeout(() => {
      if (!request.current) void runAnalysis(queryMid, true);
    }, 0);
    return () => window.clearTimeout(timer);
    // Step-only changes are resolved below against the same report.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [routeKey, queryMid, privateLink]);

  const selectStep = useCallback((idx: number) => {
    setLinkNotice('');
    setBoardStepIndex(Math.max(0, idx));
  }, []);

  const jumpToStep = useCallback((idx: number) => {
    selectStep(idx);
    setActiveTab('board');
    tabsRef.current?.focus({ preventScroll: true });
    tabsRef.current?.scrollIntoView({ block: 'start' });
  }, [selectStep]);

  const linked = loaded?.source === 'id' && report?.replayId === queryMid;
  // Reopen the target and reset playback on each navigation, even at the same offset.
  const playbackKey = routeKey === preservedRoute.current?.routeKey ? preservedRoute.current.baseKey : routeKey + ':' + (loaded?.revision ?? 0);
  useEffect(() => {
    if (!linked || !report) return;
    const { index, notice } = resolveReplayStep(report, searchParams, moments);
    if (index !== null) jumpToStep(index);
    else setActiveTab('overview');
    setLinkNotice(notice);
    // Only re-resolve when playbackKey / report / moments change; flipping history=off after
    // local deletion intentionally keeps playbackKey stable so the viewer stays on the same step.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [playbackKey, linked, report, jumpToStep, moments]);

  // Keep the open report readable after deletion. Refreshing this entry must
  // not silently recreate it, including after deletion in another window.
  useEffect(() => {
    if (!linked || privateLink || loading || historyIssue ||
        history.some(item => item.key === historyKeyFor(queryMid, DEFAULT_SERVER, 'id'))) return;
    preservedRoute.current = { baseKey: playbackKey, awaiting: true };
    const params = new URLSearchParams(searchParams);
    params.set('history', 'off');
    setSearchParams(params, { replace: true, state: routeState });
  }, [linked, privateLink, loading, historyIssue, history, queryMid, playbackKey, searchParams, setSearchParams, routeState]);

  const recent = history.slice(0, MAX_RECENT);
  const favorites = history.filter(item => item.favorite);
  const annotated = history.filter(item => item.note.trim());
  const visibleHistory = historyTab === 'favorite' ? favorites : historyTab === 'notes' ? annotated : recent;
  const historyWarning = historyIssue && <div role="alert" className="replay-notice">{historyIssue}</div>;

  const saved = loaded?.saved;
  const activeHistoryEntry = saved && !(linked && privateLink)
    ? history.find(item => sameReplayRecord(item, saved))
    : undefined;

  return (
    <div className="replay-page">
      <section className="replay-hero no-print">
        <div>
          <div className="replay-kicker">REPLAY / 对局复盘</div>
          <h1>从一局回放，看清每一轮。</h1>
          <p className="replay-hero-sub">
            输入对局编号或导入 .rep 文件。PVP 回看领先变化和个人表现，PVE 回看任务进度和队友配合。
          </p>
        </div>

        <form
          className="replay-lookup-form"
          onSubmit={(e) => {
            e.preventDefault();
            if (!loading) void runAnalysis(replayInput);
          }}
        >
          <div className="replay-lookup-row">
            <select
              className="replay-select"
              value={DEFAULT_SERVER}
              aria-label="回放服务器"
              disabled
            >
              <option value="cn">国服</option>
            </select>

            <input
              type="text"
              className="replay-input"
              placeholder="输入 16 位对局回放编号（如 1797253652230683）"
              aria-label="对局回放编号"
              value={replayInput}
              onChange={(e) => setReplayInput(e.target.value)}
              disabled={loading}
            />

            <button type="submit" className="btn btn-primary" disabled={loading}>
              {loading ? <Loader2 size={15} className="spin" /> : <Sparkles size={15} />}
              <span>{loading ? '解析中…' : '分析回放'}</span>
            </button>
            {loading && <button type="button" className="btn" onClick={() => request.current?.controller.abort()}>取消解析</button>}
          </div>

          <div className="replay-actions-sub">
            <span>编号可在游戏对局记录或 UID 战绩列表中复制</span>
            <Link
              className="replay-link-btn"
              to={isTauriRuntime() ? '/player/matches' : '/stats/me'}
              style={{ textDecoration: 'none' }}
            >
              {isTauriRuntime() ? '去「对战记录」选择对局 →' : '没有编号？去「我的战绩分析」查 UID →'}
            </Link>
          </div>

          <div
            className={`replay-dropzone${dragging ? ' dragging' : ''}`}
            onDragOver={(e) => {
              e.preventDefault();
              if (!desktop) setDragging(true);
            }}
            onDragLeave={() => setDragging(false)}
            onDrop={(e) => {
              e.preventDefault();
              setDragging(false);
              const file = e.dataTransfer.files?.[0];
              if (file && !loading && !desktop) selectFile(file);
            }}
          >
            <input
              ref={fileInputRef}
              type="file"
              accept=".rep"
              style={{ display: 'none' }}
              onChange={(e) => {
                const file = e.target.files?.[0];
                if (file && !loading) selectFile(file);
                e.target.value = '';
              }}
            />
            <button
              type="button"
              className="replay-link-btn"
              disabled={loading}
              onClick={() => fileInputRef.current?.click()}
            >
              <Upload size={14} />
              <span>选择 .rep 文件</span>
            </button>
            <span style={{ fontSize: 11.5, color: 'var(--text-muted)' }}>
              {desktop ? '' : '也可拖入文件。'}确认后将上传至星枢服务器解析，导入的回放不生成分享链接。
            </span>
            {uploadHint && <span role="status">{uploadHint}</span>}
            {pendingFile && <div className="replay-actions-sub" style={{ width: '100%', overflowWrap: 'anywhere' }}>
              <span>{pendingFile.name} · {Math.ceil(pendingFile.size / 1024)} KB</span>
              <button type="button" className="btn btn-primary btn-sm" disabled={loading}
                onClick={() => void runAnalysis(pendingFile)}>确认上传并解析</button>
              <button type="button" className="btn btn-sm" disabled={loading}
                onClick={() => setPendingFile(null)}>取消选择</button>
            </div>}
          </div>
        </form>
      </section>

      {error && (
        <div
          className="panel no-print"
          role="alert"
          style={{
            borderColor: 'rgba(239, 68, 68, 0.4)',
            background: 'rgba(239, 68, 68, 0.08)',
            color: 'var(--text-primary)',
            fontSize: 13,
          }}
        >
          解析失败：{error}
        </div>
      )}

      <section className="panel replay-drawer no-print">
        {historyWarning}
        <button
          type="button"
          className="replay-drawer-toggle"
          onClick={() => setHistoryOpen((o) => !o)}
        >
          <span style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
            {historyOpen ? <ChevronDown size={16} /> : <ChevronRight size={16} />}
            <span>本机历史与收藏 ({history.length})</span>
          </span>
          <span style={{ fontSize: 12, color: 'var(--text-secondary)', fontWeight: 400 }}>
            仅存本机，最近 {MAX_RECENT} 场，收藏和备注单独保留
          </span>
        </button>

        {historyOpen && (
          <div style={{ marginTop: 12, display: 'grid', gap: 10 }}>
            <div className="replay-pill-tabs">
              <button
                type="button"
                className={`replay-pill-tab${historyTab === 'recent' ? ' active' : ''}`}
                onClick={() => setHistoryTab('recent')}
              >
                最近 ({recent.length})
              </button>
              <button
                type="button"
                className={`replay-pill-tab${historyTab === 'favorite' ? ' active' : ''}`}
                onClick={() => setHistoryTab('favorite')}
              >
                收藏 ({favorites.length})
              </button>
              <button
                type="button"
                className={`replay-pill-tab${historyTab === 'notes' ? ' active' : ''}`}
                onClick={() => setHistoryTab('notes')}
              >
                有备注 ({annotated.length})
              </button>
            </div>

            {visibleHistory.length === 0 ? (
              <p style={{ fontSize: 12.5, color: 'var(--text-secondary)', margin: 0 }}>
                暂无{historyTab === 'favorite' ? '收藏' : historyTab === 'notes' ? '备注' : '分析'}记录。
              </p>
            ) : (
              <div className="replay-history-list">
                {visibleHistory.map((item) => (
                  <div key={item.key} className="replay-history-item">
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 10, flexWrap: 'wrap' }}>
                      <strong>
                        {item.mapName} {item.difficultyName ? `· ${item.difficultyName}` : ''}
                      </strong>
                      <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
                        <button
                          type="button"
                          className="btn btn-sm"
                          onClick={() => changeHistory(() => toggleReplayFavorite(item.key))}
                          title={item.favorite ? '取消收藏' : '加入收藏'}
                        >
                          <Star
                            size={13}
                            fill={item.favorite ? '#f59e0b' : 'none'}
                            color={item.favorite ? '#f59e0b' : 'currentColor'}
                          />
                          <span>{item.favorite ? '已收藏' : '收藏'}</span>
                        </button>
                        <button
                          type="button"
                          className="btn btn-sm"
                          onClick={() => changeHistory(() => removeReplayHistory(item.key))}
                          title="删除记录"
                        >
                          <Trash2 size={13} />
                        </button>
                      </div>
                    </div>

                    <div style={{ fontSize: 12, color: 'var(--text-secondary)' }}>
                      {item.source === 'upload' ? '本地导入' : '国服'} · {item.replayId} · {replayRoundLabel(item.rounds)} ·{' '}
                      {item.outcomeLabel || '对局结束'} · {formatTime(item.savedAt)}
                    </div>
                    <div style={{ fontSize: 12 }}>{item.playersSummary}</div>

                    <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', alignItems: 'center', marginTop: 4 }}>
                      <ReplayNoteInput item={item} recent={recent.includes(item)} save={saveNote} />
                      <button
                        type="button"
                        className="btn btn-primary btn-sm"
                        disabled={loading}
                        onClick={() => {
                          // A storage event can still be queued when the user clicks.
                          const snapshot = readReplayHistory();
                          if (!snapshot.items.some(current => sameReplayRecord(current, item))) {
                            session.retain(snapshot.items);
                            setHistory(snapshot);
                            return;
                          }
                          const cached = session.get(item.key);
                          if (cached) {
                            const byId = item.source === 'id';
                            setReplayInput(byId ? item.replayId : '');
                            const samePrivate = byId && privateLink && item.replayId === queryMid;
                            applyReport(cached, item.source, samePrivate ? null : new ReplayHistoryWatch(history));
                            if (samePrivate) return;
                            setSearchParams(byId ? { mid: item.replayId, server: item.server } : {},
                              { replace: true, state: routeState });
                            return;
                          }
                          if (item.source === 'upload') {
                            fileInputRef.current?.click();
                            return;
                          }
                          setReplayInput(item.replayId);
                          void runAnalysis(item.replayId);
                        }}
                      >
                        {item.source === 'upload' && !session.has(item.key)
                          ? '重新选择 .rep'
                          : '载入战报'}
                      </button>
                    </div>
                  </div>
                ))}
              </div>
            )}
          </div>
        )}
      </section>

      {report && outcome && (
        <>
          <section className="panel replay-drawer no-print">
            <button
              type="button"
              className="replay-drawer-toggle"
              onClick={() => setShareOpen((o) => !o)}
            >
              <span style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
                {shareOpen ? <ChevronDown size={16} /> : <ChevronRight size={16} />}
                <span>换局、收藏与分享</span>
              </span>
              <span style={{ fontSize: 12, color: 'var(--text-secondary)', fontWeight: 400 }}>
                {shareUrl ? '链接可查看整局公开回放' : '此回放不可通过链接分享'}
              </span>
            </button>

            {shareOpen && (
              <div style={{ marginTop: 12, display: 'flex', gap: 10, flexWrap: 'wrap', alignItems: 'center' }}>
                {shareUrl && <CopyReplayLink key={shareUrl} url={shareUrl} context="本局" label="复制复盘直达链接" />}
                {activeHistoryEntry && (
                  <>
                    <button
                      type="button"
                      className="btn btn-sm"
                      onClick={() => changeHistory(() => toggleReplayFavorite(activeHistoryEntry.key))}
                    >
                      <Star
                        size={14}
                        fill={activeHistoryEntry.favorite ? '#f59e0b' : 'none'}
                        color={activeHistoryEntry.favorite ? '#f59e0b' : 'currentColor'}
                      />
                      <span>{activeHistoryEntry.favorite ? '已收藏本局' : '收藏本局'}</span>
                    </button>
                    <ReplayNoteInput key={activeHistoryEntry.key} current item={activeHistoryEntry}
                      recent={recent.includes(activeHistoryEntry)} save={saveNote} />
                  </>
                )}
              </div>
            )}
          </section>

          <div className="replay-banner-header">
            <div className="replay-banner-title">
              <div>
                <div style={{ fontSize: 12.5, color: 'var(--text-secondary)' }}>
                  对局编号 <code>{report.replayId}</code>
                </div>
                <h2>
                  {[report.meta.mapName, report.meta.difficultyName].filter(Boolean).join(' · ')}
                </h2>
                <div style={{ fontSize: 13, color: 'var(--text-secondary)', marginTop: 3 }}>
                  {replayReportPerspective(report)} · {replayRoundLabel(report.meta.rounds)} · {formatDuration(report.meta.durationSec)} ·{' '}
                  <strong style={{ color: outcome.tone === 'win' ? '#10b981' : outcome.tone === 'loss' ? '#ef4444' : undefined }}>
                    {outcome.label}
                  </strong>{' '}
                  · 版本 {report.meta.version}
                </div>
              </div>

              <div className="replay-room-pill">
                <span style={{ color: 'var(--text-secondary)' }}>房间情况</span>
                <span className="replay-badge ok">{report.meta.roomMode}</span>
              </div>
            </div>

            <div className="replay-notice no-print">
              共 {report.steps.length} 个行动步骤、{report.chipEvents.length} 条筹码记录。部分地图规则和卡牌效果以游戏内回放为准。
            </div>
          </div>

          <nav className="replay-tabs no-print" ref={tabsRef} tabIndex={-1} aria-label="复盘分析视图切换">
            {(
              [
                ['overview', '数据总览'],
                ['board', '逐轮回放'],
                ['chips', '筹码选择'],
                ['report', '完整报告'],
                ['export', '导出战报'],
              ] as Array<[ReplayTabKey, string]>
            ).map(([key, label]) => (
              <button
                key={key}
                type="button"
                className={`replay-tab${activeTab === key ? ' active' : ''}`}
                aria-pressed={activeTab === key}
                onClick={() => { setLinkNotice(''); setActiveTab(key); }}
              >
                {label}
              </button>
            ))}
          </nav>
          {linkNotice && (
            <div className="replay-notice no-print" role="status">{linkNotice}</div>
          )}

          {activeTab === 'overview' && <ReplayMomentsPanel key={report.replayId}
            report={report} moments={moments} canShare={!!shareUrl} onJump={jumpToStep} />}
          {activeTab === 'overview' && (
            <ReplayOverviewTabs
              key={loaded.revision}
              report={report}
              onSwitchTab={setActiveTab}
              onJumpToStep={jumpToStep}
            />
          )}

          {activeTab === 'board' && (
            <ReplayBoardView
              key={playbackKey}
              report={report}
              moments={moments}
              canShare={!!shareUrl}
              stepIndex={boardStepIndex}
              onSelectStep={selectStep}
            />
          )}

          {activeTab === 'chips' && (
            <ReplayChipsTab report={report} onJumpToStep={jumpToStep} />
          )}

          {activeTab === 'report' && <ReplayFullReportTab report={report} />}

          {activeTab === 'export' && <ReplayExportsTab report={report} />}
        </>
      )}
    </div>
  );
};
