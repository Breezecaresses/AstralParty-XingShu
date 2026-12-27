import React, { useCallback, useEffect, useMemo, useRef, useState, useSyncExternalStore } from 'react';
import { invoke, isTauri } from '@tauri-apps/api/core';
import { NavLink } from 'react-router-dom';
import { assetUrl, installedArtworkUrl, isTauriRuntime } from '../../shared/runtime';
import { steamAnimatedEmoteUrl } from '../../shared/gameEmotes';
import { api } from '../../shared/api/tauri';
import { accountKey, defaultLibraryKey, gameCatalog, plainGameText, platformName, sessionKey } from '../../shared/gameLibrary';
import type { LibraryAccount, LibrarySession } from '../../shared/gameLibrary';
import { cloudMatchesAccount, createLibraryMerger } from '../../shared/cloudLibrary';
import { profileRequests } from '../../shared/profileRequests';
import { NATIVE_LIBRARY, readNativeLibrary, rejectNativeLogin, type NativeLibrary } from '../../shared/profileLibrary';
import { inventorySnapshot, localLibraryReader } from '../../shared/localLibraryRead';
import { libraryRefresh, librarySessions, visibleDelay } from '../../shared/libraryRefresh';
import { sameSnapshot, serialRefresh } from '../../shared/serialRefresh';
import './library.css';

const subscribeOwner = (notify: () => void) => profileRequests.subscribeOwner(notify);
const ownerSnapshot = () => profileRequests.cloudOwner;
const readCloudLibrary = (force: boolean) => readNativeLibrary(() => invoke<NativeLibrary>('get_cloud_game_library'), undefined, force);

// Progress replies can repeat the entire previous history. Keep its references
// only while the same login is active. Always publish the new identity and stage.
function progressSnapshot(previous: NativeLibrary, next: NativeLibrary, inventoryOnly: boolean) {
  if (inventoryOnly || next.sync?.status !== 'running' || !next.identity?.uid ||
      previous.identity?.uid !== next.identity.uid || !previous.account || !next.account ||
      previous.account === next.account || previous.account.observedAt !== next.account.observedAt ||
      !sameSnapshot(previous.account, next.account)) return next;
  return { ...next, account: previous.account };
}

// Track cloud submissions across routes, including a login change while no
// library is mounted. A local game sync or a manual reread only clears cached
// data. Neither supersedes an accepted cloud command. No per-command listeners.
let cloudGeneration = 0;
profileRequests.subscribeOwner(() => { cloudGeneration++; });
profileRequests.subscribePrivate(change => {
  if (change === 'session') cloudGeneration++;
});

