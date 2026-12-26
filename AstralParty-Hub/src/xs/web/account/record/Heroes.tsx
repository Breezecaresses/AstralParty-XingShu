import { memo, type CSSProperties } from 'react';
import { characterName } from '../../../../shared/gameLibrary';
import { heroCareerResults, type CareerHero } from '../../../../shared/heroUsage';
import type { ProfilePeriod } from '../../../../shared/playerProfile';
import { HeroTile } from '../../figures/Hero';
import { useZh } from '../../shell';
import { SMALL, useMedia } from '../../useMedia';
import { unitOf } from '../../unit';
import { percent, say } from './facts';

export interface HeroRow {
  id: number;
  matches: number;
  /** 胜率，不知道的空着。 */
  rate?: string;
}

/** 常用角色：有生涯的用生涯的，没有就数这段时间收录的。 */
export function heroRows(career: readonly CareerHero[] | undefined, period: Pick<ProfilePeriod, 'heroes'>): HeroRow[] {
  if (career?.length) {
    return career.map((hero) => {
      const result = heroCareerResults(hero);
      return { id: hero.id, matches: hero.fightCount, rate: result && percent(result.wins, result.matches) };
    });
  }
  return period.heroes.slice(0, 5).map(({ id, matches, wins, decided }) => ({ id, matches, rate: decided ? percent(wins, decided) : undefined }));
}

/** 常用的五个角色，用小方格数出来打了多少局。of 是从哪些对局里数的：生涯、这段时间、公开的那几局。 */
export const Heroes = memo(function Heroes({ rows, of }: { rows: readonly HeroRow[]; of: 'career' | 'period' | 'few' }) {
  const zh = useZh();
  const small = useMedia(SMALL);
  if (!rows.length) return null;
  const unit = unitOf(rows[0].matches, small ? 14 : 26);
  return (
    <section className="xsr-heroes">
      <header>
        <h2 className="xs-serif">{of === 'career' ? (zh ? '常用角色' : 'Most played') : of === 'few' ? (zh ? '这几局常用的角色' : 'Most played lately') : zh ? '这段时间常用的角色' : 'Most played here'}</h2>
        <span className="xsr-legend"><i />{zh ? `一格是 ${unit} 局` : unit === 1 ? 'one match each' : `${unit} matches each`}</span>
      </header>
      <ol>
        {rows.map(({ id, matches, rate }) => {
          const name = characterName(id);
          const full = Math.floor(matches / unit);
          const rest = Math.round((matches / unit - full) * 100);
          return (
            <li key={id}>
              <HeroTile id={id} name={name} className="xsr-tile" />
              <strong>{name}</strong>
              <small><b>{zh ? `${say(matches)} 局` : say(matches)}</b>{rate && (zh ? `胜率 ${rate}` : `${rate} won`)}</small>
              <span className="xsr-count" aria-hidden="true">
                {Array.from({ length: full }, (_, i) => <i key={i} />)}
                {rest > 6 && <i data-part style={{ '--rest': `${rest}%` } as CSSProperties} />}
              </span>
            </li>
          );
        })}
      </ol>
    </section>
  );
});
