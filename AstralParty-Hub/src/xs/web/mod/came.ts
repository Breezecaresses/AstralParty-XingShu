import { useCallback, useEffect, useMemo, useRef } from 'react';
import { useLocation, useNavigate } from 'react-router-dom';

/** 怎么来到这个模组的。跟着地址一起记在浏览器历史里，刷新以后还在。 */
export interface Came {
  /** 从首页的哪儿点开的：棋盘上，还是下面的清单里。 */
  from?: 'board' | 'list';
  /** 首页是历史里的第几条。点开的那一刻还不知道，到了介绍页再算。 */
  home?: number;
  /** 从别的介绍页换过来的。 */
  turned?: boolean;
  /** 管理页用：点“管理这个模组”的那一页是历史里的第几条。 */
  look?: number;
  /** 管理页用：从账号页的“我的模组”点进来的，那一页是第几条。 */
  mine?: number;
}

/** 历史里现在这一条是第几条、叫什么：路由库记在里面，整页重新载入以后也还在。 */
const entry = () => (window.history.state ?? {}) as { idx?: number; key?: string };

/**
 * - here：这一页是历史里的第几条。
 * - stay：在同一个模组的介绍页和管理页之间来回，链接带上它。
 * - next：换到别的模组，链接带上它。
 *
 * 首页记的是第几条，不是退几步：不管中间换过几个模组、去过几次管理页，“首页”都一次退回原来那一条，搜索、位置和选中的都还在。
 */
export function useCame(): { came: Came; here?: number; stay: Came; next: Came } {
  const { key, state } = useLocation();
  // 点了链接以后，历史马上就变，这一页随后才换掉。所以每一条只在刚画出来时算一次，那时两边是对得上的。
  return useMemo(() => {
    const came = (state as Came | null) ?? {};
    const { idx, key: now = 'default' } = entry();
    const here = now === key ? idx : undefined;
    const home = came.home ?? (came.from && here ? here - 1 : undefined);
    const stay: Came = home === undefined ? {} : { from: came.from, home };
    return { came: { ...came, home }, here, stay, next: { ...stay, turned: true } };
  }, [key, state]);
}

/** 退回历史里的第 spot 条。连点两下不会多退；退不动（浏览器只留最近五十条）就改为打开 to。 */
export function useBackTo(): (spot: number, to: string) => void {
  const navigate = useNavigate();
  const { key } = useLocation();
  /** 正在退。到了别的一条，或者这一页没有了，才能再点。 */
  const going = useRef(0);
  useEffect(() => () => {
    window.clearTimeout(going.current);
    going.current = 0;
  }, [key]);
  return useCallback((spot, to) => {
    if (going.current) return;
    const from = window.location.href;
    navigate(Math.min(-1, spot - (entry().idx ?? 0)));
    going.current = window.setTimeout(() => {
      // 地址已经换了的，是那一页的代码还没有取到，接着等。
      if (window.location.href !== from) return;
      going.current = 0;
      navigate(to, { viewTransition: true });
    }, 400);
  }, [navigate]);
}
