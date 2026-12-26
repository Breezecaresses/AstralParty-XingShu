import { createContext, useContext, useEffect, useState } from 'react';
import { useLocation } from 'react-router-dom';

/**
 * 打开后台的这一次记着的东西：每一格选的筛选、搜的字、翻到第几页，写到一半的说明和裁定。
 * 换一格、换筛选再回来都还在；看完介绍页退回来也还在。重新进来是新的一份。
 */
export interface Desk {
  memory: Map<string, unknown>;
  /** 处理的结果没有地方写：那一件已经不在画面上了，写到右下角。 */
  notify: (good: boolean, text: string) => void;
}

export const DeskContext = createContext<Desk>({ memory: new Map(), notify: () => {} });
export const useDesk = () => useContext(DeskContext);

const memories = new Map<string, Map<string, unknown>>();

/** 换了账号：上一个人搜过什么、写到一半的，全部忘掉。 */
export const forgetDesks = () => memories.clear();

export function useMemory(): Map<string, unknown> {
  const { key } = useLocation();
  const [memory] = useState(() => memories.get(key) ?? new Map<string, unknown>());
  useEffect(() => {
    memories.set(key, memory);
  }, [key, memory]);
  return memory;
}

/** 记在这一次打开的后台上。新的值可以照上一个算：两件事先后做完，各记各的，不互相盖掉。 */
export function useNoted<T>(name: string, initial: T): [T, (value: T | ((last: T) => T)) => void] {
  const { memory } = useDesk();
  const now = () => (memory.has(name) ? (memory.get(name) as T) : initial);
  const [value, setValue] = useState<T>(now);
  return [value, (to) => {
    const next = typeof to === 'function' ? (to as (last: T) => T)(now()) : to;
    memory.set(name, next);
    setValue(() => next);
  }];
}

/** 写到一半的一份表。改哪几项写哪几项；处理成功了用 clear 清掉。 */
export function useDraft<T extends object>(name: string, empty: T): { draft: T; write: (part: Partial<T>) => void; clear: () => void } {
  const { memory } = useDesk();
  const now = () => (memory.get(name) as T | undefined) ?? empty;
  const [draft, setDraft] = useState<T>(now);
  return {
    draft,
    write: (part) => {
      const next = { ...now(), ...part };
      memory.set(name, next);
      setDraft(next);
    },
    clear: () => {
      memory.delete(name);
      setDraft(empty);
    },
  };
}
