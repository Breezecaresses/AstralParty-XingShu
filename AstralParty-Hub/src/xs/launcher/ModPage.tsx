import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { Link, useLocation, useParams } from 'react-router-dom';
import { usePlatformAccount } from '../../shared/platformAccountClient';
import { openExternalUrl } from '../../shared/runtime';
import { fetchWorkshopModDetail, formatModBytes, readCachedWorkshopMods, workshopAssetUrl, type WorkshopModItem, type WorkshopVersionEntry } from '../../shared/workshopClient';
import { areModVersionsEquivalent, isHostedVariant, pickWorkshopVersion } from '../../shared/workshopUpdate';
import { normalizeModuleSlug } from '../../pages/launcher/launcherModMeta';
import { Halves, Sentences } from './controls';
import { GameSpeedSection } from './GameSpeedSection';
import { ModGlyph } from './Glyph';
import { HandMonitorLinkNote } from './HandMonitorLinkNote';
import { useLaunch } from './launchController';
import { ModsNotices, useNoticeScope } from './ModActions';
import { categoryNames, channelNames, INSPIRED_BY, modGroups } from './modCopy';
import { ModNow, ModWork } from './ModDetail';
import { useMods, type ModItem } from './modsController';
import { pausedNote } from './pluginIssue';
import { WEB_BASE_URL } from './useHomeStats';
import { otherVersionPicked, readWebOpenState } from './webOpen';
import './mods.css';

/**
 * 模组介绍页：左边是名字、图、作者写的介绍、含代码时的文件清单、其他版本和更新记录；右边一张卡说“现在怎样、能做什么”，
 * 开关和按钮跟模组页的说明卡是同一套，位置也一样，从那边点过来，手不用挪。
 * 工坊清单里已经有的（名字、说明、封面）先画出来，完整介绍读到了再补上。
 * 评论、收藏和作者自己的管理工具在网页上。网页上点“用星枢启动器安装”以后也落在这一页（见 webOpen.ts）。
 */

const WEB_BASE = WEB_BASE_URL;
const isOfficial = (id: string) => id.startsWith('xingshu.launcher.');

/** 其他版本和更新记录先各列这么多个，其余的点一下再展开。 */
const RECENT = 3;

