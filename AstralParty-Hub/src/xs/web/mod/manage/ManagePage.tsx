import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type RefObject } from 'react';
import { Link, useBlocker, useLocation, useNavigate, useParams } from 'react-router-dom';
import { isPlatformAdmin, openPlatformAuthModal, switchSavedPlatformAccount, usePlatformAccount } from '../../../../shared/platformAccountClient';
import type { WorkshopModItem } from '../../../../shared/workshopClient';
import { Mark } from '../../../launcher/Glyph';
import { Dialog } from '../../Dialog';
import { changeMine } from '../../account/myMods';
import { handFocus, mainSpot } from '../../focus';
import { guard, guarded } from '../../leaving';
import { reloadCatalog } from '../../mods/catalog';
import { toWebMod } from '../../mods/webMod';
import { Page } from '../../Page';
import { useZh } from '../../shell';
import { isPlain } from '../../twice';
import { useBackTo, useCame } from '../came';
import { Details } from './Details';
import { Intro } from './Intro';
import { NewVersion } from './NewVersion';
import { Pictures } from './Pictures';
import { Remove } from './Remove';
import { homeOf, isAuthor, leaveWords, MINE, stateOf, stays } from './rules';
import { Updates } from './Updates';
import { ManageContext, type Loose, type Manage, type PartId, type Who } from './useManage';
import './manage.css';

const PARTS: ReadonlyArray<{ id: PartId; zh: string; en: string }> = [
  { id: 'version', zh: '新版本', en: 'New version' },
  { id: 'intro', zh: '介绍', en: 'Description' },
  { id: 'pictures', zh: '图片', en: 'Pictures' },
  { id: 'updates', zh: '更新记录', en: 'Updates' },
  { id: 'details', zh: '资料', en: 'Details' },
  { id: 'remove', zh: '删除', en: 'Delete' },
];

const calm = () => window.matchMedia('(prefers-reduced-motion: reduce)').matches;

/** 滚到一节，焦点跟着过去：接着按 Tab 就是这一节里的第一项。 */
function goTo(id: PartId, smooth = true) {
  document.getElementById(`xsm-${id}`)?.scrollIntoView({ behavior: smooth && !calm() ? 'smooth' : 'auto' });
  document.getElementById(`xsm-${id}-title`)?.focus({ preventScroll: true });
}

/** 到没有成功的那一处去：说明滚到眼前，焦点放在那一节的标题上。 */
function goToFailure(id: PartId) {
  document.querySelector(`#xsm-${id} .xsf-failed`)?.scrollIntoView({ block: 'center' });
  document.getElementById(`xsm-${id}-title`)?.focus({ preventScroll: true });
}

/** 现在看到哪一节。翻到底时算最后一节：它比较短，到不了屏幕上面。 */
function useCurrent(parts: typeof PARTS): PartId {
  const [current, setCurrent] = useState(parts[0].id);
  useEffect(() => {
    let frame = 0;
    const look = () => {
      frame = 0;
      const line = window.innerHeight * 0.35;
      const passed = parts.filter(({ id }) => (document.getElementById(`xsm-${id}`)?.getBoundingClientRect().top ?? Infinity) <= line);
      const bottom = window.scrollY > 0 && window.scrollY + window.innerHeight >= document.documentElement.scrollHeight - 2;
      setCurrent((bottom ? parts[parts.length - 1] : (passed[passed.length - 1] ?? parts[0])).id);
    };
    const later = () => {
      frame = frame || requestAnimationFrame(look);
    };
    look();
    window.addEventListener('scroll', later, { passive: true });
    window.addEventListener('resize', later);
    return () => {
      cancelAnimationFrame(frame);
      window.removeEventListener('scroll', later);
      window.removeEventListener('resize', later);
    };
  }, [parts]);
  return current;
}

