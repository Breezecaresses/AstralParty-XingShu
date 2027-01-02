import { invoke } from '@tauri-apps/api/core';
import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { normalizeModuleSlug } from '../../pages/launcher/launcherModMeta';
import { gameAccountService } from '../../services/gameAccountService';
import { appUpdateStore, useAppUpdateState } from '../../shared/appUpdateStore';
import { isLauncherPreview, isTauriRuntime } from '../../shared/runtime';
import { CareerBlock, CareerEmpty, LastMatch } from './CareerBlock';
import { Halves, Sentences } from './controls';
import { counted } from './counted';
import { Mark } from './Glyph';
import { useLaunch } from './launchController';
import { useLaunchNotes, type LaunchNote } from './launchNotes';
import { fromTodos, ModsNotices, NoteButton, useNoticeScope } from './ModActions';
import { ModBoard } from './ModBoard';
import { pluginNews, someNames } from './ModPresets';
import { LOADERS_KEY, useMods, versionChoicePrompt } from './modsController';
import { useGameNews } from './useGameNews';
import { pausedAfter, pausedNote, pausedTitle, readaptWords } from './pluginIssue';
import { fileNames } from './otherLoaders';
import { StartGuide, useStartGuide } from './StartGuide';
import { useCareer } from './useHomeStats';
import { useWindowReturn } from './useWindowReturn';
import './help.css';

/**
 * 启动器主页（第二版）。
 * 左边：一句话说清现在的状态，下面只在真有事时列出“等你处理”的事，最下面是我的战绩。
 * 第一次用时，战绩的位置换成开始使用的四步（StartGuide）。
 * 右边：模组棋盘，看得到这次会带上哪些模组，点一下就能改，上面一排是整套切换的方案。
 * 启动按钮、渠道和游戏版本在窗口底部的启动栏里。
 */

/**
 * 平时整页上下居中。左边多一行、少一件事都会让它重新居中，正要点的那一格就从手底下移走了，
 * 所以第一次按下鼠标或键的时候，把上边的距离定住；窗口大小变了再重新居中。
 */
function useSteadyTop(launching: boolean) {
  const home = useRef<HTMLDivElement>(null);
  // 启动时手在启动栏上，棋盘动一下不碍事。没启动成会多出一条要处理的事，重新居中才放得下。
  useEffect(() => {
    if (launching) home.current?.removeAttribute('data-held');
  }, [launching]);
  useEffect(() => {
    const page = home.current;
    if (!page) return undefined;
    const hold = () => {
      if (page.hasAttribute('data-held')) return;
      const top = page.children[0].getBoundingClientRect().top - page.getBoundingClientRect().top;
      page.style.setProperty('--home-top', `${top}px`);
      page.setAttribute('data-held', '');
    };
    const free = () => page.removeAttribute('data-held');
    window.addEventListener('pointerdown', hold, true);
    window.addEventListener('keydown', hold, true);
    window.addEventListener('resize', free);
    return () => {
      window.removeEventListener('pointerdown', hold, true);
      window.removeEventListener('keydown', hold, true);
      window.removeEventListener('resize', free);
    };
  }, []);
  return home;
}

type HandSync = {
  status: string;
  expired?: boolean;
  source?: string | null;
  localAlt?: { feeding?: boolean } | null;
};
/** 上次问到的。回到主页时直接照它摆，那一条不会晚一步才冒出来。 */
let lastHandSync: HandSync | null = null;

/** 看队友手牌要用的登录。后端明确说没登录、且本机小号也没在送牌时才返回，没问到就当不知道。 */
function useHandsSignedOut(ask: boolean): HandSync | null {
  const [sync, setSync] = useState(lastHandSync);
  const asked = useRef(0);
  const read = useCallback(() => {
    const mine = ++asked.current;
    if (!ask || !isTauriRuntime()) return;
    void invoke<HandSync | null>('cloud_hand_sync_status').catch(() => null).then((value) => {
      if (mine !== asked.current) return;
      lastHandSync = value;
      setSync(value);
    });
  }, [ask]);
  useEffect(() => {
    if (!ask) {
      lastHandSync = null;
      setSync(null);
    }
    read();
    return () => void asked.current++;
  }, [ask, read]);
  useWindowReturn(read);
  if (!ask || sync?.status !== 'signed_out') return null;
  if (sync.source === 'local' || sync.localAlt?.feeding) return null;
  return sync;
}

