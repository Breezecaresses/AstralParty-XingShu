import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { invoke } from '@tauri-apps/api/core';
import { gameAccountService } from '../../services/gameAccountService';
import { isTauriRuntime } from '../../shared/runtime';
import type { CloudHandState } from './account/useCloudLogin';
import { handsLine } from './hands/handsGuide';

/**
 * “手牌监视”这个模组现在差什么：一句现状，加一个去“看到队友的手牌”那一页的按钮。
 * 已经看得到牌时只有一句。怎么说在 hands/handsGuide.ts 里，和那一页是同一份判断。
 */
export function HandMonitorLinkNote({ zh, on, compact = false, instead }: {
  zh: boolean;
  /** 模组启用着。 */
  on: boolean;
  compact?: boolean;
  /** 窄窗口底部那一条用：这一句代替原来的说明，还没读到时先写原来的，地方不变。 */
  instead?: string;
}) {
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

  const line = desktop && state ? handsLine(state, { on, altUid: gameAccountService.getBindingByRole('USER_SPECTATOR')?.playerId }, zh) : null;
  if (!line) return instead === undefined ? null : <p title={instead}>{instead}</p>;
  return (
    <>
      {instead === undefined ? <p className={line.todo ? 'xs-mcard-alert' : 'xs-mcard-hint'}>{line.text}</p> : <p title={line.text}>{line.text}</p>}
      {line.action && (
        <Link className={compact ? 'xs-btn xs-btn--outline xs-btn--sm' : 'xs-btn xs-btn--outline'} to="/hands">
          {line.action}
        </Link>
      )}
    </>
  );
}
