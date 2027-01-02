import { useCallback, useEffect, useRef, useState, type RefObject } from 'react';
import { invoke } from '@tauri-apps/api/core';
import {
  cancelHostedObserverAuth,
  confirmHostedObserver,
  hostedAuthStep,
  needsSeparateAck,
  pollHostedObserverAuth,
  startHostedObserverNativeAuth,
  startHostedObserverQrAuth,
  type HostedObserverAgreement,
} from '../../../services/cloudManagedAccountProvider';
import { isTauriRuntime } from '../../../shared/runtime';
import { plainRichGameName } from '../../../shared/richGameName';
import { errorCode, errorText } from '../errorText';

/**
 * 把小号交给星枢云端的那一套：同意条约、登录小号、核对是哪个号、再确认一次。
 * 观战页的托管面板（HostedObserverPanel）和“看到队友的手牌”那一页共用，界面各画各的，安全检查只有这一份：
 * 没勾选条约不能登录，登录的是主账号会拦下，服务器没给 UID 时要自己填并另外勾选。
 */

export type LocalChannel = { platform: string; appId: string; label: string; updatedAt: number };
export type HostedNotice = { text: string; tone: 'info' | 'ok' | 'error' } | null;

/** 服务器给的条约写得完整才用，否则留着程序里带的那一份。 */
export function readAgreement(terms: HostedObserverAgreement | null | undefined): HostedObserverAgreement | null {
  return terms && typeof terms.title === 'string' && typeof terms.version === 'string' &&
    Array.isArray(terms.clauses) && terms.clauses.length && terms.clauses.every((clause) => typeof clause === 'string') ? terms : null;
}

export function useHostedAuth({
  zh,
  open,
  agreement,
  ownerMainUid,
  boundId,
  held,
  pending,
  setNotice,
  onEnrolled,
}: {
  zh: boolean;
  /** 登录小号的那一块开着，这时才去看这台电脑上有哪些渠道登录过。 */
  open: boolean;
  agreement: HostedObserverAgreement;
  /** 主账号：正在玩的那个，没有就是记录的那个。 */
  ownerMainUid: string | undefined;
  /** 这台电脑上记录的主账号。换账号的那一会儿，它和上面那个可能不同，两个都不能托管。 */
  boundId: number | undefined;
  /** 别处正在忙（读列表、改托管），这时不能登录，也不能确认。 */
  held: boolean;
  /** 同上，已经发出、还没画到界面上的也算。 */
  pending?: RefObject<boolean>;
  setNotice: (notice: HostedNotice) => void;
  /** 确认成功。uid 是服务器说的，可能没有。 */
  onEnrolled: (uid: string | null) => void | Promise<void>;
}) {
  const desktop = isTauriRuntime();
  const [localChannels, setLocalChannels] = useState<LocalChannel[]>([]);
  const [agreed, setAgreed] = useState(false);
  const [qrGrant, setQrGrant] = useState<{ attemptId: string; loginUrl: string; qrPng: string; expiresIn: number } | null>(null);
  const [activeAttemptId, setActiveAttemptId] = useState('');
  const [waitingLabel, setWaitingLabel] = useState('');
  const [preview, setPreview] = useState<{ uid: string | null; nick: string } | null>(null);
  const [manualUid, setManualUid] = useState('');
  const [checked, setChecked] = useState(false);
  const [confirming, setConfirming] = useState(false);
  const pollTimerRef = useRef<number | null>(null);
  const attemptRef = useRef('');
  const authGeneration = useRef(0);
  const submitting = useRef(false);

  const approvalUid = preview?.uid || manualUid.trim().replace(/^0+/, '');
  const isMain = !!approvalUid && (approvalUid === ownerMainUid || approvalUid === String(boundId));
  const requireAck = needsSeparateAck(ownerMainUid, preview?.uid ?? null);
  const allowConfirm = agreed && !confirming && !held && !isMain && !!approvalUid && (!requireAck || checked);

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
  }, [invalidate]);

  useEffect(() => {
    clearAuthAttempt();
    setAgreed(false);
    return invalidate;
  }, [ownerMainUid, boundId, clearAuthAttempt, invalidate]);

  useEffect(() => {
    // A changed agreement needs fresh consent even if a QR code was already open.
    clearAuthAttempt();
    setAgreed(false);
  }, [agreement.version, clearAuthAttempt]);

  useEffect(() => {
    if (!open || !desktop) return;
    let active = true;
    void invoke<{ channels: LocalChannel[] }>('detect_local_channel_tokens').then((res) => {
      if (active) setLocalChannels(Array.isArray(res?.channels) ? res.channels : []);
    }).catch(() => { if (active) setLocalChannels([]); });
    return () => { active = false; };
  }, [open, desktop]);

  const startLogin = async (ch?: LocalChannel) => {
    if (!agreed || submitting.current || pending?.current || held || (waitingLabel && !qrGrant)) return;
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
      let failures = 0;
      let lastError: unknown;
      const again = () => { pollTimerRef.current = window.setTimeout(() => void step(), 2000); };
      const step = async () => {
        if (generation !== authGeneration.current) return;
        try {
          const result = await pollHostedObserverAuth(id);
          if (generation !== authGeneration.current) return;
          const next = hostedAuthStep(result.status);
          if (next === 'confirm') {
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
          if (next === 'wait') {
            failures = 0;
            if (result.status === 'opened') {
              setWaitingLabel(zh ? '登录页面已打开，请在那里完成登录，再回到这里核对账号。' : 'The sign-in page is open. Finish there, then check the account here.');
            }
            again();
            return;
          }
          // The backend drops the sign-in along with some errors. Say what went wrong, not that it is gone.
          fail(failures ? lastError : result.message || (zh ? '本次授权已失效，请重新登录小号。' : 'Authorization expired. Sign in to the alt again.'));
        } catch (err) {
          if (generation !== authGeneration.current) return;
          // One dropped connection must not end a sign-in the player is still typing into.
          if (['HOSTED_MAIN_ACCOUNT', 'PROFILE_RATE_LIMIT'].includes(errorCode(err)) || ++failures >= 5) {
            fail(err);
            return;
          }
          lastError = err;
          again();
        }
      };
      pollTimerRef.current = window.setTimeout(() => void step(), 1800);
    } catch (err) { fail(err); }
  };

  const confirm = async () => {
    if (!allowConfirm || !preview || submitting.current || pending?.current || !attemptRef.current) return;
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
      setAgreed(false);
      const uid = result.observer?.uid;
      await onEnrolled(uid != null ? String(uid) : null);
    } catch (err) {
      if (generation !== authGeneration.current) return;
      submitting.current = false;
      clearAuthAttempt();
      setNotice({ text: errorText(err, zh), tone: 'error' });
    }
  };

  return {
    localChannels,
    agreed,
    /** 勾选或取消条约。取消时，正在进行的登录也一起取消。 */
    agree(next: boolean) {
      if (!next) clearAuthAttempt();
      setAgreed(next);
    },
    qrGrant,
    activeAttemptId,
    /** 现在进行的是哪一次登录。晚到的结果靠它认出是不是已经换了一次。 */
    attemptRef,
    waitingLabel,
    /** 登录成功、等着确认的那个号。 */
    preview,
    manualUid,
    typeUid(value: string) {
      if (!/^[0-9]*$/.test(value)) return;
      setManualUid(value);
      setChecked(false);
    },
    checked,
    setChecked,
    confirming,
    approvalUid,
    isMain,
    requireAck,
    allowConfirm,
    clearAuthAttempt,
    startLogin,
    confirm,
  };
}
