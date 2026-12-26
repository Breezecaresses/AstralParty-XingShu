import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import { useLocation, useSearchParams } from 'react-router-dom';
import { REPLAY_DROP_HINT, replayFileError } from '../../../../shared/replayDrop';
import { isTauriRuntime } from '../../../../shared/runtime';
import { analyzeReplayById, uploadReplayFile } from '../../../../shared/webCloudClient';
import {
  HISTORY_KEY,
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
} from '../../../../pages/player/replay/replayHistory';
import {
  buildReplayLink,
  readReplayRoute,
  requestForReplayRoute,
  resolveReplayStep,
  type ReplayPageRequest,
} from '../../../../pages/player/replay/replayLink';
import { findReplayMoments } from '../../../../pages/player/replay/replayMoments';
import { DEFAULT_SERVER } from '../../../../pages/player/replay/replayShared';
import { momentFocus } from '../../../replay/focus';
import { Match, type Start } from '../../../replay/Match';
import { Open } from '../../../replay/Open';
import type { Report } from '../../../replay/parts';
import { shelvesOf, type Shelf } from '../../../replay/shelves';
import { useScheme } from '../../../scheme';
import { DarkContext } from '../../../web/shell';
import { useBackLayer } from '../../trail';

const WHOLE: Start = { index: null, focus: null, notice: '' };

/**
 * 回放分析：给一个对局编号或一个 .rep 文件，把这一局摊开来看。
 * 画面和网页共用（xs/replay），这里只管打开哪一局、地址和返回。规则和网页的 xs/web/replay/useReplay.ts 相同，改了要一起改。
 */
