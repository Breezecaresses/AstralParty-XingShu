import { useRef, useState } from 'react';
import { resetAdminUserPassword, type AdminUserEntry } from '../../../shared/platformAccountClient';
import { copyText } from '../copyText';
import { Dialog } from '../Dialog';
import { handFocus } from '../focus';
import { Field } from '../form/parts';
import { useSaving } from '../form/useSaving';
import { useZh } from '../shell';
import { useOnce } from '../useOnce';
import { countOf, LONGEST, NOTE, passwordTrouble, SHORTEST, strongPassword } from './rules';

/** 给一名用户换密码。换好以后新密码只在这个窗口里显示，关掉就看不到了。 */
export function Password({ user, onClose, onDone }: { user: AdminUserEntry; onClose: () => void; onDone: () => void }) {
  const zh = useZh();
  const name = user.displayName || user.username;
  const [password, setPassword] = useState('');
  const [note, setNote] = useState('');
  const [shown, setShown] = useState(true);
  const [trouble, setTrouble] = useState('');
  const [done, setDone] = useState<{ password: string; out: number } | null>(null);
  const [copied, setCopied] = useState('');
  const { busy, said, run } = useSaving();
  const field = useRef<HTMLInputElement>(null);
  const result = useRef<HTMLParagraphElement>(null);

  const submit = useOnce(async () => {
    if (busy) return;
    const why = passwordTrouble(password, zh);
    setTrouble(why);
    if (why) {
      field.current?.focus();
      return;
    }
    const answer = (await run(() => resetAdminUserPassword(user.id, password, note.trim()), '')) as { revokedSessions: number } | false;
    if (!answer) return;
    setDone({ password, out: answer.revokedSessions });
    onDone();
    setTimeout(() => handFocus(result.current));
  });
  const copy = useOnce(async () => {
    if (!done) return;
    setCopied((await copyText(done.password)) ? (zh ? '已复制。' : 'Copied.') : zh ? '没有复制成功，请选中密码后自己复制。' : 'Copying failed. Select the password and copy it yourself.');
  });

  if (done) {
    return (
      <Dialog title={zh ? '密码已经换好' : 'Password changed'} onClose={onClose}>
        <p ref={result} tabIndex={-1}>{zh ? `“${name}”（UID ${user.uid}）的新密码如下，只显示这一次。原来登录着的 ${countOf(done.out)} 处已经退出。` : `The new password of ${name} (UID ${user.uid}) is below and shown only once. ${countOf(done.out)} session${done.out === 1 ? '' : 's'} signed out.`}</p>
        <p className="xsg-new"><code>{done.password}</code></p>
        <div className="xsw-acts">
          <button type="button" className="xs-btn xs-btn--primary" {...copy}>{zh ? '复制新密码' : 'Copy password'}</button>
          <button type="button" className="xs-btn xs-btn--outline" onClick={onClose}>{zh ? '关闭' : 'Close'}</button>
        </div>
        <p className="xsf-said" role="status">{copied}</p>
      </Dialog>
    );
  }
  return (
    <Dialog
      title={zh ? `重置“${name}”的密码` : `Reset the password of ${name}`}
      lead={zh ? `UID ${user.uid}。保存以后立刻换成新密码，这个账号在所有设备上都会退出登录。新密码不会写进管理记录。` : `UID ${user.uid}. The new password takes effect at once and signs the account out everywhere. It is never written to the admin log.`}
      busy={busy}
      onClose={onClose}
    >
      <form className="xsf-form" onSubmit={(event) => event.preventDefault()}>
        <Field label={zh ? '新密码' : 'New password'} trouble={trouble} hint={zh ? `${SHORTEST} 到 ${LONGEST} 位。` : `${SHORTEST} to ${LONGEST} characters.`}>
          {(control) => (
            <span className="xsw-password">
              <input ref={field} className="xs-input" type={shown ? 'text' : 'password'} autoComplete="new-password" autoCapitalize="none" spellCheck={false} value={password} onChange={(event) => { setPassword(event.target.value); setTrouble(''); }} {...control} />
              <button type="button" aria-label={shown ? (zh ? '隐藏密码' : 'Hide password') : zh ? '显示密码' : 'Show password'} onClick={() => setShown(!shown)}>{shown ? (zh ? '隐藏' : 'Hide') : zh ? '显示' : 'Show'}</button>
            </span>
          )}
        </Field>
        <button type="button" className="xs-btn xs-btn--outline" onClick={() => { setPassword(strongPassword()); setShown(true); setTrouble(''); }}>{zh ? '随机生成强密码' : 'Make a strong one'}</button>
        <Field label={zh ? '备注（可选）' : 'Note (optional)'} hint={zh ? '写进管理记录，例如为什么要重置。' : 'Goes to the admin log, such as why it was reset.'}>
          {(control) => <input className="xs-input" value={note} maxLength={NOTE} onChange={(event) => setNote(event.target.value)} {...control} />}
        </Field>
        {said && !said.good && <p className="xsw-error" role="alert">{said.text}</p>}
        <button type="submit" className="xs-btn xs-btn--primary xsw-submit" aria-busy={busy || undefined} aria-disabled={busy || undefined} {...submit}>{busy ? (zh ? '正在重置…' : 'Resetting…') : zh ? '重置密码' : 'Reset password'}</button>
      </form>
    </Dialog>
  );
}
