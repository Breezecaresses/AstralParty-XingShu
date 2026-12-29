import { useLayoutEffect, useRef, useState, type RefObject } from 'react';
import { Minus, X } from 'lucide-react';
import { useTranslation } from '../../../i18n';
import type { ModSubGroup } from '../../../pages/launcher/launcherModMeta';
import { formatWorkshopChannelName } from '../../../shared/workshopClient';
import { useScheme } from '../../scheme';
import { XsMark } from '../BrandMark';
import { Choice, Sentences } from '../controls';
import { counted } from '../counted';
import { Mark, ModGlyph } from '../Glyph';
import { modGroups, shortBrief } from '../modCopy';
import { Found, rowKeys } from '../ModRows';
import { notForNow, pausedNote, pausedState } from '../pluginIssue';
import { SearchBox } from '../SearchBox';
import { ARTWORK, usePanel, type Feature, type Panel } from './usePanel';
import '../../tokens.css';
import '../../base.css';
import '../launcher.css';
import '../mods.css';
import './ball.css';

type Group = 'all' | ModSubGroup;

/** 五个分类要在一行里放下，各取两个字；清单里的小标题写全名。 */
const GROUPS: Array<[Group, zh: string, en: string]> = [
  ['all', '全部', 'All'],
  ['info', '信息', 'Info'],
  ['combat', '推演', 'Combat'],
  ['utility', '互动', 'Social'],
  ['media', '画面', 'View'],
];

const itemId = (feature: Feature) => `xingshu.launcher.${feature.id}`;
const briefOf = (feature: Feature, zh: boolean) => shortBrief({ id: itemId(feature), brief: feature.description }, zh);
const editionName = (platform: string, zh: boolean) => (platform === 'STEAM' ? 'Steam' : formatWorkshopChannelName(platform, zh));

/**
 * 悬浮球：始终在最前面的小窗口。收起是一个小方块，点开是功能开关的清单。
 * 看了什么、搜了什么记在这一层，收起再展开还在。
 */
export function BallWindow() {
  const zh = useTranslation().locale === 'zh-CN';
  /** 这是单独的窗口，没有顶栏替它写。读屏软件照这个选发音，样式里的 :lang(en) 也照它。 */
  const lang = zh ? 'zh-CN' : 'en';
  const { scheme } = useScheme();
  const panel = usePanel(zh);
  const [group, setGroup] = useState<Group>('all');
  const [query, setQuery] = useState('');
  const [openId, setOpenId] = useState('');
  /** 进说明之前清单滚到了哪里、点的是哪一行，返回时接着看。 */
  const left = useRef({ id: '', top: 0 });

  if (!panel.expanded) {
    return (
      <div className="xs-root xs-ball-stage" lang={lang} data-xs-scheme={scheme}>
        <Ball panel={panel} zh={zh} />
      </div>
    );
  }

  const { snapshot, unread } = panel;
  const open = snapshot?.gameRoot ? panel.features.find((feature) => feature.id === openId) : undefined;

  return (
    <div
      className="xs-root xs-ball-panel"
      lang={lang}
      data-xs-scheme={scheme}
      onPointerEnter={panel.glance}
      onKeyDown={(event) => {
        if (event.key !== 'Escape' || event.nativeEvent.isComposing) return;
        if (open) setOpenId('');
        else void panel.resize(false);
      }}
    >
      <Head panel={panel} zh={zh} />
      {open ? (
        <One panel={panel} feature={open} zh={zh} onBack={() => setOpenId('')} />
      ) : !snapshot && unread ? (
        <Blank
          title={zh ? '未能读取功能状态。' : 'Feature states could not be read.'}
          text={unread}
          action={zh ? '重试' : 'Try again'}
          onAct={() => void panel.reload()}
        />
      ) : snapshot && !snapshot.gameRoot ? (
        <Blank
          title={zh ? '还没选择游戏位置。' : 'No game location chosen yet.'}
          text={zh ? '在启动器中选择后，可以在这里启用或停用功能。' : 'Choose it in the launcher, then turn features on or off here.'}
          action={zh ? '打开启动器' : 'Open the launcher'}
          onAct={() => void panel.openLauncher()}
        />
      ) : (
        <List
          panel={panel}
          zh={zh}
          group={group}
          query={query}
          left={left}
          onGroup={setGroup}
          onQuery={(next) => {
            setQuery(next);
            // 搜的是全部功能，不只是现在这一类。
            if (next) setGroup('all');
          }}
          onOpen={setOpenId}
        />
      )}
      <Said panel={panel} zh={zh} />
    </div>
  );
}

