import { useEffect, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';
import type { AppUpdatePhase } from '../../shared/appUpdateCore';

type Entry = {
  at: string;
  status: string;
  previous: string | null;
  version: string | null;
  detail: string | null;
  removed: number;
};

const labels: Record<string, [string, string]> = {
  downloaded: ['下载并校验完成', 'Download verified'],
  reused: ['已复用本地更新包', 'Saved package verified'],
  downloadFailed: ['下载或校验失败', 'Download or verification failed'],
  installed: ['安装成功', 'Installed'],
  failed: ['安装未完成', 'Installation failed'],
  rolledBack: ['安装失败，已回滚', 'Rolled back'],
  recovered: ['已恢复更新前的文件', 'Interrupted update restored'],
  recoveryFailed: ['恢复未完成', 'Recovery failed'],
  confirmed: ['已确认新版启动成功', 'New version confirmed'],
  repaired: ['已核验安装并修复记录', 'Installation verified and records repaired'],
};

function formatEntryTime(raw: unknown, zh: boolean): string {
  if (typeof raw !== 'string' || !raw) return '—';
  const dt = new Date(raw);
  return Number.isNaN(dt.getTime()) ? raw : dt.toLocaleString(zh ? 'zh-CN' : 'en-US');
}

function normalizeEntries(raw: unknown): Entry[] {
  if (!Array.isArray(raw)) return [];
  const out: Entry[] = [];
  for (const item of raw) {
    if (!item || typeof item !== 'object') continue;
    const rec = item as Record<string, unknown>;
    if (typeof rec.status !== 'string' || !rec.status) continue;
    out.push({
      at: typeof rec.at === 'string' ? rec.at : '',
      status: rec.status,
      previous: typeof rec.previous === 'string' ? rec.previous : null,
      version: typeof rec.version === 'string' ? rec.version : null,
      detail: typeof rec.detail === 'string' ? rec.detail : null,
      removed: typeof rec.removed === 'number' && Number.isFinite(rec.removed) ? rec.removed : 0,
    });
  }
  return out;
}

export function AppUpdateHistory({ phase, zh }: { phase: AppUpdatePhase; zh: boolean }) {
  const [open, setOpen] = useState(false);
  const [refresh, setRefresh] = useState(0);
  const [entries, setEntries] = useState<Entry[] | null>(null);
  const [failed, setFailed] = useState(false);
  useEffect(() => {
    if (!open) return;
    let active = true;
    setFailed(false);
    invoke<unknown>('get_app_update_history')
      .then(data => { if (active) setEntries(normalizeEntries(data)); })
      .catch(() => { if (active) setFailed(true); });
    return () => { active = false; };
  }, [open, phase, refresh]);

  return (
    <details className="xingshu-history" onToggle={event => setOpen(event.currentTarget.open)}>
      <summary>{zh ? '更新日志' : 'Update history'}</summary>
      <div className="xingshu-transfer-row">
        <span>{zh ? '本安装目录最近 100 条记录，仅保存在本机。' : 'Last 100 events for this installation, stored locally.'}</span>
        <button className="btn btn-secondary btn-sm" type="button" onClick={() => setRefresh(n => n + 1)}>
          {zh ? '刷新' : 'Refresh'}
        </button>
      </div>
      {failed ? <p role="alert">{zh ? '无法读取更新记录。' : 'Unable to load update history.'}</p>
        : entries === null ? <p>{zh ? '正在读取…' : 'Loading…'}</p>
        : entries.length === 0 ? <p>{zh ? '暂无更新记录。' : 'No updates recorded yet.'}</p>
        : <ol>
          {entries.map((item, index) => (
            <li key={`${item.at || 'entry'}-${index}`}>
              <div className="xingshu-transfer-row">
                <strong>{labels[item.status]?.[zh ? 0 : 1] ?? item.status}</strong>
                <time dateTime={item.at || undefined}>{formatEntryTime(item.at, zh)}</time>
              </div>
              <span>{item.previous || '—'}{item.version && ` → ${item.version}`}</span>
              {item.removed > 0 && (zh ? ` · 已清理 ${item.removed} 个旧文件` : ` · ${item.removed} obsolete files removed`)}
              {item.detail && <div className="xingshu-history-detail">{item.detail}</div>}
            </li>
          ))}
        </ol>}
    </details>
  );
}
