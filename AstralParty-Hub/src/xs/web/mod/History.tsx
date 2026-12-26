import { Mark } from '../../launcher/Glyph';
import { useZh } from '../shell';
import type { Update } from './packages';
import { Prose } from './ProseView';
import { dayOf } from './when';

/** 更新记录：最新的一条直接看得到，以前的点开看。 */
export function History({ updates }: { updates: readonly Update[] }) {
  const zh = useZh();
  if (!updates.length) return null;
  const [latest, ...rest] = updates;
  const head = (update: Update) => (
    <>
      <strong>{update.version}</strong>
      <span>{update.title}</span>
      <time dateTime={update.date}>{dayOf(update.date, zh)}</time>
    </>
  );
  return (
    <section id="updates" className="xsd-part" aria-labelledby="xsd-updates">
      <h2 id="xsd-updates" className="xs-serif">{zh ? '更新记录' : 'Updates'}</h2>
      <div className="xsd-update">
        <p className="xsd-update-head">{head(latest)}</p>
        {latest.notes && <Prose text={latest.notes} />}
      </div>
      {rest.map((update, i) => (
        <details key={`${update.version}${i}`} className="xsd-update">
          <summary className="xsd-update-head">{head(update)}<Mark name="down" /></summary>
          {update.notes && <Prose text={update.notes} />}
        </details>
      ))}
    </section>
  );
}
