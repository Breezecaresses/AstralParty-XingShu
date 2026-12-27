import { useEffect, useRef, useState, type FormEvent } from 'react';
import { Link, useLocation } from 'react-router-dom';
import {
  closePlatformAuthModal,
  loginPlatformAccount,
  openPlatformAuthModal,
  platformSessionGeneration,
  registerPlatformAccount,
  retryPlatformLoginPersistence,
  usePlatformAccount,
} from '../../shared/platformAccountClient';
import { useScheme } from '../scheme';
import { Dialog } from './Dialog';
import { toEntry } from './focus';
import { useZh } from './shell';
import { whyNot } from './whyNot';

type Mode = 'login' | 'register';
type Issue = NonNullable<ReturnType<typeof usePlatformAccount>['persistenceIssue']>;

/** “登录状态没存上”怎么说。三种情况：读不到、清不掉、存不上。 */
export function storageIssueText(issue: Issue, zh: boolean, signedIn: boolean): string {
  if (issue === 'read') {
    return zh
      ? '无法读取这个浏览器里保存的登录，之前的登录可能仍然存在。请检查浏览器是否允许本站保存数据，然后重新打开或重新登录。'
      : 'The sign-in saved in this browser could not be read and may still exist. Check that the browser lets this site store data, then reopen or sign in again.';
  }
  if (issue === 'clear') {
    return zh
      ? '未能确认这个浏览器里保存的登录已清除。与他人共用时，对方可能仍可登录，请重试。'
      : 'Could not confirm the saved sign-in was removed. On a shared device someone may still be able to sign in; try again.';
  }
  if (!signedIn) return zh ? '登录状态保存失败，请重试。' : 'The sign-in could not be saved. Try again.';
  return zh
    ? '登录状态保存失败。本次可正常使用，下次打开时可能需要重新登录。'
    : 'The sign-in could not be saved. It works for now, but you may need to sign in again next time.';
}

/** 登录状态存取出问题时右下角的一条提示。账号页的设置里已经有同样的提示，那里不重复出现。 */
function StorageNotice({ issue, signedIn }: { issue: Issue; signedIn: boolean }) {
  const zh = useZh();
  const { scheme } = useScheme();
  const [dismissed, setDismissed] = useState(false);
  const [retry, setRetry] = useState<'ready' | 'pending' | 'failed'>('ready');
  const { pathname, search } = useLocation();
  const onSettings = (pathname === '/account' || pathname === '/platform-account') && new URLSearchParams(search).get('tab') === 'settings';
  if (dismissed || (signedIn && onSettings)) return null;
  return (
    <aside className="xs-portal xsw-notice" data-xs-scheme={scheme} role="alert">
      <p>{storageIssueText(issue, zh, signedIn)}</p>
      {retry === 'failed' && <p>{zh ? '重试后仍未成功。' : 'Still did not work.'}</p>}
      <div className="xsw-notice-acts">
        {issue !== 'read' && (
          <button
            type="button"
            className="xs-btn xs-btn--outline xs-btn--sm"
            aria-disabled={retry === 'pending' || undefined}
            aria-busy={retry === 'pending' || undefined}
            onClick={async () => {
              if (retry === 'pending') return;
              setRetry('pending');
              try {
                await retryPlatformLoginPersistence();
                setRetry('ready');
                toEntry();
              } catch {
                setRetry('failed');
              }
            }}
          >
            {retry === 'pending' ? (zh ? '正在重试…' : 'Retrying…') : zh ? '重试' : 'Try again'}
          </button>
        )}
        {signedIn && (
          <Link className="xs-btn xs-btn--quiet xs-btn--sm" to="/account?tab=settings">
            {zh ? '前往账号设置' : 'Open account settings'}
          </Link>
        )}
        <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={() => { setDismissed(true); toEntry(); }}>
          {zh ? '知道了' : 'Got it'}
        </button>
      </div>
    </aside>
  );
}