export default function ReplayPage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const { state: routeState, key: routeKey } = useLocation();
  const request = useRef<ReplayPageRequest | null>(null);
  const preservedRoute = useRef<{ baseKey: string; routeKey?: string; awaiting: boolean } | null>(null);
  const [session] = useState(() => new ReplaySession());
  const [pendingFile, setPendingFile] = useState<File | null>(null);
  const [uploadHint, setUploadHint] = useState('');
  /** 又拖进来一个文件：每拖一次换一份新的，正看着的那一局才知道要再说一次。 */
  const [dropped, setDropped] = useState<object | null>(null);
  const { mid: queryMid, privateLink, invalid: invalidLink } = readReplayRoute(searchParams);

  const [loading, setLoading] = useState(false);
  /** 从别的页面点链接进来、这一局还没解析好。这时只说正在解析，不摆出填编号的表单。 */
  const [arriving, setArriving] = useState(Boolean(queryMid) && !invalidLink);
  const [error, setError] = useState('');
  const [loaded, setLoaded] = useState<{
    report: Report;
    source: ReplayHistoryRecord['source'];
    saved?: ReplayHistoryRecord;
    revision: number;
    /** 在这一页里打开的（填编号、选文件、点记录）。从别的页面点链接进来的不是，返回键要直接回那一页。 */
    here: boolean;
  } | null>(null);
  const report = loaded?.report;
  const here = loaded?.here;
  // 从对战记录、玩家资料进来的，返回键回的是那一页，那里没有选文件的地方。
  const dropHint = useMemo(
    () => dropped && { words: `文件未打开。请先${here ? '返回回放分析' : '前往“数据”中的“回放分析”'}，再点击“选择 .rep 文件”。` },
    [dropped, here],
  );
  const moments = useMemo(() => (report ? findReplayMoments(report) : []), [report]);
  const shareUrl = report && loaded?.source === 'id' ? buildReplayLink(report) : null;

  const [{ items: history, issue: historyIssue }, setHistory] = useState(readReplayHistory);
  const [shelf, setShelf] = useState<Shelf>('recent');

  const changeHistory = useCallback(
    (change: () => ReplayHistoryRecord[]) => {
      try {
        const items = change();
        session.retain(items);
        setHistory({ items, issue: '' });
        return items;
      } catch (problem) {
        setHistory((prev) => ({
          ...prev,
          issue: problem instanceof ReplayNoteConflict ? problem.message : '本机记录修改失败。请检查存储权限和剩余空间后重试。',
        }));
      }
    },
    [session],
  );

  const saveNote = (key: string, value: string, original: string) => !!changeHistory(() => updateReplayNote(key, value, original));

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
      setUploadHint('文件未上传。请点击“选择 .rep 文件”，确认后再上传。');
      setDropped({});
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
  };

  const applyReport = useCallback(
    (next: Report, source: ReplayHistoryRecord['source'], watch: ReplayHistoryWatch | null, here = true) => {
      // 从个人主页和名场面链接进来的，不往这台电脑的记录里写。
      let saved: ReplayHistoryRecord | undefined;
      if (watch) {
        const items = changeHistory(() => upsertReplayHistory(next, source, watch));
        saved = items && watch.saved;
        if (saved) session.remember(next, saved);
      }
      setLoaded((prev) => ({ report: next, source, saved, revision: (prev?.revision ?? 0) + 1, here }));
      setError('');
      setPendingFile(null);
      setUploadHint('');
    },
    [changeHistory, session],
  );

  const runAnalysis = useCallback(
    async (input: File | string, fromLink = false) => {
      const mid = typeof input === 'string' ? input.trim() : null;
      if (mid === '') {
        setError('请先输入对局编号，或选择一个 .rep 文件。');
        return;
      }
      request.current?.controller.abort();
      const controller = new AbortController();
      const retryPrivate = privateLink && mid === queryMid;
      const watch = retryPrivate ? null : new ReplayHistoryWatch(history);
      request.current = { controller, watch, autoMid: fromLink ? mid : null };
      setLoading(true);
      if (!fromLink) setArriving(false);
      setError('');
      try {
        const result =
          typeof input === 'string' ? await analyzeReplayById(input, DEFAULT_SERVER, controller.signal) : await uploadReplayFile(input, controller.signal);
        if (controller.signal.aborted) return;
        applyReport(result, mid ? 'id' : 'upload', watch, !fromLink);
        if (!fromLink && !retryPrivate) {
          setSearchParams(mid ? { mid, server: DEFAULT_SERVER } : {}, { replace: true, state: routeState });
        }
      } catch (problem) {
        if (!controller.signal.aborted) setError(problem instanceof Error ? problem.message : String(problem));
      } finally {
        if (request.current?.controller === controller) {
          request.current = null;
          setLoading(false);
          setArriving(false);
        }
      }
    },
    [applyReport, privateLink, queryMid, routeState, setSearchParams, history],
  );

  useLayoutEffect(
    () => () => {
      request.current?.controller.abort();
      request.current = null;
    },
    [],
  );

  if (preservedRoute.current?.awaiting && privateLink && queryMid) {
    preservedRoute.current = { baseKey: preservedRoute.current.baseKey, routeKey, awaiting: false };
  }

  useLayoutEffect(() => {
    if (preservedRoute.current && !preservedRoute.current.awaiting && preservedRoute.current.routeKey === routeKey) return;
    preservedRoute.current = null;
    request.current = requestForReplayRoute(request.current, queryMid, privateLink);
    setLoading(!!request.current);
    setArriving(Boolean(queryMid) && !invalidLink);
    setPendingFile(null);
    setUploadHint('');
    setError(invalidLink ? '链接中的对局编号或服务器无效。请输入国服的对局编号。' : '');
    if (!queryMid) {
      // 去掉链接以后，表单里不能还留着上一个私人编号。自己选文件打开的那一局没有网址，留着。
      setLoaded((prev) => (!invalidLink && prev?.source === 'upload' ? prev : null));
    } else {
      setLoaded((prev) => (prev?.source === 'id' && prev.report.replayId === queryMid ? prev : null));
    }
  }, [routeKey, queryMid, privateLink, invalidLink]);

  // 联网的事放到普通 effect 里排队。严格模式会把第一次挂载重放一遍，放在 layout effect 的定时器可能抢在清理之前触发。
  useEffect(() => {
    if (!queryMid || request.current || (loaded?.source === 'id' && report?.replayId === queryMid)) return;
    const timer = window.setTimeout(() => {
      if (!request.current) void runAnalysis(queryMid, true);
    }, 0);
    return () => window.clearTimeout(timer);
    // 只换了第几步时，下面用同一份报告去对。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [routeKey, queryMid, privateLink]);

  const linked = loaded?.source === 'id' && report?.replayId === queryMid;
  // 每次跳转都重新定位并从头播放，哪怕是同一步。
  const playbackKey = routeKey === preservedRoute.current?.routeKey ? preservedRoute.current.baseKey : `${routeKey}:${loaded?.revision ?? 0}`;
  const start = useMemo<Start>(() => {
    if (!linked || !report) return WHOLE;
    const { index, notice } = resolveReplayStep(report, searchParams, moments);
    // 链接指向某个名场面时，把那一段也带上。
    const moment = index === null ? undefined : moments.find((one) => one.stepIndex === index);
    return { index, notice, focus: moment ? momentFocus(report, moment) : null };
    // 只在 playbackKey、报告或名场面变了的时候重新定位。删掉本机记录后把 history 置为 off，
    // playbackKey 故意保持不变，正在看的那一步不会跳走。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [playbackKey, linked, report, moments]);

  // 记录被删了（包括在别的窗口删的），正开着的这一局还能接着看；刷新这一条不能悄悄把记录又建回来。
  useEffect(() => {
    if (!linked || privateLink || loading || historyIssue || history.some((item) => item.key === historyKeyFor(queryMid, DEFAULT_SERVER, 'id'))) return;
    preservedRoute.current = { baseKey: playbackKey, awaiting: true };
    const params = new URLSearchParams(searchParams);
    params.set('history', 'off');
    setSearchParams(params, { replace: true, state: routeState });
  }, [linked, privateLink, loading, historyIssue, history, queryMid, playbackKey, searchParams, setSearchParams, routeState]);

  const saved = loaded?.saved;
  const activeEntry = saved && !(linked && privateLink) ? history.find((item) => sameReplayRecord(item, saved)) : undefined;

  const closeReport = () => {
    request.current?.controller.abort();
    request.current = null;
    setLoading(false);
    setArriving(false);
    setLoaded(null);
    // 地址和画面要一起换：地址晚一步的话，中间会闪一下还没去掉的编号。
    setSearchParams({}, { replace: true, state: routeState, flushSync: true });
  };
  useBackLayer(Boolean(loaded?.here), '返回回放分析', 'Back to replays', closeReport);

  const openFromHistory = (item: ReplayHistoryRecord): 'file' | undefined => {
    // 点下去的那一刻，别的窗口的改动可能还在路上，先读一遍最新的。
    const snapshot = readReplayHistory();
    if (!snapshot.items.some((current) => sameReplayRecord(current, item))) {
      session.retain(snapshot.items);
      setHistory(snapshot);
      return undefined;
    }
    const cached = session.get(item.key);
    if (cached) {
      const byId = item.source === 'id';
      const samePrivate = byId && privateLink && item.replayId === queryMid;
      applyReport(cached, item.source, samePrivate ? null : new ReplayHistoryWatch(history));
      if (!samePrivate) setSearchParams(byId ? { mid: item.replayId, server: item.server } : {}, { replace: true, state: routeState });
      return undefined;
    }
    if (item.source === 'upload') return 'file';
    void runAnalysis(item.replayId);
    return undefined;
  };

  const favorite = (item: ReplayHistoryRecord) => changeHistory(() => toggleReplayFavorite(item.key));
  const note = (item: ReplayHistoryRecord, value: string, original: string) => saveNote(item.key, value, original);
  const cancel = () => request.current?.controller.abort();
  const { scheme } = useScheme();

  if (loaded) {
    return (
      <DarkContext value={scheme === 'dark'}>
        <Match
          key={loaded.revision}
          report={loaded.report}
          moments={moments}
          start={start}
          startKey={playbackKey}
          shareUrl={shareUrl}
          entry={activeEntry}
          recent={Boolean(activeEntry && shelvesOf(history).recent.includes(activeEntry))}
          issue={historyIssue}
          error={error}
          hint={dropHint}
          onFavorite={favorite}
          onNote={note}
        />
      </DarkContext>
    );
  }

  if (arriving) {
    return (
      <div className="xs-replay">
        <header className="xs-replay-head">
          <h1 className="xs-h-page">正在解析这一局…</h1>
          <p className="xs-muted">对局编号 {queryMid}。解析完成后会自动显示。</p>
          <button type="button" className="xs-btn xs-btn--outline" onClick={cancel}>
            取消
          </button>
        </header>
      </div>
    );
  }

  return (
    <Open
      key={queryMid}
      replay={{
        mid: queryMid,
        busy: loading,
        error,
        run: (id) => void runAnalysis(id),
        cancel,
        file: pendingFile,
        fileError: uploadHint,
        choose: selectFile,
        upload: () => pendingFile && void runAnalysis(pendingFile),
        putBack: () => setPendingFile(null),
        records: { items: history, issue: historyIssue },
        shelf,
        onShelf: setShelf,
        open: openFromHistory,
        needsFile: (item) => item.source === 'upload' && !session.has(item.key),
        favorite,
        remove: (item) => changeHistory(() => removeReplayHistory(item.key)),
        saveNote: note,
      }}
      matches={{ to: '/player/matches', note: '无需填写编号，点击对局右侧的“回放”即可逐轮查看' }}
      dropping={!isTauriRuntime()}
    />
  );
}
