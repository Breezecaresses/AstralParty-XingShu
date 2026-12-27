import { useCallback, useEffect, useMemo, useRef, useState, useSyncExternalStore, type FormEvent, type ReactNode } from 'react';
import { Link, useLocation } from 'react-router-dom';
import { RichGameName } from '../../../components/common/RichGameName';
import type { CloudAccount } from '../../../pages/account/cloudLoginStatus';
import { QqBotAccessPanel } from '../../../pages/account/QqBotAccessPanel';
import { readNativeIdentity } from '../../../shared/nativeCloudIdentity';
import {
  GAME_BIND_PLATFORMS,
  PLATFORM_AVATAR_SWATCHES,
  bindPlatformGameAccount,
  bindVerifiedPlatformGameAccount,
  bindingChannel,
  changePlatformPassword,
  createPlatformCollection,
  deletePlatformAvatar,
  deletePlatformCollection,
  deleteWorkshopProject,
  fetchMyWorkshopProjects,
  getPlatformAccountSnapshot,
  logoutPlatformAccount,
  openCreateProjectModal,
  openPlatformAuthModal,
  platformRateLimited,
  platformSessionGeneration,
  profileBindingRetryAt,
  refreshPlatformAccount,
  removeSavedPlatformAccount,
  setPrimaryPlatformGameBinding,
  setRememberLogin,
  switchSavedPlatformAccount,
  unbindPlatformGameAccount,
  updatePlatformCollectionMod,
  updatePlatformProfile,
  uploadPlatformAvatar,
  usePlatformAccount,
  type PlatformGameBinding,
  type PlatformSavedAccount,
} from '../../../shared/platformAccountClient';
import { profileRequests } from '../../../shared/profileRequests';
import { qqBotAccess } from '../../../shared/qqBotAccess';
import { eligibleForQq } from '../../../shared/qqBotProtocol';
import { isTauriRuntime, openExternalUrl } from '../../../shared/runtime';
import { fetchWorkshopMods, formatModBytes, readCachedWorkshopMods, type WorkshopModItem } from '../../../shared/workshopClient';
import { SettingRow, SwitchRow } from '../controls';
import { counted } from '../counted';
import { ModGlyph } from '../Glyph';
import { useLaunch } from '../launchController';
import { categoryName } from '../modCopy';
import { WEB_BASE_URL } from '../useHomeStats';
import { StorageIssue } from './AuthDialog';
import { Avatar, BlankRows, ConfirmButton, Field, InlineForm, ItemRow, MoreRows, NoteLine, TaskButton, initialOf, useProblemFocus, useReturnFocus, useTask } from './parts';
import './account.css';

type Platform = ReturnType<typeof usePlatformAccount>;
type User = NonNullable<Platform['user']>;
type Task = ReturnType<typeof useTask>;

const subscribeSession = (listener: () => void) => profileRequests.subscribePrivate(listener);
const cloudSession = () => profileRequests.privateSession;
const subscribeOwner = (listener: () => void) => profileRequests.subscribeOwner(listener);
const cloudOwner = () => profileRequests.cloudOwner;

/** 旧链接里的 ?tab= 对应到这一页的哪一节。 */
const TAB_SECTION: Record<string, string> = {
  'game-bindings': 'xs-acct-games',
  projects: 'xs-acct-mods',
  collections: 'xs-acct-saved',
  settings: 'xs-acct-signin',
};

/** 清单先列这么多，其余的点“查看全部”。 */
const PREVIEW = 8;
/** 管理员能改的别人的模组可能有几十个，先列得更少。 */
const MANAGED_PREVIEW = 5;

function Section({ id, title, action, children }: { id: string; title: string; action?: ReactNode; children: ReactNode }) {
  return (
    <section aria-labelledby={id}>
      <div className="xs-look-section-head">
        <h2 className="xs-h-section" id={id}>
          {title}
        </h2>
        {action}
      </div>
      {children}
    </section>
  );
}

/**
 * 这台电脑上存着的星枢账号：切换、忘掉。登没登录都能用。
 * 切换时整页会重来，所以 task 放在最外面，切换失败的原因才看得到。
 */
function SavedAccounts({ platform, task, zh }: { platform: Platform; task: Task; zh: boolean }) {
  const { savedAccounts, user } = platform;
  // 没有别的账号可列。刚把最后一个移除时，结果还要说一声。
  if (savedAccounts.every((saved) => saved.user.id === user?.id)) return <NoteLine note={task.note} />;

  const switchTo = async ({ id, displayName }: PlatformSavedAccount['user']) => {
    let offline = false;
    await task.run(
      async () => {
        if (await switchSavedPlatformAccount(id)) return;
        // 服务器不认的登录，这时已经从清单里去掉了。还在清单里的，是没连上。
        offline = getPlatformAccountSnapshot().savedAccounts.some((saved) => saved.user.id === id);
        throw new Error(zh ? `“${displayName}”的登录已失效，请重新登录。` : `The sign-in for “${displayName}” has expired. Sign in again.`);
      },
      zh ? '已切换到此账号。' : 'Switched to this account.',
    );
    // 没连上时标题写着“登录未能恢复”，这里不再说一遍。
    if (offline) task.setNote(null);
  };

  const forget = (id: string) =>
    task.run(
      async () => {
        if ((await removeSavedPlatformAccount(id)) === false) throw new Error(zh ? '移除失败，请重试。' : 'Could not remove it; try again.');
      },
      zh ? '这台电脑不再保存此账号的登录。' : 'This PC no longer holds that sign-in.',
    );

  return (
    <>
      {savedAccounts.map((saved) => {
        const current = saved.user.id === user?.id;
        return (
          <ItemRow
            key={saved.user.id}
            art={<Avatar of={saved.user} size={40} />}
            name={saved.user.displayName}
            marks={current && <span className="xs-tag xs-tag--plain">{zh ? '使用中' : 'In use'}</span>}
            line={`@${saved.user.username}`}
          >
            {!current && (
              <>
                <button
                  type="button"
                  className="xs-btn xs-btn--outline xs-btn--sm"
                  aria-disabled={task.busy || undefined}
                  onClick={() => void switchTo(saved.user)}
                >
                  {user ? (zh ? '切换到此账号' : 'Switch to this account') : zh ? '登录此账号' : 'Sign in to this one'}
                </button>
                <ConfirmButton
                  className="xs-btn xs-btn--quiet xs-btn--sm"
                  label={zh ? '移除' : 'Forget'}
                  confirmLabel={zh ? '再次点击，移除此登录' : 'Click again to forget'}
                  disabled={task.busy}
                  onConfirm={() => void forget(saved.user.id)}
                />
              </>
            )}
          </ItemRow>
        );
      })}
      <NoteLine note={task.note} />
    </>
  );
}

/**
 * “登录未能恢复”时的“重试”。刚失败过的十几秒里，refreshPlatformAccount 不会真的去问服务器：
 * 点了先写“正在重试…”，等到能问的时候再去问，不让人白点。
 */
