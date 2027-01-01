import { useCallback, useEffect, useRef, useState, type ChangeEvent, type ReactNode } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { revealItemInDir } from '@tauri-apps/plugin-opener';
import { Link } from 'react-router-dom';
import { api, type DroppedModInspectResult, type DroppedModInstallResult } from '../../shared/api/tauri';
import { usePendingDroppedModPaths } from '../../shared/modDropBridge';
import { isTauriRuntime } from '../../shared/runtime';
import { formatModBytes } from '../../shared/workshopClient';
import { errorMessage } from '../../pages/launcher/launcherModel';
import { Choice, Swap } from './controls';
import { counted } from './counted';
import { errorCode, errorText, withoutTempId } from './errorText';
import { EntryGlyph } from './Glyph';
import { useLaunch, useWatchGame } from './launchController';
import { ModsNotices, useNoticeScope } from './ModActions';
import { useMods } from './modsController';
import { fileNames } from './otherLoaders';
import { SearchBox } from './SearchBox';
import { useWindowReturn } from './useWindowReturn';
import './upkeep.css';

/**
 * “从文件安装模组”：拖进来或选一个文件，星枢先检查它会改游戏里的哪些文件，
 * 确认后备份再安装。页面第一句话始终说现在到哪一步了。
 */

const SOURCE_KIND: Record<string, [string, string]> = {
  community_zip: ['ZIP 压缩包', 'ZIP archive'],
  community_rar: ['RAR 压缩包', 'RAR archive'],
  xspkg: ['.xspkg 扩展包', '.xspkg package'],
  apmm: ['.apmm 模组包', '.apmm package'],
  single_bundle: ['单个 bundle 文件', 'Single bundle file'],
  folder: ['模组文件夹', 'Mod folder'],
};

const TARGET_KIND: Record<string, [string, string]> = {
  streaming_assets: ['游戏资源', 'Game asset'],
  addressables: ['游戏资源', 'Game asset'],
  modimg: ['贴图', 'Texture'],
  modimg_adapted: ['贴图（自动适配）', 'Texture (adapted)'],
  migrated_bundle: ['旧版包（自动转换）', 'Old package (converted)'],
  dynamic_card: ['动态立绘', 'Animated card art'],
  catalog: ['catalog.bundle', 'catalog.bundle'],
  xspkg: ['扩展包内容', 'Package content'],
  rml_modimg: ['贴图', 'Texture'],
  rml_patched_bundle: ['游戏资源（自动合并）', 'Game asset (merged)'],
  cab_matched_bundle: ['游戏资源（按内容识别）', 'Game asset (matched by content)'],
};

const label = (table: Record<string, [string, string]>, key: string, zh: boolean) => table[key]?.[zh ? 0 : 1] ?? key;

const isPasswordError = (error: unknown) => {
  const text = `${errorCode(error)} ${errorMessage(error)}`;
  return text.includes('ARCHIVE_PASSWORD_REQUIRED') || text.includes('ARCHIVE_PASSWORD_INVALID');
};
const fileName = (path: string) => path.split(/[\\/]/).filter(Boolean).pop() || path;
/** 几个文件排在一起时，太长的名字省掉中间：开头认得出是哪个，结尾看得到是什么格式。 */
const shortName = (name: string) => (name.length > 26 ? `${name.slice(0, 15)}…${name.slice(-9)}` : name);

/** 没做成的事：黄色小方块加一句话。 */
function Said({ children }: { children: ReactNode }) {
  return (
    <p className="xs-said" role="alert">
      <span className="xs-preset-mark" aria-hidden="true" />
      <span>{children}</span>
    </p>
  );
}

/** 存成了一个文件：说清在哪，再给一个打开那个文件夹的按钮。 */
function Saved({ path, zh, children }: { path: string; zh: boolean; children: ReactNode }) {
  const [problem, setProblem] = useState('');
  const open = () => {
    setProblem('');
    revealItemInDir(path).catch((error) => setProblem(zh ? `未能打开文件夹：${errorText(error, zh)}` : `Could not open the folder: ${errorText(error, zh)}`));
  };
  return (
    <div className="xs-inbox-saved">
      <p role="status">{children}</p>
      <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={open}>
        {zh ? '打开文件夹' : 'Open folder'}
      </button>
      {problem && <Said>{problem}</Said>}
    </div>
  );
}

