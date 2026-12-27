import { useRef, useState } from 'react';
import type { GameEmoteItem } from '../../../shared/gameEmotes';
import { setPlatformModReaction, usePlatformAccount } from '../../../shared/platformAccountClient';
import type { WorkshopModItem } from '../../../shared/workshopClient';
import { Dialog } from '../Dialog';
import { Pick } from '../Pick';
import { Lens } from '../shapes';
import { useZh } from '../shell';
import { useOnce } from '../useOnce';
import { whyNot } from '../whyNot';
import { useEmotes } from './emotes';
import type { Patch } from './useModDetail';

/** 一行里直接看得到几种，其余的点开看。 */
const SHOWN = 10;

/** 等服务器的答复最多等这么久：一个一直没有回话，后面贴的不能都跟着等。 */
const WAIT = 15_000;

interface Emote {
  /** 自己贴了没有。 */
  on: boolean;
  count: number;
}

interface Reacting {
  /** 有人贴过的，按摆放的先后。 */
  ids: readonly string[];
  /** 一行里直接看得到的。 */
  shown: readonly string[];
  mine: readonly string[];
  error: string;
  of: (emoteId: string) => Emote;
  toggle: (emoteId: string) => void;
  clear: () => void;
}

/** 贴表情：点了马上变，再一个个告诉服务器；没有成功的变回来，并说明原因。 */
function useReacting(item: WorkshopModItem, patch: Patch): Reacting {
  const zh = useZh();
  const { reactionsMulti } = usePlatformAccount();
  /** 还没有得到答复的，先按点完的样子画。turn 是第几次点的：答复到了，只收掉那一次的。 */
  const [doing, setDoing] = useState<ReadonlyMap<string, Emote & { turn: number }>>(new Map());
  /** 点过以后就不再换位置，刚点的那个不会忽然跑到别处去，刚取下的也留在原处。 */
  const [fixed, setFixed] = useState<{ order: readonly string[]; touched: readonly string[] } | null>(null);
  const [error, setError] = useState('');
  const line = useRef(Promise.resolve());
  const turns = useRef(0);

  const saved = reactionsMulti[item.id] ?? item.viewerState?.viewerEmoteIds ?? [];
  const given = [...(item.reactions ?? [])].sort((a, b) => b.count - a.count);
  const of = (id: string): Emote => doing.get(id) ?? { on: saved.includes(id), count: given.find((one) => one.emoteId === id)?.count ?? 0 };

  const order = fixed?.order ?? given.map((one) => one.emoteId);
  const ids = [...new Set([...order, ...given.map((one) => one.emoteId), ...doing.keys()])];
  const mine = [...new Set([...saved, ...doing.keys()])].filter((id) => of(id).on);
  const head = order.length <= SHOWN + 1 ? order.length : SHOWN;
  // 自己贴的，总在外面看得到。
  const shown = [...ids.slice(0, head), ...ids.slice(head).filter((id) => mine.includes(id) || fixed?.touched.includes(id)).slice(0, 6)];

  const send = (changed: readonly string[], on: boolean, emoteId: string, action: 'toggle' | 'clear') => {
    turns.current += 1;
    const turn = turns.current;
    setError('');
    setFixed((old) => ({ order: old?.order ?? order, touched: [...(old?.touched ?? []), ...changed] }));
    setDoing((old) => new Map([...old, ...changed.map((id) => [id, { on, count: Math.max(0, of(id).count + (on ? 1 : -1)), turn }] as const)]));
    line.current = line.current.then(async () => {
      let timer = 0;
      const late = new Promise<null>((resolve) => { timer = window.setTimeout(() => resolve(null), WAIT); });
      try {
        const answer = await Promise.race([setPlatformModReaction(item.id, emoteId, action), late]);
        if (answer) {
          const { reactions, reactionTotal, viewerEmoteId, viewerEmoteIds } = answer;
          patch(({ viewerState }) => ({ reactions, reactionTotal, ...(viewerState && { viewerState: { ...viewerState, viewerEmoteId, viewerEmoteIds } }) }));
        } else {
          setError(on
            ? zh ? '没有等到服务器的答复，可能已经贴上了。' : 'The server did not answer. It may have been added anyway.'
            : zh ? '没有等到服务器的答复，可能已经取下了。' : 'The server did not answer. It may have been removed anyway.');
        }
      } catch (reason) {
        setError(whyNot(reason, zh, zh ? '没有成功，请稍后重试。' : 'That did not work. Please try again later.'));
      }
      window.clearTimeout(timer);
      setDoing((old) => new Map([...old].filter(([, one]) => one.turn !== turn)));
    });
  };

  return {
    ids, shown, mine, error, of,
    // 同一个还没有得到答复时再点的不算：双击不会贴上又取下。
    toggle: (id) => {
      if (!doing.has(id)) send([id], !of(id).on, id, 'toggle');
    },
    clear: () => {
      if (mine.length) send(mine, false, mine[0], 'clear');
    },
  };
}

/** 表情叫什么。多数表情的名字里已经带着角色名。 */
const nameOf = (meta?: GameEmoteItem | null) => (!meta ? '' : meta.name.includes(meta.characterName) ? meta.name : `${meta.characterName} ${meta.name}`);

