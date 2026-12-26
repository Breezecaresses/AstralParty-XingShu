import { guard } from '../leaving.ts';
import type { ProfileForm } from './rules.ts';

type Draft = Partial<ProfileForm>;

/** 写了没保存的资料，按账号留在这里：去别处看一眼再回来，还在。关掉网页就没有了。 */
const drafts = new Map<string, Draft>();
const handles = new Map<string, { current: Draft }>();

/** 关网页之前，看谁的有没有保存。没有人登录、也没有谁的登录失效了，是空的。 */
let minded = '';

export const hasDraft = (user: string): boolean => Object.keys(drafts.get(user) ?? {}).length > 0;

const watch = () => guard('profile', hasDraft(minded));

export function draftOf(user: string): { current: Draft } {
  const old = handles.get(user);
  if (old) return old;
  const handle = {
    get current() {
      return drafts.get(user) ?? {};
    },
    set current(next: Draft) {
      drafts.set(user, next);
      watch();
    },
  };
  handles.set(user, handle);
  return handle;
}

/** 换了人以后调一次。现在登录的是谁就看谁的；登录失效了，刚才那个人写的还留着，仍然看他的；自己退出的不再问。 */
export function mind(user: string) {
  minded = user;
  watch();
}
