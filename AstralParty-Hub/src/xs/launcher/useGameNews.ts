import { useEffect, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { isTauriRuntime } from '../../shared/runtime';
import { gameNews, keepSeen, loadSeen, seeGame, type GameNews, type GameSeen } from './gameNews';
import { useLaunch } from './launchController';
import { useMods } from './modsController';

/** 作者写的那条，看过的是哪一条。 */
const READ = 'xingshu.notice.read.v1';

/** 作者放在服务器上的一条说明。没有、读不到都是 null。 */
export interface Notice {
  id: string;
  title: string;
  body: string;
}

/** 游戏更新以后能不能用，加上作者补充的一条。 */
export function useGameNews(): { news: GameNews | null; notice: Notice | null; read: () => void; readNotice: () => void } {
  const launch = useLaunch();
  const mods = useMods();
  const { zh, installationId, disk } = launch;
  const [seen, setSeen] = useState<{ id: string; value: GameSeen | null } | null>(null);
  const [notice, setNotice] = useState<Notice | null>(null);

  const version = disk?.gameVersion;
  useEffect(() => {
    if (!installationId) return;
    const before = loadSeen(installationId);
    const value = seeGame(before, version, Date.now());
    if (value !== before) keepSeen(installationId, value);
    setSeen({ id: installationId, value });
  }, [installationId, version]);

  useEffect(() => {
    if (!isTauriRuntime()) return;
    let gone = false;
    invoke<Notice | null>('launcher_notice').then((value) => {
      if (gone || !value?.id) return;
      let readId: string | null = null;
      try {
        readId = localStorage.getItem(READ);
      } catch {
        // 读不到就当没看过。
      }
      if (readId !== value.id) setNotice(value);
    }, () => {});
    return () => { gone = true; };
  }, []);

  const paused = mods.mine.filter((item) => item.enabled && item.paused).map((item) => item.name);
  const mine = seen && seen.id === installationId ? seen.value : null;
  return {
    // 模组清单没读到时，不知道哪些停着，不能说都会生效。
    news: mods.listed ? gameNews(mine, disk, paused, mods.usesCore, Date.now(), zh) : null,
    notice,
    read: () => {
      if (!mine || !installationId) return;
      const value = { ...mine, read: true };
      keepSeen(installationId, value);
      setSeen({ id: installationId, value });
    },
    readNotice: () => {
      try {
        if (notice) localStorage.setItem(READ, notice.id);
      } catch {
        // 存不了就下次再说一遍。
      }
      setNotice(null);
    },
  };
}
