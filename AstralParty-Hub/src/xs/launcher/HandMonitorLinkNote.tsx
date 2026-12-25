import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { invoke } from '@tauri-apps/api/core';
import { isTauriRuntime } from '../../shared/runtime';
import type { CloudHandState } from './account/useCloudLogin';
import { platformText } from './tools/spectator/words';

/**
 * 手牌监视模组在桌面启动器里的实时关联卡：
 * 直接展示「游戏账号登录态 + 当前游戏连接/识别状态 + 云端同步状态」，避免玩家把右上角“星枢社区账号”错当成“游戏账号”。
 */
export function HandMonitorLinkNote({ zh, compact = false }: { zh: boolean; compact?: boolean }) {
  const desktop = isTauriRuntime();
  const [state, setState] = useState<CloudHandState | null>(null);

  useEffect(() => {
    if (!desktop) return;
    let alive = true;
    const poll = () => {
      void invoke<CloudHandState>('cloud_hand_sync_status')
        .then((next) => {
          if (alive && next) setState(next);
        })
        .catch(() => {});
    };
    poll();
    const timer = window.setInterval(poll, 3000);
    return () => {
      alive = false;
      window.clearInterval(timer);
    };
  }, [desktop]);

  if (!desktop || !state) return null;

  const active = state.activeGame ?? null;
  const plat = active?.platformId ? platformText(active.platformId, zh) : '';
  const activeUid = active?.playerId ? String(active.playerId) : '';
  const loggedUid = state.loggedInUid ?? '';

  if (state.status === 'signed_out' || !state.enabled) {
    return (
      <>
        <p className="xs-mcard-alert">
          {zh
            ? '局内自动看队友手牌需先在「游戏账号」页登录游戏账号（不是右上角的星枢社区账号），无需双开小号。'
            : 'Automatic teammate hands in co-op require signing in on the Game Accounts page (separate from the top-right XingShu community account). No alt client needed.'}
        </p>
        <Link className={compact ? 'xs-btn xs-btn--outline xs-btn--sm' : 'xs-btn xs-btn--outline'} to="/player/accounts">
          {zh ? '前往登录游戏账号' : 'Sign in game account'}
        </Link>
      </>
    );
  }

  if (state.status === 'identity_mismatch' || state.accountMismatch) {
    return (
      <>
        <p className="xs-mcard-alert">
          {zh
            ? `当前运行的游戏账号${activeUid ? `（UID ${activeUid}）` : ''}与启动器登录的游戏账号${loggedUid ? `（UID ${loggedUid}）` : ''}不一致，队友手牌不会同步。`
            : `The running game${activeUid ? ` (UID ${activeUid})` : ''} does not match the signed-in game account${loggedUid ? ` (UID ${loggedUid})` : ''}. Switch to the same account to sync teammate hands.`}
        </p>
        <Link className={compact ? 'xs-btn xs-btn--outline xs-btn--sm' : 'xs-btn xs-btn--outline'} to="/player/accounts">
          {zh ? '切换游戏账号' : 'Switch game account'}
        </Link>
      </>
    );
  }

  if (state.status === 'forwarded') {
    return (
      <p className="xs-mcard-hint">
        {zh
          ? `联动正常：已连接${plat ? ` ${plat} ` : ''}对局${activeUid ? `（UID ${activeUid}）` : ''}，正在自动同步队友手牌。`
          : `Connected${plat ? ` (${plat})` : ''}${activeUid ? ` · UID ${activeUid}` : ''}: syncing teammate hands now.`}
      </p>
    );
  }

  if (state.status === 'busy' || state.status === 'waiting_snapshot') {
    return (
      <p className="xs-mcard-hint">
        {state.status === 'busy'
          ? zh
            ? '已检测到合作对局，云端观战席位满载排队中，空出后将自动同步队友手牌。'
            : 'Co-op match detected. Cloud spectator pool is full; syncing will start once a slot opens.'
          : zh
            ? '已检测到合作对局，正在接入云端观战并等待队友手牌刷新…'
            : 'Co-op match detected. Connecting cloud spectator and waiting for teammate hands…'}
      </p>
    );
  }

  if ((state.connectedGames ?? 0) > 0 && (state.identifiedGames ?? 0) === 0) {
    return (
      <p className="xs-mcard-alert">
        {zh
          ? `已检测到运行中的${plat ? ` ${plat} ` : ''}游戏，正在等待进入大厅识别账号。若进局后仍无手牌，请点此页上方更新星枢核心或重启游戏。`
          : `Detected a running${plat ? ` ${plat}` : ''} game, waiting to recognise its account in the lobby. If hands still do not sync in match, update the XingShu core or restart the game.`}
      </p>
    );
  }

  return (
    <p className="xs-mcard-hint">
      {(state.connectedGames ?? 0) > 0
        ? zh
          ? `联动就绪：已连接${plat ? ` ${plat} ` : ''}游戏${activeUid ? `（UID ${activeUid}）` : ''}，进入允许观战的合作对局后将自动同步队友手牌。`
          : `Ready: connected to${plat ? ` ${plat}` : ''} game${activeUid ? ` (UID ${activeUid})` : ''}. Teammate hands sync automatically in spectatable co-op matches.`
        : zh
          ? `联动就绪：已登录游戏账号${loggedUid ? `（UID ${loggedUid}）` : ''}，保持启动器运行并进入允许观战的合作对局即可自动同步队友手牌。`
          : `Ready: signed in${loggedUid ? ` (UID ${loggedUid})` : ''}. Keep XingShu running and enter a spectatable co-op match to sync teammate hands.`}
    </p>
  );
}
