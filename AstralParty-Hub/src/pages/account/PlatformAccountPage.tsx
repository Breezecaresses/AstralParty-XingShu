import React, { useCallback, useEffect, useRef, useState, useSyncExternalStore } from 'react';
import { readNativeIdentity } from '../../shared/nativeCloudIdentity';
import {
  Bookmark,
  ChartNoAxesCombined,
  Camera,
  CheckCircle2,
  ChevronDown,
  ChevronRight,
  ExternalLink,
  FolderKanban,
  Gamepad2,
  Globe,
  Link2,
  LogOut,
  Pencil,
  Plus,
  RotateCcw,
  Settings,
  ShieldCheck,
  Star,
  Trash2,
  Upload,
  UserRound,
  X,
} from 'lucide-react';
import { Link, useSearchParams } from 'react-router-dom';
import { RichGameName } from '../../components/common/RichGameName';
import { loginStorageMessage, RememberLoginChoice } from '../../components/platform/PlatformAuthModal';
import { PlatformUserAvatar } from '../../components/platform/PlatformUserAvatar';
import { useTranslation } from '../../i18n';
import { isTauriRuntime } from '../../shared/runtime';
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
  logoutPlatformAccount,
  openCreateProjectModal,
  openPlatformAuthModal,
  platformSessionGeneration,
  profileBindingRetryAt,
  refreshPlatformAccount,
  removeSavedPlatformAccount,
  retryPlatformLoginPersistence,
  setPrimaryPlatformGameBinding,
  setRememberLogin,
  switchSavedPlatformAccount,
  unbindPlatformGameAccount,
  updatePlatformCollectionMod,
  updatePlatformProfile,
  uploadPlatformAvatar,
  usePlatformAccount,
} from '../../shared/platformAccountClient';
import { fetchWorkshopMods, formatModBytes, workshopAssetUrl, type WorkshopModItem } from '../../shared/workshopClient';
import { getWebCloudIdentity, getWebCloudSnapshot, subscribeWebCloud } from '../../shared/webCloudClient';
import { profileRequests, ProfileRateLimit } from '../../shared/profileRequests';
import type { CloudAccount } from './cloudLoginStatus';
import { ProfileLoginGate } from './ProfileLoginGate';
import { GameCloudAccess } from './GameCloudAccess';
import { QqBotAccessPanel } from './QqBotAccessPanel';
import { eligibleForQq } from '../../shared/qqBotProtocol';
import { cloudAccessIssue } from '../../shared/profileLibrary';
import type { ProfileCloudStatus } from '../../shared/profileHistoryLoader';
import '../../components/platform/platform-account.css';

const PlayerProfile = React.lazy(() => import('./PlayerProfile').then(m => ({ default: m.PlayerProfile })));
const tabs = ['profile', 'game-bindings', 'projects', 'collections', 'settings'] as const;
type TabKey = typeof tabs[number];
const subscribeSession = (listener: () => void) => profileRequests.subscribePrivate(listener);
const cloudSession = () => profileRequests.privateSession;
const subscribeOwner = (listener: () => void) => profileRequests.subscribeOwner(listener);
const cloudOwner = () => profileRequests.cloudOwner;

export const PlatformAccountPage: React.FC = () => {
  const platform = usePlatformAccount();
  return <AccountContent key={platformSessionGeneration() + ':' + (platform.user?.id ?? '')} platform={platform} />;
};

