import { useEffect, useMemo, useRef, useState } from 'react';
import { useLocation } from 'react-router-dom';
import { BookOpen, CalendarDays, ChevronDown, Gamepad2, Info, Link2, ListFilter, RefreshCw, Share2 } from 'lucide-react';
import { useTranslation } from '../../i18n';
import { characterName, gameCatalog, plainGameText } from '../../shared/gameLibrary';
import { careerTotals } from '../../shared/personalStats';
import { heroCareerResults, type CareerHero } from '../../shared/heroUsage';
import { supplementProfileForShare } from '../../shared/profileHistoryLoader';
import type { PlatformGameBinding } from '../../shared/platformAccountClient';
import {
  calendarDay, calendarRange, filteredPeriod, profilePeriod, supportsCnLookup,
  type MatchFilters, type PlayerHistory, type ProfilePeriod,
} from '../../shared/playerProfile';
import { useProfileHistory } from './useProfileHistory';
import { GameCloudAccess } from './GameCloudAccess';
import { QqBotAccessPanel } from './QqBotAccessPanel';
import { eligibleForQq } from '../../shared/qqBotProtocol';
import { ProfileMatches } from './ProfileMatches';
import { ProfileSharing } from './ProfileSharing';
import type { ShareFields } from '../../shared/profileCard';
import { openingRange, profileReturn, rememberProfileView, type ProfileSection, type ProfileView, type ShareRange } from '../../shared/profileView';
import { ActivityCalendar, dayText, HeroHeading, HeroIcon, percent, ProfileSky, ProfileTrend } from './ProfileVisuals';
import { ProfileMetrics } from './ProfileMetrics';
import './player-profile.css';

function HeroRanking({ period, careerHeroes }: { period: ProfilePeriod; careerHeroes?: CareerHero[] }) {
  const zh = useTranslation().locale === 'zh-CN';
  const lifetime = !!careerHeroes?.length;
  const ranking: CareerHero[] = lifetime ? careerHeroes
    : period.heroes.slice(0, 5).map(hero => ({ id: hero.id, fightCount: hero.matches }));
  if (!ranking.length) return null;
  return <section className="pp-section pp-ranking">
    <HeroHeading career={lifetime} />
    <ol className="pp-ranks">
      {ranking.map((hero, index) => {
        const { id, fightCount } = hero;
        const result = heroCareerResults(hero);
        return <li key={id}>
          <div className="pp-rank-portrait"><HeroIcon id={id} /><span className="pp-place">{index + 1}</span></div>
          <div className="pp-rank-info">
            <b>{characterName(id)}</b>
            <small className="pp-rank-count">
              <span>{fightCount}{zh ? ' 场' : ' played'}{result && (' · ' + result.wins + (zh ? ' 胜' : ' wins'))}</span>
              {result && result.matches !== fightCount &&
                <span>{zh ? '已结算 ' + result.matches + ' 场' : result.matches + ' completed'}</span>}
            </small>
            <div className="pp-bar"><i style={{ width: (100 * fightCount / ranking[0].fightCount) + '%' }} /></div>
          </div>
          {lifetime && <span className="pp-rank-rate">{result ? percent(result.wins, result.matches) : '—'}
            <small>{zh ? '生涯胜率' : 'Career win rate'}</small></span>}
        </li>;
      })}
    </ol>
    <p className="pp-note">{lifetime
      ? <>
        {zh ? '按生涯出场次数排名，胜率仅计已结算的对局。'
          : 'Ranked by career appearances. Only completed games count toward win rates.'}
        {ranking.some(hero => hero.winCount == null) && (zh ? '「—」表示暂无胜负数据。' : ' A dash means results are unavailable.')}
      </>
      : (zh ? '暂无角色生涯场次，按所选时段的星枢记录排名。' : 'Career counts unavailable. Ranked by records in the selected period.')}</p>
  </section>;
}

interface ProfileProps {
  displayName: string;
  initiallyExpanded?: boolean;
  restored?: ProfileView;
  remember?: (view: ProfileView) => void;
}