function useRecovery(zh: boolean) {
  const [trying, setTrying] = useState(false);
  const [said, setSaid] = useState('');
  const timer = useRef(0);
  useEffect(() => () => window.clearTimeout(timer.current), []);

  const retry = async () => {
    const wait = profileBindingRetryAt() - Date.now();
    // 服务器嫌问得太频繁时，要等的可能是几分钟，说清多久，不让按钮一直转着。
    if (platformRateLimited()) {
      const minutes = Math.ceil(wait / 60_000);
      setSaid(zh ? `查询过于频繁，请在 ${minutes} 分钟后重试。` : `Too many requests. Try again in ${minutes} min.`);
      return;
    }
    setSaid('');
    setTrying(true);
    if (wait > 0) {
      await new Promise<void>((done) => {
        timer.current = window.setTimeout(done, wait + 50);
      });
    }
    // 到了时间它自己也会去问一次。已经问过又没成的，这里就不再问。
    if (!profileBindingRetryAt()) await refreshPlatformAccount();
    // 成了的话，整页已经换成登录后的样子。
    setTrying(false);
    setSaid(zh ? '重试后仍未成功。' : 'Still no luck after trying again.');
  };
  return { trying, said, retry };
}

function SignedOut({ platform, switching, zh }: { platform: Platform; switching: Task; zh: boolean }) {
  const recovering = !platform.loaded;
  const failed = platform.recoveryPending;
  const recovery = useRecovery(zh);
  return (
    <div className="xs-page xs-acct-page">
      <div className="xs-page-main xs-look-main">
        <header className="xs-look-head">
          <h1 className="xs-h-page">
            {recovering ? (zh ? '正在看你登录了没有…' : 'Checking whether you are signed in…') : failed ? (zh ? '登录未能恢复。' : 'Your sign-in could not be restored.') : zh ? '还没登录星枢账号。' : 'You are not signed in to XingShu.'}
          </h1>
          {!recovering && (
            <p className="xs-muted">
              {failed
                ? zh
                  ? '可能是网络未连接。请重试；如果仍然失败，可退出此次登录后重新登录。'
                  : 'The network may be down. Try again, or sign out of this session and sign in afresh.'
                : zh
                  ? '星枢账号用于发布模组、评论和收藏，启动器和网页通用。不登录也可以安装模组和玩游戏。'
                  : 'A XingShu account is for publishing mods, comments and bookmarks, shared with the website. Installing mods and playing work without one.'}
            </p>
          )}
          {!recovering && (
            <div className="xs-look-actions">
              {failed ? (
                <>
                  <TaskButton look="xs-btn--primary" words={zh ? ['重试', '正在重试…'] : ['Try again', 'Trying…']} off={recovery.trying} working={recovery.trying} onClick={() => void recovery.retry()} />
                  <button type="button" className="xs-btn xs-btn--quiet" onClick={() => void logoutPlatformAccount()}>
                    {zh ? '退出此次登录' : 'Sign out of this session'}
                  </button>
                  {recovery.said && (
                    <span className="xs-muted xs-small" role="status">
                      {recovery.said}
                    </span>
                  )}
                </>
              ) : (
                <>
                  <button type="button" className="xs-btn xs-btn--primary" onClick={() => openPlatformAuthModal('login')}>
                    {zh ? '登录' : 'Sign in'}
                  </button>
                  <button type="button" className="xs-btn xs-btn--quiet" onClick={() => openPlatformAuthModal('register')}>
                    {zh ? '注册新账号' : 'Create an account'}
                  </button>
                </>
              )}
            </div>
          )}
          {/* 存着的只有它一个时，去掉以后下面那一节就没有了，结果写在这里。 */}
          {!recovering && platform.savedAccounts.length === 0 && <NoteLine note={switching.note} />}
        </header>
        {!recovering && platform.savedAccounts.length > 0 && (
          <div className="xs-acct-cols">
            <Section id="xs-acct-saved-logins" title={zh ? '这台电脑上保存的账号' : 'Accounts saved on this PC'}>
              <div className="xs-rows">
                <SavedAccounts platform={platform} task={switching} zh={zh} />
              </div>
            </Section>
          </div>
        )}
        <p className="xs-row-note xs-acct-foot">
          {zh ? (
            <>
              查看自己的战绩、让星枢识别你的游戏账号，需要使用另一个登录：<Link className="xs-look-foot-link" to="/player/accounts">游戏账号</Link>。
            </>
          ) : (
            <>
              Your own match history and letting XingShu recognise your game account use a different sign-in: <Link className="xs-look-foot-link" to="/player/accounts">game accounts</Link>.
            </>
          )}
        </p>
      </div>
    </div>
  );
}

