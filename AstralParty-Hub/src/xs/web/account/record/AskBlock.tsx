import { Link, useSearchParams } from 'react-router-dom';
import { useShell, useZh } from '../../shell';
import { useOnce } from '../../useOnce';
import { toTab } from '../tabs';
import { Wait } from '../Wait';
import type { Ask } from './facts';

type Words = {
  title: readonly [string, string?];
  text: string;
  button: string;
  /** 一局都没有读到时，接在原因后面的一句。那时候没有“公开的最近几局”，上面的 text 用不上。 */
  alone?: string;
};

/** 光登录不会同步。从来没有同步过的人扫完码看到的还是那几局，要先说清楚。 */
const ZH_SYNC = '没有在星枢启动器里同步过的账号，还要在启动器里同步一次。';
const ZH_SIGN = '登录这个游戏账号以后，还可以查看已经同步过的战绩。';
const EN_SYNC = ' An account that has never been synced in the XingShu launcher also needs one sync there.';
const EN_SIGN = 'Sign in to this game account to see matches synced earlier.';

const ZH: Readonly<Record<Ask, Words>> = {
  verify: { title: ['核验游戏账号以后，', '这里会画出一整年。'], text: `现在只能看到公开的最近几局。核验以后，还能看到每天打了几局、更早的对局，以及每个角色的胜率。${ZH_SYNC}`, button: '前往核验', alone: '核验这个游戏账号以后，还可以查看已经同步过的战绩。' },
  signin: { title: ['登录游戏账号以后，', '这里会画出一整年。'], text: `现在只能看到公开的最近几局。在“游戏账号”里扫码登录以后，还能看到每天打了几局、更早的对局，以及每个角色的胜率。${ZH_SYNC}`, button: '前往登录', alone: ZH_SIGN },
  again: { title: ['重新登录游戏账号，', '这里会画出一整年。'], text: `游戏账号的登录已经失效，现在只能看到公开的最近几局。${ZH_SYNC}`, button: '前往登录', alone: ZH_SIGN },
  other: { title: ['换成这个账号登录，', '这里会画出一整年。'], text: `这个浏览器里登录的是另一个游戏账号。请先在“游戏账号”里退出，再用正在查看的这个账号扫码登录。${ZH_SYNC}`, button: '前往游戏账号', alone: ZH_SIGN },
  denied: { title: ['暂时无法读取', '更早的对局。'], text: '登录的游戏账号暂时没有读取资料的权限，现在只能看到公开的最近几局。请稍后更新，或者重新登录游戏账号。', button: '前往游戏账号' },
  sync: { title: ['在启动器里同步一次，', '这里会画出一整年。'], text: '星枢还没有收录这个账号的对局。请先在星枢启动器的“游戏账号”页登录这个账号，退出游戏以后，在“对战记录”页选择它，点击“同步游戏数据”。完成后回到这里，点击“更新战绩”。', button: '下载启动器', alone: '已经打过的对局，请先在星枢启动器里登录这个账号，并同步游戏数据。' },
  retry: { title: ['更早的对局', '暂时没有读到。'], text: '现在只能看到公开的最近几局。请稍后重试；重试后仍未成功时，请检查网络连接。', button: '重试' },
  storage: { title: ['无法读取这个浏览器里', '保存的登录。'], text: '请检查浏览器是否允许本站保存数据，或者在“游戏账号”里重新登录。', button: '前往登录' },
};

const EN: Readonly<Record<Ask, Words>> = {
  verify: { title: ['Verify your game account', 'to see a whole year.'], text: `Only your latest public matches show for now. Once verified, you also get matches per day, older matches and win rates per character.${EN_SYNC}`, button: 'Verify it', alone: 'Verify this game account to see matches synced earlier.' },
  signin: { title: ['Sign in to your game', 'to see a whole year.'], text: `Only your latest public matches show for now. Sign in under “Game accounts” to get matches per day, older matches and win rates per character.${EN_SYNC}`, button: 'Sign in', alone: EN_SIGN },
  again: { title: ['Sign in to your game again', 'to see a whole year.'], text: `The game sign-in has expired, so only your latest public matches show.${EN_SYNC}`, button: 'Sign in', alone: EN_SIGN },
  other: { title: ['Sign in with this account', 'to see a whole year.'], text: `This browser is signed in to another game account. Sign out under “Game accounts”, then scan with the account you are viewing.${EN_SYNC}`, button: 'Game accounts', alone: EN_SIGN },
  denied: { title: ['Older matches', 'are not available now.'], text: 'The signed-in game account has no access right now, so only your latest public matches show. Update later, or sign in to the game again.', button: 'Game accounts' },
  sync: { title: ['Sync once in the launcher', 'to see a whole year.'], text: 'XingShu has no matches on file for this account yet. In the launcher, sign in to it under “Game accounts” and quit the game. Then open “Match history”, choose the account and select “Sync game data”. Come back here afterwards and select “Update”.', button: 'Get the launcher', alone: 'For matches you have already played, sign in to this account in the XingShu launcher and sync your game data.' },
  retry: { title: ['Older matches', 'did not load.'], text: 'Only your latest public matches show for now. Try again in a moment, and check your connection if it keeps failing.', button: 'Try again' },
  storage: { title: ['The sign-in saved here', 'could not be read.'], text: 'Check that the browser lets this site store data, or sign in again under “Game accounts”.', button: 'Sign in' },
};

/** 一局都没有读到时，还有哪条路：一句话，和去“游戏账号”那一格的按钮。要在启动器里做的没有按钮。 */
export function wayOf(ask: Ask | null, zh: boolean): { text: string; button?: string } | null {
  const words = ask && (zh ? ZH : EN)[ask];
  return words && words.alone ? { text: words.alone, button: ask === 'sync' ? undefined : words.button } : null;
}

/** 只看得到公开的几局时，左边这一大块写清楚怎样才看得到一整年。 */
export function AskBlock({ ask, busy, wait, onUpdate }: {
  ask: Ask;
  /** 正在更新。 */
  busy: boolean;
  /** 还要几秒才能再更新。 */
  wait: number;
  onUpdate: () => void;
}) {
  const zh = useZh();
  const [params] = useSearchParams();
  const { openDownload } = useShell();
  const update = useOnce(onUpdate);
  const { title, text, button } = (zh ? ZH : EN)[ask];
  return (
    <section className="xsr-ask">
      <h2 className="xs-serif">{title.map((line) => <span key={line}>{line} </span>)}</h2>
      <p>{text}</p>
      <div className="xsw-acts">
        {ask === 'sync' ? <button type="button" className="xs-btn xs-btn--primary" onClick={openDownload}>{button}</button>
          : ask === 'retry' ? (
            <button type="button" className="xs-btn xs-btn--primary" aria-disabled={busy || wait > 0 || undefined} aria-busy={busy || undefined} {...update}>
              {busy ? (zh ? '正在重试…' : 'Trying again…') : <>{button}<Wait seconds={wait} /></>}
            </button>
          ) : <Link className="xs-btn xs-btn--primary" to={{ search: toTab(params, 'game-bindings') }}>{button}</Link>}
      </div>
    </section>
  );
}
