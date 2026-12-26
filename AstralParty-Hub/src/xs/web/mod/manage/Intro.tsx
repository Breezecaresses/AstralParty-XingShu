import { useMemo, useState } from 'react';
import { updateWorkshopProject } from '../../../../shared/platformAccountClient';
import { useZh } from '../../shell';
import { Prose } from '../ProseView';
import { siteName, videoOf } from '../video';
import { textTrouble } from '../../form/edits';
import { Field, SaveRow } from '../../form/parts';
import { Part } from './Part';
import { tidyVideo, videoTrouble } from './rules';
import { useForm, useManage } from './useManage';

interface Draft {
  description: string;
  promoHeadline: string;
  longDescription: string;
  promoVideoUrl: string;
}

/** 介绍：一句话介绍、标语、正文和视频。 */
export function Intro() {
  const zh = useZh();
  const { item } = useManage();
  const [preview, setPreview] = useState(false);
  // 没有单独写过正文时，服务器上存的可能就是那句介绍。这时算没有写，免得同一段话存成两份。
  const echo = Boolean(item.longDescription?.trim()) && item.longDescription?.trim() === item.description?.trim();
  const base = useMemo<Draft>(() => ({
    description: item.description ?? '',
    promoHeadline: item.promoHeadline ?? '',
    longDescription: echo ? '' : (item.longDescription ?? ''),
    promoVideoUrl: item.promoVideoUrl ?? '',
  }), [echo, item]);
  const { form, now, dirty, troubles, busy, said, set, undo, save } = useForm('intro', base, (_, changes) => ({
    description: changes.description === undefined ? '' : textTrouble(changes.description, { least: 4, most: 240 }, zh),
    promoHeadline: changes.promoHeadline === undefined ? '' : textTrouble(changes.promoHeadline, { most: 90 }, zh),
    promoVideoUrl: changes.promoVideoUrl === undefined ? '' : videoTrouble(changes.promoVideoUrl, zh),
  }));
  const video = videoOf(tidyVideo(now.promoVideoUrl));
  const site = video && siteName(video.site, zh);

  return (
    <Part id="intro" title={zh ? '介绍' : 'Description'}>
      <form
        ref={form}
        className="xsf-form"
        noValidate
        onSubmit={(event) => void save(event, (sent) => updateWorkshopProject(item.id, {
          description: sent.description?.trim(),
          promoHeadline: sent.promoHeadline?.trim(),
          // 只改了那句介绍：存成正文的旧的那句也要去掉，不然它会变成“作者的介绍”。
          longDescription: sent.longDescription?.trim() ?? (echo && sent.description !== undefined ? '' : undefined),
          promoVideoUrl: sent.promoVideoUrl === undefined ? undefined : (videoOf(tidyVideo(sent.promoVideoUrl))?.open ?? ''),
        }), zh ? '已保存。' : 'Saved.')}
      >
        <Field label={zh ? '一句话介绍' : 'Short description'} text={now.description} most={240} trouble={troubles.description} hint={zh ? '显示在模组清单里和模组页开头。请写清楚安装以后有什么变化。' : 'Shown in mod lists and at the top of the mod page. Say what changes once it is installed.'}>
          {(control) => <textarea {...control} className="xs-input" rows={3} value={now.description} onChange={(event) => set({ description: event.target.value })} />}
        </Field>
        <Field label={zh ? '标语（选填）' : 'Tagline (optional)'} text={now.promoHeadline} most={90} trouble={troubles.promoHeadline} hint={zh ? '显示在模组页的“它做什么”里。' : 'Shown on the mod page under “What it does”.'}>
          {(control) => <input {...control} className="xs-input" autoComplete="off" value={now.promoHeadline} onChange={(event) => set({ promoHeadline: event.target.value })} />}
        </Field>

        <div className="xsm-write">
          <div className="xsw-seg" role="group" aria-label={zh ? '编辑正文或预览' : 'Write or preview'}>
            <button type="button" aria-pressed={!preview} onClick={() => setPreview(false)}>{zh ? '编辑' : 'Write'}</button>
            <button type="button" aria-pressed={preview} onClick={() => setPreview(true)}>{zh ? '预览' : 'Preview'}</button>
          </div>
          <Field label={zh ? '正文（选填）' : 'Full text (optional)'} hint={zh ? '可以使用 # 标题、- 列表、**加粗**、> 引用和 [文字](网址)。没有正文时，模组页不显示“作者的介绍”。' : 'You can use # headings, - lists, **bold**, > quotes and [text](address). Without it the mod page has no “From the author” part.'}>
            {(control) => (
              <>
                {/* 看预览时编辑框只是藏起来，光标位置和能撤销的步数都还在。 */}
                <div hidden={preview}><textarea {...control} className="xs-input" rows={12} value={now.longDescription} onChange={(event) => set({ longDescription: event.target.value })} /></div>
                {preview && <div className="xsm-preview">{now.longDescription.trim() ? <Prose text={now.longDescription} /> : <p>{zh ? '尚未填写正文。' : 'Nothing written yet.'}</p>}</div>}
              </>
            )}
          </Field>
        </div>

        <Field
          label={zh ? '视频链接（选填）' : 'Video link (optional)'}
          trouble={troubles.promoVideoUrl}
          hint={
            !video ? (zh ? 'B 站和 YouTube 的视频可以在模组页里直接播放。' : 'Bilibili and YouTube videos play right on the mod page.')
              : video.play ? (zh ? `这个视频来自 ${site}，可以在模组页里直接播放。` : `A ${site} video: it plays right on the mod page.`)
                : zh ? `这个网址（${site}）不能在模组页里播放，会显示为一个链接。` : `This address (${site}) cannot play on the mod page; it is shown as a link.`
          }
        >
          {(control) => <input {...control} className="xs-input" type="url" inputMode="url" autoComplete="off" value={now.promoVideoUrl} onChange={(event) => set({ promoVideoUrl: event.target.value })} />}
        </Field>

        <SaveRow label={zh ? '保存介绍' : 'Save the description'} dirty={dirty} busy={busy} said={said} onUndo={undo} />
      </form>
    </Part>
  );
}
