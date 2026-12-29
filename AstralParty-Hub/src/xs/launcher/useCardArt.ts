import { useCallback, useEffect, useRef, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';

export interface CardArtMedia {
  relativePath: string;
  fileName: string;
  sizeBytes: number;
  modifiedAt: number;
}

export interface CardArtConfig {
  enabled: boolean;
  /** 0 = cover (居中铺满), 1 = fit (完整留边) */
  cropMode: number;
  choices: string;
  updatedAt: number;
}

export interface CardArtState {
  gameRoot: string;
  cardsDir: string;
  sidecarPath: string;
  gameRunning: boolean;
  files: CardArtMedia[];
  config: CardArtConfig;
  modimgKeys: string[];
}

export interface CardArtImportResult {
  state: CardArtState;
  imported: string[];
}

export function cardArtMediaUrl(installationId: string, file: Pick<CardArtMedia, 'relativePath' | 'modifiedAt' | 'sizeBytes'>): string {
  return `http://lobby-media.localhost/card-art/${encodeURIComponent(installationId)}/${encodeURIComponent(file.relativePath)}?v=${file.modifiedAt}-${file.sizeBytes}`;
}

/**
 * 自定义手牌的素材和单卡配置，存在游戏文件夹的 `xingshu/custom_cards/xingshu_card_art.json`。
 * 改设置时页面立即更新，排成一队原子写入；游戏内 `CardArtChoiceRuntime` 会在 0.5 秒内自动同步重绘。
 */
export function useCardArt(installationId: string, ready: boolean) {
  const [state, setState] = useState<CardArtState | null>(null);
  const [unread, setUnread] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);
  const saved = useRef<CardArtState | null>(null);
  const wish = useRef<Partial<CardArtConfig>>({});
  const queue = useRef<Promise<unknown>>(Promise.resolve());
  const waiting = useRef<Promise<void> | null>(null);
  const turn = useRef(0);

  const keep = useCallback((next: CardArtState) => {
    saved.current = next;
    setState({ ...next, config: { ...next.config, ...wish.current } });
  }, []);

  const read = useCallback(async () => {
    if (!ready) return;
    const at = turn.current;
    try {
      const value = await invoke<CardArtState>('customize_get_card_art_state', { installationId });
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
      const base = saved.current;
      const patch = wish.current;
      turn.current += 1;
      saved.current = null;
      wish.current = {};
      setState(null);
      setUnread(null);
      if (base && Object.keys(patch).length > 0) {
        void invoke('customize_save_card_art_config', {
          installationId,
          config: { ...base.config, ...patch, updatedAt: Date.now() },
        }).catch(() => undefined);
      }
    };
  }, [read, installationId]);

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
      keep(
        await invoke<CardArtState>('customize_save_card_art_config', {
          installationId,
          config: { ...base.config, ...patch, updatedAt: Date.now() },
        }),
      );
    } catch (issue) {
      if (saved.current) keep(saved.current);
      throw issue;
    }
  };

  const change = (patch: Partial<CardArtConfig>): Promise<void> => {
    turn.current += 1;
    wish.current = { ...wish.current, ...patch };
    setState((now) => now && { ...now, config: { ...now.config, ...patch } });
    waiting.current ??= inLine(write);
    return waiting.current;
  };

  const importImages = async (sourcePaths: string[]): Promise<CardArtImportResult> => {
    turn.current += 1;
    setBusy(true);
    try {
      return await inLine(async () => {
        const result = await invoke<CardArtImportResult>('customize_import_card_art_images', {
          installationId,
          sourcePaths,
        });
        keep(result.state);
        return result;
      });
    } finally {
      setBusy(false);
    }
  };

  const dropImage = async (relativePath: string): Promise<CardArtState> => {
    turn.current += 1;
    setBusy(true);
    try {
      return await inLine(async () => {
        const next = await invoke<CardArtState>('customize_delete_card_art_image', {
          installationId,
          relativePath,
        });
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
    importImages,
    dropImage,
  };
}
