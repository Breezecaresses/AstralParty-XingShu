import { useEffect, useId, useState } from 'react';
import { ChevronDown, Cloud, CloudCheck, CloudOff, LogOut, QrCode } from 'lucide-react';
import type { ProfileCloudStatus } from '../../shared/profileHistoryLoader';
import { profileRequests } from '../../shared/profileRequests';
import './cloud-login-controls.css';

export type CloudPanel = { status: ProfileCloudStatus; uid?: string; recheck?: () => void };

function RetryIdentity({ isZh, onRetry }: { isZh: boolean; onRetry: () => void }) {
  const remaining = () => Math.max(0, Math.ceil((profileRequests.retryTime('cloud') - Date.now()) / 1000));
  const [wait, setWait] = useState(remaining);
  useEffect(() => {
    if (!wait) return;
    const timer = window.setTimeout(() => setWait(remaining()), 1000);
    return () => clearTimeout(timer);
  }, [wait]);
  return <button type="button" className="xc-toggle" disabled={wait > 0}
    onClick={() => remaining() ? setWait(remaining()) : onRetry()}>
    {isZh ? '重新检测' : 'Check again'}{wait > 0 && ' (' + wait + 's)'}
  </button>;
}

type ChoiceProps = {
  isZh: boolean;
  desktop: boolean;
  remember: boolean;
  disabled: boolean;
  onChange: (value: boolean) => void;
};

export function RememberCloudChoice({ isZh, desktop, remember, disabled, onChange }: ChoiceProps) {
  const hint = useId();
  return <div className="xc-choice">
    <label>
      <input type="checkbox" checked={remember} disabled={disabled} aria-describedby={hint}
        onChange={event => onChange(event.target.checked)} />
      {desktop
        ? (isZh ? '在此启动器记住云端授权' : 'Remember cloud access in this launcher')
        : (isZh ? '在此浏览器记住云端授权' : 'Remember cloud access in this browser')}
    </label>
    <small id={hint}>{remember
      ? (isZh ? '授权有效时自动恢复。共享设备请取消勾选。' : 'Restore valid access automatically. Uncheck on shared devices.')
      : desktop
        ? (isZh ? '授权仅在本次启动器运行期间有效。' : 'Cloud access lasts until the launcher quits.')
        : (isZh ? '授权仅在当前标签页会话内有效。' : 'Cloud access lasts for this tab session.')}</small>
  </div>;
}

const titles: Record<ProfileCloudStatus, [string, string]> = {
  checking: ['正在检查云端授权…', 'Checking cloud access…'],
  'signed-in': ['游戏云端已连接', 'Game cloud connected'],
  'signed-out': ['连接游戏云端', 'Connect game cloud'],
  expired: ['云端授权已失效', 'Cloud authorization expired'],
  network: ['暂时无法访问游戏云端', 'Game cloud temporarily unavailable'],
  limit: ['云端请求频繁，请稍后刷新', 'Cloud request limit reached. Retry later.'],
  forbidden: ['当前账号无权读取云端资料', 'Cloud access denied'],
  mismatch: ['云端账号与当前绑定不匹配', 'Cloud account does not match this profile'],
  storage: ['无法读取本机云端授权', 'Cannot read saved cloud access'],
};

type Props = ChoiceProps & CloudPanel & {
  hasToken: boolean;
  onStart: () => void;
  onLogout: () => void;
  notice?: string;
  issue?: string;
  onRetry?: () => void;
};

export function CloudLoginControls({ status, uid, hasToken, onStart, onLogout, notice, issue, onRetry, recheck, ...choice }: Props) {
  const { isZh: zh, desktop, disabled } = choice;
  const [expanded, setExpanded] = useState(false);
  const controls = useId();
  const canStart = status === 'signed-out' || status === 'expired';
  const open = expanded || canStart || !!issue;
  const connected = status === 'signed-in';
  const Icon = connected ? CloudCheck : canStart || status === 'checking' ? Cloud : CloudOff;
  return <section className="xc-panel" aria-label={zh ? '游戏云端授权' : 'Game cloud access'}>
    <div className="xc-row">
      <span className="xc-state" data-connected={connected} role="status">
        <Icon size={17} />{titles[status][zh ? 0 : 1]}
        {connected && hasToken && !issue && <small>{choice.remember
          ? (zh ? '已记住' : 'Remembered') : (zh ? '仅本次' : 'This session')}</small>}
      </span>
      <div className="xc-actions">
        {recheck && !issue && !disabled && ['network', 'limit', 'forbidden', 'storage'].includes(status) &&
          <RetryIdentity isZh={zh} onRetry={recheck} />}
        {!canStart && !issue && hasToken &&
          <button type="button" className="xc-toggle" aria-expanded={open} aria-controls={controls} onClick={() => setExpanded(!expanded)}>
            {zh ? '授权设置' : 'Manage access'}<ChevronDown size={14} />
          </button>}
      </div>
    </div>
    {open && <div id={controls} className="xc-settings">
      {canStart && <p>{uid
        ? (zh ? '请用 UID ' + uid + ' 授权，查看已同步的云端战绩。' : 'Authorize UID ' + uid + ' to view synced matches.')
        : (zh ? '授权后可选择绑定当前游戏账号。' : 'Authorize a game account to link it here.')}
        {desktop && (zh ? ' 首次验证可能使同账号的游戏下线，并会开启云端手牌同步。'
          : ' Verification may sign out an active game and enables cloud hand sync.')}</p>}
      <div className="xc-row">
        {(hasToken || canStart) && <RememberCloudChoice {...choice} />}
        <div className="xc-actions">
          {hasToken && <button type="button" className="xp-btn-secondary" disabled={disabled} onClick={onLogout}>
            <LogOut size={14} />{zh ? '退出云端' : 'Sign out of cloud'}
          </button>}
          {canStart && <button type="button" className="xp-btn-primary" disabled={disabled} onClick={onStart}>
            <QrCode size={15} />{status === 'expired'
              ? (zh ? '重新扫码授权' : 'Reauthorize') : (zh ? '扫码授权' : 'Scan to authorize')}
          </button>}
        </div>
      </div>
      {hasToken && !canStart && <p>{zh
        ? '退出云端会移除本机的游戏授权，星枢平台账号仍保持登录。'
        : 'Signing out of the game cloud removes access on this device. Your platform account stays signed in.'}</p>}
    </div>}
    {issue && <div className="xc-issue" role="alert">{issue}
      {onRetry && <button type="button" className="xc-toggle" disabled={!desktop && disabled} onClick={onRetry}>{zh ? '重试' : 'Retry'}</button>}
    </div>}
    {notice && <p role="status">{notice}</p>}
  </section>;
}
