import { useState } from 'react';
import { oncePerPress, pacer } from './twice';

/** 双击、按住回车都只算一下的按钮：<button {...useOnce(() => …)}>。 */
export function useOnce(job: () => void) {
  const [tooSoon] = useState(pacer);
  return {
    onKeyDown: oncePerPress,
    onClick: ({ timeStamp }: { timeStamp: number }) => {
      if (!tooSoon(timeStamp)) job();
    },
  };
}
