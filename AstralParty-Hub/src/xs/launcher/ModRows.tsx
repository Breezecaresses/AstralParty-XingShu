import { Fragment, useEffect, useState, type KeyboardEvent, type ReactNode, type RefObject } from 'react';
import { Link } from 'react-router-dom';
import { formatModBytes } from '../../shared/workshopClient';
import { Swap } from './controls';
import { counted } from './counted';
import { ModGlyph } from './Glyph';
import { useLaunch } from './launchController';
import { categoryName, nameParts, shortBrief } from './modCopy';
import { useMods, type ModItem } from './modsController';
import { needsPlugin, pausedState } from './pluginIssue';

/**
 * 模组页的几种行，以及它们共用的东西：开关、会画进度的安装按钮、一句话状态、方向键走格子。
 *
 * 一行分两半：名字那一半点一下选中，选中的再点一下进介绍页；右端的开关或按钮当场生效。
 */

/** 现在能不能改模组开关。不能时 why 说原因；一闪而过的那种（正在切别的）不算。 */
export function useModsHold(): { held: boolean; why: string } {
  const mods = useMods();
  const launch = useLaunch();
  const { zh } = mods;
  if (launch.busy) return { held: true, why: zh ? '正在启动游戏，暂时不能更改模组开关。' : 'The game is starting. These switches are on hold.' };
  if (launch.action === 'running') {
    return { held: true, why: zh ? '游戏正在运行，退出游戏后才能更改模组开关。' : 'The game is running. Quit it to change these switches.' };
  }
  return { held: !mods.ready || (Boolean(mods.pendingKey) && !mods.switching), why: '' };
}

/** 这个模组现在怎样、什么时候起作用。前一句是状态，后一句是它意味着什么。 */
export function useModState(item: ModItem): [string, string] {
  const mods = useMods();
  const launch = useLaunch();
  const { zh } = mods;
  if (!launch.installationId && !launch.target.busy) return zh ? ['开关不可用', '尚未选择游戏位置'] : ['Unavailable', 'No game folder yet'];
  if (!mods.ready) return [zh ? '正在读取…' : 'Reading…', ''];
  const on = item.enabled;
  const now = on ? (zh ? '已启用' : 'On') : zh ? '已停用' : 'Off';
  if (launch.action === 'running') return [now, zh ? '退出游戏后才能更改' : 'Quit the game to change it'];
  if (!on) return [now, zh ? '启动游戏时不会载入' : 'It will not load'];
  if (launch.waitsForPlugin && item.viaPlugin()) return [now, needsPlugin(launch.blocker, zh).replace(/^[a-z]/, (letter) => letter.toUpperCase())];
  if (item.paused) return [now, pausedState(zh, launch.pausedUntil)];
  if (item.needsNewerPlugin) return [now, zh ? '更新星枢插件后生效' : 'Takes effect once the plugin is updated'];
  if (item.adaptation) return [now, zh ? '需重新适配，目前可能不会生效' : 'Needs re-adapting, so it may not work now'];
  if (item.needsCore && launch.disk?.state === 'installable') return [now, zh ? '启动游戏时会自动安装星枢插件' : 'Launching the game installs the plugin'];
  return [now, zh ? '下次启动游戏时生效' : 'From the next launch'];
}

/** 名字按意思断行，不把一个词拆开。 */
export function ModName({ item }: { item: ModItem }) {
  return (
    <>
      {nameParts(item).map((part, index) => (
        <Fragment key={part}>
          {index > 0 && <wbr />}
          {part}
        </Fragment>
      ))}
    </>
  );
}

export function ModSwitch({ item, onFlip, tabIndex }: { item: ModItem; onFlip: (item: ModItem) => void; tabIndex?: number }) {
  const { ready } = useMods();
  const { held } = useModsHold();
  const off = held || !item.canSwitch;
  return (
    <button
      type="button"
      role="switch"
      className="xs-switch"
      aria-checked={item.enabled}
      aria-label={item.name}
      // 不用 disabled：那样键盘焦点会丢，开关一个一个切的时候整张清单还会一起变灰。
      aria-disabled={off || undefined}
      data-unknown={!ready || undefined}
      tabIndex={tabIndex}
      onClick={() => {
        if (!off) onFlip(item);
      }}
    >
      <span className="xs-switch-track" />
    </button>
  );
}

