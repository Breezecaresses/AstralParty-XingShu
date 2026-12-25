import { useCallback, useEffect, useState } from 'react';
import { gameAccountService, type GameAccountBinding } from '../../../services/gameAccountService';
import { api } from '../../../shared/api/tauri';
import { isTauriRuntime } from '../../../shared/runtime';
import type { GameAccountRole } from '../../../types/gameAccount';
import type { RuntimeSession } from '../../../types/runtimeSession';

/**
 * 这台电脑上“哪个是主账号、哪个是观战用的小号”的记录。
 *
 * 记录只存在本机（gameAccountService，不含任何密码或凭据），观战页靠它分清两个游戏。
 * 状态和调用从旧的 pages/account/GameAccountCenter.tsx 搬来。那个页面在启动器里
 * 一直没有入口，所以这是启动器里第一次能真的绑上小号。
 */

/** 正在运行、并且已经认出登的是哪个号的游戏。 */
export type RunningGame = { connectionId: string; platformId: string; playerId: number; role: GameAccountRole | null };

const pathKey = (platformId: string) => `xingshu.launcher.${platformId}.executablePath`;

export function useLocalRoles() {
  const desktop = isTauriRuntime();
  const [bindings, setBindings] = useState<GameAccountBinding[]>(() => gameAccountService.getBindings());
  const [running, setRunning] = useState<RunningGame[]>([]);
  /** 开着但还没认出账号的游戏有几个。 */
  const [pendingCount, setPendingCount] = useState(0);

  useEffect(() => gameAccountService.subscribe(() => setBindings(gameAccountService.getBindings())), []);

  const poll = useCallback(async () => {
    if (!desktop) return;
    try {
      const [payload, sessions] = await Promise.all([
        api.getSpectatorHandPayload().catch(() => null),
        api.getRuntimeSessions().catch(() => [] as RuntimeSession[]),
      ]);
      const active = (sessions || []).filter((session: RuntimeSession) => session.status !== 'DISCONNECTED');
      // 账号只认连接自己报上来的；TapTap 那一端没报时，才用观战数据里带的“观战账号”。
      // 绝不用手牌数据里的 playerId（那是被观战的人）。
      const spectatorPid =
        payload && typeof payload.spectatorAccountPlayerId === 'number' && payload.spectatorAccountPlayerId > 0
          ? payload.spectatorAccountPlayerId
          : null;
      const boundAlt = gameAccountService.getBindingByRole('USER_SPECTATOR');
      const games: RunningGame[] = [];
      let pending = 0;
      for (const session of active) {
        const own = typeof session.playerId === 'number' && session.playerId > 0 ? session.playerId : null;
        // 账号优先认连接自己报上来的；仅当观战小号所在渠道（不再锁死 TapTap，支持全部 PC 渠道）或同连接发回观战快照时兜底。
        const matchesSpectatorStream =
          (payload?.connectionId && payload.connectionId === session.connectionId) ||
          (boundAlt && session.platformId === boundAlt.platformId) ||
          session.boundRole === 'USER_SPECTATOR' ||
          session.platformId === 'TAPTAP';
        const playerId = own ?? (matchesSpectatorStream ? spectatorPid : null);
        if (!playerId) {
          pending++;
          continue;
        }
        gameAccountService.touchLastSeen(playerId);
        if (games.some((game) => game.playerId === playerId)) continue;
        games.push({
          connectionId: session.connectionId,
          platformId: session.platformId || 'STEAM_CN',
          playerId,
          role: gameAccountService.getBindingByPlayerId(playerId)?.role ?? null,
        });
      }
      setRunning(games);
      setPendingCount(pending);
    } catch {
      setRunning([]);
      setPendingCount(0);
    }
  }, [desktop]);

  useEffect(() => {
    if (!desktop) return;
    void poll();
    const timer = window.setInterval(() => void poll(), 2000);
    return () => window.clearInterval(timer);
  }, [desktop, poll]);

  const bind = useCallback(
    (role: GameAccountRole, playerId: number, platformId: string, displayName: string | null) => {
      gameAccountService.bindAccount(playerId, role, platformId, displayName);
      void poll();
    },
    [poll],
  );

  const unbind = useCallback(
    (bindingId: string) => {
      gameAccountService.unbindAccount(bindingId);
      void poll();
    },
    [poll],
  );

  return {
    desktop,
    main: bindings.find((binding) => binding.role === 'MAIN') ?? null,
    alt: bindings.find((binding) => binding.role === 'USER_SPECTATOR') ?? null,
    running,
    /** 开着、认出了账号、但还没说它是主账号还是小号的游戏。 */
    unassigned: running.filter((game) => !game.role),
    pendingCount,
    bind,
    unbind,
    refresh: poll,
  };
}

/** 某个平台的游戏程序装在哪（留空就用星枢自己找到的位置）。 */
export function readGamePath(platformId: string): string {
  return localStorage.getItem(pathKey(platformId)) ?? '';
}

/** 从资源管理器“复制文件地址”粘贴过来的，两头带着引号，存之前去掉。 */
export function saveGamePath(platformId: string, path: string): void {
  localStorage.setItem(pathKey(platformId), path.trim().replace(/^"|"$/g, ''));
}
