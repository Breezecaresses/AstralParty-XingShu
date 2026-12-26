import { useEffect, useMemo, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { Link, useSearchParams } from 'react-router-dom';
import { fetchAdminOverview, isPlatformAdmin, openPlatformAuthModal, platformSessionGeneration, usePlatformAccount, type PlatformUser } from '../../../shared/platformAccountClient';
import { useScheme } from '../../scheme';
import { Recover } from '../account/Gate';
import { Head } from '../account/Head';
import { Avatar } from '../Avatar';
import { handFocus, mainSpot } from '../focus';
import { tell } from '../tell';
import type { Said } from '../form/useSaving';
import { Page } from '../Page';
import { useZh } from '../shell';
import { lostLogin } from '../switchAccount';
import { useOnce } from '../useOnce';
import { Way } from '../Way';
import { Credit } from './Credit';
import { DeskContext, useMemory } from './desk';
import { TAB_GLYPHS } from './glyphs';
import { Mods } from './Mods';
import { Overview } from './Overview';
import { Queue } from './Queue';
import { roleName, stampOf } from './rules';
import { readTab, TABS, toTab } from './tabs';
import { keepFor, useRead } from './useRead';
import { Users } from './Users';
import './admin.css';

/** 管理后台。换了账号、重新登录以后整页重来，上一个账号看到的东西不会留在上面。 */
export function AdminPage() {
  const zh = useZh();
  const { user, token, loaded, recoveryPending } = usePlatformAccount();
  const who = `${platformSessionGeneration()}:${user?.id ?? ''}`;
  const admin = Boolean(user && token) && isPlatformAdmin(user);
  if (loaded) keepFor(admin ? who : '');

  const state = [who, admin, loaded, recoveryPending].join();
  const before = useRef(state);
  const settled = useRef(false);
  useEffect(() => {
    const first = !settled.current;
    if (loaded) settled.current = true;
    if (before.current === state) return;
    before.current = state;
    if (first && (user || !loaded)) return;
    // 登录好了、退出了：刚按的那个按钮已经没有了，把焦点交给正文，再说一声现在是什么样子。
    if (!first) handFocus(mainSpot());
    if (loaded) tell(admin ? (zh ? '已打开管理后台。' : 'The admin page is open.') : user ? (zh ? '这个账号不能打开管理后台。' : 'This account cannot open the admin page.') : zh ? '登录后才能打开管理后台。' : 'Sign in to open the admin page.');
    // 只看登录的是谁、读回来没有。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [state]);

  if (user && admin) return <Desk key={who} user={user} />;
  return <Shut user={token ? user : null} />;
}

/** 打不开的时候：还没有登录、登录的不是管理员、登录没能恢复。 */
function Shut({ user }: { user: PlatformUser | null }) {
  const zh = useZh();
  const { loaded, recoveryPending } = usePlatformAccount();
  const lost = !user && loaded && !recoveryPending && lostLogin();
  const name = user?.displayName || user?.username;
  return (
    <Page title={zh ? '管理后台' : 'Admin'} className="xsg">
      <div className="xsw-wrap xsg-shut">
        {!loaded ? <p className="xsg-said" role="status">{zh ? '正在恢复登录…' : 'Restoring your sign-in…'}</p>
          : recoveryPending ? <Recover />
            : user ? (
              <Head lines={zh ? ['这个账号', '不能打开管理后台。'] : ['This account cannot', 'open the admin page.']}>
                <p className="xsa-lead">{zh ? `现在登录的是“${name}”，UID ${user.uid}，身份是${roleName(user.role, zh)}。只有官方和管理员能打开这里。` : `You are signed in as ${name}, UID ${user.uid} (${roleName(user.role, zh)}). Only officials and admins can open this page.`}</p>
                <div className="xsw-acts">
                  <button type="button" className="xs-btn xs-btn--primary" onClick={() => openPlatformAuthModal('login')}>{zh ? '登录其他账号' : 'Use another account'}</button>
                  <Link className="xs-btn xs-btn--outline" to="/dashboard">{zh ? '返回模组页' : 'Back to mods'}</Link>
                </div>
              </Head>
            ) : (
              <Head lines={lost ? (zh ? ['登录已经失效，', '请重新登录。'] : ['You were signed out.', 'Sign in again.']) : zh ? ['登录管理员账号，', '才能打开这里。'] : ['Sign in as an admin', 'to open this page.']}>
                <p className="xsa-lead">{zh ? '在这里审核投稿、处理玩家的反馈、管理注册用户。' : 'Review submissions, handle player reports and manage users here.'}</p>
                <div className="xsw-acts">
                  <button type="button" className="xs-btn xs-btn--primary" onClick={() => openPlatformAuthModal('login')}>{zh ? '登录' : 'Sign in'}</button>
                  <Link className="xs-btn xs-btn--outline" to="/dashboard">{zh ? '返回模组页' : 'Back to mods'}</Link>
                </div>
              </Head>
            )}
      </div>
    </Page>
  );
}

/** 右下角的一句：说的那一件已经不在画面上了。 */
function Notice({ said, onClose }: { said: Said; onClose: () => void }) {
  const zh = useZh();
  const { scheme } = useScheme();
  return createPortal(
    <aside className="xs-portal xsw-notice" data-xs-scheme={scheme} role={said.good ? undefined : 'alert'}>
      <p>{said.text}</p>
      <div className="xsw-notice-acts">
        <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={(event) => { handFocus(mainSpot(), event.currentTarget); onClose(); }}>{zh ? '关闭' : 'Close'}</button>
      </div>
    </aside>,
    document.body,
  );
}

function Desk({ user }: { user: PlatformUser }) {
  const zh = useZh();
  const memory = useMemory();
  const [notice, setNotice] = useState<Said | null>(null);
  const desk = useMemo(() => ({ memory, notify: (good: boolean, text: string) => { setNotice({ good, text }); if (good) tell(text); } }), [memory]);
  const [params] = useSearchParams();
  const tab = readTab(params);
  /** 按过几次“刷新”：总览和现在这一格一起重新读。 */
  const [round, setRound] = useState(0);
  const overview = useRead('overview|', fetchAdminOverview, round);
  const refresh = useOnce(() => {
    if (!overview.busy) setRound((n) => n + 1);
  });
  // 回到数据总览就看新的。审核队列和信誉审核的清单自己带着个数，见 useCounts。
  const last = useRef(tab);
  const { again } = overview;
  useEffect(() => {
    if (last.current !== tab && tab === 'overview') again();
    last.current = tab;
  }, [again, tab]);
  const name = user.displayName || user.username;
  const names = TABS.map((one) => ({ id: one.id, label: zh ? one.zh : one.en }));
  const waiting = { queue: overview.data?.workshop.pendingQueueTotal ?? 0, credit: overview.data?.credit?.pendingReports ?? 0 };
  return (
    <Page title={`${names.find(({ id }) => id === tab)?.label ?? ''}${zh ? '，管理后台' : ', admin'}`} className="xsg">
      <div className="xsw-wrap">
        <div className="xsg-top">
          <Way
            label={zh ? '管理后台' : 'Admin'}
            on={tab}
            steps={names.map((one) => {
              const count = one.id === 'queue' || one.id === 'credit' ? waiting[one.id] : 0;
              return { ...one, to: { search: toTab(params, one.id) }, glyph: TAB_GLYPHS[one.id], count, note: count ? (zh ? `${count} 件等待处理` : `${count} waiting`) : undefined };
            })}
          />
          <div className="xsg-me">
            <Avatar name={name} url={user.avatarUrl} size={44} />
            <p><strong>{name}</strong><span>UID {user.uid}</span> <span>{roleName(user.role, zh)}</span></p>
            <Link className="xs-btn xs-btn--quiet" to="/extensions/creator">{zh ? '创作者投稿页' : 'Publish page'}</Link>
            <button type="button" className="xs-btn xs-btn--outline" aria-busy={overview.busy || undefined} {...refresh}>
              <span className="xs-swap"><span data-on={!overview.busy || undefined}>{zh ? '刷新' : 'Refresh'}</span><span data-on={overview.busy || undefined}>{zh ? '正在读取' : 'Loading'}</span></span>
            </button>
            {overview.at > 0 && <small>{zh ? `数据读于 ${stampOf(overview.at, zh)}` : `Read ${stampOf(overview.at, zh)}`}</small>}
          </div>
        </div>
        <DeskContext.Provider value={desk}>
          {tab === 'overview' && <Overview read={overview} params={params} />}
          {tab === 'queue' && <Queue round={round} overview={overview} />}
          {tab === 'credit' && <Credit round={round} overview={overview} />}
          {tab === 'users' && <Users round={round} overview={overview} me={user} />}
          {tab === 'mods' && <Mods round={round} />}
        </DeskContext.Provider>
      </div>
      {notice && <Notice said={notice} onClose={() => setNotice(null)} />}
    </Page>
  );
}
