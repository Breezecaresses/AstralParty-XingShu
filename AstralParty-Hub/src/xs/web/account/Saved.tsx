import { useCallback, useEffect, useMemo, useRef, useState, type FormEvent } from 'react';
import { Link, useLocation, useSearchParams } from 'react-router-dom';
import { usePlatformAccount, type PlatformCollection } from '../../../shared/platformAccountClient';
import { Mark } from '../../launcher/Glyph';
import { setFlight } from '../flight';
import { handFocus, mainSpot, useHandOver } from '../focus';
import { Result } from '../form/parts';
import { useSaving } from '../form/useSaving';
import { SaveButton } from '../mod/SaveButton';
import { Browse, useBrowse, type Split } from '../mods/Browse';
import { reloadCatalog, useCatalog } from '../mods/catalog';
import { ModArt, warmCovers, warmLetters } from '../mods/Face';
import { Flip, grouped, ModTold, useMiddle, usePointed, type LookAt, type StateOf } from '../mods/Rows';
import { dropFolder, everySaved, forget, newFolder } from '../mods/saved';
import { paintOf } from '../mods/types';
import { ringLabels, toWebMod, type WebMod } from '../mods/webMod';
import { Once } from '../Once';
import { SHAPES } from '../shapes';
import { useZh } from '../shell';
import { tell } from '../tell';
import { TwoStep } from '../TwoStep';
import { isPlain } from '../twice';
import { useOnce } from '../useOnce';
import { EmptyCell } from './EmptyCell';
import { Head } from './Head';
import { isOwn, markOf } from './rules';
import { useElsewhere } from './useElsewhere';

/** 从这一页点开了哪个模组。回到浏览器历史里的同一条时，焦点和右边的大方块还在它上面。 */
let went = { key: '', id: '' };

const NAME_LIMIT = 40;

/** 按编号和短名都找得到。 */
const byId = (mods: readonly WebMod[]) => new Map(mods.flatMap((mod) => mod.ids.filter(Boolean).map((id) => [id, mod] as const)));

function Waiting() {
  const zh = useZh();
  return <p className="xsa-wait" role="status">{zh ? '正在读取收藏的模组…' : 'Loading your saved mods…'}</p>;
}

/** 收藏过的模组。上面一排是收藏夹。 */
export function Saved() {
  const zh = useZh();
  const { items, status, busy } = useCatalog();
  const mods = useMemo(() => ringLabels(items, zh), [items, zh]);
  /** 没有读到过。再读的时候说明和按钮都留着，只换按钮上的字。 */
  const [failed, setFailed] = useState(false);
  if (!failed && status === 'failed') setFailed(true);
  const hand = useHandOver();
  const retry = useOnce(() => void reloadCatalog().then(() => hand(mainSpot)));
  // 公开清单为空时也可能收藏了凭链接访问的模组。
  if (mods.length || status === 'ready') return <Told mods={mods} />;
  return (
    <div className="xsl-main">
      {failed ? (
        <Head lines={[zh ? '没有读到收藏的模组。' : 'Your saved mods did not load.']}>
          <p className="xsa-lead">{zh ? '请检查网络连接，然后重新读取。' : 'Check your connection, then try again.'}</p>
          <div className="xsw-acts">
            <button type="button" className="xs-btn xs-btn--primary" aria-busy={busy || undefined} {...retry}>{busy ? (zh ? '正在读取…' : 'Loading…') : zh ? '重新读取' : 'Try again'}</button>
          </div>
        </Head>
      ) : <Waiting />}
    </div>
  );
}