export function ImportModsPage() {
  const launch = useLaunch();
  const mods = useMods();
  const { zh, installationId } = launch;
  const desktop = isTauriRuntime();
  const blocked = Boolean(mods.pendingKey);

  const [pendingPaths, clearPendingPaths] = usePendingDroppedModPaths();
  const [sourcePath, setSourcePath] = useState('');
  const [queue, setQueue] = useState<string[]>([]);
  const [result, setResult] = useState<DroppedModInspectResult | null>(null);
  const [installed, setInstalled] = useState<DroppedModInstallResult | null>(null);
  const [includeCatalog, setIncludeCatalog] = useState(false);
  /** 用户确认过“可以跳过那些没找到的可选文件”的那一次检查的编号；换了文件或重新检查后要重新确认。 */
  const [agreedOptional, setAgreedOptional] = useState<string>();
  const [password, setPassword] = useState('');
  const [needsPassword, setNeedsPassword] = useState(false);
  const [waitingForGame, setWaitingForGame] = useState(false);
  const [busy, setBusy] = useState<'' | 'reading' | 'checking' | 'installing' | 'exporting'>('');
  const [error, setError] = useState('');
  /** 刚导出的安卓版贴图包存在哪。 */
  const [exported, setExported] = useState('');
  /** 正在处理、或者刚才没处理成的那个文件叫什么。输入框里的路径随时会改，不能照它说。 */
  const [incoming, setIncoming] = useState('');
  /** 这一次拖进来的几个里，已经装好的。 */
  const [done, setDone] = useState<string[]>([]);
  /** 已经查出结果的，装不了的也算，“检查下一个”不再去。要密码的还没查完，不算。 */
  const [checked, setChecked] = useState<string[]>([]);
  const picker = useRef<HTMLInputElement>(null);
  const page = useRef<HTMLDivElement>(null);
  const title = useRef<HTMLHeadingElement>(null);
  /** 差哪一个勾才能安装。点了还不能用的安装按钮，就把焦点放到它上面。 */
  const missingTick = useRef<HTMLInputElement>(null);
  /** 前一个还没查完又拖进来一个，只认后来的，不然结果和文件对不上。 */
  const ticket = useRef(0);
  /** 从选文件窗口拿到的，后端先存了一份临时副本，路径对玩家没有意义。这里记着原来的文件名。 */
  const picked = useRef(new Map<string, string>());
  const nameOf = (path: string) => picked.current.get(path) ?? fileName(path);

  const inspect = useCallback(
    async (path: string, passwordOverride?: string, keepPassword = false) => {
      const clean = path.trim().replace(/^"|"$/g, '');
      if (!clean) return;
      const mine = ++ticket.current;
      setIncoming(picked.current.get(clean) ?? fileName(clean));
      if (!keepPassword) {
        setPassword('');
        setNeedsPassword(false);
      }
      setSourcePath(clean);
      setResult(null);
      setInstalled(null);
      setExported('');
      setError('');
      if (!installationId) {
        setWaitingForGame(true);
        setBusy('');
        return;
      }
      setWaitingForGame(false);
      setBusy('checking');
      try {
        const next = await api.inspectDroppedMod(installationId, clean, passwordOverride || undefined);
        if (mine !== ticket.current) return;
        setResult(next);
        setChecked((paths) => [...paths, clean]);
        setIncludeCatalog(false);
        setAgreedOptional(undefined);
        setNeedsPassword(Boolean(passwordOverride));
      } catch (caught) {
        if (mine !== ticket.current) return;
        const locked = isPasswordError(caught);
        if (locked) setNeedsPassword(true);
        else setChecked((paths) => [...paths, clean]);
        // 头一次要密码不算出错，标题已经说了；输错了才要说原因。
        if (!locked || passwordOverride) setError(errorText(caught, zh));
      } finally {
        if (mine === ticket.current) setBusy('');
      }
    },
    [installationId, zh],
  );

  // 拖到窗口任何地方的文件，外壳会送到这里。正在安装或导出时排到后面，这一个的结果还没看到，不能换掉。
  useEffect(() => {
    if (!pendingPaths.length) return;
    clearPendingPaths();
    if (busy === 'installing' || busy === 'exporting') {
      setQueue((paths) => [...new Set([...(paths.length ? paths : [sourcePath]), ...pendingPaths])]);
      // 查过的又拖进来，多半是换了一份，要重新查。
      setChecked((paths) => paths.filter((path) => !pendingPaths.includes(path)));
      return;
    }
    setQueue(pendingPaths);
    setDone([]);
    setChecked([]);
    page.current?.scrollIntoView();
    void inspect(pendingPaths[0]);
  }, [pendingPaths, clearPendingPaths, inspect, busy, sourcePath]);

  // 换了游戏位置：在原来那里查过、装过的都不算数了。
  useEffect(() => {
    setDone([]);
    setChecked([]);
  }, [installationId]);

  // 文件留着，但要按新的位置重新检查一遍。
  useEffect(() => {
    const stale = result ? result.installationId !== installationId : waitingForGame;
    if (installationId && sourcePath && !busy && stale) void inspect(sourcePath, password || undefined, needsPassword);
  }, [installationId, sourcePath, result, busy, waitingForGame, inspect, password, needsPassword]);

  const pickFile = async (event: ChangeEvent<HTMLInputElement>) => {
    const file = event.target.files?.[0];
    event.target.value = '';
    if (!file) return;
    setIncoming(file.name);
    if (file.size === 0 || file.size > 1024 * 1024 * 1024) {
      setError(zh ? '此文件为空或超过 1 GB，星枢无法处理。' : 'This file is empty or larger than 1 GB.');
      return;
    }
    const mine = ++ticket.current;
    setBusy('reading');
    setError('');
    setDone([]);
    setChecked([]);
    try {
      const staged = await api.stageDroppedModRaw(file.name, new Uint8Array(await file.arrayBuffer()));
      if (mine !== ticket.current) return;
      picked.current.set(staged, file.name);
      setQueue([staged]);
      await inspect(staged);
    } catch (caught) {
      if (mine !== ticket.current) return;
      setError(errorText(caught, zh));
      setBusy('');
    }
  };

  const current = result && result.installationId === installationId ? result : null;

  const install = async () => {
    if (!installationId || !current || busy || blocked) return;
    setBusy('installing');
    setError('');
    setExported('');
    try {
      const secret = password.trim() || undefined;
      setInstalled(await api.installDroppedMod(installationId, current.sourcePath, includeCatalog, secret, current.optionalToken));
      setDone((paths) => [...paths, sourcePath]);
      setAgreedOptional(undefined);
      mods.reload();
      // 已经装好了。再查一遍只是为了更新下面的清单，没查成不能说成安装失败。
      const after = await api.inspectDroppedMod(installationId, current.sourcePath, secret).catch(() => null);
      // 游戏里的文件已经换成模组的了，这时新冒出来的提醒不算数，只留安装前就有的。
      if (after) setResult({ ...after, warnings: after.warnings.filter((text) => current.warnings.includes(text)) });
    } catch (caught) {
      // 密码不对就回到输入密码那一步，输对了再检查一遍。
      if (isPasswordError(caught)) {
        setNeedsPassword(true);
        setResult(null);
      }
      setError(errorText(caught, zh));
    } finally {
      setBusy('');
    }
  };

  const exportAndroid = async () => {
    if (!installationId || !current || busy || blocked) return;
    setBusy('exporting');
    setError('');
    setExported('');
    try {
      setExported(await api.exportDroppedModAndroidPack(installationId, current.sourcePath, password.trim() || undefined));
    } catch (caught) {
      setError(errorText(caught, zh));
    } finally {
      setBusy('');
    }
  };

  /** 回到最开始那一步，顺便打开选文件的窗口。取消了，还可以拖进来或粘贴路径。 */
  const chooseAnother = () => {
    if (busy) return;
    setResult(null);
    setInstalled(null);
    setSourcePath('');
    setIncoming('');
    setQueue([]);
    setPassword('');
    setNeedsPassword(false);
    setError('');
    setExported('');
    picker.current?.click();
  };

  /** 这次会改的文件。没勾的 catalog.bundle 不会动，数字和清单里都没有它。 */
  const changes = current ? current.matchedFiles.filter((file) => includeCatalog || !file.isCatalog) : [];
  const installable = changes.filter((file) => !file.conflictWith).length;
  const onlyCatalog = current ? current.hasCatalogBundle && current.matchedFiles.every((file) => file.isCatalog) : false;
  // 有些包里标了“可选”的文件在这份游戏里找不到。要用户看过清单、点头了才跳过它们去装。
  const optionalPending = Boolean(current?.optionalToken) && agreedOptional !== current?.optionalToken;
  const canInstall = Boolean(current?.canInstall) && installable > 0 && !optionalPending && !busy && !blocked;
  const name = withoutTempId(current?.displayName || installed?.displayName || '');
  /** 这个文件没有下一步了：装好了，或者装不了。 */
  const settled = Boolean(installed || current?.alreadyInstalled);
  const stuck = Boolean(current) && !settled && !current?.canInstall;
  // 从这一个往后找，后面没有了再从头找：前面还没输密码的那个，不会挡住后面没查过的。
  const place = queue.indexOf(sourcePath) + 1;
  const next = [...queue.slice(place), ...queue.slice(0, place)].find((path) => path !== sourcePath && !done.includes(path) && !checked.includes(path));
  // 装好以后，只留复查时仍然成立的提醒。可选文件跳不跳过、换不换 catalog.bundle，安装前已经选过，不再提。
  // 后端的冲突和提醒里可能有同一句，只说一遍。
  const notes = new Set(
    installed
      ? current?.alreadyInstalled
        ? current.warnings.filter((text) => !/默认不跳过|才允许替换/.test(text))
        : []
      : [
          ...(onlyCatalog && !includeCatalog && !settled
            ? [zh ? '包内只有 catalog.bundle，需勾选下方选项才能安装。' : 'This package only contains catalog.bundle; tick the option below to install it.']
            : []),
          ...(current?.conflicts ?? []),
          ...(current?.warnings ?? []),
        ],
  );
  const askPassword = needsPassword && !current;
  const lookingForGame = !installationId && launch.target.busy;

  // 换到下一步时，刚才点的按钮已经不在了。焦点放到标题上，读屏会念出结果，再按 Tab 就是新的按钮。
  const step = current ? (installed ? 'installed' : 'checked') : '';
  useEffect(() => {
    if (step && (!document.activeElement || document.activeElement === document.body)) title.current?.focus({ preventScroll: true });
  }, [step]);

  const headline = !desktop
    ? zh ? '从文件安装模组要在电脑上的星枢里操作。' : 'Installing from a file happens in the desktop app.'
    : busy === 'reading'
      ? zh ? '正在读取这个文件…' : 'Reading the file…'
      : busy === 'checking'
        ? zh ? '正在检查它会修改游戏里的哪些文件…' : 'Checking which game files it changes…'
        : busy === 'installing'
          ? zh ? `正在备份并安装“${name}”…` : `Backing up and installing ${name}…`
          : installed
            ? zh ? `“${name}”安装完成，替换了 ${installed.installedCount} 个文件。` : `${name} is installed; ${counted(installed.installedCount, 'file was', 'files were')} replaced.`
            : lookingForGame
              ? zh ? '正在检测游戏位置…' : 'Looking for the game…'
              : !installationId
                ? zh ? '先告诉星枢游戏装在哪，再安装模组。' : 'Tell XingShu where the game is before installing mods.'
                : current
                  ? current.alreadyInstalled
                    ? zh ? `“${name}”已经安装过了。` : `${name} is already installed.`
                    : current.canInstall && installable > 0 && optionalPending
                      ? zh ? `“${name}”可以安装，但有 ${current.unmatchedFiles.length} 个可选文件没找到，需要你先确认。` : `${name} can be installed, but ${current.unmatchedFiles.length} optional file${current.unmatchedFiles.length > 1 ? 's were' : ' was'} not found. Confirm below first.`
                      : current.canInstall && installable > 0
                        ? zh ? `“${name}”可以安装，会替换游戏里 ${installable} 个文件。` : `${name} can be installed. It replaces ${installable} game file${installable > 1 ? 's' : ''}.`
                        : zh ? `“${name}”现在无法安装。` : `${name} cannot be installed right now.`
                  : askPassword
                    ? zh ? '这个压缩包有密码。' : 'This archive has a password.'
                    : zh ? '把模组文件拖进这个窗口，或者选择一个。' : 'Drop a mod file onto this window, or choose one.';

  const promise = zh ? '安装前会先备份将被修改的文件，出现问题时可撤销。' : 'Files are backed up first, so an install can be undone.';
  const lead =
    !desktop || lookingForGame
      ? ''
      : !installationId
        ? waitingForGame
          ? zh ? `已收到“${incoming}”，选好游戏位置后会自动检查。` : `${incoming} is waiting. It is checked as soon as the game folder is set.`
          : launch.activeError || promise
        : current
          ? `${label(SOURCE_KIND, current.sourceKind, zh)}${zh ? '，' : ', '}${picked.current.get(sourcePath) ?? current.sourcePath}`
          : askPassword
            ? incoming
            : promise;

  const installWords = zh ? ['备份并安装', '正在安装…'] : ['Back up and install', 'Installing…'];
  const exportWords = current
    ? zh ? [`导出安卓版贴图包（${current.androidExportableCount} 张）`, '正在导出…'] : [`Export Android texture pack (${current.androidExportableCount})`, 'Exporting…']
    : [];
  const checkWords = zh ? ['使用密码重试', '正在检查…'] : ['Try with password', 'Checking…'];
  const otherFile = (look: string) => (
    <button type="button" className={`xs-btn ${look}`} aria-disabled={Boolean(busy) || undefined} onClick={chooseAnother}>
      {zh ? '选择其他文件' : 'Choose another file'}
    </button>
  );
  const manage = (look: string) => (
    <Link className={`xs-btn ${look}`} to="/extensions/launcher">
      {zh ? '前往模组页管理' : 'Manage it on the mods page'}
    </Link>
  );
  // 主按钮旁边那个次要的，不和主按钮重复。
  const besides = settled && next ? manage : stuck && !next ? undefined : otherFile;

  return (
    <div className="xs-page xs-inbox" ref={page}>
      <input ref={picker} type="file" accept=".zip,.rar,.xspkg,.apmm,.bundle" hidden onChange={(event) => void pickFile(event)} />
      <div className="xs-inbox-main" data-update-busy={busy === 'installing' || busy === 'exporting' ? 'true' : undefined}>
        <header className="xs-look-head">
          <h1 className="xs-h-page" ref={title} tabIndex={-1}>
            {headline}
          </h1>
          {lead && <p className="xs-muted xs-inbox-lead">{lead}</p>}

          {desktop && !installationId && !lookingForGame && (
            <div className="xs-look-actions">
              <button type="button" className="xs-btn xs-btn--primary" onClick={() => launch.setLocationOpen(true)}>
                {zh ? '选择游戏位置' : 'Pick the game folder'}
              </button>
            </div>
          )}

          {current && (
            <div className="xs-look-actions">
              {/* key：和“备份并安装”不是同一个按钮。不然装完后焦点还在上面，再按一下回车就跳到下一个了。 */}
              {(settled || stuck) && next ? (
                <button type="button" key="next" className="xs-btn xs-btn--primary" aria-disabled={Boolean(busy) || undefined} onClick={() => !busy && void inspect(next)}>
                  {zh ? '检查下一个' : 'Check the next one'}
                </button>
              ) : stuck ? (
                otherFile('xs-btn--primary')
              ) : settled ? (
                manage('xs-btn--primary')
              ) : (
                <button
                  type="button"
                  className="xs-btn xs-btn--primary xs-work"
                  aria-disabled={!canInstall || undefined}
                  aria-busy={busy === 'installing' || undefined}
                  onClick={() => (canInstall ? void install() : missingTick.current?.focus())}
                >
                  <Swap words={installWords} now={installWords[busy === 'installing' ? 1 : 0]} />
                </button>
              )}
              {(current.androidExportableCount ?? 0) > 0 && (
                <button
                  type="button"
                  className="xs-btn xs-btn--outline"
                  aria-disabled={Boolean(busy) || blocked || undefined}
                  aria-busy={busy === 'exporting' || undefined}
                  onClick={() => void exportAndroid()}
                >
                  <Swap words={exportWords} now={exportWords[busy === 'exporting' ? 1 : 0]} />
                </button>
              )}
              {besides?.('xs-btn--quiet')}
            </div>
          )}

          {current && blocked && <p className="xs-muted xs-small">{zh ? '正在处理其他模组，完成后即可继续。' : 'Another mod is being changed. You can go on once that finishes.'}</p>}
          {current && error && <Said>{error}</Said>}
          {exported && (
            <Saved path={exported} zh={zh}>
              {zh ? `安卓版可用的贴图包已导出到：${exported}` : `The Android texture pack was saved to: ${exported}`}
            </Saved>
          )}
          {/* .xspkg 在安装记录里也能撤销，但那样模组页还会写着已安装、也装不了第二次，所以都请人到模组页卸载。 */}
          {installed?.backupId && (
            <p className="xs-muted">
              {zh ? '原文件已备份。如需还原，可在' : 'The original files are backed up. To go back, open the '}
              <Link className="xs-link xs-inline-link" to="/extensions/launcher">
                {zh ? '模组页' : 'Mods page'}
              </Link>
              {zh ? '找到此模组，点击“卸载”。' : ', find this mod and click “Remove”.'}
            </p>
          )}
        </header>

        {queue.length > 1 && installationId && (
          <Choice
            label={zh ? '本次拖入的文件' : 'Dropped files'}
            value={sourcePath}
            options={queue.map((path): [string, string, string?] => [path, shortName(nameOf(path)), done.includes(path) ? (zh ? '已安装' : 'installed') : undefined])}
            disabled={Boolean(busy)}
            onChange={(path) => void inspect(path)}
          />
        )}

        {desktop && installationId && askPassword && (
          <form
            className="xs-inbox-lock"
            onSubmit={(event) => {
              event.preventDefault();
              if (!busy && password.trim()) void inspect(sourcePath, password.trim(), true);
            }}
          >
            {error && <Said>{error}</Said>}
            <div className="xs-location-form">
              <input
                type="password"
                className="xs-input"
                value={password}
                readOnly={Boolean(busy)}
                autoFocus
                onChange={(event) => setPassword(event.target.value)}
                aria-label={zh ? '压缩包的解压密码' : 'Archive password'}
                placeholder={zh ? '压缩包有密码，请在此输入（仅本次使用，不保存）' : 'This archive has a password; enter it here (used once, never saved)'}
              />
              <button type="submit" className="xs-btn xs-btn--primary xs-work" aria-disabled={Boolean(busy) || !password.trim() || undefined} aria-busy={Boolean(busy) || undefined}>
                <Swap words={checkWords} now={checkWords[busy ? 1 : 0]} />
              </button>
            </div>
            {otherFile('xs-btn--quiet')}
          </form>
        )}

        {desktop && installationId && !current && !askPassword && (
          <>
            <DropZone zh={zh} busy={busy} blocked={blocked} file={incoming} error={error} onPick={() => picker.current?.click()} />
            <form
              className="xs-location-form"
              onSubmit={(event) => {
                event.preventDefault();
                if (!busy && !blocked) void inspect(sourcePath);
              }}
            >
              <input
                className="xs-input"
                value={sourcePath}
                readOnly={Boolean(busy)}
                onChange={(event) => setSourcePath(event.target.value)}
                aria-label={zh ? '模组文件或文件夹的路径' : 'Path to the mod file or folder'}
                placeholder={zh ? '也可以将文件或文件夹的路径粘贴到这里' : 'Or paste the path to a file or folder here'}
              />
              <button type="submit" className="xs-btn xs-btn--outline" aria-disabled={Boolean(busy) || blocked || !sourcePath.trim() || undefined}>
                {zh ? '检查' : 'Check'}
              </button>
            </form>
          </>
        )}

        {current && (
          <>
            {notes.size > 0 && (
              <ul className="xs-note xs-inbox-notes">
                {[...notes].map((text) => (
                  <li key={text}>{withoutTempId(text)}</li>
                ))}
              </ul>
            )}

            {current.hasCatalogBundle && (
              <label className="xs-check">
                <input
                  type="checkbox"
                  ref={onlyCatalog && !includeCatalog ? missingTick : undefined}
                  checked={includeCatalog}
                  disabled={Boolean(busy) || blocked || current.alreadyInstalled}
                  onChange={(event) => setIncludeCatalog(event.target.checked)}
                />
                <span>
                  {zh
                    ? '同时替换 catalog.bundle。仅当它与游戏当前使用的清单内容完全一致时才能替换，否则会被拦截。不确定时请勿勾选。'
                    : 'Also replace catalog.bundle. This only goes through when it is identical to the catalog the game is using now; anything else is refused. Leave it off if unsure.'}
                </span>
              </label>
            )}

            {current.optionalToken && !current.alreadyInstalled && (
              <label className="xs-check">
                <input
                  type="checkbox"
                  ref={optionalPending ? missingTick : undefined}
                  checked={agreedOptional === current.optionalToken}
                  disabled={Boolean(busy) || blocked}
                  onChange={(event) => setAgreedOptional(event.target.checked ? current.optionalToken : undefined)}
                />
                <span>
                  {zh
                    ? `包内有 ${current.unmatchedFiles.length} 个标为“可选”的文件，在你的游戏中未找到。我已查看下方清单，跳过这些文件，只安装能找到的。`
                    : `${current.unmatchedFiles.length} file${current.unmatchedFiles.length > 1 ? 's' : ''} marked optional were not found in your game. I have checked the list below; skip them and install the rest.`}
                </span>
              </label>
            )}

            {current.unmatchedFiles.length > 0 && (
              <details className="xs-fold" open={Boolean(current.optionalToken) || !current.canInstall}>
                <summary>
                  {current.optionalToken
                    ? zh ? `未找到的可选文件（${current.unmatchedFiles.length} 个）` : `Optional files not found (${current.unmatchedFiles.length})`
                    : zh ? `与你的游戏不匹配的文件（${current.unmatchedFiles.length} 个）` : `Files that do not match your game (${current.unmatchedFiles.length})`}
                </summary>
                <ul className="xs-inbox-files">
                  {current.unmatchedFiles.map((file) => (
                    <li key={file.sourceEntry}>
                      <span>{withoutTempId(file.sourceEntry)}</span>
                      <span>
                        <span>{formatModBytes(file.size)}</span>
                        <span>{withoutTempId(file.reason)}</span>
                      </span>
                    </li>
                  ))}
                </ul>
              </details>
            )}

            {changes.length > 0 && (
              <details className="xs-fold" open={current.matchedFiles.length <= 6}>
                <summary>
                  {settled
                    ? zh ? `已修改的文件（${changes.length} 个）` : `Files it changed (${changes.length})`
                    : zh ? `将修改的文件（${changes.length} 个）` : `Files it changes (${changes.length})`}
                </summary>
                <ul className="xs-inbox-files">
                  {changes.map((file) => (
                    <li key={`${file.sourceEntry}->${file.targetRel}`}>
                      <span>{file.targetRel}</span>
                      <span>
                        <span className={file.isCatalog || file.conflictWith ? 'xs-tag' : undefined}>{label(TARGET_KIND, file.targetKind, zh)}</span>
                        <span>{formatModBytes(file.size)}</span>
                        <span>{zh ? `来自 ${withoutTempId(file.sourceEntry)}` : `from ${withoutTempId(file.sourceEntry)}`}</span>
                        {file.alreadySame && <span>{zh ? '与游戏中当前文件相同' : 'same as the current file'}</span>}
                        {/* 后端有时在这里写占用它的模组叫什么，有时直接写原因。冲突里有“已被某某占用”那句，写的才是模组。 */}
                        {file.conflictWith && (
                          <strong>
                            {current.conflicts.some((text) => text.startsWith(`${file.targetRel} 已被 ${file.conflictWith} 占用`))
                              ? zh ? `与“${withoutTempId(file.conflictWith)}”修改同一个文件` : `conflicts with ${withoutTempId(file.conflictWith)}`
                              : withoutTempId(file.conflictWith)}
                          </strong>
                        )}
                      </span>
                    </li>
                  ))}
                </ul>
              </details>
            )}

            {(current.previewFiles.length > 0 || current.docFiles.length > 0) && (
              <p className="xs-muted xs-small">
                {current.previewFiles.length > 0 && (zh ? `包内附带的预览图：${current.previewFiles.join('、')}（仅供预览，不会放入游戏）。` : `Previews in the package: ${current.previewFiles.join(', ')} (not copied into the game). `)}
                {current.docFiles.length > 0 && (zh ? `附带的说明：${current.docFiles.join('、')}。` : `Docs: ${current.docFiles.join(', ')}.`)}
              </p>
            )}
          </>
        )}
      </div>

      {desktop && installationId && <OtherFiles key={installationId} installationId={installationId} zh={zh} blocked={blocked} onChanged={mods.reload} />}
    </div>
  );
}

