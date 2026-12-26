import { useId, useMemo, useState } from 'react';
import { uploadWorkshopProjectVersion } from '../../../../shared/platformAccountClient';
import { MAX_WORKSHOP_UPLOAD_BYTES, type WorkshopModItem, type WorkshopVersionEntry } from '../../../../shared/workshopClient';
import { Mark } from '../../../launcher/Glyph';
import { useZh } from '../../shell';
import { dayOf, sizeOf } from '../when';
import { textTrouble } from '../../form/edits';
import { Field, PickArea, Rows, SaveRow } from '../../form/parts';
import { changedWords, readable } from '../../form/readable';
import { Part } from './Part';
import { archiveTrouble, nextVersion, platformWords, presetFor, PRESETS, versionRows, versionTrouble, waitingOf } from './rules';
import { useForm, useManage } from './useManage';

interface Draft {
  file: File | null;
  version: string;
  gameVersion: string;
  platforms: string;
  channel: string;
  title: string;
  notes: string;
}

function Uploaded({ entry }: { entry: WorkshopVersionEntry }) {
  const zh = useZh();
  const state = entry.reviewStatus === 'pending' ? (zh ? '正在等待审核' : 'Waiting for review') : entry.reviewStatus === 'rejected' ? (zh ? '没有通过审核' : 'Not approved') : '';
  const meta = [
    entry.channel === 'beta' ? (zh ? '测试版' : 'Beta') : entry.channel === 'optional' ? (zh ? '备选方案' : 'Optional') : '',
    platformWords(entry.platforms ?? [], zh),
    entry.gameVersion && (zh ? `适配游戏 ${entry.gameVersion}` : `game ${entry.gameVersion}`),
    dayOf(entry.publishedAt, zh),
    sizeOf(entry.sizeBytes),
    entry.downloads ? (zh ? `${entry.downloads.toLocaleString()} 次下载` : `${entry.downloads.toLocaleString()} downloads`) : '',
  ].filter(Boolean).join(zh ? '，' : ', ');
  return (
    <li>
      <p className="xsf-row-head">
        <strong>{entry.version}</strong>
        <span>{entry.title}</span>
        {state && <em className="xs-tag">{state}</em>}
      </p>
      <small>{meta}</small>
      {entry.reviewNote && <p>{zh ? '审核说明：' : 'Reviewer’s note: '}{entry.reviewNote}</p>}
    </li>
  );
}