function Told({ mods }: { mods: readonly WebMod[] }) {
  const zh = useZh();
  const { user, follows, bookmarks, collections } = usePlatformAccount();
  const { key } = useLocation();
  const [params, setParams] = useSearchParams();
  const box = useRef<HTMLDivElement>(null);
  const [back] = useState(() => (went.key === key ? went.id : ''));
  const { at, wide, slim, hear, cross } = usePointed(box, back);

  const every = useMemo(() => everySaved({ follows, bookmarks, collections }), [bookmarks, collections, follows]);
  const open = useMemo(() => byId(mods), [mods]);
  const { items, gone, failed, waiting } = useElsewhere(useMemo(() => every.filter((id) => !open.has(id)), [every, open]));
  /** 收藏过、不在公开清单里的。 */
  const hidden = useMemo(() => items.map((item) => toWebMod(item, zh)), [items, zh]);
  const privateRows = useMemo(() => new Set(hidden), [hidden]);
  const known = useMemo(() => byId([...hidden, ...mods]), [hidden, mods]);
  // 地址里写的收藏夹已经没有了，就当是“全部”。
  const folder = collections.find(({ id }) => id === params.get('folder'));
  const now = folder ? folder.modIds : every;
  const allIds = useMemo(() => new Set(every), [every]);
  const currentIds = useMemo(() => folder ? new Set(folder.modIds) : allIds, [allIds, folder]);
  // 刚取消收藏、刚移出去的那一行先留着，还能点回来；换一个收藏夹、离开这一页以后就没有了。
  const where = folder?.id ?? '';
  const [listed, setListed] = useState({ where, ids: now });
  const added = useMemo(() => {
    if (listed.ids === now) return false;
    const previous = new Set(listed.ids);
    return now.some((id) => !previous.has(id));
  }, [listed.ids, now]);
  if (listed.where !== where) setListed({ where, ids: now });
  else if (added) setListed({ where, ids: [...new Set([...listed.ids, ...now])] });

  const shown = useMemo(() => [...new Set(listed.ids.flatMap((id) => known.get(id) ?? []))], [known, listed.ids]);
  const split = useCallback<Split>((some, many) => {
    const rest = some.filter((mod) => !privateRows.has(mod));
    const off = some.filter((mod) => privateRows.has(mod));
    return [
      ...(many ? grouped(rest, zh) : rest.length ? [{ name: '', mods: rest }] : []),
      ...(off.length ? [{ name: zh ? '不在公开清单里的' : 'Not in the public list', mods: off }] : []),
    ];
  }, [privateRows, zh]);
  const list = useBrowse(shown, { split, typed: false });
  const state = useCallback<StateOf>((mod) => {
    if (!mod.ids.some((id) => currentIds.has(id))) return { text: where ? (zh ? '已移出' : 'Removed') : zh ? '已取消收藏' : 'No longer saved', mild: true };
    return privateRows.has(mod) ? markOf(mod.item, zh, Boolean(user && isOwn(mod.item, user))) : null;
  }, [currentIds, privateRows, user, where, zh]);
  /** 知道是什么的有几个。同一个模组存过编号又存过短名的，算一个。 */
  const countOf = useMemo(() => {
    const counts = new Map<readonly string[], number>();
    for (const ids of [every, ...collections.map((one) => one.modIds)]) {
      const seen = new Set<WebMod>();
      for (const id of ids) {
        const mod = known.get(id);
        if (mod) seen.add(mod);
      }
      counts.set(ids, seen.size);
    }
    return (ids: readonly string[]) => counts.get(ids) ?? 0;
  }, [collections, every, known]);
  const total = countOf(every);
  /** 只放在这个收藏夹里的有几个：没读到的也算，已经找不到的不算。 */
  const only = useMemo(() => {
    if (!folder) return 0;
    const missing = new Set(gone);
    const elsewhere = new Set(everySaved({ follows, bookmarks, collections: collections.filter((other) => other !== folder) }));
    const alone = folder.modIds.filter((id) => !missing.has(id) && !(known.get(id)?.ids ?? [id]).some((name) => elsewhere.has(name)));
    return new Set(alone.map((id) => known.get(id)?.id ?? id)).size;
  }, [bookmarks, collections, folder, follows, gone, known]);

  // 指过去时图和大字都已经在了，不会先空一下。
  useEffect(() => {
    if (!wide) return undefined;
    let stop = () => {};
    const timer = window.setTimeout(() => {
      warmLetters(shown);
      stop = warmCovers(shown);
    }, 1200);
    return () => {
      window.clearTimeout(timer);
      stop();
    };
  }, [shown, wide]);

  const look = useCallback<LookAt>((mod) => ({
    to: mod.to,
    viewTransition: true,
    onClick: (event) => {
      if (!isPlain(event)) return;
      setFlight(mod.to, 'list');
      went = { key, id: mod.id };
    },
  }), [key]);

  const pick = (id: string) => setParams((old) => {
    const next = new URLSearchParams(old);
    if (id) next.set('folder', id);
    else next.delete('folder');
    return next;
  }, { replace: true, preventScrollReset: true });

  const visible = useMemo(() => {
    const rows = new Map<string, WebMod>();
    for (const mod of list.shown) if (!rows.has(mod.id)) rows.set(mod.id, mod);
    return rows;
  }, [list.shown]);
  const on = visible.get(at) ?? list.groups[0]?.mods[0];
  /** 收藏、取消收藏没有成功。右边随时会换成别的模组，所以写清楚是哪一个。 */
  const [trouble, setTrouble] = useState('');
  const nothing = !total && !shown.length && !collections.length;
  const title = total ? (zh ? `收藏了 ${total} 个模组。` : `${total} mod${total === 1 ? '' : 's'} saved.`)
    : gone.length && !failed ? (zh ? '收藏过的模组已经找不到了。' : 'The mods you saved are gone.')
      : failed ? (zh ? '没有读到收藏的模组。' : 'Your saved mods did not load.')
        : zh ? '还没有收藏过模组。' : 'Nothing saved yet.';
  return (
    <div ref={box} className="xsa-tab" onKeyDown={(event) => cross(event, on?.id)}>
      <div className="xsl-main" {...hear}>
        {!total && waiting ? <Waiting /> : (
          <Head lines={[title]}>
            {!total && (
              <>
                <p className="xsa-lead">{failed ? (zh ? '请检查网络连接，稍后再来查看。' : 'Check your connection and come back later.') : zh ? '在模组的介绍页点“收藏”，它就会出现在这里。' : 'Choose “Save” on a mod’s page and it shows up here.'}</p>
                <div className="xsw-acts"><Link className="xs-btn xs-btn--primary" to="/dashboard">{zh ? '查看全部模组' : 'See every mod'}</Link></div>
              </>
            )}
            {gone.length > 0 && <Gone ids={gone} only={!total && !failed} />}
            {total > 0 && failed > 0 && <p className="xsa-fine">{zh ? `另有 ${failed} 个没有读到，请稍后再来查看。` : `${failed} more did not load. Check back later.`}</p>}
          </Head>
        )}
        {wide && shown.length > 0 && <p className="xs-sr">{zh ? '在清单的一行上按向右键，可以到右边的按钮。' : 'On a row, press the right arrow key to reach its buttons.'}</p>}
        {/* 一个都没收藏过的，也能先建好收藏夹。 */}
        {!(nothing && waiting) && (
          <Browse
            list={list}
            on={wide ? on?.id ?? '' : back}
            slim={slim}
            look={look}
            state={state}
            title={folder?.name ?? (zh ? '收藏的模组' : 'Saved mods')}
            search={zh ? '在收藏的模组里搜索' : 'Search your saved mods'}
            bar={<Folders folders={collections} on={where} total={total} countOf={countOf} onPick={pick} />}
          >
            {folder && <Folder key={folder.id} folder={folder} only={only} bare={!shown.length && !(waiting && folder.modIds.length > 0)} />}
          </Browse>
        )}
      </div>
      {wide && (
        <aside className="xsl-side" aria-label={on ? (zh ? `正在看的模组：${on.title}` : `The mod you are pointing at: ${on.title}`) : undefined}>
          {on ? (
            <>
              <Flip id={on.id} to={on.to} type={paintOf(on.kind)}><ModArt mod={on} /></Flip>
              <ModTold mod={on} by={on.author} look={look}>
                <SaveButton
                  key={on.id}
                  modId={on.ids.find((id) => allIds.has(id)) ?? on.id}
                  onTrouble={(why) => setTrouble(why && `${on.title}${zh ? '：' : ': '}${why}`)}
                />
              </ModTold>
            </>
          ) : <EmptyCell to="/dashboard" glyph={SHAPES.heart} />}
          <div className="xsa-told"><Result said={trouble ? { good: false, text: trouble } : null} /></div>
        </aside>
      )}
    </div>
  );
}

