import { useEffect, useId, useRef, useState, type FormEvent, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { useTranslation } from '../../../i18n';
import {
  changePlatformPassword,
  isPlatformAdmin,
  openPlatformAuthModal,
  removeSavedPlatformAccount,
  retryPlatformLoginPersistence,
  setRememberLogin,
  usePlatformAccount,
  type PlatformUser,
} from '../../../shared/platformAccountClient';
import { workshopAssetUrl } from '../../../shared/workshopClient';
import { useScheme } from '../../scheme';
import { storageIssueText } from '../AuthDialog';
import { Avatar, initialOf } from '../Avatar';
import { handFocus, mainSpot, useHandOver } from '../focus';
import { Field, Result, SaveRow } from '../form/parts';
import { useSaving, type Saving } from '../form/useSaving';
import { Cover } from '../mods/Face';
import { WIDE } from '../mods/Rows';
import { useZh } from '../shell';
import { signOut, switchAccount } from '../switchAccount';
import { TwoStep } from '../TwoStep';
import { useMedia } from '../useMedia';
import { useOnce } from '../useOnce';
import { Told } from '../whyNot';
import { Head } from './Head';
import { PASSWORD, passwordTroubles } from './rules';

/** 登录、语言、外观、密码。一行一项，改了马上生效。 */
export function Settings({ user }: { user: PlatformUser }) {
  const zh = useZh();
  const wide = useMedia(WIDE);
  const { rememberLogin, savedAccounts, persistenceIssue: issue } = usePlatformAccount();
  const others = savedAccounts.filter((saved) => saved.user.id !== user.id);
  const name = user.displayName || user.username;
  /** 移除保存着的账号。移到一个都不剩时，那一节就没有了，结果还要看得见。 */
  const forget = useSaving();
  const acts = (
    <div className="xsw-acts">
      <button type="button" className="xs-btn xs-btn--outline" {...useOnce(signOut)}>{zh ? '退出登录' : 'Sign out'}</button>
      <button type="button" className="xs-btn xs-btn--quiet" onClick={() => openPlatformAuthModal('login')}>{zh ? '登录其他账号' : 'Use another account'}</button>
      {isPlatformAdmin(user) && <Link className="xs-btn xs-btn--quiet" to="/admin">{zh ? '管理后台' : 'Admin'}</Link>}
    </div>
  );
  // 没有存上、没有清掉的时候，不能照开关的样子说已经记住了。
  const title = issue === 'write' ? [zh ? '登录状态没有保存。' : 'Your sign-in was not saved.']
    : issue === 'clear' ? [zh ? '未能确认登录已清除。' : 'Your sign-in may still be saved here.']
      : rememberLogin ? [zh ? '这个浏览器会记住你的登录。' : 'This browser keeps you signed in.']
        : zh ? ['关闭标签页后，要重新登录。'] : ['Next time, you will', 'need to sign in again.'];
  return (
    <>
      <div className="xsl-main">
        <Head lines={title} />
        <div className="xsa-rows">
          <Remember on={rememberLogin} />
          <Language />
          <Look />
          <Password />
        </div>
        {/* 手机上顶栏没有头像菜单，现在登录的是谁、去管理后台，都在这里。 */}
        {!wide && (
          <section className="xsa-part">
            <h2 className="xs-serif">{zh ? '现在登录的账号' : 'Signed in as'}</h2>
            <ul className="xsa-people">
              <li className="xsa-saved">
                <Avatar name={name} url={user.avatarUrl} size={44} />
                <strong>{name}</strong>
                <small>@{user.username}{user.uid > 0 && ` #${user.uid}`}</small>
              </li>
            </ul>
            {acts}
          </section>
        )}
        {others.length > 0 && (
          <section className="xsa-part">
            <h2 className="xs-serif">{zh ? '这个浏览器里保存的其他账号' : 'Other accounts saved in this browser'}</h2>
            <Others list={others.map((saved) => saved.user)} task={forget} />
          </section>
        )}
        <div className="xsa-told"><Result said={forget.said} /></div>
      </div>
      {wide && (
        <aside className="xsl-side" aria-label={zh ? '现在登录的账号' : 'Signed in as'}>
          <div className="xsl-art xsa-me" aria-hidden="true">
            {user.avatarUrl && <Cover key={user.avatarUrl} src={workshopAssetUrl(user.avatarUrl)} />}
            <span className="xs-glyph-char">{initialOf(name)}</span>
          </div>
          <h3 className="xs-serif" aria-level={2}>{name}</h3>
          <div className="xsl-by"><span>@{user.username}</span>{user.uid > 0 && <span>#{user.uid}</span>}</div>
          {acts}
        </aside>
      )}
    </>
  );
}

/** 一项：左边是名字和一句说明，右边是怎么改；下面可以再展开。 */
/** 一行一项。写了 id 的，control 是一个开关：靠它念出名字和说明，窄的时候也和名字在同一行。 */
function Row({ title, note, id, control, children }: { title: string; note?: string; id?: string; control: ReactNode; children?: ReactNode }) {
  return (
    <section className="xsa-row" data-switch={id ? '' : undefined}>
      <div>
        <h2 id={id}>{title}</h2>
        {note && <p id={id && `${id}-note`}>{note}</p>}
      </div>
      {control}
      {children}
    </section>
  );
}

function Remember({ on }: { on: boolean }) {
  const zh = useZh();
  const { persistenceIssue: issue } = usePlatformAccount();
  const flipping = useSaving();
  const again = useSaving();
  const busy = flipping.busy || again.busy;
  const knob = useRef<HTMLButtonElement>(null);
  const hand = useHandOver();
  const flip = useOnce(() => {
    if (busy) return;
    again.setSaid(null);
    void flipping.run(() => setRememberLogin(!on), '');
  });
  const retry = useOnce(() => {
    if (busy) return;
    flipping.setSaid(null);
    void again.run(() => retryPlatformLoginPersistence().catch(() => {
      throw new Told(zh ? '重试后仍未成功。' : 'Still did not work.');
    }), on ? (zh ? '登录已保存。' : 'Your sign-in is saved.') : zh ? '保存的登录已清除。' : 'The saved sign-in was removed.').then((done) => {
      // 成功以后那条说明连同按钮一起没有了。
      if (done !== false) hand(() => knob.current);
    });
  });
  // 为什么没存上，由那一条说明来写；拨开关自己的原因只在没有那一条时写，不说两遍。
  const failed = issue ? again.said : flipping.said;
  return (
    <Row
      id="xsa-remember"
      title={zh ? '在这个浏览器里记住登录' : 'Stay signed in on this browser'}
      note={issue === 'write' ? (zh ? '保存成功后，下次打开时不用重新登录。' : 'Once it is saved, you will not need to sign in next time.')
        : issue === 'clear' ? (zh ? '清除成功后，关闭标签页以后需要重新登录。' : 'Once it is removed, closing this tab signs you out.')
          : on ? (zh ? '下次打开时不用重新登录。与他人共用的设备请关闭。' : 'No need to sign in next time. Turn it off on a shared device.')
            : zh ? '登录只保留在这个标签页里，关闭以后需要重新登录；其他标签页要分别登录。' : 'Your sign-in stays in this tab only. Closing it signs you out, and other tabs need their own sign-in.'}
      control={(
        <button ref={knob} type="button" className="xs-switch" role="switch" aria-checked={on} aria-labelledby="xsa-remember" aria-describedby="xsa-remember-note" aria-disabled={busy || undefined} {...flip}><span className="xs-switch-track" /></button>
      )}
    >
      {issue && (
        <div className="xs-note xsa-issue" role="alert">
          <p>{storageIssueText(issue, zh, true)}</p>
          {issue !== 'read' && <button type="button" className="xs-btn xs-btn--outline" aria-disabled={busy || undefined} aria-busy={again.busy || undefined} {...retry}>{again.busy ? (zh ? '正在重试…' : 'Trying again…') : zh ? '重试' : 'Try again'}</button>}
        </div>
      )}
      <div className="xsa-told"><Result said={failed && !failed.good ? failed : again.said?.good ? again.said : null} /></div>
    </Row>
  );
}

function Language() {
  const zh = useZh();
  const { locale, setLocale } = useTranslation();
  return (
    <Row
      title={zh ? '语言' : 'Language'}
      control={(
        <div className="xsw-seg" role="group" aria-label={zh ? '语言' : 'Language'}>
          <button type="button" lang="zh-CN" aria-pressed={locale === 'zh-CN'} onClick={() => setLocale('zh-CN')}>中文</button>
          <button type="button" lang="en" aria-pressed={locale === 'en-US'} onClick={() => setLocale('en-US')}>English</button>
        </div>
      )}
    />
  );
}

function Look() {
  const zh = useZh();
  const { preference, setPreference } = useScheme();
  return (
    <Row
      title={zh ? '外观' : 'Appearance'}
      control={(
        <div className="xsw-seg" role="group" aria-label={zh ? '外观' : 'Appearance'}>
          {([['system', '跟随系统', 'System'], ['light', '浅色', 'Light'], ['dark', '夜间', 'Dark']] as const).map(([id, one, other]) => (
            <button key={id} type="button" aria-pressed={preference === id} onClick={() => setPreference(id)}>{zh ? one : other}</button>
          ))}
        </div>
      )}
    />
  );
}

function Password() {
  const zh = useZh();
  const task = useSaving();
  const opener = useRef<HTMLButtonElement>(null);
  const form = useRef<HTMLFormElement>(null);
  const hand = useHandOver();
  const [open, setOpen] = useState(false);
  const [old, setOld] = useState('');
  const [next, setNext] = useState('');
  const [tries, setTries] = useState(0);
  const troubles = passwordTroubles(old, next, zh);
  useEffect(() => {
    if (open) form.current?.querySelector<HTMLElement>('input:not([hidden])')?.focus();
  }, [open]);
  useEffect(() => {
    if (tries) form.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
  }, [tries]);
  const close = () => {
    setOpen(false);
    setOld('');
    setNext('');
    setTries(0);
    hand(() => opener.current);
  };
  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (task.busy) return;
    if (troubles.old || troubles.next) {
      setTries((n) => n + 1);
      return;
    }
    const done = await task.run(() => changePlatformPassword(old, next), zh ? '密码已修改。' : 'Password changed.');
    if (done !== false) close();
  };
  return (
    <Row
      title={zh ? '密码' : 'Password'}
      control={open ? null : (
        <button ref={opener} type="button" className="xs-btn xs-btn--outline" onClick={() => { task.setSaid(null); setOpen(true); }}>{zh ? '修改密码' : 'Change password'}</button>
      )}
    >
      {open && (
        <form ref={form} className="xsf-form" noValidate onSubmit={(event) => void submit(event)}>
          {/* 浏览器保存新密码时，要知道是哪个账号的。 */}
          <Account />
          <div className="xsw-pair">
            <Secret label={zh ? '当前密码' : 'Current password'} value={old} trouble={tries ? troubles.old : ''} auto="current-password" busy={task.busy} onChange={setOld} />
            <Secret label={zh ? '新密码' : 'New password'} hint={zh ? `至少 ${PASSWORD.least} 位。` : `At least ${PASSWORD.least} characters.`} value={next} trouble={tries ? troubles.next : ''} auto="new-password" busy={task.busy} onChange={setNext} />
          </div>
          <SaveRow label={zh ? '保存新密码' : 'Save new password'} dirty={Boolean(old || next)} busy={task.busy} said={task.said}>
            <button type="button" className="xs-btn xs-btn--quiet" aria-disabled={task.busy || undefined} onClick={() => { if (!task.busy) close(); }}>{zh ? '取消' : 'Cancel'}</button>
          </SaveRow>
        </form>
      )}
      {/* 一直留着：读屏软件只念后来写进去的话。没有成功的原因写在表里，取消以后不留着。 */}
      <div className="xsa-told"><Result said={!open && task.said?.good ? task.said : null} /></div>
    </Row>
  );
}

const Account = () => <input type="text" name="username" autoComplete="username" readOnly hidden value={usePlatformAccount().user?.username ?? ''} />;

function Secret({ label, hint, value, trouble, auto, busy, onChange }: { label: string; hint?: string; value: string; trouble: string; auto: string; busy: boolean; onChange: (value: string) => void }) {
  const zh = useZh();
  const [shown, setShown] = useState(false);
  return (
    <Field label={label} trouble={trouble} hint={hint}>
      {(control) => (
        <span className="xsw-password">
          <input {...control} className="xs-input" type={shown ? 'text' : 'password'} autoComplete={auto} maxLength={PASSWORD.most} readOnly={busy} value={value} onChange={(event) => onChange(event.target.value)} />
          <button type="button" aria-label={zh ? `${shown ? '隐藏' : '显示'}${label}` : `${shown ? 'Hide' : 'Show'} ${label.toLowerCase()}`} onClick={() => setShown(!shown)}>{shown ? (zh ? '隐藏' : 'Hide') : zh ? '显示' : 'Show'}</button>
        </span>
      )}
    </Field>
  );
}

/** 切换过去以后，整页会按那个账号重来。 */
function Others({ list, task }: { list: ReadonlyArray<{ id: string; username: string; displayName: string; avatarUrl?: string | null }>; task: Saving<unknown> }) {
  const zh = useZh();
  const id = useId();
  return (
    <ul className="xsa-people">
      {list.map((user, i) => (
        <li key={user.id} className="xsa-saved">
          <Avatar name={user.displayName || user.username} url={user.avatarUrl} size={44} />
          <strong id={`${id}-${i}`}>{user.displayName || user.username}</strong>
          <small>@{user.username}</small>
          <div className="xsw-acts">
            <Go id={user.id} describedby={`${id}-${i}`} />
            <TwoStep
              className="xs-btn xs-btn--quiet"
              label={zh ? '移除' : 'Remove'}
              sure={zh ? '确定移除？' : 'Remove it?'}
              describedby={`${id}-${i}`}
              busy={task.busy}
              onSure={() => void task.run(async () => {
                if ((await removeSavedPlatformAccount(user.id)) === false) throw new Told(zh ? '未能移除，请重试。' : 'Could not remove it. Please try again.');
              }, zh ? '这个浏览器不再保存此账号的登录。' : 'This browser no longer keeps that sign-in.').then(() => handFocus(mainSpot()))}
            />
          </div>
        </li>
      ))}
    </ul>
  );
}

function Go({ id, describedby }: { id: string; describedby: string }) {
  const zh = useZh();
  return <button type="button" className="xs-btn xs-btn--outline" aria-describedby={describedby} {...useOnce(() => void switchAccount(id))}>{zh ? '切换到此账号' : 'Switch to it'}</button>;
}
