import { openPlatformAuthModal, usePlatformAccount } from '../../../shared/platformAccountClient';
import { Dialog } from '../Dialog';
import { Field, Result } from '../form/parts';
import { useZh } from '../shell';
import { LIMITS, WISH_CATEGORIES, WISH_PLATFORMS, wishCategoryName, wishPlatformName } from './facts';
import { useWriteWish, wishWords } from './useWriteWish';
import { hushWish, useWishSending } from './wishSending';

/** 写下一条 Mod 许愿。免登录也能许愿。 */
export function WriteWish({ onClose, onSent }: { onClose: () => void; onSent: () => void }) {
  const zh = useZh();
  const words = wishWords(zh);
  const { form, now, edit, troubles, guest, name, rename, busy, said, send } = useWriteWish();
  useWishSending(String(usePlatformAccount().user?.id ?? ''), ({ at }) => {
    if (at !== 'sent') return;
    hushWish();
    onSent();
  });
  const close = () => {
    hushWish();
    onClose();
  };

  return (
    <Dialog title={zh ? '写下你最想要的 Mod' : 'Wish for a mod'} busy={busy} wide onClose={close}>
      <form ref={form} className="xsf-form" onSubmit={send} noValidate>
        <div className="xsw-field">
          <span>{words.category}</span>
          <div className="xsws-cat-picks" role="group" aria-label={words.category}>
            {WISH_CATEGORIES.map((cat) => (
              <button
                key={cat}
                type="button"
                className="xsws-cat-pick"
                data-type={cat}
                aria-pressed={now.category === cat}
                onClick={() => !busy && edit({ category: cat })}
              >
                {wishCategoryName(cat, zh)}
              </button>
            ))}
          </div>
        </div>

        <div className="xsw-field">
          <span>{words.platform}</span>
          <div className="xsw-seg" role="group" aria-label={words.platform}>
            {WISH_PLATFORMS.map((plat) => (
              <button key={plat} type="button" aria-pressed={now.platform === plat} onClick={() => !busy && edit({ platform: plat })}>
                {wishPlatformName(plat, zh)}
              </button>
            ))}
          </div>
        </div>

        <Field label={words.title} text={now.title} most={LIMITS.title.most} trouble={troubles.title}>
          {(control) => (
            <input
              {...control}
              name="title"
              className="xs-input"
              value={now.title}
              readOnly={busy}
              placeholder={words.titleHint}
              onChange={(event) => edit({ title: event.target.value })}
            />
          )}
        </Field>

        <Field
          label={words.detail}
          text={now.detail}
          most={LIMITS.detail.most}
          trouble={troubles.detail}
          hint={words.detailNote}
        >
          {(control) => (
            <textarea
              {...control}
              name="detail"
              className="xs-input"
              rows={5}
              value={now.detail}
              readOnly={busy}
              onChange={(event) => edit({ detail: event.target.value })}
            />
          )}
        </Field>

        <div className="xsw-pair">
          <Field label={words.ref} text={now.referenceNote} most={LIMITS.ref.most} trouble={troubles.referenceNote}>
            {(control) => (
              <input
                {...control}
                name="referenceNote"
                className="xs-input"
                value={now.referenceNote}
                readOnly={busy}
                placeholder={words.refHint}
                onChange={(event) => edit({ referenceNote: event.target.value })}
              />
            )}
          </Field>
          {guest && (
            <Field
              label={words.name}
              hint={
                <button type="button" className="xs-link" onClick={() => openPlatformAuthModal('login')}>
                  {words.signIn}
                </button>
              }
            >
              {(control) => (
                <input
                  {...control}
                  name="guestName"
                  className="xs-input"
                  value={name}
                  maxLength={LIMITS.name.most}
                  readOnly={busy}
                  onChange={(event) => rename(event.target.value)}
                />
              )}
            </Field>
          )}
        </div>

        <div className="xsf-save">
          <button type="submit" className="xs-btn xs-btn--primary" aria-busy={busy || undefined} aria-disabled={busy || undefined}>
            {busy ? words.sending : words.send}
          </button>
          <Result said={said} />
        </div>
      </form>
    </Dialog>
  );
}
