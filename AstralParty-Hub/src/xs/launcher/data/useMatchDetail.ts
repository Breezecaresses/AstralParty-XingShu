import { useEffect, useRef, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { localDetailArgs, matchingCloudDetail } from '../../../shared/cloudLibrary';
import { matchDetailRefreshComplete } from '../../../shared/gameLibrary';
import type { LibraryAccount, MatchDetail, PlayedMatch } from '../../../shared/gameLibrary';
import type { LibraryState } from '../../../pages/player/LibraryUI';

const errorMessage = (e: unknown) => (typeof e === 'object' && e && 'message' in e ? String(e.message) : String(e));

/** 本机存着的详情不是这一局的。每次读取都先查这一项，再点“重新读取”也还是它。 */
const MISMATCH = 'DETAIL_MISMATCH';
const NOT_FROM_GAME = 'NOT_FROM_GAME';
const GAME_OFFLINE = 'GAME_DATA_OFFLINE';
const GAME_ACCOUNT_MISMATCH = 'GAME_DATA_ACCOUNT_MISMATCH';
const GAME_TIMEOUT = 'GAME_DATA_TIMEOUT';
/**
 * 插件一次只读一局：上一局还没读完，或者离上一次还不到两秒，会先回绝。
 */
const TURNED_AWAY = ['BUSY', 'RATE_LIMITED', '上一场对局详情仍在读取', '请稍后再读取对局详情'];
const turnedAway = (found: MatchDetail | null) =>
  !!found &&
  (TURNED_AWAY.includes(found.error) ||
    TURNED_AWAY.includes(found.refreshErrorCode ?? '') ||
    TURNED_AWAY.includes(found.refreshError ?? ''));

/**
 * 读一局的详细结算：先看本机存没存过，没有就让游戏（或云端）去取，边取边更新。
 * 读取顺序和各种超时沿用旧的对局详情，只是从弹窗里搬出来。
 */
export function useMatchDetail(record: PlayedMatch, state: LibraryState, account: LibraryAccount, zh: boolean) {
  const [detail, setDetail] = useState<MatchDetail | null>(null);
  /** 显示着的这一份是云端给的，本机没有存。 */
  const [fromCloud, setFromCloud] = useState(false);
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(true);
  const [request, setRequest] = useState(0);
  /** 已经照着去读过的是第几次“重新读取”。 */
  const answered = useRef(0);
  const pid = account.snapshot.playerId;
  const platform = account.platform;
  const session = state.session;
  const args = localDetailArgs(account, record);

  useEffect(() => {
    if (!args) {
      setLoading(false);
      return;
    }
    // 云端那一份已经读完，正看着的时候游戏连上了：接着看，不用再请游戏读一遍。
    if (session && fromCloud && !loading && detail?.status === 'ready' && request === answered.current) return;
    answered.current = request;
    let cancelled = false;
    let timer: ReturnType<typeof setTimeout> | undefined;
    // 内容和它是谁给的一起换，免得还显示着云端那一份，却说成存在本机。
    const show = (value: MatchDetail | null, cloud = false) => {
      setDetail(value);
      setFromCloud(cloud);
    };
    const failed = (e: unknown) => {
      if (cancelled) return;
      const code = (e as { code?: string } | null)?.code;
      if (code === 'GAME_DATA_OFFLINE') setError(GAME_OFFLINE);
      else if (code === 'GAME_DATA_ACCOUNT_MISMATCH') setError(GAME_ACCOUNT_MISMATCH);
      else if (code === 'GAME_DATA_TIMEOUT') setError(GAME_TIMEOUT);
      else if (code === 'GAME_MATCH_NOT_FOUND' || (session && code === 'INVALID_GAME_DATA')) setError(NOT_FROM_GAME);
      else setError(errorMessage(e));
      setLoading(false);
    };
    const readLocal = async () => {
      const saved = await invoke<MatchDetail | null>('get_game_match_detail', args);
      if (saved && !matchingCloudDetail(record, account.snapshot.matches, saved, pid)) {
        throw new Error(MISMATCH);
      }
      return saved;
    };
    const hasMetrics = (value: MatchDetail | null) => ['replay_settlement', 'game_settlement'].includes(value?.statsSource || '');
    // 云端那一份已经显示出来了：这次没读到，或者读回来的不如它全，就留着它。
    const keeps = (value: MatchDetail | null) => fromCloud && detail?.status === 'ready' && (!value?.participants.length || (hasMetrics(detail) && !hasMetrics(value)));
    async function run() {
      setLoading(true);
      setError('');
      try {
        const found = await readLocal();
        if (cancelled) return;
        // 这一次还没有请游戏读，被回绝的那句是上一次留下的，不用再提。
        const localSaved = found && turnedAway(found) ? (found.status === 'ready' ? { ...found, refreshError: '' } : null) : found;
        if (state.isCloud && !session) {
          if (!keeps(localSaved)) show(localSaved);
          const cloudArgs = { time: record.time, heroId: record.heroId, mapId: record.mapId };
          const started = Date.now();
          const cloudPoll = async (first = false) => {
            const result = await invoke<{ detail: MatchDetail | null; pending: boolean }>('get_cloud_match_detail', { ...cloudArgs, readReplay: first });
            if (cancelled) return;
            const remote = matchingCloudDetail(record, account.snapshot.matches, result.detail, pid);
            const shown = remote && (!hasMetrics(localSaved) || hasMetrics(remote)) ? remote : localSaved || remote;
            if (!keeps(shown)) show(shown, Boolean(shown) && shown !== localSaved);
            if (result.pending && Date.now() - started < 65000) {
              timer = setTimeout(() => void cloudPoll().catch(failed), 1200);
            } else setLoading(false);
          };
          await cloudPoll(true);
          return;
        }
        let next = localSaved;
        if (next?.status === 'ready' && !request) {
          show(next);
          setLoading(false);
          return;
        }
        if (!session) {
          show(next);
          setLoading(false);
          return;
        }
        const ask = () => invoke<string>('request_game_match_detail', { connectionId: session.connectionId, ...args });
        const opened = Date.now();
        let requestId = await ask();
        let started = Date.now();
        async function poll() {
          if (cancelled) return;
          try {
            // 刚才被回绝了，重新请它读。
            if (!requestId) {
              requestId = await ask();
              started = Date.now();
            }
            next = await readLocal();
            if (cancelled) return;
            // 连着看“上一局”“下一局”时会碰到。过两秒再问就是了，不用告诉人。
            if (next?.requestId === requestId && turnedAway(next) && Date.now() - opened < 45000) {
              requestId = '';
              timer = setTimeout(() => void poll(), 2100);
              return;
            }
            const kept = keeps(next);
            if (!kept) show(next);
            if (matchDetailRefreshComplete(next, requestId)) {
              if (kept) setError(next?.refreshError || next?.message || next?.error || '');
              setLoading(false);
              void state.refresh();
              return;
            }
            if (Date.now() - started > 45000) {
              setError(zh ? '游戏读取超时，请确认已进入大厅后重试。' : 'The game took too long to answer. Make sure it is in the lobby, then try again.');
              setLoading(false);
              return;
            }
            timer = setTimeout(() => void poll(), 800);
          } catch (e) {
            failed(e);
          }
        }
        await poll();
      } catch (e) {
        failed(e);
      }
    }
    void run();
    return () => {
      cancelled = true;
      if (timer) clearTimeout(timer);
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [platform, pid, record.time, record.heroId, record.mapId, record.replayId, args?.time, args?.heroId, args?.mapId, args?.replayId, session?.connectionId, request, state.isCloud]);

  const mismatch = error === MISMATCH;
  const refused = error === NOT_FROM_GAME;
  const offline = error === GAME_OFFLINE;
  const accountMismatch = error === GAME_ACCOUNT_MISMATCH;
  const timedOut = error === GAME_TIMEOUT;
  return {
    detail,
    fromCloud,
    error: mismatch
      ? zh
        ? '本机保存的详情与这一局对不上。请关闭此窗口，点击“同步游戏数据”后再打开这一局。'
        : 'The details saved here belong to a different match. Close this window, choose “Sync game data”, then open this match again.'
      : offline
        ? zh
          ? '游戏已断开或尚未连接星枢。请确认游戏正在大厅中运行，再点“重新读取”。'
          : 'The game disconnected from XingShu. Make sure it is open in the lobby, then try again.'
        : accountMismatch
          ? zh
            ? '当前游戏里登录的是另一个账号，无法读取这一局。请切换回对应账号后再同步。'
            : 'A different account is signed in to the game right now. Switch back to this account and sync again.'
          : timedOut
            ? zh
              ? '游戏读取超时，请确认已进入大厅后重试。'
              : 'The game took too long to answer. Make sure it is in the lobby, then try again.'
            : refused
              ? zh
                ? `未能从游戏读取这一局。请关闭此窗口，点击“同步游戏数据”后再打开这一局${state.isCloud ? '；如果仍然无法读取，请退出游戏，届时会改从云端读取' : ''}。`
                : `This match could not be read from the game. Close this window, choose “Sync game data”, then open this match again.${state.isCloud ? ' If it still cannot be read, quit the game and it will be read from the cloud instead.' : ''}`
              : error,
    /** 上面那句已经说了该怎么做，“重新读取”帮不上忙。 */
    settled: mismatch || refused || accountMismatch,
    loading,
    reread: () => setRequest((value) => value + 1),
    canReread: Boolean(session) || state.isCloud,
  };
}
