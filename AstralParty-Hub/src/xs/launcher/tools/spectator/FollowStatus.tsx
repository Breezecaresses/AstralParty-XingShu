import { useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import type { AutoFollowContext, AutoFollowState } from '../../../../services/autoFollowStateMachine';
import { Mark } from '../../Glyph';
import { refusalText } from './refusal';
import { followText, platformText } from './words';

/** 断开以后再让它进房，后台会先把小号的游戏启动起来，不用自己去启动。 */
const DROPPED: [string, string] = [
  '让小号重新进房时，星枢会先启动它的游戏，登录后自动进入这一局。',
  'Send the alt in again and XingShu starts its game first; once logged in, it joins this match by itself.',
];

/** 没进成的原因，换成人话。没有对应说法的原因返回空，由调用的地方显示服务自己给的说明。 */
function reasonText(reason: string | null, zh: boolean): string {
  if (!reason) return '';
  const table: Record<string, [string, string]> = {
    CLIENT_LAUNCH_FAILED: ['小号的游戏未能启动。', 'The alt’s game failed to start.'],
    RUNTIME_CONNECT_TIMEOUT: ['小号的游戏已启动，但始终未连接星枢。', 'The alt’s game started but never connected to XingShu.'],
    LOGIN_TIMEOUT: ['小号的游戏已连接，但始终未完成登录。请在它的游戏里登录后，再让它重新进房。', 'The alt’s game connected but never finished logging in. Log in there, then send it in again.'],
    WRONG_ACCOUNT_LOGGED_IN: ['小号的游戏登录的不是你记录的账号。', 'The alt’s game is logged in to a different account than the bound one.'],
    WATCH_JOIN_REJECTED: ['游戏拒绝了此次观战，可能是房间不允许观战，或观战码已失效。', 'The game refused to let the alt spectate. The room may not allow it, or the watch code expired.'],
    WATCH_JOIN_TIMEOUT: ['已通知小号进房，但长时间未能进入。', 'The alt was told to join, but it never got in.'],
    WATCH_TARGET_INVALID: ['房间或观战码无效。', 'The room or watch code is not valid.'],
    DISCONNECTED_DURING_JOIN: DROPPED,
    SPECTATOR_DISCONNECTED: DROPPED,
    SECURITY_VIOLATION: ['星枢已拦截此次指令：观战指令只会发送给你记录的小号。', 'XingShu blocked the command: spectate commands only ever go to your bound alt.'],
  };
  const text = table[reason];
  return text ? text[zh ? 0 : 1] : '';
}

/** 当时没成，是因为小号的游戏没连着。后来连上了，这些原因就过去了，只差让它重新进房。 */
const OFFLINE = ['CLIENT_LAUNCH_FAILED', 'RUNTIME_CONNECT_TIMEOUT', 'DISCONNECTED_DURING_JOIN', 'SPECTATOR_DISCONNECTED'];

/** 进房被拒绝：插件会说明是哪一步没有通过，比上面笼统的说法准，先用它的。 */
const REFUSED = ['WATCH_JOIN_REJECTED', 'WATCH_TARGET_INVALID'];

/** 小号进过房、后来断开了，不是没进去。 */
export function wasDropped(context: AutoFollowContext) {
  return context.failureReason === 'SPECTATOR_DISCONNECTED' || context.failureReason === 'DISCONNECTED_DURING_JOIN';
}

/**
 * 自动跟随走到哪一步了。没进成时由 FollowFailed 说。
 * recognised：星枢认不认得出小号的游戏里登录的是谁；认不出就跟不了。
 * showTarget：要进的房间和页面上写着的这一局不是同一个（比如手动输了观战码），才要说出来。
 */
export function FollowStatus({
  state,
  context,
  recognised,
  showTarget,
  zh,
}: {
  state: AutoFollowState;
  context: AutoFollowContext;
  recognised: boolean;
  showTarget: boolean;
  zh: boolean;
}) {
  const target = context.activeTarget;
  const targetCode = target?.watchCode || target?.spectatorCode || null;
  return (
    <p className="xs-muted" role="status">
      <span className="xs-dot xs-spec-dot" data-on={state === 'SPECTATING'} aria-hidden="true" />
      {followText(state, platformText(context.targetPlatform, zh), recognised, zh)}
      {showTarget && target && state !== 'SPECTATING' && state !== 'MAIN_MATCH_ENDED' && (
        <>
          {zh ? '目标：' : ' Target: '}
          {target.roomId > 0 && (zh ? `房间 #${target.roomId}` : `room #${target.roomId}`)}
          {targetCode && (zh ? `${target.roomId > 0 ? '，' : ''}观战码 ${targetCode}` : `${target.roomId > 0 ? ', ' : ''}watch code ${targetCode}`)}
          {zh ? '。' : '.'}
        </>
      )}
    </p>
  );
}

/** 小号的游戏没启动起来时接在后面的一句。不走 Steam 的版本，要先填好它装在哪。 */
export function AltPathHint({ platformId, zh }: { platformId: string | null | undefined; zh: boolean }) {
  if (!platformId || platformId.startsWith('STEAM')) return null;
  const page = (
    <Link className="xs-look-foot-link" to="/player/accounts">
      {zh ? '游戏账号' : 'Game accounts'}
    </Link>
  );
  return zh ? <>请到{page}页填写或检查小号的游戏安装位置。</> : <> On the {page} page, set or check where the alt’s game is installed.</>;
}

/** 小号没进成，或者进去以后断开了：为什么，接下来怎么办。小号没连着时，输观战码也进不去，就不摆那个框。 */
export function FollowFailed({
  context,
  connected,
  lead = '',
  onRetry,
  onManualJoin,
  zh,
}: {
  context: AutoFollowContext;
  connected: boolean;
  /** 放在原因前面的一句，比如下面的手牌已经不更新了 */
  lead?: string;
  onRetry: () => void;
  onManualJoin: (code: string) => void;
  zh: boolean;
}) {
  const [code, setCode] = useState('');
  const back = context.spectatorConnectionId !== null && OFFLINE.includes(context.failureReason ?? '');
  const why = back
    ? zh
      ? '小号的游戏现在已连接星枢，可以让它重新进房。'
      : 'The alt’s game is connected to XingShu now, so it can be sent in again.'
    : (REFUSED.includes(context.failureReason ?? '') && refusalText(context.failureMessage, zh)) ||
      reasonText(context.failureReason, zh) ||
      context.failureMessage ||
      (zh ? '观战指令发出后未成功，可能是超时，也可能是房间不允许进入。' : 'The spectate command did not succeed. It may have timed out, or the room refused it.');

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const value = code.trim();
    if (value) onManualJoin(value);
  };

  return (
    <div className="xs-spec-failed">
      <p className="xs-note xs-look-note" role="alert">
        {lead}
        {lead && !zh && ' '}
        {why}
        {!back && context.failureReason === 'CLIENT_LAUNCH_FAILED' && <AltPathHint platformId={context.targetPlatform} zh={zh} />}
        {context.retryCount > 0 && (zh ? `已重试 ${context.retryCount} 次。` : ` Already retried ${context.retryCount} time(s).`)}
      </p>
      <div className="xs-look-actions">
        <button type="button" className="xs-btn xs-btn--primary" onClick={onRetry}>
          {zh ? '让小号重新进房' : 'Send the alt in again'}
        </button>
        {/* 不点就一直停在这里，到这一局打完为止，所以不用另放一个“不跟随”。 */}
        <p className="xs-muted">
          {zh ? '也可以等到下一局，届时会再次尝试自动跟随。请保持此页打开。' : 'Or wait for the next match, when it tries again. Keep this page open.'}
        </p>
      </div>
      {connected && (
        <form className="xs-spec-manual" onSubmit={submit}>
          <input
            className="xs-input"
            value={code}
            maxLength={64}
            onChange={(event) => setCode(event.target.value)}
            placeholder={zh ? '或手动输入观战码（可在对局内的设置中查看）' : 'Or type the watch code (shown in the in-match settings)'}
            aria-label={zh ? '观战码' : 'Watch code'}
          />
          <button type="submit" className="xs-btn xs-btn--outline" aria-disabled={!code.trim() || undefined}>
            {zh ? '用此观战码进房' : 'Join with this code'}
          </button>
        </form>
      )}
    </div>
  );
}

