import { useCallback, useEffect, useRef, useState } from 'react';
import { gameAccountService, type GameAccountBinding } from '../../../services/gameAccountService';
import { api } from '../../../shared/api/tauri';
import { isTauriRuntime } from '../../../shared/runtime';
import { sameSnapshot, serialRefresh } from '../../../shared/serialRefresh';
import type { SpectatorHandPayload } from '../../../shared/types';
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

const player = (id?: number | null) => typeof id === 'number' && id > 0 ? id : null;
const reported = (session: RuntimeSession) => player(session.playerId) ?? player(session.livePlayerId);

// 只认观战者自己的编号。快照里的 playerId 是被观看的人。
function spectatorSource(active: RuntimeSession[], payload: SpectatorHandPayload | null) {
  const playerId = player(payload?.spectatorAccountPlayerId);
  if (!payload || !playerId || active.some(s => reported(s) === playerId)) return;
  const alt = gameAccountService.getBindingByRole('USER_SPECTATOR');
  const captured = Date.parse(payload.snapshotTimestamp ?? '');
  const candidates = active.filter(session => {
    if (payload.platformId && session.platformId && session.platformId !== payload.platformId) return false;
    if (payload.connectionId) {
      if (session.connectionId !== payload.connectionId) return false;
    } else if ((!alt || session.platformId !== alt.platformId) && session.boundRole !== 'USER_SPECTATOR' &&
               session.platformId !== 'TAPTAP') return false;
    const room = session.internalRoomId || session.matchContext?.internalRoomId || session.roomId || session.matchContext?.roomId;
    if (payload.roomId && room && payload.roomId !== room) return false;
    // 桥接两端都是 RFC 3339。旧宿主还可能给数字时间，或没有时间。
    const start = session.connectedAt;
    const connected = typeof start === 'number' ? (start < 1e12 ? start * 1000 : start) : Date.parse(start ?? '');
    if (captured < connected) return false;
    return true;
  });
  // 旧宿主没有标记来源时，已报身份的连接也参与排除歧义。
  if (candidates.length === 1 && !reported(candidates[0])) return { session: candidates[0], playerId };
}

export function useLocalRoles() {
  const desktop = isTauriRuntime();
  const [bindings, setBindings] = useState<GameAccountBinding[]>(() => gameAccountService.getBindings());
  const [running, setRunning] = useState<RunningGame[]>([]);
  /** 开着但还没认出账号的游戏有几个。 */
  const [pendingCount, setPendingCount] = useState(0);

  useEffect(() => gameAccountService.subscribe(() => setBindings(gameAccountService.getBindings())), []);

  const request = useRef<(() => Promise<void>) | null>(null);
  const poll = useCallback(() => request.current?.() ?? Promise.resolve(), []);
  useEffect(() => {
    if (!desktop) return;
    let seen = new Map<string, number>();
    let waiting: Promise<void> | undefined;
    let resolve: (() => void) | undefined;
    const finish = () => {
      resolve?.();
      resolve = undefined;
      waiting = undefined;
    };
    const loop = serialRefresh(async current => {
      try {
        const sessions = await api.getRuntimeSessions();
        if (!current()) return;
        const active = sessions.filter(s => s.status !== 'DISCONNECTED' && s.connectionState !== 'DISCONNECTED');
        const payload = active.some(s => !reported(s)) ? await api.getSpectatorHandPayload().catch(() => null) : null;
        if (!current()) return;
        const source = spectatorSource(active, payload);
        const games: RunningGame[] = [];
        const minute = Math.floor(Date.now() / 60_000);
        const next = new Map<string, number>();
        let pending = 0;
        for (const session of active) {
          const playerId = reported(session) ?? (source?.session === session ? source.playerId : null);
          if (!playerId) { pending++; continue; }
          if (games.some(game => game.playerId === playerId)) continue;
          const binding = gameAccountService.getBindingByPlayerId(playerId);
          if (binding) {
            // 页面只显示到分钟。新绑定或重新上线时立即记一次。
            if (seen.get(binding.bindingId) !== minute) gameAccountService.touchLastSeen(playerId);
            next.set(binding.bindingId, minute);
          }
          games.push({ connectionId: session.connectionId, platformId: session.platformId || 'STEAM_CN',
            playerId, role: binding?.role ?? null });
        }
        seen = next;
        setRunning(previous => sameSnapshot(previous, games) ? previous : games);
        setPendingCount(pending);
      } catch {
        if (!current()) return;
        seen.clear();
        setRunning(previous => previous.length ? [] : previous);
        setPendingCount(0);
      } finally {
        if (current() || document.hidden) finish();
      }
    }, 2000, document);
    // 保留 refresh 的 Promise。连续换绑时，等待最后一次选择对应的读取。
    request.current = () => {
      if (document.hidden) return Promise.resolve();
      const done = waiting ??= new Promise<void>(ready => { resolve = ready; });
      loop.refresh();
      return done;
    };
    return () => {
      request.current = null;
      loop.stop();
      finish();
    };
  }, [desktop]);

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
