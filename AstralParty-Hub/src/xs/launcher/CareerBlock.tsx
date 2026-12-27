import { useState } from 'react';
import { Link } from 'react-router-dom';
import { characterName, gameCatalog, type PlayedMatch } from '../../shared/gameLibrary';
import { matchResult } from '../../shared/matchResults';
import { Swap } from './controls';
import { counted } from './counted';
import { resultWords } from './data/matchWords';
import { Mark } from './Glyph';
import { useLaunch } from './launchController';
import type { Career, CareerReading } from './useHomeStats';

/** “8,104 局，赢了 7,423 局。”加十二个格子：胜率多高，就填满几格。主页、数据页和玩家资料页共用。whose：写明是哪个游戏账号的。 */
export function CareerBlock({ career, zh, whose = '' }: { career: Career; zh: boolean; whose?: string }) {
  const rate = career.matches > 0 ? (career.wins / career.matches) * 100 : 0;
  const filled = Math.round((rate / 100) * 12);
  return (
    <>
      <p className="xs-figure-line">
        {zh
          ? `${career.matches.toLocaleString()} 局，赢了 ${career.wins.toLocaleString()} 局。`
          : `${counted(career.matches, 'match', 'matches')}, ${career.wins.toLocaleString()} won.`}
      </p>
      <div
        className="xs-cells"
        role="img"
        aria-label={zh ? `胜率 ${rate.toFixed(1)}%，十二格中填满 ${filled} 格` : `Win rate ${rate.toFixed(1)}%, ${filled} of 12 cells filled`}
      >
        {Array.from({ length: 12 }, (_, index) => (
          <span key={index} data-on={index < filled} />
        ))}
      </div>
      <span className="xs-muted xs-career-rate">
        <span>{zh ? `胜率 ${rate.toFixed(1)}%` : `Win rate ${rate.toFixed(1)}%`}</span>
        {whose && <span className="xs-small">{zh ? `游戏账号：${whose}` : `Game account: ${whose}`}</span>}
      </span>
    </>
  );
}

/** 去对战记录页打开某一局时带的话：是谁的、哪一局。 */
export interface OpenMatch {
  uid: string;
  time: number;
  heroId: number;
  mapId?: number;
  replayId?: string;
}

/** 多久以前。一周以上的写日期。 */
function ago(time: number, zh: boolean): string {
  const at = time < 1e12 ? time * 1000 : time;
  const minutes = Math.max(0, Math.floor((Date.now() - at) / 60_000));
  if (minutes < 1) return zh ? '刚刚' : 'just now';
  if (minutes < 60) return zh ? `${minutes} 分钟前` : `${minutes} min ago`;
  if (minutes < 60 * 24) return zh ? `${Math.floor(minutes / 60)} 小时前` : `${Math.floor(minutes / 60)} h ago`;
  if (minutes < 60 * 24 * 7) return zh ? `${Math.floor(minutes / 60 / 24)} 天前` : `${Math.floor(minutes / 60 / 24)} d ago`;
  return new Date(at).toLocaleDateString(zh ? 'zh-CN' : 'en-US', { month: 'long', day: 'numeric' });
}

/** 最近一局：用的谁、什么结果、多久以前。点一下直接打开那一局。 */
export function LastMatch({ match, uid, zh }: { match: PlayedMatch; uid: string; zh: boolean }) {
  const open: OpenMatch = { uid, time: match.time, heroId: match.heroId, mapId: match.mapId, replayId: match.replayId };
  const result = matchResult(match.rank, match.mapId, gameCatalog.modes);
  return (
    <Link className="xs-home-last" to="/player/matches" state={{ xsMatch: open }}>
      <span className="xs-muted">{zh ? '最近一局' : 'Last match'}</span>
      <strong>{characterName(match.heroId)}</strong>
      {result.outcome !== 'unknown' && <span>{resultWords(result, zh)}</span>}
      <time>{ago(match.time, zh)}</time>
      <Mark name="go" />
    </Link>
  );
}

/** 还没有战绩可看时，说清差哪一步。看的是在“游戏账号”页登录的那个账号，和星枢账号无关。 */
export function CareerEmpty({ reading, onRetry }: { reading: CareerReading; onRetry?: () => void }) {
  const { zh, account, accountError } = useLaunch();
  // 点过重试以后按钮一直在，只换字：读的时候收起来，键盘焦点会丢，下面的东西也会跳。
  const [tried, setTried] = useState(false);
  const again = zh ? ['重试', '正在重试…'] : ['Try again', 'Trying…'];
  const trying = tried && reading === 'busy';
  return (
    <>
      <div className="xs-cells" aria-hidden="true">
        {Array.from({ length: 12 }, (_, index) => (
          <span key={index} />
        ))}
      </div>
      <span className="xs-muted">
        {account === undefined
          ? zh ? '正在读取游戏账号…' : 'Reading your game account…'
          : account
            ? reading === 'busy' && !tried
              ? zh ? '正在读取战绩…' : 'Reading your record…'
              : reading === 'failed' || trying
                ? zh ? '未能读取战绩，请检查网络后重试。' : 'Your record could not be read. Check your network and try again.'
                : zh ? '暂无此账号的战绩。未启动游戏时，在“对战记录”页选择此账号并同步，这里就会显示对局数和胜率。' : 'No record for this account yet. With the game closed, pick this account on the Match history page and sync, and your matches and win rate show up here.'
            : accountError
              ? zh ? '未能读取游戏账号，请前往“游戏账号”页查看登录状态。' : 'Your game account could not be read. Check its sign-in on the Game accounts page.'
              : zh ? '在“游戏账号”页登录，再到“对战记录”页同步后，这里会显示你的对局数和胜率。' : 'Sign in on the Game accounts page, then sync on the Match history page, to see your matches and win rate here.'}
      </span>
      {onRetry && account && (reading === 'failed' || trying) && (
        <button
          type="button"
          className="xs-btn xs-btn--outline xs-home-side-btn"
          aria-disabled={trying || undefined}
          aria-busy={trying || undefined}
          onClick={() => {
            if (trying) return;
            setTried(true);
            onRetry();
          }}
        >
          <Swap words={again} now={again[trying ? 1 : 0]} />
        </button>
      )}
      {(account === null || (account && reading === 'done')) && (
        <Link className="xs-btn xs-btn--outline xs-home-side-btn" to={account ? '/player/matches' : '/player/accounts'}>
          {account ? (zh ? '前往对战记录' : 'Open Match history') : zh ? '前往游戏账号' : 'Open Game accounts'}
        </Link>
      )}
    </>
  );
}