/** 给排查问题的人看的原始状态，平时收着。 */
export function FollowDetails({
  state,
  context,
  epoch,
  sequence,
  zh,
}: {
  state: AutoFollowState;
  context: AutoFollowContext;
  epoch: number;
  sequence: number;
  zh: boolean;
}) {
  const none = zh ? '无' : 'none';
  const history = (context.history ?? []).slice(-5);
  return (
    <details className="xs-fold xs-spec-details">
      <summary>{zh ? '排查问题用的详细信息' : 'Details for troubleshooting'}</summary>
      <dl className="xs-facts">
        <div>
          <dt>{zh ? '自动跟随的内部状态' : 'Auto-follow state'}</dt>
          <dd>
            <code>{state}</code>
          </dd>
        </div>
        <div>
          <dt>{zh ? '小号的连接' : 'Alt connection'}</dt>
          <dd>
            <code>{context.spectatorConnectionId || none}</code>
          </dd>
        </div>
        <div>
          <dt>{zh ? '小号的游戏进程' : 'Alt game process'}</dt>
          <dd>{context.spectatorPid ? `PID ${context.spectatorPid}` : none}</dd>
        </div>
        <div>
          <dt>{zh ? '最近一次观战指令' : 'Last spectate request'}</dt>
          <dd>
            <code>{context.lastRequestId || none}</code>
          </dd>
        </div>
        {context.failureMessage && (
          <div>
            <dt>{zh ? '失败原因的原文' : 'Reason as reported'}</dt>
            <dd>
              <code>{context.failureMessage}</code>
            </dd>
          </div>
        )}
        <div>
          <dt>{zh ? '跟随目标' : 'Follow target'}</dt>
          <dd>
            <code>{context.activeTarget ? JSON.stringify(context.activeTarget) : none}</code>
          </dd>
        </div>
        <div>
          <dt>{zh ? '手牌数据' : 'Hand data'}</dt>
          <dd>{sequence > 0 ? (zh ? `第 ${epoch} 轮连接，第 ${sequence} 次更新` : `session ${epoch}, update ${sequence}`) : none}</dd>
        </div>
      </dl>
      {history.length > 0 && (
        <ol className="xs-spec-history">
          {history.map((entry, index) => (
            <li key={`${entry.timestamp}-${index}`}>
              <time>{new Date(entry.timestamp).toLocaleTimeString()}</time>
              <code>{entry.from}</code>
              <Mark name="arrow" />
              <span className="xs-sr">{zh ? '变为' : 'to'}</span>
              <code>{entry.to}</code>
              <span className="xs-muted">{entry.trigger}</span>
            </li>
          ))}
        </ol>
      )}
    </details>
  );
}
