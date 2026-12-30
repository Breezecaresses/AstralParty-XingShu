import { useEffect, useRef, useSyncExternalStore } from 'react';
import { createPluginFeedback, fetchPluginFeedback, getPlatformAccountSnapshot, subscribePlatformAccount, type PluginFeedbackItem } from '../../shared/platformAccountClient.ts';
import { dropDraft, freeDraft, hasWords, meNow, readDraft, sameWho, type Me } from './draft.ts';
import { justSent, mayHaveSent, type FeedbackDraft } from './facts.ts';
import { addMine } from './useMine.ts';

/** 提交到哪一步了。放在面板外面：提交的途中关掉面板，重新打开还看得到结果，也不会再交一次。 */
export interface Sending {
  at: 'none' | 'busy' | 'sent' | 'failed';
  /** 谁交的。 */
  by: Me;
  /** 为什么没有成功。 */
  reason?: unknown;
  /** 没有等到答复，说不准服务器有没有收下。 */
  unsure?: boolean;
}

/** 没有等到答复时，去清单里找一遍最多等多少毫秒。 */
const FIND_LIMIT = 8000;

let now: Sending = { at: 'none', by: meNow() };
/** 只认最后交的那一次。 */
let turn = 0;
const listeners = new Set<() => void>();
const set = (next: Sending) => {
  now = next;
  listeners.forEach((tell) => tell());
};
const clear = () => {
  turn += 1;
  set({ at: 'none', by: meNow() });
};

/** 草稿已经不给现在的人看了，就不说没有成功：点“接着写”是空的。 */
const hushLost = () => { if (now.at === 'failed' && !hasWords(readDraft().draft)) clear(); };

// 换成另一个账号：上一个人交得怎么样和他没有关系。没有登录时交的，归第一个登录的人。
subscribePlatformAccount(() => {
  const me = meNow();
  if (now.at === 'none' || now.by === me) return;
  if (me.guest) hushLost();
  // 已经登录回来了，不再叫他重新登录。写的字还在。
  else if ((now.reason as { status?: number } | undefined)?.status === 401) clear();
  else if (now.by.guest || sameWho(now.by, me)) set({ ...now, by: me });
  else clear();
});

export const sendingNow = () => now;

/** “已提交”看过了，不再写着。 */
export const hushSent = () => { if (now.at === 'sent') clear(); };
/** 没有成功的原因看过了，不再写着。返回 true 是说不准有没有交上去，回到清单要重读：服务器可能刚刚才收下。 */
export const hushFailed = (): boolean => {
  if (now.at !== 'failed') return false;
  const { unsure = false } = now;
  clear();
  return unsure;
};

type Report = Parameters<typeof createPluginFeedback>[0];

/** 去清单里找刚写的那一条。没有找到、没有读到都是空的。 */
async function findSent(report: Report, since: number, by: Me): Promise<PluginFeedbackItem | undefined> {
  // 途中换了账号，现在的人看不出哪一条是他写的。
  if (meNow().login !== by.login) return undefined;
  try {
    const { items } = await fetchPluginFeedback({ q: report.title, limit: 10, within: FIND_LIMIT });
    if (meNow().login !== by.login) return undefined;
    return justSent(items, report, { since: since / 1000, now: Date.now() / 1000, uid: getPlatformAccountSnapshot().user?.uid ?? null });
  } catch {
    return undefined;
  }
}

/** 交上去。还有一条没有交完时不会再交。words 是交的那一份草稿，交好了就不再留着。 */
export async function sendFeedback(report: Report, words: FeedbackDraft): Promise<void> {
  if (now.at === 'busy') return;
  const by = meNow();
  turn += 1;
  const mine = turn;
  const end = (next: Omit<Sending, 'by'>) => { if (mine === turn) set({ ...next, by: now.by }); };
  set({ at: 'busy', by });
  const since = Date.now();
  // 本来就没有连上网的，一定没有交上去。
  const offline = typeof navigator !== 'undefined' && navigator.onLine === false;
  let item: PluginFeedbackItem | undefined;
  try {
    ({ item } = await createPluginFeedback(report));
  } catch (reason) {
    const unsure = !offline && mayHaveSent(reason);
    item = unsure ? await findSent(report, since, by) : undefined;
    if (!item) {
      if ((reason as { status?: number }).status === 401) freeDraft(words);
      end({ at: 'failed', reason, unsure });
      hushLost();
      return;
    }
  }
  if (item?.id) {
    // 途中账号读到了，就直接记到他名下。
    const me = meNow();
    const id = by.id || (me.login === by.login ? me.id : '');
    addMine(by.guest ? 'guest' : id || null, by.login, item);
  }
  dropDraft(words);
  end({ at: 'sent' });
}

const subscribe = (tell: () => void) => {
  listeners.add(tell);
  return () => { listeners.delete(tell); };
};

/** 提交到哪一步了。onDone：开着的时候等到了结果，叫一次。 */
export function useSending(onDone?: (done: Sending) => void): Sending {
  const sending = useSyncExternalStore(subscribe, sendingNow, sendingNow);
  const done = useRef(onDone);
  useEffect(() => {
    done.current = onDone;
  });
  const last = useRef(sending.at);
  useEffect(() => {
    const before = last.current;
    last.current = sending.at;
    if (before === 'busy' && (sending.at === 'sent' || sending.at === 'failed')) done.current?.(sending);
  }, [sending]);
  return sending;
}
