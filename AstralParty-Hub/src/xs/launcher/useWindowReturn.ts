import { useEffect, useRef } from 'react';

/**
 * 用户离开星枢窗口再回来时，叫一次 callback。
 *
 * 星枢显示的很多东西其实是“游戏文件夹里现在有什么”：用户可能刚在资源管理器里放了文件，
 * 在游戏里用悬浮球开关了模组，或者游戏自己更新了。回到窗口时重新读一遍，页面才不会说旧话。
 * minGapMs 之内只读一次，免得来回切窗口时反复打扰后端。
 */
export function useWindowReturn(callback: () => void, minGapMs = 2000) {
  const saved = useRef(callback);
  saved.current = callback;

  useEffect(() => {
    if (typeof window === 'undefined' || typeof document === 'undefined') return;
    let last = Date.now();
    const fire = () => {
      if (document.hidden) return;
      const now = Date.now();
      if (now - last < minGapMs) return;
      last = now;
      saved.current();
    };
    window.addEventListener('focus', fire);
    document.addEventListener('visibilitychange', fire);
    return () => {
      window.removeEventListener('focus', fire);
      document.removeEventListener('visibilitychange', fire);
    };
  }, [minGapMs]);
}
