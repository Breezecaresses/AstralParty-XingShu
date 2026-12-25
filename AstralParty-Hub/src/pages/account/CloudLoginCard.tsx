import {useCallback, useEffect, useRef, useState} from 'react';
import {createPortal} from 'react-dom';
import {invoke} from '@tauri-apps/api/core';
import {openUrl} from '@tauri-apps/plugin-opener';
import {LogIn, LogOut, RefreshCw, X, ShieldCheck, Link2, Sparkles} from 'lucide-react';
import {Link, useSearchParams} from 'react-router-dom';
import {RichGameName} from '../../components/common/RichGameName';
import {deriveQqAuthorizedBanner, type CloudAccount} from './cloudLoginStatus';
import { profileRequests } from '../../shared/profileRequests';
import { readNativeIdentity } from '../../shared/nativeCloudIdentity';
import { CloudLoginControls, RememberCloudChoice, type CloudPanel } from './CloudLoginControls';

type Account = CloudAccount;
type Grant = {attemptId: string; loginUrl: string; qrPng: string; expiresIn: number};
function releaseAttempt(attemptId: string) {
  if (attemptId) void invoke('cancel_cloud_login', { attemptId }).catch(() => {});
}
type Preference = { hasToken: boolean; rememberLogin: boolean; sessionId: string; expired?: boolean };
type LoginState = {status: string; account?: Account; message?: string} & Partial<Preference>;
// Native calls may outlive this component. A late logout response must not
// clear the next successful sign-in, even after remounting this page.
let credentialRevision = 0;
type CloudHandState = {enabled: boolean; status: string};
type DetectedChannel = {platform: string; appId: string; label: string; updatedAt: number};
type NoticeTone = 'info' | 'ok' | 'error';
const channelKey = (ch: Pick<DetectedChannel, 'platform' | 'appId'>) => `${ch.platform}:${ch.appId}`;
const readable = (error: unknown) => {
  const value = error as {message?: unknown};
  return typeof value?.message === 'string' ? value.message : '登录连接未完成，请稍后重试。';
};

