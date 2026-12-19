import React, { useCallback, useEffect, useRef, useState, useSyncExternalStore } from 'react';
import { ExternalLink, RefreshCw, ShieldCheck, X } from 'lucide-react';
import { CloudLoginControls, type CloudPanel } from '../pages/account/CloudLoginControls';
import { RichGameName } from './common/RichGameName';
import { deriveQqAuthorizedBanner } from '../pages/account/cloudLoginStatus';
import {
  getWebCloudSnapshot,
  logoutWebCloud,
  pollWebCloudLogin,
  refreshWebCloudState,
  retryWebCloudPersistence,
  setWebCloudRememberLogin,
  startWebCloudLogin,
  subscribeWebCloud,
  syncWebCloudLibrary,
  type WebCloudGrant,
} from '../shared/webCloudClient';
import { openExternalUrl } from '../shared/runtime';

export const WebCloudLoginCard: React.FC<{ isZh: boolean; panel?: CloudPanel }> = ({ isZh, panel }) => {
  const cloud = useSyncExternalStore(subscribeWebCloud, getWebCloudSnapshot, getWebCloudSnapshot);
  const [grant, setGrant] = useState<WebCloudGrant | null>(null);
  const [modalOpen, setModalOpen] = useState(false);
  const [stage, setStage] = useState<'pending' | 'opened' | 'idle'>('idle');
  const [busy, setBusy] = useState(false);
  const [syncing, setSyncing] = useState(false);
  const [notice, setNotice] = useState('');
  const login = useRef<AbortController | null>(null);
  const [remember, setRemember] = useState(true);
  const dialog = useRef<HTMLDialogElement>(null);
  const standalone = !panel;
  const close = useCallback(() => {
    login.current?.abort();
    setGrant(null);
    setModalOpen(false);
    setStage('idle');
    setBusy(false);
  }, []);

  useEffect(() => {
    // Both profile and bindings already check the cloud identity. Do not fetch
    // the whole library on the bindings tab, or before verifying the profile.
    if (standalone && !cloud.loaded) void refreshWebCloudState();
  }, [standalone, cloud.loaded]);

  useEffect(() => () => login.current?.abort(), []);

  useEffect(() => {
    const node = dialog.current;
    if (!node || !modalOpen) return;
    node.showModal();
    return () => node.close();
  }, [modalOpen]);

  useEffect(() => {
    if (!modalOpen || !grant || !login.current) return;
    const signal = login.current.signal;
    let cancelled = false;
    let polling = false;
    let failures = 0;
    const expire = () => {
      if (cancelled || signal.aborted || polling) return;
      close();
      setNotice(isZh ? '二维码已过期，请重新获取。' : 'QR expired. Request a new code.');
    };
    const tick = async () => {
      if (polling || cancelled || signal.aborted) return;
      if (Date.now() >= grant.expiresAt) return expire();
      polling = true;
      try {
        const res = await pollWebCloudLogin(grant, signal, standalone ? 'auto' : 'defer');
        if (cancelled || signal.aborted) return;
        failures = 0;
        setNotice('');
        if (res.status === 'opened') setStage('opened');
        if (res.status === 'succeeded') {
          setModalOpen(false);
          setGrant(null);
          setStage('idle');
          return;
        }
        if (['expired', 'superseded', 'failed'].includes(res.status)) {
          close();
          setNotice(
            res.message ||
              (res.status === 'superseded'
                ? isZh ? '已生成新的登录二维码，旧会话已作废。' : 'Superseded by new QR session.'
                : isZh ? '登录二维码已过期，请重新获取。' : 'QR expired.'),
          );
        }
      } catch (err) {
        if (cancelled || signal.aborted) return;
        if (++failures >= 3 || (err as { code?: string })?.code === 'RATE_LIMITED') close();
        setNotice(err instanceof Error ? err.message : String(err));
      } finally {
        polling = false;
      }
    };
    const timer = window.setInterval(() => void tick(), 2000);
    const expiry = window.setTimeout(expire, Math.max(0, grant.expiresAt - Date.now()));
    return () => {
      cancelled = true;
      window.clearInterval(timer);
      window.clearTimeout(expiry);
    };
  }, [modalOpen, grant, isZh, close, standalone]);

  const handleStart = async () => {
    login.current?.abort();
    const controller = new AbortController();
    login.current = controller;
    setBusy(true);
    setNotice('');
    try {
      const next = await startWebCloudLogin(controller.signal, canEdit ? cloud.rememberLogin : remember);
      if (controller.signal.aborted) return;
      setGrant(next);
      setStage('pending');
      setModalOpen(true);
    } catch (err) {
      if (!controller.signal.aborted) setNotice(err instanceof Error ? err.message : String(err));
    } finally {
      if (!controller.signal.aborted) setBusy(false);
    }
  };

  const change = async (action: () => Promise<unknown>) => {
    if (busy) return;
    setBusy(true);
    setNotice('');
    try { await action(); }
    catch {
      if (!getWebCloudSnapshot().persistenceIssue) {
        setNotice(isZh ? '无法完成云端授权操作，请重试。' : 'Unable to update cloud access. Try again.');
      }
    } finally { setBusy(false); }
  };

  const handleSync = async () => {
    setSyncing(true);
    setNotice('');
    try {
      const sync = await syncWebCloudLibrary();
      if (sync.status === 'ready') {
        setNotice(isZh ? '云端账号数据已同步。' : 'Cloud account data synced.');
      } else if (sync.status === 'running') {
        setNotice(isZh ? '云端仍在同步，请稍候刷新。' : 'Cloud sync is still running.');
      } else {
        setNotice(sync.stage || (isZh ? '云端同步未完成，请稍后重试。' : 'Cloud sync did not finish. Try again later.'));
      }
    } catch (err) {
      setNotice(err instanceof Error ? err.message : String(err));
    } finally {
      setSyncing(false);
    }
  };

  const qqNotice = deriveQqAuthorizedBanner(cloud.account, null, isZh);
  const status = cloud.authIssue ?? panel?.status ?? (cloud.account ? 'signed-in'
    : !cloud.loaded ? 'checking' : cloud.hasToken ? 'network' : 'signed-out');
  const issue = cloud.persistenceIssue && {
    read: isZh ? '无法读取浏览器保存的授权。请检查网站存储权限。' : 'Cannot read saved access. Check site storage permissions.',
    write: isZh ? '未能保存云端授权，关闭网页后可能需要再次授权。' : 'Cloud access could not be saved for later.',
    clear: isZh ? '未能确认已清除本机授权，请重试或清除网站数据。' : 'Removal is unconfirmed. Retry or clear site data.',
  }[cloud.persistenceIssue];
  const canEdit = cloud.hasToken && status !== 'expired';
  const controls = <CloudLoginControls isZh={isZh} desktop={false} uid={panel?.uid} recheck={panel?.recheck}
    status={status} hasToken={cloud.hasToken} disabled={busy || syncing || modalOpen}
    remember={canEdit ? cloud.rememberLogin : remember}
    onChange={value => canEdit ? void change(() => setWebCloudRememberLogin(value)) : setRemember(value)}
    onStart={() => void handleStart()}
    onLogout={() => { close(); void change(logoutWebCloud); }}
    issue={issue || undefined} onRetry={() => void change(retryWebCloudPersistence)}
    notice={!modalOpen ? notice : undefined} />;

  return (
    <>
      {panel ? controls : <section className="panel xp-scope" style={{ marginBottom: 22 }}>
        <div
          style={{
            display: 'flex',
            justifyContent: 'space-between',
            alignItems: 'center',
            gap: 16,
            flexWrap: 'wrap',
          }}
        >
          <div>
            <div style={{ display: 'flex', alignItems: 'center', gap: 10, flexWrap: 'wrap' }}>
              <h2 style={{ fontSize: 18 }}>
                {isZh ? '云端账号授权（网页版 · 仅登录后可查私密数据）' : 'Cloud Account Sign-In (Web PKCE)'}
              </h2>
              <span className={`status-pill ${cloud.account ? 'ok' : 'info'}`} style={{ fontSize: 11 }}>
                {cloud.account
                  ? isZh ? '已登录' : 'Signed In'
                  : isZh ? '公开查询免登录 · 私密同步需登录' : 'Sign-In Optional for Public Lookup'}
              </span>
            </div>
            <p style={{ fontSize: 13, color: 'var(--text-secondary)', marginTop: 6, lineHeight: 1.7 }}>
              {cloud.account
                ? isZh
                  ? <>当前登录：<RichGameName text={cloud.account.nick} fallback={cloud.account.uid} />（UID {cloud.account.uid}）。</>
                  : <>Signed in as <RichGameName text={cloud.account.nick} fallback={cloud.account.uid} /> (UID {cloud.account.uid}).</>
                : isZh
                ? '公开 UID 资料、历史战绩与回放深度解析已对网页版直接开放；仅角色持有、背包道具与主动刷新等私密数据需要扫码登录。'
                : 'Public UID lookup, match history, and replay analysis work without signing in. Sign in only for private inventory and cloud sync.'}
            </p>
            {qqNotice && (
              <p style={{ fontSize: 12, color: 'var(--success)', marginTop: 4 }}>
                <ShieldCheck size={13} style={{ verticalAlign: 'text-bottom', marginRight: 4 }} />
                {qqNotice}
              </p>
            )}
          </div>

          {cloud.account && <button type="button" className="btn btn-primary"
            disabled={syncing || busy} onClick={() => void handleSync()}>
            <RefreshCw size={14} className={syncing ? 'spin' : ''} />
            <span>{syncing ? (isZh ? '同步中…' : 'Syncing…') : isZh ? '同步云端账号数据' : 'Sync Cloud Data'}</span>
          </button>}
        </div>
        {controls}
      </section>}

      {modalOpen && (
        <dialog ref={dialog} className="xc-dialog" onCancel={close}
          aria-label={isZh ? '游戏云端扫码授权' : 'Game cloud authorization'}>
          <div>
            <button type="button" className="xc-close" aria-label={isZh ? '关闭' : 'Close'} onClick={close}>
              <X size={16} />
            </button>
            <h3 style={{ fontSize: 19, margin: '8px 0 12px' }}>
              {isZh ? '扫码授权游戏云端' : 'Authorize game cloud'}
            </h3>
            {grant && stage === 'pending' ? (
              <>
                <img
                  src={`data:image/png;base64,${grant.qrPng}`}
                  width={230}
                  height={230}
                  alt={isZh ? '星枢授权二维码' : 'Authorization QR'}
                  style={{
                    borderRadius: 12,
                    background: '#fff',
                    padding: 8,
                    margin: '0 auto 12px',
                    border: '1px solid var(--border-color)',
                  }}
                />
                <p style={{ fontSize: 12.5, color: 'var(--text-secondary)', lineHeight: 1.7, marginBottom: 14 }}>
                  {isZh
                    ? '使用手机扫码，或在当前浏览器打开官方授权页完成验证。授权成功后将自动关闭弹窗。'
                    : 'Scan with mobile or open the authorization tab to complete login.'}
                </p>
                <button
                  type="button"
                  className="xp-btn-primary"
                  onClick={() => void openExternalUrl(grant.loginUrl)}
                >
                  <ExternalLink size={14} />
                  <span>{isZh ? '在新标签页打开登录页' : 'Open Login Tab'}</span>
                </button>
              </>
            ) : (
              <p style={{ padding: '28px 0', color: 'var(--text-secondary)', fontSize: 13 }}>
                {grant
                  ? isZh
                    ? '检测到授权页已打开，请在授权页完成登录后自动刷新…'
                    : 'Login page opened, waiting for completion…'
                  : notice || (isZh ? '二维码已失效。' : 'QR expired.')}
              </p>
            )}
            {notice && <p role="status">{notice}</p>}
          </div>
        </dialog>
      )}
    </>
  );
};
