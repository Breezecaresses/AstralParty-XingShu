import { useRef, useState, type FormEvent } from 'react';
import { createBotFeedback, openPlatformAuthModal, usePlatformAccount } from '../../../../shared/platformAccountClient';
import { Dialog } from '../../Dialog';
import { Field, Result } from '../../form/parts';
import { useSaving } from '../../form/useSaving';
import { readNickname, saveNickname } from '../../guest';
import { useZh } from '../../shell';
import { EMPTY, KIND_IDS, kindName, LIMITS, NAME_MOST, troublesOf, type Draft } from './facts';

/** 写到一半的留着：关掉弹窗、去登录，回来都还在。关掉网页就没有了。 */
let draft: Draft = EMPTY;
/** 那一份是谁写的，没有登录时写的是空的。登录着写的只给他自己看：里面可能有联系方式。 */
let by = '';
/** 填过、还没有交出去的昵称。 */
let nick: string | null = null;

/** 写一条反馈。不登录也能写。 */
export function Write({ onClose, onSent }: { onClose: () => void; onSent: () => void }) {
  const zh = useZh();
  const { user, loaded } = usePlatformAccount();
  const who = String(user?.id ?? '');
  const [now, setNow] = useState(() => (!by || by === who ? draft : EMPTY));
  const [name, setName] = useState(() => nick ?? readNickname());
  /** 点过一次提交以后，才说哪里没有填对；改对了马上收起来。 */
  const [checked, setChecked] = useState(false);
  const form = useRef<HTMLFormElement>(null);
  const { busy, said, run } = useSaving();
  const troubles = checked ? troublesOf(now, zh) : {};
  const edit = (next: Partial<Draft>) => {
    draft = { ...now, ...next };
    by = who;
    setNow(draft);
  };

  const send = async (event: FormEvent) => {
    event.preventDefault();
    if (busy) return;
    setChecked(true);
    const first = Object.keys(troublesOf(now, zh))[0];
    if (first) {
      form.current?.querySelector<HTMLElement>(`[name="${first}"]`)?.focus();
      return;
    }
    if (!user) saveNickname(name.trim());
    const done = await run(() => createBotFeedback({
      kind: now.kind, title: now.title.trim(), commandRef: now.commandRef.trim(), detail: now.detail.trim(), contact: now.contact.trim(), guestName: user ? undefined : name.trim(),
    }), '');
    if (!done) return;
    draft = EMPTY;
    by = '';
    nick = null;
    onSent();
  };

  return (
    <Dialog title={zh ? '写一条反馈' : 'Write feedback'} busy={busy} wide onClose={onClose}>
      <form ref={form} className="xsf-form xsbt-write" onSubmit={(event) => void send(event)} noValidate>
        <div className="xsw-field">
          <span>{zh ? '是哪一种' : 'What is it about'}</span>
          <div className="xsw-seg" role="group" aria-label={zh ? '是哪一种' : 'What is it about'}>
            {KIND_IDS.map((kind) => <button key={kind} type="button" aria-pressed={now.kind === kind} onClick={() => !busy && edit({ kind })}>{kindName(kind, zh)}</button>)}
          </div>
        </div>
        <Field label={zh ? '一句话说明' : 'In one sentence'} text={now.title} most={LIMITS.title.most} trouble={troubles.title}>
          {(control) => <input {...control} name="title" className="xs-input" value={now.title} readOnly={busy} placeholder={zh ? '例如：群里发“趴手牌”，有时没有回应' : 'For example: 趴手牌 sometimes gets no reply in a group'} onChange={(event) => edit({ title: event.target.value })} />}
        </Field>
        <Field label={zh ? '详细经过' : 'What happened'} text={now.detail} most={LIMITS.detail.most} trouble={troubles.detail} hint={zh ? '写清楚在哪里发的、发了什么、它回了什么。所有人都看得到，不要写密码和验证码。' : 'Where you sent it, what you sent and what came back. Everyone can read this: leave out passwords and codes.'}>
          {(control) => <textarea {...control} name="detail" className="xs-input" rows={5} value={now.detail} readOnly={busy} onChange={(event) => edit({ detail: event.target.value })} />}
        </Field>
        <div className="xsw-pair">
          <Field label={zh ? '和哪条指令有关（可以不填）' : 'Which command (optional)'} text={now.commandRef} trouble={troubles.commandRef}>
            {(control) => <input {...control} name="commandRef" className="xs-input" value={now.commandRef} readOnly={busy} placeholder={zh ? '例如：趴手牌' : 'For example: 趴手牌'} onChange={(event) => edit({ commandRef: event.target.value })} />}
          </Field>
          <Field label={zh ? '联系方式（可以不填）' : 'How to reach you (optional)'} text={now.contact} trouble={troubles.contact} hint={zh ? 'QQ 或者 UID，只有管理员看得到。' : 'QQ or UID. Only admins see it.'}>
            {(control) => <input {...control} name="contact" className="xs-input" value={now.contact} readOnly={busy} onChange={(event) => edit({ contact: event.target.value })} />}
          </Field>
          {loaded && !user && (
            <Field label={zh ? '昵称（可以不填）' : 'Your name (optional)'} hint={<button type="button" className="xs-link" onClick={() => openPlatformAuthModal('login')}>{zh ? '登录后用自己的名字' : 'Sign in to use your own name'}</button>}>
              {(control) => <input {...control} name="guestName" className="xs-input" value={name} maxLength={NAME_MOST} readOnly={busy} onChange={(event) => { nick = event.target.value; setName(nick); }} />}
            </Field>
          )}
        </div>
        <div className="xsf-save xsbt-send">
          <button type="submit" className="xs-btn xs-btn--primary" aria-busy={busy || undefined} aria-disabled={busy || undefined}>{busy ? (zh ? '正在提交…' : 'Sending…') : zh ? '提交反馈' : 'Send'}</button>
          <Result said={said} />
        </div>
      </form>
    </Dialog>
  );
}
