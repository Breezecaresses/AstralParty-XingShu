import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { revealItemInDir } from '@tauri-apps/plugin-opener';
import { Link, Navigate } from 'react-router-dom';
import { useTranslation } from '../../i18n';
import { api } from '../../shared/api/tauri';
import launcherModules from '../../shared/launcherModules.json';
import { isTauriRuntime } from '../../shared/runtime';
import type { Backup, InstallTransaction } from '../../shared/types';
import { Swap } from './controls';
import { errorText } from './errorText';
import { ModGlyph } from './Glyph';
import { useLaunch } from './launchController';
import { RETIRED, useMods } from './modsController';
import { useWindowReturn } from './useWindowReturn';
import './upkeep.css';

const MODULE_NAMES = new Map<string, string>(
  (launcherModules as Array<{ id: string; name: string }>).map((module) => [module.id, module.name]),
);

/** `xingshu.launcher.hand-monitor@ceb774…`：@ 后面说的是装在哪一处游戏，前面才是模组。 */
const modId = (packageId: string) => packageId.split('@')[0];

/** 清单里已经没有的模组，只能从包标识里认出名字。 */
function packageName(packageId: string, zh: boolean): string {
  const id = modId(packageId);
  const slug = id.replace(/^xingshu\.launcher\./, '');
  const name = zh && (MODULE_NAMES.get(slug) || RETIRED.get(slug));
  // 连名字也查不到的，至少说清它是官方模组。
  return name || (slug === id ? slug : zh ? `官方模组 ${slug}` : slug);
}

const clock = (iso: string) => {
  const date = new Date(iso);
  return Number.isNaN(date.getTime()) ? '' : date.toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' });
};

/** 新的在前。 */
const newestFirst = <T,>(rows: T[], when: (row: T) => string) => [...rows].sort((a, b) => when(b).localeCompare(when(a)));

/** 一天的叫法，和下面一行小字：今天、昨天写日期，更早的写星期几，不是今年的写年份。 */
function dayWords(date: Date, zh: boolean): [string, string] {
  if (Number.isNaN(date.getTime())) return [zh ? '时间不明' : 'Unknown date', ''];
  const locale = zh ? 'zh-CN' : 'en-US';
  const now = new Date();
  const midnight = (value: Date) => new Date(value.getFullYear(), value.getMonth(), value.getDate()).getTime();
  const ago = Math.round((midnight(now) - midnight(date)) / 86_400_000);
  const day = date.toLocaleDateString(locale, { month: zh ? 'long' : 'short', day: 'numeric' });
  if (ago === 0) return [zh ? '今天' : 'Today', day];
  if (ago === 1) return [zh ? '昨天' : 'Yesterday', day];
  if (date.getFullYear() !== now.getFullYear()) return [day, zh ? `${date.getFullYear()} 年` : String(date.getFullYear())];
  return [day, date.toLocaleDateString(locale, { weekday: 'long' })];
}

/** 开始替换游戏文件之前的几步。停在这里的，游戏文件一个都没动。 */
const BEFORE_COMMIT = new Set(['PACKAGE_RECEIVED', 'CATALOG_GATE_PASSED', 'BACKUP_CREATED', 'STAGING', 'STAGED', 'READY_TO_COMMIT']);
/** 已经有结果的。其余的不是正在装，就是装到一半停了。 */
const SETTLED = new Set(['COMPLETED', 'ROLLED_BACK', 'ROLLBACK_FAILED', 'FAILED']);

/** 失败的原因，后端只留了代号和一句英文。认得的换成人话，认不出的不写，原文放在悬停提示里。 */
function failureCause(code: string, zh: boolean): string {
  if (code === 'CRASH_RECOVERY') return zh ? '安装时星枢意外退出' : 'XingShu closed during the install';
  if (code === 'COMMIT_IO_FAILED') return zh ? '未能写入游戏文件' : 'The game files could not be written';
  if (code === 'FILE_READ_ERROR') return zh ? '未能读取文件' : 'A file could not be read';
  if (code === 'SHA256_MISMATCH' || code.startsWith('POST_VERIFY')) return zh ? '安装后核对，文件与模组包不一致' : 'The installed files did not match the package';
  return '';
}

/** 没装成的一次：为什么，游戏文件现在是什么样。 */
function failureText({ state, error_code }: InstallTransaction, zh: boolean): string {
  const cause = failureCause(error_code ?? '', zh);
  const now =
    state === 'ROLLED_BACK'
      ? zh ? '已恢复到安装前' : 'Everything is back to how it was'
      : BEFORE_COMMIT.has(state)
        ? zh ? '游戏文件没有改动' : 'No game file was changed'
        : zh ? '部分游戏文件可能已改动，请重新安装或重新启用此模组' : 'Some game files may have changed. Install or enable this mod again';
  return zh ? `${cause ? `${cause}，` : ''}${now}。` : `${cause ? `${cause}. ` : ''}${now}.`;
}

