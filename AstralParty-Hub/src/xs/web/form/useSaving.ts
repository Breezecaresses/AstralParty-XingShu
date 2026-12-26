import { useRef, useState } from 'react';
import { useZh } from '../shell';
import { whyNot } from '../whyNot';

/** 做完以后写在按钮旁边的话。 */
export interface Said {
  good: boolean;
  text: string;
}

export interface Saving<R> {
  busy: boolean;
  said: Said | null;
  setSaid: (said: Said | null) => void;
  /** 没有成功时返回 false，为什么写在 said 里。 */
  run: <X extends R>(job: () => Promise<X>, done: string | ((result: X) => string)) => Promise<X | false>;
  /** 又开始改了，“已保存”就不再写着；没有成功的原因留到下一次保存。 */
  hush: () => void;
}

/** 保存一次、上传一次、删除一次：忙不忙，结果写什么。同一处同时只做一件。 */
export function useSaving(): Saving<unknown> {
  const zh = useZh();
  const running = useRef(false);
  const [busy, setBusy] = useState(false);
  const [said, setSaid] = useState<Said | null>(null);
  return {
    busy,
    said,
    setSaid,
    run: async (job, done) => {
      if (running.current) return false;
      running.current = true;
      setBusy(true);
      setSaid(null);
      try {
        const result = await job();
        setSaid({ good: true, text: typeof done === 'string' ? done : done(result) });
        return result;
      } catch (reason) {
        setSaid({ good: false, text: whyNot(reason, zh, zh ? '没有成功，请稍后重试。' : 'That did not work. Please try again later.', { keep: true }) });
        return false;
      } finally {
        running.current = false;
        setBusy(false);
      }
    },
    hush: () => setSaid((last) => (last?.good ? null : last)),
  };
}