/** near：快看到了，才去取名字和图。先空着的也占好位置，一共几行一开始就定了。图读不到时退化成角色首字徽标，不露破图。 */
function EmoteButton({ id, reacting, near = true, big = false }: { id: string; reacting: Reacting; near?: boolean; big?: boolean }) {
  const zh = useZh();
  const emotes = useEmotes(near);
  const meta = emotes?.findEmoteMeta(id);
  const name = nameOf(meta);
  const src = emotes ? emotes.emoteImageUrl(id) : '';
  const [broken, setBroken] = useState('');
  const { on, count } = reacting.of(id);
  const once = useOnce(() => reacting.toggle(id));
  const people = !count ? '' : zh ? `，${count} 人贴了` : `, ${count}`;
  const fallbackChar = Array.from((meta?.characterName || meta?.name || id).trim())[0] ?? '表';
  return (
    <button type="button" className="xsd-emote" data-big={big || undefined} aria-pressed={on} title={name || undefined} aria-label={(name || (zh ? '表情' : 'Emote')) + people} {...once}>
      {!emotes ? (
        <span className="xsd-emote-wait" />
      ) : broken === src ? (
        <span className="xsd-emote-miss" aria-hidden="true">{fallbackChar}</span>
      ) : (
        <img src={src} alt="" loading="lazy" decoding="async" onError={() => setBroken(src)} />
      )}
      {(count > 0 || !big) && <span data-none={!count || undefined}>{count}</span>}
    </button>
  );
}

function Picker({ reacting, onClose }: { reacting: Reacting; onClose: () => void }) {
  const zh = useZh();
  const emotes = useEmotes(true);
  const { ids: given, mine, error } = reacting;
  // 打开时还没有人贴过，就不放“大家贴的”，免得贴上第一个以后这一排忽然挪动。
  const [used] = useState(given.length > 0);
  const [tab, setTab] = useState(given.length > SHOWN ? 'given' : 'common');
  const [query, setQuery] = useState('');
  const words = query.trim().toLowerCase();
  const group = emotes?.GAME_EMOTE_GROUPS.find((one) => one.id === tab);
  const ids = !emotes ? []
    : words ? emotes.ALL_GAME_EMOTES.filter((one) => `${one.characterName} ${one.name}`.toLowerCase().includes(words)).map((one) => one.id)
      : tab === 'given' ? given
        : tab === 'common' ? emotes.FEATURED_EMOTE_IDS
          : tab === 'moving' ? emotes.ANIMATED_GAME_EMOTES.map((one) => one.id)
            : (group?.emotes.map((one) => one.id) ?? []);
  const tabs = [...(used ? [['given', zh ? '大家贴的' : 'Used here']] : []), ['common', zh ? '常用' : 'Common'], ['moving', zh ? '会动的' : 'Animated']];
  const hint = mine.length
    ? (zh ? `你贴了 ${mine.length} 个，再点一下就取下。` : `You added ${mine.length}. Tap again to remove.`)
    : zh ? '点一下就贴上，可以贴好几个。' : 'Tap to add; you can add several.';
  return (
    <Dialog wide title={zh ? '贴表情' : 'React'} onClose={onClose}>
      <div className="xsd-picker-bar">
        <label className="xsd-picker-find">
          <Lens />
          <input className="xs-input" type="search" value={query} onChange={(event) => setQuery(event.target.value)} placeholder={zh ? '找角色或表情的名字' : 'Find a character or an emote'} aria-label={zh ? '找表情' : 'Find an emote'} />
        </label>
        <div className="xsw-seg">
          {tabs.map(([id, label]) => <button key={id} type="button" aria-pressed={!words && tab === id} onClick={() => { setTab(id); setQuery(''); }}>{label}</button>)}
        </div>
        <Pick boxed label={zh ? '只看一个角色' : 'One character'} value={words ? '' : (group?.id ?? '')} onChange={(next) => { setTab(next || 'common'); setQuery(''); }}>
          <option value="">{zh ? '按角色' : 'By character'}</option>
          {emotes?.GAME_EMOTE_GROUPS.map((one) => <option key={one.id} value={one.id}>{one.name}</option>)}
        </Pick>
      </div>
      <div className="xsd-picker" aria-busy={!emotes}>
        {ids.map((id) => <EmoteButton key={id} id={id} reacting={reacting} big />)}
        {emotes && !ids.length && <p>{zh ? '没有找到这样的表情。' : 'No emote matches.'}</p>}
      </div>
      <footer className="xsd-picker-foot">
        {error ? <p className="xsw-error" role="alert">{error}</p> : <p>{hint}</p>}
        {mine.length > 1 && <button type="button" className="xs-btn xs-btn--quiet" onClick={reacting.clear}>{zh ? '全部取下' : 'Remove all'}</button>}
        <button type="button" className="xs-btn xs-btn--primary" onClick={onClose}>{zh ? '完成' : 'Done'}</button>
      </footer>
    </Dialog>
  );
}

/** 大家贴的表情。点一下跟着贴，再点一下取下；不登录也能贴。 */
export function Reactions({ item, patch, near }: { item: WorkshopModItem; patch: Patch; near: boolean }) {
  const zh = useZh();
  const reacting = useReacting(item, patch);
  const [open, setOpen] = useState(false);
  const rest = reacting.ids.length - reacting.shown.length;
  return (
    <div className="xsd-reactions">
      {reacting.shown.map((id) => <EmoteButton key={id} id={id} reacting={reacting} near={near} />)}
      <button type="button" className="xs-btn xs-btn--outline" onClick={() => setOpen(true)}>{rest > 0 ? (zh ? `还有 ${rest} 种，我也贴一个` : `${rest} more`) : zh ? '贴表情' : 'React'}</button>
      {reacting.error && !open && <p className="xsw-error" role="alert">{reacting.error}</p>}
      {open && <Picker reacting={reacting} onClose={() => setOpen(false)} />}
    </div>
  );
}
