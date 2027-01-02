import { lazy, Suspense, useState } from 'react';
import { Link } from 'react-router-dom';
import { gameCatalog, isPreviewCharacter } from '../../shared/gameLibrary';
import { plainRichGameName } from '../../shared/richGameName';
import { openExternalUrl } from '../../shared/runtime';
import { CareerBlock, CareerEmpty, LastMatch } from './CareerBlock';
import { EntryGlyph, Mark } from './Glyph';
import type { PageGlyph } from './glyphPaths';
import { useLaunch, useWatchGame } from './launchController';
import { STATS_WEB_URL, useCareer, useHotHeroes, type HotHeroes } from './useHomeStats';
import './catalog.css';

const SceneCell = lazy(() => import('./scenes/SceneCell'));

/**
 * “数据”和“工具与记录”两页：都是目录，一格一件事，图形加名字，下面一句说点进去能做什么。
 * 图鉴的四本单独画成 2×2 的棋盘格。
 */

interface Entry {
  glyph: PageGlyph;
  to?: string;
  run?: () => void;
  zh: string;
  en: string;
  noteZh: string;
  noteEn: string;
  /** 不是在这个窗口里打开的，把会发生什么写在右端，一直看得见。 */
  actionZh?: string;
  actionEn?: string;
  /** 这一项有事要处理：说明换成那件事，前面加黄色小方点。 */
  alert?: boolean;
}

function Catalog({ entries, zh, four }: { entries: Entry[]; zh: boolean; four?: boolean }) {
  return (
    <ul className={four ? 'xs-cat xs-cat--four' : 'xs-cat'}>
      {entries.map((entry) => {
        const body = (
          <>
            <span className="xs-cat-art" aria-hidden="true">
              <EntryGlyph name={entry.glyph} />
            </span>
            <span className="xs-cat-text">
              <span className="xs-cat-name">
                {zh ? entry.zh : entry.en}
                {entry.to && <Mark name="go" />}
              </span>
              <span className="xs-cat-note" data-alert={entry.alert || undefined}>
                {entry.alert && <span className="xs-preset-mark" aria-hidden="true" />}
                {zh ? entry.noteZh : entry.noteEn}
              </span>
            </span>
            {entry.actionZh && <span className="xs-cat-out">{zh ? entry.actionZh : entry.actionEn}</span>}
          </>
        );
        return (
          <li key={entry.zh}>
            {entry.to ? (
              <Link to={entry.to} className="xs-cat-item">
                {body}
              </Link>
            ) : (
              <button type="button" className="xs-cat-item" onClick={entry.run}>
                {body}
              </button>
            )}
          </li>
        );
      })}
    </ul>
  );
}

interface Book {
  glyph: PageGlyph;
  to: string;
  zh: string;
  en: string;
  count: number;
  noteZh: string;
  noteEn: string;
}

/** 收录了多少，和图鉴各页标题里说的是同一个数。 */
const counts = {
  characters: gameCatalog.characters.filter((character) => !isPreviewCharacter(character)).length,
  cards: gameCatalog.cards.length,
  chips: ((gameCatalog as unknown as { chips?: unknown[] }).chips ?? []).length,
  maps: (gameCatalog.maps as Array<{ name?: string; image?: string; galleryTypes?: unknown[] }>).filter((map) => map.name && map.image && map.galleryTypes?.length).length,
};

const BOOKS: Book[] = [
  { glyph: 'characters', to: '/player/characters', zh: '角色', en: 'Characters', count: counts.characters, noteZh: '技能、成长、羁绊、皮肤和档案', noteEn: 'Skills, growth, bond, skins and profile' },
  { glyph: 'cards', to: '/player/cards', zh: '卡牌', en: 'Cards', count: counts.cards, noteZh: '每张卡的效果、费用和异画', noteEn: 'Effect, cost and alternate art' },
  { glyph: 'chips', to: '/player/chips', zh: '筹码', en: 'Chips', count: counts.chips, noteZh: '筹码的品质和效果', noteEn: 'Tiers and effects' },
  { glyph: 'maps', to: '/player/maps', zh: '地图与场地', en: 'Maps', count: counts.maps, noteZh: '每张地图的玩法和场地效果', noteEn: 'Rules and field effects' },
];

function Codex({ zh }: { zh: boolean }) {
  return (
    <div className="xs-chk">
      {BOOKS.map((book) => (
        <Link key={book.to} to={book.to} className="xs-chk-cell">
          <EntryGlyph name={book.glyph} />
          <span>
            <strong>
              {zh ? book.zh : book.en}
              {book.count > 0 && <i>{book.count}</i>}
            </strong>
            <span>{zh ? book.noteZh : book.noteEn}</span>
          </span>
          <Mark name="go" />
        </Link>
      ))}
      {/* 小场景的画法是单独一包，先留好位置。 */}
      <Suspense fallback={<span className="xs-chk-cell xs-chk-cell--wide" />}>
        <SceneCell zh={zh} />
      </Suspense>
    </div>
  );
}

