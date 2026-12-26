import { useCallback, useEffect, useMemo, useRef, useState, type RefObject } from 'react';
import { Link, useLocation, useSearchParams } from 'react-router-dom';
import { useProfileHistory } from '../../../../pages/account/useProfileHistory';
import { gameCatalog } from '../../../../shared/gameLibrary';
import { usePlatformAccount, type PlatformGameBinding, type PlatformUser } from '../../../../shared/platformAccountClient';
import { calendarDay, calendarRange, filteredPeriod, profilePeriod, supportsCnLookup, type MatchFilters, type PlayerHistory } from '../../../../shared/playerProfile';
import type { ShareFields } from '../../../../shared/profileCard';
import { supplementProfileForShare } from '../../../../shared/profileHistoryLoader';
import { openingRange, profileReturn, rememberProfileView, type ProfileView, type ShareRange } from '../../../../shared/profileView';
import { plainRichGameName } from '../../../../shared/richGameName';
import { handFocus, mainSpot } from '../../focus';
import { SHAPES } from '../../shapes';
import { useShell, useZh } from '../../shell';
import { tell } from '../../tell';
import { SMALL, useMedia } from '../../useMedia';
import { useOnce } from '../../useOnce';
import { EmptyCell } from '../EmptyCell';
import { Head } from '../Head';
import { LostBindings, useLostBindings } from '../Lost';
import { toTab } from '../tabs';
import { Wait } from '../Wait';
import { AskBlock, wayOf } from './AskBlock';
import { Clauses } from '../../Clauses';
import { askOf, dateOf, fewRange, headline, leadOf, say, sumOf, yearOf } from './facts';
import { Heroes, heroRows } from './Heroes';
import { Matches } from './Matches';
import { Rate } from './Rate';
import { Share } from './Share';
import { Ten } from './Ten';
import { Who } from './Who';
import { Year } from './Year';
import './record.css';

/** 从回放退回来、离开得久了整页重读以后，焦点放回刚才那一局，页面停回原来的高度。at 是那一局的 data-replay。 */
const left = { entry: '', at: '', y: 0 };

const FIELDS: ShareFields = { gameNick: true, gameUid: true, name: false, results: true, heroes: false, calendar: false };

/** 战绩。看的是主账号，或者自己选的那个游戏账号。 */
export default function Record({ user, matches, binding: chosen, onBinding }: { user: PlatformUser; matches: boolean; binding: string; onBinding: (id: string) => void }) {
  const { gameBindings } = usePlatformAccount();
  const { key: entry } = useLocation();
  /** 刚用下拉框换过账号。下面整块重新画，焦点要放回新的下拉框。 */
  const switched = useRef(false);
  // 从回放退回来的，还看刚才那个账号、那一天。
  const back = profileReturn(entry, user.id, gameBindings);
  const binding = gameBindings.find(({ id }) => id === (chosen || back?.id)) ?? gameBindings.find(({ isPrimary }) => isPrimary) ?? gameBindings[0];
  if (!binding) return <Unbound />;
  return (
    <Bound
      key={JSON.stringify([user.id, binding.id, binding.platform, binding.gameUid, binding.verified])}
      user={user}
      bindings={gameBindings}
      binding={binding}
      entry={entry}
      back={back?.id === binding.id ? back.view : undefined}
      list={matches}
      switched={switched}
      onBinding={onBinding}
    />
  );
}

function Unbound() {
  const zh = useZh();
  const small = useMedia(SMALL);
  const [params] = useSearchParams();
  const lost = useLostBindings();
  const to = toTab(params, 'game-bindings');
  return (
    <>
      <div className="xsl-main xsr-main">
        {lost ? <LostBindings /> : (
          <Head lines={zh ? ['绑定游戏账号，', '看自己的战绩。'] : ['Link a game account', 'to see your record.']}>
            <p className="xsa-lead">{zh ? '绑定以后，这里会显示胜率、最近十局、常用角色和每天的对局。' : 'Your win rate, last ten matches, favorite characters and daily matches will show up here.'}</p>
            <div className="xsw-acts"><Link className="xs-btn xs-btn--primary" to={{ search: to }}>{zh ? '绑定游戏账号' : 'Link a game account'}</Link></div>
          </Head>
        )}
      </div>
      {!small && <aside className="xsl-side xsr-none-yet"><EmptyCell to={to} glyph={SHAPES.calendar} /></aside>}
    </>
  );
}

