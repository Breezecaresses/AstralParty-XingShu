import { useEffect, useLayoutEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { Link, useLocation, useNavigate } from 'react-router-dom';
import { normalizeModuleSlug } from '../../../pages/launcher/launcherModMeta';
import { isPlatformAdmin, usePlatformAccount } from '../../../shared/platformAccountClient';
import type { WorkshopModItem } from '../../../shared/workshopClient';
import { Mark } from '../../launcher/Glyph';
import { INSPIRED_BY } from '../../launcher/modCopy';
import type { WebMod } from '../mods/webMod';
import { useZh } from '../shell';
import { isCalm } from '../useMedia';
import { useCame, type Came } from './came';
import { CardActs } from './CardActs';
import { Comments } from './Comments';
import { Facts } from './Facts';
import { Files } from './Files';
import { ended, Hero } from './Hero';
import { History } from './History';
import { Kin } from './Kin';
import { canManage, isAuthor } from './manage/rules';
import { codeFilesOf, isApproved, packsOf, updatesOf } from './packages';
import { sizeOf } from './when';
import { Prose } from './ProseView';
import { Reactions } from './Reactions';
import { Review } from './Review';
import { SaveButton } from './SaveButton';
import { picturesOf, Shots, Viewer } from './Shots';
import type { ModDetail } from './useModDetail';
import { useNear } from './useNear';

/** 以前分成几个标签页，现在一页到底：旧链接里的 ?tab= 滚到对应的地方。 */
const PLACES: Record<string, string> = { description: 'about', gallery: 'shots', changelog: 'updates', versions: 'files' };

/** 说明里写着作者、来历或许可的几个官方模组。官方说明只有中文的，英文页上不放，这几句要另外写。 */
const ENGLISH_CREDITS: Record<string, string> = {
  'voice-subtitle': 'Made by 南瓜马车. The subtitle text is provided under CC BY-SA 4.0.',
  'fps-unlock': 'Made by 南瓜马车.',
  'room-record-helper': 'Inspired by AutoDifficulty and NoBotMod.',
  'popup-skip-boost': 'Inspired by AutoDismiss.',
  'bring-to-front': 'Inspired by Astral Party Toys.',
};

const same = (a: string, b: string) => a.replace(/[^\p{L}\p{N}]+/gu, '') === b.replace(/[^\p{L}\p{N}]+/gu, '');

/**
 * 玩家看到的介绍页，最上面那一行格子以外的部分。每个模组重新画一次，展开的、写到一半的不会串到下一个去。
 * children 放在最上面。
 */
export function Look({ item, mod, detail, children }: { item: WorkshopModItem; mod: WebMod; detail: ModDetail; children?: ReactNode }) {
  const zh = useZh();
  const { hash, search, state } = useLocation();
  const navigate = useNavigate();
  const { user } = usePlatformAccount();
  const { came, here, stay } = useCame();
  const { full, problem, reload, patch, remember } = detail;
  const packs = useMemo(() => packsOf(item), [item]);
  const updates = useMemo(() => updatesOf(item), [item]);
  const codeFiles = useMemo(() => codeFilesOf(item), [item]);
  const [view, setView] = useState(-1);
  /** 打不开的图，封面也算。 */
  const [broken, setBroken] = useState<readonly string[]>([]);
  const fail = (src: string) => setBroken((old) => (old.includes(src) ? old : [...old, src]));
  const shots = useMemo(() => picturesOf(item).filter((picture) => !broken.includes(picture.src)), [item, broken]);
  const [talk, near] = useNear<HTMLElement>();
  const box = useRef<HTMLDivElement>(null);

  // 从别的介绍页换过来：内容很快地淡入，图翻一下，看得出换了一个。
  const [turned] = useState(Boolean(came.turned));
  useLayoutEffect(() => {
    if (turned && !isCalm()) box.current?.animate([{ opacity: 0.2 }, {}], { duration: 140, easing: 'ease-out' });
  }, [turned]);

  // 旧链接里的 ?tab= 和 #mod-comments：滚到对应的地方。留言和图片是陆续到的，会把那里推开，
  // 底下还不够长时也滚不到位。所以在人自己动之前，内容每变一次高矮就再对一次。
  const [goal] = useState(() => {
    const tab = new URLSearchParams(search).get('tab') ?? '';
    return tab === 'settings' ? '' : hash.slice(1) || PLACES[tab] || '';
  });
  const wanted = useRef(goal);
  // 记下以后就把它从地址里拿掉：看过别的再返回、刷新，都停在离开时的地方，不会又被带到那里去。
  useEffect(() => {
    if (!goal) return;
    const rest = new URLSearchParams(search);
    rest.delete('tab');
    const query = rest.toString();
    navigate({ search: query && `?${query}` }, { replace: true, preventScrollReset: true, state });
    // 只在刚打开时看一次。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  useEffect(() => {
    const place = full && wanted.current ? document.getElementById(wanted.current) : null;
    if (!place || !box.current) return undefined;
    const stop = new AbortController();
    const { signal } = stop;
    const enough = () => {
      wanted.current = '';
      stop.abort();
    };
    const aim = new ResizeObserver(() => place.scrollIntoView());
    aim.observe(box.current);
    const timer = window.setTimeout(enough, 8000);
    signal.addEventListener('abort', () => {
      aim.disconnect();
      window.clearTimeout(timer);
    });
    for (const name of ['wheel', 'touchstart', 'pointerdown', 'keydown']) window.addEventListener(name, enough, { signal, passive: true });
    return () => stop.abort();
  }, [full]);

  const admin = isPlatformAdmin(user);
  const { official } = mod;
  const about = item.longDescription?.trim() ?? '';
  const credit = official ? INSPIRED_BY[normalizeModuleSlug(mod.id)] : undefined;
  // 作者写的全部说明，开头的“原作者”也留着。官方模组只有中文的，英文界面里就看上面那一句。
  // 官方说明末尾括号里的致谢不重复写：下面那一行写得更全，也能点过去。
  const told = !official ? mod.description : credit ? mod.text.replace(/（[^（）]*致谢[^（）]*）\s*$/u, '') : mod.text;
  const does = (zh || !official) && !same(told, mod.brief) ? told : '';
  const headline = item.promoHeadline?.trim() ?? '';
  const covers = mod.cover && !broken.includes(mod.cover) ? [{ src: mod.cover, caption: item.name }] : [];
  const toFiles = () => {
    document.getElementById('files')?.scrollIntoView({ behavior: isCalm() ? 'auto' : 'smooth' });
    document.getElementById('xsd-files')?.focus({ preventScroll: true });
  };

  const english = !zh && official ? ENGLISH_CREDITS[normalizeModuleSlug(mod.id)] : undefined;
  const thanks = english ? <p className="xsd-thanks">{english}</p> : credit && (
    <p className="xsd-thanks">
      {zh ? '功能灵感来自 ' : 'Inspired by the open-source work of '}
      <a href={credit.url} target="_blank" rel="noreferrer">{credit.author}<Mark name="out" /></a>
      {zh ? ' 的开源项目，感谢原作者。' : '. Thank you.'}
    </p>
  );
  const how = official && (
    <section className="xsd-part" aria-labelledby="xsd-how">
      <h2 id="xsd-how" className="xs-serif">{zh ? '怎么使用' : 'How to use it'}</h2>
      <p className="xsd-text">{zh ? '在启动器里安装或启用，下次启动游戏时生效。不需要时，在启动器的“模组”页停用即可。' : 'Install or turn it on in the launcher; it takes effect the next time you launch the game. Turn it off anytime from the launcher’s Mods page.'}</p>
      {!does && thanks}
    </section>
  );

  return (
    <div ref={box}>
      {children}
      <div className="xsw-wrap"><Review item={item} mod={mod} owner={isAuthor(item, user)} admin={admin} patch={patch} remember={remember} reload={reload} /></div>

      <Hero mod={mod} turned={turned} cover={covers.length > 0} onCover={() => setView(0)} onFail={() => fail(mod.cover)}>
        <CardActs mod={mod} packs={packs} full={full} patch={patch} onPick={toFiles} save={<SaveButton modId={mod.id} />}>
          {canManage(item, user, admin) && <Link className="xs-btn xs-btn--quiet" to="?tab=settings" state={{ ...stay, look: here } satisfies Came}>{zh ? '管理这个模组' : 'Manage'}</Link>}
        </CardActs>
      </Hero>

      <div className="xsw-wrap xsd-body">
        <div className="xsd-main" lang={!zh && !official ? 'zh-CN' : undefined}>
          {(does || headline) && (
            <section className="xsd-part" aria-labelledby="xsd-does">
              <h2 id="xsd-does" className="xs-serif">{zh ? '它做什么' : 'What it does'}</h2>
              {headline && <p className="xsd-text">{headline}</p>}
              {does && <p className="xsd-text">{ended(does, zh)}</p>}
              {does && thanks}
            </section>
          )}
          {!does && how}

          <Shots pictures={shots} video={item.promoVideoUrl} onOpen={(at) => setView(at + covers.length)} onFail={fail} />

          {mod.code && (
            <div className="xs-note xsd-code">
              <h2 className="xs-serif">{zh ? '这个模组包含代码。' : 'This mod contains code.'}</h2>
              <p>{zh ? '含代码的模组能做的事更多，投稿时由人工检查。' : 'Mods with code can do more, so people check them before they are published.'}{isApproved(item.status) && (zh ? '这个版本已经通过检查。' : ' This version passed.')}</p>
              {codeFiles.length > 0 && <ul aria-label={zh ? '包里的代码文件' : 'Code files in it'}>{codeFiles.map(({ name, sizeBytes }) => <li key={name}><code>{name}</code><span>{sizeOf(sizeBytes)}</span></li>)}</ul>}
            </div>
          )}

          {!full && !problem && !official && <p className="xsd-wait" role="status">{zh ? '正在读取文件和介绍…' : 'Loading files and details…'}</p>}
          {problem === 'failed' && !full && (
            <p className="xsd-wait" role="alert">{zh ? '文件、介绍和更新记录没有读到。' : 'Files and details did not load.'}<button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={reload}>{zh ? '重新读取' : 'Try again'}</button></p>
          )}

          {full && !official && packs.now.length > 0 && <Files mod={mod} packs={packs} patch={patch} />}
          {full && !official && about && !same(about, mod.description) && (
            <section id="about" className="xsd-part" aria-labelledby="xsd-about">
              <h2 id="xsd-about" className="xs-serif">{zh ? '作者的介绍' : 'From the author'}</h2>
              <Prose text={about} />
            </section>
          )}
          {full && <History updates={updates} />}
        </div>

        <aside className="xsd-side">
          {does && how}
          <Facts mod={mod} />
          <div className="xsd-report-link">
            <Link className="xs-link" to={`/feedback?mod=${encodeURIComponent(item.id)}&write=1`}>
              {zh ? '这个模组遇到问题？前往问题反馈' : 'Issue with this mod? Report it'}
              <Mark name="go" />
            </Link>
          </div>
        </aside>

        <section ref={talk} id="mod-comments" className="xsd-part xsd-said-by" aria-labelledby="xsd-talk">
          <h2 id="xsd-talk" className="xs-serif">{zh ? '大家怎么说' : 'What people say'}</h2>
          <Reactions item={item} patch={patch} near={near} />
          <Comments modId={mod.id} near={near} />
        </section>
      </div>

      <Kin mod={mod} />
      {view >= 0 && <Viewer pictures={[...covers, ...shots]} start={view} onClose={() => setView(-1)} />}
    </div>
  );
}