/**
 * 安装和更新的按钮。进度画在按钮自己身上：宽度不变，字换成“安装中”，底边一条线跟着走。
 * 哪一个在装，看哪一个按钮就知道，不用去别处找进度条。
 */
export function WorkButton({
  item,
  words,
  className = 'xs-btn--outline',
  tabIndex,
  onWork,
}: {
  item: ModItem;
  /** 平时的字和正在做时的字。 */
  words: [string, string];
  className?: string;
  tabIndex?: number;
  onWork?: (item: ModItem) => void;
}) {
  const mods = useMods();
  const working = mods.pendingKey === item.key && !mods.switching && !mods.applying;
  const labels = item.needsVersionChoice ? [mods.zh ? '选版本' : 'Choose', words[1]] : words;
  // 游戏开着时后端不让动模组文件，先不给点；原因写在右边的卡片里。正在启动时也一样，一会儿就好，不另外说。
  const launch = useLaunch();
  const running = launch.busy || launch.action === 'running';
  const off = working || running || Boolean(mods.pendingKey) || !(item.hasUpdate || item.canInstall);
  return (
    <button
      type="button"
      className={`xs-btn xs-work ${className}`}
      aria-disabled={off || undefined}
      aria-busy={working || undefined}
      tabIndex={tabIndex}
      onClick={() => {
        if (off) return;
        onWork?.(item);
        void mods.install(item);
      }}
    >
      <Swap words={labels} now={labels[working ? 1 : 0]} />
      {working && <WorkBar percent={mods.progress?.percent ?? 0} />}
    </button>
  );
}

/** 贴在按钮底边的进度。 */
export function WorkBar({ percent }: { percent: number }) {
  return (
    <span className="xs-work-bar" aria-hidden="true">
      <i style={{ transform: `scaleX(${Math.max(0.03, Math.min(1, percent / 100))})` }} />
    </span>
  );
}

/** 文字里搜到的那几个字，浅黄底标出来。 */
export function Found({ text, needle }: { text: string; needle: string }) {
  if (!needle) return <>{text}</>;
  const lower = text.toLowerCase();
  const parts: ReactNode[] = [];
  let from = 0;
  for (let at = lower.indexOf(needle); at >= 0; at = lower.indexOf(needle, from)) {
    if (at > from) parts.push(text.slice(from, at));
    parts.push(<mark key={at}>{text.slice(at, at + needle.length)}</mark>);
    from = at + needle.length;
  }
  parts.push(text.slice(from));
  return <>{parts}</>;
}

/** 说明太长时，只取搜到的那几个字前后的一段。 */
export function around(text: string, needle: string): string {
  const at = text.toLowerCase().indexOf(needle);
  if (at < 14) return text;
  // 尽量从一句话的开头取。
  const start = Math.max(text.lastIndexOf('，', at), text.lastIndexOf('。', at), text.lastIndexOf('、', at), at - 14) + 1;
  return `…${text.slice(start)}`;
}

interface RowProps {
  item: ModItem;
  picked: boolean;
  /** 整张清单只占一个 Tab 位，现在轮到这一行。 */
  stop: boolean;
  onPick: (item: ModItem, clicks: number) => void;
  onStop: (key: string) => void;
}

function PickButton({ item, picked, stop, onPick, onStop, title, children }: RowProps & { title?: string; children: ReactNode }) {
  const { zh } = useMods();
  return (
    <button
      type="button"
      className="xs-mrow-pick"
      data-mod={item.key}
      aria-pressed={picked}
      tabIndex={stop ? 0 : -1}
      title={picked && item.workshopId ? (zh ? '再次点击，查看完整介绍' : 'Click again for the full page') : title}
      onFocus={() => onStop(item.key)}
      onClick={(event) => onPick(item, event.detail)}
    >
      {children}
    </button>
  );
}

