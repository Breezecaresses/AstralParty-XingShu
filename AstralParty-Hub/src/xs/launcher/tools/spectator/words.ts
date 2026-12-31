import type { AutoFollowState } from '../../../../services/autoFollowStateMachine';
import type { SpectatorLifecycleState } from '../../../../pages/spectator/spectatorTransition';

/** 平台的叫法。认不出的平台原样显示它的代号。 */
const PLATFORMS: Record<string, [zh: string, en: string]> = {
  STEAM_CN: ['Steam 国服', 'Steam CN'],
  STEAM_GLOBAL: ['Steam 国际服', 'Steam Global'],
  TAPTAP: ['TapTap', 'TapTap'],
  BILIBILI: ['B 站', 'Bilibili'],
  WEGAME: ['WeGame', 'WeGame'],
};

export function platformText(platformId: string | null | undefined, zh: boolean): string {
  if (!platformId) return zh ? '未知渠道' : 'unknown platform';
  const names = PLATFORMS[platformId];
  return names ? names[zh ? 0 : 1] : platformId;
}

export function matchKindText(kind: string | null | undefined, zh: boolean): string {
  if (kind === 'PVE') return zh ? '合作' : 'Co-op';
  if (kind === 'PVP') return zh ? '对战' : 'Versus';
  return zh ? '类型未知' : 'Kind unknown';
}

/** 自动跟随走到哪一步了，接下来会怎样。标题已经说了眼下的情况，这里不重复。 */
export function followText(state: AutoFollowState, altPlatform: string, recognised: boolean, zh: boolean): string {
  if (!recognised && (state === 'IDLE' || state === 'MAIN_MATCH_ENDED')) {
    return zh
      ? '登录完成后，小号会自动跟随你的对局，请保持启动器打开。已登录仍未识别时，让它进入一次观战房间即可。'
      : 'Once it is logged in, the alt follows your matches by itself; keep XingShu open. If it is logged in and still not recognised, let it enter a spectator room once.';
  }
  switch (state) {
    case 'MAIN_IN_MATCH':
      return zh ? '检测到你已进入对局，正在准备让小号跟随。' : 'Saw you enter a match; getting the alt ready to follow.';
    case 'SPECTATOR_CLIENT_OFFLINE':
      return zh ? '你已在对局中，但小号的游戏尚未启动。' : 'You are in a match, but the alt’s game is not running.';
    case 'LAUNCHING_SPECTATOR_CLIENT':
      return zh ? `${altPlatform} 上的游戏启动并登录后，小号会自动进入你的房间。请保持启动器打开。` : `Once the game on ${altPlatform} is up and logged in, the alt joins your room by itself. Keep XingShu open.`;
    case 'WAITING_SPECTATOR_RUNTIME':
      return zh ? '连接并登录后，小号会自动进入你的房间。请保持启动器打开。' : 'Once it is connected and logged in, the alt joins your room by itself. Keep XingShu open.';
    case 'WAITING_SPECTATOR_LOGIN':
      return zh
        ? '登录完成后，小号会自动进入你的房间，请保持启动器打开。已登录仍未识别时，让它进入一次观战房间即可。'
        : 'Once it is logged in, the alt joins your room by itself; keep XingShu open. If it is logged in and still not recognised, let it enter a spectator room once.';
    case 'SPECTATOR_READY':
      return zh ? '小号已就位，即将进房。' : 'The alt is ready and about to join.';
    case 'AUTO_JOINING':
      return zh ? '已通知小号进入你的房间，正在等待它进入。' : 'Told the alt to join your room; waiting for it to get in.';
    case 'SPECTATING':
      return zh ? '小号已在你的对局中观战。' : 'The alt is spectating your match.';
    case 'AUTO_JOIN_FAILED':
      return zh ? '小号未能进入你的对局。' : 'The alt could not join your match.';
    case 'MAIN_MATCH_ENDED':
      return zh ? '你开始下一局时，小号会再次自动跟随。合作局只要开着启动器；其他模式请保持此页打开。' : 'The alt will follow again when you start the next one. For co-op, keep XingShu open; for other modes, keep this page open.';
    case 'IDLE':
    default:
      return zh ? '你进入对局后，小号会自动跟随，四家手牌会显示在这里。合作局只要开着启动器；其他模式，或者要星枢帮你打开小号的游戏时，请保持此页打开。' : 'The alt follows as soon as you enter a match, and all four hands show up here. For co-op, keep XingShu open; for other modes, or to have XingShu open the alt’s game, keep this page open.';
  }
}

/** 手牌现在新不新。 */
export function handsText(lifecycle: SpectatorLifecycleState, connected: boolean, zh: boolean): string {
  if (!connected) return zh ? '断开后手牌不再更新，可能已过时。' : 'The hands stopped updating when it disconnected and may be out of date.';
  switch (lifecycle) {
    case 'STREAMING':
      return zh ? '实时更新中。' : 'Updating live.';
    case 'SNAPSHOT_STALE_IDLE':
      return zh ? '手牌已有一段时间没有变化，有新动作时会立即更新。' : 'No hand has changed for a while; this updates as soon as one does.';
    case 'SYNCHRONIZING':
      return zh ? '刚进房，正在同步。' : 'Just joined; syncing.';
    case 'SESSION_EPOCH_CHANGED':
      return zh ? '已开始新的一局，正在重新同步。' : 'A new match started; syncing again.';
    default:
      return zh ? '正在等待下一次更新。' : 'Waiting for the next update.';
  }
}
