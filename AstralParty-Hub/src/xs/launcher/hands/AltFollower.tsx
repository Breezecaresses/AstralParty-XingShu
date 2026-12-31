import { useEffect } from 'react';
import { listen } from '@tauri-apps/api/event';
import { useLocation } from 'react-router-dom';
import { keepAccountsSent, ownAltChosen, startAltFollow } from '../../../services/altFollow';
import { autoFollowService } from '../../../services/autoFollowService';
import { gameAccountService } from '../../../services/gameAccountService';
import { api } from '../../../shared/api/tauri';
import { isTauriRuntime } from '../../../shared/runtime';

/**
 * 启动器开着就在，不画东西：把主账号和小号的记录交给后端，并让自己的小号跟着主账号进房。
 * 观战页开着时由那一页跟，这里停下，两边共用同一个 autoFollowService，换来换去不会从头再来。
 */
export function AltFollower() {
  const watching = /^\/spectator\/?$/.test(useLocation().pathname);

  useEffect(() => (isTauriRuntime() ? keepAccountsSent(gameAccountService, api.getRuntimeSessions) : undefined), []);

  useEffect(() => {
    if (!isTauriRuntime() || watching) return;
    void autoFollowService.initListeners();
    const loop = startAltFollow({ accounts: gameAccountService, chosen: ownAltChosen, read: api.getRuntimeSessions, follow: autoFollowService });
    let stopped = false;
    let unlisten: (() => void) | undefined;
    listen('runtime://session-changed', loop.kick)
      .then((off) => {
        if (stopped) off();
        else unlisten = off;
      })
      .catch(() => {
        /* 听不到也还有计时 */
      });
    return () => {
      stopped = true;
      unlisten?.();
      loop.stop();
    };
  }, [watching]);

  return null;
}
