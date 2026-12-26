import { useMemo } from 'react';
import { Link } from 'react-router-dom';
import type { WorkshopModItem } from '../../../shared/workshopClient';
import { Clauses } from '../Clauses';
import { MINE } from '../mod/manage/rules';
import { toWebMod } from '../mods/webMod';
import { useZh } from '../shell';
import { Steps } from './Steps';

/** 投好了的一个。状态照服务器返回的写。 */
export interface Done {
  id: string;
  name: string;
  status: string;
  /** 只建了页面，文件还没有传。 */
  later: boolean;
  /** 谁能看到。含代码的在投稿时定不了，就是所有人。 */
  seen: 'public' | 'unlisted' | 'private';
  item: WorkshopModItem | null;
}

function wordsOf({ name, status, later, seen }: Done, zh: boolean): { lines: [string, string]; lead: string } {
  const live = status === 'approved';
  const hidden = seen === 'private';
  const linked = seen === 'unlisted';
  if (later) {
    return {
      lines: zh ? ['页面建好了，', '接下来传文件。'] : ['The page is there. ', 'Now add the file.'],
      lead: hidden ? (zh ? '现在只有你和管理员能看到。准备好以后，在管理页里改为所有人可见。' : 'Only you and the admins can see it for now. Change that on its manage page when you are ready.')
        : live ? (zh ? `${linked ? `有链接的人已经能打开“${name}”的页面` : `“${name}”的页面已经公开`}，上传第一个版本以后就能下载。` : `${linked ? `Anyone with the link can open the page of “${name}”.` : `The page of “${name}” is public.`} Players can download it once you upload the first version.`)
          : zh ? `审核通过以后，${linked ? '有链接的人' : '其他人'}才能看到“${name}”。` : `${linked ? 'People with the link' : 'Others'} will see “${name}” once it is approved.`,
    };
  }
  if (live) {
    return {
      lines: zh ? ['投稿成功，', '已经上架。'] : ['Sent, ', 'and already live.'],
      lead: hidden ? (zh ? '现在只有你和管理员能看到，可以在管理页里修改。' : 'Only you and the admins can see it for now. You can change that on its manage page.')
        : zh ? `${linked ? '有链接的人' : '玩家'}现在就能下载“${name}”。` : `${linked ? 'Anyone with the link' : 'Players'} can download “${name}” now.`,
    };
  }
  return {
    lines: zh ? ['投稿成功，', '正在等待审核。'] : ['Sent. ', 'It is in review now.'],
    lead: hidden ? (zh ? '通过以后仍然只有你和管理员能看到，可以在管理页里修改。' : 'Once approved, still only you and the admins can see it. You can change that on its manage page.')
      : zh ? `通过以后，${linked ? '有链接的人' : '其他人'}才能看到和下载“${name}”。审核进度可以在这一页查看。` : `${linked ? 'People with the link' : 'Others'} will see and download “${name}” once it is approved. Follow its review on this page.`,
  };
}

/** 投好了以后，左边换成这个。 */
export function Sent({ done, onAgain }: { done: Done; onAgain: () => void }) {
  const zh = useZh();
  const { lines, lead } = wordsOf(done, zh);
  const to = useMemo(() => done.item && toWebMod(done.item, zh).to, [done.item, zh]);
  return (
    <div className="xsp-sent">
      <h1 id="xsp-title" className="xs-serif" tabIndex={-1}>{lines.map((line) => <span key={line}>{line}</span>)}</h1>
      <p className="xsp-lead"><Clauses text={lead} /></p>
      {done.status !== 'approved' && <Steps stage="review" />}
      <div className="xsw-acts">
        {to && done.later && <Link className="xs-btn xs-btn--primary" to={`${to}?tab=settings#xsm-version`}>{zh ? '上传第一个版本' : 'Upload the first version'}</Link>}
        {to ? <Link className={`xs-btn ${done.later ? 'xs-btn--outline' : 'xs-btn--primary'}`} to={to}>{zh ? '查看页面' : 'View the page'}</Link>
          : <Link className="xs-btn xs-btn--primary" to={MINE}>{zh ? '查看我的模组' : 'See my mods'}</Link>}
        <button type="button" className="xs-btn xs-btn--outline" onClick={onAgain}>{zh ? '再投一个' : 'Send another'}</button>
      </div>
      <p className="xsp-fine">{zh ? `投稿编号 ${done.id}` : `Reference ${done.id}`}</p>
    </div>
  );
}