/** 收起的样子。点一下展开，按住可以拖到别处。 */
function Ball({ panel, zh }: { panel: Panel; zh: boolean }) {
  const from = useRef<{ x: number; y: number } | null>(null);
  const dragged = useRef(false);
  const on = panel.features.filter((feature) => panel.stateOf(feature.id) === 'enabled');
  const count = on.length;
  const paused = on.filter((feature) => panel.isPaused(feature.id)).length;
  const now = zh
    ? `已启用 ${count} 个功能${paused ? `，其中 ${paused} 个${notForNow(true)}` : ''}`
    : `${counted(count, 'feature')} on${paused ? `, ${paused} ${notForNow(false)}` : ''}`;
  return (
    <button
      type="button"
      className="xs-ball-square"
      aria-label={zh ? `展开悬浮球，${now}` : `Open the ball, ${now}`}
      title={panel.problem || (zh ? `${now}。点击展开，按住可拖动。` : `${now}. Click to open, hold to drag.`)}
      onPointerDown={(event) => {
        if (event.button !== 0) return;
        dragged.current = false;
        from.current = { x: event.screenX, y: event.screenY };
      }}
      onPointerMove={(event) => {
        if (!from.current || Math.hypot(event.screenX - from.current.x, event.screenY - from.current.y) <= 5) return;
        dragged.current = true;
        from.current = null;
        panel.drag();
      }}
      onPointerUp={() => {
        from.current = null;
      }}
      onPointerCancel={() => {
        from.current = null;
        dragged.current = false;
      }}
      onClick={() => {
        // 刚拖完松手也会算一次点击。
        if (dragged.current) dragged.current = false;
        else void panel.resize(true);
      }}
    >
      <XsMark size={40} className="xs-ball-logo" />
      {count > 0 && <span className="xs-ball-count">{count}</span>}
    </button>
  );
}

function Head({ panel, zh }: { panel: Panel; zh: boolean }) {
  const { snapshot } = panel;
  const root = snapshot?.gameRoot;
  return (
    <header className="xs-ball-head">
      <div className="xs-ball-grip" data-tauri-drag-region title={root ? (zh ? `游戏位置：${root}` : `Game folder: ${root}`) : undefined}>
        <XsMark size={26} />
        <strong>{zh ? '星枢' : 'XingShu'}</strong>
        {root && snapshot.gamePlatform && <span className="xs-ball-edition">{editionName(snapshot.gamePlatform, zh)}</span>}
      </div>
      {root && (
        <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" title={zh ? undefined : 'Open the launcher'} onClick={() => void panel.openLauncher()}>
          {zh ? '打开启动器' : 'Launcher'}
        </button>
      )}
      <div className="xs-window-controls">
        <button type="button" aria-label={zh ? '收起' : 'Collapse'} title={zh ? '收起' : 'Collapse'} onClick={() => void panel.resize(false)}>
          <Minus size={15} aria-hidden="true" />
        </button>
        <button type="button" className="is-close" aria-label={zh ? '关闭悬浮球' : 'Close the ball'} title={zh ? '关闭悬浮球' : 'Close the ball'} onClick={() => void panel.close()}>
          <X size={16} aria-hidden="true" />
        </button>
      </div>
    </header>
  );
}

/** 没有清单可看的时候：一句话、为什么、下一步。 */
function Blank({ title, text, action, onAct }: { title: string; text: string; action: string; onAct: () => void }) {
  return (
    <div className="xs-ball-blank">
      <h1>{title}</h1>
      <p>{text}</p>
      <button type="button" className="xs-btn xs-btn--primary" onClick={onAct}>
        {action}
      </button>
    </div>
  );
}

