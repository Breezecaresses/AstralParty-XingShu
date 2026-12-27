import { useSyncExternalStore } from 'react';
import { getPlatformAccountSnapshot, platformSessionGeneration } from '../../shared/platformAccountClient.ts';
import { downloadWorkshopModWithVerification, reportWorkshopDownloadComplete } from '../../shared/workshopClient.ts';
import { onApple, onPhone } from './install.ts';
import { guard } from './leaving.ts';
import type { Device } from './mod/packages';

/**
 * 正在下载的文件。整个网页同一时间只下一个；下载时可以去看别的页，进度在右下角。
 */
export interface DownloadFile {
  /** 是哪个按钮点的。 */
  key: string;
  modId: string;
  modName: string;
  /** 介绍页的地址。 */
  to: string;
  url: string;
  fileName: string;
  versionId?: string | null;
  bytes?: number | null;
  /** 给什么设备用的。怎么安装要看它，也看现在用的是什么设备。 */
  device: Device;
  /** 还没有通过审核的：作者和管理员才下得到，不计下载次数。 */
  review?: boolean;
  /** 下载完，服务器给的新次数。 */
  onCount?: (total: number | undefined, version: number | undefined) => void;
}

export interface Downloads {
  file: DownloadFile | null;
  /** 不知道总大小时是 null。 */
  percent: number | null;
  /** 上一个下得怎么样。没有成功的，error 是当时抛出来的东西，写给人看的话由 failedText 来说。 */
  last: { file: DownloadFile; ok: boolean; error?: unknown } | null;
}

/** 刚开始这么久以内的“取消”不算：双击“下载”时，第二下正好点在它上面。 */
const SETTLING = 600;

const NOTHING: Downloads = { file: null, percent: null, last: null };
const listeners = new Set<() => void>();
let now = NOTHING;
let stop: AbortController | null = null;
let since = 0;

function set(next: Partial<Downloads>) {
  now = { ...now, ...next };
  listeners.forEach((listener) => listener());
}

/** 登录凭据只发给自己的网站。 */
const tokenFor = ({ url }: DownloadFile) => (url.startsWith('/api/') ? getPlatformAccountSnapshot().token : null);

/** 文件已经存好了，再告诉服务器多了一次下载。不等它回话：服务器慢的时候，按钮不用一直停在 100%。 */
function count(file: DownloadFile, bytesReceived: number, session: number) {
  // 大文件传完以前可能已经换了账号。保留保存结果，不借用新会话上报，也不回写上次登录的回执。
  if (platformSessionGeneration() !== session) return;
  reportWorkshopDownloadComplete(file.modId, { versionId: file.versionId, bytesReceived }, tokenFor(file)).then(
    ({ downloads, versionDownloads }) => {
      if (platformSessionGeneration() === session) file.onCount?.(downloads, versionDownloads);
    },
    () => {},
  );
}

export async function startDownload(file: DownloadFile): Promise<void> {
  if (now.file) return;
  const mine = new AbortController();
  stop = mine;
  since = performance.now();
  set({ file, percent: null, last: null });
  guard('download', true);
  let last: Downloads['last'] = { file, ok: true };
  try {
    const session = platformSessionGeneration();
    const result = await downloadWorkshopModWithVerification({
      modId: file.modId,
      urlOrPath: file.url,
      fileName: file.fileName,
      versionId: file.versionId,
      expectedBytes: file.bytes,
      token: tokenFor(file),
      countCompletion: false,
      signal: mine.signal,
      onProgress: ({ percent }) => {
        if (percent !== now.percent) set({ percent });
      },
    });
    if (!result.completed) last = null;
    else if (!file.review) count(file, result.bytesReceived, session);
  } catch (error) {
    last = mine.signal.aborted ? null : { file, ok: false, error };
  } finally {
    stop = null;
    guard('download', false);
    set({ file: null, percent: null, last });
  }
}

/**
 * 没有下载成功，是为什么。服务器和共用代码给的原因只有中文，断网时又是浏览器自己的英文：
 * 认得出来的按界面的语言重写，认不出来的中文原因只写在中文界面里。
 */
export function failedText(error: unknown, zh: boolean): string {
  const said = error instanceof Error ? error.message : '';
  const why = () => {
    if (error instanceof TypeError) return zh ? '网络中断了，请检查网络后再试。' : 'Check your connection, then try again.';
    if (/不完整|未完整/u.test(said)) return zh ? '文件没有传完，请再试一次。' : 'The file did not arrive in full. Try again.';
    if (/\((404|410)\)/u.test(said)) return zh ? '这个文件已经不在了。' : 'The file is no longer there.';
    return zh ? (said && !/\(\d+\)/u.test(said) ? said : '请稍后再试。') : 'Try again later.';
  };
  return `${zh ? '没有下载成功。' : 'The download failed. '}${why()}`;
}

export const cancelDownload = () => {
  if (performance.now() - since > SETTLING) stop?.abort();
};
/** 结果看过了，收起来。写明是哪一次的，只收那一次的。 */
export const forgetDownload = (which?: Downloads['last']) => {
  if (!which || now.last === which) set({ last: null });
};

/** 下载完了怎么装：先看文件是给什么设备的，再看现在用的是什么设备。 */
export function howToInstall(device: Device, zh: boolean): string {
  const phone = onPhone() && !onApple();
  if (device === 'pc' && onPhone()) return zh ? '这是电脑版文件，请在电脑上安装。' : 'This file is for PC. Install it on your computer.';
  if (device === 'phone' && !phone) return zh ? '把文件传到安卓手机，再在安卓启动器的“模组”页点“导入本地包”。' : 'Send it to your Android phone, then open Mods in the launcher there and import it.';
  if (onApple()) return zh ? '请在 Windows 电脑或者安卓手机上安装。' : 'Install it on a Windows PC or an Android phone.';
  return phone
    ? zh ? '在安卓启动器的“模组”页点“导入本地包”，选择这个文件。' : 'In the Android launcher, open Mods and import this file.'
    : zh ? '把文件拖进星枢启动器的窗口就能安装，不用解压。' : 'Drag the file into the XingShu launcher window to install it. No need to unzip.';
}

const subscribe = (listener: () => void) => {
  listeners.add(listener);
  return () => listeners.delete(listener);
};

export const useDownloads = () => useSyncExternalStore(subscribe, () => now, () => NOTHING);
