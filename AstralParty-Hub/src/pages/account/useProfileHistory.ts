import { useEffect, useRef, useState, useSyncExternalStore } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { confirmProfileBinding, platformRateLimited, platformSessionGeneration, profileBindingDue, profileBindingRetryAt, type PlatformGameBinding } from '../../shared/platformAccountClient';
import { readNativeIdentity } from '../../shared/nativeCloudIdentity';
import { isTauriRuntime } from '../../shared/runtime';
import { cachedProfileHistory, loadProfileHistory, observedCloudStatus, refreshAfter, reserveRefresh, type ProfileCloudStatus, type ProfileResult } from '../../shared/profileHistoryLoader';
import { supportsCnLookup } from '../../shared/playerProfile';
import { profileRequests } from '../../shared/profileRequests';
import { qqBotGrant } from '../../shared/qqBotProtocol';
import { qqClockOffset, qqNow, subscribeQqClock } from '../../shared/qqBotClock';

type Result = ProfileResult & { key: string; session: number; pending?: boolean };

const currentSession = () => profileRequests.privateSession;
const subscribeSession = (listener: () => void) => profileRequests.subscribePrivate(listener);
const cloudOwner = () => profileRequests.cloudOwner;
const subscribeOwner = (listener: () => void) => profileRequests.subscribeOwner(listener);

