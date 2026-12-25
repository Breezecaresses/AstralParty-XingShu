import React, { useCallback, useEffect, useRef, useState } from 'react';
import { Outlet, useLocation, useNavigate } from 'react-router-dom';
import { useTranslation } from '../../i18n';
import { UpdatePromptController } from '../../xs/launcher/UpdateDialog';
import { WindowCloseController } from '../../xs/launcher/CloseDialog';
import { invoke } from '@tauri-apps/api/core';
import { listen } from '@tauri-apps/api/event';
import { getCurrentWebviewWindow } from '@tauri-apps/api/webviewWindow';
import { isLauncherPreview, isTauriRuntime } from '../../shared/runtime';
import { StartupSplash } from '../../xs/launcher/splash/Splash';
import { REPLAY_STARTUP_EVENT, useLauncherAppearance, useLauncherTheme } from '../../pages/launcher/launcherTheme';
import { AtelierWorkshopLayout } from '../../pages/workshop-atelier/AtelierWorkshopLayout';
import { AccountDialogs } from '../../xs/launcher/account/AuthDialog';
import '../../pages/launcher/launcher-shell.css';
import '../../pages/launcher/launcher.css';
import '../../xs/tokens.css';
import '../../xs/base.css';
import '../../xs/launcher/launcher.css';
import '../../xs/legacy-bridge.css';
import { useScheme } from '../../xs/scheme';
import { TopBar } from '../../xs/launcher/TopBar';
import { Dock } from '../../xs/launcher/Dock';
import { LaunchProvider } from '../../xs/launcher/launchController';
import { ModsProvider } from '../../xs/launcher/modsController';
import { LocationDialog } from '../../xs/launcher/LocationDialog';
import { enqueueDroppedModPaths } from '../../shared/modDropBridge';
import { isReplayDrop, REPLAY_DROP_HINT } from '../../shared/replayDrop';

const SPLASH_PLAYED_KEY = 'xingshu.launcher.splashPlayed';
type StartupStage = 'splash' | 'entering' | 'ready';

function prefersReducedMotion(): boolean {
  return typeof window !== 'undefined' && Boolean(window.matchMedia?.('(prefers-reduced-motion: reduce)').matches);
}

function shouldPlayInitialSplash(enabled: boolean): boolean {
  if (!enabled || prefersReducedMotion()) return false;
  try {
    if (typeof sessionStorage !== 'undefined' && sessionStorage.getItem(SPLASH_PLAYED_KEY) === '1') {
      return false;
    }
  } catch {
    // Ignore storage access errors.
  }
  return true;
}

function markSplashPlayed(): void {
  try {
    if (typeof sessionStorage !== 'undefined') {
      sessionStorage.setItem(SPLASH_PLAYED_KEY, '1');
    }
  } catch {
    // Ignore storage access errors.
  }
}

/** 已经按第二版重写的页面。其余页面暂时还是旧样子，放在新外壳里照常能用。 */
const REBUILT_ROUTES = new Set(['/extensions/android', '/player/accounts', '/platform-account', '/dashboard', '/extensions/launcher', '/data', '/tools', '/settings', '/customize', '/diagnostics', '/maintenance/transactions', '/maintenance/backups', '/extensions/import', '/player/matches', '/player/profile', '/player/characters', '/player/cards', '/player/chips', '/player/maps', '/player/replay', '/bridge', '/room', '/spectator']);
/** 底部启动栏出现在哪些页面。 */
const DOCK_ROUTES = new Set(['/dashboard', '/extensions/launcher']);
/** 没有启动栏、但也要说游戏在不在运行、星枢连没连上的页面。 */
const LIVE_ROUTES = new Set(['/room', '/customize', '/player/accounts']);

