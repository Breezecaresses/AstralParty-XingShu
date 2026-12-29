import { Fragment, useLayoutEffect, useMemo, useRef, useState, useSyncExternalStore, type CSSProperties, type KeyboardEvent, type WheelEvent } from 'react';
import { Link } from 'react-router-dom';
import { intoPages } from './boardPages';
import { counted } from './counted';
import { EntryGlyph, Mark, ModGlyph } from './Glyph';
import { useLaunch } from './launchController';
import { fromTodos, ModsNotices } from './ModActions';
import { modGroups, nameParts, shortBrief } from './modCopy';
import { DriftLine, PRESETS_PATH, PresetChips } from './ModPresets';
import { useModsHold } from './ModRows';
import { applyingText, useMods, type ModItem } from './modsController';
import { needsPlugin, pausedState } from './pluginIssue';

/**
 * 主页的模组棋盘：一格一个模组，亮着的是启用的，点一下启用或停用。
 *
 * - 只画“现在的开关”这一套状态，不画方案里记的样子。切换方案时，格子跟着一个一个翻过去。
 * - 每个模组的位置按分类固定，不随启用、停用变，用熟了不用找。
 * - 模组再多，格子也不缩小：一页放不下就换页。右下角那一格翻页，滚轮和 PageUp、PageDown 也行。
 * - 下面那一行高度固定：指到哪一格，就说那个模组是做什么的；平时说怎么用，或者上一次切换方案的结果。
 *   棋盘上下都不会因为点了什么而移位，连着点不会点错格子。
 */

/** 一行八格，和棋盘一样。 */
const COLUMNS = 8;

/** 这个窗口一页放得下几行：格子不小于 64 像素时放得下几行就几行，最少五行。棋盘上下别的东西占 354 像素，和 .xs-board 里算格子大小用的是同一个数。 */
const rowsHere = () => Math.max(5, Math.floor((window.innerHeight - 354 + 6) / (64 + 6)));
const onResize = (notify: () => void) => {
  window.addEventListener('resize', notify);
  return () => window.removeEventListener('resize', notify);
};

/** 上次看到第几页。去工坊、模组介绍再回来，还在那一页；重新打开星枢从第一页开始。 */
let left = 0;

