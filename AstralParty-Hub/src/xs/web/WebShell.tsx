import { useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import { Link, Outlet, ScrollRestoration, useLocation, useNavigate, useNavigation } from 'react-router-dom';
import { useTranslation } from '../../i18n';
import { CONTACT_EMAIL, DISCORD_URL } from '../../shared/contact';
import { openPlatformAuthModal, refreshPlatformAccount, usePlatformAccount } from '../../shared/platformAccountClient';
import { PROJECT_SOURCE } from '../../shared/projectSource';
import { useAskReplies, useReplyNews } from '../feedback/useReplyNews';
import { PAGE_GLYPHS } from '../launcher/glyphPaths';
import { useScheme, type SchemePreference } from '../scheme';
import '../tokens.css';
import '../base.css';
import './web.css';
import { AccountMenu } from './AccountMenu';
import { AccountDialogs } from './AuthDialog';
import { ContactDialog } from './ContactDialog';
import { DownloadDialog } from './DownloadDialog';
import { Downloading } from './Downloading';
import { openInLauncher, type Installable } from './install';
import { goOut } from './leaving';
import { isHome, PLACES, placeOf, type PlaceId } from './places';
import { Pick } from './Pick';
import { replayAt } from './replay/rules.ts';
import { BrandMark, SHAPES, Shape } from './shapes';
import { ShellContext, useShell, useZh, type ShellValue } from './shell';
import { onTell } from './tell';
import { isPlain } from './twice';
import { SMALL, useMedia } from './useMedia';
import { adoptOldTheme } from './webScheme';
import './olderBrowsers';

adoptOldTheme();

/** 浅色和夜间写到整个网页上，页面底色和手机浏览器的地址栏跟着变。 */
function usePaintScheme(scheme: 'light' | 'dark') {
  useLayoutEffect(() => {
    const html = document.documentElement;
    html.classList.add('xsw-html');
    html.dataset.xsScheme = scheme;
    const paper = getComputedStyle(html).backgroundColor;
    let meta = document.querySelector<HTMLMetaElement>('meta[name="theme-color"]');
    if (!meta) {
      meta = document.createElement('meta');
      meta.name = 'theme-color';
      document.head.append(meta);
    }
    meta.content = paper;
  }, [scheme]);
}

const MANAGING = '?settings';

/**
 * 现在是哪一屏。模组的介绍页和管理页只差地址后面那一段，也算两屏。数据统计换一格、看一个角色、只看一个月、
 * 换一个人看，还有 Bot 教程换一格、回放换一局，整页都换了，也从最上面开始，各算一屏。别的页在几个小节之间切换不算。
 */
const PARTS = ['tab', 'hero', 'month', 'uid'];
const REPLAY = /\/player\/replay$/u;
const screenOf = ({ pathname, search, state }: { pathname: string; search: string; state: unknown }) => {
  const params = new URLSearchParams(search);
  if (pathname.includes('/mod/')) return pathname + (params.get('tab') === 'settings' ? MANAGING : '');
  if (/\/bot$/u.test(pathname)) return `${pathname}?${params.get('section') ?? ''}`;
  if (REPLAY.test(pathname)) return `${pathname}?${replayAt(search, state)}`;
  return /\/stats(?:\/|$)/u.test(pathname) ? `${pathname}?${PARTS.map((name) => params.get(name) ?? '').join('&')}` : pathname;
};

/** 地址栏里现在是哪一屏。路由库把每一条历史带的东西放在 usr 里。 */
const screenNow = () =>
  screenOf({ pathname: window.location.pathname, search: window.location.search, state: (window.history.state as { usr?: unknown } | null)?.usr });

/**
 * 双击的第二下不算。第一下已经去了别的一屏：旧的还没换掉时，第二下会让历史多记一条，“返回”要按两次；
 * 刚换好时，第二下落在新页面正好在那儿的东西上，打开了没有点的。
 */
function useOneClick(screen: string) {
  const shown = useRef({ screen: '', until: 0 });
  useLayoutEffect(() => {
    const now = screenNow();
    // Windows 上隔半秒以内的两下都算双击。在介绍页那一行格子里，连着点同一个地方是一个接一个地看：那里只挡手快的。
    const flipping = [shown.current.screen, now].every((one) => one.includes('/mod/') && !one.endsWith(MANAGING));
    shown.current = { screen: now, until: performance.now() + (flipping ? 300 : 500) };
  }, [screen]);
  useEffect(() => {
    let last = { at: -Infinity, x: 0, y: 0 };
    const onClick = (event: MouseEvent) => {
      const { timeStamp: at, clientX: x, clientY: y, detail } = event;
      // 手机上点两下，浏览器不会数成双击，要自己看隔了多久、离得多远。键盘点的（detail 是 0）不算。
      const second = detail > 1 || (detail === 1 && at - last.at < 500 && Math.hypot(x - last.x, y - last.y) < 30);
      last = { at, x, y };
      const { screen: old, until } = shown.current;
      const moving = screenNow() !== old;
      // 还没有换过去，又点了一次同一个链接：等久了再点的、用键盘连着按的，也只算一次。
      const same = moving && event.target instanceof Element && event.target.closest('a')?.href === window.location.href && isPlain(event);
      if (!same && !(second && (moving || at < until))) return;
      event.preventDefault();
      event.stopPropagation();
    };
    document.addEventListener('click', onClick, { capture: true });
    return () => document.removeEventListener('click', onClick, { capture: true });
  }, []);
}

/** 点下去还没换页时，先按要去的地方算，标记马上就动，不用等页面载入完。 */
function useHere() {
  const { pathname } = useLocation();
  const next = useNavigation().location?.pathname;
  return { place: placeOf(next ?? pathname), waiting: next !== undefined && next !== pathname };
}

/** 自己写的反馈、许的愿有新进展：“许愿反馈”角上一个黄点。 */
function News({ of }: { of: PlaceId }) {
  const zh = useZh();
  const { feedback, wishes } = useReplyNews();
  if (of !== 'wishes' || !(feedback || wishes)) return null;
  return <em className="xsw-news"><b className="xs-sr">{zh ? '你写的有新进展' : 'News on what you wrote'}</b></em>;
}

function TopBar() {
  const zh = useZh();
  const { scheme, setPreference } = useScheme();
  const { place } = useHere();
  const { openDownload } = useShell();
  const small = useMedia(SMALL);
  const tight = useMedia('(max-width: 900px)');
  const home = isHome(useLocation().pathname);
  const nav = useRef<HTMLElement>(null);
  const [dot, setDot] = useState<number | null>(null);

  // 粉色方点从一项滑到另一项，不是一个消失、另一个出现。窗口宽窄变了、字体到了，每一项的位置都会变，跟着重新量。
  useLayoutEffect(() => {
    const row = nav.current;
    if (!row) return undefined;
    const measure = () => {
      const at = row.querySelector<HTMLElement>('[aria-current]');
      setDot(at ? at.offsetLeft : null);
    };
    measure();
    const watch = new ResizeObserver(measure);
    watch.observe(row);
    return () => watch.disconnect();
  }, [place, zh]);

  return (
    <header className="xs-root xsw-top" data-xs-scheme={scheme}>
      {/* 不照浏览器的老办法跳：那样历史里会多一条，上面没有记着怎么来的，介绍页的“首页”就退不回原处。 */}
      <a className="xsw-skip" href="#xsw-main" onClick={(event) => { event.preventDefault(); document.getElementById('xsw-main')?.focus(); }}>{zh ? '跳到正文' : 'Skip to content'}</a>
      <Link className="xsw-brand xs-serif" to="/dashboard" aria-label={zh ? '星枢，回到首页' : 'XingShu, home'}>
        <BrandMark />
        {zh ? '星枢' : 'XingShu'}
      </Link>
      <nav ref={nav} className="xsw-nav" aria-label={zh ? '主要页面' : 'Main'}>
        {dot !== null && <span className="xs-dot" style={{ transform: `translateX(${dot}px)` }} />}
        {PLACES.map((item) => {
          const label = zh ? item.zh : item.en;
          return (
            <Link key={item.id} to={item.to} aria-current={place === item.id ? 'page' : undefined}>
              <span className="xs-hold" data-label={label}>{label}</span>
              <News of={item.id} />
            </Link>
          );
        })}
      </nav>
      <span className="xsw-gap" />
      <button
        type="button"
        className="xsw-icon-btn"
        aria-label={scheme === 'dark' ? (zh ? '换成浅色' : 'Use the light look') : zh ? '换成夜间' : 'Use the dark look'}
        title={scheme === 'dark' ? (zh ? '换成浅色' : 'Light') : zh ? '换成夜间' : 'Dark'}
        onClick={() => setPreference(scheme === 'dark' ? 'light' : 'dark')}
      >
        <Shape paths={scheme === 'dark' ? SHAPES.sun : SHAPES.moon} />
      </button>
      <span className="xsw-top-account"><AccountMenu /></span>
      {/* 首页的棋盘右上方紧挨着就是一个深色的角，这里用描边，两块不抢。 */}
      <button type="button" className={`xs-btn ${home && !small ? 'xs-btn--outline' : 'xs-btn--primary'} xsw-top-btn`} aria-label={!zh && tight ? 'Download the launcher' : undefined} onClick={openDownload}>
        {zh ? '下载启动器' : tight ? 'Download' : 'Get the launcher'}
      </button>
    </header>
  );
}

function Tabs() {
  const zh = useZh();
  const { scheme } = useScheme();
  const { place } = useHere();
  const { user, loaded, recoveryPending } = usePlatformAccount();
  const known = Boolean(user) || !loaded || recoveryPending;
  const me = (
    <>
      <Shape paths={PAGE_GLYPHS.profile} />
      {zh ? '我的' : 'Me'}
    </>
  );
  return (
    <nav className="xs-root xsw-tabs" data-xs-scheme={scheme} aria-label={zh ? '主要页面' : 'Main'}>
      {PLACES.filter((item) => item.id !== 'dev').map((item) => (
        <Link key={item.id} to={item.to} aria-current={place === item.id ? 'page' : undefined}>
          <Shape paths={item.glyph} />
          {zh ? item.zh : item.en}
          <News of={item.id} />
        </Link>
      ))}
      {known ? (
        <Link to="/account" aria-current={place === 'me' ? 'page' : undefined}>{me}</Link>
      ) : (
        <button type="button" onClick={() => openPlatformAuthModal('login')}>{me}</button>
      )}
    </nav>
  );
}

function Footer() {
  const { openContact } = useShell();
  const { locale, setLocale } = useTranslation();
  const zh = locale === 'zh-CN';
  const { scheme, preference, setPreference } = useScheme();
  return (
    <footer className="xs-root xsw-foot" data-xs-scheme={scheme}>
      <p>{zh ? '星枢是玩家自己做的《吉星派对》社区工具，与游戏官方无关。' : 'XingShu is made by players of Astral Party. It is not affiliated with the game’s developers.'}</p>
      <ul>
        <li><Link to="/wishes">{zh ? 'Mod 许愿台' : 'Mod Wishlist'}</Link></li>
        <li><Link to="/feedback">{zh ? '问题反馈' : 'Feedback'}</Link></li>
        <li><Link to="/bot-feedback">{zh ? 'Bot 反馈' : 'Bot Feedback'}</Link></li>
        <li><Link to="/extensions/creator">{zh ? '开发者投稿' : 'Creators'}</Link></li>
        <li><button type="button" onClick={openContact}>{zh ? 'QQ 群' : 'QQ groups'}</button></li>
        <li><a href={DISCORD_URL} target="_blank" rel="noreferrer">Discord</a></li>
        <li><a href={`mailto:${CONTACT_EMAIL}`} onClick={() => goOut(() => {})}>{zh ? '邮箱' : 'Email'}</a></li>
        <li><a href={PROJECT_SOURCE} target="_blank" rel="noreferrer">GitHub</a></li>
        <li><button type="button" lang={zh ? 'en' : 'zh-CN'} onClick={() => setLocale(zh ? 'en-US' : 'zh-CN')}>{zh ? 'English' : '中文'}</button></li>
        <li>
          <span className="xsw-look">
            <span>{zh ? '外观' : 'Look'}</span>
            <Pick upward inline label={zh ? '外观' : 'Look'} value={preference} onChange={(next) => setPreference(next as SchemePreference)}>
              <option value="system">{zh ? '跟随系统' : 'System'}</option>
              <option value="light">{zh ? '浅色' : 'Light'}</option>
              <option value="dark">{zh ? '夜间' : 'Dark'}</option>
            </Pick>
          </span>
        </li>
      </ul>
    </footer>
  );
}

/** 点下去超过一小会儿还没换页，顶上出现一条细线，让人知道在载入。 */
function Progress() {
  const { waiting } = useHere();
  return <span className="xsw-progress" data-on={waiting || undefined} aria-hidden="true" />;
}

/** 网页的外壳：顶栏、页脚、手机底栏和几个窗口。新旧页面都放在它里面。 */
export function WebShell() {
  const zh = useZh();
  const { scheme } = useScheme();
  const { pathname, search, state } = useLocation();
  const navigate = useNavigate();
  const [open, setOpen] = useState<'download' | 'contact' | null>(null);
  // 刚才想装的那个模组：启动器没有打开时，下载窗口里说明原因，并且能再试一次。
  const [missed, setMissed] = useState<Installable | null>(null);
  const main = useRef<HTMLDivElement>(null);
  usePaintScheme(scheme);
  useAskReplies();
  useOneClick(screenOf({ pathname, search, state }));

  useEffect(() => {
    void refreshPlatformAccount();
  }, []);

  // 弹窗画在外壳外面，读屏软件看的是整个网页的语言。
  useEffect(() => {
    document.documentElement.lang = zh ? 'zh-CN' : 'en';
  }, [zh]);

  // 别处的链接可以写 ?download=1 或 ?launcher=1 直接打开下载窗口。打开以后就把它从地址里拿掉，刷新不会再弹一次。
  useEffect(() => {
    const params = new URLSearchParams(search);
    if (params.get('download') !== '1' && params.get('launcher') !== '1') return;
    params.delete('download');
    params.delete('launcher');
    const rest = params.toString();
    setOpen('download');
    navigate(`${pathname}${rest ? `?${rest}` : ''}`, { replace: true, preventScrollReset: true });
  }, [navigate, pathname, search]);

  // 换页、换到同一页的另一节以后，念一下到了哪里。如果刚才点的东西已经不在了，把焦点放到正文，键盘和读屏软件接得上。
  const place = [pathname, ...['tab', 'section'].map((name) => new URLSearchParams(search).get(name) ?? ''), REPLAY.test(pathname) ? replayAt(search, state) : ''].join('|');
  const before = useRef(place);
  const [arrived, setArrived] = useState('');
  // 连着两次说一样的话，字没有变就不会再念：后面多带一个看不见的空格。
  useEffect(() => onTell((text) => setArrived((old) => (old === text ? `${text}\u00a0` : text))), []);
  useEffect(() => {
    if (before.current === place) return;
    before.current = place;
    setArrived(document.title.split(' · ')[0]);
    if (document.activeElement === null || document.activeElement === document.body) {
      main.current?.querySelector<HTMLElement>('#xsw-main')?.focus({ preventScroll: true });
    }
  }, [place]);

  const shell = useMemo<ShellValue>(() => ({
    openDownload: () => {
      setMissed(null);
      setOpen('download');
    },
    openContact: () => setOpen('contact'),
    install: async (mod) => {
      if (await openInLauncher(mod)) return;
      setMissed(mod);
      setOpen('download');
    },
  }), []);

  return (
    <ShellContext.Provider value={shell}>
      <div className="xsw" lang={zh ? 'zh-CN' : 'en'} ref={main}>
        <Progress />
        <TopBar />
        <Outlet />
        <Footer />
        <Tabs />
      </div>
      <p className="xs-sr" role="status">{arrived}</p>
      {open === 'download' && <DownloadDialog missed={missed} onClose={() => setOpen(null)} />}
      {open === 'contact' && <ContactDialog onClose={() => setOpen(null)} />}
      <Downloading />
      <AccountDialogs />
      <ScrollRestoration />
    </ShellContext.Provider>
  );
}
