import type { ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { nativeLoginIssue } from '../../../shared/profileLibrary';
import { Swap } from '../controls';
import { Mark } from '../Glyph';
import { useLaunch, useWatchGame } from '../launchController';
import { LaunchHere, LaunchSaid } from '../LaunchKey';
import { pluginBlocks, type PluginIssue } from '../pluginIssue';
import { accountChoices, AccountPick, cloudStage, LibraryTrouble, outOfReach, Reread } from './AccountBar';
import { whenWords } from './matchWords';
import { loginExpired, type Library } from './useLibrary';

/**
 * 还没有账号资料可看时，标题下面写什么、给什么按钮。对战记录、玩家资料、角色图鉴的“已拥有”共用。
 * 一次只指一条走得下去的路：没读到就重试，能同步就同步，要先开游戏的就开游戏。
 * issue 是星枢插件现在装不上的原因，这时启动游戏也同步不了，只能从云端走。
 */
export function LibraryGate({ library, zh, issue }: { library: Library; zh: boolean; issue?: PluginIssue | null }) {
  const launch = useLaunch();
  useWatchGame();
  const { phase, sessions, session, busy, error, notice, retrying, retried } = library;
  const signIn = zh ? '登录游戏账号' : 'Sign in to a game account';
  const toAccounts = (words: string, main: boolean) => (
    <Link className={main ? 'xs-btn xs-btn--primary' : 'xs-btn xs-btn--quiet'} to="/player/accounts">
      {words}
    </Link>
  );
  /** 点了以后的结果。里面请人“刷新”的，后面就放一个。 */
  const said = (result: string) =>
    result && (
      <p className="xs-gate-result" role="status">
        {result}
        {!busy && result.includes('刷新') && <Reread state={library} zh={zh} />}
      </p>
    );
  const gate = (note: ReactNode, actions?: ReactNode, after?: ReactNode) => (
    <div className="xs-gate">
      <p className="xs-gate-note">{note}</p>
      {actions && <div className="xs-look-actions">{actions}</div>}
      {after}
    </div>
  );

  if (phase === 'ready') return null;
  if (phase === 'reading') return gate(zh ? '正在读取本机和云端保存的账号资料。' : 'Reading the account data saved here and in the cloud.');

  if (phase === 'pick') {
    return (
      <div className="xs-gate">
        <ul className="xs-gate-pick">
          {accountChoices(library, zh).map((choice) => (
            <li key={choice.key}>
              <button type="button" onClick={() => library.select(choice.key)}>
                <strong>{choice.name}</strong>
                <span>{choice.note}</span>
                <span>
                  {choice.syncedAt
                    ? zh ? `${whenWords(choice.syncedAt, true)} 同步` : `Synced ${whenWords(choice.syncedAt, false)}`
                    : zh ? '尚未同步' : 'Not synced yet'}
                </span>
                <Mark name="go" />
              </button>
            </li>
          ))}
        </ul>
        {/* 原来看的那个账号不在里面时，多半就是下面这个原因。 */}
        {loginExpired(notice) || (error && !notice) ? <LibraryTrouble state={library} zh={zh} /> : said(notice)}
      </div>
    );
  }

  if (phase === 'sync') {
    const words = zh ? ['同步游戏数据', '正在同步…'] : ['Sync game data', 'Syncing…'];
    const how = session
      ? zh ? '游戏已连接。请停在大厅，然后同步。' : 'The game is connected. Stay in the lobby, then sync.'
      : zh
        ? '此账号已在云端登录，无需启动游戏。检测到在线时会跳过同步。隐身在线可能无法识别，手动同步可能导致游戏掉线。'
        : 'This account is signed in to the cloud. Sync skips accounts detected online. If you are invisible, syncing may disconnect your game.';
    return (
      <div className="xs-gate">
        <AccountPick state={library} zh={zh} />
        <p className="xs-gate-note">{how}</p>
        <div className="xs-look-actions">
          <button type="button" className="xs-btn xs-btn--primary" aria-disabled={busy || undefined} aria-busy={busy || undefined} onClick={() => !busy && void library.sync()}>
            <Swap words={words} now={words[busy ? 1 : 0]} />
          </button>
        </div>
        {said(notice || cloudStage(library, zh))}
        {/* 上面那句已经请人刷新的，说的是同一次没读到。 */}
        {error && !notice.includes('刷新') && <LibraryTrouble state={library} zh={zh} />}
      </div>
    );
  }

  // 登录过期以后，云端的资料再重试也读不到，要先重新登录。
  if (loginExpired(notice)) {
    return gate(
      zh ? '游戏账号的登录已过期。重新登录后，即可从云端同步。' : 'The game account sign-in has expired. Sign in again to sync from the cloud.',
      toAccounts(zh ? '重新登录' : 'Sign in again', true),
    );
  }

  if (phase === 'failed') {
    const login = nativeLoginIssue();
    const words = zh ? ['重试', '正在重试…'] : ['Try again', 'Trying…'];
    return gate(
      login === 'forbidden'
        ? zh ? '登录的游戏账号暂时无权读取云端资料，请稍后重试。' : 'The signed-in game account cannot read its cloud data right now. Try again later.'
        : login === 'storage'
          ? zh ? '未能读取本机保存的登录状态，请重试；如果仍未成功，请重新登录游戏账号。' : 'The saved sign-in could not be read. Try again; if it still fails, sign in to the game account again.'
          : zh ? '账号资料没有全部读取成功，请检查网络后重试。' : 'Some account data could not be read. Check your network and try again.',
      <>
        <button type="button" className="xs-btn xs-btn--primary" aria-disabled={retrying || undefined} aria-busy={retrying || undefined} onClick={() => void library.retry()}>
          <Swap words={words} now={words[retrying ? 1 : 0]} />
        </button>
        {toAccounts(zh ? '查看游戏账号' : 'Open Game accounts', false)}
      </>,
      said(retried && !retrying ? (zh ? '重试后仍未成功。' : 'Still no luck after trying again.') : ''),
    );
  }

  const blocked = outOfReach(library, issue);
  if (blocked) {
    const why = pluginBlocks(blocked, { zh: '从游戏同步', en: 'syncing from the game' }, zh);
    return gate(zh ? `${why}登录游戏账号后，可以从云端同步。` : `${why} Sign in to a game account to sync from the cloud.`, toAccounts(signIn, true), said(notice));
  }
  const running = launch.action === 'running' && !launch.busy;
  const connected = sessions.some((entry) => entry.connectionState === 'CONNECTED');
  return gate(
    connected
      ? zh ? '游戏已连接。在游戏中登录并进入大厅后，这里会显示可以同步的账号。' : 'The game is connected. Sign in and reach the lobby; the account will show up here.'
      : running
        ? zh ? '游戏正在运行，正在等待它连接星枢。进入大厅后，这里会显示可以同步的账号。' : 'The game is running. Once it connects and reaches the lobby, the account will show up here.'
        : zh ? '从星枢启动游戏并进入大厅后，即可同步。也可以登录游戏账号，不启动游戏直接同步。' : 'Launch the game from XingShu and reach the lobby to sync, or sign in to a game account to sync without the game.',
    <>
      <LaunchHere />
      {toAccounts(signIn, false)}
    </>,
    <>
      {said(notice)}
      <LaunchSaid />
    </>,
  );
}
