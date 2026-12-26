import { useEffect } from 'react';
import { RouterProvider } from 'react-router-dom';
import './xs/web/reset.css';
import { preloadOnIntent } from './app/preload';
import { router } from './app/router';
import { I18nProvider } from './i18n';

/** 网页的入口。启动器的在 app/LauncherApp.tsx。 */
export function App() {
  useEffect(() => preloadOnIntent(router), []);
  return (
    <I18nProvider>
      <RouterProvider router={router} />
    </I18nProvider>
  );
}

export default App;