/** 几节的名字。电脑上立在左边，手机上是最上面的一排；粉色方点停在正在看的那一节。 */
function Index({ parts, unsaved }: { parts: typeof PARTS; unsaved: ReadonlySet<PartId> }) {
  const zh = useZh();
  const current = useCurrent(parts);
  const nav = useRef<HTMLElement>(null);
  const [dot, setDot] = useState<string>();
  const marked = [...unsaved].join();

  useLayoutEffect(() => {
    const box = nav.current;
    if (!box) return undefined;
    const place = () => {
      const at = box.querySelector<HTMLElement>('[aria-current]');
      if (at) setDot(`translate(${at.offsetLeft}px, ${at.offsetTop}px)`);
    };
    place();
    const watch = new ResizeObserver(place);
    watch.observe(box);
    return () => watch.disconnect();
  }, [current, marked, zh]);

  // 手机上这一排可能放不下，正在看的那一节不能藏在外面。
  useEffect(() => {
    const box = nav.current;
    const at = box?.querySelector<HTMLElement>('[aria-current]');
    if (box && at) box.scrollTo({ left: at.offsetLeft - (box.clientWidth - at.offsetWidth) / 2, behavior: calm() ? 'auto' : 'smooth' });
  }, [current]);

  return (
    <nav ref={nav} className="xsm-nav" aria-label={zh ? '管理的内容' : 'Sections'}>
      {dot && <span className="xs-dot" style={{ transform: dot }} />}
      {parts.map(({ id, ...name }) => {
        const label = zh ? name.zh : name.en;
        return (
          <a
            key={id}
            href={`#xsm-${id}`}
            aria-current={current === id || undefined}
            onClick={(event) => {
              if (!isPlain(event)) return;
              event.preventDefault();
              goTo(id);
            }}
          >
            <span className="xs-hold" data-label={label}>{label}</span>
            {unsaved.has(id) && <em className="xs-tag">{zh ? '未保存' : 'Unsaved'}</em>}
          </a>
        );
      })}
    </nav>
  );
}

/**
 * 登录的账号不能管理它时，最上面的一条说明。换到别人的账号上，只有填了没保存的才会还留在这一屏。
 * keeper 是刚才能管理它的那个账号：多半是作者，也可能是替别人管理的管理员。
 */
function SignedOut({ who, dirty, keeper }: { who: Who; dirty: boolean; keeper: RefObject<string> }) {
  const zh = useZh();
  const { savedAccounts } = usePlatformAccount();
  const text = who === 'other'
    ? zh ? '当前登录的账号不能管理这个模组。填写的内容还在，换回原来的账号后可以继续保存。' : 'This account cannot manage this mod. What you wrote is still here; switch back to the account you used before to save it.'
    : dirty
      ? zh ? '当前没有登录。填写的内容还在，重新登录后可以继续保存。' : 'You are signed out. What you wrote is still here; sign in again to save it.'
      : zh ? '当前没有登录。重新登录后可以继续管理。' : 'You are signed out. Sign in again to go on.';
  // 这个浏览器里还保存着它的登录，就直接换回去；换不过去再请人登录。
  const back = async () => {
    const saved = who === 'other' && savedAccounts.find((account) => account.user.id === keeper.current);
    if (!saved || !(await switchSavedPlatformAccount(saved.user.id))) openPlatformAuthModal('login');
  };
  return (
    <div className="xs-note xsm-out" role="alert">
      <p>{text}</p>
      <button type="button" className="xs-btn xs-btn--primary" onClick={() => void back()}>{who === 'other' ? (zh ? '换回原来的账号' : 'Switch back') : zh ? '登录' : 'Sign in'}</button>
    </div>
  );
}

/**
 * 作者管理自己的模组。每一节自己保存，互不影响。
 * item 是完整的那一份。hold：有没保存的内容时把它交给外面留着，登录过期、换了账号以后这一屏还在。
 */
