import { Link } from 'react-router-dom';
import { formatModBytes } from '../../shared/workshopClient';
import { normalizeModuleSlug } from '../../pages/launcher/launcherModMeta';
import { ConfirmButton } from './account/parts';
import { counted } from './counted';
import { ModGlyph } from './Glyph';
import { HandMonitorLinkNote } from './HandMonitorLinkNote';
import { useLaunch } from './launchController';
import { categoryNames, channelNames, modGroups, shortBrief } from './modCopy';
import { ModName, ModSwitch, useModsHold, useModState, WorkButton } from './ModRows';
import { useMods, type ModItem } from './modsController';
import { pausedNote } from './pluginIssue';

/**
 * 选中的那个模组：是什么、现在怎样、能对它做什么。
 *
 * 宽窗口是右边的一张卡（ModCard），窄窗口是贴在启动栏上沿的一条（ModBar）。
 * 卡片每一块的位置固定：上面是名字，接着是开关，中间是说明（太长时自己滚动），按钮总在最下面，
 * 换着看不同的模组时，要点的东西都在原处。
 */

interface DetailProps {
  item: ModItem;
  onFlip: (item: ModItem) => void;
}

const install = (zh: boolean): [string, string] => (zh ? ['安装此模组', '安装中'] : ['Install this mod', 'Installing']);
const update = (zh: boolean): [string, string] => (zh ? ['更新', '更新中'] : ['Update', 'Updating']);

/** 名字下面那一行：从哪来的、归在哪一类。工坊里还没装的，说清作者、类型、大小和多少人下载过。 */
function facts(item: ModItem, zh: boolean): string[] {
  if (item.source === 'official') return [zh ? '官方模组' : 'Official', modGroups(zh).find((group) => group.id === item.group)?.label ?? ''];
  if (item.mine) {
    const version = item.installedVersion || item.version;
    return [item.source === 'local' ? (zh ? '从文件导入' : 'Imported') : zh ? `作者 ${item.author}` : `by ${item.author}`, version ? (zh ? `版本 ${version}` : `v${version}`) : ''];
  }
  return [
    zh ? `作者 ${item.author}` : `by ${item.author}`,
    categoryNames(item, zh),
    item.sizeBytes ? formatModBytes(item.sizeBytes) : '',
    item.downloads ? (zh ? `下载 ${item.downloads.toLocaleString('zh-CN')} 次` : counted(item.downloads, 'download')) : '',
  ];
}

function Facts({ item }: { item: ModItem }) {
  const { zh } = useMods();
  return (
    <p className="xs-mcard-facts">
      {facts(item, zh)
        .filter(Boolean)
        .map((fact) => (
          <span key={fact}>{fact}</span>
        ))}
    </p>
  );
}

/** 现在怎样、什么时候起作用，右端是开关。介绍页用的也是这一块。 */
export function ModNow({ item, onFlip }: DetailProps) {
  const [now, then] = useModState(item);
  return (
    <div className="xs-mcard-now">
      <div>
        <strong>{now}</strong>
        {then && <span>{then}</span>}
      </div>
      <ModSwitch item={item} onFlip={onFlip} />
    </div>
  );
}

/** 工坊里有、在这里却装不了：为什么，该怎么办。 */
function cannotText(item: ModItem, channel: string, zh: boolean, onPage: boolean): string {
  if (item.cannot === 'channel') {
    const names = channelNames(item.platforms ?? [], zh);
    if (names.join() === (zh ? '安卓' : 'Android')) {
      return zh ? '此模组仅供安卓手机使用，请在手机上的星枢中安装。' : 'This mod is for Android phones. Install it from XingShu on the phone.';
    }
    const here = channelNames([channel], zh)[0];
    return zh ? `此模组不支持 ${here}，支持的渠道有：${names.join('、')}。` : `This mod does not support ${here}. It supports ${names.join(', ')}.`;
  }
  return onPage
    ? zh ? '此模组无法在启动器中直接安装，请在浏览器中打开此模组，查看作者提供的下载方式。' : 'This mod cannot be installed directly. Open it in the browser for the author’s download.'
    : zh ? '此模组无法在启动器中直接安装，请前往介绍页查看作者提供的下载方式。' : 'This mod cannot be installed directly. See its page for the author’s download.';
}