/** 数据页右栏下半：最近 7 天全服出场最多的五个角色。条的长短是和第一名比出来的。 */
function HotHeroesBlock({ hot, zh }: { hot: HotHeroes; zh: boolean }) {
  const top = Math.max(...hot.heroes.map((hero) => hero.pickRate), 0.1);
  const first = hot.heroes[0];
  return (
    <section className="xs-hot" aria-labelledby="xs-hot-title">
      <h2 className="xs-h-section" id="xs-hot-title">
        {zh ? '近期热门角色' : 'Who everyone is playing'}
      </h2>
      <p className="xs-hot-lead">
        {zh
          ? `最近 ${hot.days} 天${hot.matches > 0 ? `全服 ${hot.matches.toLocaleString()} 局中` : '全服对局中'}，“${first.name}”出场最多。`
          : `${first.name} is the most picked across ${hot.matches > 0 ? `${hot.matches.toLocaleString()} matches` : 'all matches'} in the last ${hot.days} days.`}
      </p>
      <ol className="xs-hot-list">
        {hot.heroes.map((hero, index) => (
          <li key={hero.heroId} data-first={index === 0}>
            <span className="xs-hot-rank" aria-hidden="true">
              {index + 1}
            </span>
            <span className="xs-hot-name">{hero.name}</span>
            <span className="xs-hot-rate">{hero.pickRate.toFixed(1)}%</span>
            <span className="xs-hot-track" aria-hidden="true">
              <span style={{ width: `${Math.max(2, (hero.pickRate / top) * 100)}%` }} />
            </span>
          </li>
        ))}
      </ol>
      <p className="xs-muted xs-small">
        {zh ? '出场率：每 100 个上场角色中该角色的数量。' : 'Pick rate: how many of every 100 characters played were this one.'}
      </p>
    </section>
  );
}

export function DataPage() {
  const launch = useLaunch();
  const { zh, account } = launch;
  const { career, reading, retry } = useCareer(account ? Number(account.uid) || null : null);
  const { hot, loading: hotLoading } = useHotHeroes();

  const mine: Entry[] = [
    { glyph: 'matches', to: '/player/matches', zh: '对战记录', en: 'Match history', noteZh: '每一局的结果、对手和详细数据', noteEn: 'Every match with details' },
    { glyph: 'replay', to: '/player/replay', zh: '回放分析', en: 'Replay analysis', noteZh: '输入对局编号，逐轮查看一局', noteEn: 'Enter a match ID and step through it' },
    { glyph: 'profile', to: '/player/profile', zh: '玩家资料', en: 'Player profiles', noteZh: '你的收藏，也可查询其他玩家', noteEn: 'Your collection, or look up any player' },
    {
      glyph: 'ranking',
      run: () => void openExternalUrl(STATS_WEB_URL),
      zh: '全服统计',
      en: 'Global stats',
      noteZh: '角色的出场率和胜率',
      noteEn: 'Pick and win rates',
      actionZh: '在浏览器中打开',
      actionEn: 'Opens in browser',
    },
  ];

  return (
    <div className="xs-page xs-page--index">
      <div className="xs-page-main">
        <h1 className="xs-h-page">{zh ? '数据' : 'Data'}</h1>
        <section aria-label={zh ? '我的对局' : 'My matches'}>
          <h2 className="xs-h-section xs-page-section">{zh ? '对局' : 'Matches'}</h2>
          <Catalog entries={mine} zh={zh} four />
        </section>
        <section aria-label={zh ? '图鉴' : 'Codex'}>
          <h2 className="xs-h-section xs-page-section xs-page-section--chk">{zh ? '图鉴' : 'Codex'}</h2>
          <Codex zh={zh} />
        </section>
      </div>

      <aside className="xs-page-side" aria-label={zh ? '我的战绩' : 'My record'}>
        <h2 className="xs-h-section">{zh ? '我的战绩' : 'My record'}</h2>
        {career ? (
          <>
            <CareerBlock career={career} zh={zh} whose={plainRichGameName(career.name, String(account?.uid ?? ''))} />
            {career.last && account && <LastMatch match={career.last} uid={String(account.uid)} zh={zh} />}
          </>
        ) : (
          <CareerEmpty key={account?.uid} reading={reading} onRetry={retry} />
        )}
        {hot ? (
          <HotHeroesBlock hot={hot} zh={zh} />
        ) : (
          hotLoading && (
            <section className="xs-hot" aria-labelledby="xs-hot-title" aria-busy="true">
              <h2 className="xs-h-section" id="xs-hot-title">
                {zh ? '近期热门角色' : 'Who everyone is playing'}
              </h2>
              <p className="xs-hot-lead" role="status">
                {zh ? '正在读取全服最近 7 天的数据，约需几秒…' : 'Reading the last 7 days across all players, a few seconds…'}
              </p>
              <ol className="xs-hot-list xs-hot-list--wait" aria-hidden="true">
                {Array.from({ length: 5 }, (_, index) => (
                  <li key={index}>
                    <span className="xs-hot-rank">{index + 1}</span>
                    <span className="xs-hot-name" />
                    <span className="xs-hot-rate" />
                    <span className="xs-hot-track" />
                  </li>
                ))}
              </ol>
            </section>
          )
        )}
      </aside>
    </div>
  );
}