/**
 * 还没有选文件时的一大块虚线框：整框都能点，也能拖进来。选了以后，读取、检查、没成功的原因都写在框里。
 * 文件拖进窗口的哪里都算数，所以一拖进窗口框就变粉（外壳那边有一层提示，见 upkeep.css）。
 */
function DropZone({
  zh,
  busy,
  blocked,
  file,
  error,
  onPick,
}: {
  zh: boolean;
  busy: string;
  blocked: boolean;
  file: string;
  error: string;
  onPick: () => void;
}) {
  const words = zh ? ['选择模组文件', '正在读取…', '正在检查…'] : ['Choose a mod file', 'Reading…', 'Checking…'];
  const off = Boolean(busy) || blocked;
  return (
    <div className="xs-dropzone" data-busy={Boolean(busy) || undefined} data-off={blocked || undefined}>
      <span className="xs-tile" aria-hidden="true">
        {busy ? <span className="xs-dots" /> : error ? <span className="xs-bang" /> : <EntryGlyph name="history" />}
      </span>
      <strong className="xs-dropzone-over">{zh ? '松手，星枢来检查这个模组' : 'Drop to inspect this mod'}</strong>
      <strong>{busy || error ? file : zh ? '将文件或文件夹拖到这里' : 'Drop a file or folder here'}</strong>
      {error && !busy ? (
        <p role="alert">{error}</p>
      ) : (
        <p>
          {blocked
            ? zh ? '正在处理其他模组，完成后即可选择文件。' : 'Another mod is being changed. You can choose a file once that finishes.'
            : zh ? '支持 .zip、.rar、.xspkg、.apmm、.bundle，或解压后的模组文件夹' : 'Supports .zip, .rar, .xspkg, .apmm, .bundle, or an extracted mod folder'}
        </p>
      )}
      <button type="button" className="xs-btn xs-btn--primary" aria-disabled={off || undefined} aria-busy={Boolean(busy) || undefined} onClick={() => !off && onPick()}>
        <Swap words={words} now={words[busy === 'reading' ? 1 : busy ? 2 : 0]} />
      </button>
    </div>
  );
}

