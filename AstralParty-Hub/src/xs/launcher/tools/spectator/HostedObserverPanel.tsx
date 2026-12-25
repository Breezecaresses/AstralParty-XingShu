import { useCallback, useEffect, useRef, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { openUrl } from '@tauri-apps/plugin-opener';
import {
  cancelHostedObserverAuth,
  DEFAULT_HOSTED_OBSERVER_AGREEMENT,
  listMyHostedObservers,
  pollHostedObserverAuth,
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
    const mins = Math.max(1, Math.ceil((item.yieldRemaining || 0) / 60));
    return {
      text: zh ? `本人在线避让中（约 ${mins} 分钟）` : `Yielded for owner (~${mins}m)`,
      tone: 'warn',
    };
  }
  if (item.watching) {
    return item.servingOwner
      ? { text: zh ? '优先服务主账号中' : 'Serving your main', tone: 'ok' }
      : { text: zh ? '公共观战服务中' : 'Serving public watch', tone: 'busy' };
  }
  return { text: zh ? '空闲待命（主号优先）' : 'Idle · Owner priority', tone: 'ok' };
}

export function HostedObserverPanel({
  zh,
  mainPlayerId,
  onPoolChanged,
}: {
  zh: boolean;
  mainPlayerId: number | null;
  onPoolChanged?: () => void;
}) {
  const desktop = isTauriRuntime();
  const [agreement, setAgreement] = useState<HostedObserverAgreement>(DEFAULT_HOSTED_OBSERVER_AGREEMENT);
  const [observers, setObservers] = useState<HostedObserverItem[]>([]);
  const [poolSummary, setPoolSummary] = useState<{ total: number; idle: number; watching: number; contributedTotal: number } | null>(null);
  const [localChannels, setLocalChannels] = useState<LocalChannel[]>([]);
  const [loading, setLoading] = useState(false);
  const [enrollingOpen, setEnrollingOpen] = useState(false);
  const [agreed, setAgreed] = useState(false);
  const [qrGrant, setQrGrant] = useState<{ attemptId: string; loginUrl: string; qrPng: string; expiresIn: number } | null>(null);
  const [activeAttemptId, setActiveAttemptId] = useState('');
  const [waitingLabel, setWaitingLabel] = useState('');
  const [notice, setNotice] = useState<{ text: string; tone: 'info' | 'ok' | 'error' } | null>(null);
  const [busyUid, setBusyUid] = useState('');
  const [copiedUrl, setCopiedUrl] = useState(false);

  const pollTimerRef = useRef<number | null>(null);
  const attemptRef = useRef('');
  attemptRef.current = activeAttemptId;

  const ownerMainUid = mainPlayerId
    ? String(mainPlayerId)
    : (() => {
        const b = gameAccountService.getBindingByRole('MAIN');
        return b?.playerId ? String(b.playerId) : undefined;
      })();

  const clearAuthAttempt = useCallback(() => {
    if (pollTimerRef.current !== null) {
      window.clearTimeout(pollTimerRef.current);
      pollTimerRef.current = null;
    }
    if (attemptRef.current) {
      void cancelHostedObserverAuth(attemptRef.current);
    }
    setActiveAttemptId('');
    setQrGrant(null);
    setWaitingLabel('');
  }, []);

  const refresh = useCallback(async () => {
    if (!desktop) return;
    setLoading(true);
    try {
      const [res, detected] = await Promise.all([
        listMyHostedObservers(ownerMainUid),
        invoke<{ channels: LocalChannel[] }>('detect_local_channel_tokens').catch(() => ({ channels: [] as LocalChannel[] })),
      ]);
      if (res?.agreement?.clauses?.length) setAgreement(res.agreement);
      setObservers(Array.isArray(res?.observers) ? res.observers : []);
      if (res?.pool) setPoolSummary(res.pool);
      setLocalChannels(Array.isArray(detected?.channels) ? detected.channels : []);
    } catch (err) {
      setNotice({
        text: err instanceof Error ? err.message : zh ? '暂时无法获取托管小号列表。' : 'Could not load hosted alts.',
        tone: 'error',
      });
    } finally {
      setLoading(false);
    }
  }, [desktop, ownerMainUid, zh]);

  useEffect(() => {
    void refresh();
    return () => {
      if (pollTimerRef.current !== null) window.clearTimeout(pollTimerRef.current);
      if (attemptRef.current) void cancelHostedObserverAuth(attemptRef.current);
    };
  }, [refresh]);

  const startPolling = useCallback(
    (attemptId: string) => {
      const step = async () => {
        if (attemptRef.current !== attemptId) return;
        try {
          const res = await pollHostedObserverAuth(attemptId);
          if (attemptRef.current !== attemptId) return;
          if (res.status === 'succeeded') {
            setActiveAttemptId('');
            setQrGrant(null);
            setWaitingLabel('');
            setEnrollingOpen(false);
            const nick = plainRichGameName(res.observer?.nick || '') || `UID ${res.observer?.uid || ''}`;
            setNotice({
              text: zh
                ? `托管小号「${nick}」（UID ${res.observer?.uid ?? ''}）已成功加入星枢云端观战池！主账号对局将优先调用，本人上线绝不顶号。`
                : `Hosted alt "${nick}" (UID ${res.observer?.uid ?? ''}) joined the cloud pool with owner priority and anti-kick-out protection.`,
              tone: 'ok',
            });
            await refresh();
            onPoolChanged?.();
            return;
          }
          if (res.status === 'expired' || res.status === 'superseded' || res.status === 'failed') {
            setActiveAttemptId('');
            setQrGrant(null);
            setWaitingLabel('');
            setNotice({
              text:
                res.message ||
                (zh
                  ? '本次托管授权已过期或未完成，请重试。'
                  : 'Hosting authorization expired or failed. Please try again.'),
              tone: 'error',
            });
            return;
          }
          pollTimerRef.current = window.setTimeout(() => void step(), 2000);
        } catch (err) {
          if (attemptRef.current !== attemptId) return;
          setActiveAttemptId('');
          setQrGrant(null);
          setWaitingLabel('');
          setNotice({
            text: err instanceof Error ? err.message : zh ? '托管入池失败，请重试。' : 'Failed to enroll hosted alt.',
            tone: 'error',
          });
        }
      };
      pollTimerRef.current = window.setTimeout(() => void step(), 1800);
    },
    [onPoolChanged, refresh, zh],
  );

  const handleStartQrAllPlatform = async () => {
    if (!agreed) {
      setNotice({
        text: zh ? '请先阅读并勾选同意《星枢托管云端观战小号条约》。' : 'Please review and accept the hosting agreement first.',
        tone: 'error',
      });
      return;
    }
    clearAuthAttempt();
    setNotice(null);
    setWaitingLabel(zh ? '正在生成全端托管授权二维码…' : 'Generating all-platform auth QR…');
    try {
      const grant = await startHostedObserverQrAuth({
        agreementAccepted: true,
        agreementVersion: agreement.version,
        ownerMainUid,
      });
      setQrGrant(grant);
      setActiveAttemptId(grant.attemptId);
      setWaitingLabel(zh ? '等待全端小号完成登录（支持 PC 与手机全渠道）…' : 'Waiting for alt login (all PC & mobile channels)…');
      startPolling(grant.attemptId);
    } catch (err) {
      setWaitingLabel('');
      setNotice({
        text: err instanceof Error ? err.message : zh ? '无法发起全端托管登录。' : 'Could not start hosting login.',
        tone: 'error',
      });
    }
  };

  const handleStartNativeChannel = async (ch: LocalChannel) => {
    if (!agreed) {
      setNotice({
        text: zh ? '请先阅读并勾选同意《星枢托管云端观战小号条约》。' : 'Please review and accept the hosting agreement first.',
        tone: 'error',
      });
      return;
    }
    clearAuthAttempt();
    setNotice(null);
    setWaitingLabel(zh ? `正在读取本机 ${ch.label} 小号凭据并接入云端池…` : `Enrolling local ${ch.label} alt…`);
    try {
      const res = await startHostedObserverNativeAuth({
        platform: ch.platform,
        appId: ch.appId,
        agreementAccepted: true,
        agreementVersion: agreement.version,
        ownerMainUid,
        label: ch.label,
      });
      setActiveAttemptId(res.attemptId);
      startPolling(res.attemptId);
    } catch (err) {
      setWaitingLabel('');
      setNotice({
        text: err instanceof Error ? err.message : zh ? '本机渠道票据托管失败。' : 'Local channel enrollment failed.',
        tone: 'error',
      });
    }
  };

  const handleTogglePause = async (item: HostedObserverItem) => {
    setBusyUid(item.uid);
    setNotice(null);
    try {
      await setHostedObserverPaused(item.uid, !item.paused, ownerMainUid);
      setNotice({
        text: !item.paused
          ? zh
            ? `已暂停托管小号 UID ${item.uid} 的云端调度。`
            : `Paused cloud dispatch for UID ${item.uid}.`
          : zh
            ? `已恢复托管小号 UID ${item.uid} 的云端调度。`
            : `Resumed cloud dispatch for UID ${item.uid}.`,
        tone: 'ok',
      });
      await refresh();
      onPoolChanged?.();
    } catch (err) {
      setNotice({
        text: err instanceof Error ? err.message : zh ? '操作失败，请重试。' : 'Action failed.',
        tone: 'error',
      });
    } finally {
      setBusyUid('');
    }
  };

  const handleYieldNow = async (item: HostedObserverItem) => {
    setBusyUid(item.uid);
    setNotice(null);
    try {
      await yieldHostedObserver(item.uid, '用户准备亲自登录该托管小号，主动触发云端退让（30分钟绝不顶号）', ownerMainUid);
      setNotice({
        text: zh
          ? `已立即断开 UID ${item.uid} 的云端连接并避让 30 分钟，现在可安心登录游玩，绝不会顶号。`
          : `Disconnected UID ${item.uid} from cloud and yielded for 30 minutes.`,
        tone: 'ok',
      });
      await refresh();
      onPoolChanged?.();
    } catch (err) {
      setNotice({
        text: err instanceof Error ? err.message : zh ? '触发避让失败。' : 'Yield failed.',
        tone: 'error',
      });
    } finally {
      setBusyUid('');
    }
  };

  const handleRemove = async (item: HostedObserverItem) => {
    setBusyUid(item.uid);
    setNotice(null);
    try {
      await removeHostedObserver(item.uid, ownerMainUid);
      setNotice({
        text: zh
          ? `已撤回托管小号 UID ${item.uid}，服务端加密凭据已立即销毁。`
          : `Withdrew hosted alt UID ${item.uid} and wiped server credentials.`,
        tone: 'ok',
      });
      await refresh();
      onPoolChanged?.();
    } catch (err) {
      setNotice({
        text: err instanceof Error ? err.message : zh ? '撤回托管失败。' : 'Withdrawal failed.',
        tone: 'error',
      });
    } finally {
      setBusyUid('');
    }
  };

  const handleCopyUrl = () => {
    if (!qrGrant?.loginUrl) return;
    void navigator.clipboard.writeText(qrGrant.loginUrl).then(() => {
      setCopiedUrl(true);
      window.setTimeout(() => setCopiedUrl(false), 2000);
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
              ? '支持 PC（Steam / TapTap / B 站 / WeGame / Feimo）与手机全渠道小号（小米 / vivo / OPPO / 4399 / TapTap / B 站）托管上云。星枢按需共享调度，但你的绑定客户端主账号拥有绝对优先权，且本人上线自动避让绝不顶号。'
              : 'Enroll any PC or mobile alt into the XingShu cloud pool. XingShu dispatches it for read-only spectating while giving your bound main absolute priority and never kicking you offline.'}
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
          <button
            type="button"
            className="xs-btn xs-btn--primary xs-btn--sm"
            onClick={() => {
              if (enrollingOpen) {
                clearAuthAttempt();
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
                onChange={(e) => {
                  setAgreed(e.target.checked);
                  if (e.target.checked && notice?.tone === 'error') setNotice(null);
                }}
              />
              <span>
                {zh
                  ? '我已仔细阅读并同意上述《星枢托管云端观战小号条约》，确认所登录的是专用小号（非主号）且授权星枢在本人不在线时调用只读观战。'
                  : 'I have read and agree to the XingShu Cloud Spectator Hosting Agreement.'}
              </span>
            </label>
          </div>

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
                  disabled={!agreed || Boolean(activeAttemptId && !qrGrant)}
                  onClick={() => void handleStartQrAllPlatform()}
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
                  {zh ? '方式二：一键托管本机已登录过的 PC 渠道小号' : 'Option 2: Enroll Local PC Channel Alt'}
                </div>
                <p className="xs-muted">
                  {zh
                    ? '检测到本机曾运行以下 PC 渠道；请确认对应渠道最近登录的是小号（且已退出游戏客户端），点击即可直接安全入池：'
                    : 'Detected PC channels on this machine. Ensure the alt exited the client first:'}
                </p>
                <div className="xs-chip-row">
                  {localChannels.map((ch) => (
                    <button
                      key={`${ch.platform}:${ch.appId}`}
                      type="button"
                      className="xs-btn xs-btn--outline xs-btn--sm"
                      disabled={!agreed || Boolean(activeAttemptId)}
                      onClick={() => void handleStartNativeChannel(ch)}
                    >
                      {zh ? `托管本机 ${ch.label}` : `Enroll local ${ch.label}`}
                    </button>
                  ))}
                </div>
              </div>
            )}
          </div>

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
                    ? '用手机扫描左侧二维码（可直接在手机端登录手机渠道或 PC 渠道小号），或者直接在电脑浏览器打开完成登录。登录完成后本页会自动将其纳入云端观战池。'
                    : 'Scan on your phone (supports mobile & PC channels) or open in your browser. Once signed in, the alt joins the cloud pool automatically.'}
                </p>
                <div className="xs-chip-row">
                  <button
                    type="button"
                    className="xs-btn xs-btn--primary xs-btn--sm"
                    onClick={() => void openUrl(qrGrant.loginUrl)}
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
            const busy = busyUid === item.uid;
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
                      title={zh ? '我要自己登录这个小号，立即让云端断开并避让 30 分钟' : 'Yield cloud for 30 minutes so you can log in'}
                      onClick={() => void handleYieldNow(item)}
                    >
                      {zh ? '我要登录（避让）' : 'Yield 30m'}
                    </button>
                  )}
                  <button
                    type="button"
                    className="xs-btn xs-btn--outline xs-btn--sm"
                    disabled={busy}
                    onClick={() => void handleTogglePause(item)}
                  >
                    {item.paused ? (zh ? '恢复托管' : 'Resume') : zh ? '暂停' : 'Pause'}
                  </button>
                  <button
                    type="button"
                    className="xs-btn xs-btn--quiet xs-btn--sm"
                    disabled={busy}
                    onClick={() => void handleRemove(item)}
                  >
                    {zh ? '撤回托管' : 'Withdraw'}
                  </button>
                </div>
              </li>
            );
          })}
        </ul>
      ) : (
        <p className="xs-muted xs-hosted-empty">
          {loading
            ? zh
              ? '正在读取你托管的云端观战小号…'
              : 'Loading your hosted alts…'
            : zh
              ? '你还没有托管云端观战小号。即使不托管也可以直接使用星枢共享观战池；托管自己的小号后，可享受主账号绝对优先调度，且本人上线自动避让绝不顶号。'
              : 'You have not enrolled a hosted alt yet. You can still use the shared pool, or enroll one for guaranteed owner-priority scheduling.'}
        </p>
      )}
    </section>
  );
}
