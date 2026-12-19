import React, { useEffect, useState } from 'react';
import { api } from '../../shared/api/tauri';
import type { InstallTransaction } from '../../shared/types';
import { RefreshCw, RotateCcw, Clock } from 'lucide-react';
import { useTranslation } from '../../i18n';
import { DesktopOnlyBanner } from '../../components/DesktopOnlyBanner';
import launcherModules from '../../shared/launcherModules.json';

const MODULE_NAMES = new Map<string, string>(
  (launcherModules as Array<{ id: string; name: string }>).map((m) => [m.id, m.name]),
);

/** 把 `xingshu.launcher.hand-monitor@ceb774…` 这样的包标识换成玩家认识的名字。 */
function packageDisplayName(packageId: string, isZh: boolean): string {
  const bare = packageId.split('@')[0];
  const slug = bare.startsWith('xingshu.launcher.') ? bare.slice('xingshu.launcher.'.length) : bare;
  if (isZh && MODULE_NAMES.has(slug)) return MODULE_NAMES.get(slug)!;
  return slug;
}

function formatWhen(iso: string, isZh: boolean): string {
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return iso;
  return d.toLocaleString(isZh ? 'zh-CN' : 'en-US', {
    month: 'short',
    day: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
    hour12: false,
  });
}

export const TransactionsPage: React.FC = () => {
  const { locale, t } = useTranslation();
  const [transactions, setTransactions] = useState<InstallTransaction[]>([]);
  const [loading, setLoading] = useState(true);

  const fetchTransactions = () => {
    setLoading(true);
    api.listInstallTransactions(50)
      .then(setTransactions)
      .finally(() => setLoading(false));
  };

  useEffect(() => {
    fetchTransactions();
  }, []);

  const isZh = locale === 'zh-CN';

  const handleRollback = async (txId: string) => {
    if (!confirm(t('maintenance.rollbackConfirm'))) {
      return;
    }
    try {
      await api.rollbackTransaction(txId);
      alert(isZh ? '已撤销，文件恢复到安装前的状态。' : 'Undone. Files were restored.');
      fetchTransactions();
    } catch (e: any) {
      alert(`${isZh ? '撤销失败' : 'Undo failed'}: ${e.message || e}`);
    }
  };

  return (
    <div>
      <DesktopOnlyBanner feature="maintenance" />
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 20 }}>
        <div>
          <h1 style={{ fontSize: 22, fontWeight: 700 }}>{t('maintenance.transactionsTitle')}</h1>
          <p style={{ color: 'var(--text-secondary)', fontSize: 13, marginTop: 4 }}>
            {t('maintenance.transactionsSubtitle')}
          </p>
        </div>
        <button className="btn btn-secondary" onClick={fetchTransactions} disabled={loading}>
          <RefreshCw size={14} className={loading ? 'spin' : ''} />
          <span>{t('common.refresh')}</span>
        </button>
      </div>

      <div className="panel">
        {loading && transactions.length === 0 ? (
          <div style={{ textAlign: 'center', padding: 36, color: 'var(--text-muted)', fontSize: 14 }}>
            {isZh ? '正在读取安装记录…' : 'Loading…'}
          </div>
        ) : transactions.length === 0 ? (
          <div style={{ textAlign: 'center', padding: 36, color: 'var(--text-muted)' }}>
            <Clock size={36} style={{ marginBottom: 12, opacity: 0.5 }} />
            <p style={{ fontSize: 14 }}>{isZh ? '还没有安装记录。装上第一个模组后，这里会出现它。' : 'Nothing installed yet.'}</p>
          </div>
        ) : (
          <table className="data-table">
            <thead>
              <tr>
                <th>{isZh ? '模组' : 'Mod'}</th>
                <th>{isZh ? '操作类型' : 'Operation'}</th>
                <th>{t('common.status')}</th>
                <th>{isZh ? '时间' : 'When'}</th>
                <th style={{ textAlign: 'right' }} />
              </tr>
            </thead>
            <tbody>
              {transactions.map((tx) => {
                const isSuccess = tx.state === 'COMPLETED';
                const isRolledBack = tx.state === 'ROLLED_BACK';
                const isFailed = tx.state.includes('FAIL');

                return (
                  <tr key={tx.id} title={`${tx.package_id} · ${tx.id}`}>
                    <td>
                      <div style={{ fontWeight: 600, color: 'var(--text-primary)' }}>
                        {packageDisplayName(tx.package_id, isZh)}
                      </div>
                      <div style={{ fontSize: 11, color: 'var(--text-muted)' }}>v{tx.package_version}</div>
                    </td>
                    <td><span className="sidebar-tag">{tx.operation}</span></td>
                    <td>
                      <span
                        className={`status-pill ${
                          isSuccess ? 'ok' : isRolledBack ? 'info' : isFailed ? 'error' : 'warning'
                        }`}
                        style={{ fontSize: 11, padding: '2px 8px' }}
                        title={tx.error_message || undefined}
                      >
                        {tx.state}
                      </span>
                    </td>
                    <td>{formatWhen(tx.started_at, isZh)}</td>
                    <td style={{ textAlign: 'right' }}>
                      {tx.backup_id && tx.state === 'COMPLETED' && (
                        <button
                          className="btn btn-secondary btn-sm"
                          onClick={() => handleRollback(tx.id)}
                          title={isZh ? '恢复成安装前的样子' : 'Restore original files from backup'}
                        >
                          <RotateCcw size={12} />
                          <span>{isZh ? '撤销' : t('maintenance.rollback')}</span>
                        </button>
                      )}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        )}
      </div>
    </div>
  );
};