function AccountContent({ platform }: { platform: ReturnType<typeof usePlatformAccount> }) {
  const { locale, setLocale } = useTranslation();
  const zh = locale === 'zh-CN';
  const [searchParams, setSearchParams] = useSearchParams();
  const requestedTab = searchParams.get('tab');
  const tab = tabs.find(key => key === requestedTab) ?? 'profile';
  // Old game-data bookmarks now open the match list within the profile.
  const openMatches = requestedTab === 'game-data' || searchParams.get('matches') === 'all';
  const [selection, setSelection] = useState<{ owner: string; id: string }>();

  const webCloud = useSyncExternalStore(subscribeWebCloud, getWebCloudSnapshot, getWebCloudSnapshot);
  const { user, gameBindings, follows, bookmarks, collections, savedAccounts } = platform;

  const [myProjects, setMyProjects] = useState<WorkshopModItem[] | null>();
  const [allCatalog, setAllCatalog] = useState<WorkshopModItem[]>([]);
  const [notice, setNotice] = useState('');
  const [error, setError] = useState('');
  const [loginBusy, setLoginBusy] = useState(false);
  const [loginFeedback, setLoginFeedback] = useState<{ failed: boolean; message: string }>();

  // Serialize changes to saved sign-ins. AccountContent remounts on a session
  // change so an old completion cannot mark the new account as remembered.
  async function changeSignIn(action: () => Promise<boolean | void>, success: string, failure: string) {
    if (loginBusy) return;
    setLoginBusy(true);
    setLoginFeedback(undefined);
    try {
      const applied = await action();
      setLoginFeedback({ failed: applied === false, message: applied === false ? failure : success });
    } catch {
      setLoginFeedback({ failed: true, message: failure });
    } finally {
      setLoginBusy(false);
    }
  }

  // Bind Game Account form
  const [bindPlatform, setBindPlatform] = useState('STEAM_CN');
  const [bindUid, setBindUid] = useState('');
  const [bindNick, setBindNick] = useState('');
  const [bindBusy, setBindBusy] = useState(false);

  const session = useSyncExternalStore(subscribeSession, cloudSession, cloudSession);
  const owner = useSyncExternalStore(subscribeOwner, cloudOwner, cloudOwner);
  const [candidate, setCandidate] = useState<{ account: CloudAccount; session: number }>();
  const [cloudCheck, setCloudCheck] = useState<{ status: ProfileCloudStatus; session: number }>();
  const [cloudRetry, setCloudRetry] = useState(0);
  const [chosenChannel, setChosenChannel] = useState('');

  // Profile Edit state
  const [editDisplayName, setEditDisplayName] = useState('');
  const [editEmail, setEditEmail] = useState('');
  const [editBio, setEditBio] = useState('');
  const [editColor, setEditColor] = useState('#1bd96a');
  const [profBusy, setProfBusy] = useState(false);
  const [avatarBusy, setAvatarBusy] = useState(false);
  const avatarInputRef = useRef<HTMLInputElement>(null);

  // Password Change state
  const [curPwd, setCurPwd] = useState('');
  const [newPwd, setNewPwd] = useState('');
  const [pwdBusy, setPwdBusy] = useState(false);

  // Collection Create state
  const [colName, setColName] = useState('');
  const [colDesc, setColDesc] = useState('');
  const [colBusy, setColBusy] = useState(false);
  const [expandedColId, setExpandedColId] = useState<string | null>(null);

  useEffect(() => {
    if (user) {
      setEditDisplayName(user.displayName);
      setEditEmail(user.email || '');
      setEditBio(user.bio || '');
      setEditColor(user.avatarColor || '#1bd96a');
    }
  }, [user]);

  useEffect(() => {
    setCandidate(undefined);
    setCloudCheck(undefined);
    setChosenChannel('');
    if (!user || tab !== 'game-bindings') return;
    const controller = new AbortController();
    const account = isTauriRuntime()
      ? readNativeIdentity(controller.signal)
      : getWebCloudIdentity(controller.signal);
    void account.then(value => {
      if (controller.signal.aborted || session !== cloudSession()) return;
      const uid = value?.uid == null ? '' : String(value.uid);
      if (value && uid) setCandidate({ account: { ...value, uid }, session });
      setCloudCheck({ session, status: uid ? 'signed-in' : 'signed-out' });
    }).catch(error => {
      if (controller.signal.aborted || session !== cloudSession()) return;
      setCloudCheck({ session, status: cloudAccessIssue(error) ?? (error instanceof ProfileRateLimit ? 'limit' : 'network') });
    });
    return () => controller.abort();
  }, [tab, user?.id, session, cloudRetry]);

  const userId = user?.id;
  const loadingProjects = useRef(false);
  const loadProjects = useCallback(async () => {
    if (!userId || loadingProjects.current) return;
    loadingProjects.current = true;
    setMyProjects(previous => previous ?? undefined);
    try {
      const items = await fetchMyWorkshopProjects();
      setMyProjects(items);
    } catch {
      setMyProjects(null);
    } finally {
      loadingProjects.current = false;
    }
  }, [userId]);

  useEffect(() => {
    if (tab === 'projects') void loadProjects();
  }, [loadProjects, tab]);

  useEffect(() => {
    if (!user || tab !== 'collections') return;
    let active = true;
    fetchWorkshopMods('all', '')
      .then(res => { if (active) setAllCatalog(res.items || []); })
      .catch(() => {});
    return () => { active = false; };
  }, [tab, user]);

  const switchTab = (next: TabKey, showMatches = false) => {
    const nextParams = new URLSearchParams(searchParams);
    nextParams.set('tab', next);
    if (showMatches) nextParams.set('matches', 'all');
    else nextParams.delete('matches');
    setSearchParams(nextParams, { replace: true });
    setNotice('');
    setError('');
  };

  const activeGameCandidate = candidate?.session === session && candidate.account.uid === owner ? candidate.account : null;
  const matchingLibrary = !isTauriRuntime() && activeGameCandidate
    && String(webCloud.libraryAccount?.snapshot.playerId) === activeGameCandidate.uid ? webCloud.libraryAccount : null;
  const detectedChannel = bindingChannel(activeGameCandidate?.platform) ?? bindingChannel(matchingLibrary?.platform);
  const cloudChannel = detectedChannel ?? bindingChannel(chosenChannel);

  const handleBindSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError('');
    setNotice('');
    setBindBusy(true);
    try {
      await bindPlatformGameAccount({
        gameUid: bindUid.trim(),
        gameNick: bindNick.trim(),
        platform: bindPlatform,
      });
      setBindUid('');
      setBindNick('');
      setNotice(zh ? '游戏账号已绑定到当前星枢平台账号。' : 'Game account linked successfully.');
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err));
    } finally {
      setBindBusy(false);
    }
  };

  const handleOneClickCloudBind = async () => {
    if (!activeGameCandidate || !cloudChannel || session !== cloudSession()
        || activeGameCandidate.uid !== profileRequests.cloudOwner) return;
    setError('');
    setNotice('');
    setBindBusy(true);
    try {
      await bindVerifiedPlatformGameAccount({
        gameUid: activeGameCandidate.uid,
        gameNick: activeGameCandidate.nick || '',
        platform: cloudChannel.id,
      });
      setNotice(zh ? `已核验并绑定游戏 UID ${activeGameCandidate.uid}。` : `Verified & linked game UID ${activeGameCandidate.uid}.`);
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err));
    } finally {
      setBindBusy(false);
    }
  };

  const handleVerifyExistingBinding = async (binding: {
    gameUid: string;
    gameNick: string;
    platform: string;
    isPrimary: boolean;
  }) => {
    if (!activeGameCandidate || activeGameCandidate.uid !== binding.gameUid
        || session !== cloudSession() || activeGameCandidate.uid !== profileRequests.cloudOwner) return;
    setError('');
    setNotice('');
    setBindBusy(true);
    try {
      await bindVerifiedPlatformGameAccount({
        gameUid: binding.gameUid,
        gameNick: binding.gameNick || activeGameCandidate.nick || '',
        platform: binding.platform,
        setPrimary: binding.isPrimary,
      });
      setNotice(zh ? `已完成 UID ${binding.gameUid} 的游戏归属核验。` : `Verified game UID ${binding.gameUid}.`);
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err));
    } finally {
      setBindBusy(false);
    }
  };

  const handleProfileSave = async (e: React.FormEvent) => {
    e.preventDefault();
    setError('');
    setNotice('');
    setProfBusy(true);
    try {
      await updatePlatformProfile({
        displayName: editDisplayName.trim(),
        email: editEmail.trim(),
        bio: editBio.trim(),
        avatarColor: editColor,
      });
      setNotice(zh ? '星枢账号资料已更新。' : 'Profile updated.');
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err));
    } finally {
      setProfBusy(false);
    }
  };

  const handleAvatarSelected = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;
    setError('');
    setNotice('');
    setAvatarBusy(true);
    try {
      await uploadPlatformAvatar(file);
      setNotice(zh ? '自定义头像已上传并全端生效。' : 'Custom avatar uploaded.');
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err));
    } finally {
      setAvatarBusy(false);
    }
  };

  const handleAvatarReset = async () => {
    setError('');
    setNotice('');
    setAvatarBusy(true);
    try {
      await deletePlatformAvatar();
      setNotice(zh ? '已恢复默认字符头像。' : 'Reverted to default initial avatar.');
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err));
    } finally {
      setAvatarBusy(false);
    }
  };

  const handlePasswordSave = async (e: React.FormEvent) => {
    e.preventDefault();
    setError('');
    setNotice('');
    setPwdBusy(true);
    try {
      await changePlatformPassword(curPwd, newPwd);
      setCurPwd('');
      setNewPwd('');
      setNotice(zh ? '密码已修改。' : 'Password updated.');
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err));
    } finally {
      setPwdBusy(false);
    }
  };

  const handleCreateCollection = async (e: React.FormEvent) => {
    e.preventDefault();
    setError('');
    setNotice('');
    setColBusy(true);
    try {
      await createPlatformCollection({ name: colName.trim(), description: colDesc.trim() });
      setColName('');
      setColDesc('');
      setNotice(zh ? '已创建新收藏夹。' : 'Collection created.');
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err));
    } finally {
      setColBusy(false);
    }
  };

  const renderLanguageCard = () => (
    <section className="xp-card">
      <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap', gap: 14 }}>
        <div>
          <h2 style={{ display: 'flex', alignItems: 'center', gap: 8, margin: '0 0 4px', fontSize: 16 }}>
            <Globe size={16} color="var(--xp-accent)" />
            <span>{zh ? '界面语言 / Language' : 'Interface Language'}</span>
          </h2>
          <p className="xp-modal-sub" style={{ margin: 0 }}>
            {zh
              ? '切换星枢工坊的显示语言；首页中央游戏官方标志（星引擎 PARTY / ASTRAL PARTY）也会随语言自动切换。'
              : 'Switch workshop language. The official game logo on the home hero updates automatically with your locale.'}
          </p>
        </div>
        <div style={{ display: 'inline-flex', gap: 8 }}>
          <button
            type="button"
            className={zh ? 'xp-btn-primary' : 'xp-btn-secondary'}
            onClick={() => {
              setLocale('zh-CN');
              setNotice('界面语言已切换为简体中文。');
            }}
          >
            简体中文
          </button>
          <button
            type="button"
            className={!zh ? 'xp-btn-primary' : 'xp-btn-secondary'}
            onClick={() => {
              setLocale('en-US');
              setNotice('Interface language switched to English.');
            }}
          >
            English
          </button>
        </div>
      </div>
    </section>
  );

  if (!platform.loaded && !user) {
    return (
      <div className={`xp-scope${isTauriRuntime() ? ' is-desktop' : ''}`}>
        <div className="xp-acc-wrap">
          <div role="status" className="pp-section pp-empty">
            {zh ? '正在读取平台账号…' : 'Loading platform account…'}
          </div>
        </div>
      </div>
    );
  }
  if (!user || !platform.token) {
    return (
      <div className={`xp-scope ${isTauriRuntime() ? 'is-desktop' : ''}`}>
        <div className="xp-acc-wrap" style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
          <ProfileLoginGate onLogin={() => openPlatformAuthModal('login')}
            recovery={platform.recoveryPending ? {
              retry: refreshPlatformAccount, retryAt: profileBindingRetryAt(), signOut: logoutPlatformAccount,
            } : undefined}
            onRegister={() => openPlatformAuthModal('register')} />

          {renderLanguageCard()}
        </div>
      </div>
    );
  }

  const primaryBinding = gameBindings.find((b) => b.isPrimary) || gameBindings[0];
  const byIdMap = new Map(allCatalog.map((m) => [m.id, m]));
  const authorKey = String(user.uid > 0 ? user.uid : user.username);

  return (
    <div className={`xp-scope ${isTauriRuntime() ? 'is-desktop' : ''}`}>
      <div className="xp-acc-wrap">
        <header className="xp-acc-banner">
          <div className="xp-acc-identity">
            <button
              type="button"
              className="xp-avatar-btn"
              title={zh ? '点击上传自定义头像（PNG/JPG/WebP ≤ 2MB）' : 'Upload custom avatar'}
              disabled={avatarBusy}
              onClick={() => avatarInputRef.current?.click()}
            >
              <PlatformUserAvatar
                name={user.displayName || user.username}
                avatarUrl={user.avatarUrl}
                avatarColor={user.avatarColor}
                size={60}
                fontSize={23}
                className="xp-avatar"
              />
              <span className="xp-avatar-cam" aria-hidden="true">
                <Camera size={12} />
              </span>
            </button>
            <input
              ref={avatarInputRef}
              type="file"
              accept="image/png,image/jpeg,image/webp"
              style={{ display: 'none' }}
              onChange={(e) => void handleAvatarSelected(e)}
            />
            <div>
              <h1>{user.displayName}</h1>
              <div className="xp-acc-handle">
                <span>@{user.username}</span>
                {user.uid > 0 && <span className="xp-pill is-uid">UID #{user.uid}</span>}
                {primaryBinding && (
                  <span className="xp-pill is-accent">
                    <Gamepad2 size={12} />
                    {zh ? '主账号' : 'Primary'} · {primaryBinding.platformLabel} · UID {primaryBinding.gameUid}
                  </span>
                )}
                {user.email && <span className="xp-pill">{user.email}</span>}
              </div>
              {tab === 'profile' && user.bio?.trim() && <p className="xp-acc-bio">{user.bio}</p>}
            </div>
          </div>

          <div className="xp-acc-actions">
            <Link to={`/author/${encodeURIComponent(authorKey)}`} className="xp-btn-secondary">
              <ExternalLink size={14} />
              <span>{zh ? '创作者主页' : 'Creator Page'}</span>
            </Link>
            <button type="button" className="xp-btn-primary" onClick={openCreateProjectModal}>
              <Plus size={15} />
              <span>{zh ? '新建项目' : 'Create Project'}</span>
            </button>
            <button type="button" className="xp-btn-secondary" onClick={() => switchTab('game-bindings')}>
              <Link2 size={14} />
              <span>{zh ? '绑定游戏账号' : 'Link Game Account'}</span>
            </button>
            <button type="button" className="xp-btn-danger" onClick={() => void logoutPlatformAccount()}>
              <LogOut size={14} />
              <span>{zh ? '退出登录' : 'Sign Out'}</span>
            </button>
          </div>
        </header>

        <nav className="xp-acc-tabs" aria-label={zh ? '平台账号分区' : 'Account Sections'}>
          {(
            [
              { id: 'profile', Icon: UserRound, labelZh: '个人主页', labelEn: 'Profile' },
              {
                id: 'game-bindings',
                Icon: Gamepad2,
                labelZh: `绑定游戏账号 (${gameBindings.length})`,
                labelEn: `Game Accounts (${gameBindings.length})`,
              },
              {
                id: 'projects',
                Icon: FolderKanban,
                labelZh: myProjects ? `我的项目 (${myProjects.length})` : '我的项目',
                labelEn: myProjects ? `Projects (${myProjects.length})` : 'Projects',
              },
              {
                id: 'collections',
                Icon: Bookmark,
                labelZh: `收藏与关注 (${follows.length + bookmarks.length})`,
                labelEn: `Collections (${follows.length + bookmarks.length})`,
              },
              { id: 'settings', Icon: Settings, labelZh: '账号设置', labelEn: 'Settings' },
            ] as const
          ).map(({ id, Icon, labelZh, labelEn }) => (
            <button
              key={id}
              type="button"
              aria-current={tab === id ? 'page' : undefined}
              className={`xp-acc-tab ${tab === id ? 'is-active' : ''}`}
              onClick={() => switchTab(id)}
            >
              <Icon size={15} />
              <span>{zh ? labelZh : labelEn}</span>
            </button>
          ))}
        </nav>

        {error && <div className="xp-alert-err">{error}</div>}
        {notice && <div className="xp-alert-ok">{notice}</div>}

        {tab === 'profile' && (
          <React.Suspense fallback={<div role="status">{zh ? '正在加载主页…' : 'Loading profile…'}</div>}>
            <PlayerProfile
              key={user.id}
              owner={user.id}
              displayName={user.displayName || user.username}
              bindings={gameBindings}
              selected={selection?.owner === user.id ? selection.id : undefined}
              select={id => setSelection({ owner: user.id, id })}
              initiallyExpanded={openMatches}
              manage={() => switchTab('game-bindings')}
            />
          </React.Suspense>
        )}

        {tab === 'game-bindings' && (
          <div className="xp-bind-layout">
            <GameCloudAccess isZh={zh} status={cloudCheck?.session === session ? cloudCheck.status : 'checking'}
              recheck={() => setCloudRetry(n => n + 1)} />
            <section className="xp-card">
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 10, flexWrap: 'wrap' }}>
                <div>
                  <h2>{zh ? '已绑定的《吉星派对》账号' : 'Linked Game Accounts'}</h2>
                  <p className="xp-modal-sub">
                    {zh
                      ? '支持关联 Steam 国服/国际服、TapTap、B站与 WeGame 账号，全端自动同步'
                      : 'Connect your Steam CN/Global, TapTap, Bilibili, or WeGame UIDs'}
                  </p>
                </div>
                {activeGameCandidate && <div style={{ display: 'flex', flexWrap: 'wrap', gap: 8, alignItems: 'center' }}>
                  {!detectedChannel && <select className="xp-input" value={chosenChannel}
                    aria-label={zh ? '当前游戏账号渠道' : 'Active game channel'}
                    disabled={bindBusy} onChange={event => setChosenChannel(event.target.value)}>
                    <option value="">{zh ? '请选择当前账号的游戏渠道' : 'Select the game channel'}</option>
                    {GAME_BIND_PLATFORMS.map(p => <option key={p.id} value={p.id}>{zh ? p.labelZh : p.labelEn}</option>)}
                  </select>}
                  <button
                    type="button"
                    className="xp-btn-primary"
                    disabled={bindBusy || !cloudChannel}
                    onClick={() => void handleOneClickCloudBind()}
                  >
                    <CheckCircle2 size={14} />
                    <span>
                      {zh
                        ? `一键绑定当前 UID ${activeGameCandidate.uid}`
                        : `Link Active UID ${activeGameCandidate.uid}`}
                      {detectedChannel && ' · ' + (zh ? detectedChannel.labelZh : detectedChannel.labelEn)}
                    </span>
                  </button>
                </div>}
              </div>

              <div className="xp-bind-list">
                {gameBindings.length === 0 ? (
                  <p style={{ fontSize: 13, color: 'var(--xp-text-muted)', margin: '12px 0 0' }}>
                    {zh ? '尚未绑定游戏账号，可在右侧表单输入 UID 添加。' : 'No game accounts linked yet.'}
                  </p>
                ) : (
                  gameBindings.map((b) => (
                    <div key={b.id} className="xp-binding-row">
                      <div className="xp-binding-main">
                        <strong>
                          <RichGameName text={b.gameNick} fallback={`UID ${b.gameUid}`} />
                          <span className="xp-pill">{b.platformLabel}</span>
                          {b.isPrimary && (
                            <span className="xp-pill is-accent">
                              <Star size={11} />
                              {zh ? '主账号' : 'Primary'}
                            </span>
                          )}
                          {b.verified ? (
                            <span className="xp-pill is-accent">
                              <ShieldCheck size={11} />
                              {zh ? '已核验' : 'Verified'}
                            </span>
                          ) : <span className="xp-pill">{zh ? '未核验' : 'Unverified'}</span>}
                        </strong>
                        <small>UID {b.gameUid}</small>
                      </div>
                      <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                        {!b.verified && activeGameCandidate?.uid === b.gameUid && (
                          <button
                            type="button"
                            className="xp-btn-primary"
                            disabled={bindBusy}
                            onClick={() => void handleVerifyExistingBinding(b)}
                          >
                            <ShieldCheck size={13} />
                            <span>{zh ? '核验绑定' : 'Verify'}</span>
                          </button>
                        )}
                        <button
                          type="button"
                          className="xp-btn-secondary"
                          onClick={() => {
                            setSelection({ owner: user.id, id: b.id });
                            switchTab('profile', true);
                          }}
                        >
                          <ChartNoAxesCombined size={13} />
                          {zh ? '查看战绩' : 'View matches'}
                        </button>
                        {!b.isPrimary && (
                          <button
                            type="button"
                            className="xp-btn-secondary"
                            onClick={() => void setPrimaryPlatformGameBinding(b.id)
                              .then(() => setSelection(undefined))
                              .catch(e => setError(e instanceof Error ? e.message : String(e)))}
                          >
                            {zh ? '设为主账号' : 'Set Primary'}
                          </button>
                        )}
                        <button
                          type="button"
                          className="xp-btn-danger"
                          onClick={() => void unbindPlatformGameAccount(b.id)
                            .catch(e => setError(e instanceof Error ? e.message : String(e)))}
                        >
                          <Trash2 size={13} />
                          <span>{zh ? '解绑' : 'Unlink'}</span>
                        </button>
                      </div>
                      {eligibleForQq(b) && <QqBotAccessPanel binding={b} isZh={zh}
                        key={JSON.stringify([b.id, b.gameUid, b.platform])}
                        botAccount={activeGameCandidate?.uid === b.gameUid && (detectedChannel
                          ? detectedChannel.id === bindingChannel(b.platform)?.id
                          : (!activeGameCandidate.platform || activeGameCandidate.platform === 'PHONE_CN'))
                          ? activeGameCandidate : null} />}
                    </div>
                  ))
                )}
              </div>
            </section>

            <section className="xp-card">
              <h2>{zh ? '添加绑定游戏账号' : 'Add Game Binding'}</h2>
              <p className="xp-modal-sub">
                {zh ? '输入游戏内数字 UID 后，将自动尝试匹配玩家昵称' : 'Enter numeric UID and game channel'}
              </p>

              <form className="xp-form" style={{ marginTop: 14 }} onSubmit={(e) => void handleBindSubmit(e)}>
                <div className="xp-field">
                  <label htmlFor="xp-bind-plat">{zh ? '游戏渠道 *' : 'Platform *'}</label>
                  <select
                    id="xp-bind-plat"
                    value={bindPlatform}
                    onChange={(e) => setBindPlatform(e.target.value)}
                  >
                    {GAME_BIND_PLATFORMS.map((p) => (
                      <option key={p.id} value={p.id}>
                        {zh ? p.labelZh : p.labelEn}
                      </option>
                    ))}
                  </select>
                </div>

                <div className="xp-field">
                  <label htmlFor="xp-bind-uid">{zh ? '游戏数字 UID *' : 'Game UID *'}</label>
                  <input
                    id="xp-bind-uid"
                    type="text"
                    required
                    pattern="\d{4,20}"
                    value={bindUid}
                    onChange={(e) => setBindUid(e.target.value)}
                    placeholder="10086421"
                  />
                </div>

                <div className="xp-field">
                  <label htmlFor="xp-bind-nick">{zh ? '备注昵称 (可选)' : 'Nickname (optional)'}</label>
                  <input
                    id="xp-bind-nick"
                    type="text"
                    maxLength={40}
                    value={bindNick}
                    onChange={(e) => setBindNick(e.target.value)}
                    placeholder={zh ? '留空自动从星枢公共服务识别' : 'Leave blank to auto-detect'}
                  />
                </div>

                <button type="submit" className="xp-btn-primary" disabled={bindBusy}>
                  <Link2 size={14} />
                  <span>{bindBusy ? (zh ? '绑定中…' : 'Linking…') : zh ? '绑定此游戏账号' : 'Link Account'}</span>
                </button>
              </form>
            </section>
          </div>
        )}

        {tab === 'projects' && (() => {
          const ownProjects = (myProjects || []).filter(
            (p) => !p.isSeed && (!user || !p.ownerUserId || p.ownerUserId === user.id),
          );
          const managedProjects = (myProjects || []).filter(
            (p) => p.isSeed || (user && p.ownerUserId && p.ownerUserId !== user.id),
          );
          const renderProjectRow = (p: WorkshopModItem) => (
            <div key={p.id} className="xp-binding-row">
              <div className="xp-binding-main" style={{ display: 'flex', alignItems: 'center', gap: 12 }}>
                {p.previewUrl && (
                  <img
                    src={workshopAssetUrl(p.previewUrl)}
                    alt=""
                    style={{ width: 40, height: 40, borderRadius: 9, objectFit: 'cover', border: '1px solid var(--xp-border)', flexShrink: 0 }}
                  />
                )}
                <div style={{ minWidth: 0 }}>
                  <strong>
                    <Link to={`/mod/${encodeURIComponent(p.slug || p.id)}`} style={{ color: 'inherit', textDecoration: 'none' }}>
                      {p.name}
                    </Link>
                    <span className="xp-pill">{p.categoryLabel}</span>
                    {p.isSeed && (
                      <span className="xp-pill is-accent">{zh ? '官方内置' : 'Official'}</span>
                    )}
                    <span className="xp-pill is-accent">{p.status === 'approved' ? (zh ? '已上架' : 'Published') : zh ? '草稿' : 'Draft'}</span>
                    <span className="xp-pill">{p.visibility === 'private' ? (zh ? '私有' : 'Private') : p.visibility === 'unlisted' ? (zh ? '未列出' : 'Unlisted') : zh ? '公开' : 'Public'}</span>
                  </strong>
                  <small>
                    /{p.slug || p.id} · v{p.version || '1.0.0'} · {formatModBytes(p.sizeBytes)}
                    {(p.galleryCount ?? 0) > 0 ? ` · ${p.galleryCount} ${zh ? '张展示图' : 'images'}` : ''}
                  </small>
                </div>
              </div>
              <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                <Link to={`/mod/${encodeURIComponent(p.slug || p.id)}`} className="xp-btn-secondary">
                  {zh ? '打开详情页' : 'Open Page'}
                </Link>
                <Link to={`/mod/${encodeURIComponent(p.slug || p.id)}?tab=settings`} className="xp-btn-primary" style={{ minHeight: 34, padding: '0 12px', fontSize: 12.5 }}>
                  <Pencil size={13} />
                  <span>{zh ? '修改项目' : 'Edit Project'}</span>
                </Link>
                {!p.isSeed && (!user || !p.ownerUserId || p.ownerUserId === user.id) && (
                  <button
                    type="button"
                    className="xp-btn-danger"
                    onClick={() => {
                      if (!window.confirm(zh ? `确定删除项目「${p.name}」吗？此操作不可撤销。` : `Delete "${p.name}"?`)) {
                        return;
                      }
                      void deleteWorkshopProject(p.id)
                        .then(() => {
                          setNotice(zh ? `已删除项目「${p.name}」` : `Deleted ${p.name}`);
                          return loadProjects();
                        })
                        .catch((err) => setError(err instanceof Error ? err.message : String(err)));
                    }}
                  >
                    <Trash2 size={13} />
                    <span>{zh ? '删除' : 'Delete'}</span>
                  </button>
                )}
              </div>
            </div>
          );

          return (
          <section className="xp-card">
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 12, marginBottom: 14 }}>
              <div>
                <h2>{zh ? '我创建的工坊项目' : 'My Workshop Projects'}</h2>
                <p className="xp-modal-sub">{zh ? '点击任意项目可进入专属详情页并继续上传版本' : 'Open any project to manage versions'}</p>
              </div>
              <button type="button" className="xp-btn-primary" onClick={openCreateProjectModal}>
                <Plus size={14} />
                <span>{zh ? '新建项目' : 'New Project'}</span>
              </button>
            </div>

            {myProjects === null ? <button type="button" className="xp-btn-secondary" onClick={loadProjects}>
              {zh ? '项目读取失败，点击重试' : 'Failed to load projects. Retry'}
            </button> : !myProjects ? <p role="status">{zh ? '正在读取项目…' : 'Loading projects…'}</p> : myProjects.length === 0 ? (
              <p style={{ fontSize: 13.5, color: 'var(--xp-text-muted)' }}>
                {zh ? '还没有创建项目，点击右上角「新建项目」即可发布你的第一款 Mod！' : 'No projects yet.'}
              </p>
            ) : (
              <div style={{ display: 'flex', flexDirection: 'column', gap: 18 }}>
                <div>
                  <h3 style={{ fontSize: 14, margin: '0 0 10px', color: 'var(--xp-text-primary)' }}>
                    {zh ? `我发布的项目 (${ownProjects.length})` : `Created by Me (${ownProjects.length})`}
                  </h3>
                  {ownProjects.length === 0 ? (
                    <p style={{ fontSize: 13, color: 'var(--xp-text-muted)', margin: 0 }}>
                      {zh ? '暂无个人投稿项目，点击右上角「新建项目」即可发布。' : 'No personal projects yet.'}
                    </p>
                  ) : (
                    <div className="xp-bind-list">{ownProjects.map(renderProjectRow)}</div>
                  )}
                </div>

                {managedProjects.length > 0 && (
                  <div style={{ paddingTop: 14, borderTop: '1px solid var(--xp-border)' }}>
                    <h3 style={{ fontSize: 14, margin: '0 0 6px', color: 'var(--xp-text-primary)' }}>
                      {zh ? `我能管理的官方 / 协管项目 (${managedProjects.length})` : `Managed / Built-in Projects (${managedProjects.length})`}
                    </h3>
                    <p style={{ fontSize: 12.5, color: 'var(--xp-text-muted)', margin: '0 0 10px' }}>
                      {zh ? '仅管理员可见的内置或协管条目，已屏蔽快速删除按钮以防误操作。' : 'Built-in or admin-managed entries; quick delete is hidden here to prevent accidental removal.'}
                    </p>
                    <div className="xp-bind-list">{managedProjects.map(renderProjectRow)}</div>
                  </div>
                )}
              </div>
            )}
          </section>
          );
        })()}

        {tab === 'collections' && (
          <div className="xp-bind-layout">
            <section className="xp-card">
              <h2>{zh ? '关注的模组 & 收藏夹' : 'Follows & Collections'}</h2>
              <p className="xp-modal-sub">
                {zh ? `共关注 ${follows.length} 项、书签收藏 ${bookmarks.length} 项` : `${follows.length} followed · ${bookmarks.length} bookmarked`}
              </p>

              <div className="xp-bind-list">
                {Array.from(new Set([...follows, ...bookmarks])).map((mid) => {
                  const mod = byIdMap.get(mid);
                  return (
                    <div key={mid} className="xp-binding-row">
                      <div className="xp-binding-main">
                        <strong>
                          <span>{mod?.name || mid}</span>
                          {follows.includes(mid) && <span className="xp-pill is-accent">{zh ? '已关注' : 'Following'}</span>}
                          {bookmarks.includes(mid) && <span className="xp-pill">{zh ? '已收藏' : 'Bookmarked'}</span>}
                        </strong>
                        <small>{mod?.description || mid}</small>
                      </div>
                      <Link to={`/mod/${encodeURIComponent(mod?.slug || mid)}`} className="xp-btn-secondary">
                        {zh ? '查看' : 'View'}
                      </Link>
                    </div>
                  );
                })}

                {collections.map((col) => {
                  const isOpen = expandedColId === col.id;
                  return (
                    <div key={col.id} style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
                      <div className="xp-binding-row">
                        <div
                          className="xp-binding-main"
                          role="button"
                          tabIndex={0}
                          onClick={() => setExpandedColId((prev) => (prev === col.id ? null : col.id))}
                          onKeyDown={(e) => {
                            if (e.key === 'Enter' || e.key === ' ') {
                              e.preventDefault();
                              setExpandedColId((prev) => (prev === col.id ? null : col.id));
                            }
                          }}
                          style={{ cursor: 'pointer' }}
                        >
                          <strong style={{ display: 'flex', alignItems: 'center', gap: 6, flexWrap: 'wrap' }}>
                            {isOpen ? <ChevronDown size={15} /> : <ChevronRight size={15} />}
                            <span>{col.name}</span>
                            <span className="xp-pill">{col.modIds.length} {zh ? '项模组' : 'mods'}</span>
                          </strong>
                          <small>{col.description || (zh ? '点击展开查看收藏夹内的模组' : 'Click to expand mods in this collection')}</small>
                        </div>
                        <div style={{ display: 'flex', gap: 8 }}>
                          <button
                            type="button"
                            className="xp-btn-secondary"
                            onClick={() => setExpandedColId((prev) => (prev === col.id ? null : col.id))}
                          >
                            {isOpen ? (zh ? '收起' : 'Hide') : (zh ? '展开' : 'Open')}
                          </button>
                          <button
                            type="button"
                            className="xp-btn-danger"
                            onClick={() => void deletePlatformCollection(col.id)}
                          >
                            <Trash2 size={13} />
                            <span>{zh ? '删除' : 'Delete'}</span>
                          </button>
                        </div>
                      </div>
                      {isOpen && (
                        <div style={{ marginLeft: 18, paddingLeft: 12, borderLeft: '2px solid var(--xp-border)', display: 'flex', flexDirection: 'column', gap: 8 }}>
                          {col.modIds.length === 0 ? (
                            <p style={{ margin: '4px 0', fontSize: 12.5, color: 'var(--xp-text-muted)' }}>
                              {zh ? '收藏夹暂时是空的，可在任意模组详情页点击收藏按钮加入。' : 'No mods in this collection yet.'}
                            </p>
                          ) : (
                            col.modIds.map((mid) => {
                              const mod = byIdMap.get(mid);
                              return (
                                <div key={`${col.id}-${mid}`} className="xp-binding-row" style={{ padding: '8px 12px' }}>
                                  <div className="xp-binding-main">
                                    <strong>
                                      <Link to={`/mod/${encodeURIComponent(mod?.slug || mid)}`} style={{ color: 'inherit', textDecoration: 'none' }}>
                                        {mod?.name || mid}
                                      </Link>
                                    </strong>
                                    {mod?.description && <small>{mod.description}</small>}
                                  </div>
                                  <div style={{ display: 'flex', gap: 6 }}>
                                    <Link to={`/mod/${encodeURIComponent(mod?.slug || mid)}`} className="xp-btn-secondary" style={{ minHeight: 30, padding: '0 10px', fontSize: 12 }}>
                                      {zh ? '查看' : 'View'}
                                    </Link>
                                    <button
                                      type="button"
                                      className="xp-btn-danger"
                                      style={{ minHeight: 30, padding: '0 10px', fontSize: 12 }}
                                      onClick={() => void updatePlatformCollectionMod(col.id, mid, 'remove')}
                                      title={zh ? '从此收藏夹移出' : 'Remove from collection'}
                                    >
                                      <X size={13} />
                                      <span>{zh ? '移出' : 'Remove'}</span>
                                    </button>
                                  </div>
                                </div>
                              );
                            })
                          )}
                        </div>
                      )}
                    </div>
                  );
                })}
              </div>
            </section>

            <section className="xp-card">
              <h2>{zh ? '新建收藏夹' : 'Create Collection'}</h2>
              <form className="xp-form" style={{ marginTop: 14 }} onSubmit={(e) => void handleCreateCollection(e)}>
                <div className="xp-field">
                  <label htmlFor="xp-col-name">{zh ? '收藏夹名称 *' : 'Name *'}</label>
                  <input
                    id="xp-col-name"
                    type="text"
                    required
                    value={colName}
                    onChange={(e) => setColName(e.target.value)}
                    placeholder={zh ? '例如：开黑必备优化合集' : 'Collection name'}
                  />
                </div>
                <div className="xp-field">
                  <label htmlFor="xp-col-desc">{zh ? '简介 (可选)' : 'Description'}</label>
                  <textarea
                    id="xp-col-desc"
                    rows={2}
                    value={colDesc}
                    onChange={(e) => setColDesc(e.target.value)}
                  />
                </div>
                <button type="submit" className="xp-btn-primary" disabled={colBusy}>
                  <Plus size={14} />
                  <span>{colBusy ? (zh ? '创建中…' : 'Creating…') : zh ? '创建收藏夹' : 'Create'}</span>
                </button>
              </form>
            </section>
          </div>
        )}

        {tab === 'settings' && (
          <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
            <section className="xp-card xp-login-settings">
              <h2>{zh ? '平台账号登录' : 'Platform sign-in'}</h2>
              <RememberLoginChoice checked={platform.rememberLogin} disabled={loginBusy}
                onChange={remember => void changeSignIn(
                  () => setRememberLogin(remember),
                  remember ? (zh ? '已保存当前账号的登录状态。' : 'Sign-in saved for this account.')
                    : (zh ? '已移除当前账号在本机保存的登录，本次登录仍可使用。' : 'Saved sign-in removed. Your current session stays active.'),
                  zh ? '未能更新登录设置，请重试。' : 'Could not change your sign-in preference. Please try again.',
                )} />
              <small className="xp-help-text">{zh
                ? '取消勾选只会移除此账号在本机保存的登录，不影响其他账号。'
                : 'Unchecking removes this saved sign-in only. Other accounts on this device are unaffected.'}</small>
              {platform.persistenceIssue && <div className="xp-alert-err" role="alert">
                {loginFeedback?.failed && loginFeedback.message + ' '}
                {loginStorageMessage(platform.persistenceIssue, zh)}
                {platform.persistenceIssue !== 'read' && <div className="xp-storage-actions">
                  <button type="button" className="xp-btn-secondary" disabled={loginBusy}
                    onClick={() => void changeSignIn(retryPlatformLoginPersistence,
                      zh ? '登录设置已更新。' : 'Sign-in preferences updated.',
                      zh ? '重试失败，请检查存储权限。' : 'Retry failed. Check storage permissions.')}>
                    {zh ? '重试' : 'Retry'}
                  </button>
                </div>}
              </div>}
              {loginBusy ? <span role="status">{zh ? '正在更新登录状态…' : 'Updating sign-in…'}</span>
                : !platform.persistenceIssue && loginFeedback && <div className={loginFeedback.failed ? 'xp-alert-err' : 'xp-alert-ok'}
                    role={loginFeedback.failed ? 'alert' : 'status'}>{loginFeedback.message}</div>}
              {savedAccounts.some(acc => acc.user.id !== user.id) && (
                <div style={{ marginTop: 20, paddingTop: 16, borderTop: '1px solid var(--xp-border)' }}>
                  <h3 style={{ fontSize: 14, marginBottom: 8 }}>{zh ? '本机已保存的账号' : 'Saved accounts on this device'}</h3>
                  <div className="xp-bind-list">
                    {savedAccounts.map((acc) => (
                      <div key={acc.user.id} className="xp-binding-row">
                        <div style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
                          <div className="xp-avatar is-sm" style={{ background: acc.user.avatarColor }}>
                            {(acc.user.displayName || acc.user.username).slice(0, 1).toUpperCase()}
                          </div>
                          <div>
                            <strong style={{ fontSize: 13 }}>{acc.user.displayName}</strong>
                            <small style={{ display: 'block', fontSize: 11.5, color: 'var(--xp-text-muted)' }}>
                              @{acc.user.username}
                            </small>
                          </div>
                        </div>
                        {acc.user.id === user.id ? (
                          <span className="xp-pill is-accent">{zh ? '当前' : 'Active'}</span>
                        ) : (
                          <div className="xp-saved-actions">
                            <button type="button" className="xp-btn-secondary" disabled={loginBusy}
                              onClick={() => void changeSignIn(() => switchSavedPlatformAccount(acc.user.id),
                                zh ? '已切换账号。' : 'Account switched.',
                                zh ? '切换失败，请重新登录该账号。' : 'Could not switch accounts. Please sign in again.')}>
                              {zh ? '切换' : 'Switch'}
                            </button>
                            <button type="button" className="xp-btn-secondary" disabled={loginBusy}
                              aria-label={zh ? '忘记本机保存的登录 @' + acc.user.username : 'Forget saved sign-in for @' + acc.user.username}
                              onClick={() => void changeSignIn(() => removeSavedPlatformAccount(acc.user.id),
                                zh ? '已忘记此账号在本机保存的登录。' : 'Saved sign-in removed from this device.',
                                zh ? '未能忘记此账号，请重试。' : 'Could not remove this saved sign-in. Please try again.')}>
                              {zh ? '忘记' : 'Forget'}
                            </button>
                          </div>
                        )}
                      </div>
                    ))}
                  </div>
                </div>
              )}
            </section>
            {renderLanguageCard()}
            <div className="xp-bind-layout">
            <section className="xp-card">
              <h2>{zh ? '自定义头像与基本资料' : 'Custom Avatar & Profile'}</h2>
              <div className="xp-avatar-upload-box">
                <PlatformUserAvatar
                  name={user.displayName || user.username}
                  avatarUrl={user.avatarUrl}
                  avatarColor={user.avatarColor}
                  size={56}
                  fontSize={22}
                />
                <div className="xp-avatar-upload-meta">
                  <div style={{ display: 'flex', flexWrap: 'wrap', gap: 8 }}>
                    <button
                      type="button"
                      className="xp-btn-secondary"
                      disabled={avatarBusy}
                      onClick={() => avatarInputRef.current?.click()}
                    >
                      <Upload size={14} />
                      <span>{avatarBusy ? (zh ? '上传中…' : 'Uploading…') : zh ? '上传自定义头像' : 'Upload Avatar'}</span>
                    </button>
                    {user.avatarUrl && (
                      <button
                        type="button"
                        className="xp-btn-secondary"
                        disabled={avatarBusy}
                        onClick={() => void handleAvatarReset()}
                      >
                        <RotateCcw size={14} />
                        <span>{zh ? '恢复默认' : 'Reset'}</span>
                      </button>
                    )}
                  </div>
                  <small>{zh ? '支持 PNG / JPG / WebP，最大 2 MB；全端同步展示在个人名片、顶栏与创作者主页。' : 'PNG, JPG, or WebP up to 2 MB.'}</small>
                </div>
              </div>
              <form className="xp-form" style={{ marginTop: 14 }} onSubmit={(e) => void handleProfileSave(e)}>
                <div className="xp-field">
                  <label htmlFor="xp-set-display">{zh ? '显示昵称' : 'Display Name'}</label>
                  <input
                    id="xp-set-display"
                    type="text"
                    required
                    value={editDisplayName}
                    onChange={(e) => setEditDisplayName(e.target.value)}
                  />
                </div>
                <div className="xp-field">
                  <label htmlFor="xp-set-email">{zh ? '邮箱' : 'Email'}</label>
                  <input
                    id="xp-set-email"
                    type="email"
                    value={editEmail}
                    onChange={(e) => setEditEmail(e.target.value)}
                  />
                </div>
                <div className="xp-field">
                  <label htmlFor="xp-set-bio">{zh ? '个人简介' : 'Bio'}</label>
                  <textarea
                    id="xp-set-bio"
                    rows={3}
                    value={editBio}
                    onChange={(e) => setEditBio(e.target.value)}
                  />
                </div>
                <div className="xp-field">
                  <span className="xp-field-label">{zh ? '头像色板' : 'Avatar Color'}</span>
                  <div className="xp-swatches">
                    {PLATFORM_AVATAR_SWATCHES.map((hex) => (
                      <button
                        key={hex}
                        type="button"
                        className={`xp-swatch-btn ${editColor === hex ? 'is-active' : ''}`}
                        style={{ background: hex }}
                        onClick={() => setEditColor(hex)}
                        aria-label={hex}
                      />
                    ))}
                  </div>
                </div>
                <button type="submit" className="xp-btn-primary" disabled={profBusy}>
                  {profBusy ? (zh ? '保存中…' : 'Saving…') : zh ? '保存资料' : 'Save Profile'}
                </button>
              </form>
            </section>

            <section className="xp-card">
              <h2>{zh ? '修改密码' : 'Change Password'}</h2>
              <form className="xp-form" style={{ marginTop: 14 }} onSubmit={(e) => void handlePasswordSave(e)}>
                <div className="xp-field">
                  <label htmlFor="xp-cur-pwd">{zh ? '当前密码' : 'Current Password'}</label>
                  <input
                    id="xp-cur-pwd"
                    type="password"
                    required
                    value={curPwd}
                    onChange={(e) => setCurPwd(e.target.value)}
                  />
                </div>
                <div className="xp-field">
                  <label htmlFor="xp-new-pwd">{zh ? '新密码 (≥8位)' : 'New Password'}</label>
                  <input
                    id="xp-new-pwd"
                    type="password"
                    required
                    minLength={8}
                    value={newPwd}
                    onChange={(e) => setNewPwd(e.target.value)}
                  />
                </div>
                <button type="submit" className="xp-btn-secondary" disabled={pwdBusy}>
                  {pwdBusy ? (zh ? '更新中…' : 'Updating…') : zh ? '更新密码' : 'Change Password'}
                </button>
              </form>
            </section>
            </div>
          </div>
        )}
      </div>
    </div>
  );
};
