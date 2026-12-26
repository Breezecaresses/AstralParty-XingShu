import { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { submitAdminReview } from '../../../shared/platformAccountClient';
import { sanitizeWorkshopPlatforms, type WorkshopModItem, type WorkshopVersionEntry } from '../../../shared/workshopClient';
import { Mark } from '../../launcher/Glyph';
import { catalogChanged } from '../mods/catalog';
import type { WebMod } from '../mods/webMod';
import { useZh } from '../shell';
import { TwoStep } from '../TwoStep';
import { oncePerPress, pacer } from '../twice';
import { whyNot } from '../whyNot';
import { DownloadButton, DownloadSaid, keyOf, toFile } from './DownloadButton';
import { awayOf, inHouse } from './packages';
import { placesOf } from './places';
import type { Patch } from './useModDetail';
import { sizeOf } from './when';

const DONE = {
  approve: ['已通过。', ' approved.'],
  reject: ['已驳回。', ' rejected.'],
  unpublish: ['已下架。', ' taken down.'],
  restore: ['已恢复上架。', ' restored.'],
} as const;

type Action = keyof typeof DONE;

/** 刚处理完一个，下面的一行会移上来：这么久以内的点击不算，免得点到还没有看过的那一个。 */
const SETTLING = 600;

/** 等着审核的一个文件：是哪个版本、给谁用、多大，里面有没有代码。 */
function Waiting({ version, admin }: { version: WorkshopVersionEntry; admin: boolean }) {
  const zh = useZh();
  const kind = version.channel === 'beta' ? (zh ? '测试版' : 'beta') : version.channel === 'optional' ? (zh ? '备选方案' : 'optional') : zh ? '正式版' : 'release';
  const code = version.containsCode || Boolean(version.dllFiles?.length);
  const odd = version.archiveFiles?.some((file) => file.suspiciousPe);
  return (
    <div>
      <p>{version.title || version.fileName}</p>
      <p>{[version.version, kind, placesOf(sanitizeWorkshopPlatforms(version.platforms), zh), sizeOf(version.sizeBytes)].filter(Boolean).join(zh ? '，' : ', ')}</p>
      {(code || odd) && (
        <p>
          <strong>
            {odd ? (zh ? '里面有伪装成其他文件的程序。' : 'It hides a program behind another file type. ') : zh ? '这个文件包含代码。' : 'It contains code. '}
            {admin ? (zh ? '请先在审核队列里核对文件清单。' : 'Check the file list in the review queue first.') : zh ? '会由管理员人工检查。' : 'An admin will check it by hand.'}
          </strong>
        </p>
      )}
    </div>
  );
}

/** 还没有上架的、有新版本等着审的：作者看得到现在是什么情况，管理员在这里处理。 */
export function Review({ item, mod, owner, admin, patch, remember, reload }: {
  item: WorkshopModItem;
  mod: WebMod;
  owner: boolean;
  admin: boolean;
  patch: Patch;
  remember: (item: WorkshopModItem) => void;
  reload: () => void;
}) {
  const zh = useZh();
  const [note, setNote] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [done, setDone] = useState('');
  const field = useRef<HTMLTextAreaElement>(null);
  const head = useRef<HTMLHeadingElement>(null);
  /** “通过”点一下就生效，几行共用一个：双击的第二下不能算到下一个文件头上。 */
  const [tooSoon] = useState(pacer);
  const settledAt = useRef(-Infinity);
  const once = (job: () => void) => ({
    onKeyDown: oncePerPress,
    onClick: ({ timeStamp }: { timeStamp: number }) => {
      if (!tooSoon(timeStamp) && timeStamp - settledAt.current > SETTLING) job();
    },
  });

  // 处理完，刚才点的按钮多半就没有了：焦点放到标题上，不掉到网页最外面。
  useEffect(() => {
    if (done && (!document.activeElement || document.activeElement === document.body)) head.current?.focus({ preventScroll: true });
  }, [done, item]);

  const status = item.status || 'approved';
  const waiting = (item.versions ?? []).filter((version) => version.reviewStatus === 'pending' && version.id);
  const count = waiting.length || item.pendingVersionCount || 0;
  const settled = status === 'approved' && !count;
  if ((!owner && !admin) || (settled && !done)) return null;

  const act = async (action: Action, version?: WorkshopVersionEntry) => {
    if (busy) return;
    setBusy(true);
    setError('');
    setDone('');
    // 通过和恢复都带上看到的那份文件的校验值：审核中途换了文件，服务器会拒绝。
    const seen = action === 'approve' || action === 'restore' ? (version ?? item).sha256 : null;
    try {
      const result = await submitAdminReview({ id: item.id, action, note: note.trim(), versionId: version?.id, expectedSha256: seen || undefined });
      const what = version ? version.title || version.version : mod.title;
      setNote('');
      setDone(zh ? `“${what}”${DONE[action][0]}` : what + DONE[action][1]);
      if (result.item) remember(result.item);
      else reload();
      void catalogChanged(); // 首页的清单里也马上是新的
    } catch (reason) {
      setError(whyNot(reason, zh, zh ? '没有处理成功，请稍后重试。' : 'That did not work. Please try again later.', { keep: true }));
    } finally {
      settledAt.current = performance.now();
      setBusy(false);
    }
  };

  /** 驳回和下架都要写原因，不然作者不知道该改什么。 */
  const explained = () => {
    if (note.trim()) {
      setError('');
      return true;
    }
    setError(zh ? '请先写明原因，作者会看到这段说明。' : 'Write the reason first. The author will see it.');
    field.current?.focus();
    return false;
  };

  const [title, text] = settled ? [done, '']
    : status === 'pending' ? (zh ? ['正在等待审核。', '通过以后，其他人才能看到和下载。'] : ['Waiting for review.', 'Others will see it once it is approved.'])
      : status === 'rejected' ? (zh ? ['没有通过审核。', `${owner ? '' : '作者'}${item.reviewNote ? '按下面的说明改好以后' : '改好以后'}，上传新版本就会重新审核。`] : ['Not approved.', !owner ? 'It will be reviewed again once the author uploads a new version.' : item.reviewNote ? 'Fix the points below, then upload a new version.' : 'Upload a new version once it is fixed.'])
        : status === 'unpublished' ? (zh ? ['已经下架。', `现在只有${owner ? '你' : '作者'}和管理员看得到。`] : ['Taken down.', `Only ${owner ? 'you' : 'the author'} and the admins can see it.`])
          : zh ? [`有 ${count} 个新版本正在等待审核。`, '通过以后才会出现在“下载文件”里，现在的版本照常可以下载。'] : [`${count} new version${count === 1 ? ' is' : 's are'} waiting for review.`, 'The current version stays available meanwhile.'];

  return (
    <section className="xs-note xsd-review" aria-label={zh ? '审核情况' : 'Review'}>
      <h2 ref={head} className="xs-serif" tabIndex={-1}>{title}</h2>
      {text && <p>{text}</p>}
      {!settled && item.reviewNote && <p>{zh ? '审核说明：' : 'Reviewer’s note: '}{item.reviewNote}</p>}
      {admin && !settled && <textarea ref={field} className="xs-input" rows={2} value={note} placeholder={zh ? '给作者的说明，驳回和下架时要写明原因' : 'Note for the author; required to reject or take down'} aria-label={zh ? '审核说明' : 'Review note'} onChange={(event) => setNote(event.target.value)} />}
      {waiting.map((version) => {
        const name = version.title || version.version;
        const away = awayOf(version);
        return (
          <div key={version.id} className="xsd-review-row">
            <Waiting version={version} admin={admin} />
            {away && (
              <a className="xs-btn xs-btn--outline xs-btn--sm" href={away} target="_blank" rel="noreferrer nofollow ugc" aria-label={zh ? `前往“${name}”的下载页` : `Download page of “${name}”`}>
                {zh ? '前往下载页' : 'Download page'}<Mark name="out" />
              </a>
            )}
            {inHouse(version) && <DownloadButton file={toFile(mod, version, 'pc', patch)} className="xs-btn--outline xs-btn--sm" name={`“${name}”`} label={zh ? `下载查看“${name}”` : `Download “${name}” to check it`}>{zh ? '下载查看' : 'Download'}</DownloadButton>}
            {admin && (
              <>
                <button type="button" className="xs-btn xs-btn--primary xs-btn--sm" aria-disabled={busy || undefined} aria-label={zh ? `通过“${name}”` : `Approve “${name}”`} {...once(() => void act('approve', version))}>{zh ? '通过这个版本' : 'Approve'}</button>
                <TwoStep className="xs-btn xs-btn--outline xs-btn--sm" label={zh ? '驳回' : 'Reject'} sure={zh ? '确定驳回？' : 'Reject it?'} busy={busy} ready={explained} onSure={() => void act('reject', version)} />
              </>
            )}
          </div>
        );
      })}
      <DownloadSaid keys={waiting.map((version) => keyOf(mod, version))} />
      {admin && !settled && (
        <div className="xsw-acts">
          {status !== 'approved' && <button type="button" className="xs-btn xs-btn--primary" aria-disabled={busy || undefined} {...once(() => void act(status === 'unpublished' ? 'restore' : 'approve'))}>{status === 'unpublished' ? (zh ? '恢复上架' : 'Restore') : zh ? '审核通过' : 'Approve'}</button>}
          {status === 'pending' && <TwoStep className="xs-btn xs-btn--outline" label={zh ? '驳回' : 'Reject'} sure={zh ? '确定驳回？' : 'Reject it?'} busy={busy} ready={explained} onSure={() => void act('reject')} />}
          {status === 'approved' && !item.isSeed && <TwoStep className="xs-btn xs-btn--outline" label={zh ? '下架' : 'Take down'} sure={zh ? '确定下架？' : 'Take it down?'} busy={busy} ready={explained} onSure={() => void act('unpublish')} />}
          <Link className="xs-btn xs-btn--quiet" to="/admin?tab=queue">{zh ? '审核队列' : 'Review queue'}</Link>
        </div>
      )}
      <p role="status">{settled ? '' : done}</p>
      {error && <p className="xsw-error" role="alert">{error}</p>}
    </section>
  );
}
