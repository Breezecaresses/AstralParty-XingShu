import { useEffect } from 'react';
import { listen } from '@tauri-apps/api/event';
import { RouterProvider } from 'react-router-dom';
import { router } from './app/router';
import { I18nProvider } from './i18n';
import { api, type DeepLinkPayload } from './shared/api/tauri';
import { isTauriRuntime } from './shared/runtime';
import './App.css';
import './pages/player/library.css';
import './styles/aurora.css';
import './styles/desktop-shell.css';

export function App() {
  useEffect(() => {
    if (!isTauriRuntime()) {
      document.title = '星枢工坊 · 吉星派对 Mod 模组工坊';
      return;
    }
    let active = true;
    let unlistenDeepLink: (() => void) | undefined;

    const navigateTarget = (targetRoute: string | null | undefined) => {
      if (!active || !targetRoute) return;
      const route = targetRoute.startsWith('/') ? targetRoute : `/${targetRoute}`;
      void router.navigate(route);
    };

    void api.takePendingDeepLink().then((deepLink) => {
      if (!active) return;
      if (deepLink?.route) {
        navigateTarget(deepLink.route);
        return;
      }
      return api.getStartupRoute().then((targetRoute) => {
        navigateTarget(targetRoute);
      });
    }).catch(() => {});

    void listen<DeepLinkPayload>('xingshu:deep-link', ({ payload }) => {
      if (payload?.route) {
        navigateTarget(payload.route);
      }
    }).then((fn) => {
      if (!active) fn();
      else unlistenDeepLink = fn;
    }).catch(() => {});

    return () => {
      active = false;
      if (unlistenDeepLink) unlistenDeepLink();
    };
  }, []);

  return (
    <I18nProvider>
      <RouterProvider router={router} />
    </I18nProvider>
  );
}

export default App;