export function useGameLibrary(inventoryOnly = false) {
  const readLocal = useMemo(() => localLibraryReader(inventoryOnly,
    query => invoke('get_game_library', { query })), [inventoryOnly]);
  const [localAccounts, setLocalAccounts] = useState<LibraryAccount[]>([]);
  const [sessions, setSessions] = useState<LibrarySession[]>([]);
  const [selected, setSelected] = useState<string | null>(() => localStorage.getItem('library.account'));
  const [error, setError] = useState('');
  const [remoteError, setRemoteError] = useState('');
  const [notice, setNotice] = useState('');
  const [busy, showBusy] = useState(false);
  const syncing = useRef(false);
  const cloudAction = useRef(false);
  const setBusy = useCallback((value: boolean) => {
    syncing.current = value;
    showBusy(value);
  }, []);
  const [remote, setCloud] = useState<NativeLibrary>({});
  const owner = useSyncExternalStore(subscribeOwner, ownerSnapshot, ownerSnapshot);
  const cloud: NativeLibrary = owner && owner === remote.identity?.uid ? remote : {};
  const merge = useMemo(createLibraryMerger, []);
  const remoteAccount = useMemo(() => inventoryOnly && cloud.account ? inventorySnapshot(cloud.account) : cloud.account,
    [cloud.account, inventoryOnly]);
  const accounts = useMemo(() => merge(localAccounts, remoteAccount), [merge, localAccounts, remoteAccount]);
  const nextCloud = useRef(0);
  const ownerRevision = useRef(0);
  const syncGeneration = useRef(0);
  const cancelWait = useRef<(() => void) | null>(null);
  const invalidateSync = useCallback(() => {
    syncGeneration.current++;
    cancelWait.current?.();
    cancelWait.current = null;
  }, []);
  const reads = useMemo(() => libraryRefresh(async (force, current) => {
    const session = profileRequests.privateSession;
    const started = ownerRevision.current;
    const checkCloud = force || Date.now() >= nextCloud.current;
    const [local, live, result] = await Promise.allSettled([
      readLocal(), api.getRuntimeSessions(),
      // The cloud read may itself discover a new login. Remember that login
      // before waiting for a slow disk read or the game connection list.
      checkCloud ? readCloudLibrary(force).then(data => ({ data, revision: ownerRevision.current })) : undefined,
    ]);
    if (!current()) return;
    if (live.status === 'fulfilled') setSessions(previous => librarySessions(previous, live.value as LibrarySession[]));
    if (local.status === 'fulfilled') setLocalAccounts(local.value);
    setError(local.status === 'rejected' ? '本机资料暂未读取成功，请刷新重试。' : '');
    if (!checkCloud || session !== profileRequests.privateSession) return;
    if (result.status === 'fulfilled' && result.value) {
      const { data, revision } = result.value;
      if (revision !== ownerRevision.current || (data.identity?.uid ?? null) !== profileRequests.cloudOwner) return;
      if (force) profileRequests.clearPrivate('sync', NATIVE_LIBRARY);
      setCloud(previous => progressSnapshot(previous, data, inventoryOnly));
      nextCloud.current = Math.max(Date.now() + 15_000, profileRequests.deadline('cloud', NATIVE_LIBRARY));
      setRemoteError(data.account?.partialMatches ? '云端部分战绩格式异常，已跳过异常记录。' : '');
    } else {
      if (started !== ownerRevision.current && profileRequests.cloudOwner) return;
      nextCloud.current = Math.max(Date.now() + 60_000, profileRequests.retryTime('cloud'));
      setRemoteError('云端资料暂未读取成功，本机资料仍可查看。');
    }
  }), [readLocal, inventoryOnly]);
  const refresh = useCallback((force = false) => {
    if (!isTauri() || (!force && document.hidden)) return Promise.resolve();
    return reads.request(force);
  }, [reads]);
  useEffect(() => {
    const offOwner = profileRequests.subscribeOwner(() => {
      ownerRevision.current++;
      nextCloud.current = 0;
      if (cloudAction.current) {
        invalidateSync();
        setBusy(false);
        setNotice('');
      }
      setCloud({});
      setRemoteError('');
    });
    const unsubscribe = profileRequests.subscribePrivate(change => {
      if (change === 'sync' || change === 'local-sync') nextCloud.current = 0;
      if (change !== 'session') return;
      invalidateSync();
      reads.reset();
      nextCloud.current = 0;
      setBusy(false);
      setNotice('');
      setCloud({});
      setRemoteError('');
    });
    return () => {
      offOwner();
      unsubscribe();
      reads.reset();
      invalidateSync();
    };
  }, [reads, invalidateSync, setBusy]);
  // Local sessions change as the game runs. The large cloud response is
  // shared with the dashboard, and neither source needs hidden-window polls.
  useEffect(() => {
    if (busy || !isTauri()) return;
    let poll: ReturnType<typeof serialRefresh> | undefined;
    const start = window.setTimeout(() => {
      poll = serialRefresh(() => refresh(), 5000);
    }, 0);
    return () => {
      window.clearTimeout(start);
      poll?.stop();
    };
  }, [busy, refresh]);
  const linkedCloud=accounts.find(a=>a.role==='MAIN'&&cloudMatchesAccount(cloud.identity?.uid,a))||accounts.find(a=>cloudMatchesAccount(cloud.identity?.uid,a));
  const cloudKey = cloud.identity ? linkedCloud?accountKey(linkedCloud):`PHONE_CN:${cloud.identity.uid}` : '';
  const selectedCloud=!!cloud.identity&&selected===`PHONE_CN:${cloud.identity.uid}`;
  const key = selectedCloud ? cloudKey : defaultLibraryKey(accounts, sessions, selected);
  const account = accounts.find(a => accountKey(a) === key);
  const isCloud = !!cloud.identity && (cloudMatchesAccount(cloud.identity.uid,account)||key===cloudKey);
  const session = sessions.filter(s => sessionKey(s) === key && s.connectionState === 'CONNECTED')
    .sort((a, b) => (b.lastSeenAt || '').localeCompare(a.lastSeenAt || ''))[0];
  const select = (value: string) => {
    invalidateSync();
    reads.reset();
    setBusy(false);
    setSelected(value);
    localStorage.setItem('library.account', value);
    setNotice('');
  };
  const sync = async () => {
    if (syncing.current) return;
    cloudAction.current = isCloud && !session;
    if (isCloud || session) reads.reset();
    if (isCloud&&!session) {
      const generation=++syncGeneration.current;
      const syncOwner = cloud.identity?.uid;
      const login = ownerRevision.current;
      let submission = cloudGeneration;
      const currentSync = (pollSession?: number) => {
        if (submission === cloudGeneration && ownerRevision.current === login && profileRequests.cloudOwner === syncOwner &&
            (pollSession === undefined || profileRequests.privateSession === pollSession)) return true;
        if (generation === syncGeneration.current) {
          setNotice('');
          setBusy(false);
          nextCloud.current = 0;
        }
        return false;
      };
      setBusy(true);setNotice('正在请求云端官方同步…');
      try {
        const until = profileRequests.retryTime('cloud');
        if (until > Date.now()) throw new Error('查询过于频繁，请稍后同步。');
        submission = ++cloudGeneration;
        await invoke('sync_cloud_game_library');
        if (!currentSync()) return;
        profileRequests.clearPrivate('sync');
        // A detached view only invalidates stale data. It must not start a poll.
        if (generation !== syncGeneration.current) return;
        const syncSession = profileRequests.privateSession;
        const deadline=Date.now()+210000;
        const poll=async()=>{
          if (generation !== syncGeneration.current || !currentSync(syncSession)) return;
          try {
            const result=await readCloudLibrary(true);
            if (!currentSync(syncSession)) return;
            if (result.sync?.status === 'ready' && result.account) profileRequests.clearPrivate('sync', NATIVE_LIBRARY);
            if(generation!==syncGeneration.current)return;
            setCloud(previous => progressSnapshot(previous, result, inventoryOnly));
            setNotice(result.sync?.stage||'等待官方数据…');
            if (result.sync?.status === 'ready' && result.account) {
              nextCloud.current = profileRequests.deadline('cloud', NATIVE_LIBRARY);
              setRemoteError(result.account.partialMatches ? '仅部分战绩同步成功。' : '');
            } else if (result.sync?.status === 'ready') {
              setNotice('同步已结束，暂未读取到该账号的战绩，请稍后刷新。');
            }
            if(result.sync?.status!=='running'||Date.now()>deadline){setBusy(false);return;}
            cancelWait.current = visibleDelay(document, 4000, () => void poll());
          } catch {
            if (generation !== syncGeneration.current || !currentSync(syncSession)) return;
            setNotice('云端同步状态暂未读取成功，稍后点刷新可查看。');
            setBusy(false);
          }
        };
        if (document.hidden) cancelWait.current = visibleDelay(document, 0, () => void poll());
        else await poll();
      } catch (err) {
        if (generation === syncGeneration.current && currentSync()) {
          const error = profileRequests.requestError(err);
          if ((error as { code?: string })?.code === 'ACCOUNT_LOGIN_EXPIRED') rejectNativeLogin(error);
          setNotice(error instanceof Error ? error.message : String(error));
          setBusy(false);
        }
      }
      return;
    }
    if (!session) { setNotice('请启动所选平台的新版星枢插件并登录游戏，再同步账号数据。'); return; }
    setBusy(true); setNotice('已请求同步，正在等待游戏返回数据…');
    const previous = localAccounts.find(a => accountKey(a) === key)?.observedAt;
    const generation = ++syncGeneration.current;
    const deadline = Date.now() + 45000;
    const waitForData = async () => {
      if (generation !== syncGeneration.current) return;
      try {
        const next = await readLocal();
        if (generation !== syncGeneration.current) return;
        setLocalAccounts(next);
        const updated = next.find(a => accountKey(a) === key);
        if (updated && updated.observedAt !== previous) {
          profileRequests.clearPrivate('local-sync');
          setNotice('账号数据已更新。结算后的新战绩会继续自动同步。'); setBusy(false); return;
        }
        if (Date.now() >= deadline) {
          setNotice('暂未收到新数据。请确认所选账号已进入大厅；服务器延迟返回的新战绩会继续自动同步。'); setBusy(false); return;
        }
        cancelWait.current = visibleDelay(document, 1000, () => void waitForData());
      } catch { if (generation === syncGeneration.current) { setNotice('读取同步结果失败，请刷新重试。'); setBusy(false); } }
    };
    try {
      await invoke('sync_game_library', { connectionId: session.connectionId });
      if (generation === syncGeneration.current) cancelWait.current = visibleDelay(document, 1000, () => void waitForData());
    } catch (e) { if (generation === syncGeneration.current) { setNotice(`同步未完成：${typeof e === 'object' && e && 'message' in e ? e.message : String(e)}`); setBusy(false); } }
  };
  return { accounts, sessions, account, session, key, select, refresh, sync, error: error || remoteError, notice, busy, cloud, cloudKey, isCloud };
}
export type LibraryState = ReturnType<typeof useGameLibrary>;

