import type { FeedbackSeed } from '../../../shared/feedbackLink';
import { openPlatformAuthModal, type PluginFeedbackItem } from '../../../shared/platformAccountClient';
import { Alike } from '../../feedback/Alike';
import { FB_KINDS, FB_PLATFORMS, fbKindName, fbPlatformName, LIMITS } from '../../feedback/facts';
import { targetOptions } from '../../feedback/targets';
import { useWriteFeedback } from '../../feedback/useWriteFeedback';
import { writeWords } from '../../feedback/writeWords';
import { Dialog } from '../Dialog';
import { Field, Result } from '../form/parts';
import { useCatalog } from '../mods/catalog';
import { Pick } from '../Pick';
import { useZh } from '../shell';

/** 写一条问题反馈，不登录也可以写。seed 是从启动器、游戏或模组介绍页带来的，先替人填上。 */
export function WriteFeedback({
  seed,
  onVoted,
  onClose,
}: {
  seed: FeedbackSeed;
  onVoted: (id: string, next: Partial<PluginFeedbackItem>) => void;
  onClose: () => void;
}) {
  const zh = useZh();
  const { items: mods } = useCatalog();
  const words = writeWords(zh);
  const { form, now, edit, selectTarget, known, troubles, asking, spell, guest, name, rename, busy, said, send } = useWriteFeedback({ seed, mods });

  return (
    <Dialog
      title={zh ? '写问题反馈' : 'Report an issue'}
      lead={words.lead}
      busy={busy}
      wide
      onClose={onClose}
    >
      <form ref={form} className="xsf-form" onSubmit={send} noValidate>
        <div className="xsw-field">
          <span>{words.kind}</span>
          <div className="xsw-seg" role="group" aria-label={words.kind}>
            {FB_KINDS.map((kind) => (
              <button key={kind} type="button" aria-pressed={now.kind === kind} onClick={() => !busy && edit({ kind })}>
                {fbKindName(kind, zh)}
              </button>
            ))}
          </div>
        </div>

        <div className="xsw-field">
          <span>{words.platform}</span>
          <div className="xsw-seg" role="group" aria-label={words.platform}>
            {FB_PLATFORMS.map((plat) => (
              <button key={plat} type="button" aria-pressed={now.platform === plat} onClick={() => !busy && edit({ platform: plat })}>
                {fbPlatformName(plat, zh)}
              </button>
            ))}
          </div>
        </div>

        <div className="xsw-pair">
          <div className="xsw-field">
            <span>{words.targetLabel}</span>
            <Pick boxed label={words.target} value={now.targetModId} onChange={selectTarget}>
              <option value="">{words.unsure}</option>
              {/* 从旧版本的启动器带来、清单里没有的，也要看得到填的是什么。 */}
              {!known && <option value={now.targetModId}>{now.targetModName}</option>}
              {targetOptions(mods, zh)}
            </Pick>
          </div>

          <Field
            label={words.version}
            text={now.appVersion}
            most={LIMITS.version.most}
            trouble={troubles.appVersion}
            hint={
              seed.version && now.appVersion === seed.version
                ? zh ? '已从启动器带入，可以修改。' : 'Filled in by the launcher. You can change it.'
                : zh ? '版本号在启动器“检查与反馈”页可以一键复制。' : 'Copy it in one click from “Checks & feedback” in the launcher.'
            }
          >
            {(control) => (
              <input
                {...control}
                name="appVersion"
                className="xs-input"
                value={now.appVersion}
                readOnly={busy}
                onChange={(event) => edit({ appVersion: event.target.value })}
              />
            )}
          </Field>
        </div>

        <div className="xsws-titled">
          <Field label={words.title} text={now.title} most={LIMITS.title.most} trouble={troubles.title}>
            {(control) => (
              <input
                {...control}
                name="title"
                className="xs-input"
                value={now.title}
                readOnly={busy}
                placeholder={words.titleHint}
                {...spell}
                onChange={(event) => edit({ title: event.target.value })}
              />
            )}
          </Field>
          <Alike title={asking} busy={busy} onVoted={onVoted} />
        </div>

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
          <Field
            label={words.contact}
            text={now.contact}
            most={LIMITS.contact.most}
            trouble={troubles.contact}
            hint={words.contactNote}
          >
            {(control) => (
              <input
                {...control}
                name="contact"
                className="xs-input"
                value={now.contact}
                readOnly={busy}
                onChange={(event) => edit({ contact: event.target.value })}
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