/** 官方模组的一行：图形、名字、开关。窗口很大时名字下面多一句它做什么。 */
export function ModRow({ needle = '', line, onFlip, ...row }: RowProps & { needle?: string; line?: string; onFlip: (item: ModItem) => void }) {
  const { zh } = useMods();
  const { item, picked, stop } = row;
  const brief = shortBrief(item, zh);
  return (
    <li className="xs-mrow" data-on={item.enabled || undefined} data-picked={picked || undefined}>
      <PickButton {...row} title={brief}>
        <span className="xs-mrow-art" aria-hidden="true">
          <ModGlyph id={item.id} name={item.name} />
          {(item.hasUpdate || item.adaptation || item.paused) && <span className="xs-preset-mark" />}
        </span>
        <span className="xs-mrow-text">
          <span className="xs-mrow-name">
            <Found text={item.name} needle={needle} />
          </span>
          <span className="xs-mrow-line">
            <Found text={line ?? brief} needle={needle} />
          </span>
        </span>
      </PickButton>
      <ModSwitch item={item} onFlip={onFlip} tabIndex={stop ? 0 : -1} />
    </li>
  );
}

/** 从工坊安装的、从文件导入的：名字长，也没有自己的图形，所以一行高一些，两列排。 */
export function CommunityRow({ needle = '', line, onFlip, ...row }: RowProps & { needle?: string; line?: string; onFlip: (item: ModItem) => void }) {
  const { zh } = useMods();
  const { item, picked, stop } = row;
  const alert = item.adaptation
    ? zh ? `需重新适配：${item.adaptation}` : `Needs re-adapting: ${item.adaptation}`
    : item.needsVersionChoice
      ? zh ? '请先选择要安装的版本' : 'Choose a version before installing'
      : item.hasUpdate
      ? zh ? `有新版本 ${item.version}，当前 ${item.installedVersion ?? '旧版'}` : `${item.version} is out, you have ${item.installedVersion ?? 'an older one'}`
      : '';
  return (
    <li className="xs-mrow xs-mrow--tall" data-on={item.enabled || undefined} data-picked={picked || undefined}>
      <PickButton {...row} title={item.name}>
        <span className="xs-mrow-art" aria-hidden="true">
          <ModGlyph id={item.id} name={item.name} />
        </span>
        <span className="xs-mrow-text">
          <span className="xs-mrow-name">
            <span>
              <Found text={item.name} needle={needle} />
            </span>
            {item.containsCode && <span className="xs-tag">{zh ? '含代码' : 'Has code'}</span>}
          </span>
          <span className="xs-mrow-line" data-alert={Boolean(alert) || undefined}>
            {alert ? (
              <>
                <span className="xs-preset-mark" aria-hidden="true" />
                {alert}
              </>
            ) : (
              <Found text={line ?? item.brief} needle={needle} />
            )}
          </span>
        </span>
      </PickButton>
      {item.hasUpdate && (
        <WorkButton item={item} words={zh ? ['更新', '更新中'] : ['Update', 'Updating']} className="xs-btn--outline xs-btn--sm" tabIndex={stop ? 0 : -1} />
      )}
      <ModSwitch item={item} onFlip={onFlip} tabIndex={stop ? 0 : -1} />
    </li>
  );
}

/** 工坊里还没安装的：名字和作者，后面几样对齐成列，方便上下比。 */
export function WorkshopRow({ needle = '', line, onWork, ...row }: RowProps & { needle?: string; line?: string; onWork: (item: ModItem) => void }) {
  const { zh } = useMods();
  const { item, picked, stop } = row;
  return (
    <li className="xs-mrow xs-mrow--shop" data-on data-picked={picked || undefined}>
      <PickButton {...row} title={item.name}>
        <span className="xs-mrow-art" aria-hidden="true">
          <ModGlyph id={item.id} name={item.name} />
        </span>
        <span className="xs-mrow-text">
          <span className="xs-mrow-name">
            <span>
              <Found text={item.name} needle={needle} />
            </span>
            {item.containsCode && <span className="xs-tag">{zh ? '含代码' : 'Has code'}</span>}
          </span>
          <span className="xs-mrow-line">
            <Found text={line ?? item.author} needle={needle} />
          </span>
        </span>
        <span className="xs-mrow-fact">{categoryName(item.category, zh, item.categoryLabel)}</span>
        <span className="xs-mrow-fact is-number">{item.sizeBytes ? formatModBytes(item.sizeBytes) : ''}</span>
        <span className="xs-mrow-fact is-number">
          {item.downloads ? (zh ? `下载 ${item.downloads.toLocaleString('zh-CN')} 次` : counted(item.downloads, 'download')) : ''}
        </span>
      </PickButton>
      {item.mine ? (
        <span className="xs-mrow-done">{item.localState?.phase === 'downloaded' ? (zh ? '已下载' : 'Downloaded') : zh ? '已安装' : 'Installed'}</span>
      ) : item.cannot === 'channel' ? (
        <span className="xs-mrow-done">{zh ? '不支持此渠道' : 'Other editions'}</span>
      ) : item.cannot ? (
        <Link className="xs-btn xs-btn--outline" tabIndex={stop ? 0 : -1} to={`/mod/${encodeURIComponent(item.workshopId ?? item.id)}`}>
          {zh ? '查看介绍' : 'Details'}
        </Link>
      ) : (
        <WorkButton item={item} words={zh ? ['安装', '安装中'] : ['Install', 'Installing']} tabIndex={stop ? 0 : -1} onWork={onWork} />
      )}
    </li>
  );
}

