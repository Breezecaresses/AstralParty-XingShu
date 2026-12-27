import { useEffect, useId, useLayoutEffect, useRef, useState, useSyncExternalStore } from 'react';
import { Bot, Check, ChevronDown, Clock3, Copy, ShieldCheck } from 'lucide-react';
import { platformSessionGeneration, type PlatformGameBinding } from '../../shared/platformAccountClient';
import { ProfileRateLimit } from '../../shared/profileRequests';
import { eligibleForQq } from '../../shared/qqBotProtocol';
import { qqClockOffset, qqLocalDeadline, qqNow, subscribeQqClock } from '../../shared/qqBotClock';
import { armPanelWake, cancellationFailure, limitGroup, linkCheckFeedback, nextPanelWake, type PanelAction } from './qqBotPanelState';
import {
  cancelQqBotLink, checkQqBotLink, qqBotAccess, startQqBotLink, unlinkQqBot,
} from '../../shared/qqBotAccess';
import type { CloudAccount } from './cloudLoginStatus';
import './qq-bot-access.css';

type Props = {
  binding: PlatformGameBinding;
  isZh: boolean;
  compact?: boolean;
  botAccount?: CloudAccount | null;
  qqStatus?: 'active' | 'empty' | 'unavailable' | 'denied' | 'limit';
  qqSummaryOnly?: boolean;
  onRetryProfile?: () => void;
  retrySeconds?: number;
};
type Challenge = Awaited<ReturnType<typeof startQqBotLink>>;

const feedback = {
  pending: ['尚未收到确认。请在 QQ 私聊中完成确认后再检查。', 'No confirmation yet. Confirm in a private QQ chat, then check again.'],
  notLinked: ['当前账号尚未关联。若已在 QQ 确认，请稍后再检查。', 'No active link found. If you have confirmed in QQ, check again shortly.'],
  linked: ['关联已生效。如需停止读取，请选择解除关联。', 'The link is active. Select Unlink to stop access.'],
  retryProfile: ['已确认关联有效。若仍无法读取战绩，请稍后刷新主页。', 'Link verified. If records are still unavailable, refresh the profile later.'],
  uncertain: ['未能核实取消结果。请勿再发送旧指令。请先检查关联，若已生效可手动解除。', 'Cancellation could not be verified. Do not send the old command. Check the link and unlink it if active.'],
  expired: ['一次性指令已过期。若已确认，请先检查关联。', 'The command expired. If you already confirmed, check the link first.'],
  cancelled: ['已取消本次关联。', 'Link request cancelled.'],
  changed: ['账号或授权状态已变更，请刷新账号信息。', 'The account or permission changed. Refresh account details.'],
  busy: ['另一项关联操作正在处理，请稍后重试。', 'Another link request is in progress. Try again shortly.'],
  denied: ['暂无权限执行此操作，请核对绑定和授权。', 'Permission denied. Check your game account and access.'],
  failed: ['操作未完成，请检查网络后重试。', 'Could not complete the request. Check your connection and retry.'],
  cancelFailed: ['取消结果待确认。请勿再发送旧指令，请重试取消或检查关联。', 'Cancellation unconfirmed. Do not send the old command. Retry cancellation or check the link.'],
  cancelLimit: ['取消请求受限。请勿再发送旧指令，稍后可重试取消或检查关联。', 'Cancellation rate limited. Do not send the old command. Retry or check the link later.'],
  unlinkLimit: ['解除请求受限，请稍后重试。', 'Unlink rate limited. Please try again later.'],
  limit: ['操作频繁，请稍后重试。', 'Too many requests. Try again later.'],
};

const recordStatus = {
  active: ['已接入 QQ Bot 战绩。', 'QQ Bot records are available.'],
  empty: ['QQ Bot 暂无已同步战绩。', 'No matches have synced from QQ Bot yet.'],
  unavailable: ['暂时无法读取 QQ Bot 战绩。', 'QQ Bot records are temporarily unavailable.'],
  denied: ['暂无战绩读取权限，请检查关联状态。', 'Access to records was denied. Check the link status.'],
  limit: ['战绩查询频繁，请稍后刷新。', 'Too many requests for records. Refresh later.'],
};

