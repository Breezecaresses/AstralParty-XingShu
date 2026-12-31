import { useCallback, useEffect, useRef, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { deriveQqAuthorizedBanner, type CloudAccount } from '../../../pages/account/cloudLoginStatus';
import { readNativeIdentity } from '../../../shared/nativeCloudIdentity';
import { profileRequests } from '../../../shared/profileRequests';
import { plainRichGameName } from '../../../shared/richGameName';
import { isTauriRuntime } from '../../../shared/runtime';
import { platformText } from '../tools/spectator/words';
import { readSettled } from './readSettled';

/**
 * 让星枢认得“你的游戏号是哪个”的那套登录。
 *
 * 状态和后端调用从旧的 pages/account/CloudLoginCard.tsx 原样搬来（命令没变：
 * get_cloud_login_preference / start_cloud_login / start_channel_cloud_login /
 * poll_cloud_login / cancel_cloud_login / set_cloud_login_remembered /
 * logout_cloud_account / detect_local_channel_tokens / cloud_hand_sync_status /
 * complete_qq_channel_login），这里只负责逻辑，界面在 GameAccountsPage。
 */

export type CloudGrant = { attemptId: string; loginUrl: string; qrPng: string; expiresIn: number };
export type CloudChannel = { platform: string; appId: string; label: string; updatedAt: number };
export type CloudNotice = { text: string; tone: 'info' | 'ok' | 'error' };

type Preference = { hasToken: boolean; rememberLogin: boolean; sessionId: string; expired?: boolean };
type LoginState = { status: string; account?: CloudAccount; message?: string } & Partial<Preference>;
export type CloudHandGameState = {
  platformId: string;
  playerId?: number | null;
  roomId?: number | null;
  inMatch?: boolean;
  matchState?: string | null;
  matchKind?: string | null;
};
export type CloudHandState = {
  enabled: boolean;
  status: string;
  loggedInUid?: string | null;
  connectedGames?: number;
  identifiedGames?: number;
  inPveMatch?: boolean;
  accountMismatch?: boolean;
  activeGame?: CloudHandGameState | null;
  /**
   * 这一局的原始情况：ready、busy、connecting、idle、waiting_cards、unsupported、identity_mismatch、unavailable。
   * 不在合作局时是空的。从这一项起，旧的后端都不给。
   */
  detail?: string | null;
  /** 存着的登录过期了。 */
  expired?: boolean;
  poolWatching?: number | null;
  poolTotal?: number | null;
  /** 这一局用的是哪个观战号；own 是自己交给星枢云端的小号。 */
  observer?: { uid: string; own: boolean } | null;
  /** 这一局的牌从哪来：云端的观战号（cloud），还是这台电脑上开着的小号（local）。 */
  source?: 'cloud' | 'local' | null;
  /** 记录为小号的那个游戏，在这台电脑上怎样了。没有记录小号时是空的。 */
  localAlt?: { connected: boolean; playerId: string | null; platformId: string | null; roomId: number | null; feeding: boolean } | null;
};

const channelKey = (channel: Pick<CloudChannel, 'platform' | 'appId'>) => `${channel.platform}:${channel.appId}`;

/** 本机渠道的叫法。后端只给了中文的，英文用别处同样的写法。 */
export const channelText = (channel: CloudChannel, zh: boolean) => (zh ? channel.label : platformText(channel.platform, false));

/** 这一句是普通文字，昵称里的颜色标签要去掉。 */
const plainNick = (one: CloudAccount | null) => one && { ...one, nick: plainRichGameName(one.nick) };

function releaseAttempt(attemptId: string) {
  if (attemptId) void invoke('cancel_cloud_login', { attemptId }).catch(() => {});
}

// 后端的调用可能比页面活得久。晚到的“退出”结果不能把后面一次成功的登录清掉。
let credentialRevision = 0;

export function useCloudLogin(zh: boolean, preferredPlatform: string | null) {
  const desktop = isTauriRuntime();
  const readable = useCallback(
    (error: unknown) => {
      const value = error as { name?: unknown; message?: unknown };
      // “已取消”那一句是写给程序看的，不给玩家看。
      return typeof value?.message === 'string' && value.name !== 'AbortError' ? value.message : zh ? '登录连接失败，请稍后重试。' : 'Could not connect. Try again shortly.';
    },
    [zh],
  );

  const [account, setAccount] = useState<CloudAccount | null>(null);
  const [preference, setPreference] = useState<Preference>();
  const [remember, setRemember] = useState(true);
  const [unreadable, setUnreadable] = useState(false);
  const [expired, setExpired] = useState(false);
  const [grant, setGrant] = useState<CloudGrant | null>(null);
  const [attemptId, setAttemptId] = useState('');
  /** 这次登录用的是哪个本机渠道。扫码登录的不看它。 */
  const [usedChannel, setUsedChannel] = useState('');
  const [stage, setStage] = useState('');
  const [busy, setBusy] = useState(false);
  const [leaving, setLeaving] = useState(false);
  const [notice, setNotice] = useState<CloudNotice | null>(null);
  const [dialogOpen, setDialogOpen] = useState(false);
  const [loaded, setLoaded] = useState(false);
  const [channels, setChannels] = useState<CloudChannel[]>([]);
  const [qqChannelKey, setQqChannelKey] = useState('');
  const [qqPairedAccount, setQqPairedAccount] = useState<CloudAccount | null>(null);
  const [cloudHands, setCloudHands] = useState<CloudHandState>({ enabled: true, status: 'signed_out' });

  const prefRequest = useRef(0);
  const pending = useRef('');
  const generation = useRef(0);

  const readPreference = useCallback(async () => {
    const request = ++prefRequest.current;
    try {
      const state = await invoke<Preference>('get_cloud_login_preference');
      if (request !== prefRequest.current) return;
      setPreference(state);
      setUnreadable(false);
    } catch {
      if (request === prefRequest.current) setUnreadable(true);
    }
  }, []);

  const replaceLogin = expired || !!preference?.expired;
  const canEdit = !!preference?.hasToken && !replaceLogin;
  const rememberLogin = canEdit && preference ? preference.rememberLogin : remember;
  const polling = !!attemptId;

  const invalidate = useCallback(() => {
    generation.current++;
    releaseAttempt(pending.current);
    pending.current = '';
  }, []);

  const closeLogin = useCallback(() => {
    invalidate();
    setAttemptId('');
    setGrant(null);
    setDialogOpen(false);
  }, [invalidate]);

  const refreshCloudHands = useCallback(async () => {
    try {
      const state = await invoke<CloudHandState>('cloud_hand_sync_status');
      if (state) setCloudHands(state);
    } catch {
      /* 后端还没准备好 */
    }
  }, []);

  const refresh = useCallback(
    async (force = false) => {
      setBusy(true);
      setNotice(null);
      try {
        const [result, detected, hands] = await readSettled(
          () => profileRequests.privateSession,
          () =>
            Promise.all([
              readNativeIdentity(undefined, force),
              invoke<{ channels: CloudChannel[] }>('detect_local_channel_tokens').catch(() => ({ channels: [] as CloudChannel[] })),
              invoke<CloudHandState>('cloud_hand_sync_status').catch(() => null),
            ]),
        );
        const list = detected.channels ?? [];
        setExpired(false);
        setAccount(result);
        setChannels(list);
        const preferred = list.find((item) => item.platform === preferredPlatform) ?? list[0];
        setQqChannelKey((previous) => (list.some((item) => channelKey(item) === previous) ? previous : preferred ? channelKey(preferred) : ''));
        if (hands) setCloudHands(hands);
        setLoaded(true);
      } catch (error) {
        const code = (error as { code?: string })?.code;
        setLoaded(true);
        if (code === 'ACCOUNT_LOGIN_EXPIRED') {
          // 过期这件事页面标题已经说了，不再重复一条报错。
          setAccount(null);
          setExpired(true);
          return;
        }
        if (code === 'ACCOUNT_LOGIN_FORBIDDEN') setAccount(null);
        setNotice({ text: readable(error), tone: 'error' });
      } finally {
        setBusy(false);
      }
    },
    [preferredPlatform, readable],
  );

  useEffect(() => {
    if (!desktop) return;
    void readPreference();
    void refresh();
    // 登录可能在弹窗关掉或换页的一瞬间才提交成功，新来的页面要重新读一次。
    const unsubscribe = profileRequests.subscribePrivate((change) => {
      if (change === 'session') void readPreference();
    });
    return () => {
      unsubscribe();
      prefRequest.current++;
      invalidate();
    };
    // 只在进页面时读一次；refresh 随语言变化重建，不应触发重读。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [desktop, invalidate, readPreference]);

  // 实时刷新游戏连接与队友手牌同步状态，避免玩家在进大厅或开局后仍看到旧提示。
  useEffect(() => {
    if (!desktop || !loaded) return;
    const timer = window.setInterval(() => {
      void refreshCloudHands();
    }, 3000);
    return () => window.clearInterval(timer);
  }, [desktop, loaded, refreshCloudHands]);

  useEffect(() => {
    if (!attemptId) return;
    let cancelled = false;
    let failures = 0;
    let timer: ReturnType<typeof setTimeout>;
    const poll = async () => {
      const revision = credentialRevision;
      try {
        const result = await invoke<LoginState>('poll_cloud_login', { attemptId });
        // 后端可能先提交成功，界面事件后到。
        if (result.status === 'succeeded') {
          if (revision !== credentialRevision) return;
          credentialRevision++;
          profileRequests.clearPrivate();
          if (result.account?.uid) profileRequests.observeOwner(String(result.account.uid));
        }
        if (cancelled || pending.current !== attemptId) return;
        failures = 0;
        setStage(result.status);
        if (result.status === 'succeeded') {
          pending.current = '';
          setExpired(false);
          setAccount(result.account ?? null);
          setGrant(null);
          setAttemptId('');
          setDialogOpen(false);
          setLoaded(true);
          void refreshCloudHands();
          void readPreference();
          setNotice({ text: zh ? '登录成功。' : 'Signed in.', tone: 'ok' });
          return;
        }
        if (result.status === 'failed') {
          pending.current = '';
          setGrant(null);
          setAttemptId('');
          setNotice({
            text: result.message || (zh ? '登录失败。请先确认游戏内已登录并进入大厅，然后重试。' : 'Sign-in failed. Make sure the game is signed in and in the lobby, then try again.'),
            tone: 'error',
          });
          return;
        }
        if (result.status === 'expired' || result.status === 'superseded') {
          pending.current = '';
          setGrant(null);
          setAttemptId('');
          setNotice({ text: zh ? '此次登录已超时，请重新登录。' : 'This sign-in timed out. Start again.', tone: 'error' });
          return;
        }
      } catch (error) {
        if (cancelled || pending.current !== attemptId) return;
        setNotice({ text: readable(error), tone: 'error' });
        const code = (error as { code?: string })?.code;
        if (code === 'ACCOUNT_LOGIN_STORAGE' || code === 'PROFILE_RATE_LIMIT' || ++failures >= 5) {
          invalidate();
          setGrant(null);
          setAttemptId('');
          void readPreference();
          return;
        }
      }
      timer = setTimeout(poll, 2000);
    };
    timer = setTimeout(poll, 1200);
    return () => {
      cancelled = true;
      clearTimeout(timer);
    };
  }, [attemptId, zh, invalidate, readPreference, readable, refreshCloudHands]);

  /** 扫码或手机号登录：拿到二维码后弹出登录框。 */
  const start = useCallback(async () => {
    const request = ++generation.current;
    setBusy(true);
    setNotice(null);
    try {
      const result = await invoke<CloudGrant>('start_cloud_login', { rememberLogin });
      if (request !== generation.current) {
        releaseAttempt(result.attemptId);
        return;
      }
      pending.current = result.attemptId;
      setGrant(result);
      setAttemptId(result.attemptId);
      setStage('pending');
      setDialogOpen(true);
    } catch (error) {
      setNotice({ text: readable(error), tone: 'error' });
    } finally {
      setBusy(false);
    }
  }, [readable, rememberLogin]);

  /** 用这台电脑上开过的那个渠道的游戏直接登录，不用扫码。 */
  const startChannel = useCallback(
    async (channel: CloudChannel) => {
      const request = ++generation.current;
      const name = channelText(channel, zh);
      setBusy(true);
      setNotice({ text: zh ? `正在使用这台电脑上的 ${name} 登录…` : `Signing in with ${name} on this PC…`, tone: 'info' });
      try {
        const result = await invoke<{ attemptId: string }>('start_channel_cloud_login', {
          platform: channel.platform,
          appId: channel.appId,
          rememberLogin,
        });
        if (request !== generation.current) {
          releaseAttempt(result.attemptId);
          return;
        }
        pending.current = result.attemptId;
        setGrant(null);
        setAttemptId(result.attemptId);
        setUsedChannel(channelKey(channel));
        setStage('opened');
      } catch (error) {
        setNotice({ text: readable(error), tone: 'error' });
      } finally {
        setBusy(false);
      }
    },
    [readable, rememberLogin, zh],
  );

  const selectedChannel = channels.find((channel) => channelKey(channel) === qqChannelKey) ?? channels[0] ?? null;

  /** 把 QQ Bot 发来的登录链接，用本机的游戏授权掉。成功返回 true。 */
  const pairQq = useCallback(
    async (link: string): Promise<boolean> => {
      const channel = selectedChannel;
      if (!channel || !link.trim()) {
        setNotice({
          text: zh ? '请先在这台电脑上启动游戏并进入大厅，再粘贴 QQ Bot 发来的链接。' : 'Open the game to the lobby on this PC, then paste the link the QQ Bot sent.',
          tone: 'error',
        });
        return false;
      }
      const name = channelText(channel, zh);
      setBusy(true);
      setNotice({ text: zh ? `正在使用这台电脑上的 ${name} 为 QQ Bot 授权…` : `Authorizing the QQ Bot with ${name}…`, tone: 'info' });
      try {
        const result = await invoke<{ status: string; account?: CloudAccount }>('complete_qq_channel_login', {
          loginUrl: link.trim(),
          platform: channel.platform,
          appId: channel.appId,
        });
        if (result.account?.uid) {
          const bound = result.account;
          setQqPairedAccount(bound);
          setAccount((previous) => (previous && previous.uid === bound.uid ? { ...previous, qqAuthorized: true } : previous));
          void refresh(true);
        }
        setNotice(null);
        return true;
      } catch (error) {
        setNotice({ text: readable(error), tone: 'error' });
        return false;
      } finally {
        setBusy(false);
      }
    },
    [readable, refresh, selectedChannel, zh],
  );

  const changeRemember = useCallback(
    async (value: boolean) => {
      if (!canEdit || !preference) {
        setRemember(value);
        return;
      }
      if (busy || polling) return;
      setBusy(true);
      setNotice(null);
      const request = ++prefRequest.current;
      try {
        const next = await invoke<Pick<Preference, 'sessionId' | 'rememberLogin'>>('set_cloud_login_remembered', {
          rememberLogin: value,
          sessionId: preference.sessionId,
        });
        if (request === prefRequest.current) setPreference({ ...next, hasToken: true });
      } catch (error) {
        if (request !== prefRequest.current) return;
        setNotice({ text: readable(error), tone: 'error' });
        await readPreference();
      } finally {
        setBusy(false);
      }
    },
    [busy, canEdit, polling, preference, readPreference, readable],
  );

  const logout = useCallback(async () => {
    closeLogin();
    const revision = ++credentialRevision;
    setBusy(true);
    // 下面马上就把账号清掉了，服务器却可能几秒后才答复。这段时间页面照这个写“正在退出”，不当成读不出账号。
    setLeaving(Boolean(account));
    setNotice(null);
    try {
      const request = invoke<{ remoteRevoked: boolean } | null>('logout_cloud_account', { sessionId: preference?.sessionId });
      // 服务器撤销可能要几秒。先把本机看得到的私人资料清掉，别的页面就不会再用到。
      profileRequests.clearPrivate();
      setAccount(null);
      setQqPairedAccount(null);
      const result = await request;
      if (revision !== credentialRevision) return;
      if (profileRequests.cloudOwner) profileRequests.clearPrivate();
      // 等登录设置也读到新的，再一起换成退出以后的样子，中间不会闪过“保存着一份登录”。
      await readPreference();
      setRemember(true);
      setExpired(false);
      setLoaded(true);
      if (result?.remoteRevoked === false) {
        setNotice({
          text: zh ? '这台电脑上已退出登录，但未能确认服务器也已撤销此次登录。' : 'Signed out on this PC, but the server could not confirm it revoked this sign-in.',
          tone: 'info',
        });
      }
      void refreshCloudHands();
    } catch (error) {
      if (revision !== credentialRevision) return;
      await refresh(true);
      setNotice({ text: readable(error), tone: 'error' });
      void readPreference();
    } finally {
      setBusy(false);
      setLeaving(false);
    }
  }, [account, closeLogin, preference?.sessionId, readPreference, readable, refresh, refreshCloudHands, zh]);

  const recheck = useCallback(() => {
    void readPreference();
    void refresh(true);
  }, [readPreference, refresh]);

  return {
    desktop,
    loaded,
    busy,
    polling,
    /** 正在等哪个本机渠道的登录结果（channelKey）；没在等，或者是扫码登录，就是空的。 */
    waitingFor: polling && !grant ? usedChannel : '',
    account,
    /** 正在退出登录着的那个账号，等服务器答复。 */
    leaving,
    /** 本机存着一份登录（不一定还有效）。 */
    hasToken: !!preference?.hasToken,
    /** 存着的登录过期了，要重新登录。 */
    replaceLogin,
    /** 可以发起新的登录：没存登录，或者存的过期了。正在退出的也算，页面先摆成退出以后的样子，按钮等答复了才能点。 */
    canStart: leaving || !preference?.hasToken || replaceLogin,
    /** 读不到本机的登录设置时，登录相关的按钮都先停用。 */
    locked: busy || polling || !preference || unreadable,
    unreadable: unreadable && !leaving,
    rememberLogin,
    channels,
    channelKey,
    selectedChannel,
    selectChannel: setQqChannelKey,
    cloudHands,
    qqBanner: deriveQqAuthorizedBanner(plainNick(account), plainNick(qqPairedAccount), zh),
    qqPairedAccount,
    notice,
    grant,
    stage,
    dialogOpen,
    showDialog: () => setDialogOpen(true),
    hideDialog: () => setDialogOpen(false),
    start,
    startChannel,
    pairQq,
    changeRemember,
    logout,
    closeLogin,
    recheck,
    readPreference,
  };
}

export type CloudLogin = ReturnType<typeof useCloudLogin>;
