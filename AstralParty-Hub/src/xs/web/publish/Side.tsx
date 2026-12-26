import type { ReactNode } from 'react';
import { Mark, ModGlyph } from '../../launcher/Glyph';
import { Cover } from '../mods/Face';
import { headAndSub, tidyName } from '../mods/names';
import { TYPES } from '../mods/types';
import { useZh } from '../shell';
import type { Draft } from './rules';

/** 右边：放到工坊里以后是什么样，边填边变。只是给人看的，读屏软件不念。children 是下面的按钮。 */
export function Side({ draft, by, version, picture, children }: { draft: Draft; by: string; version: string; picture: string; children?: ReactNode }) {
  const zh = useZh();
  const type = TYPES.find(({ id }) => id === draft.type);
  const { head, sub } = headAndSub(tidyName(draft.name.trim()));
  const meta = [by, type && (zh ? type.zh : type.en), version && (zh ? `版本 ${version}` : `Version ${version}`)].filter(Boolean);
  return (
    <div className="xsp-side">
      <div className="xsp-card" aria-hidden="true">
        <div className="xsp-art" data-type={draft.type || undefined}>
          {picture && <Cover key={picture} src={picture} />}
          {head ? <ModGlyph id="" name={head} /> : <Mark name="plus" />}
        </div>
        <p className="xsp-name xs-serif">{head || (zh ? '模组名称' : 'Mod name')}{sub && <small>{sub}</small>}</p>
        <p className="xsp-by">{meta.map((text) => <span key={text}>{text}</span>)}</p>
      </div>
      {children}
    </div>
  );
}
