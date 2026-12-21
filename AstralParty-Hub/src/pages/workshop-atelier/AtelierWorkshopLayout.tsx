import React, { createContext, useContext, useEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import {
  ArrowLeft,
  ArrowRightLeft,
  BarChart3,
  Blocks,
  Bookmark,
  BookOpen,
  Bot,
  Check,
  ChevronDown,
  Clock3,
  Compass,
  Copy,
  Download,
  ExternalLink,
  FolderKanban,
  FolderPlus,
  Gamepad2,
  History,
  Layers,
  LayoutDashboard,
  LogOut,
  Mail,
  MessageCircle,
  Moon,
  PackagePlus,
  Paintbrush,
  Plus,
  RotateCw,
  Settings,
  ShieldCheck,
  Sparkles,
  Sun,
  TrendingUp,
  UserRound,
  X,
} from 'lucide-react';
import { Link, NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom';
import { PlatformGlobalModals } from '../../components/platform/PlatformGlobalModals';
import { PlatformUserAvatar } from '../../components/platform/PlatformUserAvatar';
import { useTranslation } from '../../i18n';
import {
  isPlatformAdmin,
  logoutPlatformAccount,
  openCreateProjectModal,
  openPlatformAuthModal,
  switchSavedPlatformAccount,
  usePlatformAccount,
} from '../../shared/platformAccountClient';
import { PROJECT_SOURCE } from '../../shared/projectSource';
import { assetUrl } from '../../shared/runtime';
import { AtelierFxCanvas, type AtelierThemeMode } from './AtelierFxCanvas';
import '../workshop-web/modrinth.css';
import './atelier.css';

const LAUNCHER_RUNTIME_CDN_BASE =
  'https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/assets/launcher-runtime';
const FALLBACK_DESKTOP_TAG = 'v0.2.18';
const FALLBACK_ANDROID_TAG = 'v0.2.19';
const FALLBACK_ANDROID_CORE = {
  runtimeVersion: '1.0.0-android-preview8.88',
  gameVersion: '3.3.0',
  resourceVersion: '232',
  candidateUrl: `${LAUNCHER_RUNTIME_CDN_BASE}/android-preview8.88/candidate.__data`,
};
const SAFE_RELEASE_TAG_RE = /^v[0-9]+\.[0-9]+\.[0-9]+(?:[-.][0-9A-Za-z]+)*$/;
const DESKTOP_GITHUB_RELEASES_URL =
  'https://github.com/Breezecaresses/AstralParty-XingShu/releases';
const ANDROID_GITHUB_RELEASES_URL =
  'https://github.com/Breezecaresses/AstralParty-XingShu-Android/releases';

function buildDesktopCdnUrls(tag: string) {
  const safeTag = SAFE_RELEASE_TAG_RE.test(tag) ? tag : FALLBACK_DESKTOP_TAG;
  const ver = safeTag.replace(/^v/i, '');
  return {
    tag: safeTag,
    setupUrl: `${LAUNCHER_RUNTIME_CDN_BASE}/desktop-releases/${safeTag}/XingShu_Hub_${ver}_x64-setup.exe`,
    zipUrl: `${LAUNCHER_RUNTIME_CDN_BASE}/desktop-releases/${safeTag}/XingShu_Desktop_${ver}.zip`,
  };
}

function buildAndroidCdnUrls(tag: string) {
  const safeTag = SAFE_RELEASE_TAG_RE.test(tag) ? tag : FALLBACK_ANDROID_TAG;
  const ver = safeTag.replace(/^v/i, '');
  return {
    tag: safeTag,
    apkUrl: `${LAUNCHER_RUNTIME_CDN_BASE}/android-releases/${safeTag}/XingShu_Android_${ver}.apk`,
  };
}
const CONTACT_QQ_GROUPS = [
  { id: 'qq1', labelZh: 'QQ 群 1', labelEn: 'QQ Group 1', value: '1080908767' },
  { id: 'qq2', labelZh: 'QQ 群 2', labelEn: 'QQ Group 2', value: '1022045661' },
  { id: 'qq-test', labelZh: '测试群', labelEn: 'Beta Group', value: '540929823' },
] as const;
const CONTACT_DISCORD_URL = 'https://discord.gg/dxVS6ZF393';
const CONTACT_EMAIL = 'breezecaresses@gmail.com';

const GitHubMark: React.FC<{ size?: number }> = ({ size = 14 }) => (
  <svg width={size} height={size} viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
    <path d="M12 2C6.477 2 2 6.484 2 12.017c0 4.425 2.865 8.18 6.839 9.504.5.092.682-.217.682-.483 0-.237-.008-.868-.013-1.703-2.782.605-3.369-1.343-3.369-1.343-.454-1.158-1.11-1.466-1.11-1.466-.908-.62.069-.608.069-.608 1.003.07 1.53 1.032 1.53 1.032.892 1.53 2.341 1.088 2.91.832.092-.647.35-1.088.636-1.338-2.22-.253-4.555-1.113-4.555-4.951 0-1.093.39-1.988 1.029-2.688-.103-.253-.446-1.272.098-2.65 0 0 .84-.27 2.75 1.026A9.564 9.564 0 0 1 12 6.844a9.59 9.59 0 0 1 2.504.337c1.909-1.296 2.747-1.027 2.747-1.027.546 1.379.202 2.398.1 2.651.64.7 1.028 1.595 1.028 2.688 0 3.848-2.339 4.695-4.566 4.943.359.309.678.92.678 1.855 0 1.338-.012 2.419-.012 2.747 0 .268.18.58.688.482A10.02 10.02 0 0 0 22 12.017C22 6.484 17.522 2 12 2Z" />
  </svg>
);

const THEME_STORAGE_KEY = 'xingshu.atelier.theme';
const FX_STORAGE_KEY = 'xingshu.atelier.fx';

interface AtelierContextValue {
  theme: AtelierThemeMode;
  fxEnabled: boolean;
  openLauncherModal: () => void;
}

const AtelierContext = createContext<AtelierContextValue>({
  theme: 'light',
  fxEnabled: true,
  openLauncherModal: () => {},
});

export function useAtelierContext(): AtelierContextValue {
  return useContext(AtelierContext);
}

/** Wraps reused Modrinth* pages cleanly inside the Atelier theme & dynamic canvas. */
export const AtelierBridgePage: React.FC<{ backLabel?: string; children: React.ReactNode }> = ({
  backLabel,
  children,
}) => {
  const { locale } = useTranslation();
  const zh = locale === 'zh-CN';
  return (
    <div className="atelier-mr-bridge">
      <div className="atelier-bridge-bar">
        <Link to="/dashboard" className="at-icon-pill" data-cursor="action">
          <ArrowLeft size={14} />
          <span>{backLabel || (zh ? '返回星枢工坊首页' : 'Back to Workshop Home')}</span>
        </Link>
        <Link to="/extensions/mods" className="at-icon-pill" data-cursor="action">
          <Compass size={14} />
          <span>{zh ? '浏览全部模组' : 'Browse Mods'}</span>
        </Link>
      </div>
      {children}
    </div>
  );
};

export const AtelierWorkshopLayout: React.FC = () => {
  const { locale } = useTranslation();
  const zh = locale === 'zh-CN';
  const { pathname, search } = useLocation();
  const navigate = useNavigate();

  const { user, gameBindings, savedAccounts, loaded, recoveryPending } = usePlatformAccount();
  const recovering = !user && (!loaded || recoveryPending);
  const recoveryTitle = recoveryPending
    ? (zh ? '暂时无法恢复登录，前往平台账号页重试' : 'Could not restore sign-in. Retry on the platform account page.')
    : (zh ? '正在恢复登录，查看平台账号' : 'Restoring sign-in. View platform account.');
  const recoveryLabel = recoveryPending ? (zh ? '去重试' : 'Retry') : (zh ? '恢复中' : 'Restoring');
  const RecoveryIcon = recoveryPending ? RotateCw : Clock3;

  const [theme, setTheme] = useState<AtelierThemeMode>(() => {
    try {
      const saved = localStorage.getItem(THEME_STORAGE_KEY);
      return saved === 'twilight' ? 'twilight' : 'light';
    } catch {
      return 'light';
    }
  });
  const [fxEnabled, setFxEnabled] = useState<boolean>(() => {
    try {
      return localStorage.getItem(FX_STORAGE_KEY) !== '0';
    } catch {
      return true;
    }
  });

  const [launcherModalOpen, setLauncherModalOpen] = useState(false);

  // Support deep links such as /?download=1 or /dashboard?download=1
  useEffect(() => {
    const params = new URLSearchParams(search);
    if (params.get('download') === '1') {
      setLauncherModalOpen(true);
      params.delete('download');
      const nextSearch = params.toString();
      navigate(`${pathname}${nextSearch ? `?${nextSearch}` : ''}`, { replace: true });
    }
  }, [pathname, search, navigate]);
  const [desktopReleaseTag, setDesktopReleaseTag] = useState(FALLBACK_DESKTOP_TAG);
  const [androidReleaseTag, setAndroidReleaseTag] = useState(FALLBACK_ANDROID_TAG);
  const [androidCoreInfo, setAndroidCoreInfo] = useState(FALLBACK_ANDROID_CORE);
  const desktopRelease = buildDesktopCdnUrls(desktopReleaseTag);
  const androidRelease = buildAndroidCdnUrls(androidReleaseTag);
  const shortAndroidCoreVer = androidCoreInfo.runtimeVersion.replace(/^1\.0\.0-android-/, '');

  useEffect(() => {
    let active = true;
    const loadTag = async (channel: 'desktop-releases' | 'android-releases') => {
      try {
        const res = await fetch(`${LAUNCHER_RUNTIME_CDN_BASE}/${channel}/latest.json`, {
          cache: 'no-cache',
        });
        if (!res.ok) return null;
        const data = (await res.json()) as { tag?: unknown };
        const tag = typeof data?.tag === 'string' ? data.tag.trim() : '';
        return SAFE_RELEASE_TAG_RE.test(tag) ? tag : null;
      } catch {
        return null;
      }
    };
    const loadAndroidCore = async () => {
      try {
        const res = await fetch(`${LAUNCHER_RUNTIME_CDN_BASE}/android-core-manifest.json`, {
          cache: 'no-cache',
        });
        if (!res.ok) return null;
        const data = (await res.json()) as {
          runtimeVersion?: unknown;
          gameVersion?: unknown;
          resourceVersion?: unknown;
          candidateUrl?: unknown;
        };
        const candidateUrl = typeof data?.candidateUrl === 'string' ? data.candidateUrl.trim() : '';
        if (!candidateUrl.startsWith(`${LAUNCHER_RUNTIME_CDN_BASE}/`)) return null;
        return {
          runtimeVersion:
            typeof data?.runtimeVersion === 'string' && data.runtimeVersion.trim()
              ? data.runtimeVersion.trim()
              : FALLBACK_ANDROID_CORE.runtimeVersion,
          gameVersion:
            typeof data?.gameVersion === 'string' && data.gameVersion.trim()
              ? data.gameVersion.trim()
              : FALLBACK_ANDROID_CORE.gameVersion,
          resourceVersion:
            typeof data?.resourceVersion === 'string' && data.resourceVersion.trim()
              ? data.resourceVersion.trim()
              : FALLBACK_ANDROID_CORE.resourceVersion,
          candidateUrl,
        };
      } catch {
        return null;
      }
    };
    void Promise.all([
      loadTag('desktop-releases'),
      loadTag('android-releases'),
      loadAndroidCore(),
    ]).then(([dTag, aTag, core]) => {
      if (!active) return;
      if (dTag) setDesktopReleaseTag(dTag);
      if (aTag) setAndroidReleaseTag(aTag);
      if (core) setAndroidCoreInfo(core);
    });
    return () => {
      active = false;
    };
  }, [launcherModalOpen]);
  const [discoverOpen, setDiscoverOpen] = useState(false);
  const [publishOpen, setPublishOpen] = useState(false);
  const [accountOpen, setAccountOpen] = useState(false);
  const [switchSubOpen, setSwitchSubOpen] = useState(false);
  const [copiedContact, setCopiedContact] = useState<string | null>(null);
  const copyTimerRef = useRef<number | null>(null);

  const handleCopyContact = (id: string, value: string) => {
    const markCopied = () => {
      setCopiedContact(id);
      if (copyTimerRef.current !== null) window.clearTimeout(copyTimerRef.current);
      copyTimerRef.current = window.setTimeout(() => setCopiedContact(null), 1800);
    };
    if (typeof navigator !== 'undefined' && navigator.clipboard?.writeText) {
      navigator.clipboard.writeText(value).then(markCopied).catch(() => {
        try {
          const ta = document.createElement('textarea');
          ta.value = value;
          ta.style.position = 'fixed';
          ta.style.opacity = '0';
          document.body.appendChild(ta);
          ta.select();
          document.execCommand('copy');
          document.body.removeChild(ta);
          markCopied();
        } catch {
          // Ignore clipboard errors.
        }
      });
    } else {
      markCopied();
    }
  };

  const navMenusRef = useRef<HTMLDivElement>(null);
  const scrollFillRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const updateRail = () => {
      const fill = scrollFillRef.current;
      if (!fill) return;
      const doc = document.documentElement;
      const max = Math.max(1, doc.scrollHeight - window.innerHeight);
      const pct = Math.min(100, Math.max(0, (window.scrollY / max) * 100));
      fill.style.width = `${pct.toFixed(1)}%`;
    };
    window.addEventListener('scroll', updateRail, { passive: true });
    updateRail();
    return () => window.removeEventListener('scroll', updateRail);
  }, [pathname, search]);

  useEffect(() => {
    if (typeof document !== 'undefined') {
      document.title = zh
        ? '星枢工坊 · 吉星派对 Mod 模组工坊'
        : 'XingShu Mod Workshop · Astral Party';
    }
  }, [zh]);

  useEffect(() => {
    if (typeof document === 'undefined') return;
    document.documentElement.setAttribute('data-atelier-theme', theme);
    return () => {
      document.documentElement.removeAttribute('data-atelier-theme');
    };
  }, [theme]);

  useEffect(() => {
    if (!pathname.includes('mods')) {
      window.scrollTo(0, 0);
    }
    const ring = document.querySelector('.at-cursor-ring');
    if (ring) ring.setAttribute('data-state', '');
  }, [pathname]);

  useEffect(() => {
    setDiscoverOpen(false);
    setPublishOpen(false);
    setAccountOpen(false);
    setSwitchSubOpen(false);
    const params = new URLSearchParams(search);
    if (params.get('download') === '1' || params.get('launcher') === '1') {
      setLauncherModalOpen(true);
    }
  }, [pathname, search]);

  useEffect(() => {
    setAccountOpen(false);
    setSwitchSubOpen(false);
  }, [user?.id]);

  useEffect(() => {
    const onPointerDown = (e: MouseEvent) => {
      if (navMenusRef.current && !navMenusRef.current.contains(e.target as Node)) {
        setDiscoverOpen(false);
        setPublishOpen(false);
        setAccountOpen(false);
      }
    };
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        setDiscoverOpen(false);
        setPublishOpen(false);
        setAccountOpen(false);
        setLauncherModalOpen(false);
      }
    };
    window.addEventListener('mousedown', onPointerDown);
    window.addEventListener('keydown', onKeyDown);
    return () => {
      window.removeEventListener('mousedown', onPointerDown);
      window.removeEventListener('keydown', onKeyDown);
    };
  }, []);

  const toggleTheme = () => {
    setTheme((prev) => {
      const next: AtelierThemeMode = prev === 'light' ? 'twilight' : 'light';
      try {
        localStorage.setItem(THEME_STORAGE_KEY, next);
      } catch {
        // Ignore storage error.
      }
      return next;
    });
  };

  const toggleFx = () => {
    setFxEnabled((prev) => {
      const next = !prev;
      try {
        localStorage.setItem(FX_STORAGE_KEY, next ? '1' : '0');
      } catch {
        // Ignore storage error.
      }
      return next;
    });
  };

  const primaryGame = gameBindings.find((b) => b.isPrimary) || gameBindings[0];

  return (
    <AtelierContext.Provider
      value={{
        theme,
        fxEnabled,
        openLauncherModal: () => setLauncherModalOpen(true),
      }}
    >
      <div className="atelier-root" data-atelier-theme={theme} ref={navMenusRef}>
        <div className="at-scroll-rail" aria-hidden="true">
          <div className="at-scroll-fill" ref={scrollFillRef} />
        </div>
        <AtelierFxCanvas theme={theme} enabled={fxEnabled} />

        <div className="at-topbar-wrap">
          <header className="at-topbar">
            <div className="at-nav-left">
              <Link
                to="/dashboard"
                className="at-brand"
                data-cursor="action"
                onClick={() => window.scrollTo({ top: 0, behavior: 'smooth' })}
              >
                <div className="at-brand-mark" aria-hidden="true">
                  <img
                    src={assetUrl('brand/xingshu.svg')}
                    alt=""
                    style={{ width: 28, height: 28, display: 'block' }}
                  />
                </div>
                <div className="at-brand-title">
                  <div style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
                    <strong>{zh ? '星枢工坊' : 'XingShu'}</strong>
                    <span className="at-brand-badge">ATELIER</span>
                  </div>
                  <span className="at-brand-sub">XINGSHU WORKSHOP</span>
                </div>
              </Link>

              <nav className="at-nav-links" aria-label={zh ? '工坊主导航' : 'Workshop Navigation'}>
                <NavLink
                  to="/dashboard"
                  end
                  className={({ isActive }) => `at-nav-link ${isActive ? 'is-active' : ''}`}
                  onClick={() => window.scrollTo({ top: 0, behavior: 'smooth' })}
                >
                  <span>{zh ? '概览' : 'Overview'}</span>
                </NavLink>

                <NavLink
                  to="/extensions/mods"
                  className={({ isActive }) => `at-nav-link ${isActive ? 'is-active' : ''}`}
                >
                  <Compass size={14} />
                  <span>{zh ? '模组' : 'Mods'}</span>
                </NavLink>

                <NavLink
                  to="/stats"
                  end
                  className={({ isActive }) => `at-nav-link ${isActive ? 'is-active' : ''}`}
                >
                  <BarChart3 size={14} />
                  <span>{zh ? '数据统计' : 'Stats'}</span>
                </NavLink>

                <NavLink
                  to="/bot"
                  className={({ isActive }) => `at-nav-link ${isActive ? 'is-active' : ''}`}
                >
                  <Bot size={14} />
                  <span>{zh ? '星枢 Bot' : 'Bot'}</span>
                </NavLink>

                <button
                  type="button"
                  className="at-nav-trigger"
                  onClick={() => setLauncherModalOpen(true)}
                >
                  <Download size={14} />
                  <span>{zh ? '启动器' : 'App'}</span>
                </button>

                <div className="at-menu-wrap">
                  <button
                    type="button"
                    className={`at-nav-trigger ${
                      pathname.includes('plugin-guide') ||
                      pathname === '/stats/me' ||
                      pathname.startsWith('/player/replay')
                        ? 'is-active'
                        : ''
                    }`}
                    aria-expanded={discoverOpen}
                    onClick={() => {
                      setDiscoverOpen((v) => !v);
                      setPublishOpen(false);
                      setAccountOpen(false);
                    }}
                  >
                    <span>{zh ? '更多' : 'More'}</span>
                    <ChevronDown size={13} />
                  </button>

                  {discoverOpen && (
                    <div className="at-dropdown is-left" role="menu">
                      <Link
                        to="/stats/me"
                        className="at-dropdown-item"
                        role="menuitem"
                        onClick={() => setDiscoverOpen(false)}
                      >
                        <TrendingUp size={15} />
                        <span>{zh ? '我的战绩分析' : 'Personal Stats'}</span>
                      </Link>
                      <Link
                        to="/player/replay"
                        className="at-dropdown-item"
                        role="menuitem"
                        onClick={() => setDiscoverOpen(false)}
                      >
                        <History size={15} />
                        <span>{zh ? '深度回放复盘' : 'Replay Analyzer'}</span>
                      </Link>
                      <div className="at-dropdown-sep" />
                      <Link
                        to="/extensions/mods?category=optimization"
                        className="at-dropdown-item"
                        role="menuitem"
                        onClick={() => setDiscoverOpen(false)}
                      >
                        <Sparkles size={15} />
                        <span>{zh ? '功能优化 (.xspkg)' : 'Optimization (.xspkg)'}</span>
                      </Link>
                      <Link
                        to="/extensions/mods?category=skin"
                        className="at-dropdown-item"
                        role="menuitem"
                        onClick={() => setDiscoverOpen(false)}
                      >
                        <Blocks size={15} />
                        <span>{zh ? '角色皮肤' : 'Character Skins'}</span>
                      </Link>
                      <Link
                        to="/extensions/mods?category=card"
                        className="at-dropdown-item"
                        role="menuitem"
                        onClick={() => setDiscoverOpen(false)}
                      >
                        <Layers size={15} />
                        <span>{zh ? '卡牌替换' : 'Cards'}</span>
                      </Link>
                      <Link
                        to="/extensions/mods?category=voice_vfx"
                        className="at-dropdown-item"
                        role="menuitem"
                        onClick={() => setDiscoverOpen(false)}
                      >
                        <Layers size={15} />
                        <span>{zh ? '语音 · 特效' : 'Voice & VFX'}</span>
                      </Link>
                      <div className="at-dropdown-sep" />
                      <Link
                        to="/extensions/plugin-guide"
                        className="at-dropdown-item"
                        role="menuitem"
                        onClick={() => setDiscoverOpen(false)}
                      >
                        <BookOpen size={15} />
                        <span>{zh ? '外部优化 Mod 接入指南' : 'Plugin SDK Guide'}</span>
                      </Link>
                    </div>
                  )}
                </div>
              </nav>
            </div>

            <div className="at-topbar-actions">
              <div className="at-utility-group" role="group" aria-label={zh ? '工具与显示设置' : 'Utilities'}>
                <a
                  href={PROJECT_SOURCE}
                  target="_blank"
                  rel="noreferrer"
                  className="at-utility-btn at-hide-mobile"
                  title={zh ? '打开 GitHub 开源仓库' : 'Open GitHub Repository'}
                  aria-label="GitHub"
                  data-cursor="action"
                >
                  <GitHubMark size={15} />
                </a>

                <button
                  type="button"
                  className={`at-utility-btn at-hide-mobile ${fxEnabled ? 'is-on' : ''}`}
                  onClick={toggleFx}
                  title={
                    fxEnabled
                      ? zh
                        ? '星轨动效：已开启（点击切换静态模式）'
                        : 'FX: On (Click for Static)'
                      : zh
                        ? '星轨动效：已关闭（点击开启）'
                        : 'FX: Off (Click to Enable)'
                  }
                  aria-label={zh ? '切换星轨动效' : 'Toggle FX'}
                  aria-pressed={fxEnabled}
                  data-cursor="action"
                >
                  <Sparkles size={14} />
                </button>

                <button
                  type="button"
                  className="at-utility-btn"
                  onClick={toggleTheme}
                  title={
                    theme === 'light'
                      ? zh
                        ? '切换为暮夜星绒深色主题'
                        : 'Switch to Twilight Dark Theme'
                      : zh
                        ? '切换为晨光瓷白浅色主题'
                        : 'Switch to Morning Light Theme'
                  }
                  aria-label={zh ? '切换昼夜主题' : 'Toggle Theme'}
                  data-cursor="action"
                >
                  {theme === 'light' ? <Moon size={14} /> : <Sun size={14} />}
                </button>
              </div>

              <div className="at-menu-wrap">
                <button
                  type="button"
                  className="at-btn-rose"
                  aria-expanded={publishOpen}
                  onClick={() => {
                    setPublishOpen((v) => !v);
                    setDiscoverOpen(false);
                    setAccountOpen(false);
                  }}
                >
                  <Plus size={14} />
                  <span>{zh ? '发布' : 'Create'}</span>
                  <ChevronDown size={13} />
                </button>

                {publishOpen && (
                  <div className="at-dropdown" role="menu">
                    <Link
                      to="/extensions/creator"
                      className="at-dropdown-item"
                      role="menuitem"
                      onClick={() => setPublishOpen(false)}
                    >
                      <Paintbrush size={15} />
                      <span>{zh ? '创作者投稿入口' : 'Creator Submission'}</span>
                    </Link>
                    <button
                      type="button"
                      className="at-dropdown-item"
                      role="menuitem"
                      onClick={() => {
                        setPublishOpen(false);
                        if (recovering) navigate('/account?tab=projects');
                        else if (!user) openPlatformAuthModal('login');
                        else openCreateProjectModal();
                      }}
                    >
                      <PackagePlus size={15} />
                      <span>{zh ? '新建 Mod 项目' : 'New Mod Project'}</span>
                    </button>
                    <button
                      type="button"
                      className="at-dropdown-item"
                      role="menuitem"
                      onClick={() => {
                        setPublishOpen(false);
                        if (!user && !recovering) openPlatformAuthModal('login');
                        else navigate('/account?tab=collections');
                      }}
                    >
                      <FolderPlus size={15} />
                      <span>{zh ? '新建收藏夹' : 'New Collection'}</span>
                    </button>
                  </div>
                )}
              </div>

              {recovering ? (
                <Link to="/account" className="at-icon-pill" data-cursor="action" title={recoveryTitle} aria-label={recoveryTitle}>
                  <RecoveryIcon size={14} />
                  <span>{recoveryLabel}</span>
                </Link>
              ) : !user ? (
                <button
                  type="button"
                  className="at-icon-pill"
                  onClick={() => openPlatformAuthModal('login')}
                  data-cursor="action"
                >
                  <UserRound size={14} />
                  <span>{zh ? '登录' : 'Sign in'}</span>
                </button>
              ) : (
                <div className="at-menu-wrap">
                  <button
                    type="button"
                    className="at-avatar-btn"
                    aria-label={zh ? '平台账号菜单' : 'Account menu'}
                    onClick={() => {
                      setAccountOpen((v) => !v);
                      setPublishOpen(false);
                      setDiscoverOpen(false);
                      setSwitchSubOpen(false);
                    }}
                  >
                    <PlatformUserAvatar
                      name={user.displayName || user.username}
                      avatarUrl={user.avatarUrl}
                      avatarColor={user.avatarColor}
                      size={26}
                      fontSize={12}
                    />
                    <ChevronDown size={13} />
                  </button>

                  {accountOpen && (
                    <div className="at-dropdown is-wide" role="menu">
                      <div className="at-dropdown-header">
                        <div style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
                          <PlatformUserAvatar
                            name={user.displayName || user.username}
                            avatarUrl={user.avatarUrl}
                            avatarColor={user.avatarColor}
                            size={34}
                            fontSize={14}
                          />
                          <div style={{ minWidth: 0 }}>
                            <strong>{user.displayName}</strong>
                            <small>
                              @{user.username}
                              {user.uid ? ` · UID #${user.uid}` : ''}
                              {primaryGame ? ` · 游戏 ${primaryGame.gameUid}` : ''}
                            </small>
                          </div>
                        </div>
                      </div>

                      <Link
                        to={`/author/${encodeURIComponent(String(user.uid > 0 ? user.uid : user.username))}`}
                        className="at-dropdown-item"
                        role="menuitem"
                        onClick={() => setAccountOpen(false)}
                      >
                        <Sparkles size={15} />
                        <span>{zh ? '我的创作者主页' : 'Creator Page'}</span>
                      </Link>
                      <Link
                        to="/account?tab=profile"
                        className="at-dropdown-item"
                        role="menuitem"
                        onClick={() => setAccountOpen(false)}
                      >
                        <UserRound size={15} />
                        <span>{zh ? '主页' : 'Profile'}</span>
                      </Link>
                      <Link
                        to="/account?tab=game-bindings"
                        className="at-dropdown-item"
                        role="menuitem"
                        onClick={() => setAccountOpen(false)}
                      >
                        <Gamepad2 size={15} />
                        <span>{zh ? '绑定游戏账号' : 'Game Bindings'}</span>
                      </Link>
                      <Link
                        to="/account?tab=settings"
                        className="at-dropdown-item"
                        role="menuitem"
                        onClick={() => setAccountOpen(false)}
                      >
                        <Settings size={15} />
                        <span>{zh ? '设置' : 'Settings'}</span>
                      </Link>

                      <div className="at-dropdown-sep" />

                      <Link
                        to="/account?tab=collections"
                        className="at-dropdown-item"
                        role="menuitem"
                        onClick={() => setAccountOpen(false)}
                      >
                        <Bookmark size={15} />
                        <span>{zh ? '收藏与关注' : 'Collections & Follows'}</span>
                      </Link>
                      <Link
                        to="/account?tab=projects"
                        className="at-dropdown-item"
                        role="menuitem"
                        onClick={() => setAccountOpen(false)}
                      >
                        <FolderKanban size={15} />
                        <span>{zh ? '项目' : 'Projects'}</span>
                      </Link>
                      <Link
                        to="/account"
                        className="at-dropdown-item"
                        role="menuitem"
                        onClick={() => setAccountOpen(false)}
                      >
                        <LayoutDashboard size={15} />
                        <span>{zh ? '仪表板' : 'Dashboard'}</span>
                      </Link>
                      {isPlatformAdmin(user) && (
                        <Link
                          to="/admin"
                          className="at-dropdown-item"
                          role="menuitem"
                          onClick={() => setAccountOpen(false)}
                        >
                          <ShieldCheck size={15} />
                          <span>{zh ? '管理员后台 / 审核通道' : 'Admin Console'}</span>
                        </Link>
                      )}

                      <div className="at-dropdown-sep" />

                      <button
                        type="button"
                        className="at-dropdown-item"
                        onClick={() => setSwitchSubOpen((v) => !v)}
                      >
                        <ArrowRightLeft size={15} />
                        <span>
                          {zh
                            ? `切换账户${savedAccounts.length > 1 ? ` (${savedAccounts.length})` : ''}`
                            : 'Switch Account'}
                        </span>
                      </button>

                      {switchSubOpen && (
                        <div style={{ padding: '2px 4px', display: 'flex', flexDirection: 'column', gap: 3 }}>
                          {savedAccounts
                            .filter((acc) => acc.user.id !== user.id)
                            .map((acc) => (
                              <button
                                key={acc.user.id}
                                type="button"
                                className="at-dropdown-item"
                                style={{ fontSize: 12.5, padding: '6px 9px' }}
                                onClick={() => {
                                  setAccountOpen(false);
                                  void switchSavedPlatformAccount(acc.user.id);
                                }}
                              >
                                <PlatformUserAvatar
                                  name={acc.user.displayName || acc.user.username}
                                  avatarUrl={acc.user.avatarUrl}
                                  avatarColor={acc.user.avatarColor}
                                  size={20}
                                  fontSize={10}
                                />
                                <span>@{acc.user.username}</span>
                              </button>
                            ))}
                          <button
                            type="button"
                            className="at-dropdown-item"
                            style={{ fontSize: 12.5, padding: '6px 9px', color: 'var(--at-rose)' }}
                            onClick={() => {
                              setAccountOpen(false);
                              openPlatformAuthModal('login');
                            }}
                          >
                            <Plus size={14} />
                            <span>{zh ? '添加 / 登录其他账户' : 'Add account'}</span>
                          </button>
                        </div>
                      )}

                      <button
                        type="button"
                        className="at-dropdown-item is-danger"
                        role="menuitem"
                        onClick={() => {
                          setAccountOpen(false);
                          void logoutPlatformAccount();
                        }}
                      >
                        <LogOut size={15} />
                        <span>{zh ? '退出登录' : 'Sign out'}</span>
                      </button>
                    </div>
                  )}
                </div>
              )}
            </div>
          </header>
        </div>

        <main className="at-main">
          <Outlet />
        </main>

        <footer className="at-footer">
          <div className="at-footer-inner">
            <div>
              <Link to="/dashboard" className="at-brand" style={{ marginBottom: 10 }}>
                <div className="at-brand-mark">
                  <img src={assetUrl('brand/xingshu.svg')} alt="" style={{ width: 22, height: 22 }} />
                </div>
                <div className="at-brand-title">
                  <div style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
                    <strong>{zh ? '星枢工坊' : 'XingShu Workshop'}</strong>
                    <span className="at-brand-badge">ATELIER v3.3</span>
                  </div>
                  <span className="at-brand-sub">XINGSHU WORKSHOP</span>
                </div>
              </Link>
              <p style={{ margin: '6px 0 0', fontSize: 12.5, color: 'var(--at-ink-muted)', lineHeight: 1.7, maxWidth: '36ch' }}>
                {zh
                  ? '开源的《吉星派对》模组与扩展分发档案库，遵循纯净沙盒规范，支持全端账号绑定、大厅实时表情表态与 SHA-256 完整性验真。'
                  : 'Open-source mod & package archive for Astral Party with SHA-256 verification and live lobby sticker reactions.'}
              </p>
              <div className="at-footer-telemetry">
                <span className="at-footer-telemetry-dot" />
                <span>Telemetry: Operational</span>
                <span style={{ opacity: 0.4 }}>/</span>
                <span>Game v3.3.0 · Asset 160</span>
              </div>
            </div>

            <div className="at-footer-col">
              <strong>{zh ? '探索' : 'Explore'}</strong>
              <Link to="/extensions/mods">{zh ? '全部模组' : 'All Mods'}</Link>
              <Link to="/extensions/mods?category=optimization">{zh ? '优化功能模块' : 'Optimizations'}</Link>
              <Link to="/extensions/mods?category=skin">{zh ? '角色皮肤' : 'Skins'}</Link>
              <Link to="/extensions/mods?category=card">{zh ? '卡牌替换' : 'Cards'}</Link>
            </div>

            <div className="at-footer-col">
              <strong>{zh ? '产品' : 'Product'}</strong>
              <button type="button" onClick={() => setLauncherModalOpen(true)}>
                {zh ? '获取双端启动器' : 'XingShu Launchers'}
              </button>
              <Link to="/bot">{zh ? '星枢 QQ Bot 教程' : 'XingShu Bot Guide'}</Link>
              <Link to="/stats">{zh ? '全库角色数据统计' : 'Match & Hero Stats'}</Link>
              <Link to="/stats/me">{zh ? '我的战绩分析' : 'Personal Stats'}</Link>
              <Link to="/player/replay">{zh ? '深度回放复盘' : 'Replay Analyzer'}</Link>
              <Link to="/extensions/plugin-guide">{zh ? '外部 Mod 接入指南' : 'Plugin SDK Guide'}</Link>
              <Link to="/extensions/creator">{zh ? '创作控制台' : 'Creator Studio'}</Link>
            </div>

            <div className="at-footer-col">
              <strong>{zh ? '资源' : 'Resources'}</strong>
              <Link to="/bot?section=overview">{zh ? 'Bot 指令总览' : 'Bot Commands'}</Link>
              <Link to="/extensions/plugin-guide">{zh ? '插件接入文档' : 'Plugin API Docs'}</Link>
              <a href={PROJECT_SOURCE} target="_blank" rel="noreferrer">
                {zh ? 'GitHub 源码' : 'GitHub Source'}
              </a>
              <a href={DESKTOP_GITHUB_RELEASES_URL} target="_blank" rel="noreferrer">
                {zh ? 'GitHub 发布页' : 'GitHub Releases'}
              </a>
              <a href={desktopRelease.setupUrl} target="_blank" rel="noreferrer">
                {zh ? '桌面端国内直链' : 'Desktop Direct Link'}
              </a>
              <a href={androidRelease.apkUrl} target="_blank" rel="noreferrer">
                {zh ? '安卓端国内直链' : 'Android APK Link'}
              </a>
            </div>

            <div className="at-footer-col">
              <strong>{zh ? '账号与安全' : 'Account & Safety'}</strong>
              <Link to="/account">{zh ? '平台账号仪表板' : 'Platform Dashboard'}</Link>
              <Link to="/account?tab=collections">{zh ? '我的收藏夹' : 'Collections'}</Link>
              <span>{zh ? '非官方《吉星派对》社区工具' : 'Unofficial community platform'}</span>
            </div>
          </div>

          <div className="at-footer-contact-bar" aria-label={zh ? '社区与联系方式' : 'Community & Contact'}>
            <div className="at-footer-contact-label">
              <strong>{zh ? '联系方式' : 'Contact'}</strong>
              <span>{zh ? '点击群号即可一键复制' : 'Click group ID to copy'}</span>
            </div>
            <div className="at-footer-contact-list">
              {CONTACT_QQ_GROUPS.map((g) => {
                const isCopied = copiedContact === g.id;
                return (
                  <button
                    key={g.id}
                    type="button"
                    className={`at-footer-contact-chip ${isCopied ? 'is-copied' : ''}`}
                    title={zh ? `点击复制 ${g.labelZh}：${g.value}` : `Copy ${g.labelEn}: ${g.value}`}
                    onClick={() => handleCopyContact(g.id, g.value)}
                    data-cursor="action"
                  >
                    <MessageCircle size={13} />
                    <span className="at-contact-k">{zh ? g.labelZh : g.labelEn}</span>
                    <code className="at-contact-v">{g.value}</code>
                    {isCopied ? (
                      <span className="at-contact-copied">
                        <Check size={12} />
                        {zh ? '已复制' : 'Copied'}
                      </span>
                    ) : (
                      <Copy size={11} className="at-contact-copy-ico" />
                    )}
                  </button>
                );
              })}

              <a
                href={CONTACT_DISCORD_URL}
                target="_blank"
                rel="noreferrer"
                className="at-footer-contact-chip is-discord"
                title={CONTACT_DISCORD_URL}
                data-cursor="action"
              >
                <span className="at-contact-k">Discord</span>
                <code className="at-contact-v">discord.gg/dxVS6ZF393</code>
                <ExternalLink size={11} className="at-contact-copy-ico" />
              </a>

              <a
                href={`mailto:${CONTACT_EMAIL}`}
                className="at-footer-contact-chip"
                title={zh ? `发送邮件至 ${CONTACT_EMAIL}` : `Email ${CONTACT_EMAIL}`}
                data-cursor="action"
              >
                <Mail size={13} />
                <span className="at-contact-k">{zh ? '邮箱' : 'Email'}</span>
                <code className="at-contact-v">{CONTACT_EMAIL}</code>
              </a>
            </div>
          </div>

          <div className="at-footer-colophon">
            <span>XingShu Atelier · Independent Astral Party Community Mod Archive</span>
            <span>Calibrated with Celestial Print Atelier v2</span>
          </div>
        </footer>

        {launcherModalOpen &&
          typeof document !== 'undefined' &&
          createPortal(
            <div className="atelier-root" data-atelier-theme={theme} style={{ minHeight: 'auto', background: 'transparent' }}>
              <div className="at-modal-backdrop" onClick={() => setLauncherModalOpen(false)}>
              <div
                className="at-modal"
                role="dialog"
                aria-modal="true"
                aria-label={zh ? '获取星枢双端启动器' : 'Get XingShu App'}
                onClick={(e) => e.stopPropagation()}
              >
                <div className="at-modal-head">
                  <h2>{zh ? '获取星枢双端启动器' : 'Get XingShu Launchers'}</h2>
                  <button
                    type="button"
                    className="at-circle-btn"
                    onClick={() => setLauncherModalOpen(false)}
                    aria-label={zh ? '关闭' : 'Close'}
                  >
                    <X size={15} />
                  </button>
                </div>
                <p style={{ margin: '0 0 16px', fontSize: 13.5, color: 'var(--at-ink-secondary)' }}>
                  {zh
                    ? '桌面端与安卓手机端均已接入工坊动态清单下发与 SHA-256 自动备份安装。'
                    : 'Both desktop and Android clients support dynamic official module syncing and SHA-256 verified installs.'}
                </p>
                <div className="at-launcher-grid">
                  <div className="at-launcher-card">
                    <span className="at-badge is-official" style={{ alignSelf: 'flex-start' }}>Windows · {desktopRelease.tag}</span>
                    <h4>{zh ? '星枢桌面 Hub' : 'XingShu Desktop Hub'}</h4>
                    <p>
                      {zh
                        ? '支持 Steam 国服、TapTap、哔哩哔哩、WeGame 四渠道及 PE 安卓版手机直连，接入独立核心框架引擎 v2 与 31 项细粒官方独立模块（含免框架原版立绘反和谐与单实例网桥守护）。'
                        : 'Supports Steam CN, TapTap, Bilibili, WeGame, PE Android phone link, Core Engine v2, and 31 standalone official modules.'}
                    </p>
                    <div className="at-launcher-actions">
                      <a
                        href={desktopRelease.setupUrl}
                        target="_blank"
                        rel="noreferrer"
                        className="at-btn-rose"
                        style={{ justifyContent: 'center' }}
                      >
                        <Download size={14} />
                        <span>{zh ? '桌面安装版 (国内直链)' : 'Download Setup'}</span>
                        <ExternalLink size={12} />
                      </a>
                      <a
                        href={desktopRelease.zipUrl}
                        target="_blank"
                        rel="noreferrer"
                        className="at-icon-pill"
                        style={{ justifyContent: 'center' }}
                      >
                        <Download size={14} />
                        <span>{zh ? '便携 ZIP (国内直链)' : 'Portable .zip'}</span>
                      </a>
                      <a
                        href={DESKTOP_GITHUB_RELEASES_URL}
                        target="_blank"
                        rel="noreferrer"
                        className="at-icon-pill"
                        style={{ justifyContent: 'center' }}
                      >
                        <GitHubMark size={14} />
                        <span>GitHub Releases</span>
                        <ExternalLink size={12} />
                      </a>
                    </div>
                  </div>
                  <div className="at-launcher-card">
                    <span className="at-badge" style={{ alignSelf: 'flex-start', color: 'var(--at-mint)' }}>Android · {androidRelease.tag}</span>
                    <h4>{zh ? '星枢安卓启动器' : 'XingShu Android'}</h4>
                    <p>
                      {zh
                        ? '支持 Root、本机无线调试（内置分屏图文指引与连接自动下一步）与 Shizuku，适配独立插件引擎 v2、31 项独立官方模块、免框架反和谐与手动替换插件文件。'
                        : 'Supports Root, Wireless ADB (auto-advance guide), Shizuku, Core Engine v2, 31 standalone official modules, and manual core bundle replacement.'}
                    </p>
                    <div className="at-launcher-actions">
                      <a
                        href={androidRelease.apkUrl}
                        target="_blank"
                        rel="noreferrer"
                        className="at-btn-rose"
                        style={{ justifyContent: 'center' }}
                      >
                        <Download size={14} />
                        <span>{zh ? '安卓 APK (国内直链)' : 'Download APK'}</span>
                        <ExternalLink size={12} />
                      </a>
                      <a
                        href={androidCoreInfo.candidateUrl}
                        download="candidate.__data"
                        target="_blank"
                        rel="noreferrer"
                        className="at-icon-pill"
                        style={{ justifyContent: 'center' }}
                      >
                        <Download size={14} />
                        <span>
                          {zh
                            ? `手动替换插件文件 __data (${shortAndroidCoreVer})`
                            : `Manual Core Bundle __data (${shortAndroidCoreVer})`}
                        </span>
                      </a>
                      <a
                        href={ANDROID_GITHUB_RELEASES_URL}
                        target="_blank"
                        rel="noreferrer"
                        className="at-icon-pill"
                        style={{ justifyContent: 'center' }}
                      >
                        <GitHubMark size={14} />
                        <span>{zh ? 'Android GitHub Releases' : 'Android Releases'}</span>
                        <ExternalLink size={12} />
                      </a>
                    </div>
                    <p
                      style={{
                        margin: '10px 0 0',
                        padding: '8px 10px',
                        borderRadius: 10,
                        fontSize: 12,
                        lineHeight: 1.55,
                        color: 'var(--at-ink-secondary)',
                        background: 'var(--at-surface-soft, rgba(148, 163, 184, 0.12))',
                        border: '1px solid var(--at-border, rgba(148, 163, 184, 0.24))',
                      }}
                    >
                      {zh
                        ? `手动替换说明：若手机在线拉取核心较慢或需离线替换，请先下载上方 __data 核心插件文件（${androidCoreInfo.runtimeVersion} · 适配游戏 ${androidCoreInfo.gameVersion} / 资源 ${androidCoreInfo.resourceVersion}），再打开星枢安卓启动器「模组 → 手动替换插件文件」选中即可（自动备份原版，随时可还原）。`
                        : `Manual replace: Download the __data core bundle (${androidCoreInfo.runtimeVersion}, game ${androidCoreInfo.gameVersion} / res ${androidCoreInfo.resourceVersion}), then choose it in XingShu Android -> Mods -> Manual Replace Core Bundle (auto-backed up & restorable anytime).`}
                    </p>
                  </div>
                </div>
              </div>
            </div>
            </div>,
            document.body,
          )}

        {/* Fixed Frosted Mobile Bottom Tab Bar (Stitch Mobile Blueprint, visible <= 900px) */}
        <nav className="at-mobile-tabbar" aria-label={zh ? '底部主导航' : 'Bottom Navigation'}>
          <NavLink
            to="/dashboard"
            end
            className={({ isActive }) => `at-tabbar-item ${isActive ? 'is-active' : ''}`}
            onClick={() => window.scrollTo({ top: 0, behavior: 'smooth' })}
          >
            <LayoutDashboard size={20} />
            <span>{zh ? '概览' : 'Home'}</span>
          </NavLink>
          <NavLink
            to="/extensions/mods"
            className={({ isActive }) => `at-tabbar-item ${isActive ? 'is-active' : ''}`}
          >
            <Compass size={20} />
            <span>{zh ? '模组' : 'Mods'}</span>
          </NavLink>
          <NavLink
            to="/stats"
            className={({ isActive }) => `at-tabbar-item ${isActive ? 'is-active' : ''}`}
          >
            <BarChart3 size={20} />
            <span>{zh ? '数据统计' : 'Stats'}</span>
          </NavLink>
          <NavLink
            to="/bot"
            className={({ isActive }) => `at-tabbar-item ${isActive ? 'is-active' : ''}`}
          >
            <Bot size={20} />
            <span>{zh ? '星枢 Bot' : 'Bot'}</span>
          </NavLink>
          {user || recovering ? (
            <NavLink
              to="/account"
              aria-label={recovering ? recoveryTitle : undefined}
              className={({ isActive }) => `at-tabbar-item ${isActive ? 'is-active' : ''}`}
            >
              {recovering ? <RecoveryIcon size={20} /> : <UserRound size={20} />}
              <span>{recovering ? recoveryLabel : zh ? '我的' : 'Me'}</span>
            </NavLink>
          ) : (
            <button
              type="button"
              className="at-tabbar-item"
              onClick={() => openPlatformAuthModal('login')}
            >
              <UserRound size={20} />
              <span>{zh ? '我的' : 'Sign In'}</span>
            </button>
          )}
        </nav>

        <PlatformGlobalModals />
      </div>
    </AtelierContext.Provider>
  );
};
