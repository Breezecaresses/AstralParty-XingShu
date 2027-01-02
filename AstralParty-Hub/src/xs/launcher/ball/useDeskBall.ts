import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { listen } from '@tauri-apps/api/event';
import { useTranslation } from '../../../i18n';
import { presetStorageKey, presetCurrentKey, readCurrentPresetName, readPresets } from '../../../pages/launcher/modPresets';
import { isTauriRuntime } from '../../../shared/runtime';

/**
 * 桌面上的悬浮球：状态在后端，球、小窗、设置页和主窗口看的是同一份。
 *
 * 浏览器里没有后端，用地址参数造一份假的，点了只改这一页自己的：
 *   /?window=desk-ball&preview=idle          球
 *   /?window=desk-ball-panel&preview=idle    小窗
 * preview：idle 游戏没开，nogame 还没选游戏位置，starting 正在启动，away 切出来了、不在对局，match 切出来了、在对局，
 *          turn 轮到自己，unlinked 插件没连上，tip 停着不动时的提示，picker 换小人。
 * 小窗默认开着这种情况下最先看到的那一种，想看别的加 kind=menu、tip 或 picker，比如正在启动时点开的小窗是 preview=starting&kind=menu。
 * 另外可以加 look=样式的编号，figure=小人的编号，locale=en-US，presets=0（没有方案）。
 */

export type BallPhase = 'idle' | 'starting' | 'inside' | 'away' | 'unlinked';
export type PanelKind = 'tip' | 'menu' | 'picker' | null;

export interface DeskBallState {
  phase: BallPhase;
  /** 球现在由桌面画，飞过来、飞过去的时候也算。 */
  atDesk: boolean;
  shown: boolean;
  leave: 'desk' | 'game';
  inMatch: boolean;
  turn: boolean;
  speed: string;
  look: string;
  /** 玩家选的小人，0 是最常用的角色。 */
  figure: number;
  usual: number;
  size: number;
  alpha: number;
  cells: { id: number; cells: string } | null;
  quick: { id: string; name: string; on: boolean }[];
  pendingSwitches: boolean;
  installationId: string;
  /** 小窗开着哪一种。之后的变化看 usePanelKind。 */
  panel?: PanelKind;
}

/** 拖动和飞的时候一直在发。middle 是球心在屏幕横向的哪里，0 到 1；vx 是每秒多少像素。 */
export interface BallDrag {
  moving: boolean;
  vx?: number;
  middle?: number;
}

const query = new URLSearchParams(typeof window === 'undefined' ? '' : window.location.search);
const desktop = isTauriRuntime();
/** 在浏览器里看的是哪一种。真窗口里一律是空的。 */
export const previewing = desktop ? '' : query.get('preview') || 'idle';

/* -- 浏览器里的假状态 -------------------------------------------------------- */

const PREVIEW_GAME = 'preview-game';
const linked = ['away', 'match', 'turn'].includes(previewing);
let fake: DeskBallState = {
  phase: linked ? 'away' : previewing === 'starting' || previewing === 'unlinked' ? previewing : 'idle',
  atDesk: true,
  shown: true,
  leave: 'desk',
  inMatch: previewing === 'match' || previewing === 'turn',
  turn: previewing === 'turn',
  speed: linked ? '1.5x' : '',
  look: query.get('look') || 'duck',
  figure: Number(query.get('figure')) || 0,
  usual: 129,
  size: 64,
  alpha: 1,
  cells: null,
  quick: [
    { id: 'game-speed', name: '加速', on: true },
    { id: 'knockback-preview', name: '击飞概率', on: true },
    { id: 'hand-monitor', name: '队友手牌', on: false },
    { id: 'hand-organizer', name: '手牌整理', on: true },
  ],
  pendingSwitches: false,
  installationId: previewing === 'nogame' ? '' : PREVIEW_GAME,
};
let fakeKind: PanelKind =
  query.get('window') !== 'desk-ball-panel'
    ? null
    : ((query.get('kind') as PanelKind) ?? (['tip', 'turn', 'starting'].includes(previewing) ? 'tip' : previewing === 'picker' ? 'picker' : 'menu'));
