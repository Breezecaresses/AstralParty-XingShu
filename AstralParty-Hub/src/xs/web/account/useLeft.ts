import { useEffect, useState } from 'react';

const leftOf = (until: number) => Math.max(0, Math.ceil((until - Date.now()) / 1000));

/** 离 until 还有几秒，每秒变一次，到了就是 0。until 是时刻（毫秒），0 是不用等。 */
export function useLeft(until: number): number {
  const [left, setLeft] = useState(() => leftOf(until));
  useEffect(() => {
    const look = () => setLeft(leftOf(until));
    look();
    if (!leftOf(until)) return undefined;
    const timer = window.setInterval(() => {
      look();
      if (!leftOf(until)) window.clearInterval(timer);
    }, 1000);
    return () => window.clearInterval(timer);
  }, [until]);
  return left;
}
