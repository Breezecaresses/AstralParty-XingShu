import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { listen } from '@tauri-apps/api/event';
import { getCurrentWindow } from '@tauri-apps/api/window';
import { getLauncherModuleMeta, type ModSubGroup } from '../../../pages/launcher/launcherModMeta';
import { errorMessage } from '../../../pages/launcher/launcherModel';
import definitions from '../../../shared/launcherModules.json';
import { isTauriRuntime } from '../../../shared/runtime';
import { errorText } from '../errorText';
import type { PausedUntil } from '../pluginIssue';

export type FeatureState = 'enabled' | 'disabled' | 'not_installed';

export interface Feature {
  id: string;
  name: string;
  description: string;
  group: ModSubGroup;
}

/** 后端 module_panel_snapshot 给的内容。没选游戏位置时没有 gameRoot，states 是空的。 */
interface Snapshot {
  ready: boolean;
  gameRunning?: boolean;
  gamePlatform?: string | null;
  gameRoot?: string | null;
  modules?: Array<{ id: string; name: string; description: string }>;
  states: Record<string, FeatureState>;
  /** 当前的游戏版本用不了、停下来等插件更新的功能。没有用自动适配的插件时是 null，旧的后端没有这一项。 */
  pausedModules?: string[] | null;
}

/** 只在浏览器里预览时用的样子；真窗口里一律读后端。 */
const PREVIEW: Snapshot = {
  ready: true,
  gamePlatform: 'STEAM_CN',
  gameRoot: 'D:/Steam/steamapps/common/Astral Party/8vJXn6CN',
  states: Object.fromEntries(definitions.map((item, index) => [item.id, index < 14 ? 'enabled' : index < definitions.length - 2 ? 'disabled' : 'not_installed'])),
};

/** “原版立绘”是后端另外加进来的，它的说明写给开发者看。这里和模组页用同样的名字和说明。 */
export const ARTWORK = 'original-artwork';

/** 这个窗口的后端把代号和原因拼成一句“[代号] 原因”，拆开以后才能换成看得懂的说法。 */
function explain(error: unknown, zh: boolean): { code: string; text: string } {
  const raw = errorMessage(error);
  const [, code = '', message = raw] = raw.match(/^\[([A-Z_]+)\]\s*([\s\S]*)$/) ?? [];
  return { code, text: errorText({ code, message }, zh) };
}