/** 登录和注册共用一个窗口。关掉就清空填过的内容，下次从空白开始。 */
function AuthForm({ mode }: { mode: Mode }) {
  const zh = useZh();
  const [username, setUsername] = useState('');
  const [displayName, setDisplayName] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [shown, setShown] = useState(false);
  const [remember, setRemember] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const first = useRef<HTMLInputElement>(null);
  /** 提交时焦点在哪里。提交的几秒里输入框不能用，浏览器会把焦点收走。 */
  const from = useRef<Element | null>(null);
  const register = mode === 'register';

  useEffect(() => {
    setError('');
    first.current?.focus();
  }, [mode]);

  // 没有成功时把焦点放回去，可以马上重新输入。
  useEffect(() => {
    const back = from.current;
    const at = document.activeElement;
    if (busy || !error || !(back instanceof HTMLElement) || (at && at !== document.body && at !== back)) return;
    back.focus();
    if (back instanceof HTMLInputElement && back.name === 'password') back.select();
  }, [busy, error]);

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (busy) return;
    from.current = document.activeElement;
    setError('');
    setBusy(true);
    try {
      if (register) {
        await registerPlatformAccount({
          username: username.trim(),
          displayName: displayName.trim() || username.trim(),
          email: email.trim(),
          password,
          rememberLogin: remember,
        });
      } else {
        await loginPlatformAccount({ username: username.trim(), password, rememberLogin: remember });
      }
      setPassword('');
      closePlatformAuthModal();
    } catch (reason) {
      setError(whyNot(reason, zh, zh ? '没有成功，请稍后重试。' : 'That did not work. Please try again later.'));
    } finally {
      setBusy(false);
    }
  };

  return (
    <Dialog
      title={register ? (zh ? '注册星枢账号' : 'Create a XingShu account') : zh ? '登录星枢账号' : 'Sign in to XingShu'}
      lead={
        zh
          ? '用于投稿模组、评论和收藏，网页和启动器通用。它与游戏账号相互独立，不需要填写游戏密码。'
          : 'For publishing mods, commenting and saving mods, on the web and in the launcher. It is separate from your game account; never enter your game password here.'
      }
      busy={busy}
      onClose={closePlatformAuthModal}
    >
      <form className="xsw-auth" onSubmit={(event) => void submit(event)}>
        <div className="xsw-seg" role="group" aria-label={zh ? '登录或注册' : 'Sign in or register'}>
          {(['login', 'register'] as const).map((id) => (
            <button key={id} type="button" aria-pressed={mode === id} disabled={busy} onClick={() => openPlatformAuthModal(id)}>
              {id === 'login' ? (zh ? '已有账号' : 'I have an account') : zh ? '注册新账号' : 'Create one'}
            </button>
          ))}
        </div>

        <label className="xsw-field">
          <span>{register ? (zh ? '用户名' : 'Username') : zh ? '用户名或邮箱' : 'Username or email'}</span>
          <input
            ref={first}
            className="xs-input"
            name="username"
            required
            disabled={busy}
            autoComplete="username"
            autoCapitalize="none"
            spellCheck={false}
            value={username}
            onChange={(event) => setUsername(event.target.value)}
          />
          {register && <small>{zh ? '3 到 24 位，可用字母、数字、下划线、点和连字符。' : '3–24 characters: letters, digits, underscore, dot or hyphen.'}</small>}
        </label>

        {register && (
          <div className="xsw-pair">
            <label className="xsw-field">
              <span>{zh ? '显示名称（选填）' : 'Display name (optional)'}</span>
              <input className="xs-input" name="nickname" disabled={busy} maxLength={32} autoComplete="nickname" value={displayName} onChange={(event) => setDisplayName(event.target.value)} />
            </label>
            <label className="xsw-field">
              <span>{zh ? '邮箱（选填）' : 'Email (optional)'}</span>
              <input className="xs-input" name="email" type="email" disabled={busy} autoComplete="email" value={email} onChange={(event) => setEmail(event.target.value)} />
            </label>
          </div>
        )}

        <label className="xsw-field">
          <span>{zh ? '密码' : 'Password'}</span>
          <span className="xsw-password">
            <input
              className="xs-input"
              name="password"
              type={shown ? 'text' : 'password'}
              required
              disabled={busy}
              minLength={register ? 8 : undefined}
              maxLength={128}
              autoComplete={register ? 'new-password' : 'current-password'}
              value={password}
              onChange={(event) => setPassword(event.target.value)}
            />
            <button type="button" aria-label={shown ? (zh ? '隐藏密码' : 'Hide password') : zh ? '显示密码' : 'Show password'} disabled={busy} onClick={() => setShown((value) => !value)}>
              {shown ? (zh ? '隐藏' : 'Hide') : zh ? '显示' : 'Show'}
            </button>
          </span>
          {register && <small>{zh ? '至少 8 位。' : 'At least 8 characters.'}</small>}
        </label>

        <label className="xsw-check">
          <input type="checkbox" checked={remember} disabled={busy} onChange={(event) => setRemember(event.target.checked)} />
          <span>{zh ? '在这个浏览器里记住登录。与他人共用时请勿勾选。' : 'Stay signed in on this browser. Leave it off on a shared one.'}</span>
        </label>

        {error && <p className="xsw-error" role="alert">{error}</p>}

        <button type="submit" className="xs-btn xs-btn--primary xsw-submit" disabled={busy}>
          {busy ? (register ? (zh ? '正在注册…' : 'Creating…') : zh ? '正在登录…' : 'Signing in…') : register ? (zh ? '注册' : 'Create account') : zh ? '登录' : 'Sign in'}
        </button>
      </form>
    </Dialog>
  );
}

/** 账号相关的窗口：登录和注册、登录状态没存上的提示。整个网页只挂一份。 */
export function AccountDialogs() {
  const { authModalMode, persistenceIssue, user } = usePlatformAccount();
  if (authModalMode) return <AuthForm mode={authModalMode} />;
  if (persistenceIssue) return <StorageNotice key={`${platformSessionGeneration()}:${persistenceIssue}`} issue={persistenceIssue} signedIn={Boolean(user)} />;
  return null;
}
