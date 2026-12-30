import { useSyncExternalStore } from 'react';
import { getPlatformAccountSnapshot, platformSessionGeneration, subscribePlatformAccount } from '../../shared/platformAccountClient.ts';
import { EMPTY_FEEDBACK, type FeedbackDraft } from './facts.ts';

/** 写到一半的留着，关掉再打开还在。换成另一个账号就不留，见 sees。 */

/** 现在是谁。id 是账号编号，登录了还没有读到时是空的；login 是第几次登录，换一次就变，不用拿出登录凭据也分得清。 */
export interface Me {
  guest: boolean;
  id: string;
  login: number;
}

let me: Me = { guest: true, id: '', login: 0 };

export function meNow(): Me {
  const { token, user } = getPlatformAccountSnapshot();
  const next = { guest: !token, id: String(user?.id ?? ''), login: platformSessionGeneration() };
  // 没变时还是原来的那一个，界面不用重画。
  if (next.guest !== me.guest || next.id !== me.id || next.login !== me.login) me = next;
  return me;
}

export const useMe = () => useSyncExternalStore(subscribePlatformAccount, meNow, meNow);

/** 两次都登录了，是不是同一个账号。账号没有读到时，只有同一次登录才算。 */
export const sameWho = (a: Me, b: Me) => a.login === b.login || (a.id !== '' && a.id === b.id);

export interface Kept {
  draft: FeedbackDraft;
  /** 版本是自己改过的，不再替人换。 */
  ownVersion: boolean;
  /** 没有登录时填的昵称，没有动过是空的。 */
  nick: string | null;
  /** 哪个账号在写。空的是没有登录时写的，还没有人登录。 */
  owner: Me | null;
  /** 没有登录的人能不能接着写：没有登录时写的，或者写着写着登录过期了。 */
  guest: boolean;
}

export const EMPTY_KEPT: Kept = { draft: EMPTY_FEEDBACK, ownVersion: false, nick: null, owner: null, guest: true };

/** 标题和说明都空着的，不算写过。 */
export const hasWords = ({ title, detail }: Pick<FeedbackDraft, 'title' | 'detail'>) => Boolean(title.trim() || detail.trim());

/**
 * 这一份能不能给现在的人看。草稿归谁只在这里判断，从上往下，先对上的算：
 * yes 接着写；wait 先不给看，也不清，等知道是谁再说；never 是另一个账号，清掉，联系方式也在里面。
 */
export function sees({ owner, guest }: Pick<Kept, 'owner' | 'guest'>, now: Me): 'yes' | 'wait' | 'never' {
  // 没有登录时写的，归第一个登录的人。
  if (!owner) return 'yes';
  // 登录过期的接着写；不知道是不是自己退出的，等他登录回来。
  if (now.guest) return guest ? 'yes' : 'wait';
  if (sameWho(owner, now)) return 'yes';
  // 别的标签页登录了，这边先知道登录了，再知道是谁。
  return owner.id && !now.id ? 'wait' : 'never';
}

/** 几份里给现在的人看的那一份：写了字的在前。一份也没有就是空的。 */
export function pick(all: readonly Kept[], now: Me): Kept {
  const his = all.filter((one) => sees(one, now) === 'yes');
  return his.find((one) => hasWords(one.draft)) ?? his[0] ?? EMPTY_KEPT;
}

/** 有人登录了：看得到的归他。看不到的，以后没有登录的人也不能看，那可能是另一个人。 */
export const claimed = (one: Kept, now: Me): Kept =>
  now.guest || one === EMPTY_KEPT ? one : { ...one, owner: sees(one, now) === 'yes' ? now : one.owner, guest: false };

/** 正在写的那一份，和先不给看的。分开放：没有登录的人另写一份，不会盖掉先不给看的。 */
let kept = EMPTY_KEPT;
let aside: readonly Kept[] = [];
/** 开着几个表单。 */
let writing = 0;

/** 按现在是谁重新分一遍。change 是分以前要改的。 */
function sort(change: (one: Kept) => Kept = (one) => one): void {
  const now = meNow();
  const all = [kept, ...aside].filter((one) => hasWords(one.draft)).map(change)
    .filter((one) => sees(one, now) !== 'never').map((one) => claimed(one, now));
  kept = pick(all, now);
  aside = all.filter((one) => one !== kept);
}
// 表单没有开着时换了账号，也要算。开着时登录没有了，正写着的接着写。
subscribePlatformAccount(() => sort((one) => (writing && one === kept && meNow().guest ? { ...one, guest: true } : one)));

export const readDraft = () => {
  sort();
  return kept;
};

export const keepDraft = (next: Kept) => { kept = hasWords(next.draft) ? next : EMPTY_KEPT; };

/** 表单开着。关掉时调用还回来的那一个。 */
export const openDraft = () => {
  writing += 1;
  return () => { writing -= 1; };
};

const isDraft = ({ title, detail }: FeedbackDraft) => ({ draft }: Kept) => draft.title === title && draft.detail === detail;

/** 提交时才知道登录过期了，表单可能已经关掉：不是自己退出的，没有登录也接着写。 */
export const freeDraft = (words: FeedbackDraft) => {
  const it = isDraft(words);
  if (meNow().guest) sort((one) => (it(one) ? { ...one, guest: true } : one));
};

/** 已经提交了的不再留着。提交的途中换成了别的，就不动。 */
export const dropDraft = (words: FeedbackDraft) => {
  const it = isDraft(words);
  if (it(kept)) kept = EMPTY_KEPT;
  aside = aside.filter((one) => !it(one));
};