const fakeWatchers = new Set<() => void>();
const pretend = (next: Partial<DeskBallState>, kind = fakeKind) => {
  fake = { ...fake, ...next };
  fakeKind = kind;
  fakeWatchers.forEach((tell) => tell());
};

/* -- 命令 -------------------------------------------------------------------- */

const send = (command: string, args?: Record<string, unknown>) => (desktop ? invoke<void>(command, args).catch(() => {}) : Promise.resolve());

let turnstile: Promise<unknown> = Promise.resolve();
/** 有的要按先后来，后一条不能跑到前一条前面：开、关小窗，报启动到哪一步了。 */
const inTurn = (command: string, args: Record<string, unknown>) => {
  const turn = turnstile.then(() => send(command, args));
  turnstile = turn;
  return turn;
};

export const deskBall = {
  /** 左键按下。拖着走、松手都由后端看着。 */
  grab: () => send('desk_ball_grab'),
  flip: (id: string, on: boolean) => {
    pretend({ quick: fake.quick.map((item) => (item.id === id ? { ...item, on } : item)) });
    return send('desk_ball_flip', { id, on });
  },
  look: (look: string) => {
    pretend({ look });
    return send('desk_ball_look', { look });
  },
  /** 0 是最常用的角色。 */
  figure: (id: number) => {
    pretend({ figure: id, cells: null });
    return send('desk_ball_figure', { id });
  },
  back: () => send('desk_ball_back'),
  openHub: () => send('desk_ball_open_hub'),
  hide: () => send('desk_ball_hide'),
  /** 请主窗口去做：启动游戏、换方案。 */
  ask: (what: 'launch' | 'preset', name?: string) => send('desk_ball_ask', { what, name: name ?? null }),
  panel: (kind: PanelKind, width = 0, height = 0) => {
    if (!desktop) pretend({}, kind);
    return inTurn('desk_ball_panel', { kind, width: Math.ceil(width), height: Math.ceil(height) });
  },
  /** 鼠标在球窗口四周的透明边上，请后端让点击落到下面的窗口。 */
  edge: () => send('desk_ball_edge'),
  /** 主窗口报：现在是哪个游戏位置，是不是正在启动，没启动成是为什么，游戏里有没有插件会连上来。 */
  report: (now: { installationId: string; launching: boolean; problem: string; plugin: boolean }) => inTurn('desk_ball_report', now),
  /** size 只管桌面上的，游戏里的另外记。 */
  settings: (next: { shown?: boolean; leave?: 'desk' | 'game'; size?: number }) => {
    pretend(next);
    return send('desk_ball_settings', next);
  },
};

/* -- 读状态 ------------------------------------------------------------------ */

/** 听一条后端的消息。先后换了处理的函数也不用重新听。 */
export function useBallEvent<T>(name: string, heard: (payload: T) => void) {
  const latest = useRef(heard);
  useLayoutEffect(() => {
    latest.current = heard;
  });
  useEffect(() => {
    if (!desktop) return;
    let active = true;
    let stop: (() => void) | undefined;
    void listen<T>(name, ({ payload }) => {
      if (active) latest.current(payload);
    })
      .then((unlisten) => {
        if (active) stop = unlisten;
        else unlisten();
      })
      .catch(() => {});
    return () => {
      active = false;
      stop?.();
    };
  }, [name]);
}

/** 球现在的情况。还没读到时是 null。 */
export function useDeskBall(): DeskBallState | null {
  const [state, setState] = useState<DeskBallState | null>(desktop ? null : fake);
  const heard = useRef(false);
  useBallEvent<DeskBallState>('desk-ball://state', (next) => {
    heard.current = true;
    setState(next);
  });
  useEffect(() => {
    if (!desktop) {
      const tell = () => setState(fake);
      fakeWatchers.add(tell);
      return () => void fakeWatchers.delete(tell);
    }
    let active = true;
    void invoke<DeskBallState>('desk_ball_state')
      .then((first) => {
        // 读的时候已经来过新的，就不用这一份。
        if (active && !heard.current) setState(first);
      })
      .catch(() => {});
    return () => {
      active = false;
    };
  }, []);
  return state;
}