/** 安装、更新、卸载。现在不能点时，按钮上方说原因。介绍页用的也是这一块，在那里传 onPage。 */
export function ModWork({ item, onPage = false, onChoose }: { item: ModItem; onPage?: boolean; onChoose?: () => void }) {
  const mods = useMods();
  const { zh } = mods;
  const launch = useLaunch();
  const running = launch.action === 'running' && !launch.busy;
  return (
    <>
      {!item.mine && item.cannot && <p>{cannotText(item, launch.target.channel, zh, onPage)}</p>}
      {running && (!item.mine || item.hasUpdate || item.canRemove) && (
        <p className="xs-muted xs-small">
          {zh ? '游戏正在运行，退出游戏后才能安装、更新或卸载模组。' : 'The game is running. Quit it to install, update or remove mods.'}
        </p>
      )}
      {!item.mine && !item.cannot && <WorkButton item={item} words={install(zh)} className="xs-btn--primary xs-mcard-go" />}
      {item.mine && (item.hasUpdate || item.canRemove) && (
        <div className="xs-mcard-acts">
          {item.needsVersionChoice && onChoose ? (
            <button type="button" className="xs-btn xs-work xs-btn--primary" onClick={onChoose}>
              {zh ? '选择版本' : 'Choose version'}
            </button>
          ) : item.hasUpdate && <WorkButton item={item} words={update(zh)} className="xs-btn--primary" />}
          {item.canRemove && (
            <ConfirmButton
              key={item.key}
              className="xs-btn xs-btn--outline"
              label={zh ? '卸载' : 'Remove'}
              confirmLabel={zh ? '再次点击，确认卸载' : 'Click again to remove'}
              disabled={Boolean(mods.pendingKey) || running || launch.busy}
              onConfirm={() => void mods.remove(item)}
            />
          )}
        </div>
      )}
    </>
  );
}

export function ModCard({ item, onFlip }: DetailProps) {
  const mods = useMods();
  const { zh } = mods;
  const launch = useLaunch();
  const short = shortBrief(item, zh);

  return (
    <aside className="xs-card xs-mcard" aria-label={zh ? '模组详情' : 'Mod details'} data-mine={item.mine || undefined}>
      <header className="xs-mcard-head">
        {item.mine && <ModGlyph id={item.id} name={item.name} />}
        <div>
          <h2 data-long={item.name.length > 9 || undefined}>
            <ModName item={item} />
          </h2>
          <Facts item={item} />
        </div>
      </header>

      {item.mine && <ModNow item={item} onFlip={onFlip} />}

      <div className="xs-mcard-text" key={item.key} tabIndex={-1}>
        {item.containsCode && !item.mine && (
          <p className="xs-mcard-tags">
            <span className="xs-tag">{zh ? '含代码' : 'Has code'}</span>
          </p>
        )}
        {item.adaptation && <p className="xs-mcard-alert">{zh ? `需重新适配：${item.adaptation}` : `Needs re-adapting: ${item.adaptation}`}</p>}
        {item.paused && <p className="xs-mcard-alert">{pausedNote(zh, launch.pausedUntil)}</p>}
        {item.hasUpdate && (
          <p className="xs-mcard-alert">
            {item.needsVersionChoice
              ? zh ? '请先选择要安装的版本。选好前会保留原来的文件。' : 'Choose a version to install. Your existing files will stay in place until then.'
              : zh ? `有新版本 ${item.version}，当前安装的是 ${item.installedVersion ?? '旧版'}。` : `${item.version} is out. You have ${item.installedVersion ?? 'an older version'}.`}
          </p>
        )}
        {short !== item.brief && <p className="xs-mcard-short">{short}</p>}
        <p className="xs-mcard-full">{item.brief}</p>
        {/* 模组现在用不了时，不说账号联动的事。 */}
        {normalizeModuleSlug(item.id) === 'hand-monitor' && !item.paused && !launch.waitsForPlugin && <HandMonitorLinkNote zh={zh} on={item.enabled} compact />}
        {item.hasInGameSettings && (
          <p className="xs-mcard-hint">
            {normalizeModuleSlug(item.id) === 'game-speed'
              ? zh
                ? '可在下方直接配置加速方式与安装系统组件，也可进入游戏后点悬浮球在功能中心调节。'
                : 'Configure the speed engine and system component below, or adjust inside the game via the floating ball.'
              : zh
                ? `如需调整设置：进入游戏后点击悬浮球，在功能中心找到“${item.name}”。`
                : `To adjust it: open the floating ball in game and find “${item.name}”.`}
          </p>
        )}
      </div>

      <div className="xs-mcard-foot">
        <ModWork item={item} />
        {normalizeModuleSlug(item.id) === 'lobby-background' && (
          <Link className="xs-btn xs-btn--outline" to="/customize">
            {zh ? '前往游戏外观 · 大厅背景' : 'Open Lobby background'}
          </Link>
        )}
        {normalizeModuleSlug(item.id) === 'card-art-choice' && (
          <Link className="xs-btn xs-btn--outline" to="/customize?tab=cards">
            {zh ? '前往游戏外观 · 自定义手牌' : 'Open Custom card art'}
          </Link>
        )}
        {normalizeModuleSlug(item.id) === 'game-speed' && (
          <Link className="xs-btn xs-btn--outline" to={`/mod/${encodeURIComponent(item.workshopId ?? item.id)}`}>
            {zh ? '加速设置与系统组件' : 'Speed settings & system component'}
          </Link>
        )}
        {item.workshopId && normalizeModuleSlug(item.id) !== 'game-speed' && (
          <Link className="xs-btn xs-btn--outline" to={`/mod/${encodeURIComponent(item.workshopId)}`}>
            {zh ? '查看完整介绍和更新记录' : 'Full description and changelog'}
          </Link>
        )}
      </div>
    </aside>
  );
}