/** 悬浮球和后端打交道的部分：读取状态、切换开关、展开和收起窗口。 */
export function usePanel(zh: boolean) {
  const tauri = isTauriRuntime();
  const [expanded, setExpanded] = useState(() => new URLSearchParams(window.location.search).get('preview') === 'expanded');
  const [snapshot, setSnapshot] = useState<Snapshot | null>(() => (tauri ? null : PREVIEW));
  const [unread, setUnread] = useState('');
  const [problem, setProblem] = useState('');
  const [rejectedRunning, setRejectedRunning] = useState(false);
  const held = Boolean(snapshot?.gameRunning) || rejectedRunning;
  /** 点过、还没写完的开关，先按要变成的样子显示。 */
  const [wants, setWants] = useState<Record<string, boolean>>({});
  const queue = useRef<Array<{ feature: Feature; on: boolean }>>([]);
  const working = useRef(false);
  const resizing = useRef(false);
  const serial = useRef(0);
  const readAt = useRef(0);

  const load = useCallback(async () => {
    if (!tauri) return;
    const mine = (serial.current += 1);
    readAt.current = Date.now();
    try {
      const next = await invoke<Snapshot>('module_panel_snapshot');
      // 读的时候又切换过开关，这一份就是旧的，切换完会再读。
      if (mine !== serial.current) return;
      setSnapshot(next);
      if (next.gameRunning === false) setRejectedRunning(false);
      setUnread('');
    } catch (error) {
      if (mine === serial.current) setUnread(explain(error, zh).text);
    }
  }, [tauri, zh]);

  useEffect(() => {
    if (!tauri) return;
    void load();
    const onFocus = () => {
      setRejectedRunning(false);
      setProblem('');
      if (!working.current) void load();
    };
    window.addEventListener('focus', onFocus);
    let mounted = true;
    let unlistenTarget: (() => void) | undefined;
    let unlistenMods: (() => void) | undefined;
    void listen('xingshu:panel-target-changed', () => {
      if (mounted) void load();
    }).then((stop) => {
      if (mounted) unlistenTarget = stop;
      else stop();
    });
    void listen('xingshu:modules-changed', () => {
      if (mounted && !working.current) void load();
    }).then((stop) => {
      if (mounted) unlistenMods = stop;
      else stop();
    });
    return () => {
      mounted = false;
      window.removeEventListener('focus', onFocus);
      unlistenTarget?.();
      unlistenMods?.();
    };
  }, [load, tauri]);

  const features = useMemo<Feature[]>(() => {
    const source = snapshot?.modules?.length ? snapshot.modules : definitions;
    return source.map(({ id, name, description }) => ({
      id,
      name: id !== ARTWORK ? name : zh ? '原版立绘' : 'Original artwork',
      description: id !== ARTWORK ? description : zh ? '显示未和谐的原版立绘和卡面，无需星枢插件。' : 'Shows the original artwork. No plugin needed.',
      group: getLauncherModuleMeta(id).group,
    }));
  }, [snapshot?.modules, zh]);

  const stateOf = (id: string): FeatureState => (id in wants ? (wants[id] ? 'enabled' : 'disabled') : snapshot?.states[id] ?? 'not_installed');

  const isPaused = (id: string) => Boolean(snapshot?.pausedModules?.includes(id));
  /** 后端在插件不是最新时也给 ready 为 false。装着适配过的插件又不是最新，就是可以更新。 */
  const pausedUntil: PausedUntil = snapshot?.ready ? 'release' : 'launcher';

  const work = async () => {
    if (working.current) return;
    working.current = true;
    serial.current += 1;
    while (queue.current.length) {
      const [{ feature, on }] = queue.current.splice(0, 1);
      try {
        const state = tauri ? await invoke<FeatureState>('module_panel_toggle', { modId: feature.id, enabled: on }) : on ? 'enabled' : 'disabled';
        setSnapshot((previous) => previous && { ...previous, states: { ...previous.states, [feature.id]: state } });
        if (!queue.current.some((next) => next.feature.id === feature.id)) {
          setWants(({ [feature.id]: _, ...rest }) => rest);
        }
      } catch (error) {
        // 后面排着的多半也会失败，一起退回去，只说一次。
        queue.current = [];
        setWants({});
        const { code, text } = explain(error, zh);
        setRejectedRunning(code === 'INSTALL_GAME_RUNNING' || code === 'GAME_RUNNING');
        setProblem(zh ? `未能更改“${feature.name}”。${text}` : `${feature.name} was not changed. ${text}`);
      }
    }
    working.current = false;
    void load();
  };

  /** 点了马上变，一个个排着写，不用等上一个写完。 */
  const flip = (feature: Feature) => {
    const state = stateOf(feature.id);
    if (held || !snapshot || state === 'not_installed') return;
    const on = state !== 'enabled';
    setProblem('');
    setWants((previous) => ({ ...previous, [feature.id]: on }));
    queue.current = [...queue.current.filter((next) => next.feature.id !== feature.id), { feature, on }];
    void work();
  };

  /**
   * 展开和收起。窗口缩放时右边缘和上下的中点不动，小方块就画在那里：
   * 展开时先放大窗口再画面板，收起时先画小方块再缩小窗口，看不到东西跳。
   */
  const resize = async (next: boolean) => {
    if (resizing.current) return;
    resizing.current = true;
    setProblem('');
    try {
      if (tauri && !next) {
        setExpanded(false);
        await new Promise((done) => setTimeout(done, 40));
      }
      if (tauri) await invoke('module_panel_set_expanded', { expanded: next });
      setExpanded(next);
      if (next) void load();
    } catch (error) {
      setExpanded(!next);
      setProblem(explain(error, zh).text);
    } finally {
      resizing.current = false;
    }
  };

  const ask = async (work: () => Promise<unknown>) => {
    if (!tauri) return;
    setProblem('');
    try {
      await work();
    } catch (error) {
      setProblem(explain(error, zh).text);
    }
  };

  return {
    expanded,
    resize,
    snapshot,
    /** 没读到的原因。 */
    unread,
    reload: load,
    /** 这个窗口一直在最前面，不点它也会被看到：鼠标移进来时悄悄再读一次。 */
    glance: () => {
      if (!working.current && Date.now() - readAt.current > 3000) void load();
    },
    features,
    stateOf,
    isPaused,
    pausedUntil,
    flip,
    held,
    problem,
    dismiss: () => setProblem(''),
    /** 打开启动器的模组页，停在这个功能上。 */
    manage: (id: string) =>
      ask(async () => {
        await invoke('module_panel_manage', { modId: id });
        await resize(false);
      }),
    openLauncher: () => ask(() => invoke('module_panel_open_main')),
    close: () => (tauri ? ask(() => getCurrentWindow().close()) : setExpanded(false)),
    drag: () => {
      if (tauri) void getCurrentWindow().startDragging().catch(() => {});
    },
  };
}

export type Panel = ReturnType<typeof usePanel>;
