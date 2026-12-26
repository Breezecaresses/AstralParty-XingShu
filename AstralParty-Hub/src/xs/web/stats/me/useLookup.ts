import { useCallback, useEffect, useState } from 'react';
import { useNavigationType } from 'react-router-dom';
import { fetchPublicPlayer, type PublicPlayerSnapshot } from '../../../../shared/webCloudClient';
import { troubleOf, type Trouble } from './facts';

/** 上次查的是谁。旧页面也记在这个名字下，以前查过的照样填好。 */
const LAST = 'xingshu.public.lastUid';

export function lastUid(): string {
  try {
    return localStorage.getItem(LAST) ?? '';
  } catch {
    return '';
  }
}

/** 查到过的最近几个人：看完回放退回来马上有，页面和离开时一样高。 */
const seen = new Map<string, PublicPlayerSnapshot>();
const MOST = 12;

function remember(uid: string, player: PublicPlayerSnapshot) {
  seen.delete(uid);
  seen.set(uid, player);
  for (const old of seen.keys()) {
    if (seen.size <= MOST) break;
    seen.delete(old);
  }
  try {
    localStorage.setItem(LAST, uid);
  } catch {
    // 浏览器不让存的，这一次照样能看。
  }
}

interface Now {
  uid: string;
  player?: PublicPlayerSnapshot;
  busy: boolean;
  trouble: Trouble | null;
}

const begin = (uid: string, back: boolean): Now => ({ uid, player: seen.get(uid), busy: Boolean(uid) && !(back && seen.has(uid)), trouble: null });

/** 查一个 UID 的公开战绩，空的不查。换了人、离开这一页，正在查的就不要了。again 是再查一次。 */
export function useLookup(uid: string): Now & { again: () => void } {
  /** 是退回来的：还画刚才查到的，不再查。 */
  const back = useNavigationType() === 'POP';
  const [held, setNow] = useState(() => begin(uid, back));
  const [ask, setAsk] = useState({ uid, n: 0 });
  const now = held.uid === uid ? held : begin(uid, back);
  if (now !== held) setNow(now);
  if (ask.uid !== uid) setAsk({ uid, n: 0 });
  const { n } = ask;
  useEffect(() => {
    if (!uid || (!n && back && seen.has(uid))) return undefined;
    const stop = new AbortController();
    fetchPublicPlayer(uid, stop.signal, n > 0).then(
      (player) => {
        if (stop.signal.aborted) return;
        remember(uid, player);
        setNow({ uid, player, busy: false, trouble: null });
      },
      (error: unknown) => {
        if (!stop.signal.aborted) setNow({ uid, player: seen.get(uid), busy: false, trouble: troubleOf(error, Date.now()) });
      },
    );
    return () => stop.abort();
    // 是不是退回来的，只在刚换到这个人时看。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [uid, n]);

  const again = useCallback(() => {
    if (!uid) return;
    setAsk((old) => ({ uid, n: old.n + 1 }));
    setNow((old) => ({ ...old, busy: true }));
  }, [uid]);
  return { ...now, again };
}