/** 没做成的事说在最下面，不推动清单。 */
function Said({ panel, zh }: { panel: Panel; zh: boolean }) {
  const { problem, unread, snapshot } = panel;
  const text = problem || (snapshot && unread ? (zh ? `未能重新读取功能状态。${unread}` : `Could not refresh. ${unread}`) : '');
  return (
    <div className="xs-ball-said" aria-live="polite">
      {text && (
        <div className="xs-mm-say">
          <p className="xs-note">
            <span>{text}</span>
            <button type="button" className="xs-link" onClick={() => (problem ? panel.dismiss() : void panel.reload())}>
              {problem ? (zh ? '知道了' : 'Dismiss') : zh ? '重试' : 'Try again'}
            </button>
          </p>
        </div>
      )}
    </div>
  );
}

function Switch({ panel, feature, zh, tabIndex }: { panel: Panel; feature: Feature; zh: boolean; tabIndex?: number }) {
  return (
    <button
      type="button"
      role="switch"
      className="xs-switch"
      aria-checked={panel.stateOf(feature.id) === 'enabled'}
      aria-label={feature.name}
      // 不用 disabled：那样键盘焦点会丢。
      aria-disabled={panel.held || undefined}
      data-unknown={!panel.snapshot || undefined}
      title={panel.held ? lockedText(zh) : undefined}
      tabIndex={tabIndex}
      onClick={() => panel.flip(feature)}
    >
      <span className="xs-switch-track" />
    </button>
  );
}

const lockedText = (zh: boolean) => (zh ? '游戏正在运行，退出游戏后才能更改。' : 'The game is running. Quit it to make changes.');

