import { useCallback, useEffect, useMemo, useRef, useState, type CSSProperties } from 'react';
import { Link, useLocation, useSearchParams } from 'react-router-dom';
import { gameCatalog } from '../../../../shared/gameLibrary';
import { matchResultIssue, reviewedMatches, validReplayId } from '../../../../shared/matchResults';
import { personalStats } from '../../../../shared/personalStats';
import { calendarDay, mergeProfileHistory, publicHistory, type PlayerHistory, type ProfileMatch } from '../../../../shared/playerProfile';
import { plainRichGameName } from '../../../../shared/richGameName';
import { Head } from '../../account/Head';
import { dateOf, resultOf, say, sumOf } from '../../account/record/facts';
import { Rate } from '../../account/record/Rate';
import { Ten } from '../../account/record/Ten';
import { useLeft } from '../../account/useLeft';
import { Wait } from '../../account/Wait';
import { Clauses } from '../../Clauses';
import { useDot } from '../../figures/Figure';
import { handFocus, mainSpot, useHandOver } from '../../focus';
import '../../mods/rows.css';
import { Once } from '../../Once';
import { Page } from '../../Page';
import { useZh } from '../../shell';
import { tell } from '../../tell';
import { SMALL, useMedia } from '../../useMedia';
import { StatsWay } from '../StatsWay';
import '../stats.css';
import '../../account/record/record.css';
import { Ask } from './Ask';
import { Cast } from './Cast';
import { isFresh, lastOf, leadOf, readUid, syncedSaid, titleOf, type Lines, type Seen, type Trouble } from './facts';
import { Settle } from './Settle';
import { lastUid, useLookup } from './useLookup';
import { useOwn, type Refused } from './useOwn';
import { useSettle } from './useSettle';
import './me.css';

/** 去看回放、看别的玩家之前，点的是哪一个；退回来时焦点放回那里。 */
const went = { key: '', at: '' };

/** 浏览器历史里的每一条，展开着的是哪一局：看完回放、看完别的玩家退回来，还开着。 */
const opens = new Map<string, string>();

/** 从这一页去看回放，照旧记进回放页的“看过的回放”。 */
const replayOf = (id: string | undefined) => (validReplayId(id) ? `/player/replay?mid=${id}&server=cn` : undefined);

const TROUBLE: Record<Trouble['why'], { zh: Lines; en: Lines; how: readonly [string, string] }> = {
  missing: { zh: ['没有找到', '这个 UID 的玩家。'], en: ['No player', 'has this UID.'], how: ['请检查 UID 是否填写正确，在游戏的个人资料页可以查看。', 'Check the UID. It is on the profile page in the game.'] },
  limit: { zh: ['查询过于频繁，', '请稍后再试。'], en: ['Too many requests.', 'Please wait.'], how: ['服务器限制了查询次数，稍后会恢复。', 'The server limits how often records can be looked up.'] },
  network: { zh: ['战绩暂时', '没有读到。'], en: ['The record', 'did not load.'], how: ['请检查网络连接，然后重试。', 'Check your connection, then try again.'] },
  failed: { zh: ['战绩暂时', '没有读到。'], en: ['The record', 'did not load.'], how: ['服务器没有给出这位玩家的战绩，请稍后重试。', 'The server did not return this record. Try again later.'] },
};

/** 登录过，但是自己的读不了：为什么、怎么办。 */
const REFUSED: Record<Refused, readonly [string, string]> = {
  expired: ['上次的登录已经失效，请重新登录。', 'The last sign-in has expired. Please sign in again.'],
  forbidden: ['登录的游戏账号暂时无权读取资料。可以退出，再换一个游戏账号登录。', 'This game account has no access right now. You can sign out and use another one.'],
  mismatch: ['登录的游戏账号和资料不一致。请退出，然后重新登录。', 'The signed-in game account does not match. Sign out, then sign in again.'],
};

