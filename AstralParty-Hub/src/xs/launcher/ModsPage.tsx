import { useEffect, useLayoutEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { Navigate, useLocation, useNavigate, useSearchParams } from 'react-router-dom';
import { normalizeModuleSlug } from '../../pages/launcher/launcherModMeta';
import { usePendingDroppedModPaths } from '../../shared/modDropBridge';
import { useLaunch } from './launchController';
import { Swap } from './controls';
import { counted } from './counted';
import { useLaunchNotes } from './launchNotes';
import { useMenu } from './menu';
import { Foot, NoteStrip, useNoticeScope } from './ModActions';
import { categoriesOf, inCategory, modGroups, shortBrief } from './modCopy';
import { ModBar, ModCard } from './ModDetail';
import { pluginNews, PresetStrip, PresetsView, someNames } from './ModPresets';
import { around, CommunityRow, ModRow, rowKeys, useModsHold, useWide, WorkBar, WorkshopRow } from './ModRows';
import { useMods, versionChoicePrompt, type ModItem } from './modsController';
import { adaptText, noOriginal, readaptWords } from './pluginIssue';
import { SearchBox } from './SearchBox';
import { useCameBack } from './trail';
import { readWebOpen, type WebOpenState } from './webOpen';
import './mods.css';

/**
 * 模组页（第二版）。一个地址，三个样子：
 *
 * - 我的模组：官方模组按分类排成四栏，一屏看全；社区和导入的名字长，在下面两个一行。
 *   每个模组的位置是固定的，启用、停用都不会让它换地方。
 * - 工坊（?view=workshop）：还没安装的，一行一个，右端是“安装”。
 * - 模组方案（?view=presets）：见 ModPresets。
 *
 * 点名字是选中它，右边出说明；选中的再点一下，进它的完整介绍页，所以双击也能进。右端的开关和按钮当场生效。
 * 正在做什么、做完了怎样，写在清单最下面浮着的一条里，不插进清单上方：插进去清单会往下移，接着点就点到别的模组上。
 */

type View = 'mine' | 'workshop';

/** 从介绍页回来时，还是刚才的搜索、分类和选中的那个模组。只在这次打开期间记着。 */
const remembered: Record<View, { key: string; filter: string; query: string }> = {
  mine: { key: '', filter: 'all', query: '' },
  workshop: { key: '', filter: 'all', query: '' },
};

export function ModsPage() {
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const [droppedPaths] = usePendingDroppedModPaths();
  const view = params.get('view');

  // 把文件拖进窗口、或者旧地址带着“检测本地包”过来时，转到导入页。
  useEffect(() => {
    const section = params.get('section');
    if (droppedPaths.length || section === 'inspect' || section === 'local') navigate('/extensions/import', { replace: true });
  }, [droppedPaths, params, navigate]);

  // 从网页唤起、点名要看某个模组：转到它的介绍页。
  // state 要一直是同一个对象：每次重绘都换一个新的，Navigate 就会在介绍页载入完之前反复跳。
  const webOpen = useMemo(() => readWebOpen(params), [params]);
  const webState = useMemo<WebOpenState | undefined>(() => (webOpen ? { xsFromWeb: { version: webOpen.version } } : undefined), [webOpen]);
  if (webOpen) return <Navigate replace to={`/mod/${encodeURIComponent(webOpen.modRef)}`} state={webState} />;

  if (view === 'presets') return <PresetsView />;
  return view === 'workshop' ? <Workshop /> : <MyMods />;
}

// -- 两张清单共用 --------------------------------------------------------------

/** 搜了什么、选中了谁、键盘停在哪一行。 */
function useList(view: View) {
  const navigate = useNavigate();
  const wide = useWide();
  const cameBack = useCameBack();
  const box = useRef<HTMLDivElement>(null);
  const input = useRef<HTMLInputElement>(null);
  const [query, setQuery] = useState(remembered[view].query);
  // 窄窗口里选中了才有底部那一条。直接来到这一页时先不选，免得一进来就盖住一行。
  const [key, setKey] = useState(() => (wide || cameBack ? remembered[view].key : ''));
  const [stop, setStop] = useState(remembered[view].key);
  useNoticeScope();

  useEffect(() => {
    remembered[view] = { ...remembered[view], key, query };
  }, [key, query, view]);

  const row = (target: string) => box.current?.querySelector<HTMLElement>(`[data-mod="${CSS.escape(target)}"]`);

  // 从介绍页返回时，键盘焦点也回到刚才那一行，接着往下走。
  useEffect(() => {
    if (cameBack && remembered[view].key) row(remembered[view].key)?.focus({ preventScroll: true });
    // 只在进来的那一下做。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  // 按 Ctrl+F 或 / 直接到搜索框。
  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      const plain = !event.ctrlKey && !event.metaKey && !event.altKey;
      const find = (event.ctrlKey || event.metaKey) && !event.altKey && event.key.toLowerCase() === 'f';
      const typing = (event.target as HTMLElement | null)?.closest?.('input, textarea, select, [contenteditable="true"]');
      if (!find && !(plain && event.key === '/' && !typing)) return;
      if (document.querySelector('.xs-dialog-backdrop')) return;
      event.preventDefault();
      input.current?.focus();
      input.current?.select();
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, []);

  const select = (target: string) => {
    setKey(target);
    setStop(target);
  };

  const open = (item: ModItem, clicks: number) => {
    if (!item.workshopId) return;
    // 在已经选中的那行上双击：第一下就进了介绍页，第二下会落在新页面上，可能正好点到“安装”。把它吃掉。
    if (clicks === 1) {
      const swallow = (event: MouseEvent) => {
        event.preventDefault();
        event.stopPropagation();
      };
      window.addEventListener('click', swallow, { capture: true, once: true });
      window.setTimeout(() => window.removeEventListener('click', swallow, { capture: true }), 400);
    }
    navigate(`/mod/${encodeURIComponent(item.workshopId)}`);
  };

  return {
    wide,
    box,
    input,
    query,
    setQuery,
    needle: query.trim().toLowerCase(),
    select,
    setStop,
    /** 把某一行滚到中间。换页时外壳会先滚回最上面，所以晚一帧。 */
    reveal: (target: string) => requestAnimationFrame(() => row(target)?.scrollIntoView({ block: 'center' })),
    /** 按现在画出来的这些算：选中的是谁，每一行该有哪些属性。 */
    over: (shown: ModItem[]) => {
      const current = shown.find((item) => item.key === key) ?? (wide ? shown[0] : undefined);
      const at = shown.some((item) => item.key === stop) ? stop : (current ?? shown[0])?.key;
      return {
        current,
        row: (item: ModItem) => ({
          item,
          picked: item.key === current?.key,
          stop: item.key === at,
          onStop: setStop,
          onPick: (target: ModItem, clicks: number) => {
            if (target.key === current?.key) open(target, clicks);
            else select(target.key);
          },
        }),
      };
    },
  };
}

type List = ReturnType<typeof useList>;

function Head({ title, list, children }: { title: string; list: List; children?: ReactNode }) {
  const { zh } = useMods();
  return (
    <header className="xs-mm-head">
      <h1 className="xs-h-page">{title}</h1>
      <SearchBox
        inputRef={list.input}
        value={list.query}
        label={zh ? '搜索模组' : 'Search mods'}
        title={zh ? '搜索模组（Ctrl+F）' : 'Search mods (Ctrl+F)'}
        hint={zh ? '搜索' : 'Search'}
        onChange={list.setQuery}
        onInto={() => list.box.current?.querySelector<HTMLElement>('[data-mod]')?.focus()}
      />
      {children}
    </header>
  );
}

interface Hit {
  item: ModItem;
  /** 命中的那段话，只在名字里没有、介绍里提到时才有。 */
  line?: string;
}

/**
 * 搜到的分两类：名字对上的，和只在介绍里提到的。混在一起时，搜“怪物”会先看到一串名字里没有“怪物”的。
 * 网页上“复制 ID”复制的是模组的编号或网址里的名字，网页会让玩家拿它来这里搜，所以整串对上也算名字对上。
 */
function search(items: ModItem[], needle: string, zh: boolean): { names: Hit[]; mentions: Hit[] } {
  const names: Hit[] = [];
  const mentions: Hit[] = [];
  for (const item of items) {
    const ids = [item.id, item.slug, normalizeModuleSlug(item.id)];
    if (item.name.toLowerCase().includes(needle) || ids.some((id) => id?.toLowerCase() === needle)) {
      names.push({ item });
      continue;
    }
    const line = [shortBrief(item, zh), item.brief].find((text) => text.toLowerCase().includes(needle));
    const tag = item.tags?.find((text) => text.toLowerCase().includes(needle));
    if (line) mentions.push({ item, line: around(line, needle) });
    else if (tag) mentions.push({ item, line: zh ? `标签：${tag}` : `Tag: ${tag}` });
    else if (item.source !== 'official' && item.author.toLowerCase().includes(needle)) mentions.push({ item, line: zh ? `作者：${item.author}` : `By ${item.author}` });
  }
  return { names, mentions };
}

function Results({ found, needle, row }: { found: { names: Hit[]; mentions: Hit[] }; needle: string; row: (hit: Hit) => ReactNode }) {
  const { zh } = useMods();
  const parts: Array<[string, Hit[]]> = [
    [zh ? `名字包含“${needle}”` : `Name contains “${needle}”`, found.names],
    [zh ? '介绍中提到' : 'Mentioned in the description', found.mentions],
  ];
  return (
    <div className="xs-mm-found">
      {parts
        .filter(([, hits]) => hits.length > 0)
        .map(([label, hits]) => (
          <section key={label} className="xs-mm-group">
            <h2>
              {label}
              <span>{hits.length}</span>
            </h2>
            <ul>{hits.map(row)}</ul>
          </section>
        ))}
    </div>
  );
}

/** 这里搜不到、别处有时的那一行：一句话加一个过去的按钮。 */
function Elsewhere({ text, action, onGo }: { text: string; action: string; onGo: () => void }) {
  return (
    <p className="xs-mm-elsewhere">
      <span>{text}</span>
      <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={onGo}>
        {action}
      </button>
    </p>
  );
}

// -- 我的模组 -------------------------------------------------------------------

function MyMods() {
  const mods = useMods();
  const { zh } = mods;
  const [params, setParams] = useSearchParams();
  const list = useList('mine');
  const { held } = useModsHold();

  const groups = useMemo(
    () => modGroups(zh).map((group) => ({ ...group, items: mods.mine.filter((item) => item.group === group.id) })),
    [mods.mine, zh],
  );
  const community = groups.find((group) => group.id === 'community');
  const { needle } = list;
  const found = useMemo(() => (needle ? search(mods.mine, needle, zh) : null), [mods.mine, needle, zh]);
  const shown = found ? [...found.names, ...found.mentions].map((hit) => hit.item) : groups.flatMap((group) => group.items);
  const { current, row } = list.over(shown);

  // 按返回键回到这里时，不再照当初点名的来：离开之前可能已经选了别的，那一个还记着。
  const cameBack = useCameBack();
  // 每跳转一次就换一个：点名的还是同一个模组时，地址不变，也要重新选中它。
  const { key: visit, state } = useLocation();
  // 别处点名要看哪个官方模组：选中它，滚到它那里。
  useEffect(() => {
    if (cameBack) return;
    const slug = params.get('module');
    if (!slug || !/^[a-z0-9-]{2,64}$/.test(slug)) return;
    const target = `xingshu.launcher.${slug}`;
    list.setQuery('');
    list.select(target);
    list.reveal(target);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [params, visit]);

  // 主页的“需重新适配”点过来：直接停在那个模组上。
  const pick = (state as { xsPick?: string } | null)?.xsPick;
  useEffect(() => {
    if (cameBack || !pick || !mods.mine.some((item) => item.key === pick)) return;
    // 上次的搜索词还留着的话，点名的这一个可能不在结果里。
    list.setQuery('');
    list.select(pick);
    list.reveal(pick);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [pick, visit]);

  const flip = (item: ModItem) => {
    // 窄窗口里本来没选中时，不顺便选中：底部会突然冒出一条，盖住正要点的下一个开关。
    if (list.wide || current) list.select(item.key);
    else list.setStop(item.key);
    void mods.toggle(item);
  };

  // 模组页搜不到的，看看工坊里有没有。工坊清单没读到时就看不全，得说出来，不然像是没有这个模组。
  const inWorkshop = useMemo(() => {
    if (!needle) return 0;
    const hits = search(mods.workshop.filter((item) => !item.mine), needle, zh);
    return hits.names.length + hits.mentions.length;
  }, [mods.workshop, needle, zh]);
  const unread = inWorkshop
    ? ''
    : mods.workshopLoading
      ? zh ? '正在读取工坊清单…' : 'Still loading the workshop…'
      : mods.workshopError
        ? zh ? '无法连接工坊，搜索结果可能不完整。' : 'The workshop is unreachable, so results may be incomplete.'
        : '';

  const one = ({ item, line }: Hit) =>
    item.group === 'community' ? (
      <CommunityRow key={item.key} {...row(item)} needle={needle} line={line} onFlip={flip} />
    ) : (
      <ModRow key={item.key} {...row(item)} needle={needle} line={line} onFlip={flip} />
    );

  return (
    <div className="xs-mm">
      <div className="xs-mm-main">
        <Head title={zh ? '模组' : 'Mods'} list={list}>
          <MoreMenu />
          <button type="button" className="xs-btn xs-btn--outline" onClick={() => setParams({ view: 'workshop' })}>
            {zh ? '浏览工坊' : 'Find more in the workshop'}
          </button>
        </Head>

        <PresetStrip />
        <Standing />

        <div
          className="xs-mm-lists"
          ref={list.box}
          onKeyDown={rowKeys(list.box, list.select, (key) => {
            const item = shown.find((entry) => entry.key === key);
            if (item && item.canSwitch && !held) flip(item);
          })}
          onKeyUp={(event) => {
            if (event.key === ' ' && (event.target as HTMLElement).dataset.mod) event.preventDefault();
          }}
        >
          {found ? (
            <>
              <Results found={found} needle={list.query.trim()} row={one} />
              {shown.length === 0 && (
                <p className="xs-mm-empty">
                  {zh ? `未找到“${list.query.trim()}”。${unread}` : `Nothing matches “${list.query.trim()}”. ${unread}`}
                </p>
              )}
              {inWorkshop > 0 && (
                <Elsewhere
                  text={
                    zh
                      ? `工坊中有 ${inWorkshop} 个符合的模组${mods.ready ? '尚未安装' : ''}。`
                      : `${inWorkshop} matching in the workshop${mods.ready ? ', not installed yet' : ''}.`
                  }
                  action={zh ? '在工坊中查看' : 'Show in the workshop'}
                  onGo={() => {
                    remembered.workshop = { key: '', filter: 'all', query: list.query };
                    setParams({ view: 'workshop' });
                  }}
                />
              )}
            </>
          ) : (
            <>
              <div className="xs-mm-cols">
                {groups
                  .filter((group) => group.id !== 'community')
                  .map((group) => (
                    <section key={group.id} className="xs-mm-group">
                      <h2>
                        {group.label}
                        <Count items={group.items} />
                      </h2>
                      <ul>
                        {group.items.map((item) => (
                          <ModRow key={item.key} {...row(item)} onFlip={flip} />
                        ))}
                      </ul>
                    </section>
                  ))}
              </div>
              {community && community.items.length > 0 && (
                <section className="xs-mm-group xs-mm-group--wide">
                  <h2>
                    {community.label}
                    <Count items={community.items} />
                  </h2>
                  <ul>
                    {community.items.map((item) => (
                      <CommunityRow key={item.key} {...row(item)} onFlip={flip} />
                    ))}
                  </ul>
                </section>
              )}
            </>
          )}
        </div>

        <Foot>{!list.wide && current && <ModBar item={current} onFlip={flip} />}</Foot>
      </div>

      {list.wide && current && <ModCard item={current} onFlip={flip} />}
    </div>
  );
}

/** 这一栏启用了几个，一共几个。还没读到时先不写，不写成 0。 */
function Count({ items }: { items: ModItem[] }) {
  const { zh, ready } = useMods();
  if (!ready) return null;
  const on = items.filter((item) => item.enabled).length;
  return (
    <span aria-label={zh ? `${items.length} 个中已启用 ${on} 个` : `${on} of ${items.length} enabled`}>
      {on} / {items.length}
    </span>
  );
}

/** 还没选游戏位置时的一句话和按钮。模组页和工坊各说各的不能做什么。 */
function NoPlace({ text }: { text: string }) {
  const launch = useLaunch();
  return (
    <div className="xs-mm-standing">
      <p className="xs-note">
        <span>{text}</span>
        <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={() => launch.setLocationOpen(true)}>
          {launch.zh ? '选择游戏位置' : 'Pick the game folder'}
        </button>
      </p>
    </div>
  );
}

/**
 * 一件事做完，说它的那一行不马上收：清单的开关正好在这时解锁，整张往上一跳，接着点就点到别的模组上了。
 * 换了一件事说、或者没有事说了，都按原来那么高留着，离开这一页再收。返回之前说的是哪件事。
 */
function useSteadyLine(about: string, place: string) {
  const line = useRef<HTMLDivElement>(null);
  const tall = useRef(0);
  const [held, setHeld] = useState({ about, place, before: '', minHeight: 0 });
  if (held.place !== place) setHeld({ about, place, before: '', minHeight: 0 });
  else if (held.about !== about) setHeld({ about, place, before: held.about, minHeight: tall.current });
  useLayoutEffect(() => {
    tall.current = line.current?.offsetHeight ?? 0;
  });
  return { line, before: held.before, style: held.minHeight ? { minHeight: held.minHeight } : undefined };
}

/** 清单上面不常变的几句：没选游戏位置、插件要处理、有新版本。一次只说最要紧的一件。 */
function Standing() {
  const mods = useMods();
  const launch = useLaunch();
  const { zh } = mods;
  const { conflict, skipped, plugin, newer } = useLaunchNotes();
  const running = launch.action === 'running';
  const needCore = Boolean(launch.installationId) && launch.disk && !launch.hasPlugin && launch.disk.state === 'installable';
  const updates = mods.mine.filter((item) => item.hasUpdate);
  const about = conflict || skipped || plugin || newer ? 'trouble' : launch.componentUpdate ? 'newer' : needCore ? 'install' : updates.length ? 'mods' : '';
  const { line, before, style } = useSteadyLine(about, launch.installationId);

  if (!launch.installationId && !launch.target.busy) {
    return <NoPlace text={zh ? '尚未选择游戏位置，目前只能查看，无法更改开关。' : 'No game folder yet, so switches are locked.'} />;
  }

  const working = mods.installingCore;
  const readapt = readaptWords(zh, working);
  // 从启动栏启动时也会先装插件，那时一样不用再叫人去点。
  const installing = working || launch.phase === 'installing';
  const [upgrade, install] = zh ? [['立即更新', '更新中'], ['立即安装', '安装中']] : [['Upgrade now', 'Updating'], ['Install now', 'Installing']];
  const note =
    conflict ?? skipped ?? plugin ?? newer ??
    (launch.componentUpdate
      ? {
          line: launch.needsAdapting
            ? zh
              ? `${readapt.title}。${running ? '退出游戏后即可更新。' : readapt.note}`
              : `${readapt.title}. ${running ? 'Quit the game to update.' : readapt.note}`
            : zh
            ? `星枢插件有新版本${launch.availableComponentVersion ? ` ${launch.availableComponentVersion}` : ''}。${pluginNews(mods.newInPlugin, true)}${running ? '退出游戏后即可更新。' : ''}`
            : `A newer XingShu plugin is available. ${pluginNews(mods.newInPlugin, false)}${running ? ' Quit the game to update.' : ''}`.trim(),
          action: upgrade[working ? 1 : 0],
          words: upgrade,
          waiting: working,
          locked: running,
          run: () => void mods.installCore(),
        }
      : needCore
        ? {
            // 启用了要靠它的模组，启动时才会自动装。清单还没读完时不知道有没有，先照有的说，免得一会儿又变。
            line: launch.needsAdapting
              ? adaptText(installing ? 'wait' : running ? 'quit' : mods.enabledNeedCore || !mods.ready ? 'launch' : 'now', zh)
              : running
              ? zh
                ? '官方模组需要安装星枢插件后才会在游戏中生效，退出游戏后即可安装。'
                : 'Official mods need the XingShu plugin. Quit the game to install it.'
              : mods.enabledNeedCore || !mods.ready
                ? zh
                  ? '官方模组需要安装星枢插件后才会在游戏中生效。启动游戏时会自动安装，也可以立即安装。'
                  : 'Official mods need the XingShu plugin. It installs automatically on launch, or you can install it now.'
                : zh
                  ? '官方模组需要安装星枢插件后才会在游戏中生效，可以立即安装。'
                  : 'Official mods need the XingShu plugin. You can install it now.',
            action: install[working ? 1 : 0],
            words: install,
            waiting: working,
            locked: running,
            run: () => void mods.installCore(),
          }
        : null);
  if (note) {
    return (
      <div className="xs-mm-standing" ref={line} style={style}>
        <NoteStrip note={note} />
      </div>
    );
  }

  if (!updates.length) {
    if (!before) return null;
    const done =
      before === 'mods'
        ? mods.ready && !mods.workshopError && (zh ? '所有模组均为最新版本。' : 'Every mod is up to date.')
        : launch.hasPlugin && (before === 'newer' ? (zh ? '星枢插件已是最新版本。' : 'The XingShu plugin is up to date.') : zh ? '星枢插件已安装。' : 'The XingShu plugin is installed.');
    return (
      <div className="xs-mm-standing" ref={line} style={style}>
        {done && <p className="xs-mm-updates">{done}</p>}
      </div>
    );
  }
  const names = updates.map((item) => `“${item.name}”`);
  const now = updates.some((item) => item.key === mods.pendingKey);
  const off = now || Boolean(mods.pendingKey) || launch.busy;
  const choice = versionChoicePrompt(updates, zh);
  const words = zh ? [choice?.action ?? (updates.length === 1 ? '更新' : '全部更新'), '更新中']
    : [choice?.action ?? (updates.length === 1 ? 'Update' : 'Update all'), 'Updating'];
  return (
    <div className="xs-mm-standing" ref={line} style={style}>
      <p className="xs-mm-updates">
        <span className="xs-preset-mark" aria-hidden="true" />
        <span>
          {choice ? choice.title + (zh ? '。' : '.') : zh
            ? updates.length === 1
              ? `${names[0]}有新版本 ${updates[0].version}。`
              : `${updates.length} 个模组有新版本：${someNames(updates.map((item) => item.name), true, 3)}。`
            : `${counted(updates.length, 'update')}: ${someNames(updates.map((item) => item.name), false, 3)}.`}
          {running && (zh ? '退出游戏后即可更新。' : ' Quit the game to update.')}
        </span>
        {!running && (
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm xs-work" aria-disabled={off || undefined} aria-busy={now || undefined} onClick={() => !off && void mods.updateAll()}>
            <Swap words={words} now={words[now ? 1 : 0]} />
            {now && <WorkBar percent={mods.progress?.percent ?? 0} />}
          </button>
        )}
      </p>
    </div>
  );
}

function MoreMenu() {
  const mods = useMods();
  const launch = useLaunch();
  const { zh } = mods;
  const navigate = useNavigate();
  const menu = useMenu();
  const { why } = useModsHold();
  const [sure, setSure] = useState(false);
  useEffect(() => {
    if (!menu.open) setSure(false);
  }, [menu.open]);
  const off = Boolean(mods.pendingKey) || Boolean(why);
  const run = (action: () => unknown) => () => {
    menu.close();
    void action();
  };
  return (
    <div className="xs-pop-host" ref={menu.host}>
      <button type="button" className="xs-btn xs-btn--quiet" aria-haspopup="menu" aria-expanded={menu.open} onClick={() => menu.setOpen((open) => !open)}>
        {zh ? '更多' : 'More'}
      </button>
      {menu.open && (
        <div className="xs-pop xs-mm-menu" role="menu">
          <button type="button" role="menuitem" className="xs-menu-item" onClick={() => navigate('/extensions/import')}>
            {zh ? '从文件安装模组' : 'Install a mod from a file'}
          </button>
          <button type="button" role="menuitem" className="xs-menu-item" disabled={!mods.ready} onClick={run(mods.openFolder)}>
            {zh ? '打开模组文件夹' : 'Open the mods folder'}
          </button>
          {/* 下面几项一次影响全部模组，和上面两项隔开。 */}
          <hr />
          <button type="button" role="menuitem" className="xs-menu-item" disabled={!mods.ready || off} onClick={run(mods.enableAllOfficial)}>
            {zh ? '启用全部官方模组' : 'Enable every official mod'}
          </button>
          <button type="button" role="menuitem" className="xs-menu-item" disabled={!mods.ready || off} onClick={run(mods.disableAllOfficial)}>
            {zh ? '停用全部官方模组' : 'Disable every official mod'}
          </button>
          {launch.hasPlugin && (
            <button type="button" role="menuitem" className="xs-menu-item" disabled={off} onClick={sure ? run(mods.uninstallCore) : () => setSure(true)}>
              {sure
                ? zh ? '再次点击，确认卸载并还原插件替换的游戏文件' : 'Click again to remove it and restore the game file it replaced'
                : zh ? '卸载星枢插件' : 'Remove the XingShu plugin'}
            </button>
          )}
          {/* 最小的窗口里只放得下一条。游戏开着时全都不能点，先说这个。 */}
          {why ? <p>{why}</p> : launch.hasPlugin && launch.disk?.originalMissing && <p>{noOriginal(zh)}</p>}
        </div>
      )}
    </div>
  );
}

// -- 工坊 -----------------------------------------------------------------------

function Workshop() {
  const mods = useMods();
  const launch = useLaunch();
  const { zh, workshopLoading, workshopError, workshopStale } = mods;
  const noGame = !launch.installationId && !launch.target.busy;
  const [, setParams] = useSearchParams();
  const list = useList('workshop');
  const categories = useMemo(() => categoriesOf(mods.workshop, zh), [mods.workshop, zh]);
  const [chosen, setFilter] = useState(remembered.workshop.filter);
  // 上次选的分类现在没有了，就列出全部。
  const filter = categories.some(({ id }) => id === chosen) ? chosen : 'all';
  useEffect(() => {
    remembered.workshop = { ...remembered.workshop, filter: chosen };
  }, [chosen]);

  // 上次没连上的，进来时再试一次。
  useEffect(() => {
    if (workshopError) mods.retryWorkshop();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  /** 这次进来以后见过的、当时还没安装的。装好以后留在原处写“已安装”：刚点的那一行凭空消失，会以为点错了。 */
  const kept = useRef(new Set<string>());
  const stock = useMemo(() => {
    if (mods.ready) for (const item of mods.workshop) if (!item.mine) kept.current.add(item.key);
    return mods.workshop.filter((item) => !item.mine || kept.current.has(item.key)).sort((a, b) => (b.downloads ?? 0) - (a.downloads ?? 0));
  }, [mods.ready, mods.workshop]);

  const { needle } = list;
  const inFilter = (item: ModItem) => inCategory(item, filter);
  const found = needle ? search(stock.filter(inFilter), needle, zh) : null;
  const shown = found ? [...found.names, ...found.mentions].map((hit) => hit.item) : stock.filter(inFilter);
  const { current, row } = list.over(shown);

  const count = (items: ModItem[]) => {
    const hits = search(items, needle, zh);
    return hits.names.length + hits.mentions.length;
  };
  const otherFilters = needle && !shown.length ? count(stock) : 0;
  const mine = needle && !shown.length && !otherFilters ? count(mods.mine) : 0;

  const left = mods.workshop.filter((item) => !item.mine).length;
  const title = left
    ? noGame
      ? zh ? `工坊里有 ${left} 个模组。` : `${counted(left, 'mod')} in the workshop.`
      : zh ? `工坊里还有 ${left} 个你没安装的模组。` : `${counted(left, 'mod')} in the workshop you have not installed.`
    : workshopLoading
      ? zh ? '正在读取工坊清单…' : 'Loading the workshop…'
      : workshopError
        ? zh ? '工坊现在无法连接。' : 'The workshop is unreachable.'
        : zh ? '工坊里的模组你都安装了。' : 'You have every mod in the workshop.';
  const waiting = workshopLoading && !stock.length;

  const one = ({ item, line }: Hit) => <WorkshopRow key={item.key} {...row(item)} needle={needle} line={line} onWork={(target) => list.select(target.key)} />;

  return (
    <div className="xs-mm">
      <div className="xs-mm-main">
        <Head title={title} list={list} />

        <div className="xs-mm-filters">
          <div className="xs-filters" role="group" aria-label={zh ? '分类' : 'Categories'}>
            {categories.map(({ id, label }) => (
              <button key={id} type="button" className="xs-filter" aria-pressed={filter === id} onClick={() => setFilter(id)}>
                <span className="xs-dot" aria-hidden="true" />
                <span className="xs-hold" data-label={label}>
                  {label}
                </span>
              </button>
            ))}
          </div>
          {workshopLoading && stock.length > 0 && !noGame && <span className="xs-muted xs-small">{zh ? '正在更新清单，稍后即可安装。' : 'Refreshing the list…'}</span>}
        </div>

        {noGame && <NoPlace text={zh ? '尚未选择游戏位置，目前只能查看，无法安装。' : 'No game folder yet, so nothing can be installed.'} />}
        {workshopError && !workshopLoading && (
          <div className="xs-mm-standing">
            <p className="xs-note">
              <span>
                {workshopStale
                  ? zh
                    ? `无法连接工坊，这里显示的是上次读取的清单，暂时不能安装。原因：${workshopError}`
                    : `The workshop is unreachable. This is the list from last time, so nothing can be installed yet. ${workshopError}`
                  : zh
                    ? `无法读取工坊清单。原因：${workshopError}`
                    : `The workshop list could not be loaded. ${workshopError}`}
              </span>
              <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={mods.retryWorkshop}>
                {zh ? '重试' : 'Try again'}
              </button>
            </p>
          </div>
        )}

        <div className="xs-mm-lists xs-mm-lists--shop" ref={list.box} onKeyDown={rowKeys(list.box, list.select)}>
          {found ? (
            <Results found={found} needle={list.query.trim()} row={one} />
          ) : (
            <ul aria-label={zh ? '工坊里的模组' : 'Workshop mods'}>
              {shown.map((item) => one({ item }))}
              {waiting &&
                Array.from({ length: 6 }, (_, index) => (
                  <li key={index} className="xs-mrow xs-mrow--shop xs-mrow--blank" aria-hidden="true">
                    <span className="xs-mrow-art" />
                    <i />
                  </li>
                ))}
            </ul>
          )}
          {!shown.length && !waiting && !(workshopError && !stock.length) && (
            <p className="xs-mm-empty">
              {needle
                ? zh ? `未找到“${list.query.trim()}”。` : `Nothing matches “${list.query.trim()}”.`
                : mods.workshop.some(inFilter)
                  ? zh ? '此分类的工坊模组已全部安装。' : 'You already have every mod in this category.'
                  : zh ? '工坊中暂时没有此分类的模组。' : 'The workshop has no mods in this category yet.'}
            </p>
          )}
          {otherFilters > 0 && (
            <Elsewhere
              text={zh ? `其他分类中有 ${otherFilters} 个符合的模组。` : `${otherFilters} matching in other categories.`}
              action={zh ? '在全部分类中查看' : 'Show all categories'}
              onGo={() => setFilter('all')}
            />
          )}
          {mine > 0 && (
            <Elsewhere
              text={zh ? `官方模组和已安装的模组在模组页中，有 ${mine} 个符合。` : `Official and installed mods are on the Mods page: ${mine} matching.`}
              action={zh ? '在模组页中查看' : 'Show on the Mods page'}
              onGo={() => {
                remembered.mine = { key: '', filter: 'all', query: list.query };
                setParams({});
              }}
            />
          )}
        </div>

        {/* 正在安装的那一行看得见时，进度就在它的按钮上，这里不重复。 */}
        <Foot quiet={shown.some((item) => item.key === mods.pendingKey)}>
          {!list.wide && current && <ModBar item={current} onFlip={(item) => void mods.toggle(item)} />}
        </Foot>
      </div>

      {list.wide && current && <ModCard item={current} onFlip={(item) => void mods.toggle(item)} />}
    </div>
  );
}