interface LibraryFile {
  target: string;
  assets: string[];
  size: number;
}
interface LibraryEntry {
  id: string;
  name: string;
  author: string;
  archive: string;
  files: LibraryFile[];
  unmappedCount: number;
  conflicts: string[];
  status: string;
  canInstall: boolean;
  canRestore: boolean;
}
interface Finding {
  name: string;
  path: string;
  sha256: string;
  level: string;
  description: string;
  reasonCode?: string;
}

const FINDING_REASON_EN: Record<string, string> = {
  legacy_speed: 'Legacy speed plugin that conflicts with XingShu’s built-in Game Speed module; remove it before installing.',
  coordinated_speed: 'The system component XingShu uses to speed up the game. It can be removed in the speed settings.',
  duplicate_xingshu: 'Duplicate XingShu runtime DLL inside the game folder; remove the extra copy to avoid conflicts.',
  duplicate_dll: 'Another plugin/mod DLL with a conflicting name already exists here.',
  dual_proxy: 'External loader proxy DLL (such as BepInEx/MelonLoader/version.dll); keep only one loader to avoid crashes.',
  unknown_external: 'Unrecognized third-party DLL in the game folder; confirm you trust its source before running.',
};

function findingReason(finding: Finding, zh: boolean): string {
  if (!zh && finding.reasonCode && FINDING_REASON_EN[finding.reasonCode]) {
    return FINDING_REASON_EN[finding.reasonCode];
  }
  return finding.description;
}
interface ModReport {
  gamePath: string;
  libraryPath: string | null;
  compatible: boolean;
  findings: Finding[];
  library: LibraryEntry[];
  notes: string[];
}

