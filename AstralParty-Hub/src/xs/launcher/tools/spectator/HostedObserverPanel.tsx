import { useCallback, useEffect, useRef, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { openUrl } from '@tauri-apps/plugin-opener';
import {
  cancelHostedObserverAuth,
  confirmHostedObserver,
  DEFAULT_HOSTED_OBSERVER_AGREEMENT,
  hostedActionConfirmed,
  listMyHostedObservers,
  needsSeparateAck,
  pollHostedObserverAuth,
  readHostedObservers,
  removeHostedObserver,
  setHostedObserverPaused,
  startHostedObserverNativeAuth,
  startHostedObserverQrAuth,
  yieldHostedObserver,
  type HostedObserverAgreement,
  type HostedObserverItem,
} from '../../../../services/cloudManagedAccountProvider';
import { gameAccountService } from '../../../../services/gameAccountService';
import { isTauriRuntime } from '../../../../shared/runtime';
import { plainRichGameName } from '../../../../shared/richGameName';
import { errorText } from '../../errorText';
import { platformText } from './words';

type LocalChannel = { platform: string; appId: string; label: string; updatedAt: number };

const HOSTED_PLATFORM_LABELS: Record<string, [string, string]> = {
  STEAM_CN: ['Steam 国服', 'Steam CN'],
  STEAM_GLOBAL: ['Steam 国际服', 'Steam Global'],
  TAPTAP: ['TapTap', 'TapTap'],
  BILIBILI: ['哔哩哔哩 (B站)', 'Bilibili'],
  WEGAME: ['WeGame', 'WeGame'],
  PHONE_CN: ['Feimo 通行证', 'Feimo Pass'],
  XIAOMI: ['小米渠道', 'Xiaomi'],
  VIVO: ['vivo 渠道', 'vivo'],
  OPPO: ['OPPO 渠道', 'OPPO'],
  M4399: ['4399 渠道', '4399'],
  HUAWEI: ['华为/鸿蒙', 'Huawei / HarmonyOS'],
  ANDROID_CN: ['安卓国服', 'Android CN'],
};

function hostedPlatformLabel(platform: string, osName: string | undefined, zh: boolean): string {
  const key = (platform || '').toUpperCase();
  const base = HOSTED_PLATFORM_LABELS[key]?.[zh ? 0 : 1] || platformText(key, zh);
  if (osName === 'android') return zh ? `${base} · 手机端` : `${base} · Mobile`;
  if (osName === 'windows') return zh ? `${base} · 电脑端` : `${base} · PC`;
  return base;
}

function stateBadgeText(item: HostedObserverItem, zh: boolean): { text: string; tone: 'ok' | 'busy' | 'warn' | 'muted' } {
  if (item.paused || item.state === 'paused') {
    return { text: zh ? '已暂停调度' : 'Paused', tone: 'muted' };
  }
  if (item.yielded || item.state === 'yielded') {
    const mins = Number.isFinite(item.yieldRemaining) ? Math.ceil(item.yieldRemaining / 60) : 0;
    if (mins <= 0) return { text: zh ? '云端已退让' : 'Yielded for owner', tone: 'warn' };
    return {
      text: zh ? `本人在线避让中（约 ${mins} 分钟）` : `Yielded for owner (~${mins}m)`,
      tone: 'warn',
    };
  }
  if (item.alive === false || ['offline', 'expired', 'error', 'unavailable'].includes(item.state)) {
    return { text: zh ? '暂不可用' : 'Unavailable', tone: 'warn' };
  }
  if (item.watching) {
    return item.servingOwner
      ? { text: zh ? '优先服务主账号中' : 'Serving your main', tone: 'ok' }
      : { text: zh ? '公共观战服务中' : 'Serving public watch', tone: 'busy' };
  }
  if (!['idle', 'ready', 'available'].includes(item.state) && item.alive !== true) {
    return { text: zh ? '状态未知' : 'Status unknown', tone: 'muted' };
  }
  return { text: zh ? '空闲待命（主号优先）' : 'Idle · Owner priority', tone: 'ok' };
}

export function HostedObserverPanel({
  zh,
  mainPlayerId,
  cloudSelected,
  currentPool,
  onPoolChanged,
}: {
  zh: boolean;
  mainPlayerId: number | null;
  cloudSelected: boolean;
  currentPool: { idle: number; total: number } | null;
  onPoolChanged?: () => void;
}) {
  const desktop = isTauriRuntime();
  const [agreement, setAgreement] = useState<HostedObserverAgreement>(DEFAULT_HOSTED_OBSERVER_AGREEMENT);
  const [observers, setObservers] = useState<HostedObserverItem[]>([]);
  const [lastListPool, setPoolSummary] = useState<{ total: number; idle: number } | null>(null);
  const poolSummary = cloudSelected ? currentPool : lastListPool;
  const [localChannels, setLocalChannels] = useState<LocalChannel[]>([]);
  const [loading, setLoading] = useState(false);
  const [enrollingOpen, setEnrollingOpen] = useState(false);
  const [agreed, setAgreed] = useState(false);
  const [qrGrant, setQrGrant] = useState<{ attemptId: string; loginUrl: string; qrPng: string; expiresIn: number } | null>(null);
  const [activeAttemptId, setActiveAttemptId] = useState('');
  const [waitingLabel, setWaitingLabel] = useState('');
  const [notice, setNotice] = useState<{ text: string; tone: 'info' | 'ok' | 'error' } | null>(null);
  const [busyUid, setBusyUid] = useState('');
  const [listError, setListError] = useState('');
  const ownerRevision = useRef(0);
  const actionPending = useRef(false);
  const previewTitle = useRef<HTMLElement>(null);
  const [copiedUrl, setCopiedUrl] = useState(false);

  const pollTimerRef = useRef<number | null>(null);
  const attemptRef = useRef('');
  const [preview, setPreview] = useState<{ uid: string | null; nick: string } | null>(null);
  const [manualUid, setManualUid] = useState('');
  const [checked, setChecked] = useState(false);
  const [confirming, setConfirming] = useState(false);
  const [showList, setShowList] = useState(false);
  const [hasHistory, setHasHistory] = useState(false);
  const [loaded, setLoaded] = useState(false);
  const fetchList = cloudSelected || enrollingOpen || showList || hasHistory;
  const boundId = gameAccountService.getBindingByRole('MAIN')?.playerId;
  const ownerMainUid = mainPlayerId || boundId ? String(mainPlayerId || boundId) : undefined;
  const approvalUid = preview?.uid || manualUid.trim().replace(/^0+/, '');
  const isMain = !!approvalUid && (approvalUid === ownerMainUid || approvalUid === String(boundId));
  const requireAck = needsSeparateAck(ownerMainUid, preview?.uid ?? null);
  const allowConfirm = agreed && !confirming && !loading && !busyUid && !isMain && !!approvalUid && (!requireAck || checked);
  const authGeneration = useRef(0);
  const listGeneration = useRef(0);
  const submitting = useRef(false);

  const invalidate = useCallback(() => {
    authGeneration.current++;
    if (pollTimerRef.current !== null) window.clearTimeout(pollTimerRef.current);
    pollTimerRef.current = null;
    const active = attemptRef.current;
    attemptRef.current = '';
    if (active && !submitting.current) void cancelHostedObserverAuth(active);
    submitting.current = false;
  }, []);

  const clearAuthAttempt = useCallback(() => {
    invalidate();
    setActiveAttemptId('');
    setQrGrant(null);
    setWaitingLabel('');
    setPreview(null);
    setManualUid('');
    setChecked(false);
    setConfirming(false);
    setCopiedUrl(false);
  }, [invalidate]);

  const refresh = useCallback(async () => {
    if (!desktop) return;
    const request = ++listGeneration.current;
    setLoading(true);
    setListError('');
    try {
      const res = await listMyHostedObservers(ownerMainUid);
      if (request !== listGeneration.current) return;
      const items = readHostedObservers(res?.observers);
      const terms = res?.agreement;
      if (terms && typeof terms.title === 'string' && typeof terms.version === 'string' &&
          Array.isArray(terms.clauses) && terms.clauses.length && terms.clauses.every(c => typeof c === 'string')) {
        setAgreement(terms);
      }
      if (!items) {
        throw new Error(zh ? '暂时无法读取托管列表。' : 'Could not load hosted alts.');
      }
      setObservers(items);
      const pool = res.pool;
      setPoolSummary(pool && Number.isSafeInteger(pool.total) && Number.isSafeInteger(pool.idle)
        && pool.idle >= 0 && pool.total >= pool.idle ? pool : null);
      if (items.length) setHasHistory(true);
      setLoaded(true);
    } catch (err) {
      if (request !== listGeneration.current) return;
      // A completed mutation and the subsequent list read are separate outcomes.
      setLoaded(false);
      setObservers([]);
      setPoolSummary(null);
      setListError(errorText(err, zh));
    } finally {
      if (request === listGeneration.current) setLoading(false);
    }
  }, [desktop, ownerMainUid, zh]);

  // This check is entirely local. Do not query the pool just to decide whether to show the list.
  useEffect(() => {
    if (!desktop || cloudSelected) return;
    let active = true;
    void Promise.resolve().then(() => active && invoke<boolean>('hosted_observer_has_history')).then((known) => {
      if (active && known === true) setHasHistory(true);
    }).catch(() => {});
    return () => { active = false; };
  }, [desktop, cloudSelected]);

  useEffect(() => {
    // StrictMode can immediately unmount the first effect. Only the surviving one may send.
    let active = true;
    if (fetchList) void Promise.resolve().then(() => { if (active) void refresh(); });
    else {
      setListError('');
      setLoading(false);
      setLoaded(false);
      setPoolSummary(null);
      setObservers([]);
    }
    return () => { active = false; listGeneration.current++; };
  }, [fetchList, refresh, boundId]);

  useEffect(() => {
    clearAuthAttempt();
    setAgreed(false);
    setNotice(null);
    setObservers([]);
    setPoolSummary(null);
    setLoaded(false);
    setBusyUid('');
    setListError('');
    return () => {
      ownerRevision.current++;
      actionPending.current = false;
      invalidate();
    };
  }, [ownerMainUid, boundId, clearAuthAttempt, invalidate]);

  useEffect(() => {
    if (preview) previewTitle.current?.focus();
  }, [preview]);

  useEffect(() => {
    // A changed agreement needs fresh consent even if a QR code was already open.
    clearAuthAttempt();
    setAgreed(false);
  }, [agreement.version, clearAuthAttempt]);

  useEffect(() => {
    if (!enrollingOpen || !desktop) return;
    let active = true;
    void invoke<{ channels: LocalChannel[] }>('detect_local_channel_tokens').then((res) => {
      if (active) setLocalChannels(Array.isArray(res?.channels) ? res.channels : []);
    }).catch(() => { if (active) setLocalChannels([]); });
    return () => { active = false; };
  }, [enrollingOpen, desktop]);

  const startLogin = async (ch?: LocalChannel) => {
    if (!agreed || submitting.current || actionPending.current || loading || (waitingLabel && !qrGrant)) return;
    clearAuthAttempt();
    const generation = authGeneration.current;
    setNotice(null);
    setWaitingLabel(zh ? '正在验证小号身份…' : 'Checking the alt account…');
    const fail = (err: unknown) => {
      if (generation !== authGeneration.current) return;
      clearAuthAttempt();
      setNotice({ text: errorText(err, zh), tone: 'error' });
    };
    try {
      const common = { agreementAccepted: true, agreementVersion: agreement.version, ownerMainUid };
      const grant = ch
        ? await startHostedObserverNativeAuth({ ...common, platform: ch.platform, appId: ch.appId, label: ch.label })
        : await startHostedObserverQrAuth(common);
      const id = grant.attemptId;
      if (generation !== authGeneration.current) {
        void cancelHostedObserverAuth(id);
        return;
      }
      if ('qrPng' in grant) setQrGrant(grant);
      attemptRef.current = id;
      setActiveAttemptId(id);
      setWaitingLabel(zh ? '登录后请核对账号，再确认托管。' : 'Check the account after sign-in, then confirm hosting.');
      const step = async () => {
        if (generation !== authGeneration.current) return;
        try {
          const result = await pollHostedObserverAuth(id);
          if (generation !== authGeneration.current) return;
          if (result.status === 'confirm') {
            // The live main and the account bound on this PC can differ during a switch.
            const uid = String(result.uid ?? '').trim().replace(/^0+/, '');
            if (uid && (uid === ownerMainUid || uid === String(boundId))) {
              fail(zh ? `UID ${uid} 是主账号，已阻止托管。请使用专用小号登录。`
                : `UID ${uid} is your main. Hosting was blocked. Sign in with an alt.`);
              return;
            }
            setQrGrant(null);
            setWaitingLabel('');
            setPreview({ uid: /^\d{1,20}$/.test(uid) ? uid : null, nick: plainRichGameName(result.nick || '') });
            return;
          }
          if (result.status === 'pending' || result.status === 'waiting' || result.status === 'scanned') {
            pollTimerRef.current = window.setTimeout(() => void step(), 2000);
            return;
          }
          fail(result.message || (zh ? '本次授权已失效，请重新登录小号。' : 'Authorization expired. Sign in to the alt again.'));
        } catch (err) { fail(err); }
      };
      pollTimerRef.current = window.setTimeout(() => void step(), 1800);
    } catch (err) { fail(err); }
  };

  const confirm = async () => {
    if (!allowConfirm || !preview || submitting.current || actionPending.current || !attemptRef.current) return;
    const owner = ownerRevision.current;
    const generation = authGeneration.current;
    submitting.current = true;
    setConfirming(true);
    setNotice(null);
    try {
      const result = await confirmHostedObserver(attemptRef.current, approvalUid, ownerMainUid, requireAck && checked);
      if (generation !== authGeneration.current) return;
      if (result?.enrolled !== true || result.status !== 'succeeded' ||
          (result.observer?.uid != null && String(result.observer.uid) !== approvalUid)) {
        throw new Error(zh ? '无法确认托管的小号，请核对托管列表。' : 'Check the hosted list to confirm which alt was enrolled.');
      }
      clearAuthAttempt();
      setEnrollingOpen(false);
      setAgreed(false);
      setHasHistory(true);
      const uid = result.observer?.uid;
      setNotice({
        text: uid
          ? zh ? `小号 UID ${uid} 已加入云端观战池。` : `Alt UID ${uid} joined the cloud pool.`
          : zh ? '已提交托管，请在列表中核对账号。' : 'Hosting submitted. Check the account in the list.',
        tone: 'ok',
      });
      if (owner === ownerRevision.current) onPoolChanged?.();
      await refresh();
    } catch (err) {
      if (generation !== authGeneration.current) return;
      submitting.current = false;
      clearAuthAttempt();
      setNotice({ text: errorText(err, zh), tone: 'error' });
    }
  };

  const changeObserver = async (item: HostedObserverItem, action: 'yield' | 'remove' | 'pause' | 'resume') => {
    if (busyUid || confirming || loading || actionPending.current) return;
    const owner = ownerRevision.current;
    const uid = String(item.uid);
    actionPending.current = true;
    setBusyUid(uid);
    setNotice(null);
    try {
      const result = action === 'remove' ? await removeHostedObserver(uid, ownerMainUid)
        : action === 'yield' ? await yieldHostedObserver(uid, '用户准备在本机登录托管小号，请云端退让。', ownerMainUid)
        : await setHostedObserverPaused(uid, action === 'pause', ownerMainUid);
      if (owner !== ownerRevision.current) return;
      const confirmed = hostedActionConfirmed(action, result, uid);
      const message = {
        yield: zh ? `云端已确认对 UID ${uid} 退让。` : `Cloud yield confirmed for UID ${uid}.`,
        remove: zh ? `已撤回小号 UID ${uid} 的托管。` : `Stopped hosting UID ${uid}.`,
        pause: zh ? `已暂停调度小号 UID ${uid}。` : `Paused cloud dispatch for UID ${uid}.`,
        resume: zh ? `已恢复调度小号 UID ${uid}。` : `Resumed cloud dispatch for UID ${uid}.`,
      }[action];
      setNotice(confirmed ? { text: message, tone: 'ok' } : {
        text: action === 'yield'
          ? zh ? '云端没有确认退让。请先核对小号状态，暂时不要登录游戏。'
            : 'Cloud yield was not confirmed. Check the alt before signing in to the game.'
          : zh ? '未能确认操作结果，请核对托管列表。' : 'Could not confirm the change. Check the hosted accounts.',
        tone: 'error',
      });
      if (confirmed && action === 'remove') setObservers((list) => list.filter(entry => entry.uid !== item.uid));
      if (owner === ownerRevision.current) onPoolChanged?.();
      await refresh();
    } catch (err) {
      if (owner === ownerRevision.current) setNotice({ text: errorText(err, zh), tone: 'error' });
    } finally {
      if (owner === ownerRevision.current) {
        actionPending.current = false;
        setBusyUid('');
      }
    }
  };

  const handleCopyUrl = () => {
    if (!qrGrant?.loginUrl) return;
    const attempt = qrGrant.attemptId;
    void Promise.resolve().then(() => navigator.clipboard.writeText(qrGrant.loginUrl)).then(() => {
      if (attempt !== attemptRef.current) return;
      setCopiedUrl(true);
      window.setTimeout(() => { if (attempt === attemptRef.current) setCopiedUrl(false); }, 2000);
    }).catch(() => {
      if (attempt === attemptRef.current) setNotice({ text: zh ? '未能复制链接，请扫码登录。' : 'Could not copy the link. Scan the code instead.', tone: 'error' });
    });
  };

  if (!desktop) return null;

  return (
    <section className="xs-hosted-panel" aria-labelledby="xs-hosted-heading">
      <div className="xs-look-section-head">
        <div>
          <h2 className="xs-h-section" id="xs-hosted-heading">
            {zh ? '加入托管云端观战账号' : 'Contribute a Cloud-Hosted Spectator Alt'}
          </h2>
          <p className="xs-muted xs-hosted-sub">
            {zh
              ? '将专用小号加入云端观战池，主账号开局时可优先使用。查看列表或加入托管时会发送设备标识、主账号 UID（如有）和已有的登录凭证。'
              : 'Your main gets priority on your hosted alt. Viewing the list or enrolling shares your device ID, main UID (if known) and available sign-in tokens with XingShu.'}
          </p>
        </div>
        <div className="xs-chip-row">
          {poolSummary && (
            <span className="xs-hosted-metric">
              {zh
                ? `共享池 ${poolSummary.idle}/${poolSummary.total} 空闲`
                : `Pool ${poolSummary.idle}/${poolSummary.total} idle`}
            </span>
          )}
          {!fetchList && (
            <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={() => setShowList(true)}>
              {zh ? '查看托管的小号' : 'View hosted alts'}
            </button>
          )}
          <button
            type="button"
            className="xs-btn xs-btn--primary xs-btn--sm"
            disabled={confirming}
            onClick={() => {
              if (enrollingOpen) {
                clearAuthAttempt();
                setAgreed(false);
                setEnrollingOpen(false);
              } else {
                setEnrollingOpen(true);
              }
            }}
          >
            {enrollingOpen
              ? zh
                ? '收起加入向导'
                : 'Close enrollment'
              : zh
                ? '加入托管小号（全端登录）'
                : 'Enroll alt (All platforms)'}
          </button>
        </div>
      </div>

      {notice && (
        <p className="xs-hosted-notice" data-tone={notice.tone} role="status">
          {notice.text}
        </p>
      )}

      {listError && <p className="xs-hosted-notice" data-tone="error" role="alert">{listError}</p>}

      {enrollingOpen && (
        <div className="xs-hosted-wizard">
          <div className="xs-hosted-treaty">
            <div className="xs-hosted-treaty-head">
              <strong>{zh ? `《${agreement.title}》` : 'XingShu Cloud Spectator Hosting Agreement'}</strong>
              <span className="xs-hosted-ver">v{agreement.version}</span>
            </div>
            <ol className="xs-hosted-clauses">
              {agreement.clauses.map((clause, idx) => (
                <li key={idx}>{clause}</li>
              ))}
            </ol>
            <label className="xs-hosted-agree">
              <input
                type="checkbox"
                checked={agreed}
                disabled={confirming || loading}
                onChange={(e) => {
                  if (!e.target.checked) clearAuthAttempt();
                  setAgreed(e.target.checked);
                  if (e.target.checked && notice?.tone === 'error') setNotice(null);
                }}
              />
              <span>
                {zh
                  ? '我已阅读并同意上述条约，确认登录的是专用小号（非主号），允许星枢在我离线时用它只读观战。首次验证可能会让该账号掉线，请先退出游戏。'
                  : 'I agree to the terms and allow read-only spectating on this dedicated alt while I am offline. Exit the game first. Verification may disconnect the alt.'}
              </span>
            </label>
          </div>

          {preview ? (
            <div className="xs-hosted-method-group">
              <strong className="xs-hosted-method-title" role="status" ref={previewTitle} tabIndex={-1}><span className="xs-half">
                {preview.uid
                  ? zh ? `即将托管 ${preview.nick || '小号'}（UID ${preview.uid}）` : `Host ${preview.nick || 'alt'} (UID ${preview.uid})?`
                  : zh ? '未能核实小号 UID' : 'Could not verify the alt UID'}
              </span></strong>
              {!preview.uid && (
                <>
                  <p>{zh
                    ? '服务端未返回 UID，无法自动排除主账号。请核对刚登录的小号并填写其 UID。无法确认时请取消。'
                    : 'No UID was returned. We cannot rule out your main account. Check the signed-in alt and enter its UID, or cancel if unsure.'}</p>
                  <input className="xs-input" inputMode="numeric" maxLength={20} value={manualUid}
                    aria-label={zh ? '小号 UID' : 'Alt UID'} placeholder={zh ? '输入小号 UID' : 'Enter alt UID'}
                    disabled={confirming}
                    onChange={(e) => { if (/^[0-9]*$/.test(e.target.value)) { setManualUid(e.target.value); setChecked(false); } }} />
                </>
              )}
              {requireAck && (
                <>
                  {!ownerMainUid && <p>{zh
                    ? '还没有识别到主账号，暂时无法自动排除主账号。请确认刚登录的是专用小号。'
                    : 'No main account has been identified. Make sure the account you just signed in to is a dedicated alt.'}</p>}
                  <label className="xs-hosted-agree">
                    <input type="checkbox" checked={checked} disabled={confirming || !approvalUid || isMain}
                      onChange={(e) => setChecked(e.target.checked)} />
                    {zh ? '我已核对刚登录的是这个专用小号。' : 'I checked that I signed in to this dedicated alt.'}
                  </label>
                </>
              )}
              {isMain ? (
                <p className="xs-hosted-notice" data-tone="error" role="alert">
                  {zh ? `UID ${approvalUid} 是主账号，不能托管。` : `UID ${approvalUid} is your main and cannot be hosted.`}
                </p>
              ) : (
                <p>{zh ? '确认后，星枢可在此小号离线时使用它观战。可随时暂停或撤回。'
                  : 'After confirmation, XingShu can spectate with this alt while it is offline. Pause or withdraw at any time.'}</p>
              )}
              <div className="xs-chip-row">
                <button type="button" className="xs-btn xs-btn--primary xs-btn--sm"
                  disabled={!allowConfirm} onClick={() => void confirm()}>
                  {confirming ? (zh ? '正在托管…' : 'Enrolling…') : (zh ? '确认托管' : 'Confirm hosting')}
                </button>
                <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" disabled={confirming} onClick={clearAuthAttempt}>
                  {zh ? '取消授权' : 'Cancel authorization'}
                </button>
              </div>
            </div>
          ) : (
            <div className="xs-hosted-methods">
              <div className="xs-hosted-method-group">
                <div className="xs-hosted-method-title">
                  {zh ? '方式一：全端通用登录（推荐 · 覆盖电脑 + 手机全渠道）' : 'Option 1: All-Platform Login (PC + Mobile)'}
                </div>
                <p className="xs-muted">
                  {zh
                    ? '打开授权页或手机扫码即可登录：Feimo 手机号、Steam、哔哩哔哩、TapTap、WeGame，或用手机浏览器拉起星枢安卓助手一键读取小米 / vivo / OPPO / 4399 等手机渠道小号。'
                    : 'Sign in with Feimo phone, Steam, Bilibili, TapTap, WeGame, or scan on mobile to authorize Xiaomi / vivo / OPPO / 4399 / TapTap / Bilibili alts.'}
                </p>
                <div className="xs-chip-row">
                  <button
                    type="button"
                    className="xs-btn xs-btn--primary xs-btn--sm"
                    disabled={!agreed || !!busyUid || loading || Boolean(waitingLabel && !qrGrant)}
                    onClick={() => void startLogin()}
                  >
                    {qrGrant
                      ? zh
                        ? '重新生成全端登录二维码'
                        : 'Regenerate QR'
                      : zh
                        ? '全端扫码 / 浏览器登录小号'
                        : 'All-platform QR / Browser login'}
                  </button>
                  {activeAttemptId && (
                    <button
                      type="button"
                      className="xs-btn xs-btn--quiet xs-btn--sm"
                      onClick={clearAuthAttempt}
                    >
                      {zh ? '取消本次授权' : 'Cancel'}
                    </button>
                  )}
                </div>
              </div>

              {localChannels.length > 0 && (
                <div className="xs-hosted-method-group">
                  <div className="xs-hosted-method-title">
                    {zh ? '方式二：使用本机渠道登录' : 'Option 2: Sign in with a local PC account'}
                  </div>
                  <p className="xs-muted">
                    {zh
                      ? '先确认这个渠道上次登录的是小号，并退出该小号的游戏。点击后会将渠道登录凭证发送给星枢验证，核对账号并确认后才会托管。'
                      : 'Check that you last used an alt on this channel and closed its game. Sign-in sends the channel credential to XingShu for verification. Hosting requires a separate confirmation.'}
                  </p>
                  <div className="xs-chip-row">
                    {localChannels.map((ch) => (
                      <button
                        key={`${ch.platform}:${ch.appId}`}
                        type="button"
                        className="xs-btn xs-btn--outline xs-btn--sm"
                        disabled={!agreed || !!busyUid || loading || Boolean(waitingLabel)}
                        onClick={() => void startLogin(ch)}
                      >
                        {zh ? `使用 ${ch.label} 登录` : `Sign in with ${ch.label}`}
                      </button>
                    ))}
                  </div>
                </div>
              )}
            </div>
          )}

          {waitingLabel && (
            <p className="xs-muted xs-hosted-waiting" role="status">
              {waitingLabel}
            </p>
          )}

          {qrGrant && (
            <div className="xs-hosted-qr-box">
              <img
                src={`data:image/png;base64,${qrGrant.qrPng}`}
                alt={zh ? '托管云端观战小号授权二维码' : 'Hosted observer auth QR'}
                className="xs-hosted-qr-img"
              />
              <div className="xs-hosted-qr-actions">
                <p className="xs-muted">
                  {zh
                    ? '用手机扫码或在电脑浏览器中登录专用小号。回到这里核对昵称和 UID，确认后才会托管。'
                    : 'Scan on mobile or sign in with a browser. Return here to check the nickname and UID before confirming.'}
                </p>
                <div className="xs-chip-row">
                  <button
                    type="button"
                    className="xs-btn xs-btn--primary xs-btn--sm"
                    onClick={() => void openUrl(qrGrant.loginUrl).catch(() => {
                      if (qrGrant.attemptId === attemptRef.current) setNotice({
                        text: zh ? '未能打开浏览器，请扫码登录。' : 'Could not open the browser. Scan the code instead.', tone: 'error',
                      });
                    })}
                  >
                    {zh ? '在浏览器中打开登录' : 'Open in browser'}
                  </button>
                  <button
                    type="button"
                    className="xs-btn xs-btn--outline xs-btn--sm"
                    onClick={handleCopyUrl}
                  >
                    {copiedUrl ? (zh ? '已复制链接' : 'Copied') : zh ? '复制授权链接' : 'Copy link'}
                  </button>
                </div>
              </div>
            </div>
          )}
        </div>
      )}

      {observers.length > 0 ? (
        <ul className="xs-rows xs-hosted-list">
          {observers.map((item) => {
            const badge = stateBadgeText(item, zh);
            const busy = !!busyUid || confirming || loading;
            return (
              <li className="xs-row xs-hosted-item" key={item.uid}>
                <span className="xs-tile xs-spec-tile" aria-hidden="true">
                  {zh ? '云' : 'C'}
                </span>
                <div className="xs-row-main">
                  <span className="xs-row-title">
                    {plainRichGameName(item.nick) || `UID ${item.uid}`}{' '}
                    <span className="xs-hosted-uid">UID {item.uid}</span>
                    <span className="xs-hosted-badge" data-tone={badge.tone}>
                      {badge.text}
                    </span>
                  </span>
                  <span className="xs-row-note">
                    {hostedPlatformLabel(item.platform, item.os, zh)}
                    {item.ownerMainUid
                      ? zh
                        ? ` · 优先服务主号 UID ${item.ownerMainUid}`
                        : ` · Priority for main UID ${item.ownerMainUid}`
                      : zh
                        ? ' · 优先服务当前设备与绑定账号'
                        : ' · Priority for this Hub & account'}
                    {item.yieldReason ? ` · ${item.yieldReason}` : ''}
                  </span>
                </div>
                <div className="xs-chip-row">
                  {!item.paused && !item.yielded && (
                    <button
                      type="button"
                      className="xs-btn xs-btn--quiet xs-btn--sm"
                      disabled={busy}
                      title={zh ? '请求云端避让 30 分钟，请等云端确认后再登录' : 'Request a 30-minute break. Wait for confirmation before signing in.'}
                      onClick={() => void changeObserver(item, 'yield')}
                    >
                      {zh ? '我要登录（避让）' : 'Yield 30m'}
                    </button>
                  )}
                  <button
                    type="button"
                    className="xs-btn xs-btn--outline xs-btn--sm"
                    disabled={busy}
                    onClick={() => void changeObserver(item, item.paused ? 'resume' : 'pause')}
                  >
                    {item.paused ? (zh ? '恢复托管' : 'Resume') : zh ? '暂停' : 'Pause'}
                  </button>
                  <button
                    type="button"
                    className="xs-btn xs-btn--quiet xs-btn--sm"
                    disabled={busy}
                    onClick={() => void changeObserver(item, 'remove')}
                  >
                    {zh ? '撤回托管' : 'Withdraw'}
                  </button>
                </div>
              </li>
            );
          })}
        </ul>
      ) : fetchList && (
        <p className="xs-muted xs-hosted-empty">
          {loading
            ? zh
              ? '正在读取你托管的云端观战小号…'
              : 'Loading your hosted alts…'
            : loaded
              ? zh ? '暂无托管小号。不加入托管也可使用共享观战池。' : 'No hosted alts. You can still use the shared pool.'
              : <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={() => void refresh()}>
                  {zh ? '重新读取托管列表' : 'Retry loading hosted alts'}
                </button>}
        </p>
      )}
    </section>
  );
}
