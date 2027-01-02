import { useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { characterName, gameCatalog, isPreviewCharacter } from '../../../shared/gameLibrary';
import { matchModeName } from '../../../shared/matchRating';
import { matchResult, replayLookupId } from '../../../shared/matchResults';
import { careerTotals } from '../../../shared/personalStats';
import { plainRichGameName } from '../../../shared/richGameName';
import { isTauriRuntime } from '../../../shared/runtime';
import { fetchPublicPlayer, type PublicPlayerSnapshot } from '../../../shared/webCloudClient';
import { CareerBlock } from '../CareerBlock';
import { Swap } from '../controls';
import { counted } from '../counted';
import { errorText } from '../errorText';
import { Mark } from '../Glyph';
import { useLaunch } from '../launchController';
import { usePluginGate } from '../launchNotes';
import { useCameBack } from '../trail';
import { AccountBar } from './AccountBar';
import { Bag } from './Bag';
import { LibraryGate } from './LibraryGate';
import { ResultTile, resultWords, sinceWords, whenWords } from './matchWords';
import { change, creditTier, quitRate, usePlayerCredit } from './playerCredit';
import { useLibrary } from './useLibrary';
import './data.css';

const LAST_UID_KEY = 'xingshu.public.lastUid';

/** 刚查到的那位玩家。看完他的回放返回时还在，不用再查一次。 */
let looked: PublicPlayerSnapshot | null = null;

function lookupError(issue: unknown, zh: boolean): string {
  if (issue instanceof Error && issue.name === 'AbortError') return zh ? '查询超时，请检查网络后重试。' : 'The lookup timed out. Check your network and try again.';
  const message = errorText(issue, zh);
  // 写给玩家看的原因都是中文，剩下的是英文代号和程序自己的报错。
  if (!/\p{Script=Han}/u.test(message)) return zh ? '未能读取这位玩家的资料，请稍后重试。' : 'This player could not be read. Try again later.';
  return message;
}

function onlineWords(player: PublicPlayerSnapshot, zh: boolean): string {
  const busy = player.inMatch || player.busy;
  const now = player.invisible
    ? zh ? (busy ? '隐身，正在对局' : '隐身在线') : busy ? 'Invisible, in a match' : 'Invisible'
    : player.online
      ? zh ? (busy ? '在线，正在对局或房间中' : '在线') : busy ? 'Online, in a match or room' : 'Online'
      : zh ? '离线' : 'Offline';
  return player.cached ? (zh ? `上次看到时${now}` : `${now} when last seen`) : now;
}

/** 按 UID 查任何玩家公开的资料和最近几局，不用登录。 */
function UidLookup({ zh }: { zh: boolean }) {
  const cameBack = useCameBack();
  const [uid, setUid] = useState(() => {
    try {
      return localStorage.getItem(LAST_UID_KEY) || '';
    } catch {
      return '';
    }
  });
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');
  const [player, setPlayer] = useState(cameBack ? looked : null);
  // 没查完就离开的，不再等它：晚到的结果会顶掉下次查到的人。
  const asking = useRef<AbortController | null>(null);
  useEffect(() => () => asking.current?.abort(), []);

  const lookup = async (event: FormEvent) => {
    event.preventDefault();
    if (loading) return;
    const clean = uid.trim();
    if (!clean) {
      setError(zh ? '请先输入对方的游戏 UID。' : 'Enter the player’s game UID first.');
      return;
    }
    setLoading(true);
    setError('');
    const request = new AbortController();
    asking.current = request;
    try {
      const found = await fetchPublicPlayer(clean, request.signal);
      if (request.signal.aborted) return;
      looked = found;
      setPlayer(found);
      try {
        localStorage.setItem(LAST_UID_KEY, found.uid || clean);
      } catch {
        // 存不下就算了，下次重新输入。
      }
    } catch (issue) {
      if (!request.signal.aborted) setError(lookupError(issue, zh));
    } finally {
      if (!request.signal.aborted) setLoading(false);
    }
  };

  const words = zh ? ['查询玩家', '正在查询…'] : ['Look up', 'Looking up…'];
  return (
    <aside className="xs-page-side xs-record" aria-labelledby="xs-lookup-title">
      <section>
        <h2 className="xs-h-section" id="xs-lookup-title">
          {zh ? '查询其他玩家' : 'Look up a player'}
        </h2>
        <p className="xs-record-say">{zh ? '输入游戏 UID，查看对方公开的战绩，无需登录。' : 'Enter a game UID to see that player’s public record. No sign-in needed.'}</p>
        <form className="xs-lookup-form" onSubmit={(event) => void lookup(event)}>
          <input
            className="xs-input"
            inputMode="numeric"
            aria-label={zh ? '游戏 UID' : 'Game UID'}
            placeholder={zh ? '例如 1556514' : 'e.g. 1556514'}
            value={uid}
            readOnly={loading}
            onChange={(event) => setUid(event.target.value)}
          />
          <button type="submit" className="xs-btn xs-btn--outline" aria-disabled={loading || undefined} aria-busy={loading || undefined}>
            <Swap words={words} now={words[loading ? 1 : 0]} />
          </button>
        </form>
        {error && (
          <p className="xs-note xs-look-note" role="alert">
            {error}
          </p>
        )}
      </section>

      {player && <Looked player={player} zh={zh} />}
    </aside>
  );
}

/** 查到的那位玩家：战绩和“我的战绩”画法一样，好对着看。 */
function Looked({ player, zh }: { player: PublicPlayerSnapshot; zh: boolean }) {
  const { career } = player;
  const totals = careerTotals(career);
  const recent = (player.matches ?? []).slice(0, 10);
  const credit = usePlayerCredit(player.uid);
  const facts: Array<[string, number | string | undefined]> = [
    [zh ? '等级' : 'Level', player.level],
    [zh ? '角色' : 'Characters', career?.heroes],
    [zh ? '皮肤' : 'Skins', career?.skins],
    [zh ? '收到点赞' : 'Praise', player.praise],
    [zh ? '信誉分' : 'Credit', credit?.score],
    [zh ? '拔线率' : 'Quit rate', credit ? quitRate(credit) : undefined],
  ];
  return (
    <>
      <section className="xs-lookup" aria-live="polite">
        <h3 className="xs-figure-line">{plainRichGameName(player.nick, `UID ${player.uid}`)}</h3>
        <p className="xs-record-say">
          UID {player.uid}
          {zh ? '，' : ', '}
          {onlineWords(player, zh)}
          {player.observedAt && (zh ? `，查询于${sinceWords(player.observedAt)}` : `, read ${whenWords(player.observedAt, false)}`)}
        </p>
        {totals ? <CareerBlock career={{ name: player.nick, ...totals }} zh={zh} /> : <p className="xs-record-say">{zh ? '暂无这位玩家的累计战绩。' : 'No career totals for this player.'}</p>}
        <dl className="xs-record-now">
          {facts.map(([name, value]) => (
            <div key={name}>
              <dt>{name}</dt>
              <dd>{value?.toLocaleString() ?? '—'}</dd>
            </div>
          ))}
        </dl>
      </section>

      {recent.length > 0 && (
        <section>
          <h3 className="xs-h-section">{zh ? `最近公开的 ${recent.length} 局` : `Last ${counted(recent.length, 'public match', 'public matches')}`}</h3>
          <ul className="xs-lookup-games">
            {recent.map((match, index) => {
              const result = matchResult(match.rank, match.mapId, gameCatalog.modes);
              const replayId = replayLookupId(match.replayId);
              const body = (
                <>
                  <ResultTile result={result} zh={zh} />
                  <strong>{characterName(match.heroId)}</strong>
                  <time>{whenWords(match.time, zh)}</time>
                  <span>
                    {matchModeName(match.mapId, gameCatalog.modes)}
                    {zh ? '，' : ', '}
                    {resultWords(result, zh)}
                  </span>
                  {replayId && (
                    <em>
                      {zh ? '回放' : 'Replay'}
                      <Mark name="go" />
                    </em>
                  )}
                </>
              );
              return (
                <li key={`${match.time}-${match.heroId}-${index}`}>
                  {replayId ? <Link to={`/player/replay?mid=${encodeURIComponent(replayId)}&server=cn`}>{body}</Link> : <div>{body}</div>}
                </li>
              );
            })}
          </ul>
        </section>
      )}
    </>
  );
}

/** 一格数字：上面是什么，中间多少，下面补一句。能点的通往专门看它的那一页；state 说到了那一页先看什么。 */
function Stat({ name, value, note, to, state }: { name: string; value: ReactNode; note?: string; to?: string; state?: unknown }) {
  const body = (
    <>
      <span>
        {name}
        {to && <Mark name="go" />}
      </span>
      <strong>{value}</strong>
      {note && <small>{note}</small>}
    </>
  );
  return (
    <li>
      {to ? (
        <Link to={to} state={state}>
          {body}
        </Link>
      ) : (
        body
      )}
    </li>
  );
}

/** 自己在星枢的信誉，和游戏里“信誉分”那一页是同一份。没读到就照实说，别的资料照看。 */
function Credit({ uid, zh }: { uid: string | number; zh: boolean }) {
  const credit = usePlayerCredit(uid);
  const parts = credit?.breakdown;
  // 社区风险总是扣分，管理员可能加也可能扣。平常都是 0，不用说。
  const other = parts ? parts.adminDelta - Math.abs(parts.communityRiskPenalty) : 0;
  const wait = credit === null ? (zh ? '暂未读取' : 'Not read yet') : zh ? '正在读取' : 'Reading';
  const likes = credit && (zh ? `${credit.likesCount.toLocaleString()} 个赞` : counted(credit.likesCount, 'like'));
  return (
    <section className="xs-data-group">
      <h2>
        {zh ? '信誉' : 'Credit'}
        <span>{zh ? '星枢统计，不是游戏官方的' : 'Counted by XingShu, not by the game'}</span>
      </h2>
      <ul>
        <Stat name={zh ? '信誉分' : 'Score'} value={credit?.score ?? '—'} note={credit ? creditTier(credit, zh) : wait} />
        {credit && (
          <>
            {parts && <Stat name={zh ? '打完对局' : 'Matches finished'} value={change(parts.completionBonus)} note={zh ? `起始 ${parts.base} 分` : `Starts at ${parts.base}`} />}
            <Stat name={zh ? '收到的赞' : 'Likes'} value={parts ? change(parts.likesBonus) : credit.likesCount.toLocaleString()} note={parts && likes ? likes : undefined} />
            <Stat
              name={zh ? '拔线' : 'Quitting'}
              value={parts ? change(-Math.abs(parts.disconnectPenalty)) : credit.giveUpCount.toLocaleString()}
              note={zh ? `拔线率 ${quitRate(credit)}` : `${quitRate(credit)} of matches`}
            />
            {other !== 0 && <Stat name={zh ? '其他调整' : 'Other'} value={change(other)} note={zh ? '社区风险和管理员' : 'Community risk and staff'} />}
          </>
        )}
      </ul>
    </section>
  );
}

/** 玩家资料：左边是你自己同步下来的账号、收藏和背包，右边按 UID 查别人。 */
export function ProfilePage() {
  const { zh } = useLaunch();
  const blocker = usePluginGate();
  const desktop = isTauriRuntime();
  const library = useLibrary();
  const { phase } = library;
  const account = library.account ?? null;
  const data = account?.snapshot;

  const playableCharacters = gameCatalog.characters.filter((entry) => !isPreviewCharacter(entry));
  const total = playableCharacters.length;
  const heroes = data ? data.heroes.filter((hero) => playableCharacters.some((entry) => entry.id === hero.id)).length : 0;
  const bonded = data?.heroes.filter((hero) => hero.level >= 6).length ?? 0;
  const { career, battlePass, inventory = [] } = account?.official ?? {};
  const role = account?.role === 'MAIN' ? (zh ? '主账号' : 'Main account') : account?.role === 'USER_SPECTATOR' ? (zh ? '小号' : 'Alt') : '';
  const level = (value: number) => (zh ? `${value} 级` : `${value}`);
  const games = (value: number) => (zh ? `${value.toLocaleString()} 局` : value.toLocaleString());
  const exp = (value: number) => (zh ? `经验 ${value.toLocaleString()}` : `${value.toLocaleString()} exp`);

  const headline = !desktop
    ? zh ? '自己的账号资料要在电脑上的星枢里看。' : 'Your own profile is shown in the desktop app.'
    : data
      ? zh
        ? `${plainRichGameName(data.name, '未命名玩家')}，${data.level} 级，有 ${heroes} 个角色。`
        : `${plainRichGameName(data.name, 'Unnamed player')}, level ${data.level}, ${counted(heroes, 'character')}.`
      : phase === 'reading'
        ? zh ? '正在读取账号资料…' : 'Reading your profile…'
        : phase === 'failed'
          ? zh ? '未能读取账号资料。' : 'Your profile could not be read.'
          : phase === 'pick'
            ? zh ? '请选择要查看的账号。' : 'Which account do you want to see?'
            : zh ? '还没有同步过游戏账号。' : 'No game account has been synced yet.';

  return (
    <div className="xs-page xs-page--pick">
      <div className="xs-page-main xs-data-main">
        <header className="xs-look-head" data-wait={phase === 'reading' || undefined}>
          <h1 className="xs-h-page">{headline}</h1>
          {desktop && phase !== 'reading' && <LibraryGate library={library} zh={zh} issue={blocker} />}
          {phase === 'ready' && <AccountBar state={library} zh={zh} issue={blocker} />}
        </header>

        {data && account && (
          <>
            <div className="xs-stats">
              <section className="xs-data-group">
                <h2>
                  {zh ? '账号' : 'Account'}
                  {role && <span>{role}</span>}
                </h2>
                <ul>
                  <Stat name={zh ? '等级' : 'Level'} value={level(data.level)} note={exp(data.exp)} />
                  {battlePass && <Stat name={zh ? '通行证' : 'Battle pass'} value={level(battlePass.level)} note={exp(battlePass.exp)} />}
                  {career && (
                    <Stat
                      name={zh ? '累计战绩' : 'Career'}
                      value={games(career.matches)}
                      note={
                        zh
                          ? `胜 ${career.wins.toLocaleString()} 局${career.matches ? `，胜率 ${((career.wins / career.matches) * 100).toFixed(1)}%` : ''}`
                          : `${career.wins.toLocaleString()} won`
                      }
                    />
                  )}
                  <Stat
                    name={zh ? '对战记录' : 'Match history'}
                    value={data.matches ? games(data.matches.length) : '—'}
                    note={
                      !data.matches
                        ? zh ? '暂未读取' : 'Not read yet'
                        : data.matches.length
                          ? zh ? '已保存，可逐局查看' : 'Saved, match by match'
                          : zh ? '暂无已保存的对局' : 'None saved yet'
                    }
                    to="/player/matches"
                  />
                </ul>
              </section>

              <Credit uid={data.playerId} zh={zh} />

              <section className="xs-data-group">
                <h2>{zh ? '收藏' : 'Collection'}</h2>
                <ul>
                  <Stat
                    name={zh ? '角色' : 'Characters'}
                    value={`${heroes} / ${total}`}
                    note={heroes < total ? (zh ? `还有 ${total - heroes} 个尚未拥有` : `${total - heroes} to go`) : zh ? '已全部拥有' : 'All owned'}
                    to="/player/characters"
                  />
                  <Stat
                    name={zh ? '羁绊等级合计' : 'Total bond levels'}
                    value={data.heroes.reduce((sum, hero) => sum + hero.level, 0)}
                    note={zh ? `${bonded} 个角色达到 6 级` : `${bonded} at bond 6`}
                  />
                  <Stat name={zh ? '皮肤' : 'Skins'} value={data.skins.length} />
                  <Stat name={zh ? '异画' : 'Alternate art'} value={`${data.altArts.length} / ${gameCatalog.altArts.length}`} to="/player/cards" state={{ xsTab: 'art' }} />
                </ul>
              </section>
            </div>

            {inventory.length > 0 && (
              <section className="xs-data-group" aria-labelledby="xs-bag-title">
                <h2 id="xs-bag-title">
                  {zh ? '背包' : 'Bag'}
                  <span>{zh ? `${inventory.length} 种物品` : counted(inventory.length, 'kind of item', 'kinds of items')}</span>
                </h2>
                <Bag key={`${account.platform}:${data.playerId}`} items={inventory} zh={zh} />
              </section>
            )}
          </>
        )}
      </div>

      <UidLookup zh={zh} />
    </div>
  );
}
