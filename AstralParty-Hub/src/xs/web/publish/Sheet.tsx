import { useId } from 'react';
import { useHref } from 'react-router-dom';
import { SDK_CHANNELS } from '../../../pages/extensions/sdkSubmission';
import { GAME_BIND_PLATFORMS } from '../../../shared/platformAccountClient';
import { Mark } from '../../launcher/Glyph';
import { IMAGES } from '../form/edits';
import { Field, PickArea } from '../form/parts';
import { mostTags, privateName, tidySlug } from '../mod/manage/rules';
import { platformName } from '../mods/platforms';
import { TYPES } from '../mods/types';
import { useZh } from '../shell';
import { hasId, idFixed, isCode, NAME_LIMIT, spotName, TEXT_LIMIT, type Draft, type Sdk, type Spot } from './rules';

/** 要填写的几项。trouble 是这一格下面写的话，没有时是空的。 */
export function Sheet({ draft, sdk, trouble, set, more, onMore, picture }: {
  draft: Draft;
  sdk: Sdk;
  trouble: (spot: Spot) => string | undefined;
  set: (part: Partial<Draft>) => void;
  /** 选填的几项展开着没有。 */
  more: boolean;
  onMore: (open: boolean) => void;
  /** 选好的预览图。 */
  picture: string;
}) {
  const zh = useZh();
  const id = useId();
  const code = isCode(draft, sdk);
  const plugin = hasId(draft, sdk);
  const fixed = idFixed(draft);
  const address = window.location.host + useHref(`/mod/${encodeURIComponent(tidySlug(draft.slug))}`);
  const optional = (spot: Spot) => `${spotName(spot, zh).replace(/^./u, (first) => first.toUpperCase())}${zh ? '（选填）' : ' (optional)'}`;
  const coverBad = trouble('cover');

  return (
    <>
      <div className="xsp-grid">
        {draft.way === 'link' && (
          <div data-spot="link" className="xsp-wide">
            <Field label={zh ? '下载地址' : 'Download address'} trouble={trouble('link')} hint={zh ? 'GitHub 或网盘的地址，以 https:// 开头。' : 'An address on GitHub or a file host, starting with https://.'}>
              {(control) => <input {...control} className="xs-input" type="url" inputMode="url" autoComplete="off" placeholder="https://" value={draft.link} onChange={(event) => set({ link: event.target.value })} />}
            </Field>
          </div>
        )}
        <div data-spot="name">
          <Field label={zh ? '名称' : 'Name'} text={draft.name} most={NAME_LIMIT} trouble={trouble('name')}>
            {(control) => <input {...control} className="xs-input" autoComplete="off" value={draft.name} onChange={(event) => set({ name: event.target.value })} />}
          </Field>
        </div>
        <fieldset data-spot="type" className="xsw-field xsf-field xsp-types" aria-describedby={trouble('type') ? `${id}-type-bad` : undefined}>
          <legend>{zh ? '类型' : 'Type'}</legend>
          <div>
            {TYPES.map((type) => (
              <label key={type.id} data-on={draft.type === type.id || undefined}>
                <input type="radio" className="xs-sr" name={`${id}-type`} checked={draft.type === type.id} onChange={() => set({ type: type.id })} />
                <i data-type={type.id} />
                {zh ? type.zh : type.en}
              </label>
            ))}
          </div>
          {trouble('type') && <small id={`${id}-type-bad`} className="xsf-bad" role="alert">{trouble('type')}</small>}
        </fieldset>
        <div data-spot="text" className="xsp-wide">
          <Field
            label={zh ? '简介' : 'Description'}
            text={draft.text}
            most={TEXT_LIMIT}
            trouble={trouble('text')}
            hint={
              code
                ? zh ? '附上源代码地址，审核会更快。' : 'A link to the source code speeds up the review.'
                : zh ? '写清楚换了什么、怎么用。用了别人的素材，请注明来源和授权。' : 'Say what it changes and how to use it. Credit any assets by others and say how you may use them.'
            }
          >
            {(control) => <textarea {...control} className="xs-input" rows={3} value={draft.text} onChange={(event) => set({ text: event.target.value })} />}
          </Field>
        </div>
        <fieldset data-spot="platforms" className="xsw-field xsf-field xsp-wide xsp-platforms" aria-describedby={trouble('platforms') ? `${id}-on-bad` : undefined}>
          <legend>{zh ? '适用平台' : 'Platforms'}</legend>
          <div>
            {SDK_CHANNELS.map((channel) => {
              const platform = GAME_BIND_PLATFORMS.find((one) => one.id === channel);
              const on = draft.platforms.includes(channel);
              return platform && (
                <label key={channel} className="xsw-check">
                  <input type="checkbox" checked={on} onChange={() => set({ platforms: SDK_CHANNELS.filter((one) => (one === channel ? !on : draft.platforms.includes(one))) })} />
                  {platformName(platform, zh)}
                </label>
              );
            })}
          </div>
          {trouble('platforms') && <small id={`${id}-on-bad`} className="xsf-bad" role="alert">{trouble('platforms')}</small>}
          {code && <small>{zh ? '只勾选实际测试过的。' : 'Tick only the ones you have tested.'}</small>}
        </fieldset>
        <div className={code ? undefined : 'xsp-pair'}>
          {!code && (
            <div data-spot="version">
              <Field label={zh ? '版本号' : 'Version'} trouble={trouble('version')}>
                {(control) => <input {...control} className="xs-input" autoComplete="off" spellCheck={false} value={draft.version} onChange={(event) => set({ version: event.target.value })} />}
              </Field>
            </div>
          )}
          <div data-spot="game">
            <Field
              label={zh ? '游戏版本' : 'Game version'}
              trouble={trouble('game')}
              hint={draft.way === 'later' ? (zh ? '准备适配的游戏版本。' : 'The game version you are making it for.') : zh ? '实际测试过的游戏版本。' : 'The game version you tested it on.'}
            >
              {(control) => <input {...control} className="xs-input" autoComplete="off" spellCheck={false} placeholder={zh ? '例如 3.3.0' : 'For example 3.3.0'} value={draft.game} onChange={(event) => set({ game: event.target.value })} />}
            </Field>
          </div>
        </div>
        {plugin ? (
          <div data-spot="pluginId">
            <Field
              label={zh ? '插件 ID' : 'Plugin ID'}
              trouble={trouble('pluginId')}
              hint={fixed
                ? zh ? '写在 plugin.json 里。更新时请沿用同一个 ID，玩家的设置才会保留。' : 'Set in plugin.json. Keep the same ID in updates so that players keep their settings.'
                : zh ? '和 plugin.json 里写的一样，例如 org.me.mapnote。' : 'The same as in plugin.json, for example org.me.mapnote.'}
            >
              {(control) => <input {...control} className="xs-input" autoComplete="off" autoCapitalize="none" spellCheck={false} readOnly={fixed} value={draft.pluginId} onChange={(event) => set({ pluginId: event.target.value })} />}
            </Field>
          </div>
        ) : (
          <div data-spot="target">
            <Field label={optional('target')} trouble={trouble('target')} hint={zh ? '显示在模组页的“会修改”一项里。' : 'Shown under “Changes” on the mod page.'}>
              {(control) => <input {...control} className="xs-input" autoComplete="off" placeholder={zh ? '例如 12 张手牌' : 'For example 12 hand cards'} value={draft.target} onChange={(event) => set({ target: event.target.value })} />}
            </Field>
          </div>
        )}
      </div>

      <details className="xsp-more" open={more} onToggle={(event) => onMore(event.currentTarget.open)}>
        <summary>
          <Mark name="down" />
          <span>{zh ? '选填的几项' : 'Optional'}</span>
          <small>{code ? (zh ? '预览图、标签' : 'Preview picture, tags') : zh ? '预览图、标签、网址、谁能看到' : 'Preview picture, tags, address, who can see it'}</small>
        </summary>
        <div className="xsp-grid">
          <div data-spot="cover" className="xsw-field xsf-field">
            <span className="xsf-label">{zh ? '预览图' : 'Preview picture'}</span>
            <div className="xsp-cover">
              <PickArea className="xsf-drop" accept={IMAGES} full={Boolean(draft.cover)} trouble={coverBad && `${id}-cover-bad`} onPick={([cover]) => set({ cover })}>
                {picture ? <img src={picture} alt="" /> : <Mark name="plus" />}
                <span>
                  <strong>{draft.cover ? draft.cover.name : zh ? '选择图片' : 'Choose a picture'}</strong>
                  <small>{draft.cover ? (zh ? '重新选择' : 'Choose another') : zh ? 'PNG、JPG 或 WebP，最大 2 MB' : 'PNG, JPG or WebP, up to 2 MB'}</small>
                </span>
              </PickArea>
              {draft.cover && <button type="button" className="xs-btn xs-btn--quiet" onClick={(event) => { event.currentTarget.parentElement?.querySelector('input')?.focus(); set({ cover: null }); }}>{zh ? '去掉' : 'Remove'}</button>}
            </div>
            {coverBad && <small id={`${id}-cover-bad`} className="xsf-bad" role="alert">{coverBad}</small>}
          </div>
          <div data-spot="tags">
            <Field label={zh ? '标签' : 'Tags'} trouble={trouble('tags')} hint={zh ? `用逗号隔开，最多 ${mostTags([])} 个。` : `Separate them with commas, up to ${mostTags([])}.`}>
              {(control) => <input {...control} className="xs-input" autoComplete="off" value={draft.tags} onChange={(event) => set({ tags: event.target.value })} />}
            </Field>
          </div>
          {code ? (
            <p className="xsf-fine xsp-wide">{zh ? '页面网址和谁能看到，投稿以后可以在管理页修改。' : 'The page address and who can see it can be changed on its manage page afterwards.'}</p>
          ) : (
            <>
              <div data-spot="slug">
                <Field label={zh ? '网址名' : 'Address'} trouble={trouble('slug')} hint={<>{zh ? '模组页的网址是 ' : 'The page will be at '}<span className="xsp-url">{address}</span></>}>
                  {(control) => <input {...control} className="xs-input" autoComplete="off" autoCapitalize="none" spellCheck={false} value={draft.slug} onChange={(event) => set({ slug: event.target.value })} />}
                </Field>
              </div>
              <Field label={zh ? '谁能看到' : 'Who can see it'}>
                {(control) => (
                  <select {...control} className="xs-select" value={draft.visibility} onChange={(event) => set({ visibility: event.target.value as Draft['visibility'] })}>
                    <option value="public">{zh ? '所有人，显示在首页和搜索里' : 'Everyone; listed on the home page and in search'}</option>
                    <option value="unlisted">{zh ? '有链接的人，不显示在首页和搜索里' : 'Anyone with the link; not listed'}</option>
                    <option value="private">{privateName(true, zh)}</option>
                  </select>
                )}
              </Field>
            </>
          )}
        </div>
      </details>
    </>
  );
}
