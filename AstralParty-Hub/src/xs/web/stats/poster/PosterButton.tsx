import { useContext, useRef, useState } from 'react';
import { isPlatformAdmin, usePlatformAccount } from '../../../../shared/platformAccountClient';
import { DarkContext, useZh } from '../../shell';
import { tell } from '../../tell';
import { useOnce } from '../../useOnce';
import { counted, type Placed } from '../facts';
import type { Now } from '../Frame';
import { lookAt } from './look';

/** 只有管理员看得到：把现在这张排行存成一张图。rows 是照条件排好的全部角色，和搜索框里写的无关。 */
export function PosterButton({ now: { view: { sort, up }, wire, stats, old, busy }, rows }: { now: Now; rows: readonly Placed[] }) {
  const zh = useZh();
  const dark = useContext(DarkContext);
  const { user } = usePlatformAccount();
  const button = useRef<HTMLButtonElement>(null);
  const [state, setState] = useState<'' | 'busy' | 'failed'>('');
  // 条件刚换、新的还没有读到：手上的数字说的不是上面写的条件，先等一等。
  const wait = old || busy;

  const save = async (at: Element) => {
    const look = lookAt(at);
    const [{ posterOf }, { paintPoster }] = await Promise.all([import('./plan'), import('./paint')]);
    const poster = posterOf({ stats, wire, sort, up, rows, zh });
    const url = URL.createObjectURL(await paintPoster(poster, look, dark));
    const link = document.createElement('a');
    link.href = url;
    link.download = poster.file;
    link.click();
    window.setTimeout(() => URL.revokeObjectURL(url), 10_000);
  };
  const press = useOnce(() => {
    if (wait || state === 'busy' || !button.current) return;
    setState('busy');
    save(button.current).then(() => {
      setState('');
      tell(zh ? `已导出 ${rows.length} 个角色的排行图` : `Exported a ranking of ${counted(rows.length, 'character')}`);
    }, () => setState('failed'));
  });

  if (!isPlatformAdmin(user) || !rows.length) return null;
  return (
    <>
      <button ref={button} type="button" className="xs-btn xs-btn--outline" aria-disabled={wait || state === 'busy' || undefined} aria-busy={state === 'busy' || undefined} {...press}>
        {state === 'busy' ? (zh ? '正在导出…' : 'Exporting…') : zh ? '导出排行图' : 'Export as an image'}
      </button>
      {state === 'failed' && <span className="xsw-error" role="alert">{zh ? '排行图没有生成，请重试。' : 'The image was not made. Try again.'}</span>}
    </>
  );
}
