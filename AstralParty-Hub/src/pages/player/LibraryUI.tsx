import React, { useCallback, useEffect, useMemo, useRef, useState, useSyncExternalStore } from 'react';
import { invoke, isTauri } from '@tauri-apps/api/core';
import { NavLink } from 'react-router-dom';
import { assetUrl, installedArtworkUrl, isTauriRuntime } from '../../shared/runtime';
import { steamAnimatedEmoteUrl } from '../../shared/gameEmotes';
import { api } from '../../shared/api/tauri';
import { accountKey, defaultLibraryKey, gameCatalog, plainGameText, platformName, sessionKey } from '../../shared/gameLibrary';
import type { LibraryAccount, LibrarySession } from '../../shared/gameLibrary';
import {cloudMatchesAccount,mergeCloudLibrary} from '../../shared/cloudLibrary';
import { profileRequests } from '../../shared/profileRequests';
import { NATIVE_LIBRARY, readNativeLibrary, type NativeLibrary } from '../../shared/profileLibrary';
import './library.css';

const subscribeOwner = (notify: () => void) => profileRequests.subscribeOwner(notify);
const ownerSnapshot = () => profileRequests.cloudOwner;
const readCloudLibrary = (force: boolean) => readNativeLibrary(() => invoke<NativeLibrary>('get_cloud_game_library'), undefined, force);

export function useGameLibrary() {
  const [localAccounts, setLocalAccounts] = useState<LibraryAccount[]>([]);
  const [sessions, setSessions] = useState<LibrarySession[]>([]);
  const [selected, setSelected] = useState<string | null>(() => localStorage.getItem('library.account'));
  const [error, setError] = useState('');
  const [remoteError, setRemoteError] = useState('');
  const [notice, setNotice] = useState('');
  const [busy, setBusy] = useState(false);
  const [remote, setCloud] = useState<NativeLibrary>({});
  const owner = useSyncExternalStore(subscribeOwner, ownerSnapshot, ownerSnapshot);
  const cloud: NativeLibrary = owner && owner === remote.identity?.uid ? remote : {};
  const accounts = useMemo(() => mergeCloudLibrary(localAccounts, cloud.account), [localAccounts, cloud.account]);
  const refreshing = useRef(false);
  const nextCloud = useRef(0);
  const syncGeneration = useRef(0);
  const timer = useRef<ReturnType<typeof setTimeout> | null>(null);
  const refresh = useCallback(async (force = false) => {
    if (!isTauri() || refreshing.current || (!force && document.hidden)) return;
    refreshing.current = true;
    try {
      const generation = syncGeneration.current;
      const session = profileRequests.privateSession;
      const checkCloud = force || Date.now() >= nextCloud.current;
      const [local, live, result] = await Promise.allSettled([
        invoke<LibraryAccount[]>('get_game_library'), api.getRuntimeSessions(),
        checkCloud ? readCloudLibrary(force) : undefined,
      ]);
      if (generation !== syncGeneration.current) return;
      if (live.status === 'fulfilled') setSessions(live.value as LibrarySession[]);
      if (local.status === 'fulfilled') setLocalAccounts(local.value);
      setError(local.status === 'rejected' ? '本机资料暂未读取成功，请刷新重试。' : '');
      if (!checkCloud || session !== profileRequests.privateSession) return;
      if (result.status === 'fulfilled' && result.value) {
        if (force) profileRequests.clearPrivate('sync', NATIVE_LIBRARY);
        setCloud(result.value);
        nextCloud.current = Math.max(Date.now() + 15_000, profileRequests.deadline('cloud', NATIVE_LIBRARY));
        setRemoteError(result.value.account?.partialMatches ? '云端部分战绩格式异常，已跳过异常记录。' : '');
      } else {
        nextCloud.current = Math.max(Date.now() + 60_000, profileRequests.retryTime('cloud'));
        setRemoteError('云端资料暂未读取成功，本机资料仍可查看。');
      }
    } finally { refreshing.current = false; }
  }, []);
  useEffect(() => {
    return () => { syncGeneration.current++; if (timer.current) clearTimeout(timer.current); };
  }, []);
  // Local sessions change as the game runs. The large cloud response is
  // shared with the dashboard, and neither source needs hidden-window polls.
  useEffect(() => {
    if (busy || !isTauri()) return;
    const visible = () => { if (!document.hidden) void refresh(); };
    const start = window.setTimeout(visible, 0);
    const poll = window.setInterval(visible, 5000);
    document.addEventListener('visibilitychange', visible);
    return () => {
      window.clearTimeout(start);
      window.clearInterval(poll);
      document.removeEventListener('visibilitychange', visible);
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
  const select = (value: string) => { syncGeneration.current++; if (timer.current) clearTimeout(timer.current); setBusy(false); setSelected(value); localStorage.setItem('library.account', value); setNotice(''); };
  const sync = async () => {
    if (isCloud&&!session) {
      const generation=++syncGeneration.current;
      setBusy(true);setNotice('正在请求云端官方同步…');
      try {
        const sessionBeforeSync = profileRequests.privateSession;
        const until = profileRequests.retryTime('cloud');
        if (until > Date.now()) throw new Error('查询过于频繁，请稍后同步。');
        await invoke('sync_cloud_game_library');
        // The native sync still commits when its initiating view is gone.
        if (sessionBeforeSync !== profileRequests.privateSession) {
          if (generation === syncGeneration.current) setBusy(false);
          return;
        }
        profileRequests.clearPrivate('sync');
        if (generation !== syncGeneration.current) return;
        const syncSession = profileRequests.privateSession;
        const deadline=Date.now()+210000;
        const poll=async()=>{
          if(generation!==syncGeneration.current)return;
          try {
            if (syncSession !== profileRequests.privateSession) { setBusy(false); return; }
            const result=await readCloudLibrary(true);
            if (syncSession !== profileRequests.privateSession) {
              if (generation === syncGeneration.current) setBusy(false);
              return;
            }
            if (result.sync?.status === 'ready' && result.account) profileRequests.clearPrivate('sync', NATIVE_LIBRARY);
            if(generation!==syncGeneration.current)return;
            setCloud(result);
            setNotice(result.sync?.stage||'等待官方数据…');
            if (result.sync?.status === 'ready' && result.account) {
              nextCloud.current = profileRequests.deadline('cloud', NATIVE_LIBRARY);
              setRemoteError(result.account.partialMatches ? '仅部分战绩同步成功。' : '');
            } else if (result.sync?.status === 'ready') {
              setNotice('同步已结束，暂未读取到该账号的战绩，请稍后刷新。');
            }
            if(result.sync?.status!=='running'||Date.now()>deadline){setBusy(false);return;}
            timer.current=setTimeout(()=>void poll(),4000);
          }catch{if(generation===syncGeneration.current){setNotice('云端同步状态暂未读取成功，稍后点刷新可查看。');setBusy(false);}}
        };
        await poll();
      } catch (err) {
        if (generation === syncGeneration.current) {
          const error = profileRequests.requestError(err);
          if ((error as { code?: string })?.code === 'ACCOUNT_LOGIN_EXPIRED') profileRequests.observeOwner(null);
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
        const next = await invoke<LibraryAccount[]>('get_game_library');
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
        timer.current = setTimeout(() => void waitForData(), 1000);
      } catch { if (generation === syncGeneration.current) { setNotice('读取同步结果失败，请刷新重试。'); setBusy(false); } }
    };
    try {
      await invoke('sync_game_library', { connectionId: session.connectionId });
      if (generation === syncGeneration.current) timer.current = setTimeout(() => void waitForData(), 1000);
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
