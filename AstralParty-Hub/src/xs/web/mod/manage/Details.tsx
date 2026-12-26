import { useId, useMemo, useState } from 'react';
import { useHref } from 'react-router-dom';
import { LICENSE_PRESET_OPTIONS, resolveLicenseInfo } from '../../../../shared/licenseCatalog';
import { GAME_BIND_PLATFORMS, updateWorkshopProject } from '../../../../shared/platformAccountClient';
import { platformName } from '../../mods/platforms';
import { kindName } from '../../mods/webMod';
import { useZh } from '../../shell';
import { textTrouble } from '../../form/edits';
import { Field, SaveRow } from '../../form/parts';
import { Part } from './Part';
import { hasPlatform, licenseIn, linkTrouble, mostTags, privateName, slugTrouble, tagsText, tagsToSave, tagsTrouble, tidySlug, togglePlatform } from './rules';
import { useForm, useManage } from './useManage';

interface Draft {
  name: string;
  slug: string;
  category: string;
  visibility: string;
  gameVersion: string;
  platforms: string[];
  license: string;
  tags: string;
  targetInfo: string;
  externalUrl: string;
}

/** 下拉里“自己填写”那一项的值。 */
const OWN = 'own';

/** 有两种许可证存的就是中文，英文界面里写它的英文名。 */
const licenseName = (license: string, zh: boolean) => (!zh && /[\u4e00-\u9fff]/.test(license) ? resolveLicenseInfo(license).fullNameEn : license);

