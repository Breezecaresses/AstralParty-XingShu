import { useEffect, useRef, type ReactNode } from 'react';
import { useBlocker, type Location } from 'react-router-dom';
import { Dialog } from '../Dialog';
import { guard } from '../leaving';
import { useZh } from '../shell';

/** 是不是同一张表：换了网址后面的 source、pluginId，这一页会重新开始。 */
const sheetOf = ({ pathname, search }: Location) => {
  const params = new URLSearchParams(search);
  return [pathname, params.get('source'), params.get('pluginId')].join('\n');
};

/** 填了一半、正在上传的时候离开，先问一句。返回的是问的那个弹窗。正问着的时候没有投稿成功，弹窗收起来以后叫一次 onFail，把人带到要改的地方。 */
export function useLeave({ dirty, busy, sent, onFail }: { dirty: boolean; busy: boolean; sent: boolean; onFail: () => void }): ReactNode {
  const zh = useZh();
  const loose = dirty || busy;
  const blocker = useBlocker(({ currentLocation, nextLocation }) => loose && sheetOf(currentLocation) !== sheetOf(nextLocation));

  // 正问着的时候上传完了：投好了的就照刚才点的离开；没有成功的，人要留下来看是为什么。
  const during = useRef(false);
  const failed = useRef(false);
  useEffect(() => {
    if (blocker.state !== 'blocked') {
      during.current = false;
      if (!failed.current) return;
      failed.current = false;
      onFail();
    } else if (busy) during.current = true;
    else if (during.current) {
      during.current = false;
      if (sent) blocker.proceed();
      else {
        failed.current = true;
        blocker.reset();
      }
    }
  });

  useEffect(() => {
    guard('publish', dirty);
    return () => guard('publish', false);
  }, [dirty]);

  if (blocker.state !== 'blocked') return null;
  return (
    <Dialog
      title={busy ? (zh ? '正在上传，要离开这一页吗？' : 'Still uploading. Leave this page?') : zh ? '填写的内容还没有投稿，要离开吗？' : 'You have not sent this yet. Leave?'}
      lead={busy
        ? zh ? '上传会继续，请不要关闭网页。有没有成功，可以在“我的模组”里查看。' : 'The upload goes on as long as this tab stays open. You can check the result under “My mods”.'
        : zh ? '离开以后，填写的内容不会保留。' : 'What you filled in will be lost.'}
      onClose={() => blocker.reset()}
    >
      <div className="xsw-acts">
        <button type="button" className="xs-btn xs-btn--primary" onClick={() => blocker.reset()}>{busy ? (zh ? '留在这一页' : 'Stay') : zh ? '继续填写' : 'Keep editing'}</button>
        <button type="button" className="xs-btn xs-btn--outline" onClick={() => blocker.proceed()}>{zh ? '离开' : 'Leave'}</button>
      </div>
    </Dialog>
  );
}
