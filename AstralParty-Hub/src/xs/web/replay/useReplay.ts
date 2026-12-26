import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import { useLocation, useNavigate, useSearchParams } from 'react-router-dom';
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
} from '../../../pages/player/replay/replayHistory';
import { buildReplayLink, readReplayRoute, requestForReplayRoute, resolveReplayStep, type ReplayPageRequest } from '../../../pages/player/replay/replayLink';
import { findReplayMoments } from '../../../pages/player/replay/replayMoments';
import { DEFAULT_SERVER } from '../../../pages/player/replay/replayShared';
import { analyzeReplayById, uploadReplayFile, type ReplayAnalysisReport } from '../../../shared/webCloudClient';
import { momentFocus, type ReplayFocus } from '../../replay/focus';
import type { Shelf } from '../../replay/shelves';
import { whyNot } from '../whyNot';
import { fileIssue, fileMarkOf, isAt, targetOf } from './rules';

export interface Opened {
  report: ReplayAnalysisReport;
  source: ReplayHistoryRecord['source'];
  /** 记在这台电脑上的那一条。从分享的链接进来的不记。 */
  saved?: ReplayHistoryRecord;
  /** 打开的时刻，也当编号用：同一局重新打开，算另一次。 */
  time: number;
}

/** 从哪一步看起。index 是空的，就是没有指定，从整局看起。 */
export interface Start {
  index: number | null;
  focus: ReplayFocus | null;
  notice: string;
}

/** 正在读：从链接进来的（页面只说正在打开），还是在这一页里点的（表单留着）。 */
export interface Busy {
  arriving: boolean;
  /** 在读哪一个对局编号。读的是文件时没有。 */
  id: string | null;
}

const WHOLE: Start = { index: null, focus: null, notice: '' };

/** 内存里留几局：后退、前进时不用重新读，画面第一下就是完整的。一局有几百步，不多留。 */
const KEEP = 3;

/**
 * 打开一局回放：填编号、选文件、点记录、从链接进来，都从这里走。
 * 看哪一局由地址说了算，所以后退会回到填编号的那一页，前进又回到这一局。
 * 规则和启动器的回放页相同（launcher/data/replay/ReplayPage.tsx），那边改了规则，这边要跟着改。
 */
