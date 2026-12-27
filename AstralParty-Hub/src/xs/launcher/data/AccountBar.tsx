import { useState } from 'react';
import { Link } from 'react-router-dom';
import { accountKey, sessionKey } from '../../../shared/gameLibrary';
import { plainRichGameName } from '../../../shared/richGameName';
import type { LibraryState } from '../../../pages/player/LibraryUI';
import { Swap } from '../controls';
import { pluginBlocks, type PluginIssue } from '../pluginIssue';
import { channelName, sinceWords, whenWords } from './matchWords';
import { loginExpired, readNow, saysExpired } from './useLibrary';
import './data.css';

/**
 * 现在从游戏里读不到数据的原因：插件装不上，也没有哪处游戏正连着星枢。
 * 有游戏连着，说明插件在起作用，差的只是登录或选对账号，不能怪到插件上。
 */
export function outOfReach(state: LibraryState, issue?: PluginIssue | null): PluginIssue | null {
  return issue && !state.sessions.some((session) => session.connectionState === 'CONNECTED') ? issue : null;
}

const syncing = { zh: '从游戏同步', en: 'syncing from the game' };

export interface AccountChoice {
  key: string;
  name: string;
  /** 哪个渠道、什么 UID。 */
  note: string;
  /** 上次什么时候同步的；没同步过的为空。 */
  syncedAt: string;
}

/** 能看或者能同步的账号，一个一条。云端登录着、游戏里正开着的，没同步过也算。 */
export function accountChoices(state: LibraryState, zh: boolean): AccountChoice[] {
  const { accounts, cloud, cloudKey, sessions } = state;
  const note = (platform: string, uid: string | number) => `${channelName(platform, zh)}${zh ? '，' : ', '}UID ${uid}`;
  const choices = new Map<string, AccountChoice>();
  const add = (choice: AccountChoice) => {
    if (!choices.has(choice.key)) choices.set(choice.key, choice);
  };
  for (const account of accounts) {
    const { name, playerId } = account.snapshot;
    add({ key: accountKey(account), name: plainRichGameName(name, zh ? '未命名玩家' : 'Unnamed player'), note: note(account.platform, playerId), syncedAt: account.observedAt });
  }
  if (cloud.identity) {
    const { uid, nick, platform } = cloud.identity;
    add({ key: cloudKey, name: plainRichGameName(nick, zh ? '已登录的账号' : 'Signed-in account'), note: note(platform || 'PHONE_CN', uid), syncedAt: '' });
  }
  for (const session of sessions) {
    if (!session.livePlayerId || session.connectionState !== 'CONNECTED') continue;
    add({ key: sessionKey(session), name: zh ? '游戏中的账号' : 'The account in the game', note: note(session.platformId, session.livePlayerId), syncedAt: '' });
  }
  return [...choices.values()];
}

/** 看的是哪个账号：只有一个时写出来，不止一个时在这里换。 */
export function AccountPick({ state, zh }: { state: LibraryState; zh: boolean }) {
  const choices = accountChoices(state, zh);
  const current = choices.find((choice) => choice.key === state.key);
  if (!choices.length) return null;
  if (current && choices.length === 1) {
    return (
      <p className="xs-data-who">
        <strong>{current.name}</strong>
        <span>{current.note}</span>
      </p>
    );
  }
  return (
    <select className="xs-select xs-data-pick" aria-label={zh ? '选择游戏账号' : 'Game account'} value={current?.key ?? ''} onChange={(event) => state.select(event.target.value)}>
      {!current && <option value="">{zh ? '请选择账号' : 'Pick an account'}</option>}
      {choices.map(({ key, name, note, syncedAt }) => (
        <option key={key} value={key}>
          {[name, note, syncedAt ? '' : zh ? '尚未同步' : 'not synced yet'].filter(Boolean).join(zh ? '，' : ', ')}
        </option>
      ))}
    </select>
  );
}

/** 上次离开这一页以前点的同步，云端还在做：做到哪一步了。 */
export function cloudStage({ isCloud, cloud }: LibraryState, zh: boolean): string {
  if (!isCloud || cloud.sync?.status !== 'running') return '';
  const { stage } = cloud.sync;
  return zh ? `云端仍在同步${stage ? `：${stage}` : '…'}` : `Still syncing in the cloud${stage ? `: ${stage}` : '…'}`;
}

/** 现在怎样才能同步。要在点同步之前就看得到。 */
export function syncNote(state: LibraryState, zh: boolean, issue?: PluginIssue | null): string {
  const blocked = outOfReach(state, issue);
  if (state.session) return zh ? '游戏已连接，可直接同步。' : 'The game is connected, so you can sync now.';
  if (state.isCloud)
    return zh
      ? '检测到在线时会跳过同步。隐身在线可能无法识别，手动同步可能导致游戏掉线。'
      : 'Sync skips accounts detected online. If you are invisible, syncing may disconnect your game.';
  if (blocked) return pluginBlocks(blocked, syncing, zh);
  return zh ? '启动此账号的游戏并进入大厅后，才能再次同步。' : 'Launch the game for this account and reach the lobby to sync again.';
}

