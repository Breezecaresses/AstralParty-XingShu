import { useEffect, useState } from 'react';
import { useLocation } from 'react-router-dom';

const kept = new Map<string, unknown>();

/** 和 useState 一样，另外记在浏览器历史的这一条上：看完别处退回来，搜的字、展开的清单都还在，页面和离开时一样高。 */
export function useKept<T>(name: string, initial: T): [T, (value: T) => void] {
  const { key } = useLocation();
  const [value, setValue] = useState<T>(() => (kept.has(`${key}:${name}`) ? (kept.get(`${key}:${name}`) as T) : initial));
  useEffect(() => {
    kept.set(`${key}:${name}`, value);
  }, [key, name, value]);
  return [value, setValue];
}