export function ManagePage({ item, who, remember, reload, hold }: {
  item: WorkshopModItem;
  who: Who;
  remember: (item: WorkshopModItem) => void;
  reload: () => void;
  hold: (item: WorkshopModItem | null) => void;
}) {
  const zh = useZh();
  const navigate = useNavigate();
  const { modId = '' } = useParams();
  const { hash } = useLocation();
  const { came, stay } = useCame();
  const backTo = useBackTo();
  const { user } = usePlatformAccount();
  const mod = useMemo(() => toWebMod(item, zh), [item, zh]);
  const parts = useMemo(() => (item.isSeed ? PARTS.filter(({ id }) => id !== 'remove') : PARTS), [item.isSeed]);
  const admin = isPlatformAdmin(user);
  const own = isAuthor(item, user);
  const keeper = useRef(item.ownerUserId ?? '');
  useEffect(() => {
    if (who === 'author' && user) keeper.current = user.id;
  }, [user, who]);

  /** 写了没保存的、正在保存的，各在哪几节里。 */
  const [marks, setMarks] = useState<ReadonlyMap<string, { part: PartId; what: Loose }>>(new Map());
  const mark = useCallback((part: PartId, key: string, what: Loose | null) => {
    setMarks((old) => {
      if ((old.get(key)?.what ?? null) === what) return old;
      const next = new Map(old);
      if (what) next.set(key, { part, what });
      else next.delete(key);
      return next;
    });
  }, []);
  const unsaved = useMemo(() => new Set([...marks.values()].map(({ part }) => part)), [marks]);
  const dirty = unsaved.size > 0;

  /** 这个模组的编号和用过的网址名：在它们之间跳转，不算离开。 */
  const names = useRef(new Set([item.id, item.slug ?? '']));
  const gone = useRef(false);
  const changed = useRef(false);
  /** 人还在不在这一页。离开以后才做完的，只记下新数据，不把人带回来。 */
  const here = useRef(false);

  const took = useCallback((next: WorkshopModItem) => {
    changed.current = true;
    remember(next);
    changeMine(next.id, next);
    if (!here.current) void reloadCatalog();
  }, [remember]);

  // 网址名改了，地址跟着换：和现在的地址比，改过去又改回来也对得上。
  useEffect(() => {
    const slug = item.slug ?? '';
    if (!changed.current || !slug || modId === slug || modId === item.id) return;
    names.current.add(slug);
    // 来历里不再记着原来的模组页：它的地址是旧的，刷新以后就打不开了。
    navigate(`/mod/${encodeURIComponent(slug)}?tab=settings`, { replace: true, preventScrollReset: true, state: { ...stay, mine: came.mine } });
  }, [came.mine, item, modId, navigate, stay]);

  /** 正问着要不要离开的时候，哪一节没有成功。 */
  const [failed, setFailed] = useState<PartId | null>(null);
  const asking = useRef(false);

  // 两节同时保存时，先发出的可能后到，带回来的就不是最新的。都保存完以后再读一次。
  const writing = useRef({ count: 0, overlap: false });
  const during = useCallback(async <T,>(part: PartId, job: () => Promise<T>): Promise<T> => {
    const now = writing.current;
    now.count += 1;
    now.overlap = now.overlap || now.count > 1;
    try {
      return await guarded(job);
    } catch (reason) {
      if (asking.current) setFailed(part);
      throw reason;
    } finally {
      now.count -= 1;
      if (!now.count && now.overlap) {
        now.overlap = false;
        reload();
      }
    }
  }, [reload]);

  const manage = useMemo<Manage>(() => ({ item, mod, admin, own, who, mark, took, during }), [item, mod, admin, own, who, mark, took, during]);

  // 刚过期、刚换账号的也先留着：没有保存成功的说明还写在这一屏上。
  useEffect(() => hold(dirty || who === 'out' || who === 'unsure' ? item : null), [dirty, hold, item, who]);
  useEffect(() => () => hold(null), [hold]);

  // 离开以前提醒。站内的跳转用自己的弹窗，关闭或刷新网页只能用浏览器的。
  const blocker = useBlocker(({ nextLocation }) => dirty && !gone.current && !stays(nextLocation, names.current));
  useEffect(() => {
    asking.current = blocker.state === 'blocked';
    if (blocker.state === 'blocked') {
      // 弹窗开着的时候都保存完了，就不用再问。有一处没有成功的，人要留下来看是为什么。
      if (failed) blocker.reset();
      else if (!dirty) blocker.proceed();
    } else if (failed) {
      goToFailure(failed);
      setFailed(null);
    }
  }, [blocker, dirty, failed]);
  useEffect(() => {
    guard('manage', dirty);
    return () => guard('manage', false);
  }, [dirty]);

  // 文件没有拖准时，浏览器会改为打开那个文件，这一页就没了。
  useEffect(() => {
    const stop = (event: DragEvent) => {
      // 只管文件。在输入框之间拖动选中的字，照浏览器自己的来。
      if (event.defaultPrevented || !event.dataTransfer?.types.includes('Files')) return;
      event.preventDefault();
      event.dataTransfer.dropEffect = 'none';
    };
    window.addEventListener('dragover', stop);
    window.addEventListener('drop', stop);
    return () => {
      window.removeEventListener('dragover', stop);
      window.removeEventListener('drop', stop);
    };
  }, []);

  // 从模组页点进来时，刚才点的链接已经不在了，把焦点放到正文。地址里写着哪一节的，直接到那一节。
  const start = useRef(hash);
  useEffect(() => {
    const part = parts.find(({ id }) => start.current === `#xsm-${id}`);
    start.current = '';
    if (part) goTo(part.id, false);
    else handFocus(mainSpot());
  }, [parts]);

  // 登录好了、换回来了，最上面那一条说明和刚按的按钮一起没有了。
  useEffect(() => handFocus(mainSpot()), [who]);

  // 改过东西的，离开以后首页的清单也读一次新的。
  useEffect(() => {
    here.current = true;
    return () => {
      here.current = false;
      if (changed.current) void reloadCatalog();
    };
  }, []);

  const state = stateOf(item, mod.title, zh, own);
  const home = homeOf(came, stay, mod.to);
  const partsWith = (what: Loose) => {
    const loose = [...marks.values()].filter((one) => one.what === what).map(({ part }) => part);
    return parts.filter(({ id }) => loose.includes(id)).map((part) => (zh ? part.zh : part.en));
  };
  const words = leaveWords(partsWith('task'), partsWith('draft'), zh);

  return (
    <Page title={zh ? `管理“${mod.title}”` : `Manage ${mod.title}`} className="xsm">
      <header className="xsw-wrap xsm-head">
        <Link
          className="xsm-back"
          to={home.to}
          state={home.state}
          onClick={(event) => {
            // 从那一页点过来的，退回去就是，还停在刚才的位置。有内容没保存的照平常打开，会先问一句。
            if (home.spot === undefined || dirty || !isPlain(event)) return;
            event.preventDefault();
            backTo(home.spot, home.to);
          }}
        >
          <Mark name="back" />{home.to === MINE ? (zh ? '返回我的模组' : 'Back to my mods') : zh ? '返回模组页' : 'Back to the mod page'}
        </Link>
        {home.to === MINE && <Link className="xsm-back" to={mod.to}>{zh ? '查看模组页' : 'View the mod page'}</Link>}
        <h1 className="xs-serif">{state.title}</h1>
        {state.text && <p>{state.text}</p>}
        {item.reviewNote && item.status && item.status !== 'approved' && <p>{zh ? '审核说明：' : 'Reviewer’s note: '}{item.reviewNote}</p>}
        {(who === 'other' || who === 'out') && <SignedOut who={who} dirty={dirty} keeper={keeper} />}
      </header>

      <div className="xsw-wrap xsm-body">
        <Index parts={parts} unsaved={unsaved} />
        <div className="xsm-parts">
          <ManageContext.Provider value={manage}>
            <NewVersion />
            <Intro />
            <Pictures />
            <Updates />
            <Details />
            {!item.isSeed && (
              <Remove
                onGone={() => {
                  gone.current = true;
                  changed.current = true;
                  changeMine(item.id, null);
                  if (!here.current) void reloadCatalog();
                  else if (came.mine !== undefined) backTo(came.mine, MINE);
                  else navigate(MINE, { replace: true });
                }}
              />
            )}
          </ManageContext.Provider>
        </div>
      </div>

      {blocker.state === 'blocked' && (
        <Dialog title={words.title} lead={words.lead} onClose={() => blocker.reset()}>
          <div className="xsw-acts xsm-leave">
            <button type="button" className="xs-btn xs-btn--primary" onClick={() => blocker.reset()}>{words.stay}</button>
            <button type="button" className="xs-btn xs-btn--outline" onClick={() => blocker.proceed()}>{words.go}</button>
          </div>
        </Dialog>
      )}
    </Page>
  );
}
