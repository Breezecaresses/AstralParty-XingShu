import { useEffect, useRef, useState, type FormEvent } from 'react';
import { createPluginFeedback, openPlatformAuthModal, usePlatformAccount } from '../../../shared/platformAccountClient';
import { Dialog } from '../Dialog';
import { Field, Result } from '../form/parts';
import { useSaving } from '../form/useSaving';
import { readNickname, saveNickname } from '../guest';
import { useCatalog } from '../mods/catalog';
import { Pick } from '../Pick';
import { useZh } from '../shell';
import {
  EMPTY_FEEDBACK,
  FB_KINDS,
  FB_PLATFORMS,
  fbKindName,
  fbPlatformName,
  fbTroublesOf,
  LIMITS,
  SYSTEM_TARGETS,
  type FeedbackDraft,
} from './facts';

let draft: FeedbackDraft = EMPTY_FEEDBACK;
let by = '';
let nick: string | null = null;

/** 提交一条插件/启动器问题总反馈。免登录也可提交。 */
export function WriteFeedback({
  initialModId,
  initialModName,
  onClose,
  onSent,
}: {
  initialModId?: string;
  initialModName?: string;
  onClose: () => void;
  onSent: () => void;
}) {
  const zh = useZh();
  const { items: mods } = useCatalog();
  const { user, loaded } = usePlatformAccount();
  const who = String(user?.id ?? '');
  const [now, setNow] = useState<FeedbackDraft>(() => {
    const base = !by || by === who ? draft : EMPTY_FEEDBACK;
    if (initialModId && !base.targetModId) {
      const matched = mods.find((m) => m.id === initialModId || m.slug === initialModId);
      const sys = SYSTEM_TARGETS.find((s) => s.id === initialModId);
      return {
        ...base,
        targetModId: initialModId,
        targetModName: initialModName || matched?.name || (sys ? (zh ? sys.zh : sys.en) : initialModId),
      };
    }
    return base;
  });
  const [name, setName] = useState(() => nick ?? readNickname());
  const [checked, setChecked] = useState(false);
  const form = useRef<HTMLFormElement>(null);
  const { busy, said, run } = useSaving();
  const troubles = checked ? fbTroublesOf(now, zh) : {};

  // 冷启动深链带入 ?mod=xxx 时，工坊清单稍后到达则自动把原始 ID 解析为可读模组名。
  useEffect(() => {
    if (!now.targetModId || (now.targetModName && now.targetModName !== now.targetModId)) return;
    const found = mods.find((m) => m.id === now.targetModId || m.slug === now.targetModId);
    if (found?.name) {
      setNow((cur) => (cur.targetModId === now.targetModId ? { ...cur, targetModName: found.name } : cur));
    }
  }, [mods, now.targetModId, now.targetModName]);

  const edit = (next: Partial<FeedbackDraft>) => {
    draft = { ...now, ...next };
    by = who;
    setNow(draft);
  };

  const selectTarget = (val: string) => {
    if (!val) {
      edit({ targetModId: '', targetModName: '' });
      return;
    }
    const sys = SYSTEM_TARGETS.find((s) => s.id === val);
    if (sys) {
      edit({ targetModId: sys.id, targetModName: zh ? sys.zh : sys.en });
      return;
    }
    const found = mods.find((m) => m.id === val);
    edit({ targetModId: val, targetModName: found?.name ?? val });
  };

  const send = async (event: FormEvent) => {
    event.preventDefault();
    if (busy) return;
    setChecked(true);
    const first = Object.keys(fbTroublesOf(now, zh))[0];
    if (first) {
      form.current?.querySelector<HTMLElement>(`[name="${first}"]`)?.focus();
      return;
    }
    if (!user) saveNickname(name.trim());
    const done = await run(
      () =>
        createPluginFeedback({
          kind: now.kind,
          platform: now.platform,
          targetModId: now.targetModId.trim(),
          targetModName: now.targetModName.trim(),
          appVersion: now.appVersion.trim(),
          title: now.title.trim(),
          detail: now.detail.trim(),
          contact: now.contact.trim(),
          guestName: user ? undefined : name.trim(),
        }),
      '',
    );
    if (!done) return;
    draft = EMPTY_FEEDBACK;
    by = '';
    nick = null;
    onSent();
  };

  return (
    <Dialog title={zh ? '提交插件问题反馈' : 'Report a plugin issue'} busy={busy} wide onClose={onClose}>
      <form ref={form} className="xsf-form" onSubmit={(event) => void send(event)} noValidate>
        <div className="xsw-field">
          <span>{zh ? '问题类型' : 'Issue type'}</span>
          <div className="xsw-seg" role="group" aria-label={zh ? '问题类型' : 'Issue type'}>
            {FB_KINDS.map((kind) => (
              <button key={kind} type="button" aria-pressed={now.kind === kind} onClick={() => !busy && edit({ kind })}>
                {fbKindName(kind, zh)}
              </button>
            ))}
          </div>
        </div>

        <div className="xsw-field">
          <span>{zh ? '出现问题的端别' : 'Platform'}</span>
          <div className="xsw-seg" role="group" aria-label={zh ? '出现问题的端别' : 'Platform'}>
            {FB_PLATFORMS.map((plat) => (
              <button key={plat} type="button" aria-pressed={now.platform === plat} onClick={() => !busy && edit({ platform: plat })}>
                {fbPlatformName(plat, zh)}
              </button>
            ))}
          </div>
        </div>

        <div className="xsw-pair">
          <div className="xsw-field">
            <span>{zh ? '涉及哪个插件或客户端（可选）' : 'Plugin or app (optional)'}</span>
            <Pick boxed label={zh ? '涉及插件' : 'Target plugin'} value={now.targetModId} onChange={selectTarget}>
              <option value="">{zh ? '通用 / 不确定具体插件' : 'General / Not sure'}</option>
              <optgroup label={zh ? '星枢本体' : 'XingShu Core'}>
                {SYSTEM_TARGETS.map((s) => (
                  <option key={s.id} value={s.id}>
                    {zh ? s.zh : s.en}
                  </option>
                ))}
              </optgroup>
              {mods.length > 0 && (
                <optgroup label={zh ? '工坊模组与官方模块' : 'Workshop mods & modules'}>
                  {mods.map((m) => (
                    <option key={m.id} value={m.id}>
                      {m.name}
                    </option>
                  ))}
                </optgroup>
              )}
            </Pick>
          </div>

          <Field label={zh ? '版本号（可选）' : 'Version (optional)'} text={now.appVersion} most={LIMITS.version.most} trouble={troubles.appVersion}>
            {(control) => (
              <input
                {...control}
                name="appVersion"
                className="xs-input"
                value={now.appVersion}
                readOnly={busy}
                placeholder={zh ? '例如：v0.3.4 / r8.95 / TapTap 渠道' : 'e.g. v0.3.4 / r8.95 / Steam CN'}
                onChange={(event) => edit({ appVersion: event.target.value })}
              />
            )}
          </Field>
        </div>

        <Field label={zh ? '一句话说明遇到的问题' : 'Summary'} text={now.title} most={LIMITS.title.most} trouble={troubles.title}>
          {(control) => (
            <input
              {...control}
              name="title"
              className="xs-input"
              value={now.title}
              readOnly={busy}
              placeholder={zh ? '例如：手牌监视在 2K 窗口模式下边缘遮挡' : 'For example: Hand monitor overlaps HUD on 1440p'}
              onChange={(event) => edit({ title: event.target.value })}
            />
          )}
        </Field>

        <Field
          label={zh ? '复现经过与现象' : 'Steps & details'}
          text={now.detail}
          most={LIMITS.detail.most}
          trouble={troubles.detail}
          hint={zh ? '写清楚在哪个渠道/对局模式触发、做了什么操作以及实际表现。请勿填写密码或登录令牌。' : 'Share channel, mode, steps to reproduce, and what went wrong. Never include passwords or tokens.'}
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
            label={zh ? '联系方式（可选）' : 'Contact (optional)'}
            text={now.contact}
            most={LIMITS.contact.most}
            trouble={troubles.contact}
            hint={zh ? 'QQ 号或 UID，仅官方管理员可见。' : 'QQ or UID, visible to admins only.'}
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
            {busy ? (zh ? '正在提交…' : 'Sending…') : zh ? '提交问题反馈' : 'Submit report'}
          </button>
          <Result said={said} />
        </div>
      </form>
    </Dialog>
  );
}
