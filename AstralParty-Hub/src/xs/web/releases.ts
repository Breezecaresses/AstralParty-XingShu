import { useEffect, useState } from 'react';
import { PROJECT_SOURCE } from '../../shared/projectSource';

/** 启动器安装包放在哪。版本号从那里的 latest.json 读，读不到时用下面写好的这一版。 */
const CDN = 'https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/assets/launcher-runtime';
const SAFE_TAG = /^v[0-9]+\.[0-9]+\.[0-9]+(?:[-.][0-9A-Za-z]+)*$/;
const SAFE_BUNDLE_REL = /^com\.unity\.addressables\/AssetBundles\/[0-9a-f]{32}\/[0-9a-f]{32}\/__data$/;

export const DESKTOP_RELEASES = `${PROJECT_SOURCE}/releases`;
export const ANDROID_RELEASES = 'https://github.com/Breezecaresses/AstralParty-XingShu-Android/releases';

type Json = Record<string, unknown> | null;

const text = (value: unknown) => (typeof value === 'string' ? value.trim() : '');

const KNOWN = {
  desktopTag: 'v0.3.3',
  androidTag: 'v0.3.0',
  /** 安卓的插件文件，手机下载太慢时可以在这里下好再手动替换。 */
  core: {
    runtimeVersion: '1.0.0-android-preview8.95',
    gameVersion: '3.3.0',
    resourceVersion: '232',
    bundleRelativePath: 'com.unity.addressables/AssetBundles/4da1f23c112208b0f8df2a1327b4e4ce/17e1b6d405394b39e7d2b37c32e33ba5/__data',
    url: `${CDN}/android-preview8.95/candidate.__data`,
  },
};

type Known = typeof KNOWN;

function readTag(body: Json): string | null {
  const tag = text(body?.tag);
  return SAFE_TAG.test(tag) ? tag : null;
}

/** 插件文件的地址只认我们自己存放的位置，别的一律不用。 */
function readCore(body: Json): Known['core'] | null {
  const url = text(body?.candidateUrl);
  if (!url.startsWith(`${CDN}/`)) return null;
  const rel = text(body?.bundleRelativePath);
  return {
    runtimeVersion: text(body?.runtimeVersion) || KNOWN.core.runtimeVersion,
    gameVersion: text(body?.gameVersion) || KNOWN.core.gameVersion,
    resourceVersion: text(body?.resourceVersion) || KNOWN.core.resourceVersion,
    bundleRelativePath: SAFE_BUNDLE_REL.test(rel) ? rel : KNOWN.core.bundleRelativePath,
    url,
  };
}

function releaseLinks({ desktopTag, androidTag }: Pick<Known, 'desktopTag' | 'androidTag'>) {
  return {
    setup: `${CDN}/desktop-releases/${desktopTag}/XingShu_Hub_${desktopTag.slice(1)}_x64-setup.exe`,
    zip: `${CDN}/desktop-releases/${desktopTag}/XingShu_Desktop_${desktopTag.slice(1)}.zip`,
    apk: `${CDN}/android-releases/${androidTag}/XingShu_Android_${androidTag.slice(1)}.apk`,
  };
}

async function readJson(path: string): Promise<Json> {
  try {
    const response = await fetch(`${CDN}/${path}`, { cache: 'no-cache', signal: AbortSignal.timeout?.(8000) });
    const body: unknown = response.ok ? await response.json() : null;
    return body && typeof body === 'object' ? (body as Json) : null;
  } catch {
    return null;
  }
}

/** 打开下载窗口时才去问最新版本，平时浏览不发这几个请求。先到的先用；断网又连上时重问一次。 */
export function useReleases() {
  const [known, setKnown] = useState(KNOWN);
  useEffect(() => {
    let active = true;
    const take = (patch: Partial<Known>) => active && setKnown((current) => ({ ...current, ...patch }));
    const ask = () => {
      void readJson('desktop-releases/latest.json').then(readTag).then((desktopTag) => desktopTag && take({ desktopTag }));
      void readJson('android-releases/latest.json').then(readTag).then((androidTag) => androidTag && take({ androidTag }));
      void readJson('android-core-manifest.json').then(readCore).then((core) => core && take({ core }));
    };
    ask();
    window.addEventListener('online', ask);
    return () => {
      active = false;
      window.removeEventListener('online', ask);
    };
  }, []);
  return { ...known, links: releaseLinks(known) };
}