/** 绑在星枢账号上的游戏号：别人在你的主页和模组页上看到的就是这些。 */
function Games({ platform, zh }: { platform: Platform; zh: boolean }) {
  const { user, gameBindings } = platform;
  const task = useTask();
  const session = useSyncExternalStore(subscribeSession, cloudSession, cloudSession);
  const owner = useSyncExternalStore(subscribeOwner, cloudOwner, cloudOwner);
  const [candidate, setCandidate] = useState<{ account: CloudAccount; session: number }>();
  const [chosenChannel, setChosenChannel] = useState('');
  const [adding, setAdding] = useState(false);
  const [platformId, setPlatformId] = useState('STEAM_CN');
  const [uid, setUid] = useState('');
  const [nick, setNick] = useState('');
  const opener = useReturnFocus(adding);
  /** 正在填的那张小表没通过，原因写在 UID 下面。别的操作没成，不算它的；小表取消了就不用再说。 */
  const failed = task.note?.tone === 'error' && task.note.of === 'add' ? task.note.text : '';
  const failure = adding ? failed : '';

  // 已经在“游戏账号”页登录的那个游戏号。只有它能给绑定带上“已核验”。
  useEffect(() => {
    setCandidate(undefined);
    setChosenChannel('');
    if (!user || !isTauriRuntime()) return;
    const controller = new AbortController();
    void readNativeIdentity(controller.signal)
      .then((value) => {
        if (controller.signal.aborted || session !== cloudSession()) return;
        const id = value?.uid == null ? '' : String(value.uid);
        if (value && id) setCandidate({ account: { ...value, uid: id }, session });
      })
      .catch(() => {});
    return () => controller.abort();
  }, [user?.id, session]);

  const signedInGame = candidate?.session === session && candidate.account.uid === owner ? candidate.account : null;
  const detectedChannel = bindingChannel(signedInGame?.platform);
  const channel = detectedChannel ?? bindingChannel(chosenChannel);
  const stillCurrent = () => !!signedInGame && session === cloudSession() && signedInGame.uid === profileRequests.cloudOwner;
  const alreadyBound = !!signedInGame && gameBindings.some((binding) => binding.gameUid === signedInGame.uid);

  const bindSignedIn = () => {
    if (!signedInGame || !channel || !stillCurrent()) return;
    void task.run(
      () => bindVerifiedPlatformGameAccount({ gameUid: signedInGame.uid, gameNick: signedInGame.nick || '', platform: channel.id }),
      zh ? `UID ${signedInGame.uid} 已绑定，并已核验为你的账号。` : `UID ${signedInGame.uid} is linked and verified as yours.`,
      'link',
    );
  };

  const verify = (binding: PlatformGameBinding) => {
    if (!signedInGame || signedInGame.uid !== binding.gameUid || !stillCurrent()) return;
    void task.run(
      () => bindVerifiedPlatformGameAccount({ gameUid: binding.gameUid, gameNick: binding.gameNick || signedInGame.nick || '', platform: binding.platform, setPrimary: binding.isPrimary }),
      zh ? `UID ${binding.gameUid} 已核验。` : `UID ${binding.gameUid} is verified.`,
      `verify ${binding.id}`,
    );
  };

  const add = async () => {
    const done = await task.run(() => bindPlatformGameAccount({ gameUid: uid.trim(), gameNick: nick.trim(), platform: platformId }), zh ? '游戏账号已绑定。' : 'Game account linked.', 'add');
    if (done) {
      setUid('');
      setNick('');
      setAdding(false);
    }
  };

  const channelName = (value: string, fallback: string) => {
    const known = bindingChannel(value);
    return known ? (zh ? known.labelZh : known.labelEn) : fallback;
  };

  return (
    <Section
      id="xs-acct-games"
      title={zh ? '已绑定的游戏账号' : 'Game accounts linked to this account'}
      action={
        !adding && (
          <button
            type="button"
            className="xs-btn xs-btn--quiet xs-btn--sm"
            ref={opener}
            onClick={() => {
              task.setNote(null);
              setAdding(true);
            }}
          >
            {zh ? '手动添加' : 'Add one by hand'}
          </button>
        )
      }
    >
      {adding && (
        <InlineForm error={failure} onSubmit={() => void add()} onCancel={() => setAdding(false)}>
          <Field label={zh ? '所在渠道' : 'Platform'} zh={zh}>
            {(control) => (
              <select {...control} className="xs-select" value={platformId} onChange={(event) => setPlatformId(event.target.value)}>
                {GAME_BIND_PLATFORMS.map((item) => (
                  <option key={item.id} value={item.id}>
                    {zh ? item.labelZh : item.labelEn}
                  </option>
                ))}
              </select>
            )}
          </Field>
          <Field label={zh ? '游戏内 UID' : 'In-game UID'} error={failure} zh={zh}>
            {(control) => (
              <input
                {...control}
                className="xs-input"
                required
                inputMode="numeric"
                pattern="[0-9]{1,20}"
                title={zh ? '请输入纯数字游戏内 UID。' : 'Enter a numeric in-game UID.'}
                autoFocus
                value={uid}
                onChange={(event) => setUid(event.target.value)}
                placeholder={zh ? '例如 10086421' : 'e.g. 10086421'}
              />
            )}
          </Field>
          <Field label={zh ? '昵称（留空则自动查询）' : 'Nickname (optional)'} zh={zh}>
            {(control) => <input {...control} className="xs-input" value={nick} onChange={(event) => setNick(event.target.value)} placeholder={zh ? undefined : 'Looked up if empty'} />}
          </Field>
          <div className="xs-acct-form-actions">
            <TaskButton submit look="xs-btn--primary xs-btn--sm" words={zh ? ['绑定此游戏账号', '正在绑定…'] : ['Link this game account', 'Linking…']} off={task.busy} working={task.doing === 'add'} />
            <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={() => setAdding(false)}>
              {zh ? '取消' : 'Never mind'}
            </button>
          </div>
        </InlineForm>
      )}
      {(gameBindings.length > 0 || (signedInGame && !alreadyBound)) && (
        <div className="xs-rows">
          {signedInGame && !alreadyBound && (
            <ItemRow
              art={initialOf(signedInGame.nick || signedInGame.uid)}
              name={<RichGameName text={signedInGame.nick} fallback={`UID ${signedInGame.uid}`} />}
              line={zh ? `UID ${signedInGame.uid}，已在这台电脑登录，尚未绑定` : `UID ${signedInGame.uid}, signed in on this PC, not linked yet`}
            >
              {!detectedChannel && (
                <select className="xs-select" aria-label={zh ? '此账号所在的渠道' : 'Which platform this account plays on'} value={chosenChannel} onChange={(event) => setChosenChannel(event.target.value)}>
                  <option value="">{zh ? '请先选择所在渠道' : 'Pick its platform first'}</option>
                  {GAME_BIND_PLATFORMS.map((item) => (
                    <option key={item.id} value={item.id}>
                      {zh ? item.labelZh : item.labelEn}
                    </option>
                  ))}
                </select>
              )}
              <TaskButton words={zh ? ['绑定此账号', '正在绑定…'] : ['Link it', 'Linking…']} off={task.busy || !channel} working={task.doing === 'link'} onClick={bindSignedIn} />
            </ItemRow>
          )}
          {gameBindings.map((binding) => {
            const botAccount =
              signedInGame?.uid === binding.gameUid &&
              (detectedChannel ? detectedChannel.id === bindingChannel(binding.platform)?.id : !signedInGame.platform || signedInGame.platform === 'PHONE_CN')
                ? signedInGame
                : null;
            const showQqPanel =
              eligibleForQq(binding) &&
              Boolean(qqBotAccess(binding) || binding.qqUnlinkPending || typeof botAccount?.qqAuthorized === 'boolean');
            return (
              <div key={binding.id}>
                <ItemRow
                  art={initialOf(binding.gameNick || channelName(binding.platform, binding.platformLabel))}
                  name={<RichGameName text={binding.gameNick} fallback={`UID ${binding.gameUid}`} />}
                  marks={binding.isPrimary && <span className="xs-tag xs-tag--plain">{zh ? '主账号' : 'Primary'}</span>}
                  line={[channelName(binding.platform, binding.platformLabel), binding.gameNick ? `UID ${binding.gameUid}` : '', binding.verified ? (zh ? '已核验' : 'verified') : zh ? '未核验' : 'unverified'].filter(Boolean).join(zh ? '，' : ', ')}
                >
                  {!binding.verified && signedInGame?.uid === binding.gameUid && (
                    <TaskButton words={zh ? ['核验为本人', '正在核验…'] : ['Verify it is mine', 'Verifying…']} off={task.busy} working={task.doing === `verify ${binding.id}`} onClick={() => verify(binding)} />
                  )}
                  {!binding.isPrimary && (
                    <TaskButton
                      words={zh ? ['设为主账号', '正在设置…'] : ['Make primary', 'Saving…']}
                      off={task.busy}
                      working={task.doing === `primary ${binding.id}`}
                      onClick={() => void task.run(() => setPrimaryPlatformGameBinding(binding.id), zh ? '已设为主账号。' : 'Primary account changed.', `primary ${binding.id}`)}
                    />
                  )}
                  <ConfirmButton
                    className="xs-btn xs-btn--quiet xs-btn--sm"
                    label={task.doing === `unlink ${binding.id}` ? (zh ? '正在解绑…' : 'Unlinking…') : zh ? '解绑' : 'Unlink'}
                    confirmLabel={zh ? '再次点击，解绑此账号' : 'Click again to unlink'}
                    disabled={task.busy}
                    busy={task.doing === `unlink ${binding.id}`}
                    onConfirm={() => void task.run(() => unbindPlatformGameAccount(binding.id), zh ? '已解绑。' : 'Unlinked.', `unlink ${binding.id}`)}
                  />
                </ItemRow>
                {showQqPanel && (
                  <div className="xs-acct-qqbot">
                    <QqBotAccessPanel
                      binding={binding}
                      isZh={zh}
                      compact
                      key={JSON.stringify([binding.id, binding.gameUid, binding.platform])}
                      botAccount={botAccount}
                    />
                  </div>
                )}
              </div>
            );
          })}
        </div>
      )}
      {gameBindings.length === 0 && !adding && (
        <p className="xs-look-empty">
          {zh ? '尚未绑定游戏账号。绑定后，它会显示在你的公开主页和你发布的模组旁。' : 'No game account is linked yet. Once linked, it shows on your page and next to your mods.'}
        </p>
      )}
      {!failed && <NoteLine note={task.note} />}
      {!signedInGame && (
        <p className="xs-row-note xs-acct-tip">
          {zh ? (
            <>
              手动添加的账号显示为“未核验”。如需核验，请先在<Link className="xs-look-foot-link" to="/player/accounts">游戏账号</Link>页登录同一个账号，再回到这里。
            </>
          ) : (
            <>
              Accounts added by hand stay unverified. To verify one, sign in to it on the <Link className="xs-look-foot-link" to="/player/accounts">game accounts</Link> page, then come back.
            </>
          )}
        </p>
      )}
    </Section>
  );
}

