import { memo, useCallback, useEffect, useMemo, useRef, useState, useSyncExternalStore } from 'react';
import { Link, useLocation } from 'react-router-dom';
import { accountKey, characterName, gameCatalog } from '../../../shared/gameLibrary';
import type { PlayedMatch } from '../../../shared/gameLibrary';
import { matchModeName } from '../../../shared/matchRating';
import { matchResult, matchReviewKey, reviewedMatches, validReplayId } from '../../../shared/matchResults';
import { personalStats } from '../../../shared/personalStats';
import { cloudMatchesAccount } from '../../../shared/cloudLibrary';
import { matchMillis, newestFirst } from '../../../shared/matchTime';
import { isTauriRuntime } from '../../../shared/runtime';
import { matchReplayPath } from '../../../pages/player/replay/replayLink';
import type { OpenMatch } from '../CareerBlock';
import { Choice } from '../controls';
import { counted } from '../counted';
import { Mark } from '../Glyph';
import { useLaunch } from '../launchController';
import { usePluginGate } from '../launchNotes';
import { rowKeys } from '../ModRows';
import { useCameBack } from '../trail';
import { AccountBar } from './AccountBar';
import { LibraryGate } from './LibraryGate';
import { MatchDialog } from './MatchDialog';
import { clockWords, dayWords, ResultTile, resultWords, type MatchOutcome } from './matchWords';
import { Pager, useListTop } from './Pager';
import { RecordSide } from './RecordSide';
import { ReplayCode } from './ReplayCode';
import { useLibrary } from './useLibrary';
import './data.css';

const PAGE_SIZE = 30;
/** 本机和云端合起来，一个账号最多给这么多局，再早的不在里面。 */
const MOST = 1000;

type Filter = 'all' | 'win' | 'loss';
/** 清单现在怎么筛的、翻到哪一页。跟着账号走，换了账号从头看。 */
interface View {
  owner: string;
  filter: Filter;
  mode: string;
  hero: string;
  page: number;
}
const FRESH = { filter: 'all', mode: 'all', hero: 'all', page: 0 } as const;

/** 窗口宽到主栏能并排放下两列对局（最大化以后多半够）。和 data.css 里一行最少要的宽度对得上。 */
const WIDE = window.matchMedia('(min-width: 1500px)');
const onWide = (changed: () => void) => {
  WIDE.addEventListener('change', changed);
  return () => WIDE.removeEventListener('change', changed);
};

/** 按天分开，先后照旧。 */
function byDay(matches: PlayedMatch[], zh: boolean): Map<string, PlayedMatch[]> {
  const days = new Map<string, PlayedMatch[]>();
  let previous: Date | undefined;
  let list: PlayedMatch[] = [];
  for (const match of matches) {
    // 同一天的连续记录共用标题。按当地年月日比较，不能把夏令时切换日当成固定 24 小时。
    const date = new Date(matchMillis(match.time));
    if (!previous || previous.getDate() !== date.getDate() || previous.getMonth() !== date.getMonth() ||
        previous.getFullYear() !== date.getFullYear()) {
      const day = dayWords(match.time, zh);
      list = days.get(day) ?? [];
      days.set(day, list);
      previous = date;
    }
    list.push(match);
  }
  return days;
}

// 主页的云端战绩只对应国服。回放编号能跟随更正后的场次，旧版跳转信息只接受唯一匹配。
function fromHome(records: readonly PlayedMatch[], want: OpenMatch) {
  if (validReplayId(want.replayId)) return records.find(entry => entry.replayId === want.replayId);
  let found: PlayedMatch | undefined;
  for (const entry of records) {
    if (matchMillis(entry.time) !== matchMillis(want.time) || entry.heroId !== want.heroId ||
        (want.mapId != null && entry.mapId !== want.mapId)) continue;
    if (found) return;
    found = entry;
  }
  return found;
}

function neighbours(line: readonly PlayedMatch[], selected?: PlayedMatch) {
  let older: PlayedMatch | undefined;
  let newer: PlayedMatch | undefined;
  if (selected) {
    const time = matchMillis(selected.time);
    for (const match of line) {
      const at = matchMillis(match.time);
      if (at > time) newer = match;
      if (at < time) { older = match; break; }
    }
  }
  return { older, newer };
}

/** 离开时看到哪里、核对过哪几局。看完回放返回时接着看，只在这次打开期间记着。 */
let left: { view: View; reviews: Map<string, string> } | null = null;

