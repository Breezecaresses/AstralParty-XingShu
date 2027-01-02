import { lazy, Suspense, useEffect } from 'react';
import { listen } from '@tauri-apps/api/event';
import { createBrowserRouter, Navigate, RouterProvider, useNavigate } from 'react-router-dom';
import { I18nProvider } from '../i18n';
import { api, type DeepLinkPayload } from '../shared/api/tauri';
import { HANDS_GUIDE_ROUTE } from '../shared/launcherDeepLink';
import { isTauriRuntime } from '../shared/runtime';
import { HomePage } from '../xs/launcher/HomePage';
import { ModsPage } from '../xs/launcher/ModsPage';
import { DataPage, ToolsPage } from '../xs/launcher/IndexPages';
import { ImportModsPage } from '../xs/launcher/ImportPage';
import { SettingsPage } from '../xs/launcher/SettingsPage';
import { PageTrouble } from '../xs/launcher/PageTrouble';
import { feedbackDesk } from '../xs/launcher/feedback/feedbackDesk';
import { AltFollower } from '../xs/launcher/hands/AltFollower';
import { DesktopLayout } from './layout/Layout';
import '../App.css';
import '../pages/player/library.css';
import '../styles/aurora.css';
import '../styles/desktop-shell.css';

const isModulePanel = new URLSearchParams(window.location.search).get('window') === 'module-ball';
const ModulePanel = lazy(async () => ({ default: (await import('../xs/launcher/ball/BallWindow')).BallWindow }));

if (isModulePanel) document.documentElement.classList.add('xingshu-module-ball');

function LauncherLayout() {
  const navigate = useNavigate();
  useEffect(() => {
    if (!isTauriRuntime()) return;
    let active = true;
    let stop: (() => void) | undefined;
    void listen<string>('xingshu:manage-module', ({ payload }) => {
      if (active && typeof payload === 'string' && /^[a-z0-9-]{2,64}$/.test(payload)) {
        navigate(`/extensions/launcher?section=discover&module=${encodeURIComponent(payload)}`);
      }
    }).then((unlisten) => {
      if (active) stop = unlisten;
      else unlisten();
    }).catch(() => {});
    return () => { active = false; stop?.(); };
  }, [navigate]);

  // 网页上的“用星枢启动器安装”、游戏里的“写反馈”和看不到队友手牌时的提示会用 xingshu:// 唤起启动器，后端把它换成启动器里的一个地址交过来。
  // 这里只负责转到那个地址，装不装由用户在页面上决定。
  // 启动器原本没开时，地址先存在后端，等页面准备好了来取；已经开着时，后端直接发事件。
  // 先听事件、再去取，两步之间来的也不会漏。
  useEffect(() => {
    if (!isTauriRuntime()) return;
    let active = true;
    let stop: (() => void) | undefined;
    const open = (link: DeepLinkPayload | null | undefined) => {
      if (!active || !link?.route) return;
      if (link.route === '/feedback') feedbackDesk.open({ mod: 'system.runtime', platform: 'pc' });
      else if (link.route === HANDS_GUIDE_ROUTE || link.route.startsWith('/extensions/launcher')) navigate(link.route);
    };
    void listen<DeepLinkPayload>('xingshu:deep-link', ({ payload }) => {
      open(payload);
      // 后端还留着同样的一份，取走它，不然页面重新加载时会再跳一次。
      void api.takePendingDeepLink();
    }).then((unlisten) => {
      if (active) stop = unlisten;
      else unlisten();
    }).catch(() => {}).then(async () => {
      if (active) open(await api.takePendingDeepLink());
    });
    return () => { active = false; stop?.(); };
  }, [navigate]);
  return (
    <>
      <AltFollower />
      <DesktopLayout />
    </>
  );
}