/** 服务器上的审核状态怎么说，以及是不是要作者去处理。 */
function modState(status: string, zh: boolean): [string, boolean] {
  switch (status) {
    case 'approved':
      return [zh ? '已上架' : 'published', false];
    case 'pending':
      return [zh ? '待审核' : 'In review', false];
    case 'rejected':
      return [zh ? '未通过审核' : 'Not approved', true];
    case 'unpublished':
      return [zh ? '已下架' : 'Taken down', false];
    default:
      return [zh ? '草稿' : 'Draft', false];
  }
}

/** calm：正在改资料时，这里的按钮先不抢眼。 */
function Mods({ user, calm, zh }: { user: User; calm: boolean; zh: boolean }) {
  const task = useTask();
  // undefined 正在读，null 读失败
  const [mods, setMods] = useState<WorkshopModItem[] | null>();
  const [allMine, setAllMine] = useState(false);
  const [managedOpen, setManagedOpen] = useState(false);
  const [allManaged, setAllManaged] = useState(false);
  const [managedFilter, setManagedFilter] = useState<'all' | 'official' | 'community' | 'attention'>('all');
  const [managedQuery, setManagedQuery] = useState('');
  const loading = useRef(false);
  const load = useCallback(async () => {
    if (loading.current) return;
    loading.current = true;
    try {
      setMods(await fetchMyWorkshopProjects());
    } catch {
      setMods(null);
    } finally {
      loading.current = false;
    }
  }, []);
  useEffect(() => {
    void load();
  }, [load, user.id]);

  // 管理员从服务器拿到的这份清单里，除了自己发的，还有官方自带的和别人发的（管理员都能改）。
  // 这些不是“我发的”，要分开放，不然看着像全是自己的。
  const isMine = (mod: WorkshopModItem) => {
    if (mod.isOfficialSeed || mod.isSeed) return false;
    if (mod.ownerUserId) return mod.ownerUserId === user.id;
    if (mod.ownerUsername) return mod.ownerUsername.trim().toLowerCase() === user.username.trim().toLowerCase();
    return true;
  };
  // 没通过审核的要作者去改，排在最前，免得被收在“查看全部”里。
  const mine = (mods ?? []).filter(isMine).sort((a, b) => Number(b.status === 'rejected') - Number(a.status === 'rejected'));
  const managed = (mods ?? []).filter((mod) => !isMine(mod));
  const managedOfficialCount = managed.filter((mod) => mod.isOfficialSeed || mod.isSeed).length;
  const managedCommunityCount = managed.length - managedOfficialCount;
  const managedAttentionCount = managed.filter((mod) => mod.status === 'pending' || mod.status === 'rejected' || (mod.pendingVersionCount ?? 0) > 0).length;
  const managedQueryNorm = managedQuery.trim().toLowerCase();
  const filteredManaged = managed.filter((mod) => {
    const official = Boolean(mod.isOfficialSeed || mod.isSeed);
    if (managedFilter === 'official' && !official) return false;
    if (managedFilter === 'community' && official) return false;
    if (managedFilter === 'attention' && mod.status !== 'pending' && mod.status !== 'rejected' && !(mod.pendingVersionCount && mod.pendingVersionCount > 0)) return false;
    if (!managedQueryNorm) return true;
    const hay = `${mod.name} ${mod.author || ''} ${mod.slug || ''} ${mod.id}`.toLowerCase();
    return hay.includes(managedQueryNorm);
  });

  const row = (mod: WorkshopModItem, own: boolean) => {
    const to = `/mod/${encodeURIComponent(mod.slug || mod.id)}`;
    const from = own ? '' : mod.isOfficialSeed || mod.isSeed ? (zh ? '星枢官方内置' : 'Built in by XingShu') : mod.author ? (zh ? `${mod.author} 发布` : `By ${mod.author}`) : '';
    const [state, needsWork] = modState(mod.status, zh);
    return (
      <ItemRow
        key={mod.id}
        small
        to={to}
        art={<ModGlyph id={mod.id} name={mod.name} />}
        name={mod.name}
        // 已经上架的不用标，标的是还要等、要改的。
        marks={mod.status !== 'approved' && <span className={`xs-tag${needsWork ? '' : ' xs-tag--plain'}`}>{state}</span>}
        line={
          needsWork && mod.reviewNote ? (
            <span className="xs-acct-full">
              {zh ? '审核意见：' : 'Review note: '}
              {mod.reviewNote}
            </span>
          ) : (
            [
              from,
              mod.status === 'approved' ? state : '',
              mod.visibility === 'private' ? (zh ? '仅自己可见' : 'private') : mod.visibility === 'unlisted' ? (zh ? '仅链接可见' : 'unlisted') : '',
              mod.pendingVersionCount ? (zh ? `另有 ${mod.pendingVersionCount} 个版本待审核` : `${mod.pendingVersionCount} more in review`) : '',
              mod.downloads ? (zh ? `下载 ${mod.downloads.toLocaleString()} 次` : counted(mod.downloads, 'download')) : '',
              categoryName(mod.category, zh, mod.categoryLabel),
              `v${mod.version || '1.0.0'}`,
              mod.sizeBytes > 0 ? formatModBytes(mod.sizeBytes) : '',
            ]
              .filter(Boolean)
              .join(zh ? '，' : ', ')
          )
        }
      >
        <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={() => void openExternalUrl(`${WEB_BASE_URL}${to}?tab=settings`)}>
          {zh ? '在网页上编辑' : 'Edit on the web'}
        </button>
        {own && !mod.isSeed && !mod.isOfficialSeed && (
          <ConfirmButton
            className="xs-btn xs-btn--quiet xs-btn--sm"
            label={task.doing === mod.id ? (zh ? '正在删除…' : 'Deleting…') : zh ? '删除' : 'Delete'}
            confirmLabel={zh ? '再次点击，删除后无法恢复' : 'Click again; this cannot be undone'}
            disabled={task.busy}
            busy={task.doing === mod.id}
            onConfirm={() =>
              void task.run(
                async () => {
                  await deleteWorkshopProject(mod.id);
                  await load();
                },
                zh ? `已删除“${mod.name}”。` : `Deleted “${mod.name}”.`,
                mod.id,
              )
            }
          />
        )}
      </ItemRow>
    );
  };

  return (
    <div className="xs-acct-col">
      <Section
        id="xs-acct-mods"
        title={zh ? '我发布的模组' : 'Mods I published'}
        action={
          <button type="button" className={`xs-btn xs-btn--sm ${calm ? 'xs-btn--outline' : 'xs-btn--primary'}`} onClick={openCreateProjectModal}>
            {zh ? '发布新模组' : 'Publish a new mod'}
          </button>
        }
      >
        {mods === undefined ? (
          <BlankRows small rows={2} label={zh ? '正在读取你发布的模组…' : 'Loading your mods…'} />
        ) : mods === null ? (
          <p className="xs-look-empty">
            {zh ? '未能读取你发布的模组。请检查网络，然后' : 'Could not load your mods. Check the network, then '}
            <button
              type="button"
              className="xs-look-foot-link xs-acct-inline"
              onClick={() => {
                setMods(undefined);
                void load();
              }}
            >
              {zh ? '重试' : 'try again'}
            </button>
            {zh ? '。' : '.'}
          </p>
        ) : mine.length === 0 ? (
          <p className="xs-look-empty">{zh ? '尚未发布过模组。发布后，它会显示在这里和你的公开主页上。' : 'Nothing published yet. Once published, a mod shows here and on your public page.'}</p>
        ) : (
          <>
            <div className="xs-rows">{(allMine ? mine : mine.slice(0, PREVIEW)).map((mod) => row(mod, true))}</div>
            <MoreRows total={mine.length} shown={PREVIEW} all={allMine} onToggle={() => setAllMine((value) => !value)} zh={zh} />
          </>
        )}
        {managed.length === 0 && <NoteLine note={task.note} />}
      </Section>

      {managed.length > 0 && (
        <Section
          id="xs-acct-managed"
          title={zh ? `管理员可编辑模组（${managed.length} 个）` : `Admin-editable mods (${managed.length})`}
          action={
            <div className="xs-acct-pairs">
              <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={() => void openExternalUrl(`${WEB_BASE_URL}/admin`)}>
                {zh ? '网页管理后台' : 'Web admin'}
              </button>
              <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" aria-expanded={managedOpen} onClick={() => setManagedOpen((value) => !value)}>
                {managedOpen ? (zh ? '收起列表' : 'Hide list') : zh ? '展开列表' : 'Show list'}
              </button>
            </div>
          }
        >
          <p className="xs-row-note xs-acct-lead">
            {zh
              ? `官方内置 ${managedOfficialCount} 个 · 社区投稿 ${managedCommunityCount} 个${managedAttentionCount > 0 ? ` · ${managedAttentionCount} 个待审或退回` : ''}。这些模组不计入你的名下，删除与审核请在网页管理后台操作。`
              : `${managedOfficialCount} built-in · ${managedCommunityCount} community${managedAttentionCount > 0 ? ` · ${managedAttentionCount} need review` : ''}. Not listed under your name; use the web admin panel for review or removal.`}
          </p>
          {managedOpen && (
            <>
              <div className="xs-acct-managed-tools">
                <input
                  className="xs-input xs-acct-managed-search"
                  type="search"
                  value={managedQuery}
                  onChange={(event) => {
                    setManagedQuery(event.target.value);
                    setAllManaged(false);
                  }}
                  aria-label={zh ? '筛选可编辑模组' : 'Filter admin-editable mods'}
                  placeholder={zh ? '按名称、作者或 ID 筛选…' : 'Filter by name, author or ID…'}
                />
                <div className="xs-acct-managed-filters" role="group" aria-label={zh ? '模组来源筛选' : 'Filter by source'}>
                  {([
                    ['all', zh ? `全部 (${managed.length})` : `All (${managed.length})`],
                    ['official', zh ? `官方内置 (${managedOfficialCount})` : `Built-in (${managedOfficialCount})`],
                    ['community', zh ? `社区投稿 (${managedCommunityCount})` : `Community (${managedCommunityCount})`],
                    ...(managedAttentionCount > 0
                      ? ([['attention', zh ? `待处理 (${managedAttentionCount})` : `Needs review (${managedAttentionCount})`]] as const)
                      : []),
                  ] as ReadonlyArray<readonly ['all' | 'official' | 'community' | 'attention', string]>).map(([id, label]) => (
                    <button
                      key={id}
                      type="button"
                      className="xs-acct-filter-chip"
                      aria-pressed={managedFilter === id}
                      onClick={() => {
                        setManagedFilter(id);
                        setAllManaged(false);
                      }}
                    >
                      {label}
                    </button>
                  ))}
                </div>
              </div>
              {filteredManaged.length === 0 ? (
                <p className="xs-look-empty">{zh ? '没有符合条件的模组。' : 'No mods match this filter.'}</p>
              ) : (
                <>
                  <div className="xs-rows">{(allManaged ? filteredManaged : filteredManaged.slice(0, MANAGED_PREVIEW)).map((mod) => row(mod, false))}</div>
                  <MoreRows total={filteredManaged.length} shown={MANAGED_PREVIEW} all={allManaged} onToggle={() => setAllManaged((value) => !value)} zh={zh} />
                </>
              )}
            </>
          )}
          <NoteLine note={task.note} />
        </Section>
      )}
    </div>
  );
}

