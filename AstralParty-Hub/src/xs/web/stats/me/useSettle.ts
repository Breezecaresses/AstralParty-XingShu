import { useCallback, useEffect, useState } from 'react';
import { analyzeReplaySummaryById, type ReplaySummaryReport } from '../../../../shared/webCloudClient';
import { missOf, type Miss } from './facts';

/** 看过的结算。从回放、别人的战绩退回来时马上有。 */
let read: ReadonlyMap<string, ReplaySummaryReport> = new Map();
const MOST = 24;

/** 一局四个人的结算，点开才去读：服务器要把整局回放解析一遍。空的不读；收起、换一局、离开，正在读的就不要了。 */
export function useSettle(id: string): { read: ReadonlyMap<string, ReplaySummaryReport>; report?: ReplaySummaryReport; miss: Miss | null; again: () => void } {
  const [all, setAll] = useState(read);
  const [turn, setTurn] = useState<{ id: string; n: number; miss: Miss | null }>({ id, n: 0, miss: null });
  if (turn.id !== id) setTurn({ id, n: 0, miss: null });
  const report = all.get(id);
  const done = Boolean(report);

  useEffect(() => {
    if (!id || done) return undefined;
    const stop = new AbortController();
    analyzeReplaySummaryById(id, 'cn', stop.signal).then(
      (found) => {
        if (stop.signal.aborted) return;
        read = new Map([...read].slice(1 - MOST)).set(id, found);
        setAll(read);
      },
      (error: unknown) => {
        if (!stop.signal.aborted) setTurn((old) => (old.id === id ? { ...old, miss: missOf(error, Date.now()) } : old));
      },
    );
    return () => stop.abort();
  }, [id, done, turn.n]);

  const again = useCallback(() => setTurn((old) => ({ ...old, n: old.n + 1, miss: null })), []);
  return { read: all, report, miss: turn.id === id ? turn.miss : null, again };
}