function List({
  panel,
  zh,
  group,
  query,
  left,
  onGroup,
  onQuery,
  onOpen,
}: {
  panel: Panel;
  zh: boolean;
  group: Group;
  query: string;
  left: RefObject<{ id: string; top: number }>;
  onGroup: (next: Group) => void;
  onQuery: (next: string) => void;
  onOpen: (id: string) => void;
}) {
  const { snapshot, features } = panel;
  const box = useRef<HTMLDivElement>(null);
  /** 整张清单只占一个 Tab 位，键盘停在哪一行。 */
  const [stop, setStop] = useState('');

  useLayoutEffect(() => {
    const { id, top } = left.current;
    if (!id || !box.current) return;
    box.current.scrollTop = top;
    box.current.querySelector<HTMLElement>(`[data-mod="${CSS.escape(id)}"]`)?.focus({ preventScroll: true });
    left.current.id = '';
  }, [left]);

  const isOn = (feature: Feature) => panel.stateOf(feature.id) === 'enabled';
  const needle = query.trim().toLowerCase();
  // 和模组页的搜索一样分两段：名字对上的在前，只在说明里提到的在后。
  const named = (feature: Feature) => feature.name.toLowerCase().includes(needle) || feature.id === needle;
  const mentioned = (feature: Feature) => !named(feature) && `${briefOf(feature, zh)} ${feature.description}`.toLowerCase().includes(needle);
  const parts: Array<[string, Feature[]]> = needle
    ? [
        [zh ? `名字包含“${query.trim()}”` : `Name contains “${query.trim()}”`, features.filter(named)],
        [zh ? '说明中提到' : 'Mentioned in the description', features.filter(mentioned)],
      ]
    : modGroups(zh)
        .filter((entry) => group === 'all' || entry.id === group)
        .map((entry) => [entry.label, features.filter((feature) => feature.group === entry.id)]);
  const sections = parts.filter(([, items]) => items.length > 0);
  const shown = sections.flatMap(([, items]) => items);
  const at = shown.some((feature) => feature.id === stop) ? stop : shown[0]?.id;
  const count = features.filter(isOn).length;
  const paused = features.filter((feature) => isOn(feature) && panel.isPaused(feature.id)).map((feature) => feature.name);
  // 多了就只说几个：清单里每一个都有标记。
  const which = paused.length > 3 ? (zh ? ` ${paused.length} 个功能` : `${paused.length} features`) : paused.join(zh ? '、' : ', ');
  /**
   * 游戏里一个都没有：从来没启用过，或者在模组页停用了全部（文件会一起删掉）。
   * 官方模组第一次启用时才下载，没有单独的“安装”，所以界面上只说“启用”。“原版立绘”不用下载，不算在内。
   */
  const none = snapshot && features.every((feature) => (feature.id === ARTWORK ? !isOn(feature) : panel.stateOf(feature.id) === 'not_installed'));
  const first = none ? features[0] : undefined;

  const title = !snapshot
    ? zh ? '正在读取功能状态…' : 'Reading feature states…'
    : count === 0
      ? zh ? '还没启用功能。' : 'No features are on.'
      : zh ? `已启用 ${count} 个功能。` : `${counted(count, 'feature is', 'features are')} on.`;

  return (
    <>
      <div className="xs-ball-top">
        <h1 data-tauri-drag-region>{title}</h1>
        <SearchBox
          value={query}
          label={zh ? '搜索功能' : 'Search features'}
          hint={zh ? '搜索' : 'Search'}
          onChange={onQuery}
          onInto={() => box.current?.querySelector<HTMLElement>('[data-mod]')?.focus()}
        />
      </div>

      {first ? (
        <div className="xs-ball-start">
          <p>{zh ? '在启动器中启用一次后，可以在这里启用或停用。' : 'Enable one in the launcher first, then turn it on or off here.'}</p>
          <button type="button" className="xs-btn xs-btn--primary" onClick={() => void panel.manage(first.id)}>
            {zh ? '前往启动器启用' : 'Enable in the launcher'}
          </button>
        </div>
      ) : (
        <p className="xs-ball-note" data-held={panel.held || undefined}>
          {panel.held && <span className="xs-preset-mark" aria-hidden="true" />}
          {panel.held
            ? lockedText(zh)
            : zh ? '更改后下次启动游戏时生效，游戏运行时不能更改。' : 'From the next launch. Locked while the game runs.'}
        </p>
      )}

      {paused.length > 0 && <p className="xs-note xs-ball-core"><Sentences texts={[pausedNote(zh, panel.pausedUntil, which)]} zh={zh} /></p>}
      {snapshot && !snapshot.ready && !first && !paused.length && (
        <p className="xs-note xs-ball-core">
          {zh ? '星枢插件未安装或不是最新版本，部分功能可能不会生效。' : 'The XingShu plugin is missing or out of date, so some features may not work.'}
        </p>
      )}

      <Choice
        label={zh ? '按类别查看' : 'Filter by category'}
        value={group}
        options={GROUPS.map(([id, nameZh, nameEn]) => [id, zh ? nameZh : nameEn])}
        onChange={(next) => {
          onGroup(next);
          onQuery('');
          box.current?.scrollTo(0, 0);
        }}
      />

      <div
        ref={box}
        className="xs-mm-lists xs-ball-lists"
        onKeyDown={rowKeys(box, setStop, (id) => {
          const feature = features.find((entry) => entry.id === id);
          if (feature) panel.flip(feature);
        })}
      >
        {shown.length === 0 && <p className="xs-mm-empty">{zh ? `没有匹配“${query.trim()}”的功能。` : `Nothing matches “${query.trim()}”.`}</p>}
        <div className="xs-mm-cols" data-one={Boolean(needle) || group !== 'all' || undefined}>
          {sections.map(([label, items]) => (
            <section key={label} className="xs-mm-group">
              <h2>
                {label}
                <span>{needle || !snapshot ? items.length : `${items.filter(isOn).length} / ${items.length}`}</span>
              </h2>
              <ul>
                {items.map((feature) => (
                  <li key={feature.id} className="xs-mrow" data-on={isOn(feature) || undefined}>
                    <button
                      type="button"
                      className="xs-mrow-pick"
                      data-mod={feature.id}
                      tabIndex={feature.id === at ? 0 : -1}
                      title={panel.isPaused(feature.id) ? `${briefOf(feature, zh)}\n${pausedNote(zh, panel.pausedUntil, feature.name)}` : briefOf(feature, zh)}
                      onFocus={() => setStop(feature.id)}
                      onClick={() => {
                        left.current = { id: feature.id, top: box.current?.scrollTop ?? 0 };
                        onOpen(feature.id);
                      }}
                    >
                      <span className="xs-mrow-art" aria-hidden="true">
                        <ModGlyph id={itemId(feature)} name={feature.name} />
                        {panel.isPaused(feature.id) && <span className="xs-preset-mark" />}
                      </span>
                      <span className="xs-mrow-text">
                        <span className="xs-mrow-name">
                          <Found text={feature.name} needle={needle} />
                        </span>
                      </span>
                    </button>
                    {snapshot && panel.stateOf(feature.id) === 'not_installed' ? (
                      <button
                        type="button"
                        className="xs-ball-get"
                        aria-label={zh ? `前往启动器启用“${feature.name}”` : `Enable ${feature.name} in the launcher`}
                        title={zh ? '前往启动器启用' : 'Enable in the launcher'}
                        tabIndex={feature.id === at ? 0 : -1}
                        onClick={() => void panel.manage(feature.id)}
                      >
                        {/* 英文写 Enable 就太宽了，八个字的名字会被截短。 */}
                        {zh ? '启用' : 'Use'}
                        <Mark name="go" />
                      </button>
                    ) : (
                      <Switch panel={panel} feature={feature} zh={zh} tabIndex={feature.id === at ? 0 : -1} />
                    )}
                  </li>
                ))}
              </ul>
            </section>
          ))}
        </div>
      </div>
    </>
  );
}

