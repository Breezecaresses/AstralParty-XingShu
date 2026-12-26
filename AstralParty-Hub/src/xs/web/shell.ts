import { createContext, useContext, useEffect } from 'react';
import { useTranslation } from '../../i18n';
import type { Installable } from './install';

/** 外壳交给各页用的东西。 */
export interface ShellValue {
  /** 打开“下载启动器”。 */
  openDownload: () => void;
  /** 打开“QQ 群”。 */
  openContact: () => void;
  /** 请启动器安装这个模组。启动器没有打开时，外壳会说明怎么办。 */
  install: (mod: Installable) => Promise<void>;
}

export const ShellContext = createContext<ShellValue>({ openDownload: () => {}, openContact: () => {}, install: async () => {} });

export const useShell = () => useContext(ShellContext);

/** 这一页现在是不是夜间。只给要自己上色的图用，平常的颜色写在样式里。 */
export const DarkContext = createContext(false);

/** 当前是不是中文界面。 */
export const useZh = () => useTranslation().locale === 'zh-CN';

/** 浏览器标签上的名字。不传就只写站名。 */
export function usePageTitle(title?: string) {
  const zh = useZh();
  useEffect(() => {
    const site = zh ? '星枢工坊' : 'XingShu Workshop';
    document.title = title ? `${title} · ${site}` : zh ? '星枢工坊 · 吉星派对模组' : 'XingShu Workshop · Astral Party mods';
  }, [title, zh]);
}
