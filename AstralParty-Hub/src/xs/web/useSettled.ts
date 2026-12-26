import { useEffect, useState } from 'react';

/** 停下来一会儿才算数：正在打字的时候，读屏软件不会一直被打断。 */
export function useSettled(text: string): string {
  const [settled, setSettled] = useState('');
  useEffect(() => {
    const timer = window.setTimeout(() => setSettled(text), 500);
    return () => window.clearTimeout(timer);
  }, [text]);
  return settled;
}