export function LibraryHeader({ title, description, state }: { title: string; description: string; state: LibraryState }) {
  if (!isTauriRuntime()) {
    return <>
      <header className="library-header"><div><h1 className="aurora-sheen-text">{title}</h1><p>{description}</p></div></header>
      <div className="library-source"><span>图鉴：官方配置 {gameCatalog.version}</span><span className="library-online">网页版 · 云端接口与静态图鉴已就绪</span></div>
    </>;
  }
  const options = new Map(state.accounts.map(a => [accountKey(a), `${platformName(a.platform)} · ${a.snapshot.name || a.snapshot.playerId} (${a.snapshot.playerId})`]));
  if(state.cloud.identity&&!options.has(state.cloudKey))options.set(state.cloudKey,`手机号账号 · ${state.cloud.identity.nick} (${state.cloud.identity.uid}) · 待同步`);
  state.sessions.filter(s => s.livePlayerId).forEach(s => { if (!options.has(sessionKey(s))) options.set(sessionKey(s), `${platformName(s.platformId)} · ${s.livePlayerId} · 待同步`); });
  return <>
    <header className="library-header"><div><h1 className="aurora-sheen-text">{title}</h1><p>{description}</p></div><div className="library-actions">
      <select aria-label="选择资料账号" value={state.key} onChange={e => state.select(e.target.value)}><option value="">选择账号</option>{[...options].map(([key, label]) => <option key={key} value={key}>{label}</option>)}</select>
      <button className="btn btn-primary" onClick={() => void state.sync()} disabled={state.busy}>{state.busy ? '同步中…' : '同步游戏数据'}</button>
      <button className="btn btn-secondary" onClick={() => void state.refresh(true)} disabled={state.busy}>刷新</button>
    </div></header>
    <div className="library-source"><span>图鉴：官方配置 {gameCatalog.version}</span><span className={state.session || state.isCloud ? 'library-online' : ''}>{state.session ? '所选账号游戏已连接' : state.isCloud ? '同 UID 云端账号已授权 · 可直接同步' : '当前显示离线资料'}</span>
      <span>{state.account ? `账号同步于 ${new Date(state.account.observedAt).toLocaleString('zh-CN')}` : '账号尚未同步，持有情况与进度未知'}</span>
    </div>
    {state.isCloud&&<div className="library-source">手动触发云端资料/战绩同步会在账号离线时短暂拉取一次（游戏在线时会拒绝同步；隐身在线可能被顶下线），建议退出游戏后同步。</div>}
    {(state.error || state.notice) && <div className="library-notice" role="status">{state.error || state.notice}</div>}
  </>;
}

