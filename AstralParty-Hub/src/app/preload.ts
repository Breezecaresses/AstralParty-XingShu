import { matchRoutes, type RouteObject } from 'react-router-dom';

let take: (pathname: string) => void = () => {};

/** 接下来多半要去的那一页，趁空闲先把代码取好。写站内地址，不带网站前缀，比如 /dashboard。 */
export const preloadPage = (pathname: string) => take(pathname);

/**
 * 指到、按到或用键盘走到一个站内链接时，先把那一页的代码取好，点下去就能直接换过去。
 * 只取代码，不读数据；开着省流量模式的不提前取。
 */
export function preloadOnIntent({ routes, basename }: { routes: RouteObject[]; basename?: string }): () => void {
  const asked = new Set<RouteObject>();
  // 棋盘和清单重复指向同一批地址。只记静态路由匹配，不缓存请求、参数或加载结果。
  const recent = new Map<string, RouteObject[]>();
  const code = (pathname: string, base?: string) => {
    const { connection } = navigator as Navigator & { connection?: { saveData?: boolean } };
    if (document.hidden || navigator.onLine === false || connection?.saveData) return;
    const key = base ? base + '|' + pathname : '|' + pathname;
    let matched = recent.get(key);
    if (!matched) {
      matched = (matchRoutes(routes, pathname, base) ?? []).map(({ route }) => route);
      if (recent.size >= 128) recent.delete(recent.keys().next().value!);
      recent.set(key, matched);
    }
    for (const route of matched) {
      if (typeof route.lazy !== 'function' || asked.has(route)) continue;
      asked.add(route);
      // 没取到也不要紧：点下去时再取。样式没取到的不会再取第二次，那时改成整页重新载入（见 router.tsx 的 whole）。
      route.lazy().catch(() => asked.delete(route));
    }
  };
  const want = ({ target }: Event) => {
    const link = target instanceof Element ? target.closest<HTMLAnchorElement>('a[href]') : null;
    if (link && link.origin === window.location.origin) code(link.pathname, basename);
  };
  const local = (pathname: string) => code(pathname);
  take = local;
  const kinds = ['pointerover', 'touchstart', 'focusin'] as const;
  kinds.forEach((kind) => document.addEventListener(kind, want, { passive: true }));
  return () => {
    kinds.forEach((kind) => document.removeEventListener(kind, want));
    if (take === local) take = () => {};
  };
}
