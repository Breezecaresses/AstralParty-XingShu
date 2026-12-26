/** 没有登录的人在这台设备上的身份。昵称可以自己填；编号由共用代码在第一次留言、贴表情、写反馈时写下，靠它认出自己写的，这里只读。 */
const NICKNAME = 'xingshu.guest.nickname.v1';

function kept(key: string): string {
  try {
    return localStorage.getItem(key) ?? '';
  } catch {
    return '';
  }
}

export const guestId = () => kept('xingshu.guest.reaction.id.v1').trim();
export const readNickname = () => kept(NICKNAME);

export function saveNickname(name: string): void {
  try {
    localStorage.setItem(NICKNAME, name);
  } catch {
    // 存不了就下次再填。
  }
}
