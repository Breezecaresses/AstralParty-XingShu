import { openPlatformAuthModal } from '../../../shared/platformAccountClient';
import { LIMITS, WISH_CATEGORIES, WISH_PLATFORMS, wishCategoryName, wishPlatformName } from '../../web/wishes/facts';
import { useWriteWish, wishWords } from '../../web/wishes/useWriteWish';
import { Choice, Swap } from '../controls';
import { Field } from './FeedbackWrite';
import { Foot } from './Foot';

/** 许愿这一步。 */
export function WishWrite({ zh }: { zh: boolean }) {
  const words = wishWords(zh);
  const { form, now, edit, troubles, guest, name, rename, busy, said, send } = useWriteWish();
  return (
    <form ref={form} className="xs-fb-step" onSubmit={send} noValidate>
      <div className="xs-fb-body xs-fb-form">
        <div className="xs-fb-field">
          <span className="xs-fb-label">{words.category}</span>
          <Choice label={words.category} value={now.category} disabled={busy} options={WISH_CATEGORIES.map((one) => [one, wishCategoryName(one, zh)])} onChange={(category) => edit({ category })} />
        </div>

        <Field label={words.title} text={now.title} most={LIMITS.title.most} trouble={troubles.title}>
          {(control) => (
            <input {...control} name="title" className="xs-input" value={now.title} readOnly={busy} placeholder={words.titleHint} onChange={(event) => edit({ title: event.target.value })} />
          )}
        </Field>

        <Field label={words.detail} text={now.detail} most={LIMITS.detail.most} trouble={troubles.detail} note={words.detailNote}>
          {(control) => (
            <textarea {...control} name="detail" className="xs-input" rows={5} value={now.detail} readOnly={busy} onChange={(event) => edit({ detail: event.target.value })} />
          )}
        </Field>

        <div className="xs-fb-field">
          <span className="xs-fb-label">{words.platform}</span>
          <Choice label={words.platform} value={now.platform} disabled={busy} options={WISH_PLATFORMS.map((one) => [one, wishPlatformName(one, zh)])} onChange={(platform) => edit({ platform })} />
        </div>

        <Field label={words.ref} text={now.referenceNote} most={LIMITS.ref.most} trouble={troubles.referenceNote}>
          {(control) => (
            <input {...control} name="referenceNote" className="xs-input" value={now.referenceNote} readOnly={busy} placeholder={words.refHint} onChange={(event) => edit({ referenceNote: event.target.value })} />
          )}
        </Field>

        {guest && (
          <Field
            label={words.name}
            note={<button type="button" className="xs-link" onClick={() => openPlatformAuthModal('login')}>{words.signIn}</button>}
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