const seconds = (end: number, now: number) => Math.max(0, Math.ceil((end - now) / 1000));
function localDate(ms: number, zh: boolean) {
  return new Date(ms).toLocaleString(zh ? 'zh-CN' : 'en', {
    year: 'numeric', month: 'short', day: 'numeric', hour: '2-digit', minute: '2-digit',
  });
}

// Only wake at an expiry boundary or a visible countdown tick. Never poll.
function useExpiryClock(next: number) {
  const [revision, tick] = useState(0);
  useEffect(() => {
    if (!Number.isFinite(next)) return;
    const wake = () => tick(n => n + 1);
    const stop = armPanelWake(next, wake);
    window.addEventListener('pageshow', wake);
    window.addEventListener('focus', wake);
    document.addEventListener('visibilitychange', wake);
    return () => {
      stop();
      window.removeEventListener('pageshow', wake);
      window.removeEventListener('focus', wake);
      document.removeEventListener('visibilitychange', wake);
    };
  }, [next, revision]);
}

export function QqBotAccessPanel(props: Props) {
  const { binding } = props;
  if (!eligibleForQq(binding)) return null;
  const owner = JSON.stringify([platformSessionGeneration(), binding.id, binding.platform, binding.gameUid]);
  return <AccessPanel key={owner} {...props} />;
}

