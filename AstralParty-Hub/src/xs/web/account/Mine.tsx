import { useCallback, useId, useMemo, useRef, useState } from 'react';
import { Link, useLocation } from 'react-router-dom';
import { deleteWorkshopProject, type PlatformUser } from '../../../shared/platformAccountClient';
import type { WorkshopModItem } from '../../../shared/workshopClient';
import { PAGE_GLYPHS } from '../../launcher/glyphPaths';
import { setFlight } from '../flight';
import { mainSpot, useHandOver } from '../focus';
import { Result } from '../form/parts';
import { useSaving } from '../form/useSaving';
import { useCame } from '../mod/came';
import { stateOf } from '../mod/manage/rules';
import { Browse, MANY, useBrowse, type Group, type Split } from '../mods/Browse';
import { reloadCatalog } from '../mods/catalog';
import { ModArt } from '../mods/Face';
import { Flip, grouped, usePointed, type LookAt, type StateOf } from '../mods/Rows';
import { paintOf } from '../mods/types';
import { tellApart, toWebMod, type WebMod } from '../mods/webMod';
import { useZh } from '../shell';
import { TwoStep } from '../TwoStep';
import { isPlain } from '../twice';
import { useOnce } from '../useOnce';
import { EmptyCell } from './EmptyCell';
import { Head } from './Head';
import { Missed } from './Missed';
import { isOwn, markOf, partsOf } from './rules';
import { useMine } from './useMine';

/** 从这一页点开了哪个模组。回到浏览器历史里的同一条时，焦点和右边的大方块还在它上面。 */
let went = { key: '', id: '' };

/** 自己发布的模组：哪个等着审核、哪个没有通过，点一行去管理它。 */
export function Mine({ user }: { user: PlatformUser }) {
  const zh = useZh();
  const { items, busy, trouble, again, drop } = useMine(user.id);
  const retry = useOnce(again);
  if (items) return <Told user={user} items={items} trouble={trouble} busy={busy} again={again} drop={drop} />;
  return (
    <div className="xsl-main">
      {trouble ? (
        <Head lines={[zh ? '没有读到你的模组。' : 'Your mods did not load.']}>
          <p className="xsa-lead">{trouble}</p>
          <div className="xsw-acts">
            <button type="button" className="xs-btn xs-btn--primary" aria-busy={busy || undefined} {...retry}>{busy ? (zh ? '正在读取…' : 'Loading…') : zh ? '重新读取' : 'Try again'}</button>
          </div>
        </Head>
      ) : <p className="xsa-wait" role="status">{zh ? '正在读取你的模组…' : 'Loading your mods…'}</p>}
    </div>
  );
}