export function CloudLoginCard({isZh, panel}: {isZh: boolean; panel?: CloudPanel}) {
  const [searchParams] = useSearchParams();
  const preferredPlatform = searchParams.get('platform');
  const [account, setAccount] = useState<Account | null>(null);
  const [preference, setPreference] = useState<Preference>();
  const [remember, setRemember] = useState(true);
  const [unreadable, setUnreadable] = useState(false);
  const [expired, setExpired] = useState(false);
  const prefRequest = useRef(0);
  const readPreference = useCallback(async () => {
    const request = ++prefRequest.current;
    try {
      const state = await invoke<Preference>('get_cloud_login_preference');
      if (request !== prefRequest.current) return;
      setPreference(state);
      setUnreadable(false);
    } catch {
      if (request === prefRequest.current) setUnreadable(true);
    }
  }, []);
  const isPanel = !!panel;
  const replaceLogin = expired || panel?.status === 'expired' || !!preference?.expired;
  const canEdit = preference?.hasToken && !replaceLogin;
  const rememberLogin = canEdit ? preference.rememberLogin : remember;
  const [grant, setGrant] = useState<Grant | null>(null);
  const [attemptId, setAttemptId] = useState('');
  const polling = !!attemptId;
  const pending = useRef('');
  const generation = useRef(0);
  const invalidate = useCallback(() => {
    generation.current++;
    releaseAttempt(pending.current);
    pending.current = '';
  }, []);
  const closeLogin = useCallback(() => {
    invalidate();
    setAttemptId('');
    setGrant(null);
    setVisible(false);
  }, [invalidate]);
  const [stage, setStage] = useState('');
  const [busy, setBusy] = useState(false);
  const [notice, setNoticeText] = useState('');
  const [noticeTone, setNoticeTone] = useState<NoticeTone>('info');
  const setNotice = (text: string, tone: NoticeTone = 'info') => {
    setNoticeText(text);
    setNoticeTone(tone);
  };
  const [visible, setVisible] = useState(false);
  const [loaded, setLoaded] = useState(false);
  const [channels, setChannels] = useState<DetectedChannel[]>([]);
  const [qqOpen, setQqOpen] = useState(false);
  const [qqLink, setQqLink] = useState('');
  const [qqChannelKey, setQqChannelKey] = useState('');
  const [qqPairedAccount, setQqPairedAccount] = useState<Account | null>(null);
  const [cloudHands, setCloudHands] = useState<CloudHandState>({enabled: true, status: 'signed_out'});

  const selectedChannel = channels.find(ch => channelKey(ch) === qqChannelKey) ?? channels[0] ?? null;
  const qqAuthorizedBanner = deriveQqAuthorizedBanner(account, qqPairedAccount, isZh);

  const refreshCloudHands = async () => {
    try {
      const state = await invoke<CloudHandState>('cloud_hand_sync_status');
      if (state) setCloudHands(state);
    } catch { /* non-tauri or not ready */ }
  };

  const refresh = async (force = false) => {
    const session = profileRequests.privateSession;
    setBusy(true); setNotice('');
    try {
      const [result, ch, hands] = await Promise.all([
        readNativeIdentity(undefined, force),
        invoke<{channels: DetectedChannel[]}>('detect_local_channel_tokens').catch(() => ({channels: []})),
        invoke<CloudHandState>('cloud_hand_sync_status').catch(() => null),
      ]);
      if (session !== profileRequests.privateSession) return;
      const list = ch.channels ?? [];
      setExpired(false);
      setAccount(result);
      setChannels(list);
      const preferred = list.find(item => item.platform === preferredPlatform) ?? list[0];
      setQqChannelKey(prev => list.some(item => channelKey(item) === prev) ? prev : preferred ? channelKey(preferred) : '');
      if (hands) setCloudHands(hands);
      setLoaded(true);
    } catch (error) {
      if (session !== profileRequests.privateSession) return;
      if ((error as {code?: string})?.code === 'ACCOUNT_LOGIN_EXPIRED') {
        setAccount(null);
        setExpired(true);
      } else if ((error as {code?: string})?.code === 'ACCOUNT_LOGIN_FORBIDDEN') {
        setAccount(null);
      }
      setNotice(readable(error), 'error');
    }
    finally { setBusy(false); }
  };
  useEffect(() => {
    void readPreference();
    // The profile and bindings tab perform their own identity checks. In a
    // panel only read local metadata, never enumerate local game channels.
    if (!isPanel) void refresh();
    // A native poll may have committed just as its modal closed or a route
    // changed. A new owner needs fresh metadata, even on a different card.
    const unsubscribe = profileRequests.subscribePrivate(change => {
      if (change === 'session') void readPreference();
    });
    return () => { unsubscribe(); prefRequest.current++; invalidate(); };
  }, [invalidate, isPanel, readPreference]);
  useEffect(() => {
    if (!visible) return;
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') closeLogin();
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [visible, closeLogin]);
  useEffect(() => {
    if (!attemptId) return;
    let cancelled = false;
    let failures = 0;
    let timer: ReturnType<typeof setTimeout>;
    const poll = async () => {
      const revision = credentialRevision;
      try {
        const result = await invoke<LoginState>('poll_cloud_login', { attemptId });
        // A successful native commit can precede delivery of the UI event.
        if (result.status === 'succeeded') {
          if (revision !== credentialRevision) return;
          credentialRevision++;
          profileRequests.clearPrivate();
          if (result.account?.uid) profileRequests.observeOwner(String(result.account.uid));
        }
        if (cancelled || pending.current !== attemptId) return;
        failures = 0; setStage(result.status);
        if (result.status === 'succeeded') {
          pending.current = '';
          setExpired(false);
          setAccount(result.account ?? null); setGrant(null); setAttemptId(''); setVisible(false); setLoaded(true);
          if (isPanel) { setNotice(''); return; }
          void refreshCloudHands();
          setNotice(isZh ? '登录成功，合作对局云端手牌将自动同步。' : 'Signed in. Co-op cloud hands will sync automatically.', 'ok'); return;
        }
        if (result.status === 'failed') {
          pending.current = '';
          setGrant(null); setAttemptId('');
          setNotice(result.message || (isZh ? '渠道服登录未成功，请确认游戏内已登录进入大厅后再试。' : 'Channel sign in failed.'), 'error');
          return;
        }
        if (result.status === 'expired' || result.status === 'superseded') {
          pending.current = '';
          setGrant(null); setAttemptId(''); setNotice(isZh ? '本次登录已过期，请重新发起。' : 'Login expired. Please try again.', 'error'); return;
        }
      } catch (error) {
        if (cancelled || pending.current !== attemptId) return;
        setNotice(readable(error), 'error');
        const code = (error as {code?: string})?.code;
        if (code === 'ACCOUNT_LOGIN_STORAGE' || code === 'PROFILE_RATE_LIMIT' || ++failures >= 5) {
          invalidate(); setGrant(null); setAttemptId(''); void readPreference(); return;
        }
      }
      timer = setTimeout(poll, 2000);
    };
    timer = setTimeout(poll, 1200);
    return () => { cancelled = true; clearTimeout(timer); };
  }, [attemptId, isZh, invalidate, isPanel, readPreference]);

  const start = async () => {
    const request = ++generation.current;
    setBusy(true); setNotice('');
    try {
      const result = await invoke<Grant>('start_cloud_login', { rememberLogin });
      if (request !== generation.current) { releaseAttempt(result.attemptId); return; }
      pending.current = result.attemptId;
      setGrant(result); setAttemptId(result.attemptId); setStage('pending'); setVisible(true);
    } catch (error) { setNotice(readable(error), 'error'); }
    finally { setBusy(false); }
  };
  const startChannel = async (ch: DetectedChannel) => {
    const request = ++generation.current;
    setBusy(true); setNotice(isZh ? `正在使用本机 ${ch.label} 票据登录…` : `Signing in via ${ch.label}…`, 'info');
    try {
      const result = await invoke<{ attemptId: string }>('start_channel_cloud_login', {platform: ch.platform, appId: ch.appId, rememberLogin});
      if (request !== generation.current) { releaseAttempt(result.attemptId); return; }
      pending.current = result.attemptId;
      setGrant(null); setAttemptId(result.attemptId); setStage('opened');
    } catch (error) { setNotice(readable(error), 'error'); }
    finally { setBusy(false); }
  };
  const pairQq = async () => {
    const ch = selectedChannel;
    if (!ch || !qqLink.trim()) {
      setNotice(isZh ? '请先在本机启动渠道服进入大厅，并粘贴 QQ Bot「趴登录」发出的链接。' : 'Launch a channel client and paste the QQ Bot link first.', 'error');
      return;
    }
    setBusy(true); setNotice(isZh ? `正在用本机 ${ch.label} 授权给 QQ Bot…` : `Authorizing QQ Bot via ${ch.label}…`, 'info');
    try {
      const res = await invoke<{status: string; account?: Account}>('complete_qq_channel_login', {
        loginUrl: qqLink.trim(), platform: ch.platform, appId: ch.appId,
      });
      setQqLink(''); setQqOpen(false);
      if (res.account?.uid) {
        const bound = res.account;
        setQqPairedAccount(bound);
        setAccount(prev => (prev && prev.uid === bound.uid) ? {...prev, qqAuthorized: true} : prev);
        void refresh(true);
      }
      setNotice(isZh ? `已授权给 QQ Bot：${res.account?.nick ?? ''}（UID ${res.account?.uid ?? ''}）` : `Authorized QQ Bot: ${res.account?.nick ?? ''}`, 'ok');
    } catch (error) { setNotice(readable(error), 'error'); }
    finally { setBusy(false); }
  };
  const changeRemember = async (value: boolean) => {
    if (!canEdit || !preference) { setRemember(value); return; }
    if (busy || polling) return;
    setBusy(true); setNotice('');
    const request = ++prefRequest.current;
    try {
      const next = await invoke<Pick<Preference, 'sessionId' | 'rememberLogin'>>('set_cloud_login_remembered', {
        rememberLogin: value, sessionId: preference.sessionId,
      });
      if (request === prefRequest.current) setPreference({ ...next, hasToken: true });
    } catch (error) {
      if (request !== prefRequest.current) return;
      setNotice(readable(error), 'error');
      await readPreference();
    } finally { setBusy(false); }
  };
  const logout = async () => {
    closeLogin();
    const revision = ++credentialRevision;
    setBusy(true); setNotice('');
    try {
      const request = invoke<{ remoteRevoked: boolean } | null>('logout_cloud_account', {
        sessionId: preference?.sessionId,
      });
      // Remote revocation can take seconds. Remove private previews and
      // invalidate in-flight reads before another route can reuse them.
      profileRequests.clearPrivate();
      setAccount(null); setQqPairedAccount(null);
      const result = await request;
      if (revision !== credentialRevision) return;
      setRemember(true);
      setExpired(false);
      void readPreference();
      if (profileRequests.cloudOwner) profileRequests.clearPrivate();
      setLoaded(true);
      if (result?.remoteRevoked === false) setNotice(isZh
        ? '本机已退出，但未能确认服务器已撤销此次登录。'
        : 'Signed out on this device. Server session revocation could not be confirmed.', 'info');
      if (!isPanel) void refreshCloudHands();
    }
    catch (error) {
      if (revision !== credentialRevision) return;
      if (!isPanel) await refresh(true);
      setNotice(readable(error), 'error');
      void readPreference();
    }
    finally { setBusy(false); }
  };
  const choice = { isZh, desktop: true, remember: rememberLogin, disabled: busy || polling || !preference || unreadable,
    onChange: (value: boolean) => void changeRemember(value) };
  const issue = unreadable ? (isZh ? '暂时无法读取本机授权设置，请重试。' : 'Cannot read local cloud settings. Try again.') : undefined;
  return <>
    {panel ? <CloudLoginControls {...choice} {...panel} status={replaceLogin ? 'expired' : panel.status}
      hasToken={!!preference?.hasToken} onStart={start} onLogout={logout}
      notice={visible ? undefined : notice} issue={issue} onRetry={readPreference} />
    : <section className="card" style={{padding: 22, marginBottom: 22}} aria-label={isZh ? '星枢账号登录' : 'XingShu sign in'}>
      <div style={{display: 'flex', gap: 16, alignItems: 'center', flexWrap: 'wrap'}}>
        <ShieldCheck size={28} style={{color: 'var(--primary, #818cf8)', flexShrink: 0}}/>
        <div style={{flex: 1, minWidth: 220}}>
          <h3 style={{margin: '0 0 7px'}}>{isZh ? '星枢账号登录' : 'XingShu sign in'}</h3>
          <div style={{fontSize: 14, color: 'var(--text-secondary)'}}>
            {account ? <><strong style={{color: 'var(--text-primary)'}}><RichGameName text={account.nick} fallback={account.uid} /></strong> · UID {account.uid}</> :
              isZh ? '支持手机号、Steam、B 站、TapTap、WeGame 及手机渠道（小米 / 4399）登录；登录后自动同步合作对局云端手牌，QQ Bot 与 Hub 通用。' : 'Sign in with Phone, Steam, Bilibili, TapTap, WeGame, or mobile channels; auto-pushes co-op cloud hands.'}
          </div>
        </div>
        {grant && <button className="btn btn-secondary" onClick={() => setVisible(true)}>{isZh ? '查看登录进度' : 'View login'}</button>}
        {(account || preference?.hasToken) && <button className="btn btn-secondary" disabled={busy || polling} onClick={logout}><LogOut size={15}/>{isZh ? '退出云端' : 'Sign out of cloud'}</button>}
        {(!preference?.hasToken || replaceLogin) && <button className="btn btn-primary" disabled={choice.disabled} onClick={start}><LogIn size={16}/>{busy ? (isZh ? '连接中…' : 'Connecting…') : (isZh ? '扫码授权' : 'Sign in')}</button>}
        {account && import.meta.env.MODE !== 'launcher' && <Link className="btn btn-secondary" to="/player/profile" onClick={()=>localStorage.setItem('library.account',`PHONE_CN:${account.uid}`)}>{isZh ? '查看游戏资料' : 'Game profile'}</Link>}
        <button className="btn btn-secondary" disabled={busy || polling} onClick={() => { void readPreference(); void refresh(true); }} aria-label={isZh ? '刷新登录状态' : 'Refresh login'}><RefreshCw size={15}/></button>
      </div>
      <RememberCloudChoice {...choice} />
      {issue && <p role="alert">{issue}</p>}
      {account && (
        <div style={{marginTop: 12, padding: '10px 14px', borderRadius: 10, background: 'var(--bg-subtle)', border: '1px solid var(--border-subtle)', display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 12, flexWrap: 'wrap'}}>
          <div style={{fontSize: 13, color: 'var(--text-secondary)'}}>
            <strong style={{color: 'var(--text-primary)'}}>{isZh ? '游戏内云端手牌自动推送：' : 'In-game Cloud Hand Auto-Push: '}</strong>
            <span>{cloudHands.status === 'forwarded'
              ? (isZh ? '已自动开启并正在转发队友手牌' : 'Auto-enabled · Forwarding teammate hands')
              : (isZh ? '登录后默认自动开启，进入允许观战的合作对局即自动推送队友手牌' : 'Auto-enabled on sign-in · Syncs teammate hands in observable co-op matches')}</span>
          </div>
          <span className="status-pill ok" style={{fontSize: 12, padding: '3px 10px'}}>
            {isZh ? '已自动开启' : 'Auto Active'}
          </span>
        </div>
      )}
      <p style={{fontSize: 12, lineHeight: 1.7, color: 'var(--text-secondary)', margin: '14px 0 0'}}>
        {isZh ? '登录只确认账号身份并自动开启云端手牌推送；若该账号正在游戏中，首次校验票据会顶下该游戏客户端一次，重开游戏即可。对局内的云端手牌推送不会顶号；手动同步云端资料/战绩时会在离线状态短暂拉取（游戏在线时自动跳过，隐身在线可能顶下线，建议离线时手动同步）。' :
          'Login confirms identity and enables cloud hand push (an active game on the same account is signed out once during verification; reopen afterwards). In-match cloud hand push never kicks active sessions; manual cloud profile/match sync checks offline status and briefly connects when offline.'}
      </p>
      {channels.length > 0 && (
        <div style={{marginTop: 14, paddingTop: 14, borderTop: '1px solid var(--border-subtle)', display: 'flex', flexDirection: 'column', gap: 10}}>
          <div style={{display: 'flex', gap: 8, alignItems: 'center', flexWrap: 'wrap'}}>
            <span style={{fontSize: 12, color: 'var(--text-secondary)', display: 'inline-flex', alignItems: 'center', gap: 5}}>
              <Sparkles size={13} style={{color: 'var(--primary, #818cf8)'}}/>
              {isZh ? '检测到本机渠道服日志票据：' : 'Local channel tickets detected:'}
            </span>
            {(!preference?.hasToken || replaceLogin) && channels.map(ch => (
              <button key={`${ch.platform}:${ch.appId}`} className="btn btn-secondary" disabled={choice.disabled}
                onClick={() => startChannel(ch)} style={{padding: '5px 11px', fontSize: 12}}>
                {isZh ? `用 ${ch.label} 一键登录` : `Sign in via ${ch.label}`}
              </button>
            ))}
            <button className="btn btn-secondary" disabled={busy} onClick={() => setQqOpen(v => !v)}
              style={{padding: '5px 11px', fontSize: 12}}>
              <Link2 size={13}/>{isZh ? '一键授权给 QQ Bot（粘贴趴登录链接）' : 'Pair QQ Bot link'}
            </button>
          </div>
          {qqOpen && (
            <div style={{display: 'flex', gap: 8, alignItems: 'center', flexWrap: 'wrap'}}>
              <select aria-label={isZh ? '选择本机游戏端口' : 'Select local game channel'}
                value={selectedChannel ? channelKey(selectedChannel) : ''}
                onChange={e => setQqChannelKey(e.target.value)}
                style={{padding: '7px 10px', borderRadius: 8, border: '1px solid var(--border-subtle)', background: 'var(--bg-subtle)', color: 'var(--text-primary)', fontSize: 12}}>
                {channels.map(ch => <option key={channelKey(ch)} value={channelKey(ch)}>{ch.label}</option>)}
              </select>
              <input value={qqLink} onChange={e => setQqLink(e.target.value)}
                placeholder={isZh ? '粘贴 QQ Bot「趴登录」发出的星枢官方 /login#... 授权链接' : 'Paste XingShu official /login#... link from QQ Bot'}
                style={{flex: 1, minWidth: 240, padding: '7px 10px', borderRadius: 8, border: '1px solid var(--border-subtle)', background: 'var(--bg-subtle)', color: 'var(--text-primary)', fontSize: 12}}/>
              <button className="btn btn-primary" disabled={busy || !qqLink.trim()} onClick={pairQq} style={{padding: '7px 14px', fontSize: 12}}>
                {isZh ? '授权 QQ Bot' : 'Authorize QQ'}
              </button>
            </div>
          )}
        </div>
      )}
      {qqAuthorizedBanner && (
        <p role="status" style={{margin: '10px 0 0', fontSize: 13, color: '#059669'}}>
          {qqAuthorizedBanner}
        </p>
      )}
      {notice && !notice.startsWith('已授权给 QQ Bot') && !notice.startsWith('Authorized QQ Bot:') && (
        <p role="status" style={{margin: '10px 0 0', fontSize: 13, color: noticeTone === 'error' ? '#dc2626' : noticeTone === 'ok' ? '#059669' : 'var(--text-secondary)'}}>{notice}</p>
      )}
      {!loaded && busy && <span role="status" style={{fontSize: 12}}>{isZh ? '正在读取登录状态…' : 'Loading account…'}</span>}
    </section>}
    {visible && createPortal(
      <div
        role="dialog"
        aria-modal="true"
        aria-label={isZh ? '游戏云端扫码授权' : 'Game cloud authorization'}
        onClick={(e) => { if (e.target === e.currentTarget) closeLogin(); }}
        style={{
          position: 'fixed',
          inset: 0,
          background: 'rgba(15, 23, 42, 0.56)',
          backdropFilter: 'blur(4px)',
          WebkitBackdropFilter: 'blur(4px)',
          zIndex: 1400,
          display: 'grid',
          placeItems: 'center',
          padding: 24,
        }}
      >
        <div
          className="card"
          style={{
            width: 'min(440px, 100%)',
            padding: 26,
            position: 'relative',
            textAlign: 'center',
            background: 'var(--pcl-card-hover, var(--bg-card, #ffffff))',
            color: 'var(--pcl-ink, var(--text-primary))',
            boxShadow: '0 24px 60px rgba(15, 23, 42, 0.28)',
          }}
        >
          <button className="btn btn-secondary" onClick={closeLogin} aria-label={isZh ? '取消登录' : 'Cancel sign-in'} style={{position: 'absolute', top: 12, right: 12, padding: 7}}><X size={17}/></button>
          <h2 style={{fontSize: 21, margin: '10px 0 12px'}}>{isZh ? '扫码授权游戏云端' : 'Authorize game cloud'}</h2>
          {grant && stage === 'pending' ? <>
            <img src={`data:image/png;base64,${grant.qrPng}`} width={250} height={250} alt={isZh ? '星枢手机号授权二维码' : 'Phone authorization QR code'} style={{maxWidth: '100%', height: 'auto', borderRadius: 12, background: 'white', padding: 8}}/>
            <p style={{lineHeight: 1.7, color: 'var(--text-secondary)', fontSize: 13}}>{isZh ? '使用手机扫码，或在浏览器中用手机号、Steam、B 站、TapTap、WeGame 及手机渠道完成授权。二维码有效期 2 分钟。' : 'Scan with your phone or authorize in browser with Phone, Steam, Bilibili, TapTap, WeGame, or mobile channels. QR expires in 2 minutes.'}</p>
            <button className="btn btn-primary" onClick={() => openUrl(grant.loginUrl).catch(() => setNotice(isZh ? '无法打开浏览器，请使用手机扫码。' : 'Unable to open browser. Please scan the QR.'))}>{isZh ? '在浏览器打开登录页' : 'Open login page'}</button>
          </> : grant ? <p style={{padding: '50px 0', lineHeight: 1.8}}>{isZh ? '授权页已打开，请完成手机号登录。成功后此处将自动更新。' : 'Authorization page opened. Finish sign in to continue.'}</p> :
            <p style={{lineHeight: 1.8}}>{notice}</p>}
          {grant && !isPanel && <button className="btn btn-secondary" style={{marginTop: 10}} onClick={() => setVisible(false)}>{isZh ? '后台等待' : 'Wait in background'}</button>}
          {!grant && <button className="btn btn-primary" disabled={busy} onClick={start}>{isZh ? '重新生成二维码' : 'New QR code'}</button>}
        </div>
      </div>,
      document.querySelector('.launcher-frame') ?? document.body,
    )}
  </>;
}