// -- 键盘 ---------------------------------------------------------------------

/**
 * 按坐标找旁边的那一行：上下在同一栏里走，左右换栏。
 * 分几栏由窗口大小决定，所以不按序号算，直接看它们现在画在哪。
 */
function neighbour(from: HTMLElement, all: HTMLElement[], key: string): HTMLElement | undefined {
  const middle = (element: HTMLElement) => {
    const box = element.getBoundingClientRect();
    return [box.left + box.width / 2, box.top + box.height / 2];
  };
  const [x, y] = middle(from);
  let best: HTMLElement | undefined;
  let least = Infinity;
  for (const element of all) {
    if (element === from) continue;
    const [ex, ey] = middle(element);
    const [ahead, aside] = { ArrowUp: [y - ey, ex - x], ArrowDown: [ey - y, ex - x], ArrowLeft: [x - ex, ey - y], ArrowRight: [ex - x, ey - y] }[key] ?? [0, 0];
    if (ahead < 8) continue;
    const far = ahead + Math.abs(aside) * 3;
    if (far < least) [best, least] = [element, far];
  }
  return best;
}

/**
 * 清单里的方向键、Home、End；onSpace 有的话，空格直接启用或停用。
 * 焦点在一行里的开关、“安装”、“回放”上时，方向键也从这一行走；空格归它们自己。
 */
export function rowKeys(box: RefObject<HTMLElement | null>, onMove: (key: string) => void, onSpace?: (key: string) => void) {
  return (event: KeyboardEvent) => {
    const at = event.target as HTMLElement;
    const all = [...(box.current?.querySelectorAll<HTMLElement>('[data-mod]') ?? [])];
    const row = at.dataset.mod ? at : all.find((entry) => entry.closest('li')?.contains(at));
    if (!row || event.ctrlKey || event.altKey || event.metaKey) return;
    if (event.key === ' ' && onSpace && row === at) {
      event.preventDefault();
      if (!event.repeat) onSpace(at.dataset.mod ?? '');
      return;
    }
    const next = event.key === 'Home' ? all[0] : event.key === 'End' ? all[all.length - 1] : event.key.startsWith('Arrow') ? neighbour(row, all, event.key) : undefined;
    if (!next && !/^(Home|End|Arrow)/.test(event.key)) return;
    event.preventDefault();
    if (!next) return;
    next.focus();
    onMove(next.dataset.mod ?? '');
  };
}

/** 事情持续了一会儿才算数。切一个开关只要几十毫秒，进度条一闪而过比不出现更乱。 */
export function useLasting(on: boolean, ms = 500): boolean {
  const [late, setLate] = useState(false);
  useEffect(() => {
    if (!on) {
      setLate(false);
      return undefined;
    }
    const timer = window.setTimeout(() => setLate(true), ms);
    return () => window.clearTimeout(timer);
  }, [on, ms]);
  return on && late;
}

/** 窗口够宽，右边放得下说明卡。 */
export function useWide(): boolean {
  const query = '(min-width: 1240px)';
  const [wide, setWide] = useState(() => window.matchMedia(query).matches);
  useEffect(() => {
    const media = window.matchMedia(query);
    const follow = () => setWide(media.matches);
    follow();
    media.addEventListener('change', follow);
    return () => media.removeEventListener('change', follow);
  }, []);
  return wide;
}