/** 读不到战绩：为什么、怎么办。国际服的渠道没有核验过也归在 global：网页上核验不了，核验了也看不到。 */
const FAILED = {
  global: {
    zh: ['网页上看不到', '这个渠道的战绩。', '请在星枢启动器里同步这个账号，然后在“对战记录”页查看。'],
    en: ['This platform’s record', 'is not on the web.', 'Sync this account in the XingShu launcher and open “Match history” there.'],
  },
  identity: {
    zh: ['现在没有', '可以显示的战绩。', '请检查选择的是不是这个游戏账号，以及它的登录是否已经失效。'],
    en: ['There is no record', 'to show right now.', 'Check that this is the right game account and that its sign-in still works.'],
  },
  network: {
    zh: ['战绩暂时', '没有读到。', '请检查网络连接，然后重试。'],
    en: ['Your record', 'did not load.', 'Check your connection, then try again.'],
  },
  limit: {
    zh: ['查询过于频繁，', '请稍后再试。', '服务器限制了查询次数，稍后会恢复。'],
    en: ['Too many requests.', 'Please wait.', 'The server limits how often a record can be read.'],
  },
  empty: {
    zh: ['没有查到', '这个账号的对局。', '打完一局以后再来，这里会显示你的战绩。'],
    en: ['No matches found', 'for this account.', 'Come back after a match and your record will show up here.'],
  },
} as const;

/** 没有核验过的 UID 是自己填的，填错了一直重试也读不到。 */
const CHECK_UID = ['请检查网络连接，以及绑定的 UID 是否正确，然后重试。', 'Check your connection and the linked UID, then try again.'] as const;

/** 用 QQ Bot 授权过、这一次却没有从它那里读到的，说明原因。查询太频繁的由大标题说。 */
const BOT = {
  empty: ['QQ Bot 尚未同步过这个账号的战绩。', 'The QQ Bot has not synced this account yet.'],
  unavailable: ['暂时无法读取 QQ Bot 同步的战绩，请稍后更新。', 'The QQ Bot’s copy could not be read. Please update later.'],
  denied: [
    '没有权限读取 QQ Bot 同步的战绩。请重新读取一次；仍然没有权限时，请在“游戏账号”里解除关联，再重新关联。',
    'The QQ Bot’s copy cannot be read. Load the record again; if it still fails, unlink the bot under “Game accounts” and link it again.',
  ],
} as const;

