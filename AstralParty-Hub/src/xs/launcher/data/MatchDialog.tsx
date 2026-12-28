import { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { RichGameName } from '../../../components/common/RichGameName';
import { characterName, gameCatalog } from '../../../shared/gameLibrary';
import type { LibraryAccount, MatchParticipant, PlayedMatch } from '../../../shared/gameLibrary';
import {
  formatRatingBreakdown,
  matchModeName,
  rateMatchDetailed,
  ratingMethod,
  ratingMethodEn,
  ratingTrackName,
  type MatchRatingDetail,
} from '../../../shared/matchRating';
import { matchMode, matchOwner, matchResult, matchResultIssue } from '../../../shared/matchResults';
import { analyzeReplaySummaryById, type ReplayPlayerReport, type ReplaySummaryReport } from '../../../shared/webCloudClient';
import type { LibraryState } from '../../../pages/player/LibraryUI';
import { matchReplayPath } from '../../../pages/player/replay/replayLink';
import { Swap } from '../controls';
import { counted } from '../counted';
import { Mark } from '../Glyph';
import { modalLayer, useModalKeys } from '../modal';
import { pluginBlocks, type PluginIssue } from '../pluginIssue';
import { outOfReach } from './AccountBar';
import { issueWords, ResultTile, resultWords, sinceWords, whenWords } from './matchWords';
import { useMatchDetail } from './useMatchDetail';

/** 这一局的回放为什么没读成。 */
const DETAIL_ERRORS: Record<string, [zh: string, en: string]> = {
  GAME_DATA_OFFLINE: ['游戏已断开或尚未连接星枢，请确认游戏在大厅后重试。', 'The game is disconnected from XingShu. Check the game lobby and try again.'],
  GAME_DATA_ACCOUNT_MISMATCH: ['当前游戏登录的是另一个账号，无法读取这一局。', 'A different account is logged in to the game right now.'],
  GAME_MATCH_NOT_FOUND: ['本机尚未同步这一局记录，请先同步游戏数据。', 'This match is not in the synced local record yet. Sync game data first.'],
  GAME_DATA_TIMEOUT: ['游戏读取超时，请确认已进入大厅后重试。', 'Reading from the game timed out. Make sure you are in the lobby and try again.'],
  REPLAY_UNAVAILABLE: ['暂时无法获取这一局的回放，以下是服务器提供的基础战绩。', 'The replay of this match is not available right now. Basic results are shown below.'],
  REPLAY_NOT_FOUND: ['服务器未保留这一局的回放，以下是基础战绩。', 'The server no longer has the replay of this match. Basic results are shown below.'],
  REPLAY_DOWNLOAD_FAILED: ['回放下载失败，可稍后重新读取。', 'The replay could not be downloaded. Try reading again later.'],
  REPLAY_VERSION_UNSUPPORTED: ['星枢暂不支持读取此版本的回放，以下是基础战绩。', 'XingShu cannot read this version of replays yet. Basic results are shown below.'],
  REPLAY_PARSE_FAILED: ['星枢暂不支持读取此版本的回放，以下是基础战绩。', 'XingShu cannot read this version of replays yet. Basic results are shown below.'],
  REPLAY_ID_MISMATCH: ['回放与这一局不匹配，未采用其数据。', 'The replay belongs to another match, so its data was not used.'],
  REPLAY_IDENTITY_MISMATCH: ['回放与所选账号或这一局不匹配，未采用其数据。', 'The replay does not fit this account or this match, so its data was not used.'],
  REPLAY_READ_FAILED: ['回放暂时无法读取，可稍后重新读取。', 'The replay cannot be read right now. Try reading again later.'],
  REPLAY_TRUNCATED: ['回放文件不完整，以下是基础战绩。', 'The replay file is incomplete. Basic results are shown below.'],
  REPLAY_STATISTICS_MISSING: ['回放中没有完整的统计，以下是基础战绩。', 'The replay has no complete stats. Basic results are shown below.'],
  REPLAY_SETTLEMENT_MISSING: ['回放中没有结算，以下是基础战绩。', 'The replay has no final results. Basic results are shown below.'],
  REPLAY_TIMEOUT: ['读取回放超时，可稍后重新读取。', 'Reading the replay timed out. Try reading again later.'],
  REPLAY_CDN_UNAVAILABLE: ['暂时无法连接游戏的回放服务，可稍后重新读取。', 'The game’s replay service cannot be reached right now. Try reading again later.'],
  REPLAY_ID_UNAVAILABLE: ['这一局没有回放，以下是基础战绩。', 'This match has no replay. Basic results are shown below.'],
  REPLAY_TOO_LARGE: ['回放文件过大，星枢未读取，以下是基础战绩。', 'The replay file is too large, so XingShu did not read it. Basic results are shown below.'],
};

type Metric = 'kills' | 'deaths' | 'damage' | 'taken' | 'healing' | 'coins' | 'transfer' | 'turns' | 'movement';
const METRICS: Array<[Metric, string, string]> = [
  ['kills', '击杀', 'Kills'],
  ['deaths', '死亡', 'Deaths'],
  ['damage', '输出', 'Damage'],
  ['taken', '承伤', 'Taken'],
  ['healing', '治疗', 'Healing'],
  ['coins', '累计星币', 'Coins'],
  ['transfer', '转账', 'Transfer'],
  ['turns', '轮数', 'Turns'],
  ['movement', '移动', 'Moves'],
];

/** 这一列里最高的数。四个人都一样、或者都是零，就没有最高。 */
function highest(values: Array<number | null | undefined>): number | null {
  const known = values.filter((value): value is number => value != null);
  const most = Math.max(...known);
  return most > 0 && known.some((value) => value < most) ? most : null;
}

const summaryCache = new Map<string, ReplaySummaryReport | null>();
const summaryInFlight = new Map<string, Promise<ReplaySummaryReport | null>>();

function usableReplayId(id: string | undefined): string {
  const s = (id || '').trim();
  return /^\d{10,30}$/.test(s) && s !== '0000000000000000' ? s : '';
}

function replayServerFor(platform: string): 'cn' | 'global' {
  return platform.toUpperCase().includes('GLOBAL') ? 'global' : 'cn';
}

function useReplayRatingSummary(replayId: string | undefined, platform: string, enabled: boolean): ReplaySummaryReport | null {
  const rid = enabled ? usableReplayId(replayId) : '';
  const server = replayServerFor(platform);
  const key = rid ? `${server}:${rid}` : '';
  const [summary, setSummary] = useState<ReplaySummaryReport | null>(() => (key && summaryCache.has(key) ? (summaryCache.get(key) ?? null) : null));

  useEffect(() => {
    if (!key) {
      setSummary(null);
      return;
    }
    if (summaryCache.has(key)) {
      setSummary(summaryCache.get(key) ?? null);
      return;
    }
    let cancelled = false;
    let task = summaryInFlight.get(key);
    if (!task) {
      task = analyzeReplaySummaryById(rid, server)
        .then((res) => {
          summaryCache.set(key, res);
          return res;
        })
        .catch(() => {
          summaryCache.set(key, null);
          return null;
        })
        .finally(() => {
          summaryInFlight.delete(key);
        });
      summaryInFlight.set(key, task);
    }
    task.then((res) => {
      if (!cancelled) setSummary(res);
    });
    return () => {
      cancelled = true;
    };
  }, [key, rid, server]);

  return summary;
}

function Cell({
  value,
  most,
  text = value?.toLocaleString('zh-CN'),
  title,
  sub,
}: {
  value: number | null | undefined;
  most: number | null;
  text?: string;
  title?: string;
  sub?: string;
}) {
  return (
    <td data-most={(value != null && value === most) || undefined} title={title}>
      <span>{text ?? '—'}</span>
      {sub && <small className="xs-match-cell-sub">{sub}</small>}
    </td>
  );
}

/** 四个人的数据排成一张表：一行一个人，每一列最高的用粉色字。 */
function Players({
  players,
  own,
  hasStats,
  modeId,
  summary,
  zh,
}: {
  players: MatchParticipant[];
  own?: MatchParticipant;
  /** 有没有击杀、输出这些详细数据；没有时只列出是谁。 */
  hasStats: boolean;
  modeId: number;
  summary: ReplaySummaryReport | null;
  zh: boolean;
}) {
  const individual = matchMode(modeId, gameCatalog.modes) === 'individual';
  const summaryByPid = new Map<string, ReplayPlayerReport>();
  for (const sp of summary?.players || []) {
    summaryByPid.set(String(sp.pid ?? sp.id), sp);
  }
  const extraFor = (p: MatchParticipant) => summaryByPid.get(String(p.playerId));
  const ratingDetails: Array<MatchRatingDetail | null> =
    players.length > 1 && hasStats
      ? rateMatchDetailed(
          players.map((p) => {
            const ex = extraFor(p);
            return {
              kills: p.kills,
              deaths: p.deaths,
              damage: p.damage,
              realDamage: ex?.realDamage ?? null,
              healing: p.healing,
              coins: p.coins,
              transfer: p.transfer,
              buffPoints: ex?.supportSynergy?.points ?? 0,
            };
          }),
        )
      : players.map(() => null);
  const ratings = ratingDetails.map((d) => (d ? d.score : null));
  const rated = ratings.some((value) => value != null);
  const best = highest(ratings);
  const hasSynergy = hasStats && players.some((p) => (extraFor(p)?.supportSynergy?.points ?? 0) > 0);
  const synergyPoints = players.map((p) => extraFor(p)?.supportSynergy?.points ?? 0);
  const bestSynergy = hasSynergy ? highest(synergyPoints) : null;

  // 名次有意义的模式按名次排，合作的照游戏里的座位。
  const rows = players.map((player, index) => ({
    player,
    rating: ratings[index],
    detail: ratingDetails[index],
    extra: extraFor(player),
  }));
  if (individual) rows.sort((a, b) => (a.player.rank || 99) - (b.player.rank || 99));
  const columns = (hasStats ? METRICS : []).map(([key, zhName, enName]) => ({
    key,
    name: zh ? zhName : enName,
    most: key === 'deaths' ? null : highest(players.map((player) => player[key])),
  }));

  return (
    <>
      <table className="xs-match-table">
        <caption className="xs-sr">{zh ? '这一局每个人的数据' : 'Everyone’s numbers in this match'}</caption>
        <thead>
          <tr>
            <th scope="col">{zh ? '玩家' : 'Player'}</th>
            {individual && <th scope="col">{zh ? '名次' : 'Rank'}</th>}
            {rated && <th scope="col">{zh ? '星枢评分' : 'Rating'}</th>}
            {hasSynergy && <th scope="col">{zh ? '团队增益' : 'Buff Sup'}</th>}
            {columns.map((column) => (
              <th scope="col" key={column.key}>
                {column.name}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {rows.map(({ player, rating, detail, extra }) => {
            const ss = extra?.supportSynergy;
            const syPts = ss?.points ?? 0;
            const sySub =
              ss && ss.equivAtk > 0
                ? zh
                  ? `+${Number.isInteger(ss.equivAtk) ? ss.equivAtk : ss.equivAtk.toFixed(1)}攻`
                  : `+${ss.equivAtk} ATK`
                : ss && ss.cardsGiven > 0
                  ? zh
                    ? `喂${ss.cardsGiven}牌`
                    : `${ss.cardsGiven}c`
                  : undefined;
            const syTitle = ss?.items?.length
              ? ss.items.map((it) => `${it.label} ×${it.count}${it.equivAtk > 0 ? ` (+${it.equivAtk}攻)` : ''}${it.detail ? `：${it.detail}` : ''}`).join('\n')
              : undefined;
            return (
              <tr key={`${player.playerId}:${player.slot}`} data-own={player === own || undefined}>
                <th scope="row">
                  <span>
                    <RichGameName className="xs-match-name" text={player.name} fallback={zh ? `玩家 ${player.playerId}` : `Player ${player.playerId}`} />
                    {player === own && <span className="xs-tag xs-tag--plain">{zh ? '我' : 'Me'}</span>}
                    {detail?.mvp && <span className="xs-tag xs-tag--mvp">MVP</span>}
                  </span>
                  <span className="xs-match-as">
                    {characterName(player.heroId)}
                    {zh ? `，对局星级 ${player.level}` : `, star level ${player.level}`}
                    {player.giveUp ? (zh ? '，中途退出' : ', left early') : ''}
                  </span>
                </th>
                {individual && <td>{matchResult(player.rank, modeId, gameCatalog.modes, players).label.replace('#', '')}</td>}
                {rated && (
                  <Cell
                    value={rating}
                    most={best}
                    text={rating?.toFixed(2)}
                    sub={detail ? ratingTrackName(detail.track, zh, true) : undefined}
                    title={detail ? formatRatingBreakdown(detail, zh) : undefined}
                  />
                )}
                {hasSynergy && (
                  <Cell
                    value={syPts > 0 ? syPts : 0}
                    most={bestSynergy}
                    text={syPts > 0 ? syPts.toFixed(1) : '0'}
                    sub={sySub}
                    title={syTitle}
                  />
                )}
                {columns.map((column) => (
                  <Cell key={column.key} value={player[column.key]} most={column.most} />
                ))}
              </tr>
            );
          })}
        </tbody>
      </table>

      {rated && (
        <details className="xs-fold xs-match-rating-fold" open={hasSynergy || undefined}>
          <summary>{zh ? '详细评分构成与团队增益明细' : 'Detailed rating & teammate buff breakdown'}</summary>
          <div className="xs-match-rating-grid">
            {rows.map(({ player, detail, extra }) => {
              if (!detail) return null;
              const ss = extra?.supportSynergy;
              return (
                <div className="xs-match-rating-card" key={`${player.playerId}:${player.slot}`} data-own={player === own || undefined}>
                  <div className="xs-match-rating-top">
                    <span className="xs-match-rating-who">
                      <RichGameName text={player.name} fallback={characterName(player.heroId)} />
                      <small>{characterName(player.heroId)}</small>
                    </span>
                    <span className="xs-match-rating-score" data-mvp={detail.mvp || undefined}>
                      <strong>{detail.score.toFixed(2)}</strong>
                      <small>{ratingTrackName(detail.track, zh)}</small>
                    </span>
                  </div>
                  <div className="xs-match-rating-bars">
                    {(
                      [
                        ['offense', zh ? '输出' : 'DMG', detail.offense],
                        ['support', zh ? '辅助' : 'SUP', detail.support],
                        ['balanced', zh ? '综合' : 'ALL', detail.balanced],
                      ] as const
                    ).map(([k, lbl, val]) => (
                      <div className="xs-match-rating-bar" key={k} data-active={detail.track === k || undefined}>
                        <span>{lbl}</span>
                        <i>
                          <b style={{ width: `${Math.min(100, Math.max(0, val * 10))}%` }} />
                        </i>
                        <em>{val.toFixed(2)}</em>
                      </div>
                    ))}
                  </div>
                  {ss && ss.points > 0 ? (
                    <div className="xs-match-synergy-body">
                      <div className="xs-match-synergy-head">
                        <span>{zh ? `团队增益辅助分 ${ss.points.toFixed(1)}` : `Buff support ${ss.points.toFixed(1)}`}</span>
                        {ss.equivAtk > 0 && <strong>{zh ? `等效攻击 +${Number.isInteger(ss.equivAtk) ? ss.equivAtk : ss.equivAtk.toFixed(1)}` : `+${ss.equivAtk} equiv. ATK`}</strong>}
                        {ss.cardsGiven > 0 && <span>{zh ? `喂牌 ${ss.cardsGiven}` : `${ss.cardsGiven} cards`}</span>}
                        {ss.cureStacks > 0 && <span>{zh ? `治愈 +${ss.cureStacks}层` : `+${ss.cureStacks} cure`}</span>}
                      </div>
                      {ss.items.length > 0 && (
                        <ul className="xs-match-synergy-tags">
                          {ss.items.slice(0, 6).map((it) => (
                            <li key={it.kind} title={it.detail || undefined}>
                              {it.label}
                              {it.equivAtk > 0 ? ` +${Number.isInteger(it.equivAtk) ? it.equivAtk : it.equivAtk.toFixed(1)}攻` : ` ×${it.count}`}
                            </li>
                          ))}
                        </ul>
                      )}
                      {ss.byTarget.length > 0 && (
                        <p className="xs-match-synergy-targets">
                          {ss.byTarget.map((bt) => `${bt.heroName || bt.name}（${bt.summary}）`).join(' · ')}
                        </p>
                      )}
                    </div>
                  ) : (
                    <p className="xs-match-synergy-empty">
                      {summary
                        ? zh
                          ? '本局未记录到对队友的直接增益联动。'
                          : 'No direct teammate buff synergies recorded.'
                        : zh
                          ? `辅助工作量 ${detail.supportWork.toFixed(1)}（转账 + 0.6×治疗）；完整队友增益明细可在联网解析回放后显示。`
                          : `Support workload ${detail.supportWork.toFixed(1)}; full teammate buff details load from replay analysis.`}
                    </p>
                  )}
                </div>
              );
            })}
          </div>
        </details>
      )}
    </>
  );
}

interface MatchProps {
  record: PlayedMatch;
  /** 认出这一局用的，换一局就整段重读，不会把上一局的结算留在这一局里。 */
  matchKey: string;
  state: LibraryState;
  account: LibraryAccount;
  zh: boolean;
  /** 星枢插件现在装不上的原因，这时没存过的详情从游戏里读不到。 */
  pluginIssue?: PluginIssue | null;
  previousIssue?: string;
  onReview: (matchKey: string, issue?: string) => void;
}
type Reading = ReturnType<typeof useMatchDetail>;

const WAITING: Reading = { detail: null, fromCloud: false, error: '', settled: false, loading: true, reread: () => {}, canReread: false };

function Match({ record, matchKey, state, account, zh, pluginIssue, previousIssue, onReview, reading }: MatchProps & { reading: Reading }) {
  const { detail, fromCloud, error, settled, loading, reread, canReread } = reading;
  const pid = account.snapshot.playerId;
  const replayPath = matchReplayPath(account.platform, record.replayId);

  const players = detail?.participants || [];
  const hasStats = ['replay_settlement', 'game_settlement'].includes(detail?.statsSource || '');
  const replaySummary = useReplayRatingSummary(detail?.replayId || record.replayId, account.platform, hasStats && players.length > 1);
  const settlementMode = detail && matchMode(detail.mapId, gameCatalog.modes) !== 'unknown' ? detail.mapId : record.mapId;
  const map = gameCatalog.maps.find((entry) => entry.id === detail?.arenaId);
  const checkedIssue =
    detail?.status === 'ready' ? matchResultIssue(record, gameCatalog.modes, pid, { modeId: detail.mapId, players }) : undefined;
  const reviewed = detail?.status === 'ready' && (!!checkedIssue || players.length > 0);
  const issue = reviewed ? checkedIssue : previousIssue;
  useEffect(() => {
    if (reviewed) onReview(matchKey, issue);
  }, [reviewed, matchKey, issue, onReview]);

  const result = matchResult(issue ? 0 : record.rank, record.mapId, gameCatalog.modes);
  const facts = [
    whenWords(record.time, zh),
    matchModeName(record.mapId, gameCatalog.modes),
    map?.name,
    detail?.rounds != null ? (zh ? `${detail.rounds} 回合` : counted(detail.rounds, 'round')) : '',
    detail?.durationSeconds != null
      ? zh
        ? `${Math.floor(detail.durationSeconds / 60)} 分 ${detail.durationSeconds % 60} 秒`
        : `${Math.floor(detail.durationSeconds / 60)}m ${detail.durationSeconds % 60}s`
      : '',
    record.version ? (zh ? `版本 ${record.version}` : `v${record.version}`) : '',
    record.replayId ? (zh ? `对局编号 ${record.replayId}` : `Match ID ${record.replayId}`) : '',
  ].filter(Boolean);

  const blocked = outOfReach(state, pluginIssue);
  // 没有存下来的详情时，说清现在怎样才能读到；要先开游戏的，这时“重新读取”也点不了，用的是同一句。
  const gone = zh ? '时间过久的回放，服务器可能已不再保留。' : 'Very old replays may be gone.';
  const missing = state.session
    ? zh ? `这一局尚未保存详情，可点击“重新读取”重试。${gone}` : `No details saved yet; try reading again. ${gone}`
    : state.isCloud
      ? zh ? `暂未从云端取得这一局的详情，可点击“重新读取”重试。${gone}` : `The cloud returned no details; try reading again. ${gone}`
      : blocked
        ? `${zh ? '这一局尚未保存详情。' : 'No details saved yet. '}${pluginBlocks(blocked, { zh: '从游戏读取这一局', en: 'reading this match from the game' }, zh)}`
        : zh ? '这一局尚未保存详情。启动此账号的游戏并停在大厅，再回来读取；读取一次后，不启动游戏也能查看。' : 'No details saved yet. Launch the game for this account and stay in the lobby, then read again; afterwards it works offline.';
  const status = loading
    ? zh ? '正在读取这一局的战绩和回放结算…' : 'Loading this match…'
    : players.length === 0
      ? ''
      : [
          detail?.status === 'ready' &&
            (fromCloud
              ? zh ? '数据来自云端。' : 'Read from the cloud.'
              : zh ? `已保存在本机，读取于${sinceWords(detail.observedAt)}。` : `Saved locally, read ${whenWords(detail.observedAt, false)}.`),
          !canReread && (zh ? '启动此账号的游戏并停在大厅后，可重新读取。' : 'Launch the game for this account and stay in the lobby to read it again.'),
        ].filter(Boolean).join(zh ? '' : ' ');
  const words = zh ? ['重新读取', '正在读取…'] : ['Read again', 'Loading…'];
  const canPress = canReread && !loading;

  return (
    <>
      <header className="xs-match-head">
        <ResultTile result={result} zh={zh} />
        <h2 className="xs-h-page" id="xs-match-title">
          {characterName(record.heroId)}
          {zh ? '，' : ', '}
          {issue ? (zh ? '结果待核实' : 'result unverified') : resultWords(result, zh)}
        </h2>
        <p>
          {facts.map((fact) => (
            <span key={fact}>{fact}</span>
          ))}
        </p>
      </header>

      <div className="xs-match-body" aria-busy={loading || undefined}>
        {(error || detail?.status === 'error') && (
          <p className="xs-note xs-look-note" role="alert">
            {error ||
              (detail?.error && DETAIL_ERRORS[detail.error]?.[zh ? 0 : 1]) ||
              detail?.message ||
              detail?.error ||
              (zh ? '游戏未返回这一局的详情，请稍后重试。' : 'The game returned no details; try again later.')}
          </p>
        )}
        {(detail?.refreshError || detail?.refreshErrorCode) && (
          <p className="xs-note xs-look-note" role="status">
            {zh
              ? `重新读取失败：${(detail.refreshErrorCode && DETAIL_ERRORS[detail.refreshErrorCode]?.[0]) || detail.refreshError || detail.refreshErrorCode}。以下是之前保存的结算。`
              : `Reading again failed: ${(detail.refreshErrorCode && DETAIL_ERRORS[detail.refreshErrorCode]?.[1]) || detail.refreshError || detail.refreshErrorCode}. Showing the saved result.`}
          </p>
        )}
        {issue && (
          <p role="status">
            {issueWords(issue, zh)}
            {zh ? '，这一局不计入胜率和平均名次。' : '. This match is left out of the win rate and average rank.'}
          </p>
        )}
        {detail?.statsError && (
          <p>{DETAIL_ERRORS[detail.statsError]?.[zh ? 0 : 1] || (zh ? `回放统计暂时不可用（${detail.statsError}），以下是服务器提供的战绩。` : `Replay stats unavailable (${detail.statsError}).`)}</p>
        )}

        {players.length > 0 ? (
          <>
            <Players players={players} own={matchOwner(players, pid)} hasStats={hasStats} modeId={settlementMode} summary={replaySummary} zh={zh} />
            <details className="xs-fold">
              <summary>{zh ? '评分算法与数据来源' : 'How the rating works'}</summary>
              <p>{zh ? ratingMethod : ratingMethodEn}</p>
              <p>
                {zh
                  ? '胜负、个人 PVP 名次和对局星级来自游戏的战绩数据；击杀、伤害、治疗等数据来自这一局的官方结算或回放结算。统计不全或只有一名玩家的对局不评分。评分仅用于衡量这一局内的表现，不能跨模式比较。'
                  : 'Results, solo PvP ranks and star levels come from the game’s record; kills, damage and healing come from the settlement or the replay of this match. Matches with missing stats or a single player are not rated. A rating only compares the players of one match.'}
              </p>
            </details>
          </>
        ) : loading ? (
          <div className="xs-match-blank" aria-hidden="true">
            {[0, 1, 2, 3].map((row) => (
              <i key={row} />
            ))}
          </div>
        ) : (
          // 上面已经说了该做什么的，这里不再请人“重新读取”。
          !settled && <p id="xs-match-why">{missing}</p>
        )}
      </div>

      <footer className="xs-match-foot">
        <p id="xs-match-status">{status}</p>
        <button
          type="button"
          className="xs-btn xs-btn--outline"
          aria-describedby="xs-match-status xs-match-why"
          aria-disabled={!canPress || undefined}
          aria-busy={loading || undefined}
          onClick={() => canPress && reread()}
        >
          <Swap words={words} now={words[loading ? 1 : 0]} />
        </button>
        {replayPath && (
          <Link className="xs-btn xs-btn--primary" to={replayPath}>
            {zh ? '逐轮查看回放' : 'Step through the replay'}
          </Link>
        )}
      </footer>
    </>
  );
}

function ReadMatch(props: MatchProps) {
  return <Match {...props} reading={useMatchDetail(props.record, props.state, props.account, props.zh)} />;
}

/**
 * 连着翻过去好几局时，停下来的那一局才去读，免得每一局都向云端、向游戏要一遍数据。
 * 一局一局慢慢看的，换过去就读，不用等。
 */
function useUnhurried(matchKey: string): boolean {
  const [settled, setSettled] = useState(matchKey);
  const movedAt = useRef(0);
  useEffect(() => {
    if (settled === matchKey) return undefined;
    const now = performance.now();
    const hurried = now - movedAt.current < 600;
    movedAt.current = now;
    const timer = setTimeout(() => setSettled(matchKey), hurried ? 350 : 0);
    return () => clearTimeout(timer);
  }, [matchKey, settled]);
  return settled === matchKey;
}

/** 一局的详情。上一局、下一局直接在框里换，也可以用键盘的左右键；换局时外框和按钮不动，只换里面的内容。 */
export function MatchDialog({
  older,
  newer,
  onMove,
  close,
  ...match
}: MatchProps & {
  /** 这一局之前、之后打的那一局。没有就是到头了。 */
  older?: PlayedMatch;
  newer?: PlayedMatch;
  onMove: (match: PlayedMatch) => void;
  close: () => void;
}) {
  const { zh, record, matchKey } = match;
  const reads = useUnhurried(matchKey);
  const card = useRef<HTMLDivElement>(null);
  useEffect(() => card.current?.focus(), []);

  useModalKeys(true, (event) => {
    if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
    const next = event.key === 'ArrowLeft' ? older : event.key === 'ArrowRight' ? newer : undefined;
    if (event.key === 'Escape') close();
    else if (next) onMove(next);
  });

  const step = (to: PlayedMatch | undefined, words: string, end: string, key: string) => (
    <button
      type="button"
      className="xs-btn xs-btn--outline xs-btn--sm"
      aria-disabled={!to || undefined}
      title={to ? `${characterName(to.heroId)}${zh ? '，' : ', '}${whenWords(to.time, zh)}${zh ? `（键盘${key}）` : ` (${key})`}` : end}
      onClick={() => to && onMove(to)}
    >
      {words}
    </button>
  );

  return (
    <div
      className="xs-dialog-backdrop xs-dialog-backdrop--top"
      ref={modalLayer}
      onMouseDown={(event) => {
        if (event.target === event.currentTarget) close();
      }}
    >
      <div className="xs-card xs-dialog xs-match-dialog" role="dialog" aria-modal="true" aria-labelledby="xs-match-title" tabIndex={-1} ref={card}>
        <div className="xs-match-nav">
          {step(older, zh ? '上一局' : 'Earlier', zh ? '没有更早的对局' : 'No earlier match', zh ? '左方向键' : 'left arrow')}
          {step(newer, zh ? '下一局' : 'Later', zh ? '没有更晚的对局' : 'No later match', zh ? '右方向键' : 'right arrow')}
          <button type="button" className="xs-btn xs-btn--quiet" aria-label={zh ? '关闭' : 'Close'} title={zh ? '关闭' : 'Close'} onClick={close}>
            <Mark name="close" />
          </button>
        </div>
        {/* 下面整段会换掉，换到了哪一局要由留着不动的这一句来念。 */}
        <span className="xs-sr" role="status">
          {characterName(record.heroId)}
          {zh ? '，' : ', '}
          {whenWords(record.time, zh)}
        </span>
        {reads ? <ReadMatch key={matchKey} {...match} /> : <Match {...match} reading={WAITING} />}
      </div>
    </div>
  );
}
