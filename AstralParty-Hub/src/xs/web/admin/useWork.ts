import { useRef, useState, type RefObject } from 'react';
import type { Said } from '../form/useSaving';
import { useHandOver } from '../focus';
import { useZh } from '../shell';
import { whyNot } from '../whyNot';
import { useDesk } from './desk';

/** 内容刚换过以后，这么久以内的点击不算：手底下的可能已经是另一件。 */
const SETTLING = 600;

/** 几件共用一个：什么时候刚处理完一件、什么时候刚换上新读到的清单。 */
export type Settled = RefObject<number>;

/**
 * 处理一件事：同一处同时只做一件，结果写在这一件上。
 * 请求还没有回来，人就换了筛选、换了一格：这一件已经不在画面上，结果写到右下角，成没成功都说。
 */
export function useWork({ name, box, next, settledAt, onLost }: {
  /** 说的是哪一件，写在右下角那句话前面。 */
  name: string;
  /** 这一件画在哪里。空的就是已经不在了。 */
  box: RefObject<HTMLElement | null>;
  /** 按过的按钮多半就没有了，做完以后焦点放到哪里。 */
  next: () => HTMLElement | null | undefined;
  settledAt: Settled;
  /** 服务器说这一件已经变了、没有了。 */
  onLost?: (why: string) => void;
}) {
  const zh = useZh();
  const { notify } = useDesk();
  const hand = useHandOver();
  const running = useRef(false);
  const [busy, setBusy] = useState(false);
  const [said, setSaid] = useState<Said | null>(null);
  const settling = () => performance.now() - settledAt.current <= SETTLING;
  const tellAway = (good: boolean, text: string) => notify(good, zh ? `${name}：${text}` : `${name}: ${text}`);

  /** job 做完以后给出要写的那一句。 */
  const work = async (job: () => Promise<string>) => {
    if (running.current || settling()) return;
    running.current = true;
    setBusy(true);
    setSaid(null);
    try {
      const text = await job();
      setSaid({ good: true, text });
      if (box.current) hand(next);
      else tellAway(true, text);
    } catch (reason) {
      const text = whyNot(reason, zh, zh ? '没有处理成功，请稍后重试。' : 'That did not work. Please try again later.', { keep: true });
      setSaid({ good: false, text });
      if (!box.current) tellAway(false, text);
      if ([404, 409].includes(Number((reason as { status?: number }).status))) onLost?.(text);
    } finally {
      settledAt.current = performance.now();
      running.current = false;
      setBusy(false);
    }
  };
  return { busy, said, setSaid, settling, work };
}
