import { useCallback, useEffect, useRef } from 'react';
import { fetchPluginFeedback, platformSessionGeneration, usePlatformAccount, type PluginFeedbackItem } from '../../../shared/platformAccountClient';
import { hasNews, whoOf } from '../../feedback/facts';
import { askMine, claimMine, readMine, takeMine } from '../../feedback/useMine';
import { useWindowReturn } from '../useWindowReturn';
import { feedbackDesk } from './feedbackDesk';
import { leftToAsk } from './news';

/** 启动器打开这么久以后才去读：刚打开时要读的东西多，不跟它们抢。 */
const SETTLE = 6000;
/** 窗口回到前面时，离上次读过这么久才再读一次。 */
const GAP = 30 * 60_000;

/**
 * 自己写过的反馈有没有新进展，有就让小猫亮起来。
 * 只在这台电脑记着自己写过时才去读，没有写过的人一次请求都不发。
 */
export function useFeedbackNews() {
  const who = whoOf(usePlatformAccount());
  const login = platformSessionGeneration();
  const now = useRef(who);
  const reading = useRef(false);

  const check = useCallback(async () => {
    const mine = who === null ? [] : readMine(who);
    if (who === null || !mine.length || reading.current) return;
    reading.current = true;
    /** 换了账号，晚到的不要。 */
    const take = (items: readonly PluginFeedbackItem[]) => {
      const next = takeMine(who, items);
      if (now.current === who) feedbackDesk.setNews(next.some(hasNews));
    };
    try {
      // 多半就在最新的一页里，先一次读完，剩下的再一条一条问。
      const { items } = await fetchPluginFeedback();
      take(items);
      for (const one of leftToAsk(mine, items)) {
        if (now.current !== who) break;
        const item = await askMine(one);
        if (item) take([item]);
      }
    } catch {
      // 没有读到就等下一次，不打扰人。
    } finally {
      reading.current = false;
    }
  }, [who]);

  useEffect(() => {
    now.current = who;
    if (who === null) return undefined;
    // 账号没有读到时写的，这时才知道是谁的。面板可能已经关掉了，所以在这里也认一次。
    claimMine(who, login);
    // 上次读到、还没有看过的，不用等。
    feedbackDesk.setNews(readMine(who).some(hasNews));
    let idle = 0;
    const timer = window.setTimeout(() => {
      idle = window.requestIdleCallback(() => void check(), { timeout: SETTLE });
    }, SETTLE);
    return () => {
      window.clearTimeout(timer);
      window.cancelIdleCallback(idle);
    };
  }, [who, login, check]);

  useWindowReturn(() => void check(), GAP);
}