/** 上传新版本，下面是传过的版本。服务器没有修改和删除旧版本的办法，所以不放按钮。 */
export function NewVersion() {
  const zh = useZh();
  const { item, admin } = useManage();
  // 有人把一个版本分成好几个文件传。刚传完一个，下一个多半还是同一个版本：版本号先不往上加，游戏版本和类型也照刚才的。
  const [last, setLast] = useState<Pick<Draft, 'version' | 'gameVersion' | 'channel'> | null>(null);
  const [wrong, setWrong] = useState('');
  const wrongId = useId();
  const base = useMemo<Draft>(
    () => ({ file: null, version: nextVersion(item), gameVersion: item.gameVersion ?? '', platforms: presetFor(item), channel: 'release', title: '', notes: '', ...last }),
    [item, last],
  );
  const { form, now, dirty, troubles, busy, said, set, undo, save } = useForm('version', base, (draft) => ({
    file: draft.file ? '' : zh ? '请选择要上传的文件。' : 'Choose a file to upload.',
    version: versionTrouble(draft.version, zh),
    gameVersion: textTrouble(draft.gameVersion, { least: 1, most: 24 }, zh),
    platforms: draft.platforms ? '' : zh ? '请选择适用平台。' : 'Choose where it works.',
  }));
  const rows = versionRows(item);
  const live = !item.status || item.status === 'approved';
  const badFile = wrong || troubles.file || '';

  const pick = ([file]: File[]) => {
    const trouble = archiveTrouble(file, zh);
    setWrong(trouble);
    set({ file: trouble ? null : file });
  };

  /** 是等审核还是已经发布，看服务器返回的，不按身份猜。 */
  const done = (version: string) => (next: WorkshopModItem) => {
    const mine = (next.versions ?? []).filter((entry) => entry.version === version);
    const waiting = mine.some((entry) => entry.reviewStatus === 'pending') || waitingOf(next) > waitingOf(item) || Boolean(next.status && next.status !== 'approved');
    if (waiting) return zh ? '已上传，正在等待审核。' : 'Uploaded. It is waiting for review.';
    return mine.length ? (zh ? '已上传，玩家现在就能下载。' : 'Uploaded. Players can download it now.') : zh ? '已上传。' : 'Uploaded.';
  };

  return (
    <Part
      id="version"
      title={zh ? '上传新版本' : 'Upload a new version'}
      lead={
        admin ? (zh ? '你是管理员，上传后直接发布。' : 'You are an admin: it is published as soon as it is uploaded.')
          : live ? (zh ? '上传后由管理员审核，通过之前玩家下载到的仍是现在的版本。' : 'An admin reviews it first. Until then players keep getting the current version.')
            : zh ? '上传后由管理员审核，通过以后其他人才能看到和下载。' : 'An admin reviews it first. Others can see and download it once it is approved.'
      }
    >
      <form
        ref={form}
        className="xsf-form"
        noValidate
        onSubmit={async (event) => {
          event.preventDefault();
          if (now.file && !busy && !(await readable(now.file))) {
            set({ file: null });
            setWrong(changedWords(zh));
            form.current?.querySelector<HTMLElement>('input[type="file"]')?.focus();
            return;
          }
          const version = now.version.trim();
          const sent = await save(
            event,
            (_, draft) => {
              if (!draft.file) throw new Error(zh ? '请选择要上传的文件。' : 'Choose a file to upload.');
              return uploadWorkshopProjectVersion(item.id, {
                version,
                gameVersion: draft.gameVersion,
                platforms: draft.platforms,
                channel: draft.channel,
                title: draft.title,
                // 没有写更新说明时，和旧页面一样写一句“发布 1.6.2”，免得传完了大文件才被退回来。
                notes: draft.notes.trim() || (zh ? `发布 ${version}` : `Release ${version}`),
                archiveFile: draft.file,
              });
            },
            done(version),
          );
          if (sent) setLast({ version, gameVersion: now.gameVersion.trim(), channel: now.channel });
        }}
      >
        <div className="xsw-field xsf-field">
          <span>{zh ? '模组文件' : 'Mod file'}</span>
          <PickArea accept=".xspkg,.zip,.apmm" disabled={busy} full={Boolean(now.file)} trouble={badFile && wrongId} onPick={pick}>
            {now.file ? (
              <>
                <strong>{now.file.name}</strong>
                <small>{sizeOf(now.file.size)}</small>
                <span className="xsf-again">{zh ? '重新选择' : 'Choose another'}</span>
              </>
            ) : (
              <>
                <Mark name="plus" />
                <strong>{zh ? '选择文件' : 'Choose a file'}<span className="xsf-drag">{zh ? '，或者拖到这里' : ' or drop it here'}</span></strong>
                <small>{zh ? `.zip、.xspkg 或 .apmm，最大 ${sizeOf(MAX_WORKSHOP_UPLOAD_BYTES)}` : `.zip, .xspkg or .apmm, up to ${sizeOf(MAX_WORKSHOP_UPLOAD_BYTES)}`}</small>
              </>
            )}
          </PickArea>
          {badFile && <small id={wrongId} className="xsf-bad" role="alert">{badFile}</small>}
        </div>

        <div className="xsw-pair">
          <Field
            label={zh ? '版本号' : 'Version'}
            trouble={troubles.version}
            hint={
              last ? (zh ? `还有 ${last.version} 的其他文件时，可以接着上传。` : `More files for ${last.version}? Upload them next.`)
                : zh ? `${item.version ? `现在的版本是 ${item.version}。` : ''}同一个版本分几个文件上传时，版本号填写一样的。` : `${item.version ? `The current version is ${item.version}. ` : ''}Use the same number for every file of one version.`
            }
          >
            {(control) => <input {...control} className="xs-input" autoComplete="off" spellCheck={false} value={now.version} onChange={(event) => set({ version: event.target.value })} />}
          </Field>
          <Field label={zh ? '游戏版本' : 'Game version'} trouble={troubles.gameVersion} hint={zh ? '这个文件适配的游戏版本。' : 'The game version this file is made for.'}>
            {(control) => <input {...control} className="xs-input" autoComplete="off" spellCheck={false} value={now.gameVersion} onChange={(event) => set({ gameVersion: event.target.value })} />}
          </Field>
        </div>

        <Field label={zh ? '适用平台' : 'Works on'} trouble={troubles.platforms}>
          {(control) => (
            <select {...control} className="xs-select" value={now.platforms} onChange={(event) => set({ platforms: event.target.value })}>
              {!now.platforms && <option value="">{zh ? '请选择' : 'Choose one'}</option>}
              {PRESETS.map((preset) => <option key={preset.value} value={preset.value}>{zh ? preset.zh : preset.en}</option>)}
            </select>
          )}
        </Field>

        <div className="xsw-pair">
          <Field label={zh ? '类型' : 'Type'}>
            {(control) => (
              <select {...control} className="xs-select" value={now.channel} onChange={(event) => set({ channel: event.target.value })}>
                <option value="release">{zh ? '正式版' : 'Release'}</option>
                <option value="beta">{zh ? '测试版' : 'Beta'}</option>
                <option value="optional">{zh ? '备选方案，玩家可以不装' : 'Optional, players may skip it'}</option>
              </select>
            )}
          </Field>
          <Field label={zh ? '标题（选填）' : 'Title (optional)'} hint={zh ? '用来区分同一个版本的几个文件，例如“完整版”“仅立绘版”。区分用的字不要写在括号里。' : 'Tells apart the files of one version, for example “Full” and “Art only”. Do not put those words in brackets.'}>
            {(control) => <input {...control} className="xs-input" autoComplete="off" value={now.title} onChange={(event) => set({ title: event.target.value })} />}
          </Field>
        </div>
        <Field label={zh ? '更新说明（选填）' : 'What changed (optional)'} hint={zh ? '玩家在“下载文件”里点开这个文件时可以看到。' : 'Players see it when they open this file under Files.'}>
          {(control) => <textarea {...control} className="xs-input" rows={3} value={now.notes} onChange={(event) => set({ notes: event.target.value })} />}
        </Field>

        <SaveRow label={zh ? '上传这个版本' : 'Upload this version'} busyLabel={zh ? '正在上传…' : 'Uploading…'} dirty={dirty} busy={busy} said={said} onUndo={() => { undo(); setWrong(''); }}>
          {busy && <p className="xsf-said">{zh ? '文件较大时需要几分钟，请不要关闭网页。' : 'Large files take a few minutes. Keep this page open.'}</p>}
        </SaveRow>
      </form>

      <h3>{zh ? '上传过的版本' : 'Uploaded versions'}</h3>
      {rows.length > 0 ? (
        <>
          <Rows list={rows} more={zh ? `显示全部 ${rows.length} 个` : `Show all ${rows.length}`}>
            {(entry, i) => <Uploaded key={entry.id ?? `${entry.version}-${i}`} entry={entry} />}
          </Rows>
          <p className="xsf-fine">{zh ? '上传过的版本不能在这里修改或删除。' : 'Uploaded versions cannot be edited or deleted here.'}</p>
        </>
      ) : (
        <p className="xsf-fine">{item.downloadUrl ? (zh ? '现在的文件是投稿时一起上传的。' : 'The current file came with the original submission.') : zh ? '尚未上传过文件。' : 'No files uploaded yet.'}</p>
      )}
    </Part>
  );
}
