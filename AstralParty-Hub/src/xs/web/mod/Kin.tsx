import { useMemo } from 'react';
import { Link } from 'react-router-dom';
import { Mark } from '../../launcher/Glyph';
import { useRing } from '../home/useRing';
import { ModFace } from '../mods/Face';
import { EVERYTHING, passes } from '../mods/filters';
import { paintOf, TYPES } from '../mods/types';
import type { WebMod } from '../mods/webMod';
import { useZh } from '../shell';
import { useCame } from './came';

/** 两列、三行。 */
const MOST = 6;

/** 页尾：和它同一类的，就是首页清单里点开那一类看到的。先放用处最接近的，再按下载次数排。 */
export function Kin({ mod }: { mod: WebMod }) {
  const zh = useZh();
  const mods = useRing();
  const { next } = useCame();
  const paint = paintOf(mod.kind);
  const type = TYPES.find((one) => one.id === paint) ?? TYPES[0];
  // 一个模组可以同时算两类：换声音的多半也换皮肤。
  const all = useMemo(() => mods.filter((one) => passes(one.item, { ...EVERYTHING, category: type.category })), [mods, type]);
  const shown = useMemo(() => all
    .filter((one) => one.id !== mod.id)
    .sort((a, b) => Number(b.kind === mod.kind) - Number(a.kind === mod.kind) || b.downloads - a.downloads)
    .slice(0, MOST), [all, mod.id, mod.kind]);
  if (!shown.length) return null;
  return (
    <section className="xsw-wrap xsd-kin" aria-labelledby="xsd-kin">
      <header>
        <h2 id="xsd-kin" className="xs-serif">{zh ? `更多${type.zh}模组` : `More ${type.en.toLowerCase()}`}</h2>
        <Link className="xs-btn xs-btn--quiet" to={`/dashboard?category=${type.category}`}>{zh ? `全部 ${all.length} 个` : `All ${all.length}`}<Mark name="go" /></Link>
      </header>
      <ul>
        {shown.map((one) => (
          <li key={one.id}>
            <Link to={one.to} state={next}>
              <span className="xsd-kin-face" data-type={paintOf(one.kind)} aria-hidden="true"><ModFace mod={one} /></span>
              <strong>{one.head}</strong>
              <span className="xsd-kin-brief">{one.brief || one.author}</span>
            </Link>
          </li>
        ))}
      </ul>
    </section>
  );
}
