import type { UpdateProgress } from '../shared/appUpdateCore';

const mb = (bytes: number) => (bytes / 1048576).toFixed(1);

function remaining(seconds: number, zh: boolean): string {
  if (seconds < 60) return zh ? `约剩 ${seconds} 秒` : `~${seconds}s left`;
  const minutes = Math.ceil(seconds / 60);
  return zh ? `约剩 ${minutes} 分钟` : `~${minutes} min left`;
}

export function UpdateDownloadProgress({ progress, zh, compact = false }: {
  progress: UpdateProgress | null;
  zh: boolean;
  compact?: boolean;
}) {
  if (!progress) return <span role={compact ? undefined : 'status'}>{zh ? '正在检查更新包和下载源…' : 'Checking package and sources…'}</span>;
  const { downloaded, total, bytesPerSecond, verifying } = progress;
  const percent = total > 0 ? Math.min(100, Math.max(0, Math.floor((downloaded / total) * 100))) : 0;
  const label = verifying || (total > 0 && downloaded >= total)
    ? (zh ? '正在校验更新包…' : 'Verifying package…')
    : (zh ? `正在下载 ${percent}%` : `Downloading ${percent}%`);
  if (compact) return <span>{label}</span>;
  const speed = bytesPerSecond >= 1048576
    ? `${mb(bytesPerSecond)} MB/s` : `${Math.ceil(bytesPerSecond / 1024)} KB/s`;
  return (
    <div className="xingshu-transfer">
      <div className="xingshu-transfer-row">
        <strong>{label}</strong>
        <span>{mb(downloaded)} / {mb(total)} MB</span>
      </div>
      <div className="xingshu-update-progress-track" role="progressbar"
        aria-label={zh ? '下载进度' : 'Download progress'} aria-valuemin={0} aria-valuemax={100} aria-valuenow={percent}>
        <div className="xingshu-update-progress-bar" style={{ width: `${percent}%` }} />
      </div>
      {!verifying && downloaded < total && bytesPerSecond > 0 && (
        <div className="xingshu-transfer-row">
          <span>{zh ? '平均速度' : 'Average speed'} {speed}</span>
          <span>{remaining(Math.ceil((total - downloaded) / bytesPerSecond), zh)}</span>
        </div>
      )}
    </div>
  );
}