export function ModBoard() {
  const mods = useMods();
  const launch = useLaunch();
  const { zh } = mods;
  // 正在启动时，后端已经会说“游戏在运行”，这时按“正在启动”算。
  const running = launch.action === 'running' && !launch.busy;
  const noGame = !launch.installationId && !launch.target.busy;

  const rowsFit = useSyncExternalStore(onResize, rowsHere);
  const pages = useMemo(
    () => intoPages(modGroups(zh).map((group) => mods.mine.filter((item) => item.group === group.id)), COLUMNS * rowsFit),
    [mods.mine, rowsFit, zh],
  );
  const [page, setPage] = useState(left);
  const [turned, setTurned] = useState<'next' | 'prev'>();
  const at = Math.min(page, pages.length - 1);
  const cells = pages[at];
  const isLast = at === pages.length - 1;
  /** 右下角那一格翻到哪一页：平时是下一页，最后一页是上一页。中间的页，左边再放一格“上一页”。 */
  const corner = pages.length === 1 ? -1 : isLast ? at - 1 : at + 1;
  const before = at > 0 && !isLast ? at - 1 : -1;
  // 前面是模组和“浏览工坊”，翻页的在最后，中间是空格子。每一页都一样大，翻页时别的东西不动。
  const filled = cells.length + (isLast ? 1 : 0);
  const turns = [before, corner].filter((to) => to >= 0);
  const squares = filled + turns.length;
  const rows = Math.ceil(Math.max(...pages.map((list, index) => list.length + (index > 0 ? 2 : 1))) / COLUMNS);
  const blanks = rows * COLUMNS - squares;

  /** 指着的那一格：模组的 key，或者翻页那两格的 before、corner。 */
  const [pointed, setPointed] = useState('');
  /** 整块棋盘只占一个 Tab 位，里面用方向键走。记着上次停在哪一格。 */
  const [stop, setStop] = useState(0);
  /** 切到别的窗口去了，焦点其实还在那一格上。 */
  const away = useRef(false);
  const grid = useRef<HTMLDivElement>(null);
  const handOver = useRef(false);
  const turnTo = (to: number) => {
    if (!pages[to]) return;
    // 原来停着的那一格不在这一页了：焦点交给右下角那一格，键盘可以接着翻。
    handOver.current = Boolean(grid.current?.contains(document.activeElement));
    setStop(handOver.current ? Infinity : 0);
    setTurned(to > at ? 'next' : 'prev');
    setPage(to);
    left = to;
  };
  useLayoutEffect(() => {
    if (!handOver.current) return;
    handOver.current = false;
    grid.current?.querySelector<HTMLElement>('.xs-cell:last-child')?.focus({ preventScroll: true });
  }, [at]);

  /** 从第几格往上、往下走到的是第几格。翻页的在最下面一行的右端，隔着空格子。 */
  const across = (from: number, step: number) => {
    const total = rows * COLUMNS;
    const to = (from < filled ? from : total - squares + from) + step;
    if (to < 0 || to >= total) return -1;
    if (to < filled) return to;
    if (to >= total - turns.length) return to - total + squares;
    return step < 0 ? filled - 1 : turns.length > 0 ? squares - 1 : -1;
  };
  const move = (event: KeyboardEvent<HTMLDivElement>) => {
    const last = squares - 1;
    const now = Math.min(stop, last);
    if (event.key === 'PageDown' || event.key === 'PageUp') {
      const to = event.key === 'PageDown' ? at + 1 : at - 1;
      if (!pages[to]) return;
      event.preventDefault();
      turnTo(to);
      return;
    }
    const to: Record<string, number> = {
      Home: 0,
      End: last,
      ArrowRight: now + 1,
      ArrowLeft: now - 1,
      ArrowDown: across(now, COLUMNS),
      ArrowUp: across(now, -COLUMNS),
    };
    const next = to[event.key];
    if (next === undefined) return;
    event.preventDefault();
    if (next < 0 || next > last) return;
    setStop(next);
    grid.current?.querySelectorAll<HTMLElement>('.xs-cell:not(.is-blank)')[next]?.focus();
  };

  /** 滚一下换一页。触摸板滚一下会连着来几十次，停一停才算下一次；整页要往下滚的小窗口里，滚轮还是用来滚整页。 */
  const rolled = useRef(0);
  const roll = (event: WheelEvent<HTMLDivElement>) => {
    const whole = event.currentTarget.closest('.xs-shell-content');
    if (event.ctrlKey || !event.deltaY || !whole || whole.scrollHeight > whole.clientHeight) return;
    const again = event.timeStamp - rolled.current < 200;
    rolled.current = event.timeStamp;
    if (!again) turnTo(event.deltaY > 0 ? at + 1 : at - 1);
  };

  // 别的操作（安装、应用方案、启动）正在进行时先不收；正在切的只是开关时照样能点，会排队。
  const { held } = useModsHold();
  const waits = (item: ModItem) => item.enabled && ((launch.waitsForPlugin && item.viaPlugin()) || Boolean(item.paused || item.needsNewerPlugin));
  // 刚点的那一格没切成：指针还停在上面，这时要说原因，不说它是做什么的。
  const failed = mods.notice?.kind === 'error' ? mods.notice.about?.key : '';
  const shown = pointed && pointed !== failed ? cells.find((item) => item.key === pointed) : undefined;
  const leads = pointed === 'corner' ? corner : pointed === 'before' ? before : -1;

  const turnCell = (to: number, key: 'before' | 'corner', index: number) => (
    <button
      key={key}
      type="button"
      className="xs-cell xs-cell--turn"
      aria-label={zh ? `${turnName(to)}，现在是第 ${at + 1} 页，共 ${pages.length} 页` : `${turnName(to)}. This is page ${at + 1} of ${pages.length}`}
      tabIndex={index === Math.min(stop, squares - 1) ? 0 : -1}
      onPointerEnter={() => setPointed(key)}
      onFocus={(event) => {
        setStop(index);
        if (event.currentTarget.matches(':focus-visible')) setPointed(key);
      }}
      onClick={() => turnTo(to)}
    >
      <EntryGlyph name={to > at ? 'next' : 'prev'} />
      <span className="xs-cell-name">
        <span>
          {turnName(to)}
          <br />
          {at + 1} / {pages.length}
        </span>
      </span>
    </button>
  );

  return (
    <section className="xs-board" aria-label={zh ? '模组' : 'Mods'} style={{ '--cols': COLUMNS, '--rows': rows } as CSSProperties}>
      <header className="xs-board-head">
        {mods.presets.length > 0 ? (
          <>
            <h2 className="xs-h-section">
              <Link to={PRESETS_PATH} className="xs-board-title" aria-label={zh ? '管理模组方案' : 'Manage mod presets'} title={zh ? '管理方案' : 'Manage'}>
                {zh ? '模组方案' : 'Mod presets'}
                <Mark name="go" />
              </Link>
            </h2>
            <div className="xs-board-presets">
              <PresetChips disabled={launch.busy || running} />
            </div>
          </>
        ) : noGame ? (
          // 还没选游戏位置，说方案太早。
          <h2 className="xs-h-section">{zh ? '模组' : 'Mods'}</h2>
        ) : (
          <>
            <h2 className="xs-h-section">{zh ? '模组方案' : 'Mod presets'}</h2>
            <span className="xs-muted xs-board-lead">
              {zh ? '将当前的模组开关保存为方案，之后可一键切换。' : 'Save the current switches as a preset and switch back to it in one click.'}
            </span>
            <Link to={PRESETS_PATH} className="xs-btn xs-btn--outline xs-btn--sm">
              {zh ? '新建方案' : 'Create a preset'}
            </Link>
          </>
        )}
      </header>

      <div
        className="xs-board-grid"
        role="group"
        aria-label={
          zh
            ? `模组开关，用方向键移动，用空格键启用或停用${pages.length > 1 ? '，用 PageUp 和 PageDown 键翻页' : ''}`
            : `Mod switches. Arrow keys move, Space toggles${pages.length > 1 ? ', Page Up and Page Down turn the page' : ''}`
        }
        ref={grid}
        data-turned={turned}
        onKeyDown={move}
        onWheel={roll}
        onPointerLeave={() => setPointed('')}
        onBlur={(event) => {
          away.current = document.activeElement === event.target;
          if (!away.current) setPointed('');
        }}
      >
        {cells.map((item, index) => (
          <button
            key={item.key}
            type="button"
            role="switch"
            className="xs-cell"
            aria-checked={item.enabled}
            aria-label={item.name}
            aria-description={shortBrief(item, zh)}
            aria-disabled={held || !item.canSwitch || undefined}
            data-waits={waits(item) || undefined}
            tabIndex={index === Math.min(stop, squares - 1) ? 0 : -1}
            onPointerEnter={() => setPointed(item.key)}
            onFocus={(event) => {
              setStop(index);
              // 不是从别的按钮走过来的：“撤销”“保存修改”做完消失以后交过来的，下面那一行先留给结果；
              // 切到别的窗口又回来的，原来说什么还说什么，不然直接点着“保存修改”回来，它会当场被盖住，这一下点空。
              const told = away.current || mods.applying || (mods.notice && !mods.notice.quiet);
              away.current = false;
              if (event.relatedTarget || (!told && event.currentTarget.matches(':focus-visible'))) setPointed(item.key);
            }}
            onClick={() => {
              if (!held && item.canSwitch) void mods.toggle(item);
            }}
          >
            {(item.hasUpdate || item.adaptation || item.paused) && <span className="xs-preset-mark" aria-hidden="true" />}
            <ModGlyph id={item.id} name={item.name} />
            <CellName item={item} />
          </button>
        ))}
        {isLast && (
          <Link
            to="/extensions/launcher?view=workshop"
            className="xs-cell xs-cell--add"
            tabIndex={Math.min(stop, squares - 1) === filled - 1 ? 0 : -1}
            onPointerEnter={() => setPointed('')}
            onFocus={() => {
              setStop(filled - 1);
              setPointed('');
            }}
          >
            <EntryGlyph name="more" />
            <span className="xs-cell-name">
              <span>{zh ? '浏览工坊' : 'Get more'}</span>
            </span>
          </Link>
        )}
        {Array.from({ length: blanks }, (_, index) => (
          <span key={index} className="xs-cell is-blank" aria-hidden="true" onPointerEnter={() => setPointed('')} />
        ))}
        {before >= 0 && turnCell(before, 'before', squares - 2)}
        {corner >= 0 && turnCell(corner, 'corner', squares - 1)}
      </div>

      <div className="xs-board-line">
        {shown ? (
          <p className="xs-board-about">
            <strong>{shown.name}</strong>
            <span className="xs-board-state">{stateWords(shown)}</span>
            <span className="xs-board-brief">{shown.adaptation || shortBrief(shown, zh)}</span>
          </p>
        ) : leads >= 0 ? (
          <p className="xs-board-about">
            <strong>{turnName(leads)}</strong>
            <span className="xs-board-state">
              {modGroups(zh)
                .filter((group) => pages[leads].some((item) => item.group === group.id))
                .map((group) => group.label)
                .join(zh ? '、' : ', ')}
            </span>
            <span className="xs-board-brief">
              {zh
                ? `共 ${pages[leads].length} 个模组，已启用 ${pages[leads].filter((item) => item.enabled).length} 个`
                : `${counted(pages[leads].length, 'mod')}, ${pages[leads].filter((item) => item.enabled).length} on`}
            </span>
          </p>
        ) : null}
        <div className="xs-board-rest" data-under={Boolean(shown) || leads >= 0 || undefined} aria-live="polite">
          {restLine()}
        </div>
      </div>
    </section>
  );

  function turnName(to: number): string {
    return to > at ? (zh ? '下一页' : 'Next') : zh ? '上一页' : 'Previous';
  }

  /** 这一格现在怎样，点了会怎样。 */
  function stateWords(item: ModItem): string {
    const now = !item.enabled
      ? zh ? '已停用' : 'Off'
      : waits(item)
        ? launch.waitsForPlugin
          ? zh ? `已启用，${needsPlugin(launch.blocker, zh)}` : `On, ${needsPlugin(launch.blocker, zh)}`
          : item.paused
          ? zh ? `已启用，${pausedState(zh, launch.pausedUntil)}` : `On. ${pausedState(zh, launch.pausedUntil)}`
          : zh ? '已启用，更新星枢插件后生效' : 'On, takes effect once the plugin is updated'
        : zh ? '已启用' : 'On';
    if (running) return zh ? `${now}，退出游戏后才能更改` : `${now}. Quit the game to change it`;
    if (item.needsVersionChoice) return zh ? `${now}，需选择版本` : `${now}. Choose a version`;
    if (item.hasUpdate) return zh ? `${now}，有新版本 ${item.version}` : `${now}. ${item.version} is out`;
    if (held || !item.canSwitch || waits(item)) return now;
    return zh ? `${now}，点击${item.enabled ? '停用' : '启用'}` : `${now}. Click to turn ${item.enabled ? 'off' : 'on'}`;
  }

  /** 没有指着哪一格时说的话。 */
  function restLine() {
    // 从左边点的（星枢插件、更新模组），进度和结果显示在那件事的下面，不在这里重复。
    const elsewhere = fromTodos(mods);
    // 启动栏也写着这一句，读屏软件听那边的就够了。
    if (mods.applying) {
      return (
        <p className="xs-muted" aria-hidden="true">
          {applyingText(mods.applying, zh)}
        </p>
      );
    }
    const unsaved = mods.presetDrift.length > 0 && !running && !launch.busy;
    // 撤销以后又回到“有修改尚未保存”：这一行直接给“保存修改”和“撤销修改”，“已恢复”那句只念给读屏软件听。
    const restored = unsaved && mods.notice?.kind === 'ok';
    if (!elsewhere && (mods.progress || (mods.notice && !mods.notice.quiet && !restored))) return <ModsNotices brief />;
    if (unsaved) {
      return (
        <>
          <DriftLine />
          {!elsewhere && <ModsNotices brief quiet />}
        </>
      );
    }
    const text = noGame
      ? zh ? '选择游戏位置后，即可在这里启用或停用模组。' : 'Pick the game folder to turn mods on or off here.'
      : running
        ? zh ? '游戏正在运行，退出游戏后才能更改模组开关。' : 'The game is running. Quit it to change these switches.'
        : launch.busy
          ? zh ? '正在启动游戏，暂时不能更改模组开关。' : 'The game is starting. These switches are on hold.'
          : !mods.ready
            ? zh ? '正在读取模组清单…' : 'Reading your mods…'
            : launch.waitsForPlugin
              ? zh ? '白字的格子是已启用的模组，点击即可启用或停用。' : 'Squares with white text are the mods that are on. Click one to switch it.'
              : zh ? '亮起的是已启用的模组。点击即可启用或停用，下次启动游戏时生效。' : 'Lit squares are the mods that are on. Click one to switch it from the next launch.';
    return (
      <>
        <p className="xs-muted">{text}</p>
        {!elsewhere && <ModsNotices />}
      </>
    );
  }
}

function CellName({ item }: { item: ModItem }) {
  const parts = nameParts(item);
  return (
    <span className="xs-cell-name" data-parts={parts.length > 1 || undefined}>
      <span>
        {parts.map((part, index) => (
          <Fragment key={part}>
            {index > 0 && <wbr />}
            {part}
          </Fragment>
        ))}
      </span>
    </span>
  );
}