/** 查一个人的战绩。看谁写在地址里；没有写的，登录了游戏账号就看自己的，没有登录就请人填 UID。 */
export function MePage() {
  const zh = useZh();
  const small = useMedia(SMALL);
  const dot = useDot();
  const [params, setParams] = useSearchParams();
  const own = useOwn();
  const hand = useHandOver();
  const today = calendarDay(new Date());

  const written = params.get('uid') ?? '';
  const asked = readUid(written);
  const target = asked.uid || (asked.bad ? '' : own.uid);
  const self = Boolean(own.uid) && target === own.uid;
  /** 自己同步过的全部对局。 */
  const kept = self ? own.history : null;
  /** 看自己的，是谁、同步过什么还在读：先不写“填一个 UID”，也不急着去查公开的那几局。 */
  const early = !written && own.busy && !kept;
  /** 点过“查询战绩”的是谁：刚同步过的也去查一次公开的。 */
  const [pressed, setPressed] = useState('');
  const [came] = useState(() => Date.now());
  const enough = kept !== null && pressed !== target && isFresh(kept, came);
  const look = useLookup(early || enough ? '' : target);
  const { player } = look;
  /** 先画同步过的，公开的最近几局读到了再并进来。 */
  const shown = useMemo<PlayerHistory | null>(() => {
    const open = player ? publicHistory({ platform: 'STEAM_CN', gameUid: String(player.uid) }, player) : undefined;
    return mergeProfileHistory(kept, open);
  }, [kept, player]);
  /** 自己的没有读到，公开的还在查的时候先不说。 */
  const trouble = look.trouble ?? ((self || !written) && !look.busy ? own.trouble : null);
  const reading = early || look.busy || (self && own.busy);
  const again = () => {
    if (self) own.again();
    setPressed(target);
    look.again();
  };
  const name = shown ? plainRichGameName(shown.name, zh ? `玩家 ${target}` : `Player ${target}`) : '';
  const few = !kept;

  /* -- 展开着的那一局 -- */
  const { key } = useLocation();
  const [open, setOpen] = useState({ key, id: opens.get(key) ?? '' });
  const openId = open.key === key ? open.id : opens.get(key) ?? '';
  if (open.key !== key) setOpen({ key, id: openId });
  const ten = useMemo(() => shown?.records.slice(0, 10) ?? [], [shown]);
  const opened = ten.some(({ replayId }) => replayId === openId) ? openId : '';
  const { read, report, miss, again: reread } = useSettle(opened);
  /** 战绩和结算对不上的几局：不计入胜率。只看已经点开过的，不为了核对去读别的。 */
  const issues = useMemo(() => {
    const found = new Map<ProfileMatch, string>();
    for (const row of ten) {
      const settled = read.get(row.replayId ?? '');
      const issue = settled && matchResultIssue(row, gameCatalog.modes, target, { modeId: settled.meta.modeId, win: settled.meta.win, players: settled.players });
      if (issue) found.set(row, issue);
    }
    return found;
  }, [ten, read, target]);

  const seen = useMemo<Seen | null>(() => {
    if (!shown) return null;
    const records = [...reviewedMatches(shown.records, issues)];
    return { name, self, few, level: shown.level, sum: sumOf({ career: shown.career, records }), stats: personalStats(records, gameCatalog.modes, 10), last: lastOf(records) };
  }, [shown, issues, name, self, few]);

  const failed = !seen && trouble ? TROUBLE[trouble.why] : null;
  /** 没有读到的是自己同步过的那一份，这时还不知道自己是谁。 */
  const lost = failed && !target;
  const lines: Lines = seen ? titleOf(seen, zh)
    : lost ? (zh ? ['你的战绩，', '暂时没有读到。'] : ['Your record', 'did not load.'])
    : failed ? failed[zh ? 'zh' : 'en']
      : reading ? (zh ? ['正在读取', self || early ? '你的战绩。' : '这位玩家的战绩。'] : ['Loading', self || early ? 'your record.' : 'this record.'])
        : zh ? ['填一个 UID，', '看最近的战绩。'] : ['Enter a UID', 'to see a record.'];
  const lead = seen ? leadOf(seen, zh)
    : lost ? (zh ? '没有读到你同步过的对局，请重试。也可以填一个 UID，查公开的最近几局。' : 'Your synced matches did not load. Try again, or enter a UID to see the public recent ones.')
    : failed ? failed.how[zh ? 0 : 1]
      : reading ? ''
        : zh ? '不用登录就能查。能看到胜率、最近十局、每一局四个人的结算，还有常用的角色和模式。UID 在游戏的个人资料页可以找到。' : 'No sign-in needed. You get the win rate, the last ten matches, everyone’s results for each one, and the usual characters and modes. The UID is on the profile page in the game.';

  // 查完了念一声现在是谁。看结算的时候另外念。
  const waited = useRef(reading);
  useEffect(() => {
    if (reading) waited.current = true;
    else if (waited.current) tell(lines.join(zh ? '' : ' '));
    // 只在读完的那一下念。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [reading, target]);

  // 点了名字去看别的玩家，刚才点的那一行没有了：焦点交给正文，从头读起。
  const before = useRef(written);
  useEffect(() => {
    if (before.current === written) return;
    before.current = written;
    handFocus(mainSpot());
  }, [written]);

  // 从回放、别的玩家那里退回来：焦点放回刚才点的那一个。
  const settled = useRef('');
  useEffect(() => {
    if (!seen || settled.current === key) return;
    settled.current = key;
    if (went.key !== key) return;
    went.key = '';
    handFocus(document.querySelector<HTMLElement>(went.at), mainSpot());
  }, [seen, key]);
  const leave = useCallback((at: string) => {
    Object.assign(went, { key, at });
  }, [key]);
  const leaveTen = useCallback((id: string) => leave(`[data-replay="${id}"]`), [leave]);

  /** 刚刚在哪一条历史里点开的；退回来时就开着的不算。 */
  const clicked = useRef('');
  useEffect(() => {
    clicked.current = '';
  }, [key]);
  const isNew = useCallback(() => clicked.current === key, [key]);
  const opening = useMemo(() => ({
    id: opened,
    onOpen: (id: string) => {
      clicked.current = key;
      opens.set(key, id);
      setOpen({ key, id });
    },
  }), [opened, key]);
  const doubted = useCallback((row: ProfileMatch, inZh: boolean) => {
    if (!issues.has(row)) return resultOf(row, inZh);
    return { won: false, known: false, mark: inZh ? '待核实' : 'Unclear', said: inZh ? '结果待核实' : 'result unclear' };
  }, [issues]);

  const wait = useLeft(trouble?.until ?? 0);
  const [text] = useState(lastUid);
  /** 没有读到最新的：现在画着的是哪里来的。 */
  const stale = kept && !player && !own.trouble ? syncedSaid(own.history?.observedAt, today, zh)
    : self && !kept && own.trouble ? (zh ? '没有读到同步过的对局，这里只有公开的最近几局。' : 'Your synced matches did not load. These are only your public recent ones.')
      : zh ? '没有读到最新的战绩，这里是上一次读到的。' : 'The latest record did not load. This is from the last time.';
  const rate = <Rate wins={seen?.sum.wins ?? 0} decided={seen?.sum.decided ?? 0} fresh={Boolean(seen) && waited.current} waiting={!seen} />;
  const title = !seen || self ? (zh ? '我的战绩' : 'My record') : zh ? `${name}的战绩` : `${name}’s record`;
  return (
    <Page title={title} className="xst xsl-thick xsme">
      <div className="xsw-wrap xsl-two xsl-deck" data-beside="" style={{ '--dot': `${dot}px` } as CSSProperties}>
        <StatsWay on="me" />
        <div className="xsl-main xsr-main">
          <Head lines={lines}>
            {small && (seen || reading) && <div key="rate" className="xsl-side xsr-side">{rate}</div>}
            {lead && <p key="lead" className="xsa-lead"><Clauses text={lead} /></p>}
            <Ask
              key="ask"
              uid={target}
              written={written}
              text={written || own.uid || text}
              busy={reading}
              failed={Boolean(trouble) && trouble?.why !== 'missing'}
              wait={wait}
              onAsk={(uid) => setParams({ uid })}
              onAgain={again}
            >
              {own.uid && !self && <Link className="xs-btn xs-btn--outline" to={{ search: '' }}>{zh ? '查看我的战绩' : 'See my record'}</Link>}
              {self && <Link className="xs-btn xs-btn--outline" to="/account">{zh ? '前往战绩主页' : 'Go to my profile'}</Link>}
              {!own.uid && !target && own.trouble && (
                <Once
                  className="xs-btn xs-btn--outline"
                  aria-disabled={wait > 0 || undefined}
                  onPick={() => {
                    if (wait > 0) return;
                    own.again();
                    // 正在读的时候没有这个按钮。
                    hand(mainSpot);
                  }}
                >
                  {zh ? '重试' : 'Try again'}<Wait seconds={wait} />
                </Once>
              )}
              {!own.uid && !own.busy && !own.trouble && (
                <Link className="xs-link" to="/account?tab=game-bindings">
                  {own.refused && own.refused !== 'expired' ? (zh ? '前往游戏账号' : 'Go to your game accounts') : zh ? '登录游戏账号，查看已经同步过的对局' : 'Sign in to a game account to see your synced matches'}
                </Link>
              )}
            </Ask>
            {own.refused && !written && <p key="refused" className="xsw-error" role="alert">{REFUSED[own.refused][zh ? 0 : 1]}</p>}
            {seen && trouble && <p key="stale" className="xsw-error" role="alert">{[stale, TROUBLE[trouble.why].how[zh ? 0 : 1]].join(zh ? '' : ' ')}</p>}
            {seen && self && own.empty && <p key="sync" className="xsme-tip">{zh ? '这里只有公开的最近几局。在星枢启动器里同步游戏数据后，可以看到全部对局。' : 'Only your public recent matches are here. Sync in the XingShu launcher to see all of them.'}</p>}
          </Head>
        </div>
        {!small && <aside className="xsl-side xsr-side">{rate}</aside>}
        {seen && shown && (
          <div className="xsr-wide">
            {ten.length > 0 && <Ten key={`ten:${target}`} rows={ten} today={today} cn link={replayOf} result={doubted} opening={opening} onLeave={leaveTen} />}
            {opened && <Settle id={opened} isNew={isNew} report={report} miss={miss} issue={issues.get(ten.find(({ replayId }) => replayId === opened)!) ?? ''} career={seen.sum.from === 'career'} uid={target} onAgain={reread} onLeave={leave} />}
            <Cast key={`cast:${target}`} stats={seen.stats} few={few} onLeave={leave} />
            <Rules history={shown} few={few} empty={self && own.empty} today={today} />
          </div>
        )}
      </div>
    </Page>
  );
}

/** few 是只有公开的最近几局；empty 是看自己的，还没有同步过。 */
function Rules({ history: { records, career, includesPublic }, few, empty, today }: { history: PlayerHistory; few: boolean; empty: boolean; today: number }) {
  const zh = useZh();
  if (!records.length) return null;
  const from = dateOf(calendarDay(new Date(records[records.length - 1].time)), today, zh);
  const parts = zh
    ? [
      few ? `公开的战绩只有最近 ${records.length} 局，最早一局在 ${from}。角色、模式、名次都只数这几局${career ? '，总局数和胜率来自游戏里的生涯统计' : ''}。` : `数的是已经同步的${includesPublic ? '和公开的' : ''} ${say(records.length)} 局，最早一局在 ${from}${career ? '。总局数和胜率来自游戏里的生涯统计' : ''}。`,
      empty && '在星枢启动器里同步过以后，这里会数全部对局。',
      '合作局通关算赢，个人对战第一名算赢；组队、新手、单人和练习局没有个人名次，不算输赢，也会打断连胜。',
      '角色和模式里，分出输赢的不到 5 局时，只写赢了几局，不写胜率。',
      '单局结算来自官方的回放，过一段时间官方会删掉，之后就看不到了；击倒里包含怪物。',
    ]
    : [
      few ? `Public records cover only the last ${records.length} matches, the oldest from ${from}. Characters, modes and placements count just those${career ? '; the totals and win rate come from the game’s own career stats' : ''}. ` : `This counts the ${say(records.length)} synced${includesPublic ? ' and public' : ''} matches, the oldest from ${from}${career ? '. The totals and win rate come from the game’s own career stats' : ''}. `,
      empty && 'Sync in the XingShu launcher and all of your matches will count here. ',
      'Clearing a co-op match counts as a win, and so does first place in solo PvP; team, tutorial, solo and practice matches have no personal rank, count as neither, and break a streak. ',
      'For a character or mode with fewer than 5 decided matches, the number of wins is shown instead of a win rate. ',
      'Match results come from the game’s own replays, which are deleted after a while. Knockouts include monsters.',
    ];
  return (
    <details className="xsr-rules">
      <summary>{zh ? '这些数字怎么算' : 'How these numbers work'}</summary>
      <p>{parts.filter(Boolean).join('')}</p>
    </details>
  );
}