function Saved({ platform, zh }: { platform: Platform; zh: boolean }) {
  const { follows, bookmarks, collections } = platform;
  const task = useTask();
  // 工坊页读过的那份先拿来用，名字不用等。它可能是昨天的，这次自己也读到了，才说得准谁已经不在工坊里。
  const [catalog, setCatalog] = useState<WorkshopModItem[]>(() => readCachedWorkshopMods()?.items ?? []);
  const [reading, setReading] = useState<'busy' | 'done' | 'failed'>('busy');
  const catalogRead = useRef<AbortController | null>(null);
  const [creating, setCreating] = useState(false);
  const [name, setName] = useState('');
  const [description, setDescription] = useState('');
  const [all, setAll] = useState(false);
  const [openId, setOpenId] = useState('');
  const opener = useReturnFocus(creating);
  const followed = useMemo(() => new Set(follows), [follows]);
  const bookmarked = useMemo(() => new Set(bookmarks), [bookmarks]);
  const ids = useMemo(() => [...new Set([...followed, ...bookmarked])], [followed, bookmarked]);
  const wanted = useMemo(() => {
    const needed = new Set(ids);
    for (const folder of collections) for (const id of folder.modIds) needed.add(id);
    return needed;
  }, [ids, collections]);
  const seen = useRef<Set<string> | null>(null);

  const load = useCallback(async () => {
    catalogRead.current?.abort();
    const controller = new AbortController();
    catalogRead.current = controller;
    // 读到过一次以后再读，行里的说明不变回“正在读取…”，没动过的行不会闪。
    setReading((held) => (held === 'done' ? held : 'busy'));
    try {
      const result = await fetchWorkshopMods('all', '', controller.signal);
      if (controller.signal.aborted) return;
      setCatalog(result.items || []);
      setReading('done');
    } catch {
      if (!controller.signal.aborted) setReading('failed');
    } finally {
      if (catalogRead.current === controller) catalogRead.current = null;
    }
  }, []);

  useEffect(() => () => {
    catalogRead.current?.abort();
    seen.current = null;
  }, []);

  // 首次显示或出现新的模组时核对目录。移出、移动和更名无需重读，同数量替换也能发现。
  useEffect(() => {
    const previous = seen.current;
    seen.current = wanted;
    if (!wanted.size) {
      catalogRead.current?.abort();
      return;
    }
    for (const id of wanted) {
      if (!previous?.has(id)) {
        void load();
        break;
      }
    }
  }, [load, wanted]);

  const byId = useMemo(() => new Map(catalog.map((mod) => [mod.id, mod])), [catalog]);
  const nameless = useMemo(() => {
    for (const id of wanted) if (!byId.has(id)) return true;
    return false;
  }, [wanted, byId]);
  /** 清单里没有它的那一行，说明写什么。没读到时原因写在清单下面，不逐行说。 */
  const missing =
    reading === 'busy' ? (zh ? '正在读取…' : 'Loading…') : reading === 'done' ? (zh ? '工坊列表中没有这个模组，可能已下架。' : 'Not in the workshop list; it may have been taken down.') : undefined;

  const create = async () => {
    const trimmed = name.trim();
    if (!trimmed) return;
    const done = await task.run(() => createPlatformCollection({ name: trimmed, description: description.trim() }), zh ? '收藏夹已创建。' : 'Collection created.', 'create');
    if (done) {
      setName('');
      setDescription('');
      setCreating(false);
    }
  };

  // 输入收藏夹名称时，复用已展开的关注和收藏行。
  const savedRows = useMemo(() => (all ? ids : ids.slice(0, PREVIEW)).map((id) => {
    const mod = byId.get(id);
    return (
      <ItemRow
        key={id}
        small
        to={`/mod/${encodeURIComponent(mod?.slug || id)}`}
        art={<ModGlyph id={id} name={mod?.name || id} />}
        name={mod?.name || id}
        line={mod ? mod.description : missing}
      >
        <span className="xs-acct-facts">
          <span>{[followed.has(id) && (zh ? '已关注' : 'Following'), bookmarked.has(id) && (zh ? '已收藏' : 'Bookmarked')].filter(Boolean).join(zh ? '，' : ', ')}</span>
        </span>
      </ItemRow>
    );
  }), [all, ids, byId, followed, bookmarked, missing, zh]);

  const failed = task.note?.tone === 'error' && task.note.of === 'create' ? task.note.text : '';
  const failure = creating ? failed : '';

  return (
    <div className="xs-acct-col">
      <Section
        id="xs-acct-saved"
        title={zh ? '关注和收藏' : 'Following and bookmarks'}
        action={
          !creating && (
            <button
              type="button"
              className="xs-btn xs-btn--quiet xs-btn--sm"
              ref={opener}
              onClick={() => {
                task.setNote(null);
                setCreating(true);
              }}
            >
              {zh ? '新建收藏夹' : 'New collection'}
            </button>
          )
        }
      >
        {creating && (
          <InlineForm error={failure} onSubmit={() => void create()} onCancel={() => setCreating(false)}>
            <Field label={zh ? '收藏夹名称' : 'Collection name'} error={failure} zh={zh}>
              {(control) => (
                <input
                  {...control}
                  className="xs-input"
                  required
                  pattern=".*\S.*"
                  title={zh ? '请填写收藏夹名称，不能全是空格。' : 'Enter a collection name.'}
                  autoFocus
                  maxLength={40}
                  value={name}
                  onChange={(event) => setName(event.target.value)}
                  placeholder={zh ? '例如：开黑必备' : 'e.g. Party essentials'}
                />
              )}
            </Field>
            <Field label={zh ? '一句话说明（选填）' : 'One-line description (optional)'} zh={zh}>
              {(control) => <input {...control} className="xs-input" maxLength={120} value={description} onChange={(event) => setDescription(event.target.value)} />}
            </Field>
            <div className="xs-acct-form-actions">
              <TaskButton submit look="xs-btn--primary xs-btn--sm" words={zh ? ['创建收藏夹', '正在创建…'] : ['Create the collection', 'Creating…']} off={task.busy} working={task.doing === 'create'} />
              <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={() => setCreating(false)}>
                {zh ? '取消' : 'Never mind'}
              </button>
            </div>
          </InlineForm>
        )}
        {ids.length === 0 && collections.length === 0 ? (
          !creating && (
            <p className="xs-look-empty">
              {zh ? (
                <>
                  尚未关注或收藏模组。在<Link className="xs-look-foot-link" to="/extensions/launcher">模组</Link>页打开任意模组，点击“在浏览器中打开此模组”，即可在网页上关注和收藏。
                </>
              ) : (
                <>
                  Nothing followed or bookmarked yet. Open any mod on the <Link className="xs-look-foot-link" to="/extensions/launcher">Mods</Link> page and choose “Open in the browser” to follow or bookmark it on the web.
                </>
              )}
            </p>
          )
        ) : (
          <>
            {ids.length > 0 && (
              <>
                <div className="xs-rows">{savedRows}</div>
                <MoreRows total={ids.length} shown={PREVIEW} all={all} onToggle={() => setAll((value) => !value)} zh={zh} />
              </>
            )}
            {collections.length > 0 && (
              <div className="xs-rows">
                {collections.map((collection) => (
                  <div key={collection.id}>
                    <ItemRow
                      small
                      art={initialOf(collection.name)}
                      name={collection.name}
                      marks={<span className="xs-tag xs-tag--plain">{zh ? '收藏夹' : 'Collection'}</span>}
                      line={[zh ? `${collection.modIds.length} 个模组` : counted(collection.modIds.length, 'mod'), collection.description].filter(Boolean).join(zh ? '，' : ', ')}
                      open={openId === collection.id}
                      onToggle={() => setOpenId((held) => (held === collection.id ? '' : collection.id))}
                    >
                      <ConfirmButton
                        className="xs-btn xs-btn--quiet xs-btn--sm"
                        label={task.doing === collection.id ? (zh ? '正在删除…' : 'Deleting…') : zh ? '删除' : 'Delete'}
                        confirmLabel={zh ? '再次点击，删除此收藏夹' : 'Click again to delete'}
                        disabled={task.busy}
                        busy={task.doing === collection.id}
                        onConfirm={() => void task.run(() => deletePlatformCollection(collection.id), zh ? '收藏夹已删除。' : 'Collection deleted.', collection.id)}
                      />
                    </ItemRow>
                    {openId === collection.id && (
                      <div className="xs-acct-inside">
                        {collection.modIds.length === 0
                          ? zh
                            ? '里面还没有模组。在网页上打开模组，点击收藏按钮，可以将它加入这个收藏夹。'
                            : 'Nothing in it yet. Open a mod on the web and use its bookmark button to add it here.'
                          : collection.modIds.map((id) => (
                              <span key={id} className="xs-chip-row">
                                <Link className="xs-btn xs-btn--outline xs-btn--sm" to={`/mod/${encodeURIComponent(byId.get(id)?.slug || id)}`}>
                                  {byId.get(id)?.name || id}
                                </Link>
                                <button
                                  type="button"
                                  className="xs-btn xs-btn--quiet xs-btn--sm"
                                  aria-disabled={task.busy || undefined}
                                  aria-label={zh ? `从收藏夹移出 ${byId.get(id)?.name || id}` : `Remove ${byId.get(id)?.name || id} from collection`}
                                  onClick={() =>
                                    !task.busy &&
                                    void task.run(
                                      () => updatePlatformCollectionMod(collection.id, id, 'remove'),
                                      zh ? '已从收藏夹移出。' : 'Removed from collection.',
                                      `${collection.id}:${id}`,
                                    )
                                  }
                                >
                                  {zh ? '移出' : 'Remove'}
                                </button>
                              </span>
                            ))}
                      </div>
                    )}
                  </div>
                ))}
              </div>
            )}
          </>
        )}
        {reading === 'failed' && nameless && (
          <p className="xs-row-note xs-acct-tip">
            {zh ? '未能读取这些模组的名称。请检查网络，然后' : 'The names of these mods could not be loaded. Check the network, then '}
            <button type="button" className="xs-look-foot-link xs-acct-inline" onClick={() => void load()}>
              {zh ? '重试' : 'try again'}
            </button>
            {zh ? '。' : '.'}
          </p>
        )}
        {!failed && <NoteLine note={task.note} />}
      </Section>
    </div>
  );
}

