import { useCallback, useEffect, useRef, useState, useSyncExternalStore } from 'react';
import { mainSpot, useHandOver } from '../focus';
import { useZh } from '../shell';
import { whyNot } from '../whyNot';
import { changeMine, lastOf, readMine, watchMine } from './myMods';

/** 自己发布的模组：上次读到的先拿出来，同时读新的。别处刚投好、刚改过的，这里马上跟着变。 */
export function useMine(user: string) {
  const zh = useZh();
  const items = useSyncExternalStore(watchMine, useCallback(() => lastOf(user), [user]));
  /** 人点过几次“重新读取”。 */
  const [round, setRound] = useState(0);
  const [busy, setBusy] = useState(true);
  const [trouble, setTrouble] = useState('');
  const hand = useHandOver();
  const words = useRef(zh);
  useEffect(() => {
    words.current = zh;
  }, [zh]);
  useEffect(() => {
    let gone = false;
    setBusy(true);
    readMine(user).then(
      () => {
        if (gone) return;
        setTrouble('');
        setBusy(false);
        // 点的那个按钮，读到以后可能就没有了。
        if (round) hand(mainSpot);
      },
      (reason: unknown) => {
        if (gone) return;
        setTrouble(whyNot(reason, words.current, words.current ? '请检查网络连接，然后重新读取。' : 'Check your connection, then try again.'));
        setBusy(false);
      },
    );
    return () => {
      gone = true;
    };
  }, [hand, round, user]);
  return {
    items,
    busy,
    trouble,
    round,
    again: () => {
      if (!busy) setRound((n) => n + 1);
    },
    drop: useCallback((id: string) => changeMine(id, null), []),
  };
}
