import { useCallback, useEffect, useRef, useState } from 'react';
import { pollWebCloudLogin, startWebCloudLogin, type WebCloudGrant } from '../../../shared/webCloudClient';
import { useZh } from '../shell';
import { whyNot } from '../whyNot';

/** 隔这么久问一次扫了没有。 */
const EVERY = 2000;

/** 服务器说太频繁时，要等到这个时刻才能再来。别的原因是 0。 */
function limitOf(reason: unknown): number {
  const { code, retryAt } = (reason ?? {}) as { code?: string; retryAt?: number };
  return code === 'RATE_LIMITED' ? retryAt || 1 : 0;
}

const late = (zh: boolean) => (zh ? '此次登录已超时，请重新登录。' : 'This sign-in timed out. Please start again.');

export type Scan = ReturnType<typeof useScan>;

/** 登录游戏账号：要一个二维码，等人在手机上登录好。取消、过期、离开这一页都会停下。 */
export function useScan() {
  const zh = useZh();
  const [grant, setGrant] = useState<WebCloudGrant | null>(null);
  /** 手机上已经打开了，正在那边登录。 */
  const [opened, setOpened] = useState(false);
  const [busy, setBusy] = useState(false);
  /** 没有成功，是为什么。 */
  const [trouble, setTrouble] = useState('');
  /** 要得太勤，到这个时刻才能再要一个。 */
  const [until, setUntil] = useState(0);
  /** 登录好以后要不要记住：扫码时一起交上去。 */
  const [keep, setKeep] = useState(true);
  const login = useRef<AbortController | null>(null);

  const stop = useCallback((why = '') => {
    login.current?.abort();
    setGrant(null);
    setOpened(false);
    setBusy(false);
    setTrouble(why);
  }, []);
  useEffect(() => () => login.current?.abort(), []);

  const start = async (remember: boolean) => {
    if (busy || Date.now() < until) return;
    login.current?.abort();
    const mine = new AbortController();
    login.current = mine;
    setBusy(true);
    setTrouble('');
    try {
      const next = await startWebCloudLogin(mine.signal, remember);
      if (mine.signal.aborted) return;
      setOpened(false);
      setGrant(next);
    } catch (reason) {
      if (mine.signal.aborted) return;
      setUntil(limitOf(reason));
      setTrouble(whyNot(reason, zh, zh ? '未能获取二维码，请稍后重试。' : 'Could not get a QR code. Please try again later.'));
    } finally {
      if (!mine.signal.aborted) setBusy(false);
    }
  };

  // 换了语言不能让等着的登录重来一遍。
  const words = useRef(zh);
  useEffect(() => {
    words.current = zh;
  }, [zh]);

  useEffect(() => {
    const signal = login.current?.signal;
    if (!grant || !signal) return undefined;
    let over = false;
    let asking = false;
    let failures = 0;
    const gone = () => over || signal.aborted;
    const expire = () => {
      if (!gone() && !asking) stop(late(words.current));
    };
    const ask = async () => {
      if (gone() || asking) return;
      if (Date.now() >= grant.expiresAt) {
        expire();
        return;
      }
      asking = true;
      try {
        const { status, message } = await pollWebCloudLogin(grant, signal, 'defer');
        if (gone()) return;
        failures = 0;
        setTrouble('');
        const cn = words.current;
        if (status === 'opened') setOpened(true);
        else if (status === 'succeeded') {
          setGrant(null);
          setOpened(false);
        } else if (status === 'expired') stop(late(cn));
        else if (status === 'superseded') stop(cn ? '这个二维码已经失效，请重新获取。' : 'This QR code no longer works. Please get a new one.');
        else if (status !== 'pending') stop(whyNot(new Error(message ?? ''), cn, cn ? '登录没有成功，请重新登录。' : 'That sign-in did not go through. Please try again.'));
      } catch (reason) {
        if (gone()) return;
        failures += 1;
        const why = whyNot(reason, words.current, words.current ? '无法连接，请稍后重试。' : 'Could not connect. Please try again later.');
        const limit = limitOf(reason);
        if (limit) setUntil(limit);
        if (failures >= 3 || limit) stop(why);
        else setTrouble(why);
      } finally {
        asking = false;
      }
    };
    // 手机上登录完回到这一页时马上问一次。放在后面的网页，浏览器会让它隔很久才走一下。
    const back = () => {
      if (!document.hidden) void ask();
    };
    const timer = window.setInterval(() => void ask(), EVERY);
    const end = window.setTimeout(expire, Math.max(0, grant.expiresAt - Date.now()));
    document.addEventListener('visibilitychange', back);
    return () => {
      over = true;
      window.clearInterval(timer);
      window.clearTimeout(end);
      document.removeEventListener('visibilitychange', back);
    };
  }, [grant, stop]);

  return { grant, opened, busy, trouble, until, keep, setKeep, start, stop };
}