/** 收藏过、现在找不到的。只剩编号，说不出是哪几个，所以一起移出。only：收藏过的全都是，上面的标题已经说过找不到了。 */
function Gone({ ids, only }: { ids: readonly string[]; only: boolean }) {
  const zh = useZh();
  const task = useSaving();
  const many = ids.length;
  return (
    <>
      <p className="xsa-fine">
        {only
          ? zh ? `一共 ${many} 个，可能被作者下架或删除。` : `${many} in total. The author may have taken ${many === 1 ? 'it' : 'them'} down.`
          : zh ? `另有 ${many} 个收藏过的模组已经找不到了，可能被作者下架或删除。` : `${many} more saved mod${many === 1 ? '' : 's'} can no longer be found. The author may have taken ${many === 1 ? 'it' : 'them'} down.`}
        <TwoStep
          label={task.busy ? (zh ? '正在移出…' : 'Removing…') : zh ? '移出收藏' : 'Remove from saved'}
          sure={zh ? `确定移出这 ${many} 个？` : `Remove ${many === 1 ? 'it' : 'them'}?`}
          busy={task.busy}
          onSure={() => void task.run(async () => {
            for (const id of ids) await forget(id);
          }, '').then((done) => {
            if (done === false) return;
            tell(zh ? '已移出收藏。' : 'Removed from saved.');
            handFocus(mainSpot());
          })}
        />
      </p>
      <Result said={task.said} />
    </>
  );
}

