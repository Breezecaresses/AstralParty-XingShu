import { lazy, Suspense, useCallback, useEffect, useRef, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { platformSessionGeneration, usePlatformAccount, type PlatformUser } from '../../../shared/platformAccountClient';
import { handFocus, mainSpot } from '../focus';
import { Page } from '../Page';
import { useZh } from '../shell';
import { lostLogin } from '../switchAccount';
import { tell } from '../tell';
import { SMALL, useMedia } from '../useMedia';
import { Way } from '../Way';
import { Games } from './Games';
import { hasDraft } from './draft';
import { Gate } from './Gate';
import { TAB_GLYPHS } from './glyphs';
import { Head } from './Head';
import { Mine } from './Mine';
import { Profile, useProfile } from './Profile';
import { Saved } from './Saved';
import { Settings } from './Settings';
import { readTab, TABS, toRecord, toTab } from './tabs';
import './account.css';

// 战绩要用全部角色和模式的名单，比别的几格加起来都大，单独取。打开就是战绩的马上取，不等外框画出来。
const loadRecord = () => import('./record/Record');
const Record = lazy(loadRecord);
if (readTab(new URLSearchParams(window.location.search)).tab === 'profile') void loadRecord().catch(() => {});

/** 自己的账号。换了账号、重新登录以后整页重来，上一个账号的东西不会留在上面。 */
export function AccountPage() {
  const zh = useZh();
  const { user, token, loaded, recoveryPending } = usePlatformAccount();
  const who = `${platformSessionGeneration()}:${user?.id ?? ''}`;
  // 不是自己退出的，说清楚为什么变成了登录页。正在切换账号时 loaded 是 false；没有切换过去的，由顶栏说明。
  // 登录没能恢复的，画面上写的是那一句，这里也念那一句。
  const gone = user || !loaded || recoveryPending ? null : lostLogin();
  const lost = gone && { draft: hasDraft(gone.user) };

  const name = user?.displayName || user?.username;
  const text = user ? (zh ? `现在登录的是“${name}”。` : `Signed in as ${name}.`)
    : lost ? `${zh ? '登录已经失效，请重新登录。' : 'You were signed out. Sign in again.'}${!lost.draft ? '' : zh ? '没有保存的资料还留在这一页上。' : ' Your unsaved profile changes are still here.'}`
      : recoveryPending ? (zh ? '登录没能恢复。' : 'Your sign-in was not restored.')
        : zh ? '已退出登录。' : 'Signed out.';
  const state = [who, loaded, recoveryPending].join();
  const before = useRef(state);
  /** 登录读回来过没有。 */
  const settled = useRef(false);
  useEffect(() => {
    const first = !settled.current;
    if (loaded) settled.current = true;
    if (before.current === state) return;
    before.current = state;
    // 刚打开网页，登录照常读回来了：人还没有按过什么，焦点不动，也不用念。
    if (first && (user || !loaded)) return;
    // 登录好了、退出了、换了账号：刚按的那个按钮已经没有了，把焦点交给正文，再说一声现在是什么样子。
    if (!first) handFocus(mainSpot());
    if (loaded) tell(text);
    // 只看登录的是谁、读回来没有。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [state]);
  return user && token ? <Signed key={who} user={user} /> : <Gate lost={lost} />;
}

/** 战绩的代码还没有取到。和正在读取战绩时是同一个样子。 */
function Soon() {
  const zh = useZh();
  const small = useMedia(SMALL);
  return (
    <>
      <div className="xsl-main"><Head lines={zh ? ['正在读取', '你的战绩。'] : ['Loading', 'your record.']} /></div>
      {!small && <aside className="xsl-side xsa-soon" aria-hidden="true"><div className="xsl-art" /></aside>}
    </>
  );
}

function Signed({ user }: { user: PlatformUser }) {
  const zh = useZh();
  const [params, setParams] = useSearchParams();
  const { gameBindings } = usePlatformAccount();
  const { tab, matches } = readTab(params);
  /** 看哪个游戏账号的战绩，空的是主账号。写在地址里：在新标签页里打开、刷新以后也还是它。 */
  const binding = params.get('binding') ?? '';
  const main = gameBindings.find(({ isPrimary }) => isPrimary)?.id ?? '';
  /** 刚才看的是哪一个（空的是主账号），那时的主账号是哪一个。去别的格子再回来不会忘；换了主账号，就从新的主账号看起。 */
  const [last, setLast] = useState({ id: binding, main });
  if (tab === 'profile' && binding !== last.id) setLast({ ...last, id: binding });
  else if (main && main !== last.main) setLast({ id: last.main ? binding : last.id, main });
  const back = tab === 'profile' ? binding : gameBindings.some(({ id }) => id === last.id) ? last.id : '';
  // 地址里写着“直接看清单”的，换账号时一起去掉：不然新账号读到以后，焦点会从下拉框跳到清单。
  const look = useCallback((id: string) => {
    setParams((now) => new URLSearchParams(toRecord(now, id)), { replace: true, preventScrollReset: true });
  }, [setParams]);
  /** 换过格子的，右边的大方块翻一下；刚打开这一页时不翻。 */
  const [seen, setSeen] = useState({ tab, turned: false });
  if (seen.tab !== tab) setSeen({ tab, turned: true });
  /** 资料放在这里：填了一半、正在保存的时候去别的格子看一眼，回来都还在。 */
  const sheet = useProfile(user);
  const names = TABS.map((one) => ({ id: one.id, label: zh ? one.zh : one.en }));
  return (
    <Page title={names.find(({ id }) => id === tab)?.label} className="xsa xsl-thick">
      <div className="xsw-wrap xsl-two xsl-deck xsa-two" data-on={tab} data-beside={tab === 'profile' || undefined} data-turned={seen.turned || undefined}>
        <Way
          label={zh ? '账号' : 'Account'}
          on={tab}
          steps={names.map((one) => ({
            ...one,
            to: { search: one.id === 'profile' && back ? toRecord(params, back) : toTab(params, one.id) },
            glyph: TAB_GLYPHS[one.id],
            note: sheet.dirty && one.id === 'edit-profile' && tab !== one.id ? (zh ? '有未保存的内容' : 'Unsaved changes') : undefined,
          }))}
        />
        {tab === 'profile' && <Suspense fallback={<Soon />}><Record user={user} matches={matches} binding={binding} onBinding={look} /></Suspense>}
        {tab === 'game-bindings' && <Games />}
        {tab === 'projects' && <Mine user={user} />}
        {tab === 'collections' && <Saved />}
        {tab === 'edit-profile' && <Profile user={user} sheet={sheet} />}
        {tab === 'settings' && <Settings user={user} />}
      </div>
    </Page>
  );
}
