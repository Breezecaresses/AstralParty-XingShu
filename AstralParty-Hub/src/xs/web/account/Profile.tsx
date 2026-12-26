import { useMemo, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { deletePlatformAvatar, updatePlatformProfile, uploadPlatformAvatar, type PlatformUser } from '../../../shared/platformAccountClient';
import { workshopAssetUrl } from '../../../shared/workshopClient';
import { initialOf } from '../Avatar';
import { IMAGES, pictureTrouble } from '../form/edits';
import { handFocus } from '../focus';
import { Field, PickArea, Result, SaveRow } from '../form/parts';
import { useEdits } from '../form/useEdits';
import { useSaving } from '../form/useSaving';
import { inTurn } from '../inTurn';
import { guarded } from '../leaving';
import { Cover } from '../mods/Face';
import { WIDE } from '../mods/Rows';
import { useZh } from '../shell';
import { TwoStep } from '../TwoStep';
import { useMedia } from '../useMedia';
import { Head } from './Head';
import { draftOf } from './draft';
import { BIO_LIMIT, NAME_LIMIT, profileTroubles, type ProfileForm } from './rules';

/** 填的资料和正在换的头像。由外面那一层留着：正在保存、没有成功的原因，去别的格子看一眼再回来都还在。 */
export function useProfile(user: PlatformUser) {
  const zh = useZh();
  const base = useMemo<ProfileForm>(
    () => ({ displayName: user.displayName || user.username, email: user.email ?? '', bio: user.bio ?? '' }),
    [user.bio, user.displayName, user.email, user.username],
  );
  const sheet = useEdits(base, (all) => profileTroubles(all, zh), useSaving(), draftOf(user.id));
  const photo = useSaving();

  // 换头像和保存资料，服务器都会送回一整份资料。同时做的话，后到的会把先存好的盖掉：排着做。
  const line = <T,>(job: () => Promise<T>) => guarded(() => inTurn(`profile:${user.id}`, job));

  // 和启动器一样每次写全四项，没有改过的也带上。
  const submit = (event: FormEvent) => void sheet.save(event, (_, all) => line(() => updatePlatformProfile({
    displayName: all.displayName.trim(),
    email: all.email.trim(),
    bio: all.bio.trim(),
    avatarColor: user.avatarColor,
  })), zh ? '资料已保存。' : 'Profile saved.');

  const choose = ([file]: File[]) => {
    if (photo.busy) return;
    // 大图由共用的上传代码先缩小再传，这里不限大小，只看是不是能用的图片。
    const trouble = pictureTrouble(file, Infinity, zh);
    if (trouble) photo.setSaid({ good: false, text: trouble });
    else void photo.run(() => line(() => uploadPlatformAvatar(file)), zh ? '头像已更换。' : 'Picture changed.');
  };
  const clear = () => void photo.run(() => line(deletePlatformAvatar), zh ? '头像已移除，现在显示名称的第一个字。' : 'Picture removed. The first letter of your name is shown instead.')
    .then(() => handFocus(document.querySelector<HTMLElement>('.xsa-photo input')));
  return { ...sheet, photo, submit, choose, clear };
}

/** 别人看得到的资料。左边填，右边就是别人看到的样子，跟着打的字变。 */
export function Profile({ user, sheet }: { user: PlatformUser; sheet: ReturnType<typeof useProfile> }) {
  const zh = useZh();
  const wide = useMedia(WIDE);
  const { form, now, dirty, troubles, busy, said, set, undo, submit, photo, choose, clear } = sheet;
  const name = now.displayName.trim() || user.username;
  const face = (
    <PickArea className="xsl-art xsa-photo" accept={IMAGES} disabled={photo.busy} onPick={choose}>
      {user.avatarUrl && <Cover key={user.avatarUrl} src={workshopAssetUrl(user.avatarUrl)} />}
      <span className="xs-glyph-char" aria-hidden="true">{initialOf(name)}</span>
      <span className="xsa-photo-act">{photo.busy ? (zh ? '正在更换…' : 'Changing…') : zh ? '更换头像' : 'Change picture'}</span>
    </PickArea>
  );
  const acts = (
    <>
      <div className="xsw-acts">
        <Link className="xs-btn xs-btn--outline" to={`/author/${encodeURIComponent(String(user.uid > 0 ? user.uid : user.username))}`}>{zh ? '我的作者主页' : 'My author page'}</Link>
        {user.avatarUrl && <TwoStep className="xs-btn xs-btn--quiet" label={zh ? '移除头像' : 'Remove picture'} sure={zh ? '恢复为名称的第一个字？' : 'Use the first letter?'} busy={photo.busy} onSure={clear} />}
      </div>
      <div className="xsa-told"><Result said={photo.said} /></div>
    </>
  );
  return (
    <>
      <div className="xsl-main">
        <div className={wide ? undefined : 'xsa-beside'}>
          <Head lines={[zh ? '别人会这样看到你。' : 'This is what others see.']}>
            <p className="xsa-lead">{zh ? '名称、头像和自我介绍写在你的作者主页上，评论时也会显示名称和头像。' : 'Your name, picture and introduction are on your author page. Comments show your name and picture.'}</p>
          </Head>
          {!wide && face}
        </div>
        {!wide && acts}
        <form ref={form} className="xsf-form xsa-form" noValidate onSubmit={submit}>
          <div className="xsw-pair">
            <Field label={zh ? '显示名称' : 'Display name'} text={now.displayName} most={NAME_LIMIT} trouble={troubles.displayName}>
              {(control) => <input {...control} className="xs-input" autoComplete="nickname" readOnly={busy} value={now.displayName} onChange={(event) => set({ displayName: event.target.value })} />}
            </Field>
            <Field label={zh ? '邮箱（选填）' : 'Email (optional)'} trouble={troubles.email} hint={zh ? '不会显示在作者主页上。' : 'Not shown on your author page.'}>
              {(control) => <input {...control} className="xs-input" type="email" autoComplete="email" readOnly={busy} value={now.email} onChange={(event) => set({ email: event.target.value })} />}
            </Field>
          </div>
          <Field label={zh ? '自我介绍（选填）' : 'About you (optional)'} text={now.bio} most={BIO_LIMIT} trouble={troubles.bio}>
            {(control) => <textarea {...control} className="xs-input" rows={4} readOnly={busy} value={now.bio} onChange={(event) => set({ bio: event.target.value })} />}
          </Field>
          <SaveRow label={zh ? '保存资料' : 'Save profile'} dirty={dirty} busy={busy} said={said} onUndo={undo} />
        </form>
      </div>
      {wide && (
        <aside className="xsl-side" aria-label={zh ? '别人看到的样子' : 'What others see'}>
          {face}
          <h3 className="xs-serif" aria-level={2}>{name}</h3>
          <div className="xsl-by"><span>@{user.username}</span>{user.uid > 0 && <span>#{user.uid}</span>}</div>
          {now.bio.trim() && <p>{now.bio.trim()}</p>}
          {acts}
        </aside>
      )}
    </>
  );
}