function inline(text: string): ReactNode[] {
  const parts: ReactNode[] = [];
  const pattern = /(\*\*[^*]+\*\*|`[^`*]+`)/g;
  let last = 0;
  let key = 0;
  for (let match = pattern.exec(text); match; match = pattern.exec(text)) {
    if (match.index > last) parts.push(text.slice(last, match.index));
    const token = match[0];
    parts.push(token.startsWith('**') ? <strong key={key++}>{inline(token.slice(2, -2))}</strong> : <code key={key++}>{token.slice(1, -1)}</code>);
    last = match.index + token.length;
  }
  if (last < text.length) parts.push(text.slice(last));
  return parts;
}

/** 作者写的介绍：只认标题、列表、加粗和行内代码，其余原样成段。 */
function Prose({ text }: { text: string }) {
  const nodes: ReactNode[] = [];
  let bullets: string[] = [];
  let steps: Array<[number, string]> = [];
  let key = 0;
  const flush = () => {
    if (bullets.length) {
      nodes.push(<ul key={key++}>{bullets.map((line, index) => <li key={index}>{inline(line)}</li>)}</ul>);
      bullets = [];
    }
    if (steps.length) {
      nodes.push(<ol key={key++}>{steps.map(([number, line], index) => <li key={index} value={number}>{inline(line)}</li>)}</ol>);
      steps = [];
    }
  };
  for (const raw of text.split(/\r?\n/)) {
    const line = raw.trim();
    if (!line) {
      flush();
    } else if (line.startsWith('### ') || line.startsWith('## ') || line.startsWith('# ')) {
      flush();
      nodes.push(<h2 className="xs-h-section" key={key++}>{inline(line.replace(/^#+\s+/, ''))}</h2>);
    } else if (line.startsWith('- ') || line.startsWith('* ')) {
      if (steps.length) flush();
      bullets.push(line.slice(2));
    } else if (/^\d+\.\s+/.test(line)) {
      if (bullets.length) flush();
      steps.push([Number.parseInt(line, 10), line.replace(/^\d+\.\s+/, '')]);
    } else {
      flush();
      nodes.push(<p key={key++}>{inline(line)}</p>);
    }
  }
  flush();
  return <div className="xs-prose">{nodes}</div>;
}

/**
 * 官方模组的介绍在服务器上套的是同一个模板：“模块简介”重复了一遍说明，“核心特性”每个模组都一样，
 * “安装方式”教人去旧启动器里的入口。这几段不显示；以后作者另写了别的内容，照常显示。
 */
function withoutTemplate(text: string): string {
  return text
    .split(/^(?=#{1,3}\s)/m)
    .filter((section) => !/^#{1,3}\s+(模块简介|安装方式|使用方式)\s*$/m.test(section) && !section.includes('独立模块化封装'))
    .join('')
    .trim();
}

/** 作者自己放下载的网址。只认网页地址。 */
function website(url: string | null | undefined): URL | null {
  try {
    const to = new URL(url ?? '');
    return /^https?:$/.test(to.protocol) ? to : null;
  } catch {
    return null;
  }
}

function day(iso: string | null | undefined, zh: boolean): string {
  if (!iso) return '';
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) return iso;
  return date.toLocaleDateString(zh ? 'zh-CN' : 'en-US', { year: 'numeric', month: 'short', day: 'numeric' });
}

/** 从网页打开时多说一句：安装要自己点；官方模组没有“安装”，对应的是“启用”。 */
function webHint(item: ModItem, zh: boolean): string {
  if (!item.mine && item.canInstall) {
    return zh ? '从网页打开的模组不会自动安装，请核对信息后点击“安装此模组”。' : 'Nothing has been installed yet. Check the details, then choose “Install this mod”.';
  }
  if (item.source === 'official' && !item.enabled && item.canSwitch) {
    return zh ? '官方模组无需单独安装，点击开关即可启用。' : 'Official mods need no separate install. Just turn the switch on.';
  }
  return '';
}

/** 工坊清单里的那一份。没有完整介绍、截图和更新记录，但名字、说明和封面都有。 */
function listed(modId: string): WorkshopModItem | null {
  return readCachedWorkshopMods()?.items.find((entry) => entry.id === modId || entry.slug === modId) ?? null;
}

/** 一个模组一份：从一个模组直接换到另一个（比如接连从网页打开两个，再按鼠标侧键返回）时整块重来，不会还留着上一个的内容。 */
export function ModPage() {
  const { modId = '' } = useParams();
  return <ModPageBody key={modId} modId={modId} />;
}

function ModPageBody({ modId }: { modId: string }) {
  const { state, hash } = useLocation();
  const versionList = useRef<HTMLElement>(null);
  const request = useRef<AbortController | null>(null);
  const mods = useMods();
  const launch = useLaunch();
  const { zh } = mods;
  const noteDetail = useRef(mods.noteDetail);
  noteDetail.current = mods.noteDetail;
  useNoticeScope();
  const platform = usePlatformAccount();
  const [detail, setDetail] = useState<WorkshopModItem | null>(() => listed(modId));
  /** 完整的那份读到了。没读到时，detail 是清单里的，没有截图、介绍和更新记录。 */
  const [whole, setWhole] = useState(false);
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(true);
  const [shot, setShot] = useState(0);
  const [allVersions, setAllVersions] = useState(false);
  const [allOthers, setAllOthers] = useState(false);

  const load = useCallback(() => {
    request.current?.abort();
    const controller = new AbortController();
    request.current = controller;
    const { signal } = controller;
    setLoading(true);
    setError('');
    void (async () => {
      // A discarded render should not issue a second detail request.
      await Promise.resolve();
      if (signal.aborted) return;
      try {
        const next = await fetchWorkshopModDetail(modId, platform.token || null, signal);
        if (signal.aborted) return;
        setDetail(next);
        setWhole(true);
        setShot(0);
        noteDetail.current(next);
      } catch (caught) {
        if (!signal.aborted) setError(caught instanceof Error ? caught.message : String(caught));
      } finally {
        if (!signal.aborted) setLoading(false);
      }
    })();
  }, [modId, platform.token]);

  useEffect(() => {
    load();
    return () => request.current?.abort();
  }, [load]);

  const item = useMemo(
    () => (detail ? mods.items.find((entry) => entry.id === detail.id) : undefined),
    [detail, mods.items],
  );
  const noGame = !launch.installationId && !launch.target.busy;
  // 游戏文件夹里装了什么还没读完，这时候说“尚未安装”不准。
  const checking = !mods.ready && !noGame;
  const showVersions = () => {
    versionList.current?.focus({ preventScroll: true });
    versionList.current?.scrollIntoView({ block: 'start' });
  };
  useEffect(() => {
    if (hash === '#versions' && whole && item?.needsVersionChoice) showVersions();
  }, [hash, whole, item?.needsVersionChoice]);

  const speedMod = normalizeModuleSlug(modId) === 'game-speed' ? mods.items.find((entry) => normalizeModuleSlug(entry.id) === 'game-speed') : undefined;
  const speedSettings = (speedMod?.officialMod?.installed || speedMod?.enabled) && launch.installationId && (
    <GameSpeedSection key={launch.installationId} installationId={launch.installationId} enabled={speedMod.enabled} zh={zh} />
  );

  if (!detail) {
    return (
      <div className="xs-page">
        <div className="xs-page-main">
          <header className="xs-look-head">
            <h1 className="xs-h-page">
              {loading ? (zh ? '正在读取这个模组的介绍…' : 'Loading this mod…') : zh ? '未能读取这个模组的介绍。' : 'This mod could not be loaded.'}
            </h1>
            {error && <p className="xs-muted">{error}</p>}
            {!loading && (
              <div className="xs-chip-row">
                <button type="button" className="xs-btn xs-btn--primary" onClick={() => load()}>
                  {zh ? '重试' : 'Try again'}
                </button>
                <Link className="xs-btn xs-btn--outline" to="/extensions/launcher?view=workshop">
                  {zh ? '浏览工坊' : 'Open the workshop'}
                </Link>
              </div>
            )}
          </header>
          {!loading && speedSettings}
        </div>
      </div>
    );
  }

  const official = isOfficial(detail.id);

  // 官方模组的封面是一张放大的徽标，左上角已经有它的图形了，不再放一遍。
  const shots = (detail.gallery ?? []).map((image) => ({ url: workshopAssetUrl(image.url), caption: image.caption }));
  const cover = official ? '' : workshopAssetUrl(detail.featuredImageUrl || detail.previewUrl);
  if (cover && !shots.some((entry) => entry.url === cover)) shots.unshift({ url: cover, caption: '' });
  const at = Math.min(shot, shots.length - 1);
  const current = shots[at];
  // 只有一张封面的都是方图：放在左边，说明排在它右边。
  const beside = Boolean(current) && !detail.gallery?.length && !detail.galleryCount;

  // 作者写的平台说明里常常是各个版本的名字（“仅立绘”“手牌卡图”），所以按渠道的编号写。
  const channels = (codes: string[]) => channelNames(codes, zh).join(zh ? '、' : ', ');
  const here = launch.target.channel;
  const fits = (entry: WorkshopVersionEntry) =>
    (entry.platforms.length ? entry.platforms : detail.platforms).includes(here);
  // 一个模组可以有几份文件：各个渠道的、只换立绘的、旧版本。启动器按当前渠道优先选匹配的发行包，其余列在“其他版本”里。
  const files = official ? [] : (detail.versions ?? []).filter((entry) => entry.downloadUrl);
  const exactChannelFile = here
    ? files.find((entry) => entry.platforms.length === 1 && entry.platforms[0] === here && (entry.channel || 'release') === 'release')
    : undefined;
  const fittingFiles = files
    .filter(fits)
    .sort((a, b) => (a.platforms.length || 99) - (b.platforms.length || 99));
  const defaultFile = files.find((entry) => entry.sha256 === detail.sha256);
  const updateFile = item?.updateVersionId ? files.find((entry) => entry.id === item.updateVersionId) : undefined;
  const standard =
    updateFile ??
    exactChannelFile ??
    (defaultFile && fits(defaultFile) ? defaultFile : undefined) ??
    fittingFiles[0] ??
    defaultFile ??
    files[0];
  const others = files.filter((entry) => item?.needsVersionChoice || entry !== standard).sort((a, b) => Number(fits(b)) - Number(fits(a)));
  const mismatch = Boolean((item?.canInstall || item?.hasUpdate) && here && standard && !fits(standard));
  const canInstallVersion = (entry: WorkshopVersionEntry) =>
    Boolean(item && !noGame && mods.ready && detail.downloadable && fits(entry) &&
      isHostedVariant(detail.id, entry) && pickWorkshopVersion(detail.versions ?? [], entry.id!) === entry);
  const external = website(detail.externalUrl);
  const credit = official ? INSPIRED_BY[normalizeModuleSlug(detail.id)] : undefined;
  const version = item?.needsVersionChoice ? '' : updateFile?.version || detail.version;
  const bytes = item?.needsVersionChoice ? 0 : updateFile?.sizeBytes ?? detail.sizeBytes;
  const installed = item?.installedVersion && item.installedVersion !== version ? item.installedVersion : '';
  const facts = (
    [
      [zh ? '版本' : 'Version', version ?? ''],
      [zh ? '已安装' : 'Installed', installed],
      [zh ? '适配游戏' : 'Game version', official ? '' : detail.gameVersion],
      [zh ? '渠道' : 'Editions', channels(detail.platforms)],
      [zh ? '大小' : 'Size', !official && bytes > 0 ? formatModBytes(bytes) : ''],
      [zh ? '下载' : 'Downloads', typeof detail.downloads === 'number' ? (zh ? `${detail.downloads.toLocaleString('zh-CN')} 次` : detail.downloads.toLocaleString('en-US')) : ''],
      [zh ? '许可' : 'License', official ? '' : detail.license ?? ''],
    ] satisfies Array<[string, string]>
  ).filter(([, value]) => Boolean(value));

  const codeFiles = detail.archiveFiles?.length
    ? detail.archiveFiles.map((file) => ({ name: file.name, size: file.sizeBytes, sha256: file.sha256 }))
    : (detail.dllFiles ?? []).map((file) => ({ name: file.name, size: file.sizeBytes, sha256: file.sha256 }));

  // 作者没写更新记录时，用每个版本自己的说明；已经列在“其他版本”里的不重复。
  const history = detail.changelog?.length
    ? detail.changelog.map((entry) => ({ version: entry.version, date: entry.date, title: entry.title, notes: entry.notes }))
    : (others.length ? [standard] : (detail.versions ?? [])).map((entry) => ({ version: entry.version, date: entry.publishedAt, title: entry.title, notes: entry.notes }));

  const fromWeb = readWebOpenState(state);
  const pickedEntry = fromWeb?.version && whole ? pickWorkshopVersion(files, fromWeb.version) : undefined;
  const installedHash = item?.localState?.installedSha256?.toLowerCase();
  const alreadyInstalled = pickedEntry && item?.mine &&
    (!item.installedVersionId || item.installedVersionId.toLowerCase() === pickedEntry.id?.toLowerCase()) &&
    (installedHash ? installedHash === pickedEntry.sha256?.toLowerCase()
      : !!item.installedVersion && areModVersionsEquivalent(pickedEntry.version, item.installedVersion));
  const directPickedEntry =
    pickedEntry && (pickedEntry !== standard || item?.mine) && canInstallVersion(pickedEntry) && !alreadyInstalled
      ? pickedEntry
      : undefined;
  // 还没选游戏位置，或者这个模组启动器装不了的时候，先不提版本的事，下面有更要紧的话。
  const otherVersion =
    !directPickedEntry && fromWeb && whole && item && mods.ready && (item.mine || item.canInstall)
      ? otherVersionPicked(fromWeb.version, standard?.version ?? detail.version, item.installedVersion)
      : '';
  const listedHere = others.some((entry) => areModVersionsEquivalent(entry.version, otherVersion));
  // 和进度、结果用同一块地方（按钮下面），它们出来时让位，按钮不会上下跳。
  const hint = fromWeb && item && !mods.pendingKey && !mods.notice && !mods.codeConfirm ? webHint(item, zh) : '';
  // 官方模组和原版立绘在网页上没有可下载的文件。
  const webHasFiles = detail.installKind !== 'xspkg' && detail.installKind !== 'native_config';

  const webUrl = `${WEB_BASE}/mod/${encodeURIComponent(detail.slug || detail.id)}`;
  const written = (detail.longDescription || '').trim();
  const about = official ? withoutTemplate(written) : written;
  const kind = (official && item && modGroups(zh).find((group) => group.id === item.group)?.label) || categoryNames(detail, zh);

  return (
    <div className="xs-mm xs-mdoc">
      <article className="xs-mm-main">
        <header className="xs-mdoc-head">
          <span className="xs-mdoc-mark" data-on={(item?.mine && item.enabled) || undefined} aria-hidden="true">
            <ModGlyph id={detail.id} name={detail.name} />
          </span>
          <div>
            <h1 data-long={detail.name.length > 12 || undefined}>{detail.name}</h1>
            <p className="xs-mcard-facts">
              <span>
                {zh ? '作者 ' : 'by '}
                {detail.authorKey ? (
                  <Link className="xs-inline-link" to={`/author/${encodeURIComponent(detail.authorKey)}`}>
                    {detail.author}
                  </Link>
                ) : (
                  detail.author
                )}
              </span>
              {kind && <span>{kind}</span>}
              {detail.containsCode && <span className="xs-tag">{zh ? '含代码' : 'Has code'}</span>}
            </p>
          </div>
        </header>

        <div className="xs-mdoc-lead" data-beside={beside || undefined}>
          {current && (
            <figure className="xs-mdoc-shots">
              {shots.length > 1 ? (
                <button
                  type="button"
                  className="xs-mdoc-shot"
                  title={zh ? '点击查看下一张' : 'Click for the next one'}
                  onClick={() => setShot((at + 1) % shots.length)}
                >
                  <img src={current.url} alt={current.caption || (zh ? `${detail.name} 的第 ${at + 1} 张截图` : `Screenshot ${at + 1} of ${detail.name}`)} />
                </button>
              ) : (
                <span className="xs-mdoc-shot">
                  <img src={current.url} alt={current.caption || (zh ? `${detail.name} 的封面` : `Cover of ${detail.name}`)} />
                </span>
              )}
              {shots.length > 1 && (
                <div className="xs-mdoc-thumbs">
                  {shots.map((entry, index) => (
                    <button
                      key={entry.url}
                      type="button"
                      aria-pressed={index === at}
                      aria-label={zh ? `第 ${index + 1} 张截图` : `Screenshot ${index + 1}`}
                      onClick={() => setShot(index)}
                    >
                      <img src={entry.url} alt="" loading="lazy" />
                    </button>
                  ))}
                  {current.caption && <figcaption>{current.caption}</figcaption>}
                </div>
              )}
            </figure>
          )}
          <p className="xs-mdoc-desc">
            <Halves text={(official && item?.brief) || detail.description || (whole && !about ? (zh ? '作者未填写说明。' : 'The author left no description.') : '')} />
          </p>
        </div>

        {speedSettings}

        {!whole &&
          (error ? (
            <p className="xs-note xs-mdoc-miss">
              <span>{zh ? `未能读取完整介绍：${error}` : `The full description could not be loaded: ${error}`}</span>
              <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={() => load()}>
                {zh ? '重试' : 'Try again'}
              </button>
            </p>
          ) : (
            <p className="xs-muted">{zh ? '正在读取完整介绍…' : 'Loading the full description…'}</p>
          ))}

        {about && (
          <section>
            <Prose text={about} />
            {detail.targetInfo && !official && (
              <p className="xs-muted xs-small xs-mdoc-target">{zh ? `会修改：${detail.targetInfo}` : `It changes: ${detail.targetInfo}`}</p>
            )}
          </section>
        )}

        {credit && (
          <p className="xs-muted xs-small xs-mdoc-target">
            {zh ? '功能灵感来自 ' : 'Inspired by the open-source work of '}
            <button type="button" className="xs-link xs-inline-link" onClick={() => void openExternalUrl(credit.url)}>
              {credit.author}
            </button>
            {zh ? ' 的开源项目，感谢原作者。' : '. Thank you.'}
          </p>
        )}

        {detail.containsCode && (
          <section className="xs-note xs-mdoc-code">
            <h2 className="xs-h-section">{zh ? '此模组包含代码' : 'This mod contains code'}</h2>
            <p>
              {zh
                ? '含代码的模组能做的事比图片和声音多，因此每个版本都由管理员逐一审核后才上架。请只安装你信任的作者的模组。'
                : 'Mods with code can do more than pictures and sound, so every version is reviewed by an admin before listing. Only install code from authors you trust.'}
            </p>
            {codeFiles.length > 0 && (
              <ul>
                {codeFiles.map((file) => (
                  <li key={file.name} title={`SHA-256 ${file.sha256}`}>
                    <span>{file.name}</span>
                    <span>{formatModBytes(file.size)}</span>
                  </li>
                ))}
              </ul>
            )}
          </section>
        )}

        {others.length > 0 && (
          <section ref={versionList} id="versions" tabIndex={-1}>
            <h2 className="xs-h-section xs-page-section">{zh ? '其他版本' : 'Other versions'}</h2>
            <p className="xs-mdoc-lead-in">
              {item?.needsVersionChoice
                ? (zh ? '无法确定原来的款式，请从下方选择要安装的版本。也可以下载后' : 'Choose a package below to keep your preferred style, or download it and ')
                : zh
                ? `启动器默认安装适合当前渠道的“${standard.title || standard.version}”。适合当前渠道的工坊托管版本可直接点击安装，其余可在浏览器中下载后`
                : `By default the launcher installs “${standard.title || standard.version}”. Compatible workshop-hosted versions can be installed directly, or download in the browser and `}
              <Link className="xs-link xs-inline-link" to="/extensions/import">
                {zh ? '从文件安装' : 'install it from the file'}
              </Link>
              {zh ? '。' : '.'}
            </p>
            <ul className="xs-rows">
              {others.slice(0, allOthers ? undefined : RECENT).map((entry, index) => {
                const directInstall = canInstallVersion(entry);
                const title = entry.title?.trim();
                const ambiguous = files.some((other) => other !== entry && other.title?.trim() === title &&
                  areModVersionsEquivalent(other.version, entry.version));
                const identifier = ambiguous || (!title && item?.needsVersionChoice) ? entry.id || entry.fileName : '';
                const variant = [title, identifier].filter(Boolean).join(' · ');
                const label = [entry.version, variant].filter(Boolean).join(' · ');
                const busyVersion = Boolean(mods.pendingKey) || launch.busy || launch.action === 'running';
                return (
                <li className="xs-row xs-mdoc-version" key={`${entry.id ?? entry.version}-${index}`}>
                  <span className="xs-serif">{entry.version}</span>
                  <div className="xs-row-main">
                    {variant && <strong><Halves text={variant} /></strong>}
                    {entry.notes && (
                      <span>
                        <Halves text={entry.notes} />
                      </span>
                    )}
                    <span className="xs-row-note">
                      {[channels(entry.platforms), entry.sizeBytes > 0 ? formatModBytes(entry.sizeBytes) : ''].filter(Boolean).join(zh ? '，' : ', ')}
                    </span>
                  </div>
                  {directInstall && item ? (
                    <button
                      type="button"
                      className="xs-btn xs-btn--outline xs-btn--sm"
                      aria-disabled={busyVersion || undefined}
                      aria-label={zh ? `安装 ${label}` : `Install ${label}`}
                      onClick={() => !busyVersion && void mods.install(item, entry)}
                    >
                      {zh ? '安装此版本' : 'Install'}
                    </button>
                  ) : (
                    <button
                      type="button"
                      className="xs-btn xs-btn--outline xs-btn--sm"
                      aria-label={zh ? `在浏览器中下载 ${label}` : `Download ${label} in the browser`}
                      onClick={() => void openExternalUrl(workshopAssetUrl(entry.downloadUrl))}
                    >
                      {zh ? '下载' : 'Download'}
                    </button>
                  )}
                </li>
                );
              })}
            </ul>
            {others.length > RECENT && (
              <button type="button" className="xs-btn xs-btn--outline xs-mdoc-all" aria-expanded={allOthers} onClick={() => setAllOthers((all) => !all)}>
                {allOthers ? (zh ? '收起' : 'Show fewer') : zh ? `查看全部 ${others.length} 个版本` : `Show all ${others.length} versions`}
              </button>
            )}
          </section>
        )}

        {history.length > 0 && (
          <section>
            <h2 className="xs-h-section xs-page-section">{zh ? '更新记录' : 'Changelog'}</h2>
            <ul className="xs-rows">
              {history.slice(0, allVersions ? undefined : RECENT).map((entry, index) => (
                <li className="xs-row xs-mdoc-version" key={`${entry.version}-${index}`}>
                  <span className="xs-serif">{entry.version}</span>
                  <div className="xs-row-main">
                    {entry.title && <strong>{entry.title}</strong>}
                    {entry.notes && (
                      <span>
                        <Halves text={entry.notes} />
                      </span>
                    )}
                    {!entry.title && !entry.notes && <span className="xs-muted">{zh ? '作者未填写此版本的更新内容。' : 'No notes for this version.'}</span>}
                    {entry.date && <span className="xs-row-note">{day(entry.date, zh)}</span>}
                  </div>
                </li>
              ))}
            </ul>
            {history.length > RECENT && (
              <button type="button" className="xs-btn xs-btn--outline xs-mdoc-all" aria-expanded={allVersions} onClick={() => setAllVersions((all) => !all)}>
                {allVersions ? (zh ? '收起' : 'Show fewer') : zh ? `查看全部 ${history.length} 个版本` : `Show all ${history.length} versions`}
              </button>
            )}
          </section>
        )}
      </article>

      <aside className="xs-card xs-mcard xs-mdoc-card" aria-label={zh ? '安装和启用' : 'Install and turn on'}>
        {item?.mine && <ModNow item={item} onFlip={(target) => void mods.toggle(target)} />}

        <div className="xs-mdoc-acts">
          {directPickedEntry && item && (
            <>
              <p className="xs-mcard-alert">
                {zh
                  ? `你在网页上选择了版本 ${directPickedEntry.title || directPickedEntry.version}，可直接安装此版本。`
                  : `You picked ${directPickedEntry.title || directPickedEntry.version} on the web. You can install it directly below.`}
              </p>
              <button
                type="button"
                className="xs-btn xs-btn--primary"
                aria-disabled={Boolean(mods.pendingKey) || launch.busy || launch.action === 'running' || undefined}
                onClick={() => {
                  if (mods.pendingKey || launch.busy || launch.action === 'running') return;
                  void mods.install(item, directPickedEntry);
                }}
              >
                {zh ? `安装所选版本 ${directPickedEntry.version}` : `Install ${directPickedEntry.version}`}
              </button>
            </>
          )}
          {otherVersion && (
            <p className="xs-mcard-alert">
              {zh
                ? `未能直接选中网页上的版本 ${otherVersion}。${listedHere ? `如需 ${otherVersion}，请在本页的“其他版本”中选择。` : webHasFiles ? `如需 ${otherVersion}，请在网页的版本列表中下载。` : ''}`
                : `The web selection ${otherVersion} could not be matched automatically.${listedHere ? ` ${otherVersion} is under “Other versions” on this page.` : webHasFiles ? ` To get ${otherVersion}, download it from the version list on the web.` : ''}`}
            </p>
          )}
          {mismatch && (
            <p className="xs-mcard-alert">
              {zh
                ? `启动器安装的版本仅支持 ${channels(standard.platforms)}，与当前渠道 ${channels([here])} 不符。${others.some(fits) ? '请在本页的“其他版本”中下载合适的版本。' : ''}`
                : `The version the launcher installs is for ${channels(standard.platforms)}, not ${channels([here])}.${others.some(fits) ? ' Get the matching one under “Other versions” on this page.' : ''}`}
            </p>
          )}
          {item?.adaptation && !checking && (
            <p className="xs-mcard-alert">{zh ? `需重新适配：${item.adaptation}` : `Needs re-adapting: ${item.adaptation}`}</p>
          )}
          {item?.paused && !checking && <p className="xs-mcard-alert"><Sentences texts={[pausedNote(zh, launch.pausedUntil)]} zh={zh} /></p>}
          {normalizeModuleSlug(detail.id) === 'hand-monitor' && !checking && !item?.paused && !launch.waitsForPlugin && <HandMonitorLinkNote zh={zh} on={Boolean(item?.enabled)} />}
          {launch.waitsForPlugin && !checking && !noGame && item?.viaPlugin() && (
            <p className="xs-mcard-alert">
              {launch.pluginIssue
                ? zh
                  ? `${launch.pluginIssue.title}，此模组${launch.pluginIssue.effect}。`
                  : `${launch.pluginIssue.title}. This mod ${launch.pluginIssue.effect}.`
                : !launch.conflict
                ? zh
                  ? '此模组需要星枢插件，但插件未能安装，请前往模组页查看原因。'
                  : 'This mod needs the XingShu plugin, which could not be installed. See the Mods page for the reason.'
                : zh
                  ? '此模组需要星枢插件。游戏文件夹中存在与星枢冲突的文件，请前往模组页处理后再安装插件。'
                  : 'This mod needs the XingShu plugin. Files in the game folder conflict with it. Sort them out on the Mods page first.'}
            </p>
          )}
          {noGame && !(item?.canSwitch || item?.canInstall) && (
            <>
              <p className="xs-mcard-alert">{zh ? '尚未选择游戏位置，目前只能查看，无法安装或启用模组。' : 'No game folder yet, so mods cannot be installed or turned on.'}</p>
              <button type="button" className="xs-btn xs-btn--primary" onClick={() => launch.setLocationOpen(true)}>
                {zh ? '选择游戏位置' : 'Pick the game folder'}
              </button>
            </>
          )}

          {item && !checking ? (
            !noGame &&
            (!item.mine && item.cannot === 'external' && external ? (
              <>
                <p>{zh ? `作者未将安装包上传到工坊，需前往作者的下载页（${external.host}）获取。` : `The author keeps the package on their own page (${external.host}).`}</p>
                <button type="button" className="xs-btn xs-btn--primary" onClick={() => void openExternalUrl(external.href)}>
                  {zh ? '前往作者的下载页' : 'Open the author’s page'}
                </button>
              </>
            ) : (
              <ModWork item={item} onPage onChoose={others.length ? showVersions : load} />
            ))
          ) : (
            !item?.mine && (
              <p className="xs-muted xs-small">
                {checking || mods.workshopLoading || loading
                  ? zh ? '正在检测是否已安装…' : 'Checking whether you have it…'
                  : official
                    ? zh ? '当前版本的星枢还不支持此模组，请更新启动器，或稍后再试。' : 'This version of XingShu does not support this mod yet. Update the launcher, or try again later.'
                    : zh ? '此模组不在工坊清单中，暂时无法在启动器中安装。' : 'This mod is not in the workshop list, so it cannot be installed from the launcher right now.'}
              </p>
            )
          )}
          {hint && !checking && <p className="xs-muted xs-small">{hint}</p>}
          <div className="xs-mods-status" aria-live="polite">
            <ModsNotices about={item} />
          </div>
        </div>

        <dl className="xs-facts">
          {facts.map(([name, value]) => (
            <div key={name}>
              <dt>{name}</dt>
              <dd>{value}</dd>
            </div>
          ))}
        </dl>

        <div className="xs-mdoc-web">
          <button type="button" className="xs-btn xs-btn--outline" onClick={() => void openExternalUrl(webUrl)}>
            {zh ? '在浏览器中打开此模组' : 'Open in the browser'}
          </button>
          <p className="xs-muted xs-small">{zh ? '评论、收藏和作者的管理工具在网页上。' : 'Comments, bookmarks and the author’s own tools are on the web.'}</p>
        </div>
      </aside>
    </div>
  );
}