function Chip({ id, label, count, on, onPick }: { id: string; label: string; count: number; on: boolean; onPick: (id: string) => void }) {
  return <Once data-folder={id} title={label} aria-pressed={on} onPick={() => onPick(on ? '' : id)}><span>{label}</span><b>{count}</b></Once>;
}

/** 一排收藏夹，最后一个是新建。新建只问名字，就在这一排里填。 */
function Folders({ folders, on, total, countOf, onPick }: { folders: readonly PlatformCollection[]; on: string; total: number; countOf: (ids: readonly string[]) => number; onPick: (id: string) => void }) {
  const zh = useZh();
  const task = useSaving();
  const [naming, setNaming] = useState(false);
  const [name, setName] = useState('');
  const row = useRef<HTMLDivElement>(null);
  const input = useRef<HTMLInputElement>(null);
  const hand = useHandOver();
  useMiddle(row, on);
  useEffect(() => {
    if (naming) input.current?.focus();
  }, [naming]);
  /** 人还在这一格时，选着的是哪一个；去了别处就是空的。 */
  const here = useRef<string | null>(null);
  useEffect(() => {
    here.current = on;
    return () => {
      here.current = null;
    };
  }, [on]);

  const close = () => {
    // 正在创建的收不回来，等它有了结果。
    if (task.busy) return;
    setNaming(false);
    setName('');
    hand(() => row.current?.querySelector<HTMLElement>('[data-new]'));
  };
  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (task.busy) return;
    if (!name.trim()) {
      input.current?.focus();
      return;
    }
    const made = await task.run(() => newFolder(name.trim()), '');
    if (made === false) {
      handFocus(input.current, input.current?.form);
      return;
    }
    setNaming(false);
    setName('');
    // 等的时候去看了别的收藏夹、离开了这一格的，不把人拉过来。
    if (made?.id && here.current === on) onPick(made.id);
    // 新的那个已经排进来了，“选中它”要等地址换好，会晚一点。
    hand(() => row.current?.querySelector<HTMLElement>(`[data-folder="${CSS.escape(made?.id ?? '')}"]`));
  };
  return (
    <div ref={row} className="xsl-types xsa-folders" role="group" aria-label={zh ? '收藏夹' : 'Folders'} data-naming={naming || undefined}>
      {folders.length > 0 && <Chip id="" label={zh ? '全部' : 'All'} count={total} on={!on} onPick={onPick} />}
      {folders.map((folder) => <Chip key={folder.id} id={folder.id} label={folder.name} count={countOf(folder.modIds)} on={on === folder.id} onPick={onPick} />)}
      {naming ? (
        <form className="xsa-naming" onSubmit={(event) => void submit(event)} onKeyDown={(event) => {
          if (event.key !== 'Escape' || event.nativeEvent.isComposing) return;
          event.preventDefault();
          close();
        }}
        >
          <input ref={input} className="xs-input" value={name} maxLength={NAME_LIMIT} readOnly={task.busy} autoComplete="off" enterKeyHint="done" placeholder={zh ? '例如：开黑必备' : 'For example: Game night'} aria-label={zh ? '新收藏夹的名称' : 'Name of the new folder'} onChange={(event) => setName(event.target.value)} />
          <button type="submit" className="xs-btn xs-btn--primary" aria-disabled={!name.trim() || task.busy || undefined} aria-busy={task.busy || undefined}>{task.busy ? (zh ? '正在创建…' : 'Creating…') : zh ? '创建' : 'Create'}</button>
          <button type="button" className="xs-btn xs-btn--quiet" aria-disabled={task.busy || undefined} onClick={close}>{zh ? '取消' : 'Cancel'}</button>
          {task.said && !task.said.good && <p className="xsw-error" role="alert">{task.said.text}</p>}
        </form>
      ) : (
        <button
          type="button"
          data-new
          onClick={() => {
            task.setSaid(null);
            setNaming(true);
          }}
        >
          <Mark name="plus" />{zh ? '新建收藏夹' : 'New folder'}
        </button>
      )}
    </div>
  );
}

