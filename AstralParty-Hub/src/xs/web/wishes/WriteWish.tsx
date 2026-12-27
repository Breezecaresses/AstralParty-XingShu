import { useRef, useState, type FormEvent } from 'react';
import { createModWish, openPlatformAuthModal, usePlatformAccount } from '../../../shared/platformAccountClient';
import { Dialog } from '../Dialog';
import { Field, Result } from '../form/parts';
import { useSaving } from '../form/useSaving';
import { readNickname, saveNickname } from '../guest';
import { useZh } from '../shell';
import {
  EMPTY_WISH,
  LIMITS,
  WISH_CATEGORIES,
  WISH_PLATFORMS,
  wishCategoryName,
  wishPlatformName,
  wishTroublesOf,
  type WishDraft,
} from './facts';

let draft: WishDraft = EMPTY_WISH;
let by = '';
let nick: string | null = null;

/** 写下一条 Mod 许愿。免登录也能许愿。 */
export function WriteWish({ onClose, onSent }: { onClose: () => void; onSent: () => void }) {
  const zh = useZh();
  const { user, loaded } = usePlatformAccount();
  const who = String(user?.id ?? '');
  const [now, setNow] = useState<WishDraft>(() => (!by || by === who ? draft : EMPTY_WISH));
  const [name, setName] = useState(() => nick ?? readNickname());
  const [checked, setChecked] = useState(false);
  const form = useRef<HTMLFormElement>(null);
  const { busy, said, run } = useSaving();
  const troubles = checked ? wishTroublesOf(now, zh) : {};

  const edit = (next: Partial<WishDraft>) => {
    draft = { ...now, ...next };
    by = who;
    setNow(draft);
  };

  const send = async (event: FormEvent) => {
    event.preventDefault();
    if (busy) return;
    setChecked(true);
    const first = Object.keys(wishTroublesOf(now, zh))[0];
    if (first) {
      form.current?.querySelector<HTMLElement>(`[name="${first}"]`)?.focus();
      return;
    }
    if (!user) saveNickname(name.trim());
    const done = await run(
      () =>
        createModWish({
          category: now.category,
          platform: now.platform,
          title: now.title.trim(),
          detail: now.detail.trim(),
          referenceNote: now.referenceNote.trim(),
          guestName: user ? undefined : name.trim(),
        }),
      '',
    );
    if (!done) return;
    draft = EMPTY_WISH;
    by = '';
    nick = null;
    onSent();
  };

  return (
    <Dialog title={zh ? '写下你最想要的 Mod' : 'Wish for a mod'} busy={busy} wide onClose={onClose}>
      <form ref={form} className="xsf-form" onSubmit={(event) => void send(event)} noValidate>
        <div className="xsw-field">
          <span>{zh ? '想要的类别' : 'Category'}</span>
          <div className="xsws-cat-picks" role="group" aria-label={zh ? '想要的类别' : 'Category'}>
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
          <span>{zh ? '希望支持哪一端' : 'Target platform'}</span>
          <div className="xsw-seg" role="group" aria-label={zh ? '希望支持哪一端' : 'Target platform'}>
            {WISH_PLATFORMS.map((plat) => (
              <button key={plat} type="button" aria-pressed={now.platform === plat} onClick={() => !busy && edit({ platform: plat })}>
                {wishPlatformName(plat, zh)}
              </button>
            ))}
          </div>
        </div>

        <Field label={zh ? '一句话说出最想要的 Mod' : 'What mod do you want most?'} text={now.title} most={LIMITS.title.most} trouble={troubles.title}>
          {(control) => (
            <input
              {...control}
              name="title"
              className="xs-input"
              value={now.title}
              readOnly={busy}
              placeholder={zh ? '例如：合作模式一键标点路线 / 某角色全套换肤' : 'For example: Co-op route ping overlay or character skin pack'}
              onChange={(event) => edit({ title: event.target.value })}
            />
          )}
        </Field>

        <Field
          label={zh ? '期望实现的效果与场景' : 'How should it work?'}
          text={now.detail}
          most={LIMITS.detail.most}
          trouble={troubles.detail}
          hint={zh ? '写清楚在局内或大厅里想要什么效果，方便作者评估实现难度。所有人都能看到并为你投票。' : 'Describe what you want it to do so creators can gauge scope. Everyone can read and vote on it.'}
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
          <Field label={zh ? '涉及角色或灵感参考（可选）' : 'Character or inspiration (optional)'} text={now.referenceNote} most={LIMITS.ref.most} trouble={troubles.referenceNote}>
            {(control) => (
              <input
                {...control}
                name="referenceNote"
                className="xs-input"
                value={now.referenceNote}
                readOnly={busy}
                placeholder={zh ? '例如：阿兰娜、类似手牌监视的浮窗风格' : 'e.g. Character name or reference style'}
                onChange={(event) => edit({ referenceNote: event.target.value })}
              />
            )}
          </Field>
          {loaded && !user && (
            <Field
              label={zh ? '昵称（可以不填）' : 'Your name (optional)'}
              hint={
                <button type="button" className="xs-link" onClick={() => openPlatformAuthModal('login')}>
                  {zh ? '登录后用自己的名字' : 'Sign in to use your own name'}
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
                  onChange={(event) => {
                    nick = event.target.value;
                    setName(nick);
                  }}
                />
              )}
            </Field>
          )}
        </div>

        <div className="xsf-save">
          <button type="submit" className="xs-btn xs-btn--primary" aria-busy={busy || undefined} aria-disabled={busy || undefined}>
            {busy ? (zh ? '正在许愿…' : 'Sending…') : zh ? '放进许愿台' : 'Post wish'}
          </button>
          <Result said={said} />
        </div>
      </form>
    </Dialog>
  );
}
