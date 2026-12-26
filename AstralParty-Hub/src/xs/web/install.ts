import { buildLauncherModDeepLink, isSafeLauncherModRef, launchProtocolUriInBrowser } from '../../shared/launcherDeepLink.ts';
import type { WorkshopModItem } from '../../shared/workshopClient';
import { goOut } from './leaving.ts';

export interface Installable {
  /** 编号或地址里的短名。 */
  ref: string;
  name: string;
  /** 没有要装的文件，在启动器里打开开关就行。 */
  turnsOn?: boolean;
}

/** iPhone 和 iPad。星枢没有给它们用的版本。iPad 自称是苹果电脑，靠触摸点数认出来。 */
export const onApple = () =>
  typeof navigator !== 'undefined' &&
  (/iPhone|iPad|iPod/i.test(navigator.userAgent) || (/Macintosh/.test(navigator.userAgent) && navigator.maxTouchPoints > 1));

/** 手机上不请浏览器打开启动器：安卓启动器没有登记这个地址，点了不会有任何反应。 */
export const onPhone = () => typeof navigator !== 'undefined' && (onApple() || /Android|Mobile/i.test(navigator.userAgent));

/** 启动器装得了的：编号认得出来，而且官方模组或者有站内文件。只有外部链接的装不了。 */
export const canInstall = (mod: { id: string; ref: string; downloadUrl?: string | null }) =>
  isSafeLauncherModRef(mod.ref) && (mod.id.startsWith('xingshu.launcher.') || Boolean(mod.downloadUrl?.startsWith('/api/')));

/**
 * 启动器装得了，就给出要交给它的东西；装不了是 null。没有上架的，启动器里也没有。
 * 不写版本：一个模组有好几份文件时，装哪一份由启动器照玩家的渠道挑，要换一份也在启动器里选。
 */
export function installableOf(item: Pick<WorkshopModItem, 'id' | 'slug' | 'downloadUrl' | 'installKind' | 'status'>, name: string): Installable | null {
  if (item.status && item.status !== 'approved') return null;
  const ref = item.slug || item.id;
  if (!canInstall({ id: item.id, ref, downloadUrl: item.downloadUrl })) return null;
  return { ref, name, turnsOn: item.installKind === 'native_config' };
}

/** 等最多 ms 毫秒，看网页有没有失去焦点：启动器或者浏览器的询问框到了前面，就会失去。stop 一到就不等了。 */
export function leftWithin(ms: number, stop?: AbortSignal): Promise<boolean> {
  return new Promise((done) => {
    const heard = new AbortController();
    const { signal } = heard;
    const end = (left: boolean) => {
      window.clearTimeout(timer);
      heard.abort();
      done(left);
    };
    const timer = window.setTimeout(() => end(false), ms);
    window.addEventListener('blur', () => end(true), { signal });
    window.addEventListener('pagehide', () => end(true), { signal });
    document.addEventListener('visibilitychange', () => end(true), { signal });
    stop?.addEventListener('abort', () => end(false), { signal });
  });
}

/**
 * 请浏览器打开星枢启动器，由启动器确认后安装。
 *
 * 网页没有办法直接知道装没装启动器。装了的话，浏览器会弹出询问或者直接切过去，网页会失去焦点；
 * 等了 wait 毫秒还没有，就当作没有打开，由页面说明怎么办。启动器头一次打开要两三秒。
 */
export async function openInLauncher({ ref }: Installable, wait = 3000): Promise<boolean> {
  const already = !document.hasFocus();
  const left = leftWithin(wait);
  goOut(() => launchProtocolUriInBrowser(buildLauncherModDeepLink(ref)));
  return already || left;
}