const FINDING_LEVEL: Record<string, [string, string]> = {
  conflict: ['与星枢冲突', 'Conflicts with XingShu'],
  compatible: ['已识别，可兼容', 'Known and compatible'],
  review: ['未识别，需你确认', 'Unknown, needs review'],
};

/** 贴图库每一行的状态，后端只给中文，有的是两句连着。英文界面照这张表一句一句换，认不出的照原样写。 */
const LIBRARY_STATUS: Array<[RegExp, string]> = [
  [/^可安装 · 资源映射已核验$/, 'Ready to enable. The files it replaces have been checked.'],
  [/^可安装 · 旧纹理将转为 PNG，需启用静态立绘$/, 'Ready to enable. Its textures are converted to PNG and need the portrait replacement mod.'],
  [/^已启用 · 显示待实测$/, 'Enabled, but not yet confirmed to show in the game.'],
  [/^已安装 · 请启用静态立绘并在游戏内核对显示$/, 'Enabled. Turn on the portrait replacement mod, then check in the game that it shows.'],
  [/^已停用$/, 'Disabled.'],
  [/^模型\/语音待适配$/, 'Models and voice are not supported yet.'],
  [/^上次操作未完成，请(先)?还原。?$/, 'The last change did not finish. Restore it.'],
  [/^需重新适配，请先还原。$/, 'It no longer matches the game. Restore it first.'],
  [/^检测期间资源清单发生变化，请重新检测。$/, 'The game files changed during the check. Check again.'],
  [/^此渠道或游戏版本尚未适配。$/, 'This edition or game version is not supported yet.'],
  [/^此条目尚未适配所选游戏版本。$/, 'It does not support this game version yet.'],
  [/^未找到本地模组库。$/, 'The local mod library was not found.'],
  [/^(本地配套|配套模组)文件缺失或校验不符。$/, 'Its files in the library are missing or damaged.'],
  [/^此资源由其他模组使用，请先停用冲突项。$/, 'Another mod already replaces the same file. Disable that one first.'],
  [/^检测到同款外部安装，无 Hub 安装前备份。$/, 'The same files were installed without XingShu, so there is no backup of the originals.'],
  [/^(Steam )?游戏原件缺失或已被修改，不能(覆盖|适配)。$/, 'The original game files are missing or were changed, so they cannot be replaced.'],
  [/^(纹理 .+ 的原件缺失或已被替换，请完成游戏更新|无法唯一定位纹理 .+，请先完成所选渠道的热更新)。$/, 'The original texture was not found. Let the game finish updating first.'],
  [/^.+，请(先|完成|等待).*更新.*。$/, 'The game has not finished updating. Let it finish, then check again.'],
  [/^只有单一纹理可以适配静态立绘。$/, 'Files with several textures cannot be converted for the portrait replacement mod.'],
  [/^TapTap 纹理 .+ 的原件摘要与已核验版本不同。$/, 'The original texture differs from the version this mod was made for.'],
  [/^当前清单缺少可核验的纹理位置。$/, 'The place of the original texture could not be confirmed.'],
  [/^已有同名静态立绘，不能覆盖.*。$/, 'A portrait with the same name is already there and will not be replaced.'],
  [/^同名立绘或优先播放的动态卡面已存在：(.+)。$/, 'A portrait or animated card for the same picture is already there: $1.'],
  [/^请先处理冲突。$/, 'Deal with that one first.'],
  [/^资源映射已变化，请先还原再重新安装。$/, 'The files it replaces have moved. Enable it again after restoring.'],
  [/^资源键对应的原件位置或摘要已变化，请先还原再重新安装。$/, 'The original files have changed. Enable it again after restoring.'],
  [/^模组文件与记录的启停状态不一致，请核对文件。$/, 'Its files in the game were changed by something else.'],
  [/^(安装前备份校验失败|已有备份不匹配)。$/, 'The backup of the original files is damaged.'],
  [/^(已保存的模组载荷缺失或校验失败|静态立绘收据与核验后的原始载荷不符)。$/, 'The saved copy of the mod is missing or damaged.'],
];