/** 底色叫什么，给读屏软件念。共用的那几种颜色以后添了新的、这里还没有名字时，念色号。 */
const SWATCH_NAMES: Record<string, [zh: string, en: string]> = {
  '#f02878': ['玫红', 'Rose'],
  '#2f7cf6': ['蓝色', 'Blue'],
  '#8b5cf6': ['紫色', 'Purple'],
  '#ffc832': ['黄色', 'Yellow'],
  '#ec4899': ['粉色', 'Pink'],
  '#06b6d4': ['青色', 'Cyan'],
  '#ef4444': ['红色', 'Red'],
  '#10b981': ['绿色', 'Green'],
};

/** 改资料：点“编辑资料”才展开，存好就收起。底色选了什么，页面开头的头像马上跟着变。 */
function ProfileForm({ user, color, onColor, onDone, onCancel, zh }: { user: User; color: string; onColor: (hex: string) => void; onDone: (text: string) => void; onCancel: () => void; zh: boolean }) {
  const task = useTask();
  const face = useTask();
  const [displayName, setDisplayName] = useState(user.displayName);
  const [email, setEmail] = useState(user.email || '');
  const [bio, setBio] = useState(user.bio || '');
  const file = useRef<HTMLInputElement>(null);

  const save = async (event: FormEvent) => {
    event.preventDefault();
    if (task.busy || !displayName.trim()) return;
    const done = zh ? '资料已保存。' : 'Profile saved.';
    if (await task.run(() => updatePlatformProfile({ displayName: displayName.trim(), email: email.trim(), bio: bio.trim(), avatarColor: color }), done)) onDone(done);
  };

  const failure = task.note?.tone === 'error' ? task.note.text : '';
  const aboutEmail = /邮箱|e-?mail/i.test(failure);
  const form = useProblemFocus(failure);

  return (
    <form
      ref={form}
      className="xs-card xs-acct-edit"
      data-update-form
      aria-label={zh ? '编辑资料' : 'Edit profile'}
      onSubmit={(event) => void save(event)}
      onKeyDown={(event) => {
        if (event.key === 'Escape' && !event.nativeEvent.isComposing && !task.busy) {
          event.stopPropagation();
          onCancel();
        }
      }}
    >
      <div className="xs-acct-edit-face">
        <span className="xs-acct-label">{zh ? '头像' : 'Avatar'}</span>
        <input
          ref={file}
          type="file"
          accept="image/png,image/jpeg,image/webp"
          hidden
          onChange={(event) => {
            const picked = event.target.files?.[0];
            event.target.value = '';
            if (picked) void face.run(() => uploadPlatformAvatar(picked), zh ? '头像已更新。' : 'Avatar updated.', 'upload');
          }}
        />
        <div className="xs-acct-pairs">
          <TaskButton words={zh ? ['选择图片', '正在上传…'] : ['Choose a picture', 'Uploading…']} off={face.busy} working={face.doing === 'upload'} onClick={() => file.current?.click()} />
          {user.avatarUrl && (
            <TaskButton
              look="xs-btn--quiet xs-btn--sm"
              words={zh ? ['移除图片', '正在移除…'] : ['Remove the picture', 'Removing…']}
              off={face.busy}
              working={face.doing === 'clear'}
              onClick={() => void face.run(() => deletePlatformAvatar(), zh ? '头像已恢复为名称的第一个字。' : 'Avatar reset to your initial.', 'clear')}
            />
          )}
        </div>
        {face.note ? (
          <NoteLine note={face.note} />
        ) : (
          <p className="xs-row-note">{zh ? 'PNG、JPG 或 WebP，不超过 2\u00a0MB。选好后立即生效。' : 'PNG, JPG or WebP up to 2 MB. It takes effect as soon as you pick it.'}</p>
        )}
        {!user.avatarUrl && (
          <>
            <span className="xs-acct-label" id="xs-acct-swatches">
              {zh ? '未上传图片时的底色' : 'Colour when there is no picture'}
            </span>
            <div className="xs-acct-swatches" role="group" aria-labelledby="xs-acct-swatches">
              {PLATFORM_AVATAR_SWATCHES.map((hex) => (
                <button key={hex} type="button" className="xs-acct-swatch" aria-pressed={color === hex} aria-label={SWATCH_NAMES[hex]?.[zh ? 0 : 1] ?? hex} style={{ background: hex }} onClick={() => onColor(hex)} />
              ))}
            </div>
          </>
        )}
      </div>
      <div className="xs-acct-edit-fields">
        <Field label={zh ? '显示名称' : 'Display name'} zh={zh}>
          {(control) => (
            <input
              {...control}
              className="xs-input"
              required
              pattern=".*\S.*"
              title={zh ? '请填写显示名称，不能全是空格。' : 'Enter a display name.'}
              autoFocus
              maxLength={32}
              value={displayName}
              onChange={(event) => setDisplayName(event.target.value)}
            />
          )}
        </Field>
        <Field label={zh ? '邮箱' : 'Email'} error={aboutEmail ? failure : ''} zh={zh}>
          {(control) => <input {...control} className="xs-input" type="email" value={email} onChange={(event) => setEmail(event.target.value)} />}
        </Field>
        <Field label={zh ? '自我介绍' : 'About you'} hint={zh ? '头像、显示名称和自我介绍会显示在你的公开主页上。' : 'Your avatar, display name and this text show on your public page.'} wide zh={zh}>
          {(control) => <textarea {...control} className="xs-input xs-acct-text" rows={3} maxLength={300} value={bio} onChange={(event) => setBio(event.target.value)} />}
        </Field>
        <div className="xs-acct-edit-foot">
          {failure && !aboutEmail && <NoteLine note={task.note} />}
          <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={onCancel}>
            {zh ? '取消' : 'Never mind'}
          </button>
          <TaskButton submit look="xs-btn--primary xs-btn--sm" words={zh ? ['保存资料', '正在保存…'] : ['Save profile', 'Saving…']} off={task.busy} working={task.busy} />
        </div>
      </div>
    </form>
  );
}

