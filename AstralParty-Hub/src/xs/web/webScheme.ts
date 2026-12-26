import { getSchemePreference, setSchemePreference } from '../scheme';

const OLD_THEME_KEY = 'xingshu.atelier.theme';
const OLD_FX_KEY = 'xingshu.atelier.fx';

/**
 * 旧网页把“夜间”存在自己的键里，新网页和启动器共用 xingshu.ui.scheme。
 * 第一次打开新网页时搬过来，搬完就删掉旧的，以后不会再盖掉用户新选的。
 */
export function adoptOldTheme(): void {
  try {
    const old = localStorage.getItem(OLD_THEME_KEY);
    localStorage.removeItem(OLD_FX_KEY);
    if (old === null) return;
    if (getSchemePreference() === 'system') {
      if (old === 'twilight') setSchemePreference('dark');
      else if (old === 'light') setSchemePreference('light');
    }
    localStorage.removeItem(OLD_THEME_KEY);
  } catch {
    // 读不了本机存储时跟随系统。
  }
}