/** 一局一行：整行点开看详情，行尾单独一个按钮直接去回放。 */
const Game = memo(function Game({
  match,
  matchKey,
  stop,
  onStop,
  result,
  unsure,
  replay,
  onOpen,
  zh,
}: {
  match: PlayedMatch;
  matchKey: string;
  /** 整张清单只占一个 Tab 位，现在轮到这一行；它的“回放”跟在后面。 */
  stop: boolean;
  onStop: (key: string) => void;
  result: MatchOutcome;
  /** 点开核对过，结算和记录对不上。 */
  unsure: boolean;
  replay?: string | null;
  onOpen: (match: PlayedMatch) => void;
  zh: boolean;
}) {
  const name = characterName(match.heroId);
  return (
    <li className="xs-game" onFocus={() => onStop(matchKey)}>
      <button type="button" data-match={matchKey} data-mod={matchKey} tabIndex={stop ? 0 : -1} onClick={() => onOpen(match)}>
        <ResultTile result={result} zh={zh} />
        <strong>{name}</strong>
        <span>
          {matchModeName(match.mapId, gameCatalog.modes)}
          {zh ? '，' : ', '}
          {unsure ? (zh ? '结果待核实' : 'result unverified') : resultWords(result, zh)}
        </span>
        <time>{clockWords(match.time)}</time>
      </button>
      {replay && (
        <Link to={replay} tabIndex={stop ? 0 : -1} aria-label={zh ? `查看${name}这一局的回放` : `Open the replay of this ${name} match`}>
          {zh ? '回放' : 'Replay'}
          <Mark name="go" />
        </Link>
      )}
    </li>
  );
});

/**
 * 对战记录：第一句话说存了多少局、赢了多少；左边按天分段，一局一行，点开比四个人的数据，行尾能直接看回放；
 * 右边是胜率、最近走势、常用角色，点角色或模式就筛左边。
 */
