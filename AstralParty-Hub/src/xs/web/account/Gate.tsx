import { useSyncExternalStore } from 'react';
import { useSearchParams } from 'react-router-dom';
import { openPlatformAuthModal, usePlatformAccount } from '../../../shared/platformAccountClient';
import { getWebCloudSnapshot, logoutWebCloud, subscribeWebCloud } from '../../../shared/webCloudClient';
import { Avatar } from '../Avatar';
import { mainSpot, useHandOver } from '../focus';
import { Page } from '../Page';
import { SHAPES } from '../shapes';
import { useZh } from '../shell';
import { signOut, switchAccount } from '../switchAccount';
import { useMedia } from '../useMedia';
import { useOnce } from '../useOnce';
import { WIDE } from '../mods/Rows';
import { EmptyCell } from './EmptyCell';
import { Head } from './Head';
import { readTab, type TabId } from './tabs';
import { Reread } from './Wait';

/** 登录以后，这一格能做什么。 */
const PROMISE: Readonly<Record<TabId, { zh: string; en: string }>> = {
  profile: { zh: '这里会画出你的战绩。', en: 'see your match record.' },
  'game-bindings': { zh: '绑定你的游戏账号。', en: 'link your game accounts.' },
  projects: { zh: '管理你发布的模组。', en: 'manage the mods you publish.' },
  collections: { zh: '查看收藏的模组。', en: 'see the mods you saved.' },
  'edit-profile': { zh: '修改你的资料。', en: 'edit your profile.' },
  settings: { zh: '查看账号设置。', en: 'change your account settings.' },
};

/** 刚才还登录着，现在失效了。draft：那个账号的资料里还有没保存的。 */
export interface Lost {
  draft: boolean;
}

/** 还没有登录，或者登录没能恢复。 */
export function Gate({ lost }: { lost: Lost | null }) {
  const zh = useZh();
  const wide = useMedia(WIDE);
  const { loaded, recoveryPending, savedAccounts } = usePlatformAccount();
  const [params] = useSearchParams();
  const promise = PROMISE[readTab(params).tab];
  const lead = lost?.draft
    ? zh
      ? '没有保存的资料还留在这一页上，重新登录后可以接着修改。登录之前请不要关闭或刷新网页。'
      : 'Your unsaved profile changes are still on this page. Sign in again to pick up where you left off, and do not close or reload the page before that.'
    : zh
      ? '星枢账号用于投稿模组、评论和收藏，网页和启动器通用。它与游戏账号相互独立，不需要填写游戏密码。'
      : 'A XingShu account is for publishing mods, commenting and saving, on the web and in the launcher. It is separate from your game account and never asks for your game password.';

  if (!loaded) {
    return (
      <Page title={zh ? '账号' : 'Account'} className="xsa xsl-thick">
        <p className="xsw-wrap xsa-wait" role="status">{zh ? '正在恢复登录…' : 'Restoring your sign-in…'}</p>
      </Page>
    );
  }
  return (
    <Page title={recoveryPending ? (zh ? '登录没能恢复' : 'Sign-in not restored') : lost ? (zh ? '登录已失效' : 'Signed out') : zh ? '登录' : 'Sign in'} className="xsa xsl-thick">
      <div className="xsw-wrap xsl-two xsl-deck xsa-two xsa-gate">
        <div className="xsl-main">
          {recoveryPending ? <Recover /> : (
            <Head lines={lost
              ? [zh ? '登录已经失效，' : 'You were signed out.', zh ? '请重新登录。' : 'Sign in again.']
              : [zh ? '登录后，' : 'Sign in to', zh ? promise.zh : promise.en]}
            >
              <p className="xsa-lead">{lead}</p>
              <div className="xsw-acts">
                <button type="button" className="xs-btn xs-btn--primary" onClick={() => openPlatformAuthModal('login')}>{zh ? '登录' : 'Sign in'}</button>
                <button type="button" className="xs-btn xs-btn--outline" onClick={() => openPlatformAuthModal('register')}>{zh ? '注册新账号' : 'Create an account'}</button>
              </div>
            </Head>
          )}
          {savedAccounts.length > 0 && (
            <section className="xsa-part">
              <h2 className="xs-serif">{zh ? '这个浏览器里保存的账号' : 'Accounts saved in this browser'}</h2>
              <ul className="xsa-people">
                {savedAccounts.map(({ user }) => <Person key={user.id} id={user.id} name={user.displayName || user.username} username={user.username} url={user.avatarUrl} />)}
              </ul>
            </section>
          )}
          <GameLogin />
        </div>
        {wide && (
          <aside className="xsl-side" aria-hidden="true"><EmptyCell glyph={SHAPES.lock} onPick={() => openPlatformAuthModal('login')} /></aside>
        )}
      </div>
    </Page>
  );
}

/** 两个登录各管各的：退出了星枢账号，游戏账号的登录还留着。电脑是和别人共用的，要知道这件事。 */
function GameLogin() {
  const zh = useZh();
  const { hasToken } = useSyncExternalStore(subscribeWebCloud, getWebCloudSnapshot);
  const hand = useHandOver();
  const leave = useOnce(() => {
    void logoutWebCloud();
    hand(mainSpot);
  });
  if (!hasToken) return null;
  return (
    <p className="xsa-fine">
      {zh ? '游戏账号仍登录在这个浏览器里。' : 'Your game account is still signed in on this browser.'}
      <button type="button" className="xs-link" {...leave}>{zh ? '退出游戏账号' : 'Sign out of the game account'}</button>
    </p>
  );
}

function Person({ id, name, username, url }: { id: string; name: string; username: string; url?: string | null }) {
  const zh = useZh();
  return (
    <li>
      <button type="button" className="xsa-person" {...useOnce(() => void switchAccount(id))}>
        <Avatar name={name} url={url} size={44} />
        <strong>{name}</strong>
        <small>@{username}</small>
        <span>{zh ? '用它登录' : 'Use this one'}</span>
      </button>
    </li>
  );
}

/** 上次登录的凭据还在，只是这会儿没有核对成：多半是断了网。 */
export function Recover() {
  const zh = useZh();
  return (
    <Head lines={[zh ? '登录没能恢复。' : 'Your sign-in was not restored.']}>
      <p className="xsa-lead">
        {zh ? '可能是网络未连接。请重试；如果仍然失败，可退出此次登录后重新登录。' : 'You may be offline. Try again; if it still fails, sign out and sign in again.'}
      </p>
      <Reread>
        <button type="button" className="xs-btn xs-btn--outline" onClick={() => openPlatformAuthModal('login')}>{zh ? '登录其他账号' : 'Use another account'}</button>
        <button type="button" className="xs-btn xs-btn--quiet" {...useOnce(signOut)}>{zh ? '退出此次登录' : 'Sign out'}</button>
      </Reread>
    </Head>
  );
}
