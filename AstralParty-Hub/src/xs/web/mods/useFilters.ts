import { useCallback, useEffect, useRef, useState } from 'react';
import { useLocation, useNavigate, useNavigation } from 'react-router-dom';
import { readFilters, writeFilters, type ModFilters } from './filters';

const read = (search: string) => readFilters(new URLSearchParams(search));

/** 离开时正在搜什么、只看哪些。按浏览器历史里的哪一条记，回到同一条才照它恢复。 */
const left = new Map<string, ModFilters>();

/**
 * 这一页正在搜什么、只看哪些。首页的棋盘和清单共用一份；作者的主页也用它。
 *
 * 页面先变，地址随后跟上（可以收藏、可以发给别人）：打字时每个字都等地址写好再动，手快的人会丢字。
 * 地址从别处变了（点了带筛选的链接，点了顶栏的“模组”），就照地址来。
 */
export function useFilters(): readonly [ModFilters, (change: Partial<ModFilters>) => void] {
  const { key, pathname, search } = useLocation();
  const navigate = useNavigate();
  const going = useNavigation().location;
  // 正要去别的页面：这时再改地址，会把那次换页打断。
  const leaving = going !== undefined && going.pathname !== pathname;

  const [filters, setFilters] = useState(() => left.get(key) ?? read(search));
  /** 上次见到的地址，和自己写出去的那个。 */
  const [seen, setSeen] = useState(search);
  const [sent, setSent] = useState(search);
  if (seen !== search) {
    setSeen(search);
    if (sent !== search) {
      setSent(search);
      setFilters(read(search));
    }
  }

  useEffect(() => {
    const query = writeFilters(new URLSearchParams(sent), filters).toString();
    const next = query && `?${query}`;
    if (leaving || new URLSearchParams(sent).toString() === query) return undefined;
    const here = window.location.pathname;
    const write = () => {
      // 字刚停下就按了浏览器的返回：地址已经是上一页的，不能把搜索词写到那里去。
      if (window.location.pathname !== here) return;
      setSent(next);
      navigate({ search: next }, { replace: true, preventScrollReset: true });
    };
    // 字停一会儿再写，别的马上写。
    const timer = window.setTimeout(write, read(sent).q === filters.q ? 0 : 300);
    return () => window.clearTimeout(timer);
  }, [filters, leaving, navigate, sent]);

  // 离开时记下来：字还没来得及写进地址，回来时也还在。
  const last = useRef({ key, now: filters });
  useEffect(() => {
    last.current = { key, now: filters };
  }, [filters, key]);
  useEffect(() => () => {
    left.set(last.current.key, last.current.now);
  }, []);

  const change = useCallback((next: Partial<ModFilters>) => setFilters((old) => ({ ...old, ...next })), []);
  return [filters, change];
}