const router = isModulePanel ? null : createBrowserRouter([{
  path: '/',
  element: <LauncherLayout />,
  errorElement: <PageTrouble shell />,
  // 中间这一层没有地址，只为了出错时留住外壳：哪一页出错就只换掉哪一页。
  children: [{
    errorElement: <PageTrouble />,
    children: [
      { index: true, element: <Navigate to="/dashboard" replace /> },
      { path: 'dashboard', element: <HomePage /> },
      { path: 'customize', lazy: async () => ({ Component: (await import('../xs/launcher/GameLookPage')).GameLookPage }) },
      { path: 'extensions/launcher', element: <ModsPage /> },
      { path: 'extensions/import', element: <ImportModsPage /> },
      { path: 'extensions/mods', element: <Navigate to="/extensions/import" replace /> },
      { path: 'extensions/android', lazy: async () => ({ Component: (await import('../xs/launcher/android/AndroidPage')).AndroidPage }) },
      { path: 'data', element: <DataPage /> },
      { path: 'player/accounts', lazy: async () => ({ Component: (await import('../xs/launcher/account/GameAccountsPage')).GameAccountsPage }) },
      { path: 'account', element: <Navigate to="/player/accounts" replace /> },
      { path: 'platform-account', lazy: async () => ({ Component: (await import('../xs/launcher/account/AccountPage')).AccountPage }) },
      { path: 'author/:authorKey', lazy: async () => ({ Component: (await import('../xs/launcher/account/AuthorPage')).AuthorPage }) },
      { path: 'mod/:modId', lazy: async () => ({ Component: (await import('../xs/launcher/ModPage')).ModPage }) },
      { path: 'hands', lazy: async () => ({ Component: (await import('../xs/launcher/hands/HandsGuidePage')).HandsGuidePage }) },
      { path: 'tools', element: <ToolsPage /> },
      { path: 'tools/plugin-guide', lazy: async () => ({ Component: (await import('../pages/tools/PluginSdkGuidePage')).PluginSdkGuidePage }) },
      { path: 'player/replay', lazy: async () => ({ Component: (await import('../xs/launcher/data/replay/ReplayPage')).default }) },
      { path: 'player/profile', lazy: async () => ({ Component: (await import('../xs/launcher/data/ProfilePage')).ProfilePage }) },
      { path: 'player/matches', lazy: async () => ({ Component: (await import('../xs/launcher/data/MatchesPage')).MatchesPage }) },
      { path: 'player/characters', lazy: async () => ({ Component: (await import('../xs/launcher/data/codex/CharactersPage')).CharactersPage }) },
      { path: 'player/cards', lazy: async () => ({ Component: (await import('../xs/launcher/data/codex/CardsPage')).CardsPage }) },
      { path: 'player/chips', lazy: async () => ({ Component: (await import('../xs/launcher/data/codex/ChipsPage')).ChipsPage }) },
      { path: 'player/maps', lazy: async () => ({ Component: (await import('../xs/launcher/data/codex/MapsPage')).MapsPage }) },
      { path: 'player/scenes', lazy: async () => ({ Component: (await import('../xs/launcher/scenes/ScenesPage')).ScenesPage }) },
      { path: 'spectator', lazy: async () => ({ Component: (await import('../xs/launcher/tools/spectator/SpectatorPage')).SpectatorPage }) },
      { path: 'bridge', lazy: async () => ({ Component: (await import('../xs/launcher/tools/BridgePage')).BridgePage }) },
      { path: 'room', lazy: async () => ({ Component: (await import('../xs/launcher/tools/RoomPage')).RoomPage }) },
      { path: 'diagnostics', lazy: async () => ({ Component: (await import('../xs/launcher/DiagnosticsPage')).DiagnosticsPage }) },
      { path: 'extensions/packages', element: <Navigate to="/extensions/android" replace /> },
      { path: 'maintenance/transactions', lazy: async () => ({ Component: (await import('../xs/launcher/RecordsPages')).InstallHistoryPage }) },
      { path: 'maintenance/backups', lazy: async () => ({ Component: (await import('../xs/launcher/RecordsPages')).BackupsPage }) },
      { path: 'settings', element: <SettingsPage /> },
      { path: '*', element: <Navigate to="/dashboard" replace /> },
    ],
  }],
}]);

export default function LauncherApp() {
  return (
    <I18nProvider>
      {router ? <RouterProvider router={router} /> : <Suspense fallback={null}><ModulePanel /></Suspense>}
    </I18nProvider>
  );
}
