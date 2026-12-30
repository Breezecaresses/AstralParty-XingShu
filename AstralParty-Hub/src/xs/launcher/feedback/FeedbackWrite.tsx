import { useId, type ReactNode } from 'react';
import type { FeedbackSeed } from '../../../shared/feedbackLink';
import { openPlatformAuthModal, type PluginFeedbackItem } from '../../../shared/platformAccountClient';
import { Alike } from '../../feedback/Alike';
import { FB_KINDS, FB_PLATFORMS, fbKindName, fbPlatformName, LIMITS } from '../../feedback/facts';
import { targetOptions, type TargetMod } from '../../feedback/targets';
import { useWriteFeedback } from '../../feedback/useWriteFeedback';
import { writeWords } from '../../feedback/writeWords';
import { lengthOf } from '../../web/form/edits';
import { Choice, Swap } from '../controls';
import { Foot } from './Foot';

/** 要填的一项：名字、写了多少字、哪里没填对、说明。 */
export function Field({ label, text = '', most, trouble, note, children }: {
  label: string;
  text?: string;
  most?: number;
  trouble?: string;
  note?: ReactNode;
  children: (control: { id: string; 'aria-invalid': true | undefined; 'aria-describedby': string | undefined }) => ReactNode;
}) {
  const id = useId();
  const used = most ? lengthOf(text) : 0;
  const says = [trouble && `${id}-bad`, note && `${id}-note`].filter(Boolean).join(' ') || undefined;
  return (
    <div className="xs-fb-field">
      <span className="xs-fb-label">
        <label htmlFor={id}>{label}</label>
        {/* 快写满了才数，平时不占地方。 */}
        {most !== undefined && used > most * 0.9 && <span data-over={used > most || undefined}>{used}/{most}</span>}
      </span>
      {children({ id, 'aria-invalid': trouble ? true : undefined, 'aria-describedby': says })}
      {trouble && <small id={`${id}-bad`} className="xs-fb-bad" role="alert">{trouble}</small>}
      {note && <small id={`${id}-note`}>{note}</small>}
    </div>
  );
}

/** 写反馈这一步。先问出了什么问题，已经替人填好的放在后面。 */
export function FeedbackWrite({ seed, mods, zh, onVoted }: {
  seed: FeedbackSeed;
  mods: readonly TargetMod[];
  zh: boolean;
  onVoted: (id: string, next: Partial<PluginFeedbackItem>) => void;
}) {
  const words = writeWords(zh);
  const { form, now, edit, selectTarget, known, troubles, asking, spell, guest, name, rename, busy, said, send } = useWriteFeedback({ seed, mods });
  return (
    <form ref={form} className="xs-fb-step" onSubmit={send} noValidate>
      <div className="xs-fb-body xs-fb-form">
        <p className="xs-fb-lead">{words.lead}</p>

        <div className="xs-fb-field">
          <span className="xs-fb-label">{words.kind}</span>
          <Choice label={words.kind} value={now.kind} disabled={busy} options={FB_KINDS.map((kind) => [kind, fbKindName(kind, zh)])} onChange={(kind) => edit({ kind })} />
        </div>

        <Field label={words.targetLabel}>
          {(control) => (
            <select {...control} className="xs-select" value={now.targetModId} aria-disabled={busy || undefined} onChange={(event) => !busy && selectTarget(event.target.value)}>
              <option value="">{words.unsure}</option>
              {!known && <option value={now.targetModId}>{now.targetModName}</option>}
              {targetOptions(mods, zh)}
            </select>
          )}
        </Field>

        <div className="xsws-titled">
          <Field label={words.title} text={now.title} most={LIMITS.title.most} trouble={troubles.title}>
            {(control) => (
              <input {...control} {...spell} name="title" className="xs-input" value={now.title} readOnly={busy} placeholder={words.titleHint} onChange={(event) => edit({ title: event.target.value })} />
            )}
          </Field>
          <Alike title={asking} busy={busy} onVoted={onVoted} />
        </div>

        <Field label={words.detail} text={now.detail} most={LIMITS.detail.most} trouble={troubles.detail} note={words.detailNote}>
          {(control) => (
            <textarea {...control} name="detail" className="xs-input" rows={5} value={now.detail} readOnly={busy} onChange={(event) => edit({ detail: event.target.value })} />
          )}
        </Field>

        <div className="xs-fb-field">
          <span className="xs-fb-label">{words.platform}</span>
          <Choice label={words.platform} value={now.platform} disabled={busy} options={FB_PLATFORMS.map((platform) => [platform, fbPlatformName(platform, zh)])} onChange={(platform) => edit({ platform })} />
        </div>

        <Field
          label={words.version}
          text={now.appVersion}
          most={LIMITS.version.most}
          trouble={troubles.appVersion}
          note={seed.version && now.appVersion === seed.version ? (zh ? '已自动填好，可以修改。' : 'Filled in for you. You can change it.') : undefined}
        >
          {(control) => <input {...control} name="appVersion" className="xs-input" value={now.appVersion} readOnly={busy} onChange={(event) => edit({ appVersion: event.target.value })} />}
        </Field>

        <Field label={words.contact} text={now.contact} most={LIMITS.contact.most} trouble={troubles.contact} note={words.contactNote}>
          {(control) => <input {...control} name="contact" className="xs-input" value={now.contact} readOnly={busy} onChange={(event) => edit({ contact: event.target.value })} />}
        </Field>

        {guest && (
          <Field
            label={words.name}
            note={
              <button type="button" className="xs-link" onClick={() => openPlatformAuthModal('login')}>
                {words.signIn}
              </button>
            }
          >
            {(control) => <input {...control} name="guestName" className="xs-input" value={name} maxLength={LIMITS.name.most} readOnly={busy} onChange={(event) => rename(event.target.value)} />}
          </Field>
        )}
      </div>

      {said && !said.good && <p className="xs-fb-trouble" role="alert">{said.text}</p>}
      <Foot zh={zh}>
        <button type="submit" className="xs-btn xs-btn--primary" aria-busy={busy || undefined} aria-disabled={busy || undefined}>
          <Swap words={[words.send, words.sending]} now={busy ? words.sending : words.send} />
        </button>
      </Foot>
    </form>
  );
}
