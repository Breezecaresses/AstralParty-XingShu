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
  const latest = useRef(answers);
  useEffect(() => {
    latest.current = answers;
    kept = { who, answers };
  }, [answers, who]);

  const list = ids.join('\n');
  useEffect(() => {
    let over = false;
    const line = list.split('\n').filter((id) => id && !latest.current.has(id));
    const ask = async () => {
      for (let id = line.shift(); id && !over; id = line.shift()) {
        const at = id;
        const { item, problem } = await readDetail(at, token);
        if (over) return;
        const answer: Answer = soundItems(item && [item])[0] ?? (problem || 'missing');
        setAnswers((old) => new Map(old).set(at, answer));
      }
    };
    for (let i = 0; i < AT_ONCE; i += 1) void ask();
    return () => {
      over = true;
    };
  }, [list, token]);

  return {
    /** 问到了是什么的，已经取消收藏的也还在里面。 */
    items: useMemo(() => [...answers.values()].filter((answer): answer is WorkshopModItem => typeof answer === 'object'), [answers]),
    /** 已经没有了的，只剩编号。 */
    gone: ids.filter((id) => answers.get(id) === 'missing'),
    /** 没有读到的有几个。 */
    failed: ids.filter((id) => answers.get(id) === 'failed').length,
    waiting: ids.some((id) => !answers.has(id)),
  };
}
