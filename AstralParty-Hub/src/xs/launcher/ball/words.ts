import type { DeskBallState } from './useDeskBall';

/** 球边上那条提示写什么。hot 是要人去点的那一种，整条都能点。 */
export interface Tip {
  title: string;
  lines: string[];
  hot?: boolean;
}

/** 正在启动、轮到自己这两种不等鼠标停上来，自己就出来。 */
export const speaksUp = (state: DeskBallState) => state.phase === 'starting' || state.turn;

export function tipOf(state: DeskBallState, zh: boolean): Tip {
  if (state.turn) return { title: zh ? '轮到你行动了' : 'It is your turn', lines: [zh ? '点这里回到游戏' : 'Click to go back to the game'], hot: true };
  if (state.phase === 'starting') return { title: zh ? '正在启动游戏' : 'Starting the game', lines: [] };
  const click =
    state.phase === 'unlinked'
      ? zh ? '回到游戏' : 'back to the game'
      : state.phase === 'idle'
        ? zh ? '启动游戏、常用开关' : 'start the game, quick switches'
        : zh ? '回到游戏、常用开关' : 'back to the game, quick switches';
  return {
    title: zh ? '星枢' : 'XingShu',
    lines: zh ? [`左键：${click}`, '右键：打开星枢'] : [`Left click: ${click}`, 'Right click: open XingShu'],
  };
}

export function titleOf(state: DeskBallState, zh: boolean): string {
  if (state.phase === 'idle' || state.phase === 'starting') return zh ? '吉星派对' : 'Astral Party';
  if (state.inMatch && state.phase !== 'unlinked') return zh ? '对局进行中' : 'Match in progress';
  return zh ? '游戏正在运行' : 'Game is running';
}

const SWITCHES_EN: Record<string, string> = {
  'game-speed': 'Game speed',
  'knockback-preview': 'Knockback odds',
  'hand-monitor': "Teammates' hands",
  'hand-organizer': 'Hand organizer',
};
/** 常用开关叫什么。名字是游戏里发来的，只有中文，默认的那四个另备一份英文。 */
export const switchName = (id: string, name: string, zh: boolean) => (zh ? name : SWITCHES_EN[id] || name);