/** 小窗现在开着哪一种。自己开、关的当场就算数，不等后端回话。 */
export function usePanelKind(): [PanelKind, (kind: PanelKind, width?: number, height?: number) => Promise<unknown>] {
  const [kind, setKind] = useState<PanelKind>(desktop ? null : fakeKind);
  const heard = useRef(false);
  useBallEvent<{ kind: PanelKind }>('desk-ball://panel', (next) => {
    heard.current = true;
    setKind(next.kind ?? null);
  });
  useEffect(() => {
    if (desktop) {
      // 小窗头一次是要开的时候才建的，建好时那条消息已经发过了。
      let active = true;
      void invoke<DeskBallState>('desk_ball_state')
        .then((first) => {
          if (active && !heard.current) setKind(first.panel ?? null);
        })
        .catch(() => {});
      return () => {
        active = false;
      };
    }
    const tell = () => setKind(fakeKind);
    fakeWatchers.add(tell);
    return () => void fakeWatchers.delete(tell);
  }, []);
  const open = useCallback((next: PanelKind, width?: number, height?: number) => {
    heard.current = true;
    setKind(next);
    return deskBall.panel(next, width, height);
  }, []);
  return [kind, open];
}

/** 界面用中文还是英文。预览时地址里写的优先。 */
export function useBallZh(): boolean {
  const { locale } = useTranslation();
  const asked = desktop ? '' : query.get('locale') || query.get('lang') || '';
  return asked ? asked.startsWith('zh') : locale === 'zh-CN';
}

/* -- 模组方案 ---------------------------------------------------------------- */

interface PresetNames {
  names: string[];
  current: string;
}

const readNames = (installationId: string): PresetNames =>
  desktop
    ? { names: installationId ? readPresets(installationId).map((preset) => preset.name) : [], current: installationId ? readCurrentPresetName(installationId) : '' }
    : { names: query.get('presets') === '0' || !installationId ? [] : ['日常开黑', '直播', '纯净'], current: '日常开黑' };

/** 连着点几下只换最后那一个，主窗口要一个个改开关，不能点一下改一遍。 */
const SETTLE_MS = 600;
/** 主窗口换好以后才会记下名字。一直没记下就是没换成，写回原来的。 */
const GIVE_UP_MS = 15_000;

/** 现在用的方案，和换成下一个。方案存在本机，主窗口改了这里会收到通知。 */
export function usePresets(installationId: string) {
  const [stored, setStored] = useState(() => readNames(installationId));
  const [wanted, setWanted] = useState('');
  const waiting = useRef('');
  /** 已经交给主窗口、还没记下来的那个，没有时就是现在用的。 */
  const settled = useRef('');

  useEffect(() => {
    const read = () => setStored(readNames(installationId));
    read();
    const onStorage = ({ key }: StorageEvent) => {
      if (key === null || key === presetStorageKey(installationId) || key === presetCurrentKey(installationId)) read();
    };
    window.addEventListener('storage', onStorage);
    window.addEventListener('focus', read);
    return () => {
      window.removeEventListener('storage', onStorage);
      window.removeEventListener('focus', read);
    };
  }, [installationId]);

  /** 还没交给主窗口的，现在就交。 */
  const settle = useCallback(() => {
    const name = waiting.current;
    waiting.current = '';
    // 转了一圈又回到原来那个，不用换。
    if (!name || name === settled.current) return;
    settled.current = name;
    void deskBall.ask('preset', name);
  }, []);

  useEffect(() => {
    if (!wanted) return;
    const ask = setTimeout(settle, SETTLE_MS);
    const giveUp = desktop
      ? setTimeout(() => {
          // 没换成的那个还可以再点一次。
          settled.current = readNames(installationId).current;
          setWanted('');
        }, GIVE_UP_MS)
      : 0;
    return () => {
      clearTimeout(ask);
      clearTimeout(giveUp);
    };
  }, [wanted, settle, installationId]);
  useEffect(() => settle, [settle]);
  useEffect(() => {
    settled.current = stored.current;
    setWanted((name) => (name === stored.current ? '' : name));
  }, [stored]);

  const { names } = stored;
  const name = wanted || (names.includes(stored.current) ? stored.current : '');
  return {
    names,
    name,
    /** 只有一个、又正用着它，就没有可换的。 */
    alone: names.length === 1 && name === names[0],
    next: () => {
      const to = names[(names.indexOf(name) + 1) % names.length];
      waiting.current = to;
      setWanted(to);
    },
    settle,
  };
}
