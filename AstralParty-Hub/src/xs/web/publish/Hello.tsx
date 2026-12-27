import { useMemo } from 'react';
import { Link } from 'react-router-dom';
import { MAX_WORKSHOP_UPLOAD_BYTES } from '../../../shared/workshopClient';
import { Mark } from '../../launcher/Glyph';
import { PickArea, PickButton } from '../form/parts';
import { sizeOf } from '../mod/when';
import { Clauses } from '../Clauses';
import { useCatalogItems } from '../mods/catalog';
import { ModFace } from '../mods/Face';
import { paintOf } from '../mods/types';
import { toWebMod } from '../mods/webMod';
import { useZh } from '../shell';
import { acceptOf, type Sdk, type Way } from './rules';

/** 最近更新的三个社区模组，一个比一个大，后面空着的那一格留给下一个。 */
function Trail() {
  const zh = useZh();
  const items = useCatalogItems();
  const mods = useMemo(() => {
    const at = ({ updatedAt, submittedAt }: (typeof items)[number]) => Date.parse(updatedAt ?? submittedAt ?? '') || 0;
    return items.filter((item) => !item.isOfficialSeed).sort((a, b) => at(b) - at(a)).slice(0, 3).reverse().map((item) => toWebMod(item, zh));
  }, [items, zh]);
  if (mods.length < 3) return null;
  return (
    <div className="xsp-trail">
      <p>{zh ? '最近更新' : 'Just updated'}</p>
      {mods.map((mod) => (
        <Link key={mod.id} to={mod.to} data-type={paintOf(mod.kind)} title={mod.title} aria-label={mod.title}>
          <span className="xsp-trail-box"><ModFace mod={mod} /></span>
          <span className="xsp-trail-name">{mod.head}</span>
        </Link>
      ))}
    </div>
  );
}

/** 刚打开的样子：一个空着的大格子，把文件放进去。 */
export function Hello({ sdk, wrong, onPick, onWay }: { sdk: Sdk; wrong: string; onPick: (files: File[]) => void; onWay: (way: Way) => void }) {
  const zh = useZh();
  const accept = acceptOf(sdk);
  const most = sizeOf(MAX_WORKSHOP_UPLOAD_BYTES);
  return (
    <section className="xsp-hello">
      <header>
        <h1 id="xsp-title" className="xs-serif" tabIndex={-1}>
          <span>{zh ? '下一格，' : 'The next tile '}</span>
          <span>{zh ? '由你来放。' : 'is yours.'}</span>
        </h1>
        <p className="xsp-lead">
          <Clauses
            text={sdk.on
              ? zh ? '把打包好的插件放进来。管理员审核代码以后，所有玩家都能在工坊里下载。' : 'Put your packed plugin here. Once an admin has reviewed the code, every player can download it.'
              : zh ? '把做好的模组放进来。审核通过以后，所有玩家都能在工坊里下载。' : 'Put your finished mod here. Once it is approved, every player can download it from the Workshop.'}
          />
        </p>
      </header>
      <PickArea className="xsp-hole" accept={accept} trouble={wrong ? 'xsp-wrong' : undefined} onPick={onPick}>
        <Mark name="plus" />
        <strong>
          <span className="xsp-mouse">{zh ? '把文件拖到这里' : 'Drop the file here'}</span>
          <span className="xsp-touch">{zh ? '选择模组文件' : 'Choose the mod file'}</span>
        </strong>
        <small>
          <span className="xsp-mouse">{zh ? '也可以点一下选择。' : 'Or click to choose it.'}</span>
          <span>{sdk.on ? (zh ? `.zip，最大 ${most}` : `.zip, up to ${most}`) : zh ? `.zip、.xspkg 或 .apmm，最大 ${most}` : `.zip, .xspkg or .apmm, up to ${most}`}</span>
        </small>
      </PickArea>
      <div className="xsp-start">
        <div className="xsw-acts">
          <span className="xsp-mouse"><PickButton main accept={accept} onPick={onPick}>{zh ? '选择模组文件' : 'Choose the mod file'}</PickButton></span>
          {!sdk.on && <button type="button" className="xs-btn xs-btn--outline" onClick={() => onWay('later')}>{zh ? '先建页面，以后再传文件' : 'Create the page first'}</button>}
        </div>
        <p className="xsp-fine">
          {zh ? `文件超过 ${most} 时，` : `Larger than ${most}? `}
          <button type="button" className="xs-link xs-inline-link" onClick={() => onWay('link')}>{zh ? '填写下载地址' : 'Enter a download address'}</button>
        </p>
        {wrong && <p id="xsp-wrong" className="xsw-error" role="alert">{wrong}</p>}
      </div>
      <Trail />
    </section>
  );
}
