import { useEffect, useState } from 'react';
import { LockKeyhole, LogIn, QrCode, RefreshCw } from 'lucide-react';
import { useTranslation } from '../../i18n';
import './profile-login-gate.css';

interface LoginGateProps {
  onLogin: () => void;
  onRegister?: () => void;
  qr?: boolean;
  status?: string;
  busy?: boolean;
  onChangeUid?: () => void;
  recovery?: { retryAt: number; retry: () => Promise<unknown>; signOut: () => Promise<void> };
}

// This background is decorative. Never mount a dashboard or render cached
// player data underneath a blur while waiting for authentication.
function ProfilePlaceholder() {
  return (
    <div className="pp-ghost" aria-hidden="true">
      <div className="pp-ghost-head"><i /><span /><b /><b /></div>
      <div className="pp-ghost-stats">{[0, 1, 2, 3].map(n => <i key={n} />)}</div>
      <div className="pp-ghost-calendar">
        {Array.from({ length: 7 }, (_, row) => <div key={row}>
          {Array.from({ length: 32 }, (_, col) =>
            <i key={col} style={{ opacity: [0.09, 0.22, 0.12, 0.68, 0.17, 0.42, 0.08][(col * (row + 3) + row + col % 5) % 7] }} />)}
        </div>)}
      </div>
      <div className="pp-ghost-bars">{[72, 49, 37, 29].map(width => <i key={width} style={{ width: width + '%' }} />)}</div>
    </div>
  );
}

export function ProfileLoginGate({ onLogin, onRegister, qr, status, busy, onChangeUid, recovery }: LoginGateProps) {
  const zh = useTranslation().locale === 'zh-CN';
  const Icon = qr ? QrCode : LogIn;
  const [checking, setChecking] = useState(false);
  const [now, setNow] = useState(Date.now);
  const wait = recovery ? Math.max(0, Math.ceil((recovery.retryAt - now) / 1000)) : 0;
  useEffect(() => {
    if (!wait) return;
    const timer = window.setTimeout(() => setNow(Date.now()), 1000);
    return () => window.clearTimeout(timer);
  }, [wait, now]);
  return (
    <section className="pp-locked" aria-labelledby="pp-login-title">
      <ProfilePlaceholder />
      <div className="pp-login">
        <span className="pp-lock-icon"><LockKeyhole aria-hidden="true" size={25} /></span>
        <h1 id="pp-login-title">{recovery ? (zh ? '暂时无法验证登录' : 'Could not verify sign-in')
          : (zh ? '登录后查看个人主页' : 'Sign in to view your profile')}</h1>
        <p>{recovery ? (zh ? '请检查网络连接，恢复登录后即可查看个人主页。' : 'Check your connection and retry to restore your profile.')
          : (zh ? '查看你的生涯战绩、常用角色和对局日历。' : 'See your career stats, favorite heroes and match calendar.')}</p>
        {status && <p role="status">{status}</p>}
        {recovery && <button type="button" className="xp-btn-primary" disabled={checking || !!wait} onClick={async () => {
          setChecking(true);
          try { await recovery.retry(); } finally { setChecking(false); setNow(Date.now()); }
        }}>
          <RefreshCw aria-hidden="true" size={17} />
          {checking ? (zh ? '正在验证登录…' : 'Checking sign-in…') : (zh ? '重试' : 'Retry') + (wait ? ' (' + wait + 's)' : '')}
        </button>}
        <button type="button" className={recovery ? 'pp-login-link' : 'xp-btn-primary'} disabled={busy || checking} onClick={onLogin}>
          <Icon aria-hidden="true" size={17} />
          {recovery ? (zh ? '登录其他账号' : 'Sign in to another account') : busy ? (zh ? '正在验证登录…' : 'Checking sign-in…')
            : qr ? (zh ? '扫码登录' : 'Sign in with QR code') : (zh ? '立即登录' : 'Sign in')}
        </button>
        {recovery && <button className="pp-login-link" type="button" onClick={() => void recovery.signOut()}>
          {zh ? '退出本机登录' : 'Sign out on this device'}
        </button>}
        {onRegister && !recovery && <button className="pp-login-link" type="button" onClick={onRegister}>
          {zh ? '注册新账号' : 'Create account'}
        </button>}
        {onChangeUid && !busy && <button className="pp-login-link" type="button" onClick={onChangeUid}>
          {zh ? '使用其他游戏账号' : 'Use another game account'}
        </button>}
      </div>
    </section>
  );
}