export function useReplay(zh: boolean) {
  const [params] = useSearchParams();
  const { state } = useLocation();
  const navigate = useNavigate();
  const { mid, privateLink, invalid } = readReplayRoute(params);
  const fileMark = fileMarkOf(state);

  const going = useRef<ReplayPageRequest | null>(null);
  const [session] = useState(() => new ReplaySession());
  const [records, setRecords] = useState(readReplayHistory);
  const [opened, setOpened] = useState<Opened[]>([]);
  const [busy, setBusy] = useState<Busy | null>(() => (mid ? { arriving: true, id: mid } : null));
  const [error, setError] = useState('');
  const [file, setFile] = useState<File | null>(null);
  const [fileError, setFileError] = useState('');
  const [shelf, setShelf] = useState<Shelf>('recent');

  const shown = opened.find((one) => isAt({ source: one.source, replayId: one.report.replayId, time: one.time }, { mid, invalid, fileMark })) ?? null;

  /* —— 本机的查看记录 —— */

  const change = useCallback(
    (edit: () => ReplayHistoryRecord[]) => {
      try {
        const items = edit();
        session.retain(items);
        setRecords({ items, issue: '' });
        return items;
      } catch (problem) {
        const conflict = problem instanceof ReplayNoteConflict;
        setRecords((old) => ({
          ...old,
          issue: conflict
            ? zh
              ? '这条记录已在另一个窗口里改过。请核对最新的备注，再保存。'
              : 'This record was changed in another window. Check the latest note, then save again.'
            : zh
              ? '本机记录未能保存。请检查浏览器是否允许本站保存数据，再重试。'
              : 'The record was not saved. Check that your browser lets this site save data, then try again.',
        }));
        return undefined;
      }
    },
    [session, zh],
  );

  useEffect(() => {
    // 别的窗口改了记录。正在读的那一次也要知道，免得把刚删掉的又写回来。
    const follow = (event: StorageEvent) => {
      if (event.key !== HISTORY_KEY && event.key !== null) return;
      going.current?.watch?.observe(event);
      const now = readReplayHistory();
      session.retain(now.items);
      setRecords(now);
    };
    window.addEventListener('storage', follow);
    return () => window.removeEventListener('storage', follow);
  }, [session]);

  /* —— 打开 —— */

  /** 读到了：先放进内存，再换地址。画面跟着地址换。 */
  const show = (report: ReplayAnalysisReport, source: Opened['source'], watch: ReplayHistoryWatch | null) => {
    let saved: ReplayHistoryRecord | undefined;
    if (watch && change(() => upsertReplayHistory(report, source, watch))) {
      saved = watch.saved;
      if (saved) session.remember(report, saved);
    }
    const time = Date.now();
    // 同一个编号只留最新读到的那一份。两次选的文件各算各的。
    setOpened((old) => [{ report, source, saved, time }, ...old.filter((one) => one.source !== 'id' || source !== 'id' || one.report.replayId !== report.replayId)].slice(0, KEEP));
    setFile(null);
    setFileError('');
    // 新添的这一条历史不带原来的 state：里面的“从战绩主页来的”说的是上一条，退一步回到的是这一页的表单。
    if (source === 'upload') {
      navigate({ search: '' }, { state: { replayFile: time } });
    } else if (report.replayId !== mid) {
      navigate({ search: `?${new URLSearchParams({ mid: report.replayId, server: DEFAULT_SERVER })}` });
    } else {
      setBusy(null);
    }
  };

  const run = async (input: File | string, arriving = false) => {
    const id = typeof input === 'string' ? input.trim() : null;
    if (id === '') {
      setError(zh ? '请先填写对局编号，或选择一个 .rep 文件。' : 'Enter a match ID, or choose a .rep file.');
      return;
    }
    going.current?.controller.abort();
    const controller = new AbortController();
    // 从分享的链接进来的（包括没打开成、再试一次的），不往这台电脑的记录里写。
    const watch = privateLink && id === mid ? null : new ReplayHistoryWatch(records.items);
    going.current = { controller, watch, autoMid: arriving ? id : null };
    setBusy({ arriving, id });
    setError('');
    try {
      const report = id === null ? await uploadReplayFile(input as File, controller.signal) : await analyzeReplayById(id, DEFAULT_SERVER, controller.signal);
      if (controller.signal.aborted) return;
      going.current = null;
      show(report, id === null ? 'upload' : 'id', watch);
    } catch (problem) {
      if (controller.signal.aborted) return;
      going.current = null;
      setBusy(null);
      setError(whyNot(problem, zh, zh ? '未能打开这一局，请稍后重试。' : 'This match could not be opened. Please try again later.'));
    }
  };

  const cancel = () => {
    going.current?.controller.abort();
    going.current = null;
    setBusy(null);
  };

  /** 点一条记录。返回 'file'：这一局来自文件，内容已经不在了，要重新选一次。 */
  const open = (item: ReplayHistoryRecord): 'file' | undefined => {
    // 点下去的那一刻，别的窗口的改动可能还在路上，先读一遍最新的。
    const now = readReplayHistory();
    if (!now.items.some((one) => sameReplayRecord(one, item))) {
      session.retain(now.items);
      setRecords(now);
      return undefined;
    }
    const kept = session.get(item.key);
    if (!kept) {
      if (item.source === 'upload') return 'file';
      void run(item.replayId);
      return undefined;
    }
    going.current?.controller.abort();
    going.current = null;
    show(kept, item.source, privateLink && item.source === 'id' && item.replayId === mid ? null : new ReplayHistoryWatch(records.items));
    return undefined;
  };

  const choose = (next: File) => {
    const issue = fileIssue(next, zh);
    setError('');
    setFileError(issue);
    setFile(issue ? null : next);
  };

  /* —— 跟着地址走 —— */

  useLayoutEffect(
    () => () => {
      going.current?.controller.abort();
      going.current = null;
    },
    [],
  );

  useLayoutEffect(() => {
    going.current = requestForReplayRoute(going.current, mid, privateLink);
    if (going.current) return;
    setBusy(mid && !shown ? { arriving: true, id: mid } : null);
    setFile(null);
    setFileError('');
    setError(
      !invalid
        ? ''
        : zh
          ? '这个链接里的对局编号或服务器无效。请填写国服的对局编号。'
          : 'The match ID or server in this link is not valid. Enter a match ID from the Chinese server.',
    );
    // 换了地址才重新来过。读到以后 shown 会变，那时地址没有变。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [mid, privateLink, invalid, fileMark]);

  // 联网排在普通 effect 里：严格模式会把第一次挂载重放一遍，放在上面那一段会发两次。
  useEffect(() => {
    if (!mid || going.current || shown) return;
    const timer = window.setTimeout(() => {
      if (!going.current) void run(mid, true);
    }, 0);
    return () => window.clearTimeout(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [mid, privateLink]);

  // 正看着的这一局，记录被删了（多半是在另一个窗口）：接着看，但刷新时不能悄悄又记回来。
  const forgotten =
    shown?.source === 'id' && !privateLink && !busy && !records.issue && !records.items.some((one) => one.key === historyKeyFor(mid, DEFAULT_SERVER, 'id'));
  useEffect(() => {
    if (!forgotten) return;
    const next = new URLSearchParams(params);
    next.set('history', 'off');
    navigate({ search: `?${next}` }, { replace: true, state, preventScrollReset: true });
  }, [forgotten, params, navigate, state]);

  /* —— 这一局 —— */

  const report = shown?.report;
  const moments = useMemo(() => (report ? findReplayMoments(report) : []), [report]);
  const target = targetOf(params);
  const start = useMemo<Start>(() => {
    if (!report || !mid) return WHOLE;
    const { index, notice } = resolveReplayStep(report, params, moments);
    const moment = index === null ? undefined : moments.find((one) => one.stepIndex === index);
    return { index, notice, focus: moment ? momentFocus(report, moment) : null };
    // 只认地址里管定位的几项。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [report, target, moments]);

  return {
    mid,
    shown,
    moments,
    start,
    /** 换了一局，或者换到了另一步的链接，它就变：正在看的位置要重新定。 */
    startKey: shown ? `${shown.time}:${target}` : '',
    shareUrl: report && shown?.source === 'id' ? buildReplayLink(report) : null,
    /** 这一局在记录里的那一条，收藏和备注都改它。从分享的链接进来的没有。 */
    entry: shown?.saved && !privateLink ? records.items.find((one) => sameReplayRecord(one, shown.saved!)) : undefined,
    busy,
    error,
    run: (id: string) => void run(id),
    cancel,
    file,
    fileError,
    choose,
    upload: () => file && void run(file),
    putBack: () => setFile(null),
    records,
    shelf,
    onShelf: setShelf,
    open,
    needsFile: (item: ReplayHistoryRecord) => item.source === 'upload' && !session.has(item.key),
    favorite: (item: ReplayHistoryRecord) => change(() => toggleReplayFavorite(item.key)),
    remove: (item: ReplayHistoryRecord) => change(() => removeReplayHistory(item.key)),
    saveNote: (item: ReplayHistoryRecord, note: string, original: string) => Boolean(change(() => updateReplayNote(item.key, note, original))),
  };
}
