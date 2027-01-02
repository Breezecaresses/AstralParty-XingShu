import type { GameAccountService } from './gameAccountService.ts';
import type { AutoFollowService } from './autoFollowService.ts';
import type { RuntimeSession } from '../types/runtimeSession.ts';

/**
 * 不打开观战页时，自己的小号也跟着主账号进房，手牌才送得到游戏里。
 *
 * 不用 serialRefresh：启动器收进托盘以后页面算隐藏，它会停下，而这时正是在打对局。
 */

type Accounts = Pick<GameAccountService, 'getBindings' | 'subscribe'>;
type Follow = Pick<AutoFollowService, 'setUnattended' | 'setExecutionMode' | 'updateRuntimeSessions'>;

/** 观战方式选的是不是“自己的小号”。和 useSpectatorState 的 setAccountMode 读写同样的两处，先看这次打开的，再看上次留下的。 */
export function ownAltChosen(): boolean {
  try {
    const mode = [sessionStorage.getItem('xingshu_spectator_selected_mode'), localStorage.getItem('xingshu.spectator.accountMode')]
      .find((value) => value === 'USER_OWNED' || value === 'XINGSHU_MANAGED');
    return mode === 'USER_OWNED';
  } catch {
    return false;
  }
}

/** 主账号和小号的记录只存在页面这边，后端每次启动都是空的。启动时、记录变了以后交给它一次，没交成才再试。 */
export function keepAccountsSent(accounts: Accounts, read: () => Promise<unknown>, retry = 5000): () => void {
  const now = () => JSON.stringify(accounts.getBindings().map(({ role, platformId, playerId }) => [role, platformId, playerId]));
  let sent: string | undefined;
  let busy = false;
  let stopped = false;
  let wait = retry;
  let timer: ReturnType<typeof setTimeout> | undefined;

  async function send(): Promise<void> {
    if (stopped || busy) return;
    clearTimeout(timer);
    const mine = now();
    // “上次见到的时间”每分钟也会改一次记录，那不用再交。
    if (mine === sent) return;
    busy = true;
    try {
      await read();
      sent = mine;
      wait = retry;
    } catch {
      if (!stopped) timer = setTimeout(send, wait);
      wait = Math.min(wait * 2, 60_000);
    } finally {
      busy = false;
    }
    if (sent === mine) void send();
  }

  const off = accounts.subscribe(() => void send());
  void send();
  return () => {
    stopped = true;
    clearTimeout(timer);
    off();
  };
}

/**
 * 记了主账号和小号、又选了用自己的小号时，隔一会儿看一次两边的游戏，交给自动跟随。
 * 没记录小号就不计时，等记录变化；改用托管账号时只看一眼选择，不读游戏。
 * kick 给后端的事件用：窗口隐藏久了，计时会被系统放慢，有变化时靠它马上看一次。
 */
export function startAltFollow({ accounts, chosen, read, follow, every = 2000, gap = 1000 }: {
  accounts: Accounts;
  chosen: () => boolean;
  read: () => Promise<RuntimeSession[]>;
  follow: Follow;
  every?: number;
  /** 事件来得再密，两次之间也至少隔这么久。 */
  gap?: number;
}): { kick: () => void; stop: () => void } {
  let running = false;
  let again = false;
  let stopped = false;
  let active = false;
  let last = -Infinity;
  let timer: ReturnType<typeof setTimeout> | undefined;

  const recorded = () => {
    const roles = accounts.getBindings().map((binding) => binding.role);
    return roles.includes('MAIN') && roles.includes('USER_SPECTATOR');
  };
  const pause = () => {
    if (!active) return;
    active = false;
    follow.setExecutionMode('PAUSED');
  };
  const plan = (delay: number) => {
    clearTimeout(timer);
    timer = setTimeout(run, delay);
  };

  async function run(): Promise<void> {
    if (stopped || running) return;
    clearTimeout(timer);
    if (!recorded()) {
      pause();
      return;
    }
    if (!chosen()) {
      pause();
      return plan(every);
    }
    running = true;
    again = false;
    last = Date.now();
    try {
      const sessions = await read();
      // 读的时候可能刚打开观战页，或者改了选择，这一份就不归这里管了。
      if (!stopped) {
        if (recorded() && chosen()) {
          active = true;
          follow.setExecutionMode('USER_OWNED');
          follow.updateRuntimeSessions(sessions.filter((session) => session.status !== 'DISCONNECTED'));
        } else {
          pause();
        }
      }
    } catch (error) {
      console.warn('[AltFollow] Could not read the running games', error);
    } finally {
      running = false;
    }
    if (!stopped) plan(again ? gap : every);
  }

  const kick = () => {
    if (stopped) return;
    if (running) again = true;
    else if (Date.now() - last >= gap) void run();
    else plan(gap - (Date.now() - last));
  };

  follow.setUnattended(true);
  const off = accounts.subscribe(kick);
  void run();
  return {
    kick,
    stop() {
      if (stopped) return;
      stopped = true;
      clearTimeout(timer);
      off();
      follow.setUnattended(false);
    },
  };
}