export function MatchesPage() {
  const { zh } = useLaunch();
  const blocker = usePluginGate();
  const desktop = isTauriRuntime();
  /** 打开着哪一局。whole：它不在筛出来的里面（从右边的方块点开的），上一局、下一局就按全部对局走。 */
  const [selection, setSelection] = useState<{ key: string; match: PlayedMatch; whole: boolean; focus?: boolean } | null>(null);
  // 换了账号详情会关掉，所以开着的时候先不替玩家换。
  const library = useLibrary(Boolean(selection));
  const { phase, key: owner, sessions } = library;
  const account = library.account ?? null;
  const platform = account?.platform;
  const uid = account?.snapshot.playerId;

  const cameBack = useCameBack();
  const [view, setView] = useState<View>(() => (cameBack && left?.view) || { ...FRESH, owner: '' });
  const [reviews, setReviews] = useState(() => (cameBack && left?.reviews) || new Map<string, string>());
  // 刚返回时账号还没读到，先不动记着的那份；读到了不是同一个账号，才从头看。
  const here = useMemo(() => view.owner === owner ? view : { ...FRESH, owner }, [view, owner]);
  const change = useCallback((part: Partial<View>) => setView({ ...here, page: 0, ...part }), [here]);
  useEffect(() => {
    if (account) left = { view: here, reviews };
  });

  /** 关掉详情以后，焦点该落在哪一局上。空着就回到点开它的地方，对话框自己会管。 */
  const movedTo = useRef<string | null>(null);
  useEffect(() => setSelection(null), [owner]);

  const saved = account?.snapshot.matches;
  const records = useMemo(() => saved && newestFirst(saved), [saved]);
  // 同步会换掉每一行的对象。只有同一个账号、同一局、同一个名次时才沿用之前的核对结果。
  const matchKey = useCallback((match: PlayedMatch) => matchReviewKey(platform, uid, match), [platform, uid]);
  const onReview = useCallback((match: string, issue?: string) => {
    setReviews((previous) => {
      if (previous.get(match) === issue) return previous;
      const next = new Map(previous);
      if (issue) next.set(match, issue);
      else next.delete(match);
      return next;
    });
  }, []);

  // 从主页的“最近一局”过来：换到那个账号，打开那一局。只做一次，返回到这一页时不再弹出来。
  const { state: arrival } = useLocation();
  const wanted = useRef(cameBack ? undefined : (arrival as { xsMatch?: OpenMatch } | null)?.xsMatch);
  useEffect(() => {
    const want = wanted.current;
    if (!want) return;
    const wantedAccount = library.accounts.find((entry) => cloudMatchesAccount(want.uid, entry));
    if (!wantedAccount) {
      if (phase !== 'reading') wanted.current = undefined;
      return;
    }
    if (accountKey(wantedAccount) !== owner) {
      library.select(accountKey(wantedAccount));
      return;
    }
    // 已经换到那个账号了，找没找到那一局都放下。一直记着的话，再换到别的账号，马上又会被换回来。
    wanted.current = undefined;
    if (!records) return;
    const match = fromHome(records, want);
    if (!match) return;
    const page = Math.floor(records.indexOf(match) / PAGE_SIZE);
    setView({ ...FRESH, owner, page });
    setSelection({ key: matchKey(match), match, whole: false, focus: true });
  }, [records, matchKey, library, owner, phase]);

  const issues = useMemo(() => {
    const result = new Map<PlayedMatch, string>();
    if (reviews.size) {
      for (const row of records ?? []) {
        const issue = reviews.get(matchKey(row));
        if (issue) result.set(row, issue);
      }
    }
    return result;
  }, [records, matchKey, reviews]);
  const reviewed = useMemo(() => reviewedMatches(records ?? [], issues), [records, issues]);
  const summary = useMemo(() => personalStats(reviewed, gameCatalog.modes, 10), [reviewed]);

  // 结果对不上或看不出输赢的那几局，胜局、负局两边都不算。
  const resultOf = useCallback((match: PlayedMatch) =>
    matchResult(issues.has(match) ? 0 : match.rank, match.mapId, gameCatalog.modes), [issues]);
  const { filter, mode, hero } = here;
  const visible = useMemo(() => (records ?? []).filter(
    (match) =>
      (filter === 'all' || resultOf(match).outcome === filter) &&
      (mode === 'all' || String(match.mapId) === mode) &&
      (hero === 'all' || String(match.heroId) === hero),
  ), [records, resultOf, filter, mode, hero]);
  const pages = Math.max(1, Math.ceil(visible.length / PAGE_SIZE));
  const page = Math.min(here.page, pages - 1);
  const rows = useMemo(() => visible.slice(page * PAGE_SIZE, (page + 1) * PAGE_SIZE), [visible, page]);
  // 一页三十局，逐行按 Tab 太远。和模组清单一样只占一个 Tab 位，进去以后用方向键走；认行靠 data-mod。
  const box = useRef<HTMLDivElement>(null);
  const [at, setAt] = useState('');
  // 只为当前页准备行数据。移动焦点时复用结果和定位键，原行与新行更新 Tab 顺序。
  const pageRows = useMemo(() => new Map(rows.map(match => [match, {
    match, matchKey: matchKey(match), result: resultOf(match), unsure: issues.has(match),
    replay: platform && matchReplayPath(platform, match.replayId),
  }])), [rows, matchKey, resultOf, issues, platform]);
  const stop = rows.find(match => pageRows.get(match)?.matchKey === at) ?? rows[0];
  const tallyWords = useCallback((matches: PlayedMatch[]) => {
    let decided = false, won = 0;
    if (filter === 'all') for (const match of matches) {
      const { outcome } = resultOf(match);
      if (outcome !== 'unknown') decided = true;
      if (outcome === 'win') won++;
    }
    if (!decided) return zh ? `${matches.length} 局` : counted(matches.length, 'match', 'matches');
    const wins = won.toLocaleString();
    return zh ? `${matches.length} 局，胜 ${wins} 局` : `${matches.length} played, ${wins} won`;
  }, [filter, resultOf, zh]);
  const filtered = filter !== 'all' || mode !== 'all' || hero !== 'all';
  const total = useMemo(() => filtered ? tallyWords(visible) : '', [filtered, tallyWords, visible]);
  // 焦点移动不必重新给上千局分组。跨日或切换时区后，今天和昨天需要重新判断。
  const now = new Date();
  const calendar = now.toDateString() + now.toTimeString().slice(8);
  const wholeDays = useMemo(() => byDay(visible, zh), [visible, zh, calendar]);
  // 排成两列时，先读完左边一列再读右边；只有几局就还是一列。
  const wide = useSyncExternalStore(onWide, () => WIDE.matches);
  const columns = useMemo(() => {
    const half = wide && rows.length > 6 ? Math.ceil(rows.length / 2) : rows.length;
    let previous: string | undefined;
    return [rows.slice(0, half), rows.slice(half)].map(part => [...byDay(part, zh)].map(([day, matches]) => {
      const label = previous === day ? (zh ? '接左栏' : 'continued') : tallyWords(wholeDays.get(day) ?? matches);
      previous = day;
      return { day, matches, label };
    }));
  }, [rows, wide, zh, wholeDays, tallyWords]);
  const list = useListTop<HTMLElement>([here.filter, here.mode, here.hero, page].join());

  // 直接使用当前列表里的行。同步替换记录后才按完整定位键重找，不能沿用旧名次或旧账号的详情。
  const selected = useMemo(() => {
    if (!selection || !records) return;
    if (records.includes(selection.match) && matchKey(selection.match) === selection.key) return selection.match;
    return records.find(match => matchKey(match) === selection.key);
  }, [selection, records, matchKey]);
  // 按时间找前后两局，不按它排在第几个：核对出结果对不上以后，它会从“胜局”里消失。
  const line = (selection?.whole ? records : visible) ?? [];
  const { older, newer } = useMemo(() => neighbours(line, selected), [line, selected]);
  const open = useCallback((match: PlayedMatch) => {
    const key = pageRows.get(match)?.matchKey ?? matchKey(match);
    // 右栏可以传来核对后的副本；清单里的原记录只需按引用确定是否可见。
    const shown = pageRows.has(match) || visible.includes(match) ||
      (!records?.includes(match) && visible.some(row => matchKey(row) === key));
    setSelection({ key, match, whole: !shown });
  }, [pageRows, matchKey, visible, records]);
  // 在详情里换局时，清单跟着翻到那一页；关掉以后，焦点落在最后看的那一局上。
  const move = (match: PlayedMatch) => {
    setSelection({ key: matchKey(match), match, whole: Boolean(selection?.whole), focus: true });
    const index = visible.indexOf(match);
    if (index >= 0) setView({ ...here, page: Math.floor(index / PAGE_SIZE) });
  };
  useEffect(() => {
    if (selection) {
      // 主页跳转的同一轮渲染里详情还没打开。等它真正打开再记落点，关闭时才交还焦点。
      movedTo.current = selection.focus && selected ? selection.key : null;
      if (!selected && phase === 'ready') setSelection(null);
      return;
    }
    const row = movedTo.current && list.current?.querySelector<HTMLElement>(`[data-match="${CSS.escape(movedTo.current)}"]`);
    movedTo.current = null;
    if (row) row.focus();
  }, [selection, selected, list, phase]);

  const modeIds = useMemo(() => [...new Set(records?.map((match) => match.mapId))], [records]);
  const heroIds = useMemo(() => [...new Set(records?.map((match) => match.heroId))], [records]);
  const count = (records?.length ?? 0).toLocaleString();
  const wins = summary.decided ? (zh ? `，赢了 ${summary.wins.toLocaleString()} 局` : `, ${summary.wins.toLocaleString()} won`) : '';
  const filled = Boolean(records?.length);
  // 行焦点和详情切换不影响右栏。跨日或切换时区时更新最近几局的日期提示。
  const side = useMemo(() => filled && (
    <RecordSide
      records={reviewed}
      stats={summary}
      hero={hero}
      mode={mode}
      onHero={(hero) => change({ hero })}
      onMode={(mode) => change({ mode })}
      onOpen={open}
      zh={zh}
    />
  ), [filled, reviewed, summary, hero, mode, change, open, zh, calendar]);

  const headline = !desktop
    ? zh ? '对战记录要在电脑上的星枢里看。' : 'Match history is shown in the desktop app.'
    : phase === 'reading'
      ? zh ? '正在读取对战记录…' : 'Reading your match history…'
      : phase === 'failed'
        ? zh ? '未能读取对战记录。' : 'Your match history could not be read.'
        : phase === 'pick'
          ? zh ? '请选择要查看的账号。' : 'Which account do you want to see?'
          : phase !== 'ready'
            ? zh ? '还没有同步过对战记录。' : 'No match history has been synced yet.'
            : !records
              ? zh ? '还没有读到这个账号的对战记录。' : 'This account’s matches have not been read yet.'
              : records.length === 0
                ? zh ? '这个账号还没有对战记录。' : 'This account has no matches yet.'
                : records.length >= MOST
                  ? zh ? `最近 ${count} 局${wins}。` : `Last ${count} matches${wins}.`
                  : zh ? `已保存 ${count} 局${wins}。` : `${counted(records.length, 'match', 'matches')} saved${wins}.`;

  return (
    <div className="xs-page xs-page--pick">
      <div className="xs-page-main xs-data-main">
        <header className="xs-look-head" data-wait={phase === 'reading' || undefined}>
          <h1 className="xs-h-page">{headline}</h1>
          {desktop && phase !== 'reading' && <LibraryGate library={library} zh={zh} issue={blocker} />}
          {phase === 'ready' && <AccountBar state={library} zh={zh} issue={blocker} main={!records} />}
        </header>

        {phase === 'ready' && !filled && (
          <p className="xs-look-empty xs-muted">
            {records
              ? zh ? '完成一局对战后再来查看。' : 'Come back after you finish a match.'
              : zh ? '同步一次游戏数据，即可查看这个账号的对战记录。' : 'Sync once to see this account’s matches.'}
          </p>
        )}

        {filled && (
          <section className="xs-data-list xs-games" aria-label={zh ? '对局列表' : 'Matches'} ref={list}>
            <div className="xs-data-filters">
              <Choice<Filter>
                label={zh ? '显示范围' : 'Show'}
                value={here.filter}
                options={[
                  ['all', zh ? '全部' : 'All'],
                  ['win', zh ? '胜局' : 'Wins'],
                  ['loss', zh ? '负局' : 'Losses'],
                ]}
                onChange={(filter) => change({ filter })}
              />
              {(modeIds.length > 1 || here.mode !== 'all') && (
                <select className="xs-select" aria-label={zh ? '模式' : 'Mode'} value={here.mode} onChange={(event) => change({ mode: event.target.value })}>
                  <option value="all">{zh ? '所有模式' : 'Mode'}</option>
                  {modeIds.map((id) => (
                    <option key={id} value={id}>
                      {matchModeName(id, gameCatalog.modes)}
                    </option>
                  ))}
                </select>
              )}
              {(heroIds.length > 1 || here.hero !== 'all') && (
                <select className="xs-select" aria-label={zh ? '角色' : 'Character'} value={here.hero} onChange={(event) => change({ hero: event.target.value })}>
                  <option value="all">{zh ? '所有角色' : 'Character'}</option>
                  {heroIds.map((id) => (
                    <option key={id} value={id}>
                      {characterName(id)}
                    </option>
                  ))}
                </select>
              )}
              {/* 没有筛选时，一共多少局上面的大标题已经说了。 */}
              <span className="xs-muted xs-small" role="status">
                {total}
              </span>
            </div>

            <div className="xs-days" data-wide={wide || undefined} ref={box} onKeyDown={rowKeys(box, setAt)}>
              {columns.map((days, column) => (
                <div key={column}>
                  {days.map(({ day, matches, label }) => (
                    <section className="xs-data-group" key={day}>
                      <h2>
                        {day}
                        <span>{label}</span>
                      </h2>
                      <ul>
                        {matches.map((match) => {
                          const row = pageRows.get(match)!;
                          return <Game key={row.matchKey} {...row} stop={match === stop} onStop={setAt} onOpen={open} zh={zh} />;
                        })}
                      </ul>
                    </section>
                  ))}
                </div>
              ))}
            </div>

            {!visible.length && (
              <p className="xs-look-empty xs-muted">
                {zh ? '没有符合条件的对局。' : 'No matches fit this filter.'}
                <button type="button" className="xs-link xs-games-clear" onClick={() => change(FRESH)}>
                  {zh ? '显示全部对局' : 'Show every match'}
                </button>
              </p>
            )}

            <Pager page={page} pages={pages} onTurn={(next) => change({ page: next })} zh={zh} />
          </section>
        )}

        {desktop && (phase === 'ready' || sessions.some((session) => session.connectionState === 'CONNECTED')) && <ReplayCode state={library} zh={zh} issue={blocker} />}
      </div>

      {side}

      {selected && selection && account && (
        <MatchDialog
          record={selected}
          matchKey={selection.key}
          older={older}
          newer={newer}
          onMove={move}
          state={library}
          account={account}
          zh={zh}
          pluginIssue={blocker}
          previousIssue={issues.get(selected)}
          onReview={onReview}
          close={() => setSelection(null)}
        />
      )}
    </div>
  );
}