export function GameImage({ asset, name, className = '' }: { asset: string; name: string; className?: string }) {
  const raw = gameCatalog.assets[asset];
  const src = installedArtworkUrl(asset) || steamAnimatedEmoteUrl(asset) || (raw ? assetUrl(raw) : '');
  const [failedSrc, setFailedSrc] = useState('');
  return src && failedSrc !== src
    ? <img className={`library-image ${className}`} src={src} alt={name} loading="lazy" onError={() => setFailedSrc(src)} />
    : <div className={`library-image library-image-missing ${className}`}>暂无图片</div>;
}
export function GameText({ text }: { text?: string }) { return <p className="library-text">{plainGameText(text || '官方配置暂未提供说明。')}</p>; }
export function LibraryModal({ title, close, children }: { title: string; close: () => void; children: React.ReactNode }) {
  const ref = useRef<HTMLDialogElement>(null);
  const startedOutside = useRef(false);
  useEffect(() => { const d = ref.current!; if (!d.open) d.showModal(); }, []);
  const isOutside = (x: number, y: number) => {
    const bounds = ref.current?.getBoundingClientRect();
    return !!bounds && (x < bounds.left || x > bounds.right || y < bounds.top || y > bounds.bottom);
  };
  return <dialog ref={ref} className="library-modal" aria-label={title} onClose={close}
    onPointerDown={e => { startedOutside.current = e.target === ref.current && isOutside(e.clientX, e.clientY); }}
    onPointerCancel={() => { startedOutside.current = false; }}
    onClick={e => {
      if (startedOutside.current && e.target === ref.current && isOutside(e.clientX, e.clientY)) close();
      startedOutside.current = false;
    }}>
    <header><h2>{title}</h2><button className="btn btn-secondary" aria-label="关闭详情" onClick={close}>关闭 ×</button></header><div className="library-modal-body">{children}</div>
  </dialog>;
}
export function LibraryStats({ items, className = '' }: { items: { label: string; value: React.ReactNode }[]; className?: string }) {
  return <div className={`library-stats ${className}`.trim()}>{items.map(i => <div className="stat-card" key={i.label}><span>{i.label}</span><strong>{i.value}</strong></div>)}</div>;
}
export function EncyclopediaTabs() {
  return <nav className="encyclopedia-subnav" aria-label="图鉴百科分页">
    <NavLink to="/player/characters" className={({ isActive }) => `btn btn-sm ${isActive ? 'btn-primary' : 'btn-secondary'}`}>角色中心</NavLink>
    <NavLink to="/player/cards" className={({ isActive }) => `btn btn-sm ${isActive ? 'btn-primary' : 'btn-secondary'}`}>卡牌图鉴</NavLink>
    <NavLink to="/player/chips" className={({ isActive }) => `btn btn-sm ${isActive ? 'btn-primary' : 'btn-secondary'}`}>筹码图鉴</NavLink>
    <NavLink to="/player/maps" className={({ isActive }) => `btn btn-sm ${isActive ? 'btn-primary' : 'btn-secondary'}`}>地图与场地</NavLink>
  </nav>;
}
export function RewardItems({ items }: { items?: Record<string, number> }) {
  return <span>{items && Object.keys(items).length ? Object.entries(items).map(([id, qty]) => `${gameCatalog.itemNames?.[id] || `道具 #${id}`} × ${qty}`).join('、') : '无额外道具奖励'}</span>;
}