function Told({ user, items, trouble, busy, again, drop }: { user: PlatformUser; items: readonly WorkshopModItem[] } & Pick<ReturnType<typeof useMine>, 'trouble' | 'busy' | 'again' | 'drop'>) {
  const zh = useZh();
  const { key } = useLocation();
  const { here } = useCame();
  const box = useRef<HTMLDivElement>(null);
  const [back] = useState(() => (went.key === key ? went.id : ''));
  const { at, wide, slim, hear, cross } = usePointed(box, back);
  const task = useSaving();
  const hand = useHandOver();
  const retry = useOnce(again);

  const mods = useMemo(() => tellApart(items.map((item) => toWebMod(item, zh))), [items, zh]);
  const own = useMemo(() => mods.filter(({ item }) => isOwn(item, user)).length, [mods, user]);
  // 管理员还能管理别人的，那些另放一组，不然看着像全是自己的。平时把没有上架的排在最前面。
  const split = useCallback<Split>((shown) => {
    const { off, rest, others } = partsOf(shown, user);
    const groups: Group[] = [];
    if (off.length) groups.push({ name: rest.length ? (zh ? '没有上架的' : 'Not live') : '', mods: off });
    if (rest.length > MANY) groups.push(...grouped(rest, zh));
    else if (rest.length) groups.push({ name: off.length ? (zh ? '已经上架的' : 'Live') : '', mods: rest });
    if (others.length) {
      groups.push({
        name: zh ? '还可以管理的' : 'Others you can manage',
        lead: zh
          ? <>你登录的是管理员账号，因此也可以管理星枢官方内置的模组和他人发布的模组。需要下架或删除时，请前往<Link to="/admin">管理后台</Link>。这些模组不计入你的名下。</>
          : <>You are signed in as an admin, so you can also manage the built-in mods and mods by other people. To take one down or delete it, go to the <Link to="/admin">admin page</Link>. They do not count as yours.</>,
        mods: others,
        few: 5,
      });
    }
    return groups;
  }, [user, zh]);
  // 搜到的照对得上的先后排，自己的和别人的仍然分开。
  const found = useCallback<Split>((shown) => {
    const mine = shown.filter(({ item }) => isOwn(item, user));
    const others = shown.filter(({ item }) => !isOwn(item, user));
    return [
      ...(mine.length ? [{ name: others.length ? (zh ? '你的' : 'Yours') : '', mods: mine }] : []),
      ...(others.length ? [{ name: zh ? '还可以管理的' : 'Others you can manage', mods: others }] : []),
    ];
  }, [user, zh]);
  const list = useBrowse(mods, { split, found });
  const state = useCallback<StateOf>(({ item }) => markOf(item, zh, isOwn(item, user)), [user, zh]);

  const manage = useCallback<LookAt>((mod) => ({
    to: `${mod.to}?tab=settings`,
    state: { mine: here },
    onClick: (event) => {
      if (isPlain(event)) went = { key, id: mod.id };
    },
  }), [here, key]);
  const look = useCallback<LookAt>((mod) => ({
    to: mod.to,
    viewTransition: true,
    onClick: (event) => {
      if (!isPlain(event)) return;
      setFlight(mod.to, 'list');
      went = { key, id: mod.id };
    },
  }), [key]);

  const on = list.shown.find((mod) => mod.id === at) ?? list.groups[0]?.mods[0];
  /** 正在删除的是哪一个。 */
  const [going, setGoing] = useState('');
  const remove = (mod: WebMod) => {
    if (task.busy) return;
    setGoing(mod.id);
    void task.run(() => deleteWorkshopProject(mod.id), zh ? `“${mod.title}”已删除。` : `“${mod.title}” was deleted.`).then((done) => {
      setGoing('');
      if (done === false) return;
      drop(mod.id);
      void reloadCatalog();
      hand(mainSpot);
    });
  };

  return (
    <div ref={box} className="xsa-tab" onKeyDown={(event) => cross(event, on?.id)}>
      <div className="xsl-main" {...hear}>
        <Head lines={[own ? (zh ? `你有 ${own} 个模组。` : `You have ${own} mod${own === 1 ? '' : 's'}.`) : zh ? '还没有发布过模组。' : 'No mods published yet.']}>
          {!own && <p className="xsa-lead">{zh ? '投稿以后，在这里查看审核进度、上传新版本、修改介绍。' : 'Once you publish one, check its review, upload new versions and edit its page here.'}</p>}
          <div className="xsw-acts">
            <Link className={`xs-btn ${own ? 'xs-btn--outline' : 'xs-btn--primary'}`} to="/extensions/creator">{zh ? '投稿模组' : 'Publish a mod'}</Link>
          </div>
          <Missed user={user.id} />
          {trouble && (
            <div className="xs-note xsa-stale" role="status">
              <p>{zh ? '没有读到最新的清单，下面是上次读到的。' : 'The latest list did not load. Showing the last one that did.'}</p>
              <button type="button" className="xs-btn xs-btn--outline" aria-busy={busy || undefined} {...retry}>{busy ? (zh ? '正在读取…' : 'Loading…') : zh ? '重新读取' : 'Try again'}</button>
            </div>
          )}
        </Head>
        {wide && mods.length > 0 && <p className="xs-sr">{zh ? '在清单的一行上按向右键，可以到右边的按钮。' : 'On a row, press the right arrow key to reach its buttons.'}</p>}
        <Browse list={list} on={wide ? on?.id ?? '' : back} slim={slim} look={manage} state={state} title={zh ? '我的模组' : 'My mods'} search={zh ? '在我的模组里搜索' : 'Search my mods'} />
      </div>
      {wide && (
        <aside className="xsl-side" aria-label={on ? (zh ? `正在看的模组：${on.title}` : `The mod you are pointing at: ${on.title}`) : undefined}>
          {on ? (
            <>
              <Flip id={on.id} to={on.to} type={paintOf(on.kind)}><ModArt mod={on} /></Flip>
              <Now mod={on} own={isOwn(on.item, user)} manage={manage} look={look} busy={task.busy} going={going === on.id} onDelete={() => remove(on)} />
            </>
          ) : <EmptyCell to="/extensions/creator" glyph={PAGE_GLYPHS.plugins} />}
          <div className="xsa-told"><Result said={task.said} /></div>
        </aside>
      )}
    </div>
  );
}

/** 大方块下面：这一个现在怎么样，能对它做什么。own：是不是自己的；going：正在删除的就是它。 */
function Now({ mod, own, manage, look, busy, going, onDelete }: { mod: WebMod; own: boolean; manage: LookAt; look: LookAt; busy: boolean; going: boolean; onDelete: () => void }) {
  const zh = useZh();
  const id = useId();
  const { item } = mod;
  const say = stateOf(item, zh ? '' : 'it', zh, own);
  const by = own ? '' : mod.official ? (zh ? '星枢官方内置' : 'Built into XingShu') : mod.author && (zh ? `${mod.author} 发布` : `By ${mod.author}`);
  const note = item.status && item.status !== 'approved' ? item.reviewNote?.trim() : '';
  return (
    <>
      <h3 id={id} className="xs-serif">{mod.head}{mod.sub && <small>{mod.sub}</small>}</h3>
      <div className="xsl-by">{by && <span>{by}</span>}<span>{mod.kindName}</span>{item.version && <span>{zh ? `版本 ${item.version}` : `Version ${item.version}`}</span>}</div>
      <p>{say.title.charAt(0).toUpperCase() + say.title.slice(1)}{!zh && ' '}{say.text}</p>
      {note && <p>{zh ? '审核说明：' : 'Reviewer’s note: '}{note}</p>}
      <div className="xsw-acts">
        <Link {...manage(mod)} className="xs-btn xs-btn--primary">{zh ? '管理' : 'Manage'}</Link>
        <Link {...look(mod)} className="xs-btn xs-btn--outline">{zh ? '查看介绍' : 'View page'}</Link>
        {/* 换了一个模组就是另一个按钮：问到一半的“确定删除？”不会落到别的模组头上。
            管理员在这里也看得到别人的模组，不放“删除”，免得误点；真要删，去它的管理页。 */}
        {own && <TwoStep key={mod.id} className="xs-btn xs-btn--quiet" label={going ? (zh ? '正在删除…' : 'Deleting…') : zh ? '删除' : 'Delete'} sure={zh ? '确定删除？不能恢复' : 'Delete for good?'} busy={busy} describedby={id} onSure={onDelete} />}
      </div>
    </>
  );
}