export function ToolsPage() {
  const launch = useLaunch();
  // “星枢网桥”那一格写着现在连没连上，游戏退出以后要跟着变。
  useWatchGame();
  const { zh } = launch;
  /** 悬浮球没打开的原因，写在它自己那一行里。 */
  const [ballProblem, setBallProblem] = useState('');

  const daily: Entry[] = [
    { glyph: 'room', to: '/room', zh: '星枢开房', en: 'Rooms', noteZh: '创建房间，并向朋友发送邀请', noteEn: 'Open a room and invite friends' },
    { glyph: 'spectator', to: '/spectator', zh: '星枢观战', en: 'Spectate', noteZh: '用小号观战自己的对局，查看四家手牌', noteEn: 'Watch with an alt, see all four hands' },
    { glyph: 'look', to: '/customize', zh: '游戏外观', en: 'Game look', noteZh: '更换游戏大厅背景，以及为单张手牌自定义卡面', noteEn: 'Lobby background and per-card custom artwork' },
    {
      glyph: 'ball',
      run: () => void launch.openModulePanel().then(setBallProblem),
      zh: '悬浮球',
      en: 'Floating ball',
      // 游戏开着时后端不让动模组开关，悬浮球也一样，所以不说“游戏运行时可用”。
      noteZh: ballProblem ? `未能打开悬浮球：${ballProblem}` : '置顶显示的小窗口，可启用或停用模组',
      noteEn: ballProblem ? `Could not open it: ${ballProblem}` : 'Quick mod switches',
      alert: Boolean(ballProblem),
      actionZh: '打开小窗口',
      actionEn: 'Opens a small window',
    },
  ];
  // 游戏里连着、或者有东西装不上时，不用点进去就看得到。
  const connected = Boolean(launch.session?.runtimeVersion);
  const upkeep: Entry[] = [
    {
      glyph: 'diagnose',
      to: '/diagnostics',
      zh: '检查与反馈',
      en: 'Checks & feedback',
      noteZh: launch.blocker ? launch.blocker.title : '模组未生效或游戏无法启动时，在这里检查，或者告诉作者',
      noteEn: launch.blocker ? launch.blocker.title : 'When something does not work: check it, or tell the author',
      alert: Boolean(launch.blocker),
    },
    { glyph: 'history', to: '/maintenance/transactions', zh: '安装记录', en: 'Install history', noteZh: '星枢向游戏安装过的内容，留有备份的可以撤销', noteEn: 'What was installed, and how to undo it' },
    { glyph: 'accounts', to: '/player/accounts', zh: '游戏账号', en: 'Game accounts', noteZh: '登录游戏账号，设置观战用的主账号和小号', noteEn: 'Sign in, pick your main and alt' },
    {
      glyph: 'bridge',
      to: '/bridge',
      zh: '星枢网桥',
      en: 'Bridge',
      noteZh: connected ? '已连接游戏，可查看收发的消息' : '查看星枢与游戏是否已连接，以及收发的消息',
      noteEn: connected ? 'Connected to the game right now' : 'Is XingShu connected to the game',
    },
    { glyph: 'phone', to: '/extensions/android', zh: '安卓版', en: 'Android', noteZh: '连接手机，为手机上的《吉星派对》安装星枢', noteEn: 'Install XingShu on your phone' },
    { glyph: 'plugins', to: '/tools/plugin-guide', zh: '开发插件', en: 'Write a plugin', noteZh: '使用星枢 SDK 制作自己的插件，附示例和常见问题', noteEn: 'Make your own with the XingShu SDK' },
  ];

  return (
    <div className="xs-page xs-page--index">
      <div className="xs-page-main">
        <h1 className="xs-h-page">{zh ? '工具与记录' : 'Tools & records'}</h1>
        <div className="xs-cat-pair">
          <section>
            <h2 className="xs-h-section xs-page-section">{zh ? '常用工具' : 'Everyday tools'}</h2>
            <Catalog entries={daily} zh={zh} />
          </section>
          <section>
            <h2 className="xs-h-section xs-page-section">{zh ? '检查与维护' : 'Checks & upkeep'}</h2>
            <Catalog entries={upkeep} zh={zh} />
          </section>
        </div>
      </div>
    </div>
  );
}
