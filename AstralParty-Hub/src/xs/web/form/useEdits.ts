import { useEffect, useMemo, useRef, useState, type FormEvent, type RefObject } from 'react';
import { changesOf, settle } from './edits';
import type { Saving } from './useSaving';

/** 哪一项没有填对，为什么。 */
export type Troubles<T> = Partial<Record<keyof T, string>>;

/**
 * 一张表。只记改动过的几项，盖在 base（服务器的数据）上面：
 * 别处保存后带回新数据，没改过的项跟着变新，改过没保存的还在。
 * kept：写了没保存的放在这里，离开以后再回来还在。
 */
export function useEdits<T extends object, R>(base: T, check: (now: T, changes: Partial<T>) => Troubles<T>, task: Saving<R>, kept?: RefObject<Partial<T>>) {
  const form = useRef<HTMLFormElement>(null);
  const [edits, setEdits] = useState<Partial<T>>(() => kept?.current ?? {});
  /** 正在保存的那几项。 */
  const [sending, setSending] = useState<Partial<T> | null>(null);
  const [tries, setTries] = useState(0);
  const changes = useMemo(() => changesOf(base, edits), [base, edits]);
  const now = useMemo<T>(() => ({ ...base, ...changes }), [base, changes]);
  const dirty = Object.keys(changes).length > 0;

  useEffect(() => {
    if (kept) kept.current = changes;
  }, [changes, kept]);

  // 没有填对时，焦点放到第一处要改的地方。
  useEffect(() => {
    if (tries) form.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
  }, [tries]);

  return {
    form,
    now,
    dirty,
    /** 有会丢的草稿：已经发出去的那几项不算，等的时候又改的算。没有发出去就被拦下的（没有登录、登录的是别人），还都是草稿。 */
    loose: Object.keys(sending && task.busy ? settle(changes, sending) : changes).length > 0,
    /** 点过一次保存才指出哪里没填对，之后边改边更新。 */
    troubles: tries ? check(now, changes) : ({} as Troubles<T>),
    busy: task.busy,
    said: task.said,
    set: (next: Partial<T>) => {
      setEdits((old) => changesOf(base, { ...old, ...next }));
      task.hush();
    },
    undo: () => {
      setEdits({});
      setTries(0);
      task.setSaid(null);
    },
    /** job 拿到的 sent 只有改动过的几项。返回服务器给的新数据，没有保存成功时是 false。 */
    save: async <X extends R>(event: FormEvent, job: (sent: Partial<T>, all: T) => Promise<X>, done: string | ((result: X) => string)): Promise<X | false> => {
      event.preventDefault();
      if (!dirty || task.busy) return false;
      if (Object.values(check(now, changes)).some(Boolean)) {
        setTries((n) => n + 1);
        return false;
      }
      const sent = changes;
      setSending(sent);
      const result = await task.run(() => job(sent, now), done);
      setSending(null);
      if (result !== false) {
        // 人可能已经去了别处，这张表不在画面上了：留着的那一份在这里改，不等画面。
        if (kept) kept.current = settle(kept.current, sent);
        setEdits((old) => settle(old, sent));
        setTries(0);
      }
      return result;
    },
  };
}