export function HomePage() {
  const launch = useLaunch();
  const mods = useMods();
  useNoticeScope();
  const { zh, installationId, session, account } = launch;
  const navigate = useNavigate();
  const update = useAppUpdateState();
  const home = useSteadyTop(launch.busy);
  const { career, reading, retry } = useCareer(account ? Number(account.uid) || null : null);
  // 要等更新星枢插件才会生效的，这次启动带不上，不算待命。暂停使用的也一样。
  const standing = mods.enabledCount - mods.lateCount - mods.pausedCount;
  const { error, conflict, skipped, plugin, newer } = useLaunchNotes();
  // 星枢插件装不上时，已启用的模组里有几个会受影响。
  const blocked = mods.blockedCount;
  // 这个版本多半不能从星枢启动，没有受影响的模组也要说。游戏已经开着就不用了。
  const officialOnly = Boolean(launch.pluginIssue?.officialOnly) && !session?.running;
  // 游戏更新以后，先说星枢现在能不能用。
  const { news, notice, read, readNotice } = useGameNews();
  const guide = useStartGuide();
  // 没有启用要靠插件的模组时，启动不会去装插件，冲突就不碍事。
  const stuck = launch.conflict && blocked > 0;

  // 国际服没有星枢插件，登录了也看不到，不请人去登录。
  const watchesHands = mods.mine.some((item) => item.enabled && !item.paused && normalizeModuleSlug(item.id) === 'hand-monitor');
  const handsOut = useHandsSignedOut(account === null && watchesHands && launch.target.channel !== 'STEAM_GLOBAL');
  // 正开着的是自己记录的小号，本来就和登录的主账号不同，不用换。
  const altRunning = String(gameAccountService.getBindingByRole('USER_SPECTATOR')?.playerId) === session?.playerId;

  // -- 标题：一句完整的话说现在的状态 --------------------------------------
  const attention: [string, string] = zh ? ['有件事', '需要你看一下。'] : ['Something needs', 'your attention.'];
  const headline: [string, string?] = !installationId
    ? launch.target.busy
      ? zh ? ['正在找游戏，', '稍等一下。'] : ['Looking for the game.']
      : zh ? ['先告诉星枢，', '游戏装在哪。'] : ['First, tell XingShu', 'where the game lives.']
    : launch.busy
      ? zh ? ['正在启动，', '马上就好。'] : ['Launching,', 'almost there.']
      : error || stuck || skipped
        ? attention
        : session?.runtimeVersion
          ? zh ? ['游戏正在运行，', '星枢已经连上。'] : ['The game is running', 'and XingShu is connected.']
          : session?.running
            ? zh ? ['游戏正在运行。'] : ['The game is running.']
            : launch.action === 'checking' || (!mods.ready && mods.loading)
              ? zh ? ['正在检查游戏，', '稍等一下。'] : ['Checking the game.']
              : news
                ? news.headline
              : blocked > 0 && launch.pluginIssue
                ? zh ? [`有 ${blocked} 个模组`, `${launch.pluginIssue.effect}。`] : [`${blocked} of your mods`, `${launch.pluginIssue.effect}.`]
                : officialOnly
                  ? attention
                  : guide.open && !guide.modsOn
                  ? zh ? ['欢迎使用星枢，', '还差几步就好。'] : ['Welcome.', 'A few steps to go.']
                  : standing > 0
                    ? zh ? ['一切就绪，', `${standing} 个模组已经待命。`] : ['All set.', `${counted(standing, 'mod is', 'mods are')} standing by.`]
                    : zh ? ['一切就绪，', '这次不带模组。'] : ['All set', 'for a vanilla launch.'];

  // -- 等你处理的事：只有真有事才出现，而且能当场办的就当场办 ----------------
  const todos: Array<Omit<LaunchNote, 'line' | 'note'> & { note: ReactNode; pass?: { label: string; run: () => void } }> = [];
  // 停用着的不提：本来就没在用，也没有什么要玩家处理。
  const paused = mods.mine.filter((item) => item.enabled && item.paused);
  const stopped = paused.map((item) => item.name);
  const updating = zh ? '更新中' : 'Updating';
  // 游戏开着时文件不能动，等退出以后再点。
  const running = launch.action === 'running';
  const quitFirst = zh ? '退出游戏后即可更新。' : 'Quit the game to update.';
  if (!installationId && !launch.target.busy && !guide.open) {
    todos.push({
      key: 'game',
      title: zh ? '尚未找到游戏' : 'Game not found yet',
      note: zh ? '星枢需要知道《吉星派对》的安装位置，选择一次后会自动记住。' : 'XingShu needs to know where Astral Party is installed.',
      action: zh ? '选择游戏位置' : 'Pick the game folder',
      run: () => launch.setLocationOpen(true),
    });
  }
  if (error) todos.push(error);
  if (conflict && stuck) todos.push(conflict);
  if (skipped) todos.push(skipped);
  if (plugin && (blocked > 0 || officialOnly)) todos.push(plugin);
  if (newer) todos.push(newer);
  // 只提醒一次：停用了就没有了，选择保留的不再问。
  const loaders = mods.loadersToAsk;
  if (loaders.length > 0 && !guide.open) {
    const working = mods.pendingKey === LOADERS_KEY;
    const [stop, stopping] = zh ? ['停用', '停用中'] : ['Turn off', 'Turning off'];
    todos.push({
      key: 'loaders',
      title: zh ? '游戏还会加载其他插件' : 'Another plugin loads with the game',
      note: running
        ? zh ? '退出游戏后即可停用。' : 'Quit the game to turn it off.'
        : zh
          ? `文件是 ${fileNames(loaders, true)}。与星枢同时使用，可能导致功能重复或闪退。`
          : `The file is ${fileNames(loaders, false)}. Using it with XingShu can double up features or crash the game.`,
      action: working ? stopping : stop,
      words: [stop, stopping],
      waiting: working,
      locked: running,
      run: () => void mods.moveLoaders(loaders, false),
      pass: { label: zh ? '保留' : 'Keep it', run: mods.keepLoaders },
    });
  }
  if (launch.uidMismatch && !altRunning) {
    todos.push({
      key: 'uid',
      title: zh ? '游戏与星枢登录的游戏账号不一致' : 'Game and XingShu use different game accounts',
      note: zh ? '这样看不到队友的手牌和自己的战绩，请切换为同一个游戏账号。' : 'Teammates’ hands and your own stats stay hidden until both use the same account.',
      action: zh ? '查看账号' : 'View accounts',
      run: () => navigate(`/player/accounts?platform=${launch.target.channel}`),
    });
  }
  if (handsOut) {
    todos.push({
      key: 'hands',
      title: zh ? '还看不到队友的手牌' : 'Teammates’ hands cannot be shown yet',
      note: handsOut.expired
        ? zh ? '游戏账号的登录过期了，重新登录后，合作局里会再次显示。' : 'The game account sign-in expired. Sign in again to see them in co-op.'
        : zh ? '“手牌监视”已启用，还要登录游戏账号，合作局里才会显示。' : 'Hand Monitor is on, but it needs a game account sign-in to work in co-op.',
      action: zh ? '前往设置' : 'Set it up',
      run: () => navigate('/hands'),
    });
  }
  if (launch.componentUpdate) {
    const working = mods.installingCore;
    const now = zh ? '立即更新' : 'Upgrade now';
    const readapt = launch.needsAdapting ? readaptWords(zh, working) : null;
    const note = running
      ? quitFirst
      : readapt
        ? readapt.note
        : zh
          ? `当前安装的是 ${launch.installedComponentVersion ?? '旧版'}，更新约需半分钟。${pluginNews(mods.newInPlugin, true)}`
          : `Installed: ${launch.installedComponentVersion ?? 'older'}. ${pluginNews(mods.newInPlugin, false)}`.trim();
    todos.push({
      key: 'plugin-update',
      title: readapt?.title ?? (zh
        ? `星枢插件有新版本${launch.availableComponentVersion ? ` ${launch.availableComponentVersion}` : ''}`
        : `Plugin update${launch.availableComponentVersion ? ` ${launch.availableComponentVersion}` : ''} available`),
      // 暂停的模组更新后就有结果，是同一件事，不另列一条。
      note: stopped.length ? <Sentences texts={[note, pausedAfter('', stopped, launch.pausedUntil, zh)]} zh={zh} /> : note,
      action: working ? updating : now,
      words: [now, updating],
      waiting: working,
      locked: running,
      run: () => void mods.installCore(),
    });
  }
  // 当场更新，不用先去模组页再找一遍。
  const updates = mods.mine.filter((item) => item.hasUpdate);
  if (updates.length > 0) {
    const names = someNames(updates.map((item) => item.name), zh, 3);
    const working = updates.some((item) => item.key === mods.pendingKey);
    const choice = versionChoicePrompt(updates, zh);
    const now = choice?.action ?? (updates.length === 1 ? (zh ? '更新' : 'Update') : zh ? '全部更新' : 'Update all');
    todos.push({
      key: 'mod-updates',
      title: choice?.title ?? (
        updates.length === 1
          ? zh ? `“${names}”有新版本 ${updates[0].version}` : `“${names}” ${updates[0].version} is out`
          : zh ? `${updates.length} 个模组有新版本` : `${updates.length} mods have updates`),
      note: running
        ? quitFirst
        : choice
          ? zh ? '需要选择版本的模组会保留原来的文件。' : 'Mods awaiting your choice keep their current files.'
          : updates.length === 1
          ? zh ? `当前安装的是 ${updates[0].installedVersion ?? '旧版'}。` : `Installed: ${updates[0].installedVersion ?? 'older'}.`
          : zh ? `${names}。` : `${names}.`,
      action: working ? updating : now,
      words: [now, updating],
      waiting: working,
      locked: running,
      run: () => void mods.updateAll(),
    });
  }
  const unfit = mods.mine.filter((item) => item.adaptation);
  if (unfit.length > 0) {
    todos.push({
      key: 'mod-adapt',
      title:
        unfit.length === 1
          ? zh ? `“${unfit[0].name}”需重新适配` : `“${unfit[0].name}” needs re-adapting`
          : zh ? `${unfit.length} 个模组需重新适配` : `${unfit.length} mods need re-adapting`,
      note: unfit.length === 1 ? unfit[0].adaptation ?? '' : zh ? `${someNames(unfit.map((item) => item.name), true, 3)}。` : `${someNames(unfit.map((item) => item.name), false, 3)}.`,
      action: zh ? '前往模组页' : 'Open Mods',
      run: () => navigate('/extensions/launcher', { state: { xsPick: unfit[0].key } }),
    });
  }
  if (paused.length > 0 && launch.pausedUntil === 'release') {
    todos.push({
      key: 'mod-paused',
      title: pausedTitle(stopped, zh),
      // 列着名字，只在标点处换行，不把名字拆开。
      note: <Sentences texts={[pausedNote(zh, 'release', stopped.length === 1 ? '' : someNames(stopped, zh, 3))]} zh={zh} />,
      action: zh ? '前往模组页' : 'Open Mods',
      run: () => navigate('/extensions/launcher', { state: { xsPick: paused[0].key } }),
    });
  }
  if (!isLauncherPreview && update.result?.available && update.result.release) {
    todos.push({
      key: 'app-update',
      title: zh ? `启动器有新版本 ${update.result.release.version}` : `Launcher ${update.result.release.version} is available`,
      note: zh ? `当前版本 ${update.result.currentVersion}，更新约需一分钟。` : `You are on ${update.result.currentVersion}.`,
      action: zh ? '更新启动器' : 'Update',
      run: appUpdateStore.openModal,
    });
  }

  // 更新插件、更新模组、检查冲突文件是在左边点的，进度和结果也显示在左边；开关和切换方案的显示在棋盘下面。
  const here = fromTodos(mods);
  // 事情多、窗口小的时候，左边的结果会落在看不见的地方，出来时滚过去。
  const resultRef = useRef<HTMLDivElement>(null);
  const working = Boolean(mods.progress);
  useEffect(() => {
    if (here) resultRef.current?.scrollIntoView({ block: 'nearest' });
  }, [here, mods.notice, working]);

  const todoTitle = zh
    ? todos.length === 1 ? '有一件事需要你处理' : todos.length === 2 ? '有两件事需要你处理' : `有 ${todos.length} 件事需要你处理`
    : todos.length === 1 ? 'One thing needs you' : `${todos.length} things need you`;

  // 用不了、有模组停着时，下面“需要你处理”已经写了原因和怎么办，标题下就不再说一遍。
  const explained = news?.mood === 'down' ? ['plugin-issue'] : news?.mood === 'part' ? ['mod-paused', 'plugin-update'] : [];
  // 启动出错、有冲突、这一次没带上插件时，标题已经在说那件事，这里不能还写“都会生效”。
  const unsure = launch.busy || Boolean(error || stuck || skipped) || Boolean(session?.running && !session.runtimeVersion);
  const newsRow = unsure || todos.some((todo) => explained.includes(todo.key)) ? null : news;

  return (
    <div className="xs-home" ref={home}>
      <div className="xs-home-main">
        <h1 className="xs-h1">
          {headline[0]}
          {headline[1] && (
            <>
              {zh ? <br /> : ' '}
              {headline[1]}
            </>
          )}
        </h1>

        {(newsRow || notice) && (
          <section className="xs-news" aria-label={zh ? '游戏更新说明' : 'About the game update'}>
            {newsRow && (
              <div className="xs-news-row" data-mood={newsRow.mood}>
                <i aria-hidden="true" />
                <p>{newsRow.note}</p>
                <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={read}>
                  {zh ? '知道了' : 'Got it'}
                </button>
              </div>
            )}
            {notice && (
              <div className="xs-news-row" data-mood="author">
                <i aria-hidden="true" />
                <p>
                  <strong>{zh ? `作者说明：${notice.title}` : `From the author: ${notice.title}`}</strong>
                  {notice.body && <><br />{notice.body}</>}
                </p>
                <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={readNotice}>
                  {zh ? '知道了' : 'Got it'}
                </button>
              </div>
            )}
          </section>
        )}

        {todos.length > 0 && (
          <section aria-label={zh ? '待处理' : 'To do'}>
            <h2 className="xs-h-section xs-home-section-title">{todoTitle}</h2>
            <div className="xs-rows">
              {todos.map((todo) => (
                <div key={todo.key} className="xs-row xs-home-todo">
                  <div className="xs-row-main">
                    <span className="xs-row-title">{todo.title}</span>
                    <span className="xs-row-note">
                      {typeof todo.note === 'string' ? <Halves text={todo.note} /> : todo.note}
                    </span>
                  </div>
                  <div className="xs-home-todo-acts">
                    {todo.also && (
                      <Link className="xs-btn xs-btn--quiet" to={todo.also.to}>
                        {todo.also.label}
                      </Link>
                    )}
                    {todo.pass && (() => {
                      const passOff = Boolean(todo.waiting || mods.pendingKey || launch.busy);
                      return (
                        <button
                          type="button"
                          className="xs-btn xs-btn--quiet"
                          aria-disabled={passOff || undefined}
                          onClick={() => !passOff && todo.pass!.run()}
                        >
                          {todo.pass.label}
                        </button>
                      );
                    })()}
                    <NoteButton note={todo} />
                  </div>
                </div>
              ))}
            </div>
          </section>
        )}
        {guide.open && <StartGuide modsOn={guide.modsOn} onClose={guide.close} />}
        <div className="xs-mods-status xs-home-result" aria-live="polite" ref={resultRef}>
          {here && <ModsNotices />}
        </div>

        {!guide.open && (
          <section className="xs-home-record" aria-label={zh ? '我的战绩' : 'My record'}>
            <h2 className="xs-h-section">
              <Link to="/data" className="xs-board-title xs-home-record-link" title={zh ? '查看完整数据' : 'See all data'}>
                {zh ? '我的战绩' : 'My record'}
                <Mark name="go" />
              </Link>
            </h2>
            {career ? <CareerBlock career={career} zh={zh} /> : <CareerEmpty key={account?.uid} reading={reading} onRetry={retry} />}
            {career?.last && account && <LastMatch match={career.last} uid={String(account.uid)} zh={zh} />}
          </section>
        )}
      </div>

      <ModBoard />
    </div>
  );
}