const defaultShareFields: ShareFields = {
  gameNick: true, gameUid: true, name: false, results: true, heroes: false, calendar: false,
};

export function Dashboard({ history: loaded, displayName, initiallyExpanded = false, cn, updating, binding, partial, restored,
  remember, preference, fieldPreference, viaBot, qqSummaryOnly }: ProfileProps & {
  history: PlayerHistory; cn: boolean; updating: boolean; binding: PlatformGameBinding; partial?: boolean;
  viaBot?: boolean;
  qqSummaryOnly?: boolean;
  preference?: [ShareRange | undefined, (next: ShareRange) => void];
  fieldPreference?: [ShareFields, (next: ShareFields) => void];
}) {
  const zh = useTranslation().locale === 'zh-CN';
  const [lookup, setLookup] = useState<{ source: PlayerHistory; merged?: PlayerHistory }>();
  const history = lookup?.source === loaded && lookup.merged ? lookup.merged : loaded;
  const today = calendarDay(new Date());
  const years = useMemo(() => [...new Set(history.records.map(m => new Date(m.time).getFullYear()))], [history]);
  // A local preview may contain only old games. Follow the newest records
  // until the user chooses a period, including an explicit "last 365 days".
  const [chosenYear, setYear] = useState<number | null | undefined>(restored?.year);
  const missingYear = chosenYear != null && !years.includes(chosenYear);
  const year = chosenYear === undefined || missingYear
    ? (history.records.length && calendarDay(new Date(history.records[0].time)) < today - 364 ? years[0] : undefined)
    : chosenYear ?? undefined;
  const [selected, setSelected] = useState(restored?.selected);
  const [filters, setFilters] = useState<MatchFilters>(restored?.filters ?? {});
  const [expanded, setExpanded] = useState(restored?.expanded ?? initiallyExpanded);
  const [page, setPage] = useState(restored?.page ?? 0);
  const [jump, setJump] = useState<ProfileSection | undefined>(restored?.section ?? (initiallyExpanded ? 'list' : undefined));
  const list = useRef<HTMLElement>(null);
  const trend = useRef<HTMLElement>(null);
  const panel = useRef<HTMLElement>(null);
  const shareAction = useRef<HTMLButtonElement>(null);
  const [shareView, setShareView] = useState(restored?.preview);
  const standalone = useState<ShareRange | undefined>(restored?.range);
  const standaloneFields = useState<ShareFields>(restored?.fields ?? defaultShareFields);
  const [range, setRange] = preference ?? standalone;
  const [fields, setFields] = fieldPreference ?? standaloneFields;
  const gameNick = plainGameText(history.name || '').trim() || plainGameText(binding?.gameNick || '').trim();
  const { start, end } = calendarRange(today, year);
  const period = useMemo(() => profilePeriod(history.records, gameCatalog.modes, start, end), [history, start, end]);
  // Collapsing clears the controls so opening a day never revives a hidden filter.
  const scope = useMemo(() => filteredPeriod(period, gameCatalog.modes, selected, expanded ? filters : {}),
    [period, selected, expanded, filters]);
  const { stats, days } = period;
  const favorite = history.careerHeroes?.[0]?.id ?? period.heroes[0]?.id;
  function openMatches() {
    setExpanded(true);
    setJump('list');
  }
  function rememberReplay(section: ProfileSection) {
    remember?.({ year: year ?? null, selected, filters, expanded, page, section, range, fields, preview: shareView });
  }
  const source = viaBot && !qqSummaryOnly ? (history.source === 'combined'
    ? (zh ? '本机记录与 QQ Bot 只读战绩' : 'Local and read-only QQ Bot records')
    : (zh ? 'QQ Bot 只读战绩' : 'Read-only QQ Bot records')) : {
    combined: zh ? '本机与云端已保存记录' : 'Saved on device and in cloud',
    cloud: zh ? '云端已保存记录' : 'Saved in cloud',
    local: zh ? '本机已保存记录' : 'Saved on device',
    public: zh ? '近期公开战绩' : 'Recent public matches',
  }[history.source];
  const recordsSource = source + (history.includesPublic ? (zh ? ' + 近期公开战绩' : ' + recent public matches') : '');
  const sourceLabel = qqSummaryOnly
    ? (history.records.length ? recordsSource + ' · ' : '') + (zh ? 'QQ Bot 提供生涯或角色统计' : 'Career or hero stats from QQ Bot')
    : recordsSource;
  const career = careerTotals(history.career);
  const counts = useMemo(() => days.map(day => day.count), [days]);
  // Reconcile before committing the new view so the displayed selections,
  // results and share preview always describe the same rows.
  if (missingYear) setYear(undefined);
  const missingDay = selected != null && !days[selected - start]?.count;
  if (missingDay) { setSelected(undefined); setPage(0); }
  const missingHero = filters.hero && !period.heroes.some(h => String(h.id) === filters.hero);
  const missingMode = filters.mode && !stats.byMode.some(m => String(m.id) === filters.mode);
  // Never substitute a wider scope for one the user was about to copy.
  // Keep the field choices, but require a new preview after an implicit reset.
  const sharing = shareView?.start === start && shareView.end === end
    && !missingYear && !missingDay && !missingHero && !missingMode;
  // The normal load already checks lifetime totals. Only an explicit share
  // action can retry a partial result, and it updates both views together.
  const checkingCareer = !updating && sharing && fields.results && lookup?.source === loaded && !lookup.merged;
  useEffect(() => {
    if (!checkingCareer) return;
    const controller = new AbortController();
    const finish = (merged: PlayerHistory) => {
      if (!controller.signal.aborted) setLookup({ source: loaded, merged });
    };
    void supplementProfileForShare(binding, loaded, controller.signal).then(finish, () => finish(loaded));
    return () => controller.abort();
  }, [checkingCareer, binding, loaded]);
  // Only an explicit navigation action can move focus. Remounts during
  // refresh, a new filter or a new share hash must not scroll the page.
  useEffect(() => {
    if (!jump || updating || (jump === 'card' && checkingCareer)) return;
    // Both app shells reset scrolling on a route change. Restore the
    // section after the parent effects, including an immediate cache hit.
    const frame = requestAnimationFrame(() => {
      const target = jump === 'list' ? list.current : jump === 'trend' ? trend.current : panel.current;
      target?.focus({ preventScroll: true });
      target?.scrollIntoView({ block: 'start', behavior: 'instant' });
      setJump(undefined);
    });
    return () => cancelAnimationFrame(frame);
  }, [jump, updating, checkingCareer]);
  if (shareView && !sharing) setShareView(undefined);
  if (missingHero || missingMode || missingYear) {
    setFilters(missingYear ? {} : { ...filters, hero: missingHero ? '' : filters.hero, mode: missingMode ? '' : filters.mode });
    setPage(0);
  }
  function changeFilters(next: MatchFilters, day: number | undefined) {
    setYear(year ?? null);
    setFilters(next);
    setSelected(day);
    setPage(0);
    if (!sharing || !(day != null || next.hero || next.mode || next.outcome)) return;
    // Dropping just one condition can widen a still-valid filtered card.
    // Require reopening it instead of leaving that larger preview copyable.
    if (range === 'filtered' && ((selected != null && day == null) ||
        (filters.hero && !next.hero) || (filters.mode && !next.mode) || (filters.outcome && !next.outcome))) {
      setShareView(undefined);
    }
    setRange('filtered');
  }
  return <>
    <section className="pp-section pp-overview">
      <header>
        <ProfileSky />
        <div className="pp-identity">
          <div className="pp-avatar" aria-hidden="true" title={favorite ? characterName(favorite) : undefined}>
            {favorite ? <HeroIcon id={favorite} /> : <Gamepad2 size={30} />}
          </div>
          <div>
            <h2>{gameNick || (zh ? '游戏战绩' : 'Game record')}
              {history.level != null && <span>Lv.{history.level}</span>}
            </h2>
            <p className="pp-note">
              {sourceLabel}
              {history.records.length !== stats.total && (zh ? ' · 共收录 ' + history.records.length + ' 场' : ' · ' + history.records.length + ' matches on file')}
            </p>
          </div>
        </div>
        <div className="pp-controls">
          <select aria-label={zh ? '统计时段' : 'Period'} value={year ?? ''} onChange={e => {
            setYear(Number(e.target.value) || null);
            setSelected(undefined);
            setFilters({});
            setPage(0);
            setShareView(undefined);
          }}>
            <option value="">{zh ? '近 365 天' : 'Last 365 days'}</option>
            {years.map(y => <option key={y} value={y}>{y}{zh ? ' 年' : ''}</option>)}
          </select>
          {!!stats.total && <button type="button" className="pp-button" onClick={openMatches}>
            <ListFilter size={15} />{zh ? '查看对局' : 'View matches'}
          </button>}
          <button type="button" ref={shareAction} className="pp-button pp-share-action"
            onClick={() => {
              if (sharing) { setShareView(undefined); setJump(undefined); return; }
              const willLookupCareer = !!(partial && cn && binding?.gameUid && !career && history.source !== 'public' &&
                !history.includesPublic && lookup?.source !== loaded);
              if (willLookupCareer) setLookup({ source: loaded });
              if (!willLookupCareer) {
                setRange(openingRange(range, scope !== period, !!(career || history.careerHeroes?.length)));
              }
              setShareView({ start, end });
              setJump('card');
            }}
            disabled={updating || (!stats.total && !career && !history.careerHeroes?.length)} aria-expanded={sharing && !updating}>
            <Share2 size={15} />{binding ? (zh ? '分享名片' : 'Share card') : (zh ? '名片预览' : 'Preview card')}
          </button>
        </div>
      </header>
      <ProfileMetrics total={stats.total} wins={stats.wins} decided={stats.decided} best={stats.longestWinStreak}
        active={period.active} overview={{ career, loading: !career && (checkingCareer || updating) }} />
      <details className="pp-rules pp-note">
        <summary>
          <span>{stats.firstTime != null && stats.lastTime != null &&
            <>{zh ? '星枢记录 ' : 'XingShu records '}{dayText(calendarDay(new Date(stats.firstTime)))} — {dayText(calendarDay(new Date(stats.lastTime)))}</>}
            {!career && !checkingCareer && !updating && (zh ? ' 暂未取得生涯统计。' : ' Career totals unavailable.')}
          </span>
          <span><Info size={14} />{zh ? '统计说明' : 'How stats work'}<ChevronDown size={14} /></span>
        </summary>
        <p>{zh ? '生涯总数据不受时段限制。星枢记录按本地日期统计，空白日期可能缺少记录。个人 PVP 第一名算胜。组队竞技、新手、对战练习、单人对战及其他结果未知的对局会打断连胜，不计入星枢记录胜率。'
          : 'Career totals cover all dates. Recorded matches use local dates and some days may be incomplete. First place wins individual PvP. Team PvP, tutorials, PvP practice, solo PvP and other matches with unknown results break streaks and are excluded from the recorded win rate.'}</p>
      </details>
    </section>
    {sharing && checkingCareer && <p className="pp-section" role="status">{zh ? '正在读取生涯统计…' : 'Loading career stats…'}</p>}
    {sharing && !updating && !checkingCareer && <ProfileSharing panelRef={panel} onReplay={() => rememberReplay('card')}
      range={openingRange(range, scope !== period, !!(career || history.careerHeroes?.length))} setRange={setRange}
      career={career} careerHeroes={history.careerHeroes} gameNick={gameNick}
      fields={fields} setFields={setFields}
      binding={binding} viaBot={viaBot} cn={cn} period={period} scope={scope} displayName={displayName} close={() => {
        setShareView(undefined);
        shareAction.current?.focus({ preventScroll: true });
        shareAction.current?.scrollIntoView({ block: 'nearest' });
      }} />}
    {!stats.total ? <>
      {history.careerHeroes?.length && <HeroRanking period={period} careerHeroes={history.careerHeroes} />}
      <p className="pp-section">{zh ? '这段时间没有对局记录，试试其他年份。' : 'No records for this period. Try a different year.'}</p>
    </> : <>
      <div className="pp-highlights">
        <ActivityCalendar start={start} counts={counts} results={days} selected={selected}
          select={day => {
            changeFilters(expanded ? filters : {}, selected === day ? undefined : day);
            if (selected !== day) openMatches();
          }} />
        <ProfileTrend trendRef={trend} onReplay={() => rememberReplay('trend')}
          form={stats.recentForm} heroIds={stats.recentHeroIds} replayIds={cn ? stats.recentReplayIds : undefined} />
        <HeroRanking period={period} careerHeroes={history.careerHeroes} />
      </div>
      <ProfileMatches ref={list} page={page} setPage={setPage} onReplay={() => rememberReplay('list')}
        period={period} day={selected} clearDay={() => changeFilters(filters, undefined)}
        items={scope.matches} filters={filters} setFilters={next => changeFilters(next, selected)}
        expanded={expanded} toggle={() => {
          if (expanded) changeFilters({}, selected);
          setExpanded(!expanded);
        }} cn={cn} />
    </>}
  </>;
}

