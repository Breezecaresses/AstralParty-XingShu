import type { CSSProperties, ReactNode } from 'react';
import { usePlatformAccount } from '../../../shared/platformAccountClient';
import type { WorkshopVersionEntry } from '../../../shared/workshopClient';
import { cancelDownload, failedText, howToInstall, startDownload, useDownloads, type DownloadFile } from '../downloads';
import type { WebMod } from '../mods/webMod';
import { useZh } from '../shell';
import { useOnce } from '../useOnce';
import { isApproved, type Device } from './packages';
import type { Patch } from './useModDetail';

export const keyOf = (mod: WebMod, entry: WorkshopVersionEntry) => `${mod.id}|${entry.id ?? `${entry.version}|${entry.fileName}`}`;

/** 要下载的这个文件。下载完把新的次数写回页面上。模组或者这个版本还没有通过审核的，要带着登录凭据去取，也不算下载次数。 */
export function toFile(mod: WebMod, entry: WorkshopVersionEntry, device: Device, patch: Patch): DownloadFile {
  return {
    key: keyOf(mod, entry),
    modId: mod.id,
    modName: mod.title,
    to: mod.to,
    url: entry.downloadUrl ?? '',
    fileName: entry.fileName || `${mod.item.slug || mod.id}-${entry.version || 'latest'}.zip`,
    versionId: entry.id,
    bytes: entry.sizeBytes,
    device,
    review: !isApproved(mod.item.status) || !isApproved(entry.reviewStatus),
    // 只改这个文件的次数，别的照现在的：下载的时候可能又传了新版本。
    onCount: (total, version) => patch(({ versions }) => ({
      ...(total !== undefined && { downloads: total }),
      ...(version !== undefined && versions && { versions: versions.map((one) => (one.id === entry.id ? { ...one, downloads: version } : one)) }),
    })),
  };
}

/** 下载按钮。点了以后，按钮自己变成进度，再点一下取消；同一时间只下一个。label 念的是整句，name 是文件叫什么，取消时用。 */
export function DownloadButton({ file, className = '', label, name = '', children }: { file: DownloadFile; className?: string; label?: string; name?: string; children: ReactNode }) {
  const zh = useZh();
  const { file: running, percent } = useDownloads();
  usePlatformAccount(); // 登录状态变了，凭据也跟着变
  // 两种样子是同一个按钮：双击“取消”，第二下不能又重新开始下。
  const mine = running?.key === file.key;
  const once = useOnce(() => (mine ? cancelDownload() : void startDownload(file)));
  if (mine) {
    return (
      <button type="button" className={`xs-btn ${className} xsd-running`} style={{ '--done': `${percent ?? 0}%` } as CSSProperties} {...once} aria-label={zh ? `取消下载${name}` : `Cancel the download${name && ` of ${name}`}`}>
        <span>{percent === null ? (zh ? '正在连接' : 'Connecting') : `${percent}%`}</span>
        <small>{zh ? '取消' : 'Cancel'}</small>
      </button>
    );
  }
  return (
    <button type="button" className={`xs-btn ${className}`} aria-disabled={Boolean(running) || undefined} title={running ? (zh ? '等正在下载的那个完成，再下这个' : 'Another download is running') : undefined} aria-label={label} {...once}>
      {children}
    </button>
  );
}

/** 下载完了怎么装，或者为什么没有下载成功。读屏软件由 Downloading.tsx 里那一行来念，这里不再念一遍。 */
export function DownloadSaid({ keys }: { keys: readonly string[] }) {
  const zh = useZh();
  const { last } = useDownloads();
  if (!last || !keys.includes(last.file.key)) return null;
  const { ok, error, file } = last;
  return (
    <p className="xsd-said" data-bad={!ok || undefined}>
      <span>{!ok ? failedText(error, zh) : file.review ? (zh ? '待审核的文件已下载，不计入下载次数。' : 'Downloaded for review; not counted.') : `${zh ? '已下载。' : 'Downloaded. '}${howToInstall(file.device, zh)}`}</span>
    </p>
  );
}
