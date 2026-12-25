import type { ReactNode } from 'react';
import { createBrowserRouter, Navigate } from 'react-router-dom';
import { Layout } from './layout/Layout';
import { GameAccountCenter } from '../pages/account/GameAccountCenter';
import { PersonalStatsPage } from '../pages/workshop-atelier/PersonalStatsPage';
import { ReplayAnalyzerPage } from '../pages/player/ReplayAnalyzerPage';
import { isTauriRuntime, routerBasename } from '../shared/runtime';
import { ModsPage } from '../pages/extensions/ModsPage';
import { WorkshopCreatorPage } from '../pages/extensions/WorkshopCreatorPage';
import { PackagesPage } from '../pages/packages/PackagesPage';
import { SettingsPage } from '../xs/launcher/SettingsPage';
import { HomePage } from '../xs/launcher/HomePage';
import { ModsPage as LauncherModsPage } from '../xs/launcher/ModsPage';
import { ToolsPage as LauncherToolsPage } from '../xs/launcher/IndexPages';
import { ModrinthAuthorPage } from '../pages/workshop-web/ModrinthAuthorPage';
import { ModrinthAdminPage } from '../pages/workshop-web/ModrinthAdminPage';
import { ModrinthProjectDetailPage } from '../pages/workshop-web/ModrinthProjectDetailPage';
import { ModrinthPluginGuidePage } from '../pages/workshop-web/ModrinthPluginGuidePage';
import { PlatformAccountPage } from '../pages/account/PlatformAccountPage';
import { PluginSdkGuidePage } from '../pages/tools/PluginSdkGuidePage';
import { AtelierBridgePage } from '../pages/workshop-atelier/AtelierWorkshopLayout';
import { AtelierHomePage } from '../pages/workshop-atelier/AtelierHomePage';
import { BotGuidePage } from '../pages/workshop-atelier/BotGuidePage';
import { GameStatsPage } from '../pages/workshop-atelier/GameStatsPage';

const desktopOnly = (element: ReactNode) =>
  isTauriRuntime() ? element : <Navigate to="/extensions/mods" replace />;