export const DesktopLayout: React.FC = () => {
  const { locale } = useTranslation();
  const contentRef = useRef<HTMLElement>(null);
  const [dragOverWindow, setDragOverWindow] = useState(false);
  const { pathname } = useLocation();
  const navigate = useNavigate();
  const pathnameRef = useRef(pathname);
  pathnameRef.current = pathname;

  const { theme, startupAnimEnabled } = useLauncherTheme();
  const { scheme } = useScheme();
  const { imageUrl: customBgUrl, blur: customBgBlur, opacity: customBgOpacity } = useLauncherAppearance();
  const rebuilt = REBUILT_ROUTES.has(pathname) || pathname.startsWith('/mod/') || pathname.startsWith('/author/');
  const showDock = DOCK_ROUTES.has(pathname);

  const [startupStage, setStartupStage] = useState<StartupStage>('splash');
  const [splashMounted, setSplashMounted] = useState<boolean>(false);
  const [splashRunId, setSplashRunId] = useState<number>(1);
  const enterTimerRef = useRef<ReturnType<typeof setTimeout> | null>(null);
  const startupAnimEnabledRef = useRef(startupAnimEnabled);
  startupAnimEnabledRef.current = startupAnimEnabled;

  const runEntranceTransition = useCallback((forceEntrance = false) => {
    markSplashPlayed();
    if ((!forceEntrance && !startupAnimEnabledRef.current) || prefersReducedMotion()) {
      setStartupStage('ready');
      return;
    }
    setStartupStage('entering');
    if (enterTimerRef.current) clearTimeout(enterTimerRef.current);
    enterTimerRef.current = setTimeout(() => {
      enterTimerRef.current = null;
      setStartupStage('ready');
    }, 260);
  }, []);

  useEffect(() => {
    const el = contentRef.current;
    if (el) {
      el.scrollTo(0, 0);
    }
  }, [pathname]);

  useEffect(() => {
    if (typeof window === 'undefined') return;

    let disposed = false;
    let unlisten: (() => void) | undefined;
    let failsafeTimer: ReturnType<typeof setTimeout> | undefined;

    listen('xingshu:splash-finished', () => {
      if (disposed) return;
      if (failsafeTimer) {
        clearTimeout(failsafeTimer);
        failsafeTimer = undefined;
      }
      setSplashMounted(false);
      runEntranceTransition(true);
    })
      .then((fn) => {
        if (disposed) fn();
        else unlisten = fn;
      })
      .catch(() => {});

    if (!startupAnimEnabledRef.current || prefersReducedMotion()) {
      invoke('finish_splash_and_show_main').catch(() => {});
      setSplashMounted(false);
      setStartupStage('ready');
    } else {
      failsafeTimer = setTimeout(() => {
        if (!disposed) {
          setSplashMounted(false);
          setStartupStage('ready');
        }
      }, 6000);

      invoke<boolean>('get_startup_splash_active')
        .then((active) => {
          if (disposed) return;
          if (!active) {
            if (failsafeTimer) {
              clearTimeout(failsafeTimer);
              failsafeTimer = undefined;
            }
            runEntranceTransition(false);
          }
        })
        .catch(() => {
          if (disposed) return;
          if (failsafeTimer) {
            clearTimeout(failsafeTimer);
            failsafeTimer = undefined;
          }
          if (shouldPlayInitialSplash(startupAnimEnabledRef.current)) {
            setStartupStage('splash');
            setSplashMounted(true);
          } else {
            setStartupStage('ready');
          }
        });
    }

    const handleReplay = () => {
      if (enterTimerRef.current) {
        clearTimeout(enterTimerRef.current);
        enterTimerRef.current = null;
      }
      if (prefersReducedMotion()) {
        setSplashMounted(false);
        setStartupStage('ready');
        return;
      }
      setStartupStage('splash');
      setSplashMounted(true);
      setSplashRunId((prev) => prev + 1);
    };

    window.addEventListener(REPLAY_STARTUP_EVENT, handleReplay);
    return () => {
      disposed = true;
      if (failsafeTimer) clearTimeout(failsafeTimer);
      unlisten?.();
      window.removeEventListener(REPLAY_STARTUP_EVENT, handleReplay);
    };
  }, [runEntranceTransition]);

  useEffect(() => {
    return () => {
      if (enterTimerRef.current) {
        clearTimeout(enterTimerRef.current);
        enterTimerRef.current = null;
      }
    };
  }, []);

  const handleSplashReveal = useCallback(() => {
    runEntranceTransition(true);
  }, [runEntranceTransition]);

  const handleSplashComplete = useCallback(() => {
    setSplashMounted(false);
  }, []);

  const handleSplashSkip = useCallback(() => {
    markSplashPlayed();
    if (enterTimerRef.current) {
      clearTimeout(enterTimerRef.current);
      enterTimerRef.current = null;
    }
    setSplashMounted(false);
    setStartupStage('ready');
  }, []);

  const appTitle = locale === 'zh-CN' ? '星枢启动器' : 'XingShu Launcher';

  useEffect(() => {
    if (typeof document !== 'undefined') {
      document.title = appTitle;
    }
    try {
      const appWin = getCurrentWebviewWindow();
      appWin.setTitle(appTitle).catch((err) => {
        console.warn('Failed to set window title via Tauri:', err);
      });
    } catch {
      // Ignored outside Tauri webview
    }
  }, [appTitle]);

  useEffect(() => {
    let disposed = false;
    let unlisten: (() => void) | undefined;
    let droppingReplay = false;
    const preventNativeDrop = (event: DragEvent) => {
      event.preventDefault();
    };
    window.addEventListener('dragover', preventNativeDrop);
    window.addEventListener('drop', preventNativeDrop);
    try {
      const appWin = getCurrentWebviewWindow();
      appWin
        .onDragDropEvent((event) => {
          if (disposed) return;
          const payload = event.payload;
          if (payload.type === 'enter') droppingReplay = isReplayDrop(pathnameRef.current, payload.paths);
          if (payload.type === 'enter' || payload.type === 'over') {
            setDragOverWindow(!droppingReplay);
          } else if (payload.type === 'leave') {
            droppingReplay = false;
            setDragOverWindow(false);
          } else if (payload.type === 'drop') {
            droppingReplay = false;
            setDragOverWindow(false);
            if (payload.paths?.length) {
              if (isReplayDrop(pathnameRef.current, payload.paths)) {
                window.dispatchEvent(new Event(REPLAY_DROP_HINT));
                return;
              }
              enqueueDroppedModPaths(payload.paths);
              if (pathnameRef.current !== '/extensions/import') {
                navigate('/extensions/import');
              }
            }
          }
        })
        .then((fn) => {
          if (disposed) fn();
          else unlisten = fn;
        })
        .catch(() => {});
    } catch {
      // Ignored outside Tauri webview
    }
    return () => {
      disposed = true;
      setDragOverWindow(false);
      window.removeEventListener('dragover', preventNativeDrop);
      window.removeEventListener('drop', preventNativeDrop);
      unlisten?.();
    };
  }, [navigate]);

  useEffect(() => {
    if (!isTauriRuntime() || isLauncherPreview) return;
    // Mark that the real UI shell mounted so user-initiated closes are distinguished
    // from blank/crashed WebView windows revealed by the splash watchdog.
    void invoke('mark_app_ui_mounted').catch(() => {});
  }, []);

  useEffect(() => {
    if (startupStage !== 'ready' || !isTauriRuntime() || isLauncherPreview) return;
    // Confirm only once the real main WebView has rendered and stayed responsive.
    const timer = window.setTimeout(() => {
      void invoke('confirm_app_update_startup').catch(() => {});
    }, 3500);
    return () => window.clearTimeout(timer);
  }, [startupStage]);

  // 自定义背景图垫在最底层，上面盖一层页面底色，保证字始终看得清。
  const shellStyle = customBgUrl
    ? ({ '--xs-bg-veil': `${Math.round(70 + ((customBgOpacity - 40) / 60) * 22)}%` } as React.CSSProperties)
    : undefined;
  const legacyAttrs = { 'data-pcl-theme': theme, 'data-pcl-scheme': scheme };

  return (
    <LaunchProvider active={showDock || LIVE_ROUTES.has(pathname) || pathname.startsWith('/mod/')}>
      <ModsProvider>
      <div
        className={`xs-root xs-shell xs-stage-${startupStage}${customBgUrl ? ' has-bg' : ''}`}
        data-xs-scheme={scheme}
        style={shellStyle}
      >
        {customBgUrl && (
          <div
            className="xs-shell-bg"
            aria-hidden="true"
            style={{
              backgroundImage: `url("${customBgUrl}")`,
              filter: customBgBlur > 0 ? `blur(${Math.round(customBgBlur * 0.24)}px)` : undefined,
            }}
          />
        )}
        <div className="xs-shell-stage">
          <TopBar />
          {!isLauncherPreview && <UpdatePromptController />}

          <main className="xs-shell-content" ref={contentRef}>
            {rebuilt ? (
              <Outlet />
            ) : (
              <div className="launcher-frame xs-legacy" {...legacyAttrs}>
                <div className="aurora-route-stage">
                  <Outlet />
                </div>
              </div>
            )}
          </main>

          {showDock && <Dock />}
          <LocationDialog />

          {dragOverWindow && (
            <div className="xs-drop-overlay" aria-live="polite">
              <div className="xs-drop-card">
                <strong className="xs-h-section">
                  {locale === 'zh-CN' ? '松手，星枢来检查这个模组' : 'Drop to inspect this mod'}
                </strong>
                <span className="xs-muted">
                  {locale === 'zh-CN'
                    ? '支持 .zip、.rar、.xspkg、.apmm、.bundle，或解压后的模组文件夹'
                    : 'Supports .zip, .rar, .xspkg, .apmm, .bundle, or an extracted mod folder'}
                </span>
              </div>
            </div>
          )}
        </div>

        {splashMounted && (
          <StartupSplash key={splashRunId} active={splashMounted} mode="overlay" onReveal={handleSplashReveal} onComplete={handleSplashComplete} onSkip={handleSplashSkip} />
        )}
        <WindowCloseController />
        <AccountDialogs />
      </div>
      </ModsProvider>
    </LaunchProvider>
  );
};

export const Layout: React.FC = () => {
  if (!isTauriRuntime()) {
    return <AtelierWorkshopLayout />;
  }
  return <DesktopLayout />;
};