/**
 * 选中的收藏夹：以前写过的简介、删除。bare 是下面一行都没有列出来。
 * only 是只放在这个收藏夹里的有几个：删掉收藏夹，它们也跟着没有了。
 */
function Folder({ folder, only, bare }: { folder: PlatformCollection; only: number; bare: boolean }) {
  const zh = useZh();
  const task = useSaving();
  const why = !bare ? ''
    : folder.modIds.length ? (zh ? '里面的模组没有读到，或者已经找不到了。' : 'The mods in this folder did not load or can no longer be found.')
      : zh ? '这个收藏夹还是空的。在模组的介绍页点“收藏”，可以放进来。' : 'This folder is empty. Choose “Save” on a mod’s page to put it here.';
  return (
    <div className="xsa-folder">
      <p>{folder.description?.trim() || why}</p>
      <TwoStep
        className="xs-btn xs-btn--quiet"
        label={task.busy ? (zh ? '正在删除…' : 'Deleting…') : zh ? '删除收藏夹' : 'Delete folder'}
        sure={only ? (zh ? `确定删除？有 ${only} 个只放在这里` : `Delete it? ${only} mod${only === 1 ? ' is' : 's are'} only here`) : zh ? '确定删除？' : 'Delete it?'}
        busy={task.busy}
        onSure={() => void task.run(() => dropFolder(folder.id), '').then((done) => {
          if (done === false) return;
          tell(zh ? `收藏夹“${folder.name}”已删除。` : `Folder “${folder.name}” deleted.`);
          handFocus(mainSpot());
        })}
      />
      <Result said={task.said} />
    </div>
  );
}