export const router = createBrowserRouter([
  {
    path: '/',
    element: <Layout />,
    children: [
      {
        index: true,
        element: (
          <Navigate
            to={
              isTauriRuntime() &&
              typeof window !== 'undefined' &&
              (window.location.search.includes('spectator') || window.location.hash.includes('spectator'))
                ? '/spectator'
                : isTauriRuntime() &&
                  typeof window !== 'undefined' &&
                  (window.location.search.includes('diagnostics') || window.location.hash.includes('diagnostics'))
                ? '/diagnostics'
                : `/dashboard${typeof window !== 'undefined' ? window.location.search : ''}`
            }
            replace
          />
        ),
      },
      {
        path: 'dashboard',
        element: isTauriRuntime() ? <HomePage /> : <AtelierHomePage />,
      },
      { path: 'tools', element: desktopOnly(<LauncherToolsPage />) },
      { path: 'extensions/launcher', element: desktopOnly(<LauncherModsPage />) },
      {
        path: 'player/card',
        lazy: async () => {
          const { SharedPlayerPage } = await import('../pages/account/ProfileSharing');
          return { element: isTauriRuntime() ? <SharedPlayerPage /> : <AtelierBridgePage><SharedPlayerPage /></AtelierBridgePage> };
        },
      },
      // Player & Game Data Centers (Desktop)
      {
        path: 'player/profile',
        element: <Navigate to="/extensions/mods" replace />,
      },
      {
        path: 'player/accounts',
        element: desktopOnly(<GameAccountCenter />),
      },
      {
        path: 'account',
        element: isTauriRuntime() ? (
          <GameAccountCenter />
        ) : (
          <AtelierBridgePage>
            <PlatformAccountPage />
          </AtelierBridgePage>
        ),
      },
      {
        path: 'platform-account',
        element: isTauriRuntime() ? (
          <PlatformAccountPage />
        ) : (
          <AtelierBridgePage>
            <PlatformAccountPage />
          </AtelierBridgePage>
        ),
      },
      {
        path: 'mod/:modId',
        element: isTauriRuntime() ? (
          <div className="mr-web-root" style={{ minHeight: 'auto', borderRadius: 14 }}>
            <ModrinthProjectDetailPage />
          </div>
        ) : (
          <AtelierBridgePage>
            <ModrinthProjectDetailPage />
          </AtelierBridgePage>
        ),
      },
      {
        path: 'author/:authorKey',
        element: isTauriRuntime() ? (
          <div className="mr-web-root" style={{ minHeight: 'auto', borderRadius: 14 }}>
            <ModrinthAuthorPage />
          </div>
        ) : (
          <AtelierBridgePage>
            <ModrinthAuthorPage />
          </AtelierBridgePage>
        ),
      },
      {
        path: 'admin',
        element: isTauriRuntime() ? (
          <div className="mr-web-root" style={{ minHeight: 'auto', borderRadius: 14 }}>
            <ModrinthAdminPage />
          </div>
        ) : (
          <AtelierBridgePage>
            <ModrinthAdminPage />
          </AtelierBridgePage>
        ),
      },
      {
        path: 'account/center',
        element: desktopOnly(<GameAccountCenter />),
      },
      {
        path: 'player/characters',
        element: <Navigate to="/extensions/mods" replace />,
      },
      {
        path: 'player/cards',
        element: <Navigate to="/extensions/mods" replace />,
      },
      {
        path: 'player/chips',
        element: <Navigate to="/extensions/mods" replace />,
      },
      {
        path: 'player/maps',
        element: <Navigate to="/extensions/mods" replace />,
      },
      {
        path: 'player/matches',
        element: <Navigate to="/extensions/mods" replace />,
      },
      {
        path: 'player/replay',
        // 回放分析页不依赖启动器（Tauri）功能，网页版包裹 AtelierBridgePage 保持统一顶部返回导航
        element: isTauriRuntime() ? (
          <ReplayAnalyzerPage />
        ) : (
          <AtelierBridgePage>
            <ReplayAnalyzerPage />
          </AtelierBridgePage>
        ),
      },
      // XingShu Core Integration (Desktop)
      {
        path: 'room',
        element: <Navigate to="/extensions/mods" replace />,
      },
      {
        path: 'runtime',
        element: desktopOnly(<Navigate to="/diagnostics?section=runtime" replace />),
      },
      {
        path: 'spectator',
        element: <Navigate to="/extensions/mods" replace />,
      },
      {
        path: 'bridge',
        element: <Navigate to="/extensions/mods" replace />,
      },
      // Extensions & Packages
      {
        path: 'extensions/plugins',
        element: desktopOnly(<Navigate to="/diagnostics?section=runtime" replace />),
      },
      {
        path: 'extensions/mods',
        element: isTauriRuntime() ? <ModsPage /> : <AtelierHomePage initialScrollToExplorer />,
      },
      {
        path: 'extensions/plugin-guide',
        element: isTauriRuntime() ? (
          <PluginSdkGuidePage />
        ) : (
          <AtelierBridgePage>
            <ModrinthPluginGuidePage />
          </AtelierBridgePage>
        ),
      },
      {
        path: 'tools/plugin-guide',
        element: isTauriRuntime() ? <PluginSdkGuidePage /> : <Navigate to="/extensions/plugin-guide" replace />,
      },
      {
        path: 'bot',
        element: <BotGuidePage />,
      },
      {
        path: 'stats',
        element: <GameStatsPage />,
      },
      {
        path: 'stats/me',
        element: isTauriRuntime() ? <Navigate to="/player/matches" replace /> : <PersonalStatsPage />,
      },
      {
        path: 'data',
        element: <Navigate to="/stats" replace />,
      },
      {
        path: 'bot-guide',
        element: <Navigate to="/bot" replace />,
      },
      {
        path: 'extensions/bot-guide',
        element: <Navigate to="/bot" replace />,
      },
      {
        path: 'extensions/creator',
        element: isTauriRuntime() ? (
          <WorkshopCreatorPage />
        ) : (
          <AtelierBridgePage>
            <WorkshopCreatorPage />
          </AtelierBridgePage>
        ),
      },
      {
        path: 'extensions/packages',
        element: desktopOnly(<PackagesPage />),
      },
      {
        path: 'extensions/import',
        element: desktopOnly(<Navigate to="/extensions/mods" replace />),
      },
      // Maintenance & System (Desktop)
      {
        path: 'maintenance/transactions',
        element: <Navigate to="/extensions/mods" replace />,
      },
      {
        path: 'maintenance/backups',
        element: <Navigate to="/extensions/mods" replace />,
      },
      {
        path: 'diagnostics',
        element: <Navigate to="/extensions/mods" replace />,
      },
      {
        path: 'settings',
        element: isTauriRuntime() ? <SettingsPage /> : <Navigate to="/account?tab=settings" replace />,
      },
      {
        path: 'atelier',
        element: <Navigate to="/dashboard" replace />,
      },
      {
        path: 'atelier/*',
        element: <Navigate to="/dashboard" replace />,
      },
      {
        path: '*',
        element: <Navigate to="/dashboard" replace />,
      },
    ],
  },
], { basename: routerBasename() });
