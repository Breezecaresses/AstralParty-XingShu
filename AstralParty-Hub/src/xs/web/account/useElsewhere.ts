import { useEffect, useMemo, useRef, useState } from 'react';
import { platformSessionGeneration, usePlatformAccount } from '../../../shared/platformAccountClient';
import type { WorkshopModItem } from '../../../shared/workshopClient';
import { readDetail } from '../mod/readDetail';
import { soundItems } from '../mods/soundItems';

/** 同时问几个。 */
const AT_ONCE = 3;

/** missing 是没有这个模组，failed 是没有读到。 */
type Answer = WorkshopModItem | 'missing' | 'failed';

/** 问过的先记着，看完介绍回来不用重新问。没有读到的下次再问。 */
let kept: { who: number; answers: ReadonlyMap<string, Answer> } = { who: -1, answers: new Map() };

/** 收藏过、公开清单里却没有的：有的改成了凭链接访问，有的已经下架。手上只有编号，是什么要一个一个去问。 */
export function useElsewhere(ids: readonly string[]) {
  const { token } = usePlatformAccount();
  const who = platformSessionGeneration();
  const [answers, setAnswers] = useState<ReadonlyMap<string, Answer>>(() => new Map(kept.who === who ? [...kept.answers].filter(([, answer]) => answer !== 'failed') : []));
  const queue = useRef({ latest: answers, active: new Map<string, AbortController>(), waiting: [] as string[] });
  useEffect(() => {
    kept = { who, answers };
  }, [answers, who]);

  // 换账号时 AccountPage 会重新挂载。离开或更换凭据时，连尚未完成的请求也一并撤回。
  useEffect(() => {
    const { active } = queue.current;
    return () => {
      active.forEach((request) => request.abort());
      active.clear();
    };
  }, [token, who]);

  useEffect(() => {
    const work = queue.current;
    const { active } = work;
    const needed = new Set(ids);
    for (const [id, request] of active) {
      if (needed.has(id)) continue;
      active.delete(id);
      request.abort();
    }
    // 排序变化只影响还没问的部分。所有轮次共用三个位置，先放进去的先问。
    work.waiting = [...needed].filter((id) => id && !work.latest.has(id) && !active.has(id)).reverse();
    const fill = () => {
      while (active.size < AT_ONCE && work.waiting.length) {
        const id = work.waiting.pop()!;
        const request = new AbortController();
        active.set(id, request);
        // 服务异常返回空正文等情况也要释放位置，避免后面的收藏一直等下去。
        void readDetail(id, token, undefined, request.signal)
          .catch(() => ({ item: null, problem: 'failed' as const }))
          .then(({ item, problem }) => {
            if (active.get(id) !== request || who !== platformSessionGeneration()) return;
            active.delete(id);
            const answer: Answer = soundItems(item && [item])[0] ?? (problem || 'missing');
            work.latest = new Map(work.latest).set(id, answer);
            setAnswers(work.latest);
            fill();
          });
      }
    };
    fill();
  }, [ids, token, who]);

  // 已取消收藏的行可以原地点回来，仍保留已读内容。状态只算当前还在问的编号。
  const items = useMemo(() => [...answers.values()].filter((answer): answer is WorkshopModItem => typeof answer === 'object'), [answers]);
  return useMemo(() => {
    const gone: string[] = [];
    let failed = 0, waiting = false;
    for (const id of ids) {
      const answer = answers.get(id);
      if (answer === 'missing') gone.push(id);
      else if (answer === 'failed') failed++;
      else if (!answer) waiting = true;
    }
    return { items, gone, failed, waiting };
  }, [answers, ids, items]);
}