/** 窄窗口用的一条：名字、一句说明、介绍页的入口、开关。没选中时不出现，出现时盖住清单底部，不推动它。 */
export function ModBar({ item, onFlip }: DetailProps) {
  const mods = useMods();
  const { zh } = mods;
  const launch = useLaunch();
  const { why } = useModsHold();
  const [now, then] = useModState(item);
  const line = !item.mine
    ? item.cannot
      ? cannotText(item, launch.target.channel, zh, false)
      : facts(item, zh).filter(Boolean).slice(0, 2).join(zh ? '，' : ', ')
    : item.adaptation
      ? zh ? `${now}，需重新适配` : `${now}, needs re-adapting`
      : item.enabled && !why && then && then !== (zh ? '下次启动游戏时生效' : 'From the next launch')
        ? `${now}${zh ? '，' : ', '}${then}`
        : shortBrief(item, zh);
  const handMonitor = item.mine && normalizeModuleSlug(item.id) === 'hand-monitor';
  return (
    <aside className="xs-mbar" aria-label={zh ? '模组详情' : 'Mod details'}>
      <ModGlyph id={item.id} name={item.name} />
      <h2>{item.name}</h2>
      {/* 窄窗口没有说明卡，看队友手牌还差什么、去哪里设置，写在这一条里。 */}
      {handMonitor && !item.adaptation && !item.paused && !launch.waitsForPlugin ? (
        <HandMonitorLinkNote zh={zh} on={item.enabled} instead={line} compact />
      ) : (
        <p title={item.adaptation || line}>{line}</p>
      )}
      {(item.workshopId || normalizeModuleSlug(item.id) === 'game-speed') && (
        <Link className="xs-btn xs-btn--quiet" to={`/mod/${encodeURIComponent(item.workshopId ?? item.id)}`}>
          {normalizeModuleSlug(item.id) === 'game-speed' ? (zh ? '加速设置' : 'Speed settings') : zh ? '查看介绍' : 'Details'}
        </Link>
      )}
      {/* 有介绍页的在那里卸载；从文件安装的没有介绍页，窄窗口里只剩这一条，所以放在这里。 */}
      {item.canRemove && !item.workshopId && (
        <ConfirmButton
          key={item.key}
          className="xs-btn xs-btn--quiet xs-btn--sm"
          label={zh ? '卸载' : 'Remove'}
          confirmLabel={zh ? '再次点击，确认卸载' : 'Click again to remove'}
          disabled={Boolean(mods.pendingKey) || launch.busy || launch.action === 'running'}
          onConfirm={() => void mods.remove(item)}
        />
      )}
      {item.hasUpdate && <WorkButton item={item} words={update(zh)} className="xs-btn--outline xs-btn--sm" />}
      {item.mine ? (
        <ModSwitch item={item} onFlip={onFlip} />
      ) : (
        !item.cannot && <WorkButton item={item} words={zh ? ['安装', '安装中'] : ['Install', 'Installing']} className="xs-btn--primary" />
      )}
    </aside>
  );
}
