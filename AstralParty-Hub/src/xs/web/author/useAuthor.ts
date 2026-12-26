import { useCallback, useEffect, useMemo, useState } from 'react';
import type { PublicAuthorProfile } from '../../../shared/platformAccountClient';
import type { WorkshopModItem } from '../../../shared/workshopClient';
import { useCatalog } from '../mods/catalog';
import { soundItems } from '../mods/soundItems';
import { read, type Problem } from '../read';
import { nameFrom, worksOf } from './who';

interface Loaded {
  author: PublicAuthorProfile;
  items: readonly WorkshopModItem[];
}

/** 看过的作者。返回时马上就有，滚动的位置才回得去；同时照样去读最新的。 */
const seen = new Map<string, Loaded>();

const text = (value: unknown) => (typeof value === 'string' ? value : '');

/** 一位作者的资料和他发布的模组。key 是地址里写的那一段；换了作者要重新挂一次。 */
export function useAuthor(key: string) {
  const at = key.toLowerCase();
  const { items: all } = useCatalog();
  const [loaded, setLoaded] = useState(() => seen.get(at) ?? null);
  const [problem, setProblem] = useState<Problem>('');
  const [busy, setBusy] = useState(true);
  const [round, setRound] = useState(0);

  useEffect(() => {
    let gone = false;
    setBusy(true);
    void read<{ author?: PublicAuthorProfile; items?: WorkshopModItem[] }>(`/api/platform/authors/${encodeURIComponent(key)}`).then(({ data, problem: why }) => {
      if (gone) return;
      const author = data?.author;
      setBusy(false);
      setProblem(why || (author ? '' : 'failed'));
      if (author) {
        const next = { author: { ...author, displayName: text(author.displayName) || text(author.username) }, items: soundItems(data.items) };
        seen.set(at, next);
        setLoaded(next);
      } else if (why === 'missing') {
        seen.delete(at);
        setLoaded(null);
      }
    });
    return () => {
      gone = true;
    };
  }, [at, key, round]);

  const items = useMemo(() => loaded?.items ?? worksOf(all, key), [all, key, loaded]);
  return {
    author: loaded?.author ?? null,
    items,
    name: loaded?.author.displayName || nameFrom(items, !problem),
    problem,
    busy,
    again: useCallback(() => setRound((n) => n + 1), []),
  };
}