function libraryStatus(status: string, zh: boolean): string {
  if (zh) return status.replace(/\s*·\s*/g, '，');
  return (status.match(/[^。]+。?/g) ?? [])
    .map((line) => {
      const hit = LIBRARY_STATUS.find(([words]) => words.test(line));
      return hit ? line.replace(hit[0], hit[1]) : line.replace(/\s*·\s*/g, ', ');
    })
    .join(' ');
}

/** 先按程度分，再按说明分：同一句说明只写一遍，要处理的排在前面。 */
function grouped(findings: Finding[], zh: boolean): Array<[string, Array<[string, Finding[]]>]> {
  const rank = (level: string) => (level === 'conflict' ? 0 : level === 'compatible' ? 2 : 1);
  const levels = new Map<string, Map<string, Finding[]>>();
  for (const finding of [...findings].sort((a, b) => rank(a.level) - rank(b.level))) {
    const reasons = levels.get(finding.level) ?? new Map<string, Finding[]>();
    const reason = findingReason(finding, zh);
    levels.set(finding.level, reasons.set(reason, [...(reasons.get(reason) ?? []), finding]));
  }
  return [...levels].map(([level, reasons]) => [level, [...reasons]]);
}

/** 文件在游戏文件夹里的哪一层。就在最外面的返回空。 */
function folderInGame(path: string, root: string): string {
  const inside = path.toLowerCase().startsWith(root.toLowerCase()) ? path.slice(root.length) : path;
  return inside.split(/[\\/]/).filter(Boolean).slice(0, -1).join('\\');
}

/** 会随游戏加载的其他插件，能停用；由星枢停用过的，能恢复。都没有时不显示。 */
function LoaderRows({ zh }: { zh: boolean }) {
  const mods = useMods();
  const running = useLaunch().action === 'running';
  const off = Boolean(mods.pendingKey) || running;
  const groups = [
    { restore: false, list: mods.loaders?.active ?? [], title: zh ? '随游戏加载' : 'Loads with the game', action: zh ? '停用' : 'Turn off' },
    { restore: true, list: mods.loaders?.aside ?? [], title: zh ? '已停用' : 'Turned off', action: zh ? '恢复' : 'Put back' },
  ].filter((group) => group.list.length > 0);
  if (!groups.length) return null;
  return (
    <div className="xs-inbox-group">
      {groups.map((group) => (
        <div key={group.title}>
          <h3 className="xs-tag xs-tag--plain">{group.title}</h3>
          <ul className="xs-inbox-loaders">
            {group.list.map((item) => (
              <li key={item.file}>
                <strong>{item.file}</strong>
                <button
                  type="button"
                  className="xs-btn xs-btn--outline xs-btn--sm"
                  aria-disabled={off || undefined}
                  aria-label={`${group.action} ${item.file}`}
                  title={running ? (zh ? '请先退出游戏。' : 'Quit the game first.') : undefined}
                  onClick={() => {
                    if (!off) void mods.moveLoaders([item], group.restore);
                  }}
                >
                  {group.action}
                </button>
              </li>
            ))}
          </ul>
        </div>
      ))}
      {mods.notice?.start === 'loaders' && (
        <div className="xs-mods-status">
          <ModsNotices />
        </div>
      )}
    </div>
  );
}