export function useProfileHistory(binding: PlatformGameBinding) {
  const { id, platform, gameUid, verified } = binding;
  const clockOffset = useSyncExternalStore(subscribeQqClock, qqClockOffset, qqClockOffset);
  const grant = qqBotGrant(binding);
  const grantUntil = grant?.expiresAt;
  const key = JSON.stringify([platformSessionGeneration(), id, platform, gameUid, verified === true, grant?.grantId, grantUntil]);
  const session = useSyncExternalStore(subscribeSession, currentSession, currentSession);
  const owner = useSyncExternalStore(subscribeOwner, cloudOwner, cloudOwner);
  const [result, setResult] = useState<Result>();
  const manual = useRef<{ key: string; session: number; rechecked: boolean } | undefined>(undefined);
  const [revision, setRevision] = useState(0);
  const [now, setNow] = useState(Date.now);
  const selected = result?.key === key && result.session === session ? result : undefined;
  const cached = selected || profileBindingDue() ? undefined : cachedProfileHistory(key, binding);
  const snapshot = selected ?? cached?.result;
  const cloudEnabled = verified === true && supportsCnLookup(platform);
  const withdrawn = cloudEnabled && owner !== gameUid && (!!snapshot?.history?.cloudUid || snapshot?.cloudStatus === 'signed-in');
  // A Bot summary can accompany QR matches. On QR account change, remove the
  // old matches but keep the access checks on any remaining Bot statistics.
  const fallback = withdrawn && snapshot?.history?.cloudUid ? cachedProfileHistory(key, binding)?.result : snapshot;
  const data: ProfileResult | undefined = withdrawn
    ? fallback?.history && !fallback.history.cloudUid
      ? { history: fallback.history, qqStatus: fallback.qqStatus, qqSummaryOnly: fallback.qqSummaryOnly, partial: true }
      : { failure: 'identity', partial: false }
    : snapshot;
  const pending = selected ? !!selected.pending : !cached || cached.expires <= now;
  const cloudStatus: ProfileCloudStatus | undefined = !cloudEnabled || (grant && pending)
    || (data?.qqStatus === 'active' && !data.qqSummaryOnly) ? undefined
    : withdrawn ? observedCloudStatus(gameUid, isTauriRuntime())
    : pending ? 'checking' : data?.cloudStatus;
  const until = Math.max(refreshAfter(key, binding), profileBindingRetryAt());
  const cooldown = Math.max(0, Math.ceil((until - now) / 1000));

  useEffect(() => {
    // A revocation noticed by another view must not become visible again
    // merely because an identity check later reports the same UID.
    if (!withdrawn || !selected || pending) return;
    setResult(current => current === selected ? { ...data, key, session, cloudStatus, partial: true } : current);
  }, [withdrawn, selected, pending, data, key, session, cloudStatus]);

  useEffect(() => {
    if (!cooldown) return;
    const timer = window.setTimeout(() => setNow(Date.now()), 1000);
    return () => clearTimeout(timer);
  }, [cooldown, until, now]);

  useEffect(() => {
    if (!grantUntil) return;
    // Drop the delegated snapshot even if no /me call or other render occurs.
    // A long grant may outlive the browser's maximum setTimeout interval.
    let timer: number;
    const expire = () => {
      const remaining = grantUntil - qqNow();
      if (remaining > 0) timer = window.setTimeout(expire, Math.min(remaining, 2_147_483_647));
      else setNow(Date.now());
    };
    expire();
    return () => window.clearTimeout(timer);
  }, [grantUntil, clockOffset]);

  useEffect(() => {
    let active = true;
    const check = () => {
      if (document.hidden || manual.current || !profileBindingDue()) return;
      // Check the binding only. Leaving the dashboard open must not trigger
      // a background download of the library every time the lease expires.
      void confirmProfileBinding(binding).then(allowed => {
        if (active && !allowed && session === currentSession() && profileBindingDue()) {
          setResult({ key, session, failure: 'network', partial: false });
        }
      });
    };
    const resume = () => {
      if (document.hidden) return;
      if (grantUntil && grantUntil <= qqNow()) {
        setNow(Date.now());
        return;
      }
      if (manual.current?.key === key || (grantUntil && pending)) return;
      const current = cachedProfileHistory(key, binding);
      const status = current?.result.cloudStatus;
      const retryCloud = current && (status === 'network' || status === 'limit')
        && current.expires <= Date.now() && profileRequests.retryTime('cloud') <= Date.now();
      const retryQq = grantUntil && (!current || (current.result.qqStatus === 'unavailable'
        || current.result.qqStatus === 'limit') && current.expires <= Date.now())
        && profileRequests.retryTime('qq') <= Date.now();
      if (profileBindingDue() || retryCloud || retryQq) setRevision(n => n + 1);
      else if (profileBindingDue(60_000)) void confirmProfileBinding(binding, true);
    };
    window.addEventListener('focus', resume);
    window.addEventListener('pageshow', resume);
    window.addEventListener('online', resume);
    document.addEventListener('visibilitychange', resume);
    const timer = window.setInterval(check, 60_000);
    return () => {
      active = false;
      window.removeEventListener('focus', resume);
      window.removeEventListener('pageshow', resume);
      window.removeEventListener('online', resume);
      document.removeEventListener('visibilitychange', resume);
      window.clearInterval(timer);
    };
  }, [key, session, grantUntil, pending]);

  useEffect(() => {
    const target = binding;
    if (manual.current?.key !== key || manual.current.session !== session) manual.current = undefined;
    const snapshot = cachedProfileHistory(key, target);
    const stale = profileBindingDue();
    if (!manual.current && !stale && snapshot && snapshot.expires > Date.now()) {
      setResult({ ...snapshot.result, key, session });
      return;
    }
    const controller = new AbortController();
    const active = () => !controller.signal.aborted && session === currentSession()
      && (!grantUntil || grantUntil > qqNow());
    if (stale || grantUntil) setResult({ key, session, pending: true, partial: false });
    const start = window.setTimeout(async () => {
      if (!active()) return;
      const action = manual.current;
      const force = action?.key === key && action.session === session;
      manual.current = undefined;
      try {
        // The panel has just fetched /me. Refresh the failed history only,
        // retaining the ordinary ownership check without a second HTTP call.
        if (!await confirmProfileBinding(target, force && !action?.rechecked)) {
          if (active()) {
            setNow(Date.now());
            setResult({ key, session, failure: platformRateLimited() ? 'limit' : 'network', partial: false });
          }
          return;
        }
        if (!active()) return;
        const data = await loadProfileHistory(target, key, controller.signal,
          force, isTauriRuntime() ? {
            page: args => invoke('get_profile_history_page', args),
            identify: readNativeIdentity,
            cloud: () => invoke('get_cloud_game_library'),
          } : undefined, history => {
            if (active()) setResult({ key, session, history, partial: false, pending: true });
          }, { includeCareer: true });
        if (active()) {
          setResult({ ...data, key, session });
          setNow(Date.now());
        }
      } catch {
        if (active()) setResult({ key, session, failure: 'network', partial: false });
      }
    }, 160);
    return () => {
      clearTimeout(start);
      controller.abort();
    };
  }, [key, grantUntil, revision, session]);

  function requestRefresh(rechecked: boolean) {
    if (!selected || pending || session !== currentSession() || profileBindingRetryAt()
      || (rechecked && (selected.qqStatus !== 'denied' || !qqBotGrant(binding)))
      || !reserveRefresh(key, binding)) return;
    setNow(Date.now());
    setResult(selected.qqStatus === 'active'
      ? { key, session, pending: true, partial: false } : { ...selected, pending: true });
    manual.current = { key, session, rechecked };
    setRevision(n => n + 1);
  }
  return {
    history: data?.history, partial: data?.partial, qqStatus: pending ? undefined : data?.qqStatus,
    qqSummaryOnly: !pending && data?.qqSummaryOnly,
    cloudStatus, failure: pending ? undefined : data?.failure,
    loading: pending && !data?.history, updating: pending && !!data?.history,
    refresh: () => requestRefresh(false), retryQqProfile: () => requestRefresh(true), cooldown,
  };
}
