/** 已经写成给人看的话了，whyNot 照原样用。里面可能有中文的文件名。 */
export class Told extends Error {}

/**
 * 服务器和共用代码常给的原因，认里面的几个字：中文界面换成网页上的说法（空的就是照原样写），英文界面写英文。
 * 从上往下认，先认到的算。
 */
const KNOWN: ReadonlyArray<readonly [said: RegExp, zh: string, en: string]> = [
  [/当前密码.*(?:不正确|不对|错误|有误)/u, '', 'The current password is not correct.'],
  [/密码.*(?:不正确|不对|错误|有误)/u, '', 'The username or password is not correct.'],
  [/(?:名称|名字|昵称|用户名).*(?:有人|占用|已被|已经|存在|重复)/u, '', 'That name is already taken.'],
  [/邮箱.*(?:有人|占用|已被|已经|存在|重复)/u, '', 'That email address is already in use.'],
  [/正在更新游戏绑定/u, '', 'Your linked accounts are still being updated. Try again in a moment.'],
  [/已(?:经|被)?[^，。]{0,10}绑定(?!的)/u, '', 'This game account is already linked.'],
  [/在下方登录游戏云端/u, '请先登录游戏账号，再核验。', 'Sign in to the game account first, then verify it.'],
  [/游戏云端授权已过期/u, '游戏账号的登录已失效，请重新登录后再核验。', 'The game sign-in has expired. Sign in again, then verify it.'],
  [/云端登录状态已过期/u, '游戏账号的登录已失效，请重新登录。', 'The game sign-in has expired. Please sign in again.'],
  [/无法连接星枢云端/u, '无法连接，请检查网络后重试。', 'XingShu could not be reached. Check your connection, then try again.'],
  [/扫码授权请求过于频繁/u, '请求过于频繁，请稍后重试。', 'Too many requests. Wait a moment, then try again.'],
  [/云端登录设置/u, '登录设置未能保存，请检查浏览器是否允许本站保存数据。', 'The sign-in setting was not saved. Check that your browser lets this site save data.'],
  [/授权地址或二维码不符合/u, '未能获取二维码，请重新获取。', 'The QR code did not load. Please get a new one.'],
  [/云端(?:账号|会话)已切换/u, '游戏账号已经切换，请重新操作。', 'The game account has changed. Please try again.'],
  [/账号已切换/u, '账号已经切换，请重新操作。', 'The account has changed. Please try again.'],
  [/登录已过期/u, '', 'Your sign-in has expired. Please sign in again.'],
  [/体积过大/u, '文件太大，服务器没有收下，请换一个小一些的。', 'The file is too large for the server. Please use a smaller one.'],
  [/过于频繁/u, '', 'Too many requests. Wait a moment, then try again.'],
  [/暂时无法连接/u, '', 'XingShu could not be reached. Check your connection, then try again.'],
];

const HAN = /\p{Script=Han}/u;

/**
 * 没有成功，是为什么。服务器和共用代码给的原因是中文：中文界面照着写，英文界面里认得出来的写成英文。
 * 认不出来的、浏览器自己报的（“signal timed out”），写 otherwise，就是各处自己准备好的那一句。
 * keep：认不出来的原因也附在后面，方便查是哪里出了问题。
 */
export function whyNot(reason: unknown, zh: boolean, otherwise: string, { keep = false }: { keep?: boolean } = {}): string {
  const said = reason instanceof Error ? reason.message.trim() : '';
  if (reason instanceof Told) return said || otherwise;
  // 等得太久、被取消了：原话对人没有用处。
  if (!said || ['TimeoutError', 'AbortError'].includes((reason as Error).name)) return otherwise;
  const known = KNOWN.find(([pattern]) => pattern.test(said));
  if (zh) return known ? known[1] || said : HAN.test(said) ? said : keep ? `${otherwise}（${said}）` : otherwise;
  if (known) return known[2];
  const status = (reason as { status?: number }).status;
  if (status === 401) return 'Your sign-in has expired. Please sign in again.';
  if (status === 429) return 'Too many requests. Wait a moment, then try again.';
  if (!HAN.test(said)) return said;
  // 原因就在后面，不用再叫人稍后重试。
  return keep ? [otherwise.replace(/\s*Please try again later\.$/u, ''), `(${said})`].filter(Boolean).join(' ') : otherwise;
}
