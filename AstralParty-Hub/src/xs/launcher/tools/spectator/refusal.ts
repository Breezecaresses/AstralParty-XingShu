/**
 * 小号没进成房时，插件会说明是哪一步没有通过，但给的是写给程序看的英文。
 * 认得的在这里换成人话，加上接下来怎么办；不认得的返回空，由调用的地方用笼统的说法，原话放在排查用的详细信息里。
 *
 * 原话在 XingShu-Dev/src/XingShu.Runtime/XingShu/Runtime/NativeSpectatorFollow.cs，那边改了这里要跟着改
 * （src/test/launcher_watch_refusal.test.ts 会核对）。
 */
export const PLUGIN_REASONS: ReadonlyArray<readonly [said: string, zh: string, en: string]> = [
  [
    'Another watch join is still running',
    '小号上一次进房尚未结束，请稍后再让它重新进房。',
    'The alt is still busy with the previous attempt. Send it in again in a moment.',
  ],
  [
    'Could not leave the previous spectator room',
    '小号未能退出上一个观战房间。请在它的游戏里退出后，再让它重新进房。',
    'The alt could not leave the room it was watching. Leave it in the alt’s game, then send it in again.',
  ],
  [
    'Spectator account is participating in a room',
    '小号正在它自己的房间里。请在它的游戏里退出房间后，再让它重新进房。',
    'The alt is in a room of its own. Leave that room in its game, then send it in again.',
  ],
  [
    'Official game preconditions rejected the watch join',
    '小号的游戏暂时不允许进房，可能正在匹配，也可能上一局非正常退出后需要等待。请在它的游戏里查看提示。',
    'The alt’s game will not let it join right now. It may be matchmaking, or waiting after leaving a match early. Check the message in its game.',
  ],
  [
    'Official room spectator limit reached',
    '这一局的观战人数已满，小号无法进入。',
    'This match already has as many spectators as it allows.',
  ],
  [
    'Official same-room refresh did not produce a new hand snapshot',
    '小号已在这一局里，但未能重新读到手牌。请在它的游戏里退出观战，再让它重新进房。',
    'The alt is already in this match, but the hands could not be read again. Stop spectating in its game, then send it in again.',
  ],
  [
    'Current official room has no server routing info',
    '小号已在这一局里，但未能重新读到手牌。请在它的游戏里退出观战，再让它重新进房。',
    'The alt is already in this match, but the hands could not be read again. Stop spectating in its game, then send it in again.',
  ],
  [
    'Official joined room does not match the requested watch target',
    '小号进入的不是这一局。请在它的游戏里退出观战，再让它重新进房。',
    'The alt ended up in a different match. Stop spectating in its game, then send it in again.',
  ],
  [
    'Watch join requires the configured spectator platform',
    '小号的游戏渠道和你记录的不一致，请到“游戏账号”页核对。',
    'The alt’s game is not the edition you recorded. Check it on the Game accounts page.',
  ],
  [
    'No runtime-observed watch code',
    '未能取得这一局的观战码。',
    'The watch code of this match could not be read.',
  ],
  [
    'Live spectator identity does not match the bound account',
    '小号的游戏尚未登录，或登录的不是你记录的账号。请在它的游戏里登录后，再让它重新进房。',
    'The alt’s game is not logged in, or is logged in to a different account than the one you recorded. Log in there, then send it in again.',
  ],
];

/** 指令没有送到小号的游戏，或者被星枢自己拦下，都不是游戏拒绝的。 */
const HUB_REASONS: typeof PLUGIN_REASONS = [
  [
    'Failed to send WATCH_TARGET',
    '未能将观战指令发送到小号的游戏。请确认它仍在运行，再让它重新进房。',
    'The command did not reach the alt’s game. Make sure it is still running, then send it in again.',
  ],
  [
    'Runtime connection ',
    '未能将观战指令发送到小号的游戏。请确认它仍在运行，再让它重新进房。',
    'The command did not reach the alt’s game. Make sure it is still running, then send it in again.',
  ],
  [
    'SECURITY_VIOLATION',
    '星枢已拦截此次指令：观战指令只会发送给你记录的小号。请确认它的游戏已登录你记录的账号。',
    'XingShu blocked the command: spectate commands only ever go to the alt you recorded. Make sure its game is logged in to that account.',
  ],
];

const GAME_CODE = 'Official watch join errId=';

export function refusalText(said: string | null | undefined, zh: boolean): string {
  const text = said?.trim() ?? '';
  if (!text) return '';
  if (text.startsWith(GAME_CODE)) {
    const code = text.slice(GAME_CODE.length);
    return zh
      ? `游戏拒绝了此次观战（错误码 ${code}），可能是观战码已失效，或房间已经关闭。`
      : `The game refused to let the alt spectate (code ${code}). The watch code may have expired, or the room may be closed.`;
  }
  const known = [...PLUGIN_REASONS, ...HUB_REASONS].find(([start]) => text.startsWith(start));
  return known ? known[zh ? 1 : 2] : '';
}