/** 资料没有读到的原因。后半句“本机资料仍可查看”，一份资料都没有时不说。 */
export function libraryError({ accounts, error }: LibraryState): string {
  return accounts.length ? error : error.replace('，本机资料仍可查看', '');
}

/** 跟在一句话后面的按钮，前面空一点。用空格来空：按钮掉到下一行时，不会往里缩一截。 */
const gap = <span className="xs-data-bar-gap"> </span>;

/** “刷新”：现在就重读一遍账号资料。平时会自己重读，只放在请人刷新的那句话、没读到的原因后面。 */
export function Reread({ state, zh }: { state: LibraryState; zh: boolean }) {
  const [reading, setReading] = useState(false);
  const words = zh ? ['刷新', '正在刷新…'] : ['Refresh', 'Refreshing…'];
  const reread = async () => {
    if (reading) return;
    setReading(true);
    await readNow(state.refresh).finally(() => setReading(false));
  };
  return (
    <>
      {gap}
      <button type="button" className="xs-link xs-data-bar-again" aria-disabled={reading || undefined} aria-busy={reading || undefined} onClick={() => void reread()}>
        <Swap words={words} now={words[reading ? 1 : 0]} />
      </button>
    </>
  );
}

/** 账号资料没有全部读到的原因，后面跟着走得通的一步：登录过期的重新登录，别的刷新一次。 */
export function LibraryTrouble({ state, zh }: { state: LibraryState; zh: boolean }) {
  const { busy, notice } = state;
  return (
    <p className="xs-data-bar-error" role="status">
      {loginExpired(notice) ? (
        <>
          {zh ? '游戏账号的登录已过期，重新登录后才能从云端同步。' : 'The game account sign-in has expired. Sign in again to sync from the cloud.'}
          {gap}
          <Link className="xs-link xs-data-bar-again" to="/player/accounts">
            {zh ? '重新登录' : 'Sign in again'}
          </Link>
        </>
      ) : (
        <>
          {libraryError(state)}
          {/* 提示里也请人刷新的，那句话后面已经有一个了。同步途中不重读：重读会让这次同步没有下文。 */}
          {!busy && !notice.includes('刷新') && <Reread state={state} zh={zh} />}
        </>
      )}
    </p>
  );
}

/**
 * 数据页共用的一条：看的是哪个账号、什么时候同步的、再同步一次。
 * 本机的资料每隔几秒、云端的每隔几分钟会自己重读，平时不用刷新；读取出错、或者提示里请人刷新时才给出“刷新”。
 * issue 是星枢插件现在装不上的原因，这时从游戏里同步不了。main：这一页没有别的事可做，同步就是主按钮。
 */
export function AccountBar({ state, zh, issue, main = false }: { state: LibraryState; zh: boolean; issue?: PluginIssue | null; main?: boolean }) {
  const { account, session, isCloud, busy, error, notice } = state;
  const canSync = Boolean(session) || isCloud;
  // 点同步才查出登录过期的，由下面那一行来说，那里有“重新登录”。
  const expired = saysExpired(notice);
  const said = (expired ? '' : notice) || cloudStage(state, zh);
  const words = zh ? ['同步游戏数据', '正在同步…'] : ['Sync game data', 'Syncing…'];

  return (
    <div className="xs-data-bar">
      <div className="xs-data-bar-row">
        <AccountPick state={state} zh={zh} />
        <p className="xs-data-bar-note" id="xs-data-bar-note" role="status">
          {account && <span>{zh ? `上次同步于${sinceWords(account.observedAt)}` : `Last synced ${whenWords(account.observedAt, false)}`}</span>}
          <span data-said={said ? true : undefined}>
            {said || syncNote(state, zh, issue)}
            {!busy && notice.includes('刷新') && <Reread state={state} zh={zh} />}
          </span>
        </p>
        <button
          type="button"
          className={`xs-btn ${main ? 'xs-btn--primary' : 'xs-btn--outline'}`}
          aria-describedby="xs-data-bar-note"
          aria-disabled={busy || !canSync || undefined}
          aria-busy={busy || undefined}
          onClick={() => !busy && canSync && void state.sync()}
        >
          <Swap words={words} now={words[busy ? 1 : 0]} />
        </button>
      </div>
      {(error || expired) && <LibraryTrouble state={state} zh={zh} />}
    </div>
  );
}