function SignInAndPassword({ platform, switching, zh }: { platform: Platform; switching: Task; zh: boolean }) {
  const task = useTask();
  const [current, setCurrent] = useState('');
  const [next, setNext] = useState('');
  const [showCurrent, setShowCurrent] = useState(false);
  const [showNext, setShowNext] = useState(false);
  const [changing, setChanging] = useState(false);
  const opener = useReturnFocus(changing);
  const others = platform.savedAccounts.some((saved) => saved.user.id !== platform.user?.id);
  const failed = task.note?.tone === 'error' && task.note.of === 'password' ? task.note.text : '';
  const failure = changing ? failed : '';
  // 服务器说的是新密码不合格，还是当前密码不对，各写在自己那一格下面。
  const aboutNew = /新密码|new password/i.test(failure);

  const changePassword = async () => {
    const done = await task.run(() => changePlatformPassword(current, next), zh ? '密码已修改。' : 'Password changed.', 'password');
    if (done) {
      setCurrent('');
      setNext('');
      setChanging(false);
    }
  };

  return (
    <Section id="xs-acct-signin" title={zh ? '登录和密码' : 'Sign-in and password'}>
      <div className="xs-rows">
        <SwitchRow
          title={zh ? '在这台电脑上记住登录' : 'Remember the sign-in on this PC'}
          note={
            platform.rememberLogin
              ? zh
                ? `下次打开星枢时无需再次登录。${others ? '关闭后，下面的其他账号不受影响。' : ''}`
                : `No need to sign in next time.${others ? ' Turning it off leaves the other accounts below as they are.' : ''}`
              : zh
                ? '仅在本次打开星枢期间有效。'
                : 'Lasts only until XingShu quits.'
          }
          checked={platform.rememberLogin}
          disabled={task.busy}
          onChange={(value) =>
            void task.run(
              () => setRememberLogin(value),
              value ? (zh ? '已保存此账号的登录。' : 'This sign-in is saved.') : zh ? '这台电脑不再保存此账号的登录，本次仍可正常使用。' : 'This PC no longer saves that sign-in; this session keeps working.',
            )
          }
        />
        <SavedAccounts platform={platform} task={switching} zh={zh} />
        <SettingRow title={zh ? '密码' : 'Password'} note={zh ? '用于登录星枢账号。修改时需要输入当前密码。' : 'Signs you in to your XingShu account. You need the current one to change it.'}>
          {!changing && (
            <button
              type="button"
              className="xs-btn xs-btn--outline xs-btn--sm"
              ref={opener}
              onClick={() => {
                task.setNote(null);
                setChanging(true);
              }}
            >
              {zh ? '修改密码' : 'Change password'}
            </button>
          )}
        </SettingRow>
      </div>
      {changing && (
        <InlineForm error={failure} onSubmit={() => void changePassword()} onCancel={() => setChanging(false)}>
          <Field label={zh ? '当前密码' : 'Current password'} error={aboutNew ? '' : failure} zh={zh}>
            {(control) => (
              <span className="xs-acct-password">
                <input
                  {...control}
                  className="xs-input"
                  type={showCurrent ? 'text' : 'password'}
                  required
                  autoFocus
                  autoComplete="current-password"
                  value={current}
                  onChange={(event) => setCurrent(event.target.value)}
                />
                <button
                  type="button"
                  className="xs-acct-password-toggle"
                  aria-label={showCurrent ? (zh ? '隐藏当前密码' : 'Hide current password') : zh ? '显示当前密码' : 'Show current password'}
                  onClick={() => setShowCurrent((value) => !value)}
                >
                  {showCurrent ? (zh ? '隐藏' : 'Hide') : zh ? '显示' : 'Show'}
                </button>
              </span>
            )}
          </Field>
          <Field label={zh ? '新密码' : 'New password'} hint={zh ? '至少 8 位。' : 'At least 8 characters.'} error={aboutNew ? failure : ''} zh={zh}>
            {(control) => (
              <span className="xs-acct-password">
                <input
                  {...control}
                  className="xs-input"
                  type={showNext ? 'text' : 'password'}
                  required
                  minLength={8}
                  maxLength={128}
                  autoComplete="new-password"
                  value={next}
                  onChange={(event) => setNext(event.target.value)}
                />
                <button
                  type="button"
                  className="xs-acct-password-toggle"
                  aria-label={showNext ? (zh ? '隐藏新密码' : 'Hide new password') : zh ? '显示新密码' : 'Show new password'}
                  onClick={() => setShowNext((value) => !value)}
                >
                  {showNext ? (zh ? '隐藏' : 'Hide') : zh ? '显示' : 'Show'}
                </button>
              </span>
            )}
          </Field>
          <div className="xs-acct-form-actions">
            <TaskButton submit look="xs-btn--primary xs-btn--sm" words={zh ? ['保存新密码', '正在保存…'] : ['Set the new password', 'Saving…']} off={task.busy} working={task.doing === 'password'} />
            <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={() => setChanging(false)}>
              {zh ? '取消' : 'Never mind'}
            </button>
          </div>
        </InlineForm>
      )}
      {!failed && <NoteLine note={task.note} />}
    </Section>
  );
}