/** 资料：名字、网址、适用平台、许可证这些。只检查和发送改动过的几项，以前的数据不合规矩也不妨碍改别的。 */
export function Details() {
  const zh = useZh();
  const { item, mod, own: mine } = useManage();
  const [own, setOwn] = useState(false);
  const id = useId();
  const base = useMemo<Draft>(() => ({
    name: item.name,
    slug: item.slug ?? '',
    category: item.category,
    visibility: item.visibility || 'public',
    gameVersion: item.gameVersion ?? '',
    platforms: item.platforms ?? [],
    license: item.license?.trim() ?? '',
    tags: tagsText(item.tags ?? [], zh),
    targetInfo: item.targetInfo ?? '',
    externalUrl: item.externalUrl ?? '',
  }), [item, zh]);
  const { form, now, dirty, troubles, busy, said, set, undo, save } = useForm('details', base, (_, changes) => ({
    name: changes.name === undefined ? '' : textTrouble(changes.name, { least: 2, most: 60 }, zh),
    slug: changes.slug === undefined ? '' : slugTrouble(changes.slug, zh),
    gameVersion: changes.gameVersion === undefined ? '' : textTrouble(changes.gameVersion, { least: 1, most: 24 }, zh),
    platforms: changes.platforms && !changes.platforms.length ? (zh ? '请至少选择一个平台。' : 'Choose at least one.') : '',
    license: changes.license === undefined ? '' : textTrouble(changes.license, { least: 1, most: 32 }, zh),
    tags: changes.tags === undefined ? '' : tagsTrouble(changes.tags, item.tags ?? [], zh),
    targetInfo: changes.targetInfo === undefined ? '' : textTrouble(changes.targetInfo, { most: 160 }, zh),
    externalUrl: changes.externalUrl === undefined ? '' : linkTrouble(changes.externalUrl, zh),
  }));

  const preset = licenseIn(now.license, LICENSE_PRESET_OPTIONS);
  const custom = own || Boolean(now.license && !preset);
  const terms = now.license.trim() ? resolveLicenseInfo(now.license) : null;
  const slug = tidySlug(now.slug);
  const moved = slug !== base.slug && !slugTrouble(slug, zh);
  const address = window.location.host + useHref(`/mod/${encodeURIComponent((moved ? slug : base.slug) || item.id)}`);

  const kinds: Array<[string, string]> = [
    ['skin', kindName('skin', zh)],
    ['card', kindName('card', zh)],
    ['voice_vfx', kindName('voice', zh)],
    ['optimization', kindName('utility', zh)],
  ];
  // 服务器以后多了别的类别，这里不认识也原样留着。
  if (!kinds.some(([value]) => value === now.category)) kinds.push([now.category, item.categoryLabel || now.category]);

  return (
    <Part id="details" title={zh ? '资料' : 'Details'}>
      <form
        ref={form}
        className="xsf-form"
        noValidate
        onSubmit={(event) => void save(event, (sent) => updateWorkshopProject(item.id, {
          name: sent.name?.trim(),
          slug: sent.slug === undefined ? undefined : tidySlug(sent.slug),
          category: sent.category,
          visibility: sent.visibility,
          gameVersion: sent.gameVersion?.trim(),
          platforms: sent.platforms,
          license: sent.license?.trim(),
          tags: sent.tags === undefined ? undefined : tagsToSave(sent.tags, item.tags ?? []),
          targetInfo: sent.targetInfo?.trim(),
          externalUrl: sent.externalUrl?.trim(),
        }), zh ? '已保存。' : 'Saved.').then((next) => next && setOwn(false))}
      >
        <Field label={zh ? '名称' : 'Name'} text={now.name} most={60} trouble={troubles.name}>
          {(control) => <input {...control} className="xs-input" autoComplete="off" value={now.name} onChange={(event) => set({ name: event.target.value })} />}
        </Field>

        <div className="xsw-pair">
          <Field label={zh ? '类别' : 'Type'} hint={mod.official && (zh ? '官方模组在网页上按启动器里的分组显示。' : 'On the web, official mods are grouped as in the launcher.')}>
            {(control) => (
              <select {...control} className="xs-select" value={now.category} onChange={(event) => set({ category: event.target.value })}>
                {kinds.map(([value, label]) => <option key={value} value={value}>{label}</option>)}
              </select>
            )}
          </Field>
          <Field label={zh ? '游戏版本' : 'Game version'} trouble={troubles.gameVersion}>
            {(control) => <input {...control} className="xs-input" autoComplete="off" spellCheck={false} value={now.gameVersion} onChange={(event) => set({ gameVersion: event.target.value })} />}
          </Field>
        </div>

        {!item.isSeed && (
          <>
            <Field label={zh ? '谁能看到' : 'Who can see it'}>
              {(control) => (
                <select {...control} className="xs-select" value={now.visibility} onChange={(event) => set({ visibility: event.target.value })}>
                  <option value="public">{zh ? '所有人，显示在首页和搜索里' : 'Everyone; listed on the home page and in search'}</option>
                  <option value="unlisted">{zh ? '有链接的人，不显示在首页和搜索里' : 'Anyone with the link; not listed'}</option>
                  <option value="private">{privateName(mine, zh)}</option>
                </select>
              )}
            </Field>
            <Field
              label={zh ? '网址名' : 'Address'}
              trouble={troubles.slug}
              hint={
                <>
                  {zh ? `${moved ? '保存以后，' : ''}模组页的网址是 ` : `The page ${moved ? 'will be' : 'is'} at `}
                  <span className="xsm-url">{address}</span>
                  {moved && (zh ? '。以前发出去的链接可能无法打开。' : '. Links you shared before may stop working.')}
                </>
              }
            >
              {(control) => <input {...control} className="xs-input" autoComplete="off" autoCapitalize="none" spellCheck={false} value={now.slug} onChange={(event) => set({ slug: event.target.value })} />}
            </Field>
          </>
        )}

        <div className="xsw-field xsf-field" role="group" aria-labelledby={`${id}-on`} aria-describedby={`${id}-on-hint`}>
          <span id={`${id}-on`}>{zh ? '适用平台' : 'Works on'}</span>
          <div className="xsm-checks">
            {GAME_BIND_PLATFORMS.map((platform, i) => (
              <label key={platform.id} className="xsw-check">
                <input
                  type="checkbox"
                  checked={hasPlatform(now.platforms, platform.id)}
                  aria-invalid={(troubles.platforms && !i) || undefined}
                  aria-describedby={troubles.platforms ? `${id}-on-bad` : undefined}
                  onChange={() => set({ platforms: togglePlatform(now.platforms, platform.id, base.platforms) })}
                />
                {platformName(platform, zh)}
              </label>
            ))}
          </div>
          {troubles.platforms && <small id={`${id}-on-bad`} className="xsf-bad" role="alert">{troubles.platforms}</small>}
          <small id={`${id}-on-hint`}>{zh ? '显示在模组页的“平台”一项里。每个文件适用哪些平台，在上传时另外选择。' : 'Shown under “Works on”. The platforms of each file are chosen when you upload it.'}</small>
        </div>

        <Field
          label={zh ? '许可证' : 'License'}
          trouble={custom ? '' : troubles.license}
          hint={custom ? '' : terms ? (zh ? terms.summaryZh : terms.summaryEn) : zh ? '尚未选择，模组页会显示“未写明”。' : 'Not chosen yet. The mod page says “Not specified”.'}
        >
          {(control) => (
            <select
              {...control}
              className="xs-select"
              value={custom ? OWN : preset}
              onChange={(event) => {
                const { value } = event.target;
                setOwn(value === OWN);
                // 换成自己填写时，原来就是自己写的那段拿回来接着改。
                set({ license: value !== OWN ? value : licenseIn(base.license, LICENSE_PRESET_OPTIONS) ? '' : base.license });
              }}
            >
              {!base.license && <option value="">{zh ? '尚未选择' : 'Not chosen'}</option>}
              {LICENSE_PRESET_OPTIONS.map((one) => <option key={one} value={one}>{licenseName(one, zh)}</option>)}
              <option value={OWN}>{zh ? '自己填写' : 'Write your own'}</option>
            </select>
          )}
        </Field>
        {custom && (
          <Field label={zh ? '许可证的内容' : 'Your license'} text={now.license} most={32} trouble={troubles.license} hint={zh ? '用一句话写明别人可以怎么使用，例如“仅供个人使用，请勿转载”。' : 'Say how others may use it, for example “Personal use only”.'}>
            {(control) => <input {...control} className="xs-input" autoComplete="off" value={now.license} onChange={(event) => { setOwn(true); set({ license: event.target.value }); }} />}
          </Field>
        )}

        <Field label={zh ? '标签（选填）' : 'Tags (optional)'} trouble={troubles.tags} hint={zh ? `用逗号隔开，最多 ${mostTags(item.tags ?? [])} 个。` : `Separate them with commas, up to ${mostTags(item.tags ?? [])}.`}>
          {(control) => <input {...control} className="xs-input" autoComplete="off" value={now.tags} onChange={(event) => set({ tags: event.target.value })} />}
        </Field>
        <Field label={zh ? '修改了哪些资源（选填）' : 'What it changes in the game (optional)'} text={now.targetInfo} most={160} trouble={troubles.targetInfo} hint={zh ? '显示在模组页的“会修改”一项里。' : 'Shown under “Changes” on the mod page.'}>
          {(control) => <textarea {...control} className="xs-input" rows={2} value={now.targetInfo} onChange={(event) => set({ targetInfo: event.target.value })} />}
        </Field>
        {!item.isSeed && (
          <Field label={zh ? '外部链接（选填）' : 'External link (optional)'} trouble={troubles.externalUrl} hint={zh ? '以 https:// 开头，显示在模组页的“原帖”一项里。没有在这里上传文件时，玩家从这个网址下载。' : 'Starts with https://. Shown as “Original post”; players download from it when no file is uploaded here.'}>
            {(control) => <input {...control} className="xs-input" type="url" inputMode="url" autoComplete="off" value={now.externalUrl} onChange={(event) => set({ externalUrl: event.target.value })} />}
          </Field>
        )}
        {item.isSeed && <p className="xsf-fine">{zh ? '这是星枢内置的模组，网址名、谁能看到和外部链接不能更改。' : 'This mod is built into XingShu: its address, visibility and external link cannot be changed.'}</p>}

        <SaveRow label={zh ? '保存资料' : 'Save the details'} dirty={dirty} busy={busy} said={said} onUndo={() => { undo(); setOwn(false); }} />
      </form>
    </Part>
  );
}