/** 一个功能的说明，和模组页右边那张卡是同一个样子。 */
function One({ panel, feature, zh, onBack }: { panel: Panel; feature: Feature; zh: boolean; onBack: () => void }) {
  const back = useRef<HTMLButtonElement>(null);
  useLayoutEffect(() => back.current?.focus({ preventScroll: true }), []);
  const state = panel.stateOf(feature.id);
  const brief = briefOf(feature, zh);
  const label = modGroups(zh).find((entry) => entry.id === feature.group)?.label;
  const plugin = !panel.snapshot?.ready && feature.id !== ARTWORK;
  const paused = panel.isPaused(feature.id);
  const [now, then] =
    state === 'not_installed'
      ? zh ? ['尚未启用', '在启动器中启用一次后，可以在这里启用或停用'] : ['Not enabled yet', 'Enable it in the launcher once, then switch it here']
      : [
          state === 'enabled' ? (zh ? '已启用' : 'On') : zh ? '已停用' : 'Off',
          panel.held
            ? zh ? '退出游戏后才能更改' : 'Quit the game to change it'
            : state === 'disabled'
              ? zh ? '启动游戏时不会载入' : 'It will not load'
              : paused
              ? pausedState(zh, panel.pausedUntil)
              : plugin
                ? zh ? '星枢插件未安装或不是最新版本，可能不会生效' : 'The plugin is missing or out of date, so it may not work'
                : zh ? '下次启动游戏时生效' : 'From the next launch',
        ];
  return (
    <div className="xs-ball-one">
      <button ref={back} type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={onBack}>
        <Mark name="back" />
        {zh ? '返回全部功能' : 'All features'}
      </button>
      <article className="xs-card xs-mcard" data-mine>
        <header className="xs-mcard-head">
          <ModGlyph id={itemId(feature)} name={feature.name} />
          <div>
            <h2>{feature.name}</h2>
            <p className="xs-mcard-facts">{label}</p>
          </div>
        </header>
        <div className="xs-mcard-now">
          <div>
            <strong>{now}</strong>
            <span>{then}</span>
          </div>
          {state !== 'not_installed' && <Switch panel={panel} feature={feature} zh={zh} />}
        </div>
        <div className="xs-mcard-text">
          {/* 上面的标题就是模组名，这里不再写一遍。 */}
          {paused && <p className="xs-mcard-alert"><Sentences texts={[pausedNote(zh, panel.pausedUntil)]} zh={zh} /></p>}
          {!feature.description.startsWith(brief) && <p className="xs-mcard-short">{brief}</p>}
          <p className="xs-mcard-full">{feature.description}</p>
        </div>
        <div className="xs-mcard-foot">
          <button type="button" className={`xs-btn ${state === 'not_installed' ? 'xs-btn--primary' : 'xs-btn--outline'}`} onClick={() => void panel.manage(feature.id)}>
            {state === 'not_installed' ? (zh ? '前往启动器启用' : 'Enable in the launcher') : zh ? '在启动器中查看' : 'See it in the launcher'}
          </button>
        </div>
      </article>
    </div>
  );
}
