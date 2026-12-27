import { useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react';
import { Link, useLocation } from 'react-router-dom';
import { useTranslation } from '../../../i18n';
import {
  closePlatformAuthModal,
  loginPlatformAccount,
  openPlatformAuthModal,
  platformSessionGeneration,
  refreshPlatformAccount,
  registerPlatformAccount,
  retryPlatformLoginPersistence,
  usePlatformAccount,
} from '../../../shared/platformAccountClient';
import { Choice, Swap } from '../controls';
import { modalLayer, useModalKeys } from '../modal';
import './account.css';
import { NewModDialog } from './NewModDialog';
import { Field, NoteLine, TaskButton, useProblemFocus, useTask } from './parts';

type Mode = 'login' | 'register';
type Issue = NonNullable<ReturnType<typeof usePlatformAccount>['persistenceIssue']>;

/** “登录状态没存上”这件事怎么说。三种情况：读不到、清不掉、存不上。 */
function storageIssueText(issue: Issue, zh: boolean, signedIn: boolean): string {
  if (issue === 'read') {
    return zh
      ? '无法读取这台电脑上保存的登录，之前的登录可能仍然存在。请重新打开星枢；如果仍有此提示，请重新登录。'
      : 'The saved sign-ins on this PC could not be read and may still exist. Reopen XingShu; if this message is still here, sign in again.';
  }
  if (issue === 'clear') {
    return zh
      ? '未能确认这台电脑上保存的登录已清除。在共用的电脑上，他人可能仍可登录，请重试。'
      : 'Could not confirm the saved sign-in was removed. On a shared PC someone may still be able to sign in; try again.';
  }
  if (!signedIn) return zh ? '登录状态保存失败，请重试。' : 'The sign-in could not be saved. Try again.';
  return zh ? '登录状态保存失败。本次可正常使用，下次打开星枢时可能需要重新登录。' : 'The sign-in could not be saved. It works for now, but you may need to sign in again next time.';
}

/** “登录状态没存上”的说明和重试按钮。右下角的提示和星枢账号页开头都用它。 */
export function StorageIssue({ issue, signedIn, zh, children }: { issue: Issue; signedIn: boolean; zh: boolean; children?: ReactNode }) {
  const task = useTask();
  return (
    <>
      <p>
        {storageIssueText(issue, zh, signedIn)}
        {task.note?.tone === 'error' && (zh ? '刚才重试没有成功。' : ' The last try did not work.')}
      </p>
      {(issue !== 'read' || children) && (
        <div className="xs-acct-pairs">
          {issue !== 'read' && (
            <TaskButton words={zh ? ['重试', '正在重试…'] : ['Try again', 'Retrying…']} off={task.busy} working={task.busy} onClick={() => void task.run(retryPlatformLoginPersistence, '')} />
          )}
          {children}
        </div>
      )}
    </>
  );
}

/** 登录状态存取出问题时，右下角的一条提示。账号页开头已经有同样的提示，不重复出现。 */
function StorageNotice({ issue, signedIn, zh }: { issue: Issue; signedIn: boolean; zh: boolean }) {
  const [dismissed, setDismissed] = useState(false);
  const { pathname } = useLocation();
  if (dismissed || (signedIn && pathname === '/platform-account')) return null;
  return (
    <aside className="xs-note xs-acct-storage" role="alert">
      <StorageIssue issue={issue} signedIn={signedIn} zh={zh}>
        {signedIn && (
          <Link className="xs-btn xs-btn--quiet xs-btn--sm" to="/platform-account">
            {zh ? '前往星枢账号页' : 'Open the account page'}
          </Link>
        )}
        <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={() => setDismissed(true)}>
          {zh ? '知道了' : 'Got it'}
        </button>
      </StorageIssue>
    </aside>
  );
}

type Spot = 'username' | 'email' | 'password' | 'form';

/** 服务器只回一句话。按话里说的是哪一样，写到那一格下面；说的是网络这类事，就写在按钮上面。 */
function spotOf(message: string, register: boolean): Spot {
  if (/密码|password/i.test(message)) return 'password';
  if (register && /邮箱|e-?mail/i.test(message)) return 'email';
  if (/用户名|账号不存在|user\s?name/i.test(message)) return 'username';
  return 'form';
}

// 登录和注册共用一个框。关掉就清空填过的东西，下次从空白开始。
function AuthForm({ mode, zh }: { mode: Mode; zh: boolean }) {
  const [username, setUsername] = useState('');
  const [displayName, setDisplayName] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [shown, setShown] = useState(false);
  const [remember, setRemember] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const form = useProblemFocus(error);
  const nameInput = useRef<HTMLInputElement>(null);
  const register = mode === 'register';

  useEffect(() => {
    setError('');
    nameInput.current?.focus();
  }, [mode]);

  useModalKeys(true, (event) => {
    if (event.key === 'Escape' && !busy) closePlatformAuthModal();
  });

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (busy) return;
    setError('');
    setBusy(true);
    try {
      if (register) {
        await registerPlatformAccount({ username: username.trim(), displayName: displayName.trim() || username.trim(), email: email.trim(), password, rememberLogin: remember });
      } else {
        await loginPlatformAccount({ username: username.trim(), password, rememberLogin: remember });
      }
      setPassword('');
      closePlatformAuthModal();
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : String(reason));
    } finally {
      setBusy(false);
    }
  };

  const spot = error ? spotOf(error, register) : null;
  const at = (where: Spot) => (spot === where ? error : '');
  const [submitLabel, busyLabel] = register ? (zh ? ['注册并登录', '正在注册…'] : ['Create and sign in', 'Creating…']) : zh ? ['登录', '正在登录…'] : ['Sign in', 'Signing in…'];

  return (
    <div
      className="xs-dialog-backdrop xs-dialog-backdrop--top"
      ref={modalLayer}
      onMouseDown={(event) => {
        if (event.target === event.currentTarget && !busy) closePlatformAuthModal();
      }}
    >
      <form ref={form} className="xs-card xs-dialog xs-dialog--narrow xs-acct-dialog" role="dialog" aria-modal="true" aria-busy={busy} aria-labelledby="xs-acct-auth-title" onSubmit={(event) => void submit(event)}>
        <div className="xs-dialog-text">
          <h2 className="xs-h-page" id="xs-acct-auth-title">
            {register ? (zh ? '注册一个星枢账号。' : 'Create a XingShu account.') : zh ? '登录星枢账号。' : 'Sign in to XingShu.'}
          </h2>
          <p className="xs-muted">
            {zh ? '用于发布模组、评论和收藏的账号，启动器和网页通用。它与游戏账号相互独立。' : 'The account for publishing mods, comments and bookmarks, shared by the launcher and the website. It is separate from your game account.'}
          </p>
        </div>

        <Choice<Mode>
          label={zh ? '登录或注册' : 'Sign in or register'}
          value={mode}
          disabled={busy}
          options={[
            ['login', zh ? '已有账号' : 'I have an account'],
            ['register', zh ? '注册新账号' : 'Create one'],
          ]}
          onChange={(next) => openPlatformAuthModal(next)}
        />

        <div className="xs-acct-fields" key={mode}>
          <Field label={register ? (zh ? '用户名' : 'Username') : zh ? '用户名或邮箱' : 'Username or email'} hint={register && (zh ? '3 到 24 位，字母、数字、下划线、点或连字符。' : '3–24 characters: letters, digits, underscore, dot or hyphen.')} error={at('username')} zh={zh}>
            {(control) => <input {...control} className="xs-input" ref={nameInput} required disabled={busy} autoComplete="username" value={username} onChange={(event) => setUsername(event.target.value)} />}
          </Field>
          {register && (
            <div className="xs-acct-pair">
              <Field label={zh ? '显示名称（选填）' : 'Display name (optional)'} zh={zh}>
                {(control) => <input {...control} className="xs-input" disabled={busy} maxLength={32} value={displayName} onChange={(event) => setDisplayName(event.target.value)} />}
              </Field>
              <Field label={zh ? '邮箱（选填）' : 'Email (optional)'} error={at('email')} zh={zh}>
                {(control) => <input {...control} className="xs-input" type="email" disabled={busy} autoComplete="email" value={email} onChange={(event) => setEmail(event.target.value)} />}
              </Field>
            </div>
          )}
          <Field label={zh ? '密码' : 'Password'} hint={register && (zh ? '至少 8 位。' : 'At least 8 characters.')} error={at('password')} zh={zh}>
            {(control) => (
              <span className="xs-acct-password">
                <input
                  {...control}
                  className="xs-input"
                  type={shown ? 'text' : 'password'}
                  required
                  disabled={busy}
                  minLength={register ? 8 : undefined}
                  maxLength={128}
                  autoComplete={register ? 'new-password' : 'current-password'}
                  value={password}
                  onChange={(event) => setPassword(event.target.value)}
                />
                <button
                  type="button"
                  className="xs-acct-password-toggle"
                  aria-label={shown ? (zh ? '隐藏密码' : 'Hide password') : zh ? '显示密码' : 'Show password'}
                  disabled={busy}
                  onClick={() => setShown((value) => !value)}
                >
                  {shown ? (zh ? '隐藏' : 'Hide') : zh ? '显示' : 'Show'}
                </button>
              </span>
            )}
          </Field>
          <label className="xs-check">
            <input type="checkbox" checked={remember} disabled={busy} onChange={(event) => setRemember(event.target.checked)} />
            <span>{zh ? '在这台电脑上记住登录。与他人共用的电脑请勿勾选。' : 'Remember me on this PC. Leave it off if it is shared.'}</span>
          </label>
        </div>

        <div className="xs-dialog-foot">
          {spot === 'form' && <NoteLine note={{ text: error, tone: 'error' }} />}
          <button type="button" className="xs-btn xs-btn--quiet" aria-disabled={busy || undefined} onClick={() => !busy && closePlatformAuthModal()}>
            {zh ? '取消' : 'Not now'}
          </button>
          <button type="submit" className="xs-btn xs-btn--primary" aria-disabled={busy || undefined} aria-busy={busy || undefined}>
            <Swap words={[submitLabel, busyLabel]} now={busy ? busyLabel : submitLabel} />
          </button>
        </div>
      </form>
    </div>
  );
}

/** 启动器里全局的账号弹层：登录／注册框、“发一个新模组”，和“登录状态没存上”的提示。 */
export function AccountDialogs() {
  const zh = useTranslation().locale === 'zh-CN';
  const { authModalMode, createProjectModalOpen, persistenceIssue, user } = usePlatformAccount();
  useEffect(() => {
    void refreshPlatformAccount();
  }, []);
  if (authModalMode) return <AuthForm mode={authModalMode} zh={zh} />;
  if (createProjectModalOpen && user) return <NewModDialog zh={zh} />;
  if (persistenceIssue) return <StorageNotice key={platformSessionGeneration() + ':' + persistenceIssue} issue={persistenceIssue} signedIn={!!user} zh={zh} />;
  return null;
}
