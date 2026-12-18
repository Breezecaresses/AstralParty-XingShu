import React, { useEffect, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { openExternalUrl, isLauncherPreview, isTauriRuntime } from '../../shared/runtime';
import { DesktopOnlyBanner } from '../../components/DesktopOnlyBanner';
import { PROJECT_SOURCE, PROJECT_SOURCE_LABEL } from '../../shared/projectSource';
import { api } from '../../shared/api/tauri';
import type { GameInstallation, ProbeResult, ProviderMetadata } from '../../shared/types';
import { Folder, Save, Database, Shield, RefreshCw, Globe, Check, Trash2, Minimize2 } from 'lucide-react';
import { NavLink } from 'react-router-dom';
import { useTranslation } from '../../i18n';
import { AppUpdatePanel } from './AppUpdatePanel';
import { useCloseBehavior, type CloseBehaviorMode } from '../../shared/closeBehavior';

type CacheCategorySummary = { key: string; label: string; bytes: number; files: number };
type CacheSummary = { totalBytes: number; totalFiles: number; categories: CacheCategorySummary[] };
type CacheCleanupResult = {
  freedBytes: number;
  removedFiles: number;
  skippedLockedFiles: number;
  remainingBytes: number;
  remainingFiles: number;
  categories: CacheCategorySummary[];
};

function formatCacheBytes(bytes: number): string {
  if (!Number.isFinite(bytes) || bytes <= 0) return '0 B';
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  if (bytes < 1024 * 1024 * 1024) return `${(bytes / (1024 * 1024)).toFixed(2)} MB`;
  return `${(bytes / (1024 * 1024 * 1024)).toFixed(2)} GB`;
}

export const SettingsPage: React.FC = () => {
  const { locale, setLocale, t } = useTranslation();
  const isZh = locale === 'zh-CN';
  const [game, setGame] = useState<GameInstallation | null>(null);
  const [manualPath, setManualPath] = useState('');
  const [providers, setProviders] = useState<Array<[ProviderMetadata, ProbeResult]>>([]);
  const [saving, setSaving] = useState(false);
  const [message, setMessage] = useState<{ text: string; isError: boolean } | null>(null);
  const [cacheSummary, setCacheSummary] = useState<CacheSummary | null>(null);
  const [cacheBusy, setCacheBusy] = useState(false);
  const [cacheNotice, setCacheNotice] = useState<{ text: string; isError: boolean } | null>(null);
  const [closeBehavior, setCloseBehaviorMode] = useCloseBehavior();

  const loadCacheSummary = async () => {
    if (!isTauriRuntime()) return;
    try {
      const summary = await invoke<CacheSummary>('get_hub_cache_summary');
      setCacheSummary(summary);
    } catch {
      // ignore if unavailable
    }
  };

  const loadData = () => {
    api.getPrimaryGame().then((g) => {
      setGame(g);
      if (g) setManualPath(g.install_path);
    });

    api.probeProviders().then(setProviders).catch(console.error);
    void loadCacheSummary();
  };

  useEffect(() => {
    loadData();
  }, []);

  const handleClearCache = async () => {
    if (!isTauriRuntime() || cacheBusy) return;
    setCacheBusy(true);
    setCacheNotice(null);
    try {
      const res = await invoke<CacheCleanupResult>('clear_hub_caches');
      setCacheSummary({
        totalBytes: res.remainingBytes,
        totalFiles: res.remainingFiles,
        categories: res.categories,
      });
      const lockNote = res.skippedLockedFiles > 0
        ? (isZh ? `（已跳过 ${res.skippedLockedFiles} 个运行中占用的页面缓存文件）` : ` (${res.skippedLockedFiles} in-use files skipped)`)
        : '';
      setCacheNotice({
        text: isZh
          ? `已清理 ${res.removedFiles} 个缓存文件，释放 ${formatCacheBytes(res.freedBytes)}${lockNote}`
          : `Cleared ${res.removedFiles} cached files, freed ${formatCacheBytes(res.freedBytes)}${lockNote}`,
        isError: false,
      });
    } catch (e: any) {
      setCacheNotice({
        text: typeof e?.message === 'string' ? e.message : String(e),
        isError: true,
      });
    } finally {
      setCacheBusy(false);
    }
  };

  const handleSavePath = async () => {
    if (!manualPath.trim()) return;
    setSaving(true);
    setMessage(null);
    try {
      const updated = await api.setManualGamePath(manualPath.trim());
      setGame(updated);
      setManualPath(updated.install_path);
      setMessage({ text: t('settings.savedSuccess'), isError: false });
    } catch (e: any) {
      setMessage({ text: e.message || String(e), isError: true });
    } finally {
      setSaving(false);
    }
  };

  return (
    <div data-update-busy={saving || cacheBusy || manualPath !== (game?.install_path ?? '')}>
      <div style={{ marginBottom: 20 }}>
        <h1 style={{ fontSize: 22, fontWeight: 700 }}>{t('settings.title')}</h1>
        <p style={{ color: 'var(--text-secondary)', fontSize: 13, marginTop: 4 }}>
          {t('settings.subtitle')}
        </p>
      </div>

      <div style={{ display: 'flex', flexDirection: 'column', gap: 20 }}>
        <DesktopOnlyBanner feature="diagnostics" compact />
        {!isLauncherPreview && <AppUpdatePanel />}
        {/* Close Window & System Tray Behavior */}
        <section className="panel">
          <div className="panel-header">
            <div className="xingshu-update-panel-heading">
              <h2 className="panel-title">
                <Minimize2 size={18} color="var(--primary)" />
                <span>{isZh ? '关闭窗口与后台托盘' : 'Window Close & System Tray'}</span>
              </h2>
              <span className={`xingshu-update-mode-pill${closeBehavior === 'minimize_to_tray' ? ' is-auto' : ''}`}>
                {closeBehavior === 'minimize_to_tray'
                  ? (isZh ? '默认缩小到后台' : 'Default: Minimize to tray')
                  : closeBehavior === 'quit'
                    ? (isZh ? '直接退出星枢' : 'Default: Exit Hub')
                    : (isZh ? '每次关闭时询问' : 'Ask every time')}
              </span>
            </div>
            {isTauriRuntime() && (
              <button
                type="button"
                className="btn btn-secondary btn-sm"
                onClick={() => void invoke('hide_main_to_tray').catch(() => {})}
              >
                <Minimize2 size={13} />
                <span>{isZh ? '立即缩小到后台' : 'Hide to Tray Now'}</span>
              </button>
            )}
          </div>
          <p style={{ fontSize: 13, color: 'var(--text-secondary)', marginBottom: 12 }}>
            {isZh
              ? '设置点击右上角关闭按钮时的默认行为。缩小到后台后，星枢会驻留在任务栏右下角系统托盘中，左键点击托盘图标可随时恢复主窗口，右键可退出程序。'
              : 'Choose what happens when clicking the window close button. When minimized to the tray, left-click the tray icon to restore or right-click to exit.'}
          </p>
          <div className="lang-card-selector xingshu-close-mode-grid">
            {([
              {
                mode: 'ask' as CloseBehaviorMode,
                title: isZh ? '每次关闭时询问' : 'Ask every time',
                desc: isZh
                  ? '点击关闭时弹出提示，自由选择缩小到后台或直接退出，并支持勾选记住本次选择。'
                  : 'Show a confirmation prompt when closing to pick tray or exit.',
              },
              {
                mode: 'minimize_to_tray' as CloseBehaviorMode,
                title: isZh ? '默认缩小到后台（托盘）' : 'Minimize to tray by default',
                desc: isZh
                  ? '点击关闭直接隐藏至右下角系统托盘，保持本机网桥、观战与信誉代签持续在线。'
                  : 'Hide directly to the system tray so bridge and spectator stay online.',
              },
              {
                mode: 'quit' as CloseBehaviorMode,
                title: isZh ? '直接退出星枢' : 'Exit directly',
                desc: isZh
                  ? '点击关闭立即完全退出主程序与后台服务，不驻留系统托盘。'
                  : 'Quit XingShu Hub completely without staying in the system tray.',
              },
            ]).map((opt) => (
              <button
                key={opt.mode}
                type="button"
                className={`lang-card-btn ${closeBehavior === opt.mode ? 'active' : ''}`}
                onClick={() => setCloseBehaviorMode(opt.mode)}
              >
                <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', width: '100%' }}>
                  <span className="lang-card-title">{opt.title}</span>
                  {closeBehavior === opt.mode && <Check size={16} color="var(--primary)" />}
                </div>
                <span className="lang-card-desc">{opt.desc}</span>
              </button>
            ))}
          </div>
        </section>
        {/* Language Selection Card */}
        <div className="panel">
          <h2 className="panel-title" style={{ marginBottom: 8 }}>
            <Globe size={18} color="var(--primary)" />
            <span>{t('settings.languageSection')}</span>
          </h2>
          <p style={{ fontSize: 13, color: 'var(--text-secondary)', marginBottom: 12 }}>
            {t('settings.languageDesc')}
          </p>

          <div className="lang-card-selector">
            <button
              type="button"
              className={`lang-card-btn ${locale === 'zh-CN' ? 'active' : ''}`}
              onClick={() => setLocale('zh-CN')}
            >
              <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', width: '100%' }}>
                <span className="lang-card-title">简体中文</span>
                {locale === 'zh-CN' && <Check size={16} color="var(--primary)" />}
              </div>
              <span className="lang-card-desc">纯中文界面，保留 XingShu 技术标识</span>
            </button>

            <button
              type="button"
              className={`lang-card-btn ${locale === 'en-US' ? 'active' : ''}`}
              onClick={() => setLocale('en-US')}
            >
              <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', width: '100%' }}>
                <span className="lang-card-title">English</span>
                {locale === 'en-US' && <Check size={16} color="var(--primary)" />}
              </div>
              <span className="lang-card-desc">Pure English interface with native technical terms</span>
            </button>
          </div>
        </div>

        {/* Game Installation Path */}
        <div className="panel">
          <h2 className="panel-title" style={{ marginBottom: 14 }}>
            <Folder size={18} color="var(--primary)" />
            <span>{t('settings.targetInstallation')}</span>
          </h2>
          <p style={{ fontSize: 13, color: 'var(--text-secondary)', marginBottom: 14 }}>
            {t('settings.targetInstallationDesc')}
          </p>

          <div style={{ display: 'flex', gap: 10 }}>
            <input
              type="text"
              className="form-input"
              style={{ flex: 1 }}
              value={manualPath}
              onChange={(e) => setManualPath(e.target.value)}
              placeholder={t('settings.pathPlaceholder')}
            />
            <button className="btn btn-primary" onClick={handleSavePath} disabled={saving || !isTauriRuntime()}>
              <Save size={14} />
              <span>{saving ? t('settings.saving') : t('settings.validateAndSave')}</span>
            </button>
          </div>

          {message && (
            <div
              style={{
                marginTop: 12,
                padding: '8px 12px',
                borderRadius: 6,
                backgroundColor: message.isError ? 'var(--danger-bg)' : 'var(--success-bg)',
                color: message.isError ? 'var(--danger)' : 'var(--success)',
                fontSize: 13,
              }}
            >
              {message.text}
            </div>
          )}

          {game && (
            <div className="code-box" style={{ marginTop: 14 }}>
              <div><strong>{t('settings.activePath')}:</strong> {game.install_path}</div>
              <div><strong>{t('settings.detectionMethod')}:</strong> {game.detection_method} ({t('common.status')}: {game.is_valid ? t('common.yes') : t('common.no')})</div>
              <div><strong>{t('settings.buildId')}:</strong> {game.detected_build_id || 'N/A'}</div>
            </div>
          )}
        </div>

        {/* Data Providers */}
        <div className="panel">
          <div className="panel-header">
            <h2 className="panel-title">
              <Database size={18} color="var(--accent)" />
              <span>{t('diagnostics.providerStatus')}</span>
            </h2>
            <button className="btn btn-secondary btn-sm" onClick={loadData}>
              <RefreshCw size={13} />
              <span>{t('diagnostics.runProbe')}</span>
            </button>
          </div>

          <table className="data-table">
            <thead>
              <tr>
                <th>{t('diagnostics.providerName')}</th>
                <th>{t('diagnostics.providerType')}</th>
                <th>{t('diagnostics.version')}</th>
                <th>{t('diagnostics.status')}</th>
                <th>{t('diagnostics.description')}</th>
              </tr>
            </thead>
            <tbody>
              {providers.map(([meta, probe]) => (
                <tr key={meta.id}>
                  <td><strong>{meta.name}</strong></td>
                  <td><code>{meta.provider_type}</code></td>
                  <td>{meta.version}</td>
                  <td>
                    <span className={`status-pill ${probe.available ? 'ok' : 'warning'}`} style={{ fontSize: 11, padding: '2px 8px' }}>
                      {probe.status_message}
                    </span>
                  </td>
                  <td style={{ fontSize: 12, color: 'var(--text-muted)' }}>{meta.description}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>

        <div className="panel">
          <h2 className="panel-title" style={{ marginBottom: 12 }}>星枢项目来源</h2>
          <p style={{ color: 'var(--text-secondary)', lineHeight: 1.8 }}>Hub 与游戏内运行时源码：{PROJECT_SOURCE_LABEL}</p>
          <button type="button" className="btn btn-secondary" onClick={() => void openExternalUrl(PROJECT_SOURCE)}>{PROJECT_SOURCE} ↗</button>
          <p style={{ color: 'var(--text-muted)', marginTop: 12 }}>代码许可见项目仓库的 LICENSE；角色、卡面及游戏配置素材来源于吉星派对，相关权利归原权利人所有。</p>
        </div>

        {/* 本地缓存与临时数据清理 */}
        <div className="panel">
          <div className="panel-header">
            <h2 className="panel-title">
              <Trash2 size={18} color="var(--primary)" />
              <span>{isZh ? '存储与本地缓存' : 'Storage & Local Cache'}</span>
            </h2>
            <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
              <button
                type="button"
                className="btn btn-secondary btn-sm"
                onClick={() => void loadCacheSummary()}
                disabled={cacheBusy || !isTauriRuntime()}
              >
                <RefreshCw size={13} />
                <span>{isZh ? '刷新统计' : 'Scan'}</span>
              </button>
              <button
                type="button"
                className="btn btn-primary btn-sm"
                onClick={() => void handleClearCache()}
                disabled={cacheBusy || !isTauriRuntime()}
              >
                <Trash2 size={13} />
                <span>{cacheBusy ? (isZh ? '清理中…' : 'Clearing…') : (isZh ? '清理缓存' : 'Clear Cache')}</span>
              </button>
            </div>
          </div>
          <p style={{ fontSize: 13, color: 'var(--text-secondary)', margin: '6px 0 12px', lineHeight: 1.6 }}>
            {isZh
              ? '可一键清理模组预览图缓存、临时导入文件、更新清单缓存、桌面端页面缓存与工坊下载包缓存；不会清除账号登录态、已安装 Mod、备份快照或事务记录。'
              : 'Clears mod preview cache, staged drop temp files, manifest cache, WebView cache, and workshop payload cache without touching accounts, installed mods, or backups.'}
          </p>
          {!isTauriRuntime() ? (
            <div style={{ fontSize: 12, color: 'var(--text-muted)' }}>
              {isZh ? '仅桌面客户端支持本地磁盘缓存检测与清理。' : 'Desktop app required for local disk cache cleanup.'}
            </div>
          ) : cacheSummary ? (
            <div className="code-box" style={{ display: 'flex', flexDirection: 'column', gap: 4 }}>
              <div>
                <strong>{isZh ? '当前可清理缓存总计：' : 'Total cached data: '}</strong>
                {formatCacheBytes(cacheSummary.totalBytes)}（{cacheSummary.totalFiles} {isZh ? '个文件' : 'files'}）
              </div>
              {cacheSummary.categories.map((cat) => (
                <div key={cat.key} style={{ fontSize: 12, color: 'var(--text-secondary)' }}>
                  • {cat.label}：{formatCacheBytes(cat.bytes)}（{cat.files} {isZh ? '个' : 'files'}）
                </div>
              ))}
            </div>
          ) : (
            <div style={{ fontSize: 12, color: 'var(--text-muted)' }}>
              {isZh ? '正在统计本地缓存大小…' : 'Calculating local cache size…'}
            </div>
          )}
          {cacheNotice && (
            <div
              style={{
                marginTop: 12,
                padding: '8px 12px',
                borderRadius: 6,
                backgroundColor: cacheNotice.isError ? 'var(--danger-bg)' : 'var(--success-bg)',
                color: cacheNotice.isError ? 'var(--danger)' : 'var(--success)',
                fontSize: 13,
              }}
            >
              {cacheNotice.text}
            </div>
          )}
        </div>

        {/* 资源冲突防线与运维快捷中心 */}
        <div className="panel">
          <h2 className="panel-title" style={{ marginBottom: 12 }}>
            <Shield size={18} color="var(--info)" />
            <span>{locale === 'zh-CN' ? '资源冲突防线与运维中心' : 'Resource Conflict Guard & Maintenance'}</span>
          </h2>
          <div style={{ fontSize: 13, color: 'var(--text-secondary)', lineHeight: 1.7 }}>
            <p>• 自动排查 APX 残留、双代理加载器（<code>winhttp.dll</code> / <code>version.dll</code>）与多目录同名模组 DLL 冲突。</p>
            <p>• 所有插件安装、替换与卸载均自动生成事务快照，支持随时一键无损还原。</p>
          </div>
          <div style={{ display: 'flex', gap: 10, flexWrap: 'wrap', marginTop: 14 }}>
            <NavLink to="/maintenance/transactions" className="btn btn-secondary">安装事务记录 →</NavLink>
            <NavLink to="/maintenance/backups" className="btn btn-secondary">数据备份与还原 →</NavLink>
            <NavLink to="/diagnostics" className="btn btn-secondary">系统诊断中心 →</NavLink>
          </div>
        </div>
      </div>
    </div>
  );
};