function Bound({ user, bindings, binding, entry, back, list, switched, onBinding }: {
  user: PlatformUser;
  bindings: readonly PlatformGameBinding[];
  binding: PlatformGameBinding;
  /** 历史里的这一条，从回放退回来时凭它认出来。 */
  entry: string;
  back?: ProfileView;
  /** 地址里写着直接看对局清单。 */
  list: boolean;
  switched: RefObject<boolean>;
  onBinding: (id: string) => void;
}) {
  const zh = useZh();
  const small = useMedia(SMALL);
  const { openDownload } = useShell();
  const [params] = useSearchParams();
  const { history: loaded, failure, loading, updating, partial, cloudStatus, qqStatus, qqSummaryOnly, refresh, cooldown } = useProfileHistory(binding);
  const cn = supportsCnLookup(binding.platform);
  const today = calendarDay(new Date());

  /** 打开分享时补查到的生涯总数，两边一起用。 */
  const [extra, setExtra] = useState<{ source: PlayerHistory; merged?: PlayerHistory }>();
  const history = extra && extra.source === loaded && extra.merged ? extra.merged : loaded;
  const shown = history && (history.records.length || history.career || history.careerHeroes?.length) ? history : null;

  const [chosen, setChosen] = useState<number | null | undefined>(back?.year);
  const [day, setDay] = useState(back?.selected);
  const [filters, setFilters] = useState<MatchFilters>(back?.filters ?? {});
  const [open, setOpen] = useState({ open: back?.expanded ?? list, page: back?.page ?? 0 });
  const [range, setRange] = useState<ShareRange | undefined>(back?.range);
  const [fields, setFields] = useState<ShareFields>(back?.fields ?? FIELDS);
  const [sharing, setSharing] = useState(false);

  const records = shown?.records;
  /** 只有公开的几局，画不出一整年。 */
  const few = shown?.source === 'public';
  const { year, years, gone } = useMemo(() => yearOf(records ?? [], chosen, today), [records, chosen, today]);
  // 只有几局的从最早那一局算起。不然分享出去写着“最近一年打了 10 局”，像是一年只打了这些。
  const { start, end } = few ? fewRange(records ?? [], today) : calendarRange(today, year);
  const period = useMemo(() => profilePeriod(records ?? [], gameCatalog.modes, start, end), [records, start, end]);
  const lately = useMemo(() => (year ? profilePeriod(records ?? [], gameCatalog.modes, today - 364, today) : period), [records, year, today, period]);
  const scope = useMemo(() => filteredPeriod(period, gameCatalog.modes, day, filters), [period, day, filters]);

  // 重新读到的里面没有选着的那一天、那个角色了：去掉这一条，不留一个看不见的条件。还在读的先不动。
  const lostDay = day !== undefined && !period.days[day - start]?.count;
  const lostHero = Boolean(filters.hero) && !period.heroes.some(({ id }) => String(id) === filters.hero);
  const lostMode = Boolean(filters.mode) && !period.stats.byMode.some(({ id }) => String(id) === filters.mode);
  // 只剩公开几局的时候没有日历和清单，原来的条件看不见，也去不掉。
  const hidden = few && scope !== period;
  if (shown && !updating && !loading && (gone || hidden || lostDay || lostHero || lostMode)) {
    if (gone) setChosen(undefined);
    if (hidden || lostDay) setDay(undefined);
    if (hidden) setFilters({});
    else if (lostHero || lostMode) setFilters({ ...filters, hero: lostHero ? '' : filters.hero, mode: lostMode ? '' : filters.mode });
    // 少了一个条件，正要分享的范围会变大：关掉，请人看过现在的样子再分享。
    if (sharing && range === 'filtered') setSharing(false);
  }

  /** 刚从“正在读”变成读到了的，格子依次点亮。一打开就有的不用。 */
  const waited = useRef(false);
  /** 从头到尾读完过。 */
  const whole = useRef(false);
  if (loading) {
    waited.current = true;
    whole.current = false;
  } else if (!updating) whole.current = true;
  // 第一次读、先到了一部分的时候，还不知道有没有生涯总数：大标题先不写数字，免得几秒以后换成另一个。
  const early = Boolean(updating) && waited.current && !whole.current;

  const title = useRef<HTMLHeadingElement>(null);
  const settled = useRef(false);
  /** 上一次画的时候有没有战绩。 */
  const had = useRef(false);
  // 离开得久了，回来要先核对账号，战绩清空再读一遍。位置和焦点趁页面还没有变矮记下来，读到以后放回去。
  if (had.current && !shown) {
    Object.assign(left, { entry, at: document.activeElement?.closest<HTMLElement>('[data-replay]')?.dataset.replay ?? '', y: window.scrollY });
    settled.current = false;
  }
  had.current = Boolean(shown);
  // 分享窗口跟着战绩一起没有了，读到以后不自己再弹出来。
  if (sharing && !shown) setSharing(false);

  // 从回放退回来：焦点放回刚才那一局。写着直接看清单的：到清单那里。
  useEffect(() => {
    if (!shown || settled.current) return;
    settled.current = true;
    if (left.entry === entry) {
      const { at, y } = left;
      Object.assign(left, { entry: '', at: '', y: 0 });
      // 外壳会先把焦点放在正文上，从那里接过来；人已经去了顶栏的不抢。
      if (at) handFocus(document.querySelector<HTMLElement>(`.xsr-wide [data-replay="${CSS.escape(at)}"]`), mainSpot());
      // 离开得久了要重新读一遍，页面先是矮的，路由恢复的位置会被截短。
      if (Math.abs(window.scrollY - y) > 1) window.scrollTo(0, y);
    } else if (list && !back) {
      title.current?.focus({ preventScroll: true });
      title.current?.scrollIntoView({ block: 'start' });
    }
  }, [shown, entry, list, back]);

  // 去看回放之前，把现在的样子记下来。
  const now = useRef<() => ProfileView>(null);
  now.current = () => ({ year: year ?? null, selected: day, filters, expanded: open.open, page: open.page, section: 'list', range, fields });
  const leave = useCallback((at: string) => {
    if (now.current) rememberProfileView(entry, user.id, binding, now.current());
    Object.assign(left, { entry, at, y: window.scrollY });
  }, [entry, user.id, binding]);
  // 看过回放再退回来、又换过条件的，离开时照最后的样子再记一次。没有去看过回放的不记，下次来还是从头看起。
  useEffect(() => () => {
    if (settled.current && now.current && profileReturn(entry, user.id, [binding])) rememberProfileView(entry, user.id, binding, now.current());
  }, [entry, user.id, binding]);

  const pickDay = useCallback((next: number) => setDay((old) => (old === next ? undefined : next)), []);
  const pickYear = useCallback((next: number | null) => {
    setChosen(next);
    setDay(undefined);
    setFilters({});
    setOpen({ open: false, page: 0 });
  }, []);
  const filter = useCallback((next: MatchFilters) => {
    setFilters(next);
    setOpen((old) => ({ ...old, page: 0 }));
  }, []);
  const all = useCallback(() => {
    setDay(undefined);
    setFilters({});
  }, []);
  const unfold = useCallback((next: boolean, page: number) => setOpen({ open: next, page }), []);

  const sum = useMemo(() => {
    const found = shown && sumOf(shown);
    return early && found?.from === 'kept' ? null : found;
  }, [shown, early]);
  const career = useMemo(() => (sum?.from === 'career' ? { matches: sum.matches, wins: sum.wins } : undefined), [sum]);
  // 公开的几局不管隔了多久，都数进去。
  const heroes = useMemo(() => heroRows(shown?.careerHeroes, few && records?.length
    ? profilePeriod(records, gameCatalog.modes, calendarDay(new Date(records[records.length - 1].time)), calendarDay(new Date(records[0].time)))
    : period), [shown, few, records, period]);
  const ten = useMemo(() => records?.slice(0, 10) ?? [], [records]);
  const asking = few ? askOf(binding.verified === true, cloudStatus) : null;
  // 更新的时候还没有查清楚，先照原来的写着，不让这一大块闪一下。
  const [held, setHeld] = useState(asking);
  if (asking && asking !== held) setHeld(asking);
  const ask = asking ?? (few && updating ? held : null);

  // 平常读的时候已经查过总数。只有打开分享、上次又没查全的，才再查一次。
  const lacking = Boolean(sharing && !updating && partial && cn && loaded && !career && loaded.source !== 'public' && !loaded.includesPublic && !(extra?.source === loaded && extra.merged));
  useEffect(() => {
    if (!lacking || !loaded) return;
    const stop = new AbortController();
    const done = (merged: PlayerHistory) => {
      if (!stop.signal.aborted) setExtra({ source: loaded, merged });
    };
    void supplementProfileForShare(binding, loaded, stop.signal).then(done, () => done(loaded));
    return () => stop.abort();
  }, [lacking, binding, loaded]);

  /** 这段时间没有对局，也没有生涯总数。 */
  const blank = Boolean(shown && !period.stats.total && !career && !shown.careerHeroes?.length);
  const sharable = Boolean(shown && !updating && !blank);
  const [asked, setAsked] = useState(false);
  const share = useOnce(() => {
    setAsked(blank);
    if (!sharable) return;
    const filtered = scope !== period;
    // 没有选过的先不定下来：还在补查的，查到生涯总数以后带上。
    // 上次分享的是筛选出来的、后来清掉了筛选的，不自己换成更大的范围，在窗口里请人重新选。
    setRange(filtered || range ? openingRange(range, filtered, Boolean(career)) : undefined);
    setSharing(true);
  });

  const busy = loading || updating;
  /** 自己点了更新，点的是哪个按钮：读完以后念一声。 */
  const pressed = useRef<Element | null>(null);
  const renew = () => {
    if (busy || cooldown > 0) return;
    pressed.current = document.activeElement ?? document.body;
    refresh();
  };
  const update = useOnce(renew);

  const failed = !shown && (failure === 'unverified' ? 'global' : failure ?? (loading ? undefined : 'empty'));
  const reason = failed ? FAILED[failed][zh ? 'zh' : 'en'] : null;
  /** 一局都没有读到时，还可以怎么办：核验、登录、在启动器里同步。 */
  const way = failed === 'network' || failed === 'empty' ? wayOf(askOf(binding.verified === true, cloudStatus), zh) : null;
  const last = records?.length ? calendarDay(new Date(records[0].time)) : null;
  const lines = sum ? headline(sum, zh, few) : reason ? [reason[0], reason[1]] : zh ? ['正在读取', '你的战绩。'] : ['Loading', 'your record.'];
  const lead = sum
    ? leadOf(sum, few || !records?.length ? null : { total: lately.stats.total, active: lately.active, best: lately.stats.longestWinStreak }, few ? null : last, today, zh, few)
    : [failed === 'network' && binding.verified !== true ? CHECK_UID[zh ? 0 : 1] : reason?.[2], way?.text].filter(Boolean).join(zh ? '' : ' ');
  const done = failed ? lines.join(zh ? '' : ' ') : partial ? (zh ? '有一部分对局没有读到。' : 'Some matches could not be read.') : zh ? '战绩已更新。' : 'Record updated.';
  useEffect(() => {
    const from = pressed.current;
    if (busy || !from) return;
    pressed.current = null;
    tell(done);
    // 刚按的“重试”跟着那一整块没有了的，焦点交给新画出来的清单。
    if (!from.isConnected) handFocus(title.current ?? mainSpot());
    // 只在读完的那一下念。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [busy]);

  const rate = <Rate wins={sum?.wins ?? 0} decided={sum?.decided ?? 0} fresh={Boolean(sum) && waited.current} waiting={!sum} />;
  const bot = qqStatus && qqStatus !== 'active' && qqStatus !== 'limit' ? BOT[qqStatus][zh ? 0 : 1] : '';
  /** 去“游戏账号”那一格。只是网络断了的，先请人重试；别的情况重试没有用，它才是该点的那个。 */
  const door = failed === 'identity' ? (zh ? '前往游戏账号' : 'Game accounts') : way?.button;
  const doorFirst = Boolean(door) && failed !== 'network';
  const go = door && <Link className={`xs-btn ${doorFirst ? 'xs-btn--primary' : 'xs-btn--outline'}`} to={{ search: toTab(params, 'game-bindings') }}>{door}</Link>;
  return (
    <>
      <div className="xsl-main xsr-main">
        <Head lines={lines}>
          {small && <div className="xsl-side xsr-side">{rate}</div>}
          <Who bindings={bindings} binding={binding} name={shown ? shown.name : ''} level={shown?.level} switched={switched} onChange={onBinding} />
          <p className="xsa-lead" role="status">{sum ? <Clauses text={lead} /> : lead}</p>
          <div className="xsw-acts">
            {shown && (
              <button type="button" className="xs-btn xs-btn--primary" aria-disabled={!sharable || undefined} {...share}>{zh ? '分享名片' : 'Share my card'}</button>
            )}
            {doorFirst && go}
            {failed === 'global' ? (
              <button type="button" className="xs-btn xs-btn--primary" onClick={openDownload}>{zh ? '下载启动器' : 'Get the launcher'}</button>
            ) : (
              <button type="button" className={`xs-btn ${shown || doorFirst ? 'xs-btn--outline' : 'xs-btn--primary'}`} aria-disabled={busy || cooldown > 0 || undefined} aria-busy={busy || undefined} {...update}>
                {updating ? (zh ? '正在更新…' : 'Updating…') : loading ? (zh ? '正在读取…' : 'Loading…')
                  : <>{shown || failed === 'empty' ? (zh ? '更新战绩' : 'Update') : zh ? '重试' : 'Try again'}<Wait seconds={cooldown} /></>}
              </button>
            )}
            {!doorFirst && go}
          </div>
          {asked && blank && <p className="xsr-partial" role="alert">{zh ? '这段时间没有可以分享的对局，请在下面换一个时段。' : 'There is nothing to share from this period. Choose another one below.'}</p>}
          {partial && shown && <p className="xsr-partial">{zh ? '有一部分对局没有读到，以下只统计已经读到的对局。' : 'Some matches could not be read. Everything below covers only the ones that were.'}</p>}
          {bot && <p className="xsr-partial">{bot}</p>}
        </Head>
      </div>
      {!small && <aside className="xsl-side xsr-side">{rate}</aside>}
      {shown && (
        <div className="xsr-wide">
          {ten.length > 0 && <Ten rows={ten} today={today} cn={cn} onLeave={leave} />}
          {!few && ten.length > 0 && <Year period={period} year={year} years={years} day={day} today={today} onDay={pickDay} onYear={pickYear} />}
          <div className="xsr-pair">
            {few
              ? ask && <AskBlock ask={ask} busy={busy} wait={cooldown} onUpdate={renew} />
              : ten.length > 0 && (
                <Matches
                  period={period}
                  scope={scope}
                  day={day}
                  filters={filters}
                  open={open.open}
                  page={open.page}
                  today={today}
                  cn={cn}
                  title={title}
                  onFilters={filter}
                  onAll={all}
                  onOpen={unfold}
                  onLeave={leave}
                />
              )}
            <Heroes rows={heroes} of={shown.careerHeroes?.length ? 'career' : few ? 'few' : 'period'} />
          </div>
          <Rules history={shown} career={Boolean(career)} bot={qqStatus !== 'active' ? '' : qqSummaryOnly ? 'career' : 'all'} today={today} />
        </div>
      )}
      {sharing && shown && (
        <Share
          binding={binding}
          bot={qqStatus === 'active'}
          period={period}
          scope={scope}
          career={career}
          heroes={shown.careerHeroes}
          nick={plainRichGameName(shown.name) || plainRichGameName(binding.gameNick)}
          name={user.displayName || user.username}
          few={few}
          checking={lacking}
          missed={Boolean(extra && extra.source === loaded && !career)}
          range={range ?? (career || shown.careerHeroes?.length || lacking ? 'career' : 'all')}
          fields={fields}
          onRange={setRange}
          onFields={setFields}
          onClose={() => setSharing(false)}
        />
      )}
    </>
  );
}

/** 这些数字从哪里来、怎么算的。bot 是哪些来自 QQ Bot 的只读授权：没有、只有生涯和角色、全部。 */
function Rules({ history, career, bot, today }: { history: PlayerHistory; career: boolean; bot: '' | 'career' | 'all'; today: number }) {
  const zh = useZh();
  const { records } = history;
  const few = history.source === 'public';
  // 公开查询只给总场次和胜场，不给常用角色；也有只读到了常用角色的。
  const heroes = Boolean(history.careerHeroes?.length);
  const from = records.length ? dateOf(calendarDay(new Date(records[records.length - 1].time)), today, zh) : '';
  const parts = zh
    ? [
      (career || heroes) && `${career ? (heroes ? '总场次、胜场和常用角色' : '总场次和胜场') : '常用角色'}来自游戏里的生涯统计。`,
      records.length > 0 && `${few ? '最近的对局来自公开查询' : `日历、最近十局和每一局来自星枢收录的 ${say(records.length)} 局`}，最早一局在 ${from}。`,
      bot && `${bot === 'career' ? '总场次、胜场和常用角色' : '以上资料'}通过 QQ Bot 的只读授权读取。`,
      records.length > 0 && !few && '日子按这台设备的日期分，没有颜色的日子也可能是没有收录到。',
      records.length > 0 && '个人对战里第一名算赢；组队、新手、单人和练习局没有个人名次，逐局统计时不算输赢，也会打断连胜。',
    ]
    : [
      (career || heroes) && `${career ? (heroes ? 'Total matches, wins and favorite characters' : 'Total matches and wins') : 'Favorite characters'} come from the game’s own career stats. `,
      records.length > 0 && `${few ? 'Recent matches come from the public lookup' : `The calendar and match list cover ${say(records.length)} ${records.length === 1 ? 'match' : 'matches'} on file`}, the oldest from ${from}. `,
      bot && `${bot === 'career' ? 'The totals, wins and favorite characters are' : 'All of it is'} read through the QQ Bot’s read-only access. `,
      records.length > 0 && !few && 'Days follow this device’s date, and a blank day may simply be missing. ',
      records.length > 0 && 'First place counts as a win in solo PvP; team, tutorial, solo and practice matches have no personal rank, so match by match they count as neither a win nor a loss, and they break a streak.',
    ];
  if (!parts.some(Boolean)) return null;
  return (
    <details className="xsr-rules">
      <summary>{zh ? '这些数字怎么算' : 'How these numbers work'}</summary>
      <p>{parts.filter(Boolean).join('')}</p>
    </details>
  );
}