function SignedIn({ platform, user, switching, zh }: { platform: Platform; user: User; switching: Task; zh: boolean }) {
  const { search, key } = useLocation();
  const tab = new URLSearchParams(search).get('tab') ?? '';
  const [editing, setEditing] = useState(tab === 'edit-profile');
  const [saved, setSaved] = useState('');
  /** 正在改资料时选的底色，还没保存。 */
  const [picked, setPicked] = useState<string | null>(null);
  const color = picked ?? (user.avatarColor || PLATFORM_AVATAR_SWATCHES[0]);
  const opener = useReturnFocus(editing);

  // 从右上角的菜单反复点同一项，也要每次都到那一节；点“我的星枢账号”时滚回页顶。
  useEffect(() => {
    if (tab === 'edit-profile') setEditing(true);
    const id = TAB_SECTION[tab];
    if (id) {
      document.getElementById(id)?.scrollIntoView({ block: 'start' });
    } else if (tab === 'profile') {
      const scroller = document.querySelector<HTMLElement>('.xs-shell-content');
      if (scroller) scroller.scrollTo({ top: 0 });
      else window.scrollTo({ top: 0 });
    }
  }, [tab, key]);

  const authorKey = String(user.uid > 0 ? user.uid : user.username);

  const closeEditor = (result = '') => {
    setPicked(null);
    setSaved(result);
    setEditing(false);
  };

  return (
    <div className="xs-page xs-acct-page">
      <div className="xs-page-main xs-look-main">
        <div className="xs-acct-id">
          <Avatar of={user} color={color} size={72} />
          <header className="xs-look-head">
            <h1 className="xs-h-page">{zh ? `你登录的是 ${user.displayName}。` : `You are signed in as ${user.displayName}.`}</h1>
            <p className="xs-muted">
              @{user.username}
              {user.uid > 0 && (zh ? `，星枢 UID ${user.uid}` : `, XingShu UID ${user.uid}`)}
            </p>
            {user.bio?.trim() && <p className="xs-acct-bio">{user.bio.trim()}</p>}
            {!editing && (
              <div className="xs-look-actions">
                <button
                  type="button"
                  className="xs-btn xs-btn--outline xs-btn--sm"
                  ref={opener}
                  onClick={() => {
                    setSaved('');
                    setEditing(true);
                  }}
                >
                  {zh ? '编辑资料' : 'Edit profile'}
                </button>
                <Link className="xs-btn xs-btn--outline xs-btn--sm" to={`/author/${encodeURIComponent(authorKey)}`}>
                  {zh ? '查看我的公开主页' : 'See my public page'}
                </Link>
                <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={() => void logoutPlatformAccount()}>
                  {zh ? '退出登录' : 'Sign out'}
                </button>
                {saved && (
                  <span className="xs-row-note" role="status">
                    {saved}
                  </span>
                )}
              </div>
            )}
          </header>
        </div>

        {platform.persistenceIssue && (
          <div className="xs-note xs-acct-found" role="alert">
            <StorageIssue key={platform.persistenceIssue} issue={platform.persistenceIssue} signedIn zh={zh} />
          </div>
        )}
        {editing && <ProfileForm user={user} color={color} onColor={setPicked} onDone={closeEditor} onCancel={() => closeEditor()} zh={zh} />}

        <div className="xs-acct-cols xs-acct-cols--three">
          <Mods user={user} calm={editing} zh={zh} />
          <Saved platform={platform} zh={zh} />
          <div className="xs-acct-col">
            <Games platform={platform} zh={zh} />
            <SignInAndPassword platform={platform} switching={switching} zh={zh} />
          </div>
        </div>
      </div>
    </div>
  );
}

/**
 * 星枢账号：发模组、评论、收藏用的那个账号。上面是这个人，下面是他的东西，不分标签页。
 * 让星枢认得游戏号的登录在“游戏账号”页（GameAccountsPage）。
 */
export function AccountPage() {
  const { zh } = useLaunch();
  const platform = usePlatformAccount();
  const { user } = platform;
  const switching = useTask();
  // 换账号时整页重来，上一个账号没做完的请求不会落到新账号上。
  const key = platformSessionGeneration() + ':' + (user?.id ?? '');
  // 切换、移除账号的那句结果，说的是当时的登录状态。后来又登录、退出或者恢复好了，就收起来；切换途中的变化是它自己引起的，不算。
  const { busy, setNote } = switching;
  const last = useRef({ key, busy });
  useEffect(() => {
    if (last.current.key !== key && !last.current.busy && !busy) setNote(null);
    last.current = { key, busy };
  }, [key, busy, setNote]);
  if (!user || !platform.token) return <SignedOut key={key} platform={platform} switching={switching} zh={zh} />;
  return <SignedIn key={key} platform={platform} user={user} switching={switching} zh={zh} />;
}