interface PlayerProfileProps extends ProfileProps {
  owner: string;
  bindings: PlatformGameBinding[];
  selected?: string;
  select: (id: string) => void;
  manage: () => void;
}

function BoundProfile({ bindings, binding, select, manage, ...props }: PlayerProfileProps & { binding: PlatformGameBinding }) {
  const zh = useTranslation().locale === 'zh-CN';
  const { history, failure, loading, updating, refresh, cooldown, partial, cloudStatus, qqStatus,
    qqSummaryOnly, retryQqProfile } = useProfileHistory(binding);
  // A provisional local preview may be missing the return date or hero.
  // Restore filters only after the combined result has arrived.
  const [restore, setRestore] = useState(props.restored);
  const restoring = !!restore && (updating || loading);
  useEffect(() => {
    if (restore && !restoring && history) setRestore(undefined);
  }, [restore, restoring, history]);
  // Keep privacy choices while a refresh temporarily unmounts the dashboard.
  // Changing the owner or binding resets both choices.
  const preference = useState<ShareRange | undefined>(props.restored?.range);
  const fieldPreference = useState<ShareFields>(props.restored?.fields ?? defaultShareFields);
  const messages = {
    unverified: zh ? '此绑定尚未核验，且该渠道不支持公开查询。核验前不会读取私人战绩。' : 'This link is unverified and the channel has no public lookup. Private records are unavailable.',
    global: zh ? '该渠道没有可用的公开战绩。请在启动器中同步该账号，并在客户端查看本机记录。' : 'Public matches are unavailable for this channel. Sync and view local matches in the launcher.',
    identity: zh ? '当前没有可展示的战绩，请检查所选游戏账号和云端授权。' : 'No records available. Check the selected game account and cloud access.',
    network: zh ? '暂时无法读取战绩，请稍后刷新，或检查绑定的游戏 UID。' : 'Cannot load matches. Retry later or check your game UID.',
    limit: zh ? '查询过于频繁，请稍后刷新。' : 'Too many requests. Try again later.',
    empty: zh ? '该账号还没有可用的对局记录。完成对局并同步后再来看看。' : 'No matches available. Play a match and sync your data.',
  };
  return <div className="pp-root">
    <header className="pp-switch">
      <label>
        <Gamepad2 size={18} />
        <select value={binding.id} onChange={e => select(e.target.value)} aria-label={zh ? '选择游戏账号' : 'Game account'}>
          {bindings.map(item => <option key={item.id} value={item.id}>
            {item.isPrimary ? '★ ' : ''}{item.gameNick ? plainGameText(item.gameNick) + ' · ' : ''}{item.platformLabel || item.platform} · UID {item.gameUid}
          </option>)}
        </select>
      </label>
      <div className="pp-controls">
        <button type="button" className="pp-button" onClick={refresh} disabled={loading || updating || cooldown > 0}>
          <RefreshCw size={14} />{updating ? (zh ? '更新中…' : 'Updating…') : (zh ? '刷新' : 'Refresh')}
          {cooldown > 0 && !loading && !updating && ' (' + cooldown + 's)'}
        </button>
        <button type="button" className="pp-button" onClick={manage}>
          <Link2 size={15} />{zh ? '管理绑定' : 'Manage'}
        </button>
      </div>
    </header>
    {eligibleForQq(binding) && <QqBotAccessPanel binding={binding} isZh={zh} qqStatus={qqStatus}
      qqSummaryOnly={qqSummaryOnly} onRetryProfile={retryQqProfile} retrySeconds={cooldown} compact />}
    {cloudStatus && <GameCloudAccess isZh={zh} uid={binding.gameUid} status={cloudStatus} />}
    {binding.verified !== true && supportsCnLookup(binding.platform) && <div className="pp-note" style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap', gap: 10 }}>
      <span>{zh ? '该绑定尚未核验，仅展示近期公开战绩，不读取本机或云端私人记录。请在绑定管理页登录游戏云端后点击「核验绑定」。'
        : 'Unverified game account. Only recent public matches are shown. Sign in to Game Cloud in Manage Bindings and click Verify.'}</span>
      <button type="button" className="pp-button" onClick={manage}>
        <Link2 size={14} />{zh ? '前往核验绑定' : 'Verify binding'}
      </button>
    </div>}
    {partial && history && <p className="pp-note" role="status">{zh ? '部分战绩未读取成功，以下统计和分享仅包含已获取的记录。' : 'Some records are unavailable. Stats and sharing only include the loaded matches.'}</p>}
    {(loading || (restoring && updating)) && <div role="status" className="pp-section pp-empty">{zh ? '正在读取战绩…' : 'Loading matches…'}</div>}
    {failure && <div role="status" className="pp-section pp-empty"><BookOpen />{messages[failure]}</div>}
    {!restoring && history && (history.records.length || history.career || history.careerHeroes?.length) ? <Dashboard {...props}
      restored={restore} preference={preference} fieldPreference={fieldPreference} binding={binding} history={history} updating={updating}
      partial={partial} viaBot={qqStatus === 'active'} qqSummaryOnly={qqSummaryOnly} cn={supportsCnLookup(binding.platform)} /> : null}
  </div>;
}

export function PlayerProfile(props: PlayerProfileProps) {
  const zh = useTranslation().locale === 'zh-CN';
  const entry = useLocation().key;
  const returning = props.selected ? undefined : profileReturn(entry, props.owner, props.bindings);
  const binding = props.bindings.find(b => b.id === (props.selected ?? returning?.id))
    ?? props.bindings.find(b => b.isPrimary) ?? props.bindings[0];
  if (!binding) return <div className="pp-root">
    <section className="pp-section pp-empty">
      <CalendarDays />
      <h2>{zh ? '点亮你的战绩日历' : 'Start your match calendar'}</h2>
      <p>{zh ? '绑定游戏 UID 后，可查看每日对局、常用角色和近期走势。' : 'Link a game UID to see daily matches, favorite heroes and recent form.'}</p>
      <button type="button" className="xp-btn-primary" onClick={props.manage}>
        <Link2 size={16} />{zh ? '绑定游戏账号' : 'Link game account'}
      </button>
    </section>
  </div>;
  return <BoundProfile key={JSON.stringify([props.owner, binding.id, binding.platform, binding.gameUid, binding.verified])}
    {...props} binding={binding} restored={returning?.view}
    remember={view => rememberProfileView(entry, props.owner, binding, view)} />;
}
