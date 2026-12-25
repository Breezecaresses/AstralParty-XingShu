import { useCallback, useEffect, useRef, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';

export interface LobbyMedia {
  fileName: string;
  kind: 'image' | 'video' | 'usm' | 'bundle' | string;
  sizeBytes: number;
  modifiedAt: number;
  /** 8 MB 以内的图片才有。 */
  previewDataUrl?: string | null;
}

export interface LobbyConfig {
  enabled: boolean;
  selectedFile: string;
  syncSubPanels: boolean;
  randomOnLobby: boolean;
  fillMode: 'cover' | 'contain' | 'stretch' | string;
  brightness: number;
  speed: number;
  muted: boolean;
  volume: number;
  muteVanillaBgm: boolean;
  updatedAt: number;
}

export interface LobbyState {
  gameRoot: string;
  lobbyDir: string;
  sidecarPath: string;
  gameRunning: boolean;
  files: LobbyMedia[];
  config: LobbyConfig;
}

/**
 * 大厅背景的素材和设置，存在游戏文件夹里。
 *
 * 改设置时页面先变，再写进文件：点一张换一张、拖着调亮度，都不用等。连着改时只写最后的样子，
 * 没写成就退回到文件里真实的样子，由调用的地方说原因。
 */
export function useLobby(installationId: string, ready: boolean) {
  const [state, setState] = useState<LobbyState | null>(null);
  const [unread, setUnread] = useState<unknown>(null);
  /** 正在添加或删除素材。 */
  const [busy, setBusy] = useState(false);
  const saved = useRef<LobbyState | null>(null);
  const wish = useRef<Partial<LobbyConfig>>({});
  const timer = useRef(0);
  const queue = useRef<Promise<unknown>>(Promise.resolve());
  /** 排着队、还没开始写的那一次。它开始之前又改的都由它一起写，写没写成也一起算。 */
  const waiting = useRef<Promise<void> | null>(null);
  /** 每改一次加一。读到一半时有了改动，读回来的就是旧的，不要。 */
  const turn = useRef(0);

  const keep = useCallback((next: LobbyState) => {
    saved.current = next;
    setState({ ...next, config: { ...next.config, ...wish.current } });
  }, []);

  const read = useCallback(async () => {
    if (!ready) return;
    const at = turn.current;
    try {
      const value = await invoke<LobbyState>('customize_get_lobby_bg_state', { installationId });
      if (turn.current !== at) return;
      setUnread(null);
      keep(value);
    } catch (issue) {
      if (turn.current === at) setUnread(issue);
    }
  }, [installationId, ready, keep]);

  useEffect(() => {
    void read();
    return () => {
      // 离开这一页，或者换了一处游戏：滑块刚松手、还没写的那一下补写进去。
      const base = saved.current;
      const patch = wish.current;
      window.clearTimeout(timer.current);
      turn.current += 1;
      saved.current = null;
      wish.current = {};
      setState(null);
      setUnread(null);
      if (base && Object.keys(patch).length > 0) {
        void invoke('customize_save_lobby_bg_config', { installationId, config: { ...base.config, ...patch, updatedAt: Date.now() } }).catch(() => undefined);
      }
    };
  }, [read, installationId]);

  /** 写文件的事排成一队，一件做完再做下一件。 */
  const inLine = <T,>(job: () => Promise<T>): Promise<T> => {
    const mine = queue.current.then(job, job);
    queue.current = mine.catch(() => undefined);
    return mine;
  };

  const write = async () => {
    waiting.current = null;
    const base = saved.current;
    const patch = wish.current;
    if (!base || Object.keys(patch).length === 0) return;
    wish.current = {};
    try {
      keep(await invoke<LobbyState>('customize_save_lobby_bg_config', { installationId, config: { ...base.config, ...patch, updatedAt: Date.now() } }));
    } catch (issue) {
      // 只退回没写成的这一次。写的途中又改的还没轮到，留着，接下来照样写。
      if (saved.current) keep(saved.current);
      throw issue;
    }
  };

  /** wait：停手多久才写。滑块用，拖一下不会写几十次。 */
  const change = (patch: Partial<LobbyConfig>, wait = 0): Promise<void> => {
    turn.current += 1;
    wish.current = { ...wish.current, ...patch };
    setState((now) => now && { ...now, config: { ...now.config, ...patch } });
    window.clearTimeout(timer.current);
    return new Promise((done, fail) => {
      timer.current = window.setTimeout(() => {
        waiting.current ??= inLine(write);
        waiting.current.then(done, fail);
      }, wait);
    });
  };

  const changeFiles = async (command: string, args: Record<string, unknown>): Promise<LobbyState> => {
    turn.current += 1;
    setBusy(true);
    try {
      return await inLine(async () => {
        const next = await invoke<LobbyState>(command, { installationId, ...args });
        keep(next);
        return next;
      });
    } finally {
      setBusy(false);
    }
  };

  return {
    state,
    unread,
    busy,
    read,
    change,
    add: (sourcePaths: string[]) => changeFiles('customize_import_lobby_bg_media', { sourcePaths }),
    drop: (fileName: string) => changeFiles('customize_delete_lobby_bg_media', { fileName }),
  };
}