function AccessPanel({ binding, isZh: zh, compact, botAccount, qqStatus, qqSummaryOnly, onRetryProfile, retrySeconds = 0 }: Props) {
  useSyncExternalStore(subscribeQqClock, qqClockOffset, qqClockOffset);
  const region = useId();
  const access = qqBotAccess(binding);
  const [open, setOpen] = useState(!!access && !compact);
  const [unavailable, setUnavailable] = useState(false);
  const [challenge, setChallenge] = useState<Challenge>();
  const [unconfirmed, setUnconfirmed] = useState(false);
  const [confirm, setConfirm] = useState(false);
  const [message, setMessage] = useState<keyof typeof feedback>();
  const [busy, setBusy] = useState<PanelAction>();
  const [copied, setCopied] = useState(false);
  const [retryAt, setRetryAt] = useState({ query: 0, cancel: 0, unlink: 0 });
  const [checkAfter, setCheckAfter] = useState(0);
  const operation = useRef<AbortController | null>(null);
  const enabled = !!access && !unavailable;
  const bot = botAccount && String(botAccount.uid) === binding.gameUid ? botAccount : null;
  const botExpiry = Date.parse(bot?.qqAuthorizedExpiresAt ?? '');
  const until = access?.expiresAt ?? 0;
  const deadline = challenge?.expiresAt ?? 0;
  const now = Date.now();
  const serverNow = qqNow();
  const commandEnd = qqLocalDeadline(deadline);
  const limits = [retryAt.query, retryAt.cancel, retryAt.unlink, checkAfter];
  useExpiryClock(nextPanelWake(now, [qqLocalDeadline(until), qqLocalDeadline(botExpiry), commandEnd, ...limits],
    open ? [commandEnd, ...limits] : []));
  const wait = seconds(retryAt.query, now);
  const cancelWait = seconds(retryAt.cancel, now);
  const unlinkWait = seconds(retryAt.unlink, now);
  const remaining = seconds(deadline, serverNow);
  const linked = access?.status === 'linked' && until > serverNow;
  const retryProfile = linked && qqStatus === 'denied';
  const checkWait = Math.max(seconds(checkAfter, now), retryProfile ? retrySeconds : 0);
  const expired = access?.status === 'expired' || (access?.status === 'linked' && !linked);
  const queryBlocked = !!busy || wait > 0;
  const text = (pair: string[]) => pair[zh ? 0 : 1];

  // A new grant invalidates the old request and its confirmation dialog.
  useLayoutEffect(() => {
    setBusy(undefined);
    setUnavailable(false);
    setChallenge(undefined);
    setUnconfirmed(false);
    setConfirm(false);
    setMessage(undefined);
    setCopied(false);
    return () => {
      operation.current?.abort();
      operation.current = null;
    };
  }, [access?.status, access?.grantId, access?.expiresAt]);

  useEffect(() => {
    if (challenge && !remaining) {
      setChallenge(undefined);
      setUnconfirmed(true);
      setMessage('expired');
    }
  }, [challenge, remaining]);

  async function run(action: PanelAction) {
    const group = limitGroup(action);
    if (!enabled || operation.current || retryAt[group] > Date.now() || (action === 'check' && checkWait > 0)) return;
    const controller = new AbortController();
    const signal = controller.signal;
    operation.current = controller;
    setBusy(action);
    setMessage(undefined);
    try {
      if (action === 'start') {
        const request = await startQqBotLink(binding, signal);
        if (!signal.aborted) {
          setUnconfirmed(false);
          setChallenge(request);
        }
      } else if (action === 'check') {
        setCheckAfter(Date.now() + 3000);
        const accepted = await checkQqBotLink(binding, signal);
        if (signal.aborted) return;
        const result = linkCheckFeedback(accepted, !!challenge?.code && challenge.expiresAt > qqNow(), retryProfile);
        if (accepted) setChallenge(undefined);
        setUnconfirmed(false);
        setMessage(result);
        if (result === 'retryProfile') onRetryProfile?.();
      } else if (action === 'cancel' && challenge) {
        // Retain only the request ID for a failed cancellation retry.
        setChallenge({ ...challenge, code: '' });
        const result = await cancelQqBotLink(binding, challenge.requestId, signal);
        if (signal.aborted) return;
        setChallenge(undefined);
        setUnconfirmed(result === 'uncertain' || result === 'expired');
        setMessage(result);
      } else if (action === 'unlink' && confirm) {
        await unlinkQqBot(binding, signal);
        if (!signal.aborted) setConfirm(false);
      }
    } catch (error) {
      if (signal.aborted) return;
      const e = error as { status?: number; code?: string; retryAt?: number } | null;
      if (e?.code === 'QQ_BOT_UNAVAILABLE' || (action === 'start' && (e?.status === 404 || e?.status === 501))) {
        setUnavailable(true);
        setChallenge(undefined);
        setConfirm(false);
      } else if (e?.code === 'QQ_BOT_ACCESS_CHANGED') {
        setChallenge(undefined);
        setConfirm(false);
        setMessage('changed');
      } else if (e?.status === 429 || error instanceof ProfileRateLimit) {
        const retry = error instanceof ProfileRateLimit ? error.until : e?.retryAt;
        const until = retry && Number.isFinite(retry) && retry > Date.now() ? retry : Date.now() + 15_000;
        setRetryAt(previous => ({ ...previous, [group]: until }));
        setMessage(group === 'cancel' ? 'cancelLimit' : group === 'unlink' ? 'unlinkLimit' : 'limit');
      } else if (action === 'cancel') {
        const result = cancellationFailure(e?.status);
        setUnconfirmed(true);
        if (result !== 'cancelFailed') setChallenge(undefined);
        setMessage(result);
      } else if (e?.code === 'QQ_BOT_BUSY') setMessage('busy');
      else if (e?.status === 403) setMessage('denied');
      else setMessage('failed');
    } finally {
      if (operation.current === controller) {
        operation.current = null;
        setBusy(undefined);
      }
    }
  }

  useEffect(() => {
    if (!copied) return;
    const timer = window.setTimeout(() => setCopied(false), 2000);
    return () => window.clearTimeout(timer);
  }, [copied]);

  useEffect(() => {
    if (!challenge?.code) setCopied(false);
  }, [challenge?.code]);

  async function copyCommand() {
    if (!challenge?.code) return;
    try {
      await navigator.clipboard?.writeText(`趴关联 ${challenge.code}`);
      setCopied(true);
    } catch {
      // 剪贴板不可用时，玩家可直接选中复制指令文本。
    }
  }

  function toggle() {
    if (open) {
      setConfirm(false);
      if (challenge?.code) {
        setChallenge({ ...challenge, code: '' });
        if (retryAt.cancel > Date.now()) setMessage('cancelLimit');
        else void run('cancel');
      }
    }
    setOpen(!open);
  }

  const status = binding.qqUnlinkPending ? (zh ? '解除结果待确认' : 'Unlink unconfirmed')
    : !enabled ? (zh ? '暂未开放' : 'Not available yet')
    : linked && qqStatus === 'denied' ? (zh ? '关联待核实' : 'Check link')
    : linked ? (zh ? '已关联' : 'Linked')
    : busy === 'cancel' ? (zh ? '正在取消' : 'Cancelling')
    : challenge && remaining ? (challenge.code ? (zh ? '等待确认' : 'Awaiting confirmation') : (zh ? '取消结果待确认' : 'Cancellation unconfirmed'))
    : unconfirmed || message === 'changed' ? (zh ? '关联待核实' : 'Check link')
    : expired ? (zh ? '关联已过期' : 'Link expired')
    : access.status === 'revoked' ? (zh ? '已解除' : 'Unlinked')
    : (zh ? '未关联' : 'Not linked');
  const botStatus = botExpiry <= serverNow ? (zh ? '已过期' : 'Expired')
    : bot?.qqAuthorized === false ? (zh ? '未授权' : 'Not authorized')
    : bot?.qqAuthorized ? (zh ? '已授权' : 'Authorized') : (zh ? '待确认' : 'Unconfirmed');
  const limitWait = message === 'cancelLimit' ? cancelWait : message === 'unlinkLimit' ? unlinkWait : message === 'limit' ? wait : 0;
  const visibleMessage = message && (message !== 'linked' || linked) && (message !== 'retryProfile' || retryProfile)
    && (message !== 'limit' && message !== 'unlinkLimit' || limitWait > 0) ? message : undefined;
  const showCollapsed = message === 'uncertain' || message === 'cancelFailed' || message === 'cancelLimit'
    || message === 'changed' || message === 'expired' || message === 'linked';
  return <section className={'xq-panel' + (compact ? ' is-compact' : '')}>
    <button className="xq-toggle" type="button" aria-expanded={open} aria-controls={region}
      disabled={!!busy} onClick={toggle}>
      <span className="xq-title" data-linked={!!enabled && linked && qqStatus !== 'denied'}><Bot size={16} aria-hidden />QQ Bot · {status}</span>
      <span>{!enabled ? (zh ? '帮助' : 'Help') : open ? (zh ? '收起' : 'Hide') : (zh ? '查看' : 'Details')}
        <ChevronDown size={15} aria-hidden /></span>
    </button>
    {!open && showCollapsed && visibleMessage && <p role="status">{text(feedback[visibleMessage])}</p>}
    <div id={region} className="xq-details" hidden={!open}>
      {open && <>
        {(typeof bot?.qqAuthorized === 'boolean' || Number.isFinite(botExpiry)) && <p>
          {zh ? '此游戏账号对 Bot 的授权' : 'Game account access for the bot'} · {botStatus}
          {Number.isFinite(botExpiry) && (bot?.qqAuthorized !== false || botExpiry <= serverNow) &&
            <>{zh ? ' · 授权到期时间 ' : ' · Expiry '}{localDate(botExpiry, zh)}</>}
        </p>}
        {!enabled ? <p>{binding.qqUnlinkPending
          ? (zh ? '暂时无法确认是否已解除，已暂停读取 Bot 战绩。请联网后刷新主页，若仍显示已关联，请重试解除。'
            : 'Could not verify the unlink. Bot records are paused. Refresh the profile when online and try again if still linked.')
          : unavailable
          ? (zh ? '当前服务不支持此次操作，未能确认关联状态。仍可扫码连接游戏云端。'
            : 'This operation is unavailable. The link status is unconfirmed. Game cloud QR sign-in remains available.')
          : (zh ? '当前服务尚未开放平台关联。已有授权仅供 QQ Bot 使用，不能用于星枢网页或启动器。请继续扫码连接游戏云端。'
            : 'Platform linking is not available yet. Existing access is for QQ Bot only. Use the game cloud QR sign-in on the web or in the launcher.')}</p> : <>
          <div className="xq-scope"><ShieldCheck size={15} aria-hidden />
            <strong>UID {binding.gameUid}</strong>
            <span>{zh ? '只读已同步的战绩、角色和生涯统计' : 'Read-only access to synced matches, heroes and career stats'}</span>
          </div>
          {(linked || expired) && until > 0 && <p>{expired ? (zh ? '关联到期时间' : 'Link expired')
            : (zh ? '关联有效期至' : 'Linked until')} {localDate(until, zh)}</p>}
          {linked && qqStatus && <p>{qqStatus === 'active' && qqSummaryOnly
            ? (zh ? 'QQ Bot 仅提供生涯或角色统计，逐局记录仍使用主页原有数据来源。'
              : 'QQ Bot only provides career or hero statistics. Individual matches still come from the usual profile sources.')
            : text(recordStatus[qqStatus])}</p>}
          {!linked && !challenge && <p>{zh
            ? '获取指令后，在 QQ 私聊中确认。关联后，同一星枢账号可在网页和启动器查看这些数据。'
            : 'Get a command and confirm it in a private QQ chat. The same XingShu account can then view these records on the web and in the launcher.'}</p>}
          {challenge && remaining > 0 && <div className="xq-challenge">
            {challenge.code ? <>
              <strong>{zh ? '仅私聊发送给星枢 Bot，禁止发群或转发给他人。'
                : 'Send only in a private chat with XingShu Bot. Never post in a group or forward it.'}</strong>
              <div className="xq-command-row">
                <code translate="no">趴关联 {challenge.code}</code>
                <button type="button" className="xq-copy-btn" onClick={() => void copyCommand()}>
                  {copied ? <Check size={14} aria-hidden /> : <Copy size={14} aria-hidden />}
                  {copied ? (zh ? '已复制' : 'Copied') : (zh ? '复制指令' : 'Copy command')}
                </button>
              </div>
            </> : <strong>{zh ? '指令已隐藏，请勿再发送。' : 'Command hidden. Do not send it.'}</strong>}
            <span role="timer"><Clock3 size={14} aria-hidden />
              {zh ? '剩余 ' : 'Expires in '}{Math.floor(remaining / 60)}:{String(remaining % 60).padStart(2, '0')}
            </span>
          </div>}
          {confirm ? <div className="xq-confirm">
            <p>{zh ? '确认解除 UID ' + binding.gameUid + ' 的关联？星枢将停止通过 Bot 读取战绩，游戏云端不会退出。'
              : 'Unlink UID ' + binding.gameUid + '? XingShu will stop reading bot records. Game cloud stays signed in.'}</p>
            <div className="xq-actions">
              <button type="button" disabled={!!busy || unlinkWait > 0} className="is-danger" onClick={() => void run('unlink')}>
                {zh ? '确认解除' : 'Confirm unlink'}</button>
              <button type="button" disabled={!!busy} onClick={() => setConfirm(false)}>{zh ? '取消' : 'Cancel'}</button>
            </div>
          </div> : <div className="xq-actions">
            {!linked && !challenge && <button type="button" disabled={queryBlocked} className="is-primary"
              onClick={() => void run('start')}>{zh ? '获取关联指令' : 'Get link command'}</button>}
            {(!linked || qqStatus === 'denied') && <button type="button" disabled={queryBlocked || checkWait > 0} className={challenge ? 'is-primary' : ''}
              onClick={() => void run('check')}>{linked ? (zh ? '重新检查关联' : 'Check link again')
                : (zh ? '已确认，检查关联' : 'I confirmed in QQ · Check link')}
              {checkWait > 0 && ' (' + checkWait + 's)'}</button>}
            {challenge && <button type="button" disabled={!!busy || cancelWait > 0} onClick={() => void run('cancel')}>
              {challenge.code ? (zh ? '取消关联请求' : 'Cancel request') : (zh ? '重试取消' : 'Retry cancellation')}</button>}
            {!challenge && access.grantId && <button type="button" disabled={!!busy || unlinkWait > 0} onClick={() => setConfirm(true)}>
              {zh ? '解除关联' : 'Unlink'}</button>}
          </div>}
          {(busy || visibleMessage) && <p role="status">{busy ? (zh ? '处理中…' : 'Working…') : visibleMessage && text(feedback[visibleMessage])}
            {limitWait > 0 && ' (' + limitWait + 's)'}</p>}
        </>}
        <p className="xq-help">{zh ? '在 QQ 私聊星枢 Bot 发送 ' : 'In a private QQ chat with XingShu Bot, send '}
          <code translate="no">趴身份</code>{zh ? ' 可检查 Bot 自身授权，平台关联需另行确认。'
            : ' to check the bot’s own access. Platform linking requires separate consent.'}</p>
      </>}
    </div>
  </section>;
}