/** 安装记录：星枢向游戏里装过什么、结果怎样。安装前留了备份的可以撤销，备份就是为这个留的。 */
export function InstallHistoryPage() {
  const zh = useTranslation().locale === 'zh-CN';
  const desktop = isTauriRuntime();
  const mods = useMods();
  const launch = useLaunch();
  const [items, setItems] = useState<InstallTransaction[] | null>(null);
  /** null 是没读到，这时说不准哪些能撤销。 */
  const [backups, setBackups] = useState<Backup[] | null>(null);
  const [failure, setFailure] = useState('');
  const [retry, setRetry] = useState<'' | 'pending' | 'failed'>('');
  const [armed, setArmed] = useState('');
  const [undoing, setUndoing] = useState('');
  const [problem, setProblem] = useState<{ id: string; text: string } | null>(null);
  const [folderProblem, setFolderProblem] = useState('');
  /** 刚撤销完的那一条。它的按钮没了，键盘焦点要落到换上来的那几个字上。 */
  const settled = useRef('');
  const ticket = useRef(0);

  /** 都读到了返回 true。切回窗口时悄悄重读没读成，原来的清单照旧留着。 */
  const load = useCallback(async () => {
    const mine = ++ticket.current;
    const [records, copies] = await Promise.allSettled([api.listInstallTransactions(50), api.listBackups()]);
    if (mine !== ticket.current) return false;
    if (copies.status === 'fulfilled') setBackups(copies.value ?? []);
    if (records.status === 'rejected') {
      setFailure(errorText(records.reason, zh));
      return false;
    }
    setFailure('');
    setItems(newestFirst(records.value ?? [], (item) => item.started_at));
    return copies.status === 'fulfilled';
  }, [zh]);

  // 别的页面点的安装还没做完就先进来看的，做完再读一次，结果才对。
  const { changingFiles } = mods;
  useEffect(() => {
    void load();
    return () => {
      ticket.current++;
    };
  }, [load, changingFiles]);

  useWindowReturn(() => {
    if (!undoing) void load();
  });

  const tryAgain = async () => {
    if (retry === 'pending') return;
    setRetry('pending');
    setRetry((await load()) ? '' : 'failed');
  };

  // 哪几条能撤销：装成功了、当时留了备份，而且是这个模组在这个游戏位置上最近的一次
  // （后端不让撤销已经被更新的安装覆盖掉的旧记录）。
  // 最近一次已经撤销了的，再往前那次也撤销不了：后端撤销时把这个模组登记的文件一起清了。
  // 备份和安装记录用的是同一个编号；记录上的 backup_id 后端一直没写进数据库，所以要对着备份清单认。
  const undoable = useMemo(() => {
    const kept = new Set((backups ?? []).map((backup) => backup.id));
    const latest = new Set<string>();
    const seen = new Set<string>();
    for (const item of items ?? []) {
      const undone = item.state === 'ROLLED_BACK';
      if (item.state !== 'COMPLETED' && !undone) continue;
      const slot = `${item.game_installation_id ?? ''}|${item.package_id}`;
      if (seen.has(slot)) continue;
      seen.add(slot);
      if (!undone && (item.backup_id || kept.has(item.id))) latest.add(item.id);
    }
    return latest;
  }, [items, backups]);

  const days = useMemo(() => {
    const groups: Array<{ key: string; date: Date; items: InstallTransaction[] }> = [];
    for (const item of items ?? []) {
      const date = new Date(item.started_at);
      const key = date.toDateString();
      const last = groups[groups.length - 1];
      if (last?.key === key) last.items.push(item);
      else groups.push({ key, date, items: [item] });
    }
    return groups;
  }, [items]);

  const names = useMemo(() => new Map(mods.items.map((item) => [item.id, item.name])), [mods.items]);
  const nameOf = (item: InstallTransaction) => names.get(modId(item.package_id)) ?? packageName(item.package_id, zh);

  const undo = async (item: InstallTransaction) => {
    if (undoing) return;
    if (mods.pendingKey) {
      setProblem({ id: item.id, text: zh ? '正在处理其他模组，完成后即可撤销。' : 'Another mod is being changed. You can undo this once that finishes.' });
      return;
    }
    setProblem(null);
    if (armed !== item.id) {
      setArmed(item.id);
      return;
    }
    setArmed('');
    setUndoing(item.id);
    try {
      await api.rollbackTransaction(item.id);
      settled.current = item.id;
      setItems((rows) => rows?.map((row) => (row.id === item.id ? { ...row, state: 'ROLLED_BACK', error_code: 'USER_ROLLBACK' } : row)) ?? rows);
      // 模组页、主页和启动栏上的状态是另一处记着的，撤销改了游戏里的文件，要叫它们重新看一遍。
      mods.reload();
      void launch.recheck(true);
      await load();
    } catch (error) {
      setProblem({ id: item.id, text: zh ? `未能撤销：${errorText(error, zh)}` : `Could not undo: ${errorText(error, zh)}` });
    } finally {
      setUndoing('');
    }
  };

  const retryWords = zh ? ['重试', '正在重试…'] : ['Try again', 'Trying…'];
  const retryButton = (look: string) => (
    <button type="button" className={`xs-btn ${look}`} aria-disabled={retry === 'pending' || undefined} aria-busy={retry === 'pending' || undefined} onClick={() => void tryAgain()}>
      <Swap words={retryWords} now={retryWords[retry === 'pending' ? 1 : 0]} />
    </button>
  );
  const page = (headline: string, lead?: ReactNode, body?: ReactNode) => (
    <div className="xs-page xs-log">
      <div className="xs-page-main" data-update-busy={undoing ? 'true' : undefined}>
        <header className="xs-look-head">
          <h1 className="xs-h-page">{headline}</h1>
          {lead}
        </header>
        {body}
      </div>
    </div>
  );

  if (!desktop) return page(zh ? '安装记录要在电脑上的星枢里查看。' : 'Install history is shown in the desktop app.');
  if (!items && failure) {
    return page(
      zh ? '未能读取安装记录。' : 'The install history could not be read.',
      <>
        <p className="xs-muted">{failure}</p>
        <div className="xs-look-actions">
          {retryButton('xs-btn--primary')}
          {retry === 'failed' && (
            <span className="xs-muted xs-small" role="status">
              {zh ? '重试后仍未成功。' : 'It still could not be read.'}
            </span>
          )}
        </div>
      </>,
    );
  }
  if (!items) return page(zh ? '正在读取安装记录…' : 'Loading install history…');
  if (!items.length) {
    return page(
      zh ? '还没有安装记录。' : 'Nothing has been installed yet.',
      <>
        <p className="xs-muted">
          {zh
            ? '首次启用官方模组（“原版立绘”除外）、安装 .xspkg 扩展包时，都会记在这里，并保留备份以便撤销。'
            : 'The first time you turn on an official mod (except Original artwork), or install an .xspkg package, it is recorded here with a backup, so it can be undone.'}
        </p>
        <div className="xs-look-actions">
          <Link className="xs-btn xs-btn--primary" to="/extensions/launcher">
            {zh ? '前往模组页' : 'Open Mods'}
          </Link>
        </div>
      </>,
    );
  }

  const count = undoable.size;
  const summary =
    count === 0
      ? zh ? '目前没有可以撤销的安装。' : 'None of them can be undone right now.'
      : count === items.length
        ? zh ? `星枢为${count > 1 ? `这 ${count} 次安装都` : '这次安装'}保留了备份，可以撤销。` : `XingShu kept a backup for ${count > 1 ? 'every one of them' : 'it'}, so ${count > 1 ? 'they' : 'it'} can be undone.`
        : zh ? `星枢为其中 ${count} 次安装保留了备份，可以撤销。` : `XingShu kept a backup for ${count} of them, so ${count > 1 ? 'they' : 'it'} can be undone.`;
  // 图片模组的备份放在游戏文件夹里，这里只说安装记录用的这一处。
  const newestCopy = newestFirst(backups ?? [], (backup) => backup.created_at).find((backup) => backup.backup_type === 'PRE_INSTALL' && backup.storage_path);
  const openFolder = () => {
    if (!newestCopy) return;
    setFolderProblem('');
    revealItemInDir(newestCopy.storage_path).catch((error) => setFolderProblem(zh ? `未能打开文件夹：${errorText(error, zh)}` : `Could not open the folder: ${errorText(error, zh)}`));
  };

  return page(
    zh ? `最近 ${items.length} 次安装。` : items.length > 1 ? `Your last ${items.length} installs.` : 'Your last install.',
    backups ? (
      <p className="xs-muted">
        {summary}
        {count > 0 && (zh ? '撤销后，游戏文件会恢复到安装前的状态。' : ' Undoing puts the game files back to how they were.')}
      </p>
    ) : (
      <div className="xs-log-blind">
        <p className="xs-said">
          <span className="xs-preset-mark" aria-hidden="true" />
          <span>{zh ? '未能读取备份，暂时无法确定哪些安装可以撤销。' : 'The backups could not be read, so it is not clear which installs can be undone.'}</span>
        </p>
        {retryButton('xs-btn--outline xs-btn--sm')}
      </div>
    ),
    <>
      <div className="xs-log-days">
        {days.map((day) => {
          const [main, sub] = dayWords(day.date, zh);
          return (
            <section className="xs-log-day" key={day.key}>
              <h2>
                {main}
                {sub && <span>{sub}</span>}
              </h2>
              <ul>
                {day.items.map((item) => {
                  const name = nameOf(item);
                  const gone = item.state === 'ROLLED_BACK' && item.error_code === 'USER_ROLLBACK';
                  const working = changingFiles && item === items[0] && !SETTLED.has(item.state);
                  const failed = item.state !== 'COMPLETED' && !gone && !working;
                  const words = undoing === item.id ? (zh ? '正在撤销…' : 'Undoing…') : armed === item.id ? (zh ? '再次点击撤销' : 'Click again to undo') : zh ? '撤销' : 'Undo';
                  return (
                    <li
                      className="xs-log-row"
                      key={item.id}
                      data-gone={gone || undefined}
                      title={[item.package_id, item.id, failed && item.error_code, failed && item.error_message].filter(Boolean).join('\n')}
                    >
                      <time dateTime={item.started_at}>{clock(item.started_at)}</time>
                      <span className="xs-tile" aria-hidden="true">
                        <ModGlyph id={modId(item.package_id)} name={name} />
                      </span>
                      <div className="xs-log-what">
                        <span className="xs-log-name">
                          <strong>{name}</strong>
                          <span>{item.package_version}</span>
                          {failed && <span className="xs-tag">{zh ? '安装失败' : 'Failed'}</span>}
                        </span>
                        {failed && <span className="xs-log-why">{failureText(item, zh)}</span>}
                      </div>
                      {undoable.has(item.id) ? (
                        <button
                          type="button"
                          className="xs-btn xs-btn--outline xs-btn--sm"
                          data-armed={armed === item.id || undoing === item.id || undefined}
                          aria-disabled={Boolean(undoing) || undefined}
                          aria-busy={undoing === item.id || undefined}
                          aria-label={zh ? `${words}：${name}` : `${words}: ${name}`}
                          onClick={() => void undo(item)}
                          onBlur={() => setArmed((current) => (current === item.id ? '' : current))}
                        >
                          {words}
                        </button>
                      ) : (
                        (gone || working) && (
                          <span
                            className="xs-log-state"
                            tabIndex={-1}
                            ref={(node) => {
                              if (!node || settled.current !== item.id) return;
                              settled.current = '';
                              node.focus({ preventScroll: true });
                            }}
                          >
                            {gone ? (zh ? '已恢复到安装前' : 'Files restored') : zh ? '正在安装…' : 'Installing…'}
                          </span>
                        )
                      )}
                      {problem?.id === item.id && (
                        <p className="xs-said" role="alert">
                          <span className="xs-preset-mark" aria-hidden="true" />
                          <span>{problem.text}</span>
                        </p>
                      )}
                    </li>
                  );
                })}
              </ul>
            </section>
          );
        })}
      </div>

      <footer className="xs-log-foot">
        {newestCopy && (
          <p>
            <span>
              {zh ? '备份保存在 ' : 'Backups are kept in '}
              {newestCopy.storage_path.replace(/[\\/][^\\/]+[\\/]?$/, '')}
            </span>
            <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={openFolder}>
              {zh ? '打开文件夹' : 'Open folder'}
            </button>
          </p>
        )}
        {folderProblem && (
          <p className="xs-said" role="alert">
            <span className="xs-preset-mark" aria-hidden="true" />
            <span>{folderProblem}</span>
          </p>
        )}
        <p>
          {zh ? '星枢插件、含 .dll 的插件模组和替换图片的模组不记在这里。如需还原，请在' : 'The XingShu plugin, .dll plugin mods and image-replacement mods are not recorded here. To restore the original files, uninstall them on the '}
          <Link className="xs-link xs-inline-link" to="/extensions/launcher">
            {zh ? '模组页' : 'Mods page'}
          </Link>
          {zh ? '卸载。' : '.'}
        </p>
      </footer>
    </>,
  );
}

/** 备份只有撤销时才用得上，已经并进安装记录。从旧地址来的转过去。 */
export function BackupsPage() {
  return <Navigate to="/maintenance/transactions" replace />;
}
