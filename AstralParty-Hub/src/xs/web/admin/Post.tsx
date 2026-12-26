import { useId, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { submitAdminReview } from '../../../shared/platformAccountClient';
import { sanitizeWorkshopPlatforms, type WorkshopModItem, type WorkshopVersionEntry } from '../../../shared/workshopClient';
import type { DownloadFile } from '../downloads';
import { DownloadButton } from '../mod/DownloadButton';
import { placesOf } from '../mod/places';
import { sizeOf } from '../mod/when';
import { ModFace } from '../mods/Face';
import { paintOf, typeOf } from '../mods/types';
import { toWebMod } from '../mods/webMod';
import { useZh } from '../shell';
import { TwoStep } from '../TwoStep';
import { oncePerPress, pacer } from '../twice';
import { useDraft } from './desk';
import { Files, Stamp, State } from './parts';
import { filesOf, hasCode, installName, seenHash, settledItem, versionHasCode, versionsOf, waitingOf, type Action } from './rules';
import { useWork, type Settled } from './useWork';

const DONE: Readonly<Record<Action, readonly [zh: string, en: string]>> = {
  approve: ['已通过。', 'Approved.'],
  reject: ['已驳回。', 'Rejected.'],
  unpublish: ['已下架。', 'Taken down.'],
  restore: ['已恢复上架。', 'Restored.'],
  delete: ['已删除。', 'Deleted.'],
};
const NOTHING = { note: '' };

/** 核对用的下载：自己网站上的带着登录凭据去取，不计下载次数；放在别处的打开那个网址。 */
function Fetch({ url, file, name }: { url: string; file: Omit<DownloadFile, 'url' | 'device' | 'review'>; name: string }) {
  const zh = useZh();
  if (url.startsWith('/api/')) {
    return <DownloadButton file={{ ...file, url, device: 'pc', review: true }} className="xs-btn--outline" name={name} label={zh ? `下载${name}核对` : `Download ${name} to check it`}>{zh ? '下载核对' : 'Download'}</DownloadButton>;
  }
  return <a className="xs-btn xs-btn--outline" href={url} target="_blank" rel="noreferrer noopener" aria-label={zh ? `打开${name}的外部网址，在新标签页` : `Open the external link of ${name} in a new tab`}>{zh ? '打开外部网址' : 'Open the link'}</a>;
}

/** 一件投稿：是什么、里面有哪些文件、等着审核的新版本，最下面是说明和能做的事。 */
export function Post({ item, settledAt, onDone, onLost }: {
  item: WorkshopModItem;
  settledAt: Settled;
  onDone: (item: WorkshopModItem) => void;
  /** 服务器说这一件已经变了：重新读清单。 */
  onLost: (why: string) => void;
}) {
  const zh = useZh();
  const id = useId();
  const title = item.name;
  const { draft: { note }, write, clear } = useDraft(`post|${item.id}`, NOTHING);
  const field = useRef<HTMLTextAreaElement>(null);
  const head = useRef<HTMLHeadingElement>(null);
  const { busy, said, setSaid, settling, work } = useWork({ name: zh ? `“${title}”` : title, box: head, next: () => head.current, settledAt, onLost });
  const [tooSoon] = useState(pacer);
  const once = (job: () => void) => ({
    onKeyDown: oncePerPress,
    onClick: ({ timeStamp }: { timeStamp: number }) => {
      if (!tooSoon(timeStamp)) job();
    },
  });

  const mod = toWebMod(item, zh);
  const { status = 'approved' } = item;
  if (status === 'deleted') return <li className="xsg-gone"><h3 ref={head} tabIndex={-1}>{zh ? `“${title}”已删除。` : `${title} deleted.`}</h3></li>;

  const waiting = waitingOf(item);
  const more = Math.max(0, Number(item.pendingVersionCount ?? 0) - waiting.length);
  const type = typeOf(item.category);
  const places = placesOf(sanitizeWorkshopPlatforms(item.platforms), zh);
  const versions = versionsOf(item, zh);
  // 照原文写全：开头的原作者和许可证也是要核对的，介绍页那样省掉就看不到了。
  const text = (item.description ?? '').trim();

  const act = (action: Action, version?: WorkshopVersionEntry) => work(async () => {
    const text = note.trim();
    const answer = await submitAdminReview({ id: item.id, action, note: text, versionId: version?.id, expectedSha256: seenHash(action, version ?? item) });
    clear();
    onDone(settledItem(item, action, version?.id, answer, text));
    const done = DONE[action][zh ? 0 : 1];
    return version ? (zh ? `版本 ${version.version} ${done}` : `Version ${version.version}: ${done}`) : done;
  });

  /** 驳回和下架都要写原因，不然作者不知道该改什么。 */
  const explained = () => {
    if (settling()) return false;
    if (note.trim()) {
      setSaid(null);
      return true;
    }
    setSaid({ good: false, text: zh ? '请先写明原因，作者会看到这段说明。' : 'Write the reason first. The author will see it.' });
    field.current?.focus();
    return false;
  };

  return (
    <li>
      <article aria-labelledby={id}>
        <header>
          <span className="xsg-face" data-type={paintOf(mod.kind)}><ModFace mod={mod} /></span>
          <div>
            <h3 id={id} ref={head} tabIndex={-1} className="xs-serif"><Link to={mod.to}>{title}</Link></h3>
            <p className="xsg-tags">
              <State status={status} />
              {hasCode(item) && <span className="xs-tag">{zh ? '含代码' : 'Has code'}</span>}
              {waiting.length + more > 0 && status !== 'pending' && <span className="xsg-state" data-on>{zh ? `${waiting.length + more} 个新版本待审核` : `${waiting.length + more} new version${waiting.length + more === 1 ? '' : 's'}`}</span>}
            </p>
          </div>
          <div className="xsg-look">
            {item.downloadUrl && <Fetch url={item.downloadUrl} name={zh ? `“${title}”` : title} file={{ key: `admin|${item.id}`, modId: item.id, modName: title, to: mod.to, fileName: item.packageFile || `${item.slug || item.id}.zip`, bytes: item.sizeBytes }} />}
            <Link className="xs-btn xs-btn--outline" to={mod.to} aria-label={zh ? `打开“${title}”的介绍页` : `Open the page of ${title}`}>{zh ? '打开介绍页' : 'Open its page'}</Link>
          </div>
        </header>

        <p className="xsg-facts">
          <span>{zh ? '作者 ' : 'By '}{item.author}{item.authorUid ? (zh ? `（UID ${item.authorUid}）` : ` (UID ${item.authorUid})`) : ''}</span>
          <span>{type ? (zh ? type.zh : type.en) : item.categoryLabel}</span>
          <span>{installName(item.installKind, zh)}</span>
          {item.version && <span>{zh ? `版本 ${item.version}` : `Version ${item.version}`}</span>}
          {places && <span>{places}</span>}
          {versions && <span>{versions}</span>}
          {item.sizeBytes > 0 && <span>{sizeOf(item.sizeBytes)}</span>}
          {item.submittedAt && <span>{zh ? '提交于 ' : 'Sent '}<Stamp at={item.submittedAt} /></span>}
        </p>
        {text && <p className="xsg-prose">{text}</p>}
        {item.targetInfo && <p className="xsg-prose">{zh ? '替换的内容：' : 'Replaces: '}{item.targetInfo}</p>}
        <p className="xsg-facts">
          <span>{zh ? '编号 ' : 'ID '}<code>{item.id}</code></span>
          {item.sha256 && <span>SHA-256 <code title={item.sha256}>{item.sha256.slice(0, 16)}</code></span>}
        </p>
        {item.reviewNote && <p className="xsg-prose">{zh ? '上次的审核说明：' : 'Last review note: '}{item.reviewNote}</p>}

        <Files files={filesOf(item)} name={title} />

        {waiting.length > 0 && (
          <ul className="xsg-versions" aria-label={zh ? '等待审核的新版本' : 'New versions waiting for review'}>
            {waiting.map((version) => {
              const name = zh ? `“${title}”的版本 ${version.version}` : `version ${version.version} of ${title}`;
              return (
                <li key={version.id}>
                  <div>
                    <h4>{zh ? `新版本 ${version.version}` : `New version ${version.version}`}{versionHasCode(version) && <span className="xs-tag">{zh ? '含代码' : 'Has code'}</span>}</h4>
                    <p className="xsg-facts">
                      <span>{version.fileName}</span>
                      <span>{sizeOf(version.sizeBytes)}</span>
                      <span>{placesOf(sanitizeWorkshopPlatforms(version.platforms), zh)}</span>
                      {version.sha256 && <span>SHA-256 <code title={version.sha256}>{version.sha256.slice(0, 16)}</code></span>}
                    </p>
                    <Files files={filesOf(version)} name={name} />
                  </div>
                  <div className="xsg-look">
                    {version.downloadUrl && <Fetch url={version.downloadUrl} name={name} file={{ key: `admin|${item.id}|${version.id}`, modId: item.id, modName: title, to: mod.to, fileName: version.fileName, versionId: version.id, bytes: version.sizeBytes }} />}
                    <button type="button" className="xs-btn xs-btn--primary" aria-disabled={busy || undefined} aria-label={zh ? `通过${name}` : `Approve ${name}`} {...once(() => void act('approve', version))}>{zh ? '通过这个版本' : 'Approve'}</button>
                    <TwoStep className="xs-btn xs-btn--outline" label={zh ? '驳回这个版本' : 'Reject'} sure={zh ? '确定驳回？' : 'Reject it?'} describedby={id} busy={busy} ready={explained} onSure={() => void act('reject', version)} />
                  </div>
                </li>
              );
            })}
          </ul>
        )}
        {more > 0 && <p className="xsg-prose">{zh ? `还有 ${more} 个新版本在等待审核，这里没有列出文件。请打开介绍页处理。` : `${more} more version${more === 1 ? ' is' : 's are'} waiting but not listed here. Handle ${more === 1 ? 'it' : 'them'} on the mod’s page.`}</p>}

        <div className="xsg-decide">
          <textarea ref={field} className="xs-input" rows={1} value={note} placeholder={zh ? '给作者的说明，驳回和下架时要写明原因' : 'Note for the author; required to reject or take down'} aria-label={zh ? `给“${title}”的作者的说明` : `Note for the author of ${title}`} onChange={(event) => write({ note: event.target.value })} />
          <div>
            {status !== 'approved' && <button type="button" className="xs-btn xs-btn--primary" aria-describedby={id} aria-disabled={busy || undefined} {...once(() => void act(status === 'unpublished' ? 'restore' : 'approve'))}>{status === 'unpublished' ? (zh ? '恢复上架' : 'Restore') : zh ? '通过并公开' : 'Approve'}</button>}
            {status === 'approved' && <TwoStep className="xs-btn xs-btn--outline" label={zh ? '下架' : 'Take down'} sure={zh ? '确定下架？' : 'Take it down?'} describedby={id} busy={busy} ready={explained} onSure={() => void act('unpublish')} />}
            {status !== 'rejected' && <TwoStep className="xs-btn xs-btn--outline" label={zh ? '驳回' : 'Reject'} sure={zh ? '确定驳回？' : 'Reject it?'} describedby={id} busy={busy} ready={explained} onSure={() => void act('reject')} />}
            <TwoStep className="xs-btn xs-btn--quiet" label={zh ? '删除' : 'Delete'} sure={zh ? '连同文件一起删除，不能恢复？' : 'Delete it and its files for good?'} describedby={id} busy={busy} onSure={() => void act('delete')} />
          </div>
        </div>
        <p className="xsg-said xsg-result" role="status">{busy ? (zh ? '正在处理…' : 'Working…') : said?.good ? said.text : ''}</p>
        {said && !said.good && <p className="xsw-error" role="alert">{said.text}</p>}
      </article>
    </li>
  );
}
