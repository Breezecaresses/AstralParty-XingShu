import { useMemo, useRef } from 'react';
import { Link } from 'react-router-dom';
import { fetchAdminMods } from '../../../shared/platformAccountClient';
import { sanitizeWorkshopPlatforms } from '../../../shared/workshopClient';
import { Head } from '../account/Head';
import { placesOf } from '../mod/places';
import { ModFace } from '../mods/Face';
import { paintOf, typeOf } from '../mods/types';
import { toWebMod } from '../mods/webMod';
import { useZh } from '../shell';
import { useNoted } from './desk';
import { Cell, Heads, Search, State, Told } from './parts';
import { countOf, installName, versionsOf } from './rules';
import { useRead } from './useRead';

/** 全站模组：官方内置的和投稿的都在，点一行打开它的介绍页。 */
export function Mods({ round }: { round: number }) {
  const zh = useZh();
  const [q, setQ] = useNoted('mods:q', '');
  const read = useRead(`mods|${q}`, () => fetchAdminMods(q), round);
  const mods = useMemo(() => (read.data?.items ?? []).map((item) => toWebMod(item, zh)), [read.data, zh]);
  /** 没有搜索时一共有多少个：搜索以后标题不跟着变。 */
  const all = useRef(0);
  const list = useRef<HTMLUListElement>(null);
  if (!q && !read.old && read.data) all.current = mods.length;
  const line = all.current ? (zh ? `工坊里有 ${countOf(all.current)} 个模组。` : `${countOf(all.current)} mods in the workshop.`) : zh ? '全站模组。' : 'All mods.';
  const said = !mods.length ? (zh ? '没有找到符合条件的模组。' : 'No matching mods.') : q ? (zh ? `找到 ${mods.length} 个。` : `${mods.length} found.`) : zh ? '官方内置的和玩家投稿的都在这里。' : 'Built-in and submitted mods together.';
  return (
    <>
      <Head lines={[line]} />
      <div className="xsl-bar xsg-bar">
        <Told read={read} said={said} next={list} />
        <Search value={q} label={zh ? '搜索全站模组' : 'Search all mods'} placeholder={zh ? '名称、作者或编号' : 'Name, author or ID'} onSearch={setQ} />
      </div>
      {mods.length > 0 && !(read.old && read.trouble) && (
        <div className="xsg-table xsg-mods" data-old={read.old || undefined}>
          <Heads names={zh ? ['模组', '类别', '渠道', '状态', '下载', '表情'] : ['Mod', 'Type', 'Channels', 'Status', 'Downloads', 'Reactions']} />
          <ul ref={list} tabIndex={-1} aria-label={zh ? '模组' : 'Mods'}>
            {mods.map((mod) => {
              const { item } = mod;
              const type = typeOf(item.category);
              const versions = versionsOf(item, zh);
              return (
                <li key={mod.id}>
                  <Link to={mod.to}>
                    <div className="xsg-cell xsg-who">
                      <span className="xsg-face" data-type={paintOf(mod.kind)}><ModFace mod={mod} /></span>
                      <strong>{item.name}</strong>
                      <small>{item.author}</small>
                      <small><code>{item.id}</code></small>
                    </div>
                    <Cell name={zh ? '类别' : 'Type'}><span>{type ? (zh ? type.zh : type.en) : item.categoryLabel}</span><small>{installName(item.installKind, zh)}</small></Cell>
                    <Cell name={zh ? '渠道' : 'Channels'}><span>{placesOf(sanitizeWorkshopPlatforms(item.platforms), zh)}</span>{versions && <small>{versions}</small>}</Cell>
                    <Cell name={zh ? '状态' : 'Status'}><State status={item.status} /></Cell>
                    <Cell name={zh ? '下载' : 'Downloads'}><span>{countOf(item.downloads)}</span></Cell>
                    <Cell name={zh ? '表情' : 'Reactions'}><span>{countOf(item.reactionTotal)}</span></Cell>
                  </Link>
                </li>
              );
            })}
          </ul>
        </div>
      )}
    </>
  );
}