/** 游戏文件夹里不是星枢装的插件（右边一栏），和电脑上配套的本地贴图模组库（有才显示）。 */
function OtherFiles({ installationId, zh, blocked, onChanged }: { installationId: string; zh: boolean; blocked: boolean; onChanged: () => void }) {
  const { loaders } = useMods();
  // 游戏一退出，“停用”就能点了。
  useWatchGame();
  useNoticeScope();
  const [report, setReport] = useState<ModReport | null>(null);
  const [failure, setFailure] = useState('');
  /** 点了“重新检查”、还没查完。切回窗口时的重读是悄悄做的，按钮不跟着变。 */
  const [asked, setAsked] = useState(false);
  const [saving, setSaving] = useState(false);
  const [saved, setSaved] = useState('');
  const [saveProblem, setSaveProblem] = useState('');
  const [armed, setArmed] = useState('');
  /** 正在启用或还原的那一个，写成“install:编号”。 */
  const [acting, setActing] = useState('');
  const [told, setTold] = useState<{ id: string; ok: boolean; text: string } | null>(null);
  const [query, setQuery] = useState('');
  const alive = useRef(true);
  const ticket = useRef(0);
  const known = useRef(false);
  const working = Boolean(acting) || saving;

  const load = useCallback(
    async (quiet = false) => {
      const mine = ++ticket.current;
      try {
        const next = await invoke<ModReport>('get_external_mod_report', { installationId });
        if (mine !== ticket.current || !alive.current) return;
        known.current = true;
        setReport(next);
        setFailure('');
      } catch (caught) {
        // 悄悄重读没读成，原来的结果照旧留着。
        if (mine === ticket.current && alive.current && !(quiet && known.current)) setFailure(errorText(caught, zh));
      }
    },
    [installationId, zh],
  );

  useWindowReturn(() => {
    if (!working && !asked) void load(true);
  }, 5000);

  useEffect(() => {
    alive.current = true;
    void load();
    return () => {
      alive.current = false;
      ticket.current++;
    };
  }, [load]);

  // 停用、恢复或撤销以后，文件不在原来的位置了，下面的结果跟着重读。
  const active = loaders ? fileNames(loaders.active, true) : null;
  const before = useRef(active);
  useEffect(() => {
    if (before.current !== null && active !== null && before.current !== active) void load(true);
    before.current = active ?? before.current;
  }, [active, load]);

  const recheck = async () => {
    if (asked || working) return;
    setAsked(true);
    await load();
    if (alive.current) setAsked(false);
  };

  const act = async (item: LibraryEntry, operation: 'install' | 'restore') => {
    const key = `${operation}:${item.id}`;
    if (blocked || working || asked) return;
    setTold(null);
    if (armed !== key) {
      setArmed(key);
      return;
    }
    setArmed('');
    setActing(key);
    try {
      const message = await invoke<string>('external_mod_action', { installationId, itemId: item.id, action: operation });
      onChanged();
      if (alive.current) {
        setTold({ id: item.id, ok: true, text: message });
        await load(true);
      }
    } catch (caught) {
      if (alive.current) setTold({ id: item.id, ok: false, text: errorText(caught, zh) });
    } finally {
      if (alive.current) setActing('');
    }
  };

  const saveReport = async () => {
    if (blocked || working || asked) return;
    setSaving(true);
    setSaved('');
    setSaveProblem('');
    try {
      const path = await invoke<string>('archive_external_mod_report', { installationId });
      if (alive.current) setSaved(path);
    } catch (caught) {
      if (alive.current) setSaveProblem(errorText(caught, zh));
    } finally {
      if (alive.current) setSaving(false);
    }
  };

  // 上面单独列着、能直接停用的加载文件，下面不再重复；和别的文件有冲突的留着，那里写了是哪一种。
  const listed = new Set((loaders?.active ?? []).map((item) => item.file.toLowerCase()));
  const findings = (report?.findings ?? []).filter(
    (item) => item.level !== 'review' || !listed.has(item.name.toLowerCase()) || folderInGame(item.path, report?.gamePath ?? ''),
  );
  const library = report?.library ?? [];
  const usable = library.some((item) => item.canInstall || item.canRestore);
  const shown = library.filter((item) => `${item.name} ${item.author} ${item.archive}`.toLowerCase().includes(query.trim().toLowerCase()));
  const off = blocked || working || asked;

  const checkWords = zh ? ['重新检查', '正在检查…'] : ['Check again', 'Checking…'];
  const retryWords = zh ? ['重试', '正在重试…'] : ['Try again', 'Trying…'];
  const saveWords = zh ? ['保存检查结果', '正在保存…'] : ['Save the report', 'Saving…'];

  const fileRow = (finding: Finding) => (
    <li key={finding.path} title={`${finding.path}\nSHA-256 ${finding.sha256}`}>
      <strong>{finding.name}</strong>
      <span>{folderInGame(finding.path, report?.gamePath ?? '') || (zh ? '游戏文件夹' : 'Game folder')}</span>
    </li>
  );

  // 启用以后换成“还原”的还是同一个按钮（key 一样），键盘焦点就不会丢。
  const libraryButton = (item: LibraryEntry, operation: 'install' | 'restore', place: number) => {
    const key = `${operation}:${item.id}`;
    const words =
      acting === key
        ? operation === 'restore'
          ? zh ? '正在还原…' : 'Restoring…'
          : zh ? '正在启用…' : 'Enabling…'
        : armed === key
          ? operation === 'restore'
            ? zh ? '再次点击，还原为原来的贴图' : 'Click again to restore'
            : zh ? `再次点击，备份并替换 ${item.files.length} 张贴图` : `Click again to back up and replace ${counted(item.files.length, 'texture')}`
          : operation === 'restore'
            ? zh ? '还原' : 'Restore'
            : zh ? '启用' : 'Enable';
    return (
      <button
        type="button"
        key={place}
        className="xs-btn xs-btn--outline xs-btn--sm"
        aria-disabled={off || undefined}
        aria-busy={acting === key || undefined}
        aria-label={zh ? `${words}：${item.name}` : `${words}: ${item.name}`}
        onClick={() => void act(item, operation)}
        onBlur={() => setArmed((value) => (value === key ? '' : value))}
      >
        {words}
      </button>
    );
  };

  const libraryBody = (
    <>
      <div className="xs-inbox-library-head">
        <p className="xs-muted">
          {report?.libraryPath
            ? zh ? `文件位于 ${report.libraryPath}。启用前请先正常退出游戏。` : `Files are in ${report.libraryPath}. Quit the game before enabling one.`
            : zh ? '未找到配套的 ModLibrary 文件夹，因此只能查看，无法启用。' : 'The companion ModLibrary folder was not found, so entries can be viewed but not enabled.'}
        </p>
        {library.length > 8 && (
          <SearchBox
            value={query}
            label={zh ? '在模组库中搜索' : 'Search the library'}
            hint={zh ? '搜索模组或作者' : 'Search mods or authors'}
            onChange={setQuery}
            onInto={() => {}}
          />
        )}
      </div>
      <ul className="xs-inbox-library-rows" data-usable={usable || undefined}>
        {shown.map((item) => (
          <li key={item.id}>
            <div>
              <strong>{item.name}</strong>
              <span>
                {zh ? `作者 ${item.author}，${item.files.length} 张贴图` : `By ${item.author}, ${counted(item.files.length, 'texture')}`}
                {item.unmappedCount > 0 ? (zh ? `，另有 ${item.unmappedCount} 个文件（模型、语音）暂时无法安装` : `, ${counted(item.unmappedCount, 'other file', 'other files')} (models, voice) cannot be installed yet`) : ''}
                {usable && `${zh ? '。' : '. '}${libraryStatus(item.status, zh)}`}
              </span>
              {item.conflicts.length > 0 && (
                <span>{zh ? `不能与以下模组同时启用：${item.conflicts.join('、')}` : `Cannot be enabled together with: ${item.conflicts.join(', ')}`}</span>
              )}
              {told?.id === item.id && (told.ok ? <p role="status">{told.text}</p> : <Said>{told.text}</Said>)}
            </div>
            {(['restore', 'install'] as const).filter((operation) => (operation === 'restore' ? item.canRestore : item.canInstall)).map((operation, place) => libraryButton(item, operation, place))}
          </li>
        ))}
      </ul>
      {shown.length === 0 && <p className="xs-muted">{zh ? '未找到匹配项。' : 'Nothing matches.'}</p>}
    </>
  );

  return (
    <>
      <section className="xs-upkeep-card xs-inbox-other" aria-labelledby="xs-inbox-other">
        <div className="xs-upkeep-bar">
          <h2 className="xs-h-section" id="xs-inbox-other">
            {zh ? '非星枢安装的插件' : 'Other plugins'}
          </h2>
          {report && (
            <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-disabled={asked || working || undefined} aria-busy={asked || undefined} onClick={() => void recheck()}>
              <Swap words={checkWords} now={checkWords[asked ? 1 : 0]} />
            </button>
          )}
        </div>

        {report && failure && <Said>{zh ? `未能重新检查：${failure}` : `Could not check again: ${failure}`}</Said>}

        {!report ? (
          failure ? (
            <div className="xs-inbox-blind">
              <Said>{zh ? `未能检查游戏文件夹：${failure}` : `The game folder could not be checked: ${failure}`}</Said>
              <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-disabled={asked || undefined} aria-busy={asked || undefined} onClick={() => void recheck()}>
                <Swap words={retryWords} now={retryWords[asked ? 1 : 0]} />
              </button>
            </div>
          ) : (
            <p className="xs-muted">{zh ? '正在检查游戏文件夹中的文件…' : 'Checking files in the game folder…'}</p>
          )
        ) : findings.length === 0 ? (
          <>
            <LoaderRows zh={zh} />
            <p className="xs-muted">
              {listed.size > 0
                ? zh ? '未发现其他需要处理的文件。手动替换过的贴图无法在这里检测。' : 'Nothing else needs your attention. Manually replaced textures are not detected here.'
                : zh ? '游戏文件夹中未发现其他插件或加载器。手动替换过的贴图无法在这里检测。' : 'No other plugins or loaders were found in the game folder. Manually replaced textures are not detected here.'}
            </p>
          </>
        ) : (
          <>
            <LoaderRows zh={zh} />
            {grouped(findings, zh).map(([level, reasons]) => (
              <div className="xs-inbox-group" key={level}>
                <h3 className={`xs-tag${level === 'compatible' ? ' xs-tag--plain' : ''}`}>{label(FINDING_LEVEL, level, zh)}</h3>
                {reasons.map(([reason, files]) => (
                  <div key={reason}>
                    <p>{reason}</p>
                    <ul>{files.slice(0, files.length > 6 ? 4 : 6).map(fileRow)}</ul>
                    {files.length > 6 && (
                      <details className="xs-fold">
                        <summary>{zh ? `其余 ${files.length - 4} 个` : `${files.length - 4} more`}</summary>
                        <ul>{files.slice(4).map(fileRow)}</ul>
                      </details>
                    )}
                  </div>
                ))}
              </div>
            ))}
          </>
        )}
        {/* 上面单独列着的加载文件也在报告里，有文件就能保存。 */}
        {report && report.findings.length > 0 && (
          <div className="xs-inbox-save" data-update-busy={saving ? 'true' : undefined}>
            <button
              type="button"
              className="xs-btn xs-btn--outline xs-btn--sm"
              title={zh ? '将检查结果和相应文件的副本保存为一个压缩包，可发给他人协助排查。' : 'Packs the report and copies of those files into one archive you can send to someone for help.'}
              aria-disabled={off || undefined}
              aria-busy={saving || undefined}
              onClick={() => void saveReport()}
            >
              <Swap words={saveWords} now={saveWords[saving ? 1 : 0]} />
            </button>
            {saved && (
              <Saved path={saved} zh={zh}>
                {zh ? `检查结果和相应文件的副本已保存到：${saved}。原文件不受影响。` : `The report and copies of those files were saved to: ${saved}. The originals are untouched.`}
              </Saved>
            )}
            {saveProblem && <Said>{saveProblem}</Said>}
          </div>
        )}
      </section>

      {report && (library.length > 0 || report.notes.length > 0) && (
        <div className="xs-inbox-library" data-wide={usable || undefined} data-update-busy={acting ? 'true' : undefined}>
          {library.length > 0 &&
            (usable ? (
              <section aria-labelledby="xs-inbox-library">
                <h2 className="xs-h-section" id="xs-inbox-library">
                  {zh ? `本地贴图模组库（${library.length} 个）` : `Local texture mod library (${library.length})`}
                </h2>
                {libraryBody}
              </section>
            ) : (
              <details className="xs-fold">
                <summary>{zh ? `本地贴图模组库（${library.length} 个，仅供查看）` : `Local texture mod library (${library.length}, view only)`}</summary>
                {libraryBody}
              </details>
            ))}
          {report.notes.length > 0 && (
            <details className="xs-fold">
              <summary>{zh ? '关于适配和备份的说明' : 'Notes on compatibility and backups'}</summary>
              <ul className="xs-inbox-notes xs-muted">
                {report.notes.map((note) => (
                  <li key={note}>{note}</li>
                ))}
              </ul>
            </details>
          )}
        </div>
      )}
    </>
  );
}
