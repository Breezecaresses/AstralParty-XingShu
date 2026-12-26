import { memo, type CSSProperties } from 'react';
import { Link } from 'react-router-dom';
import { characterName, gameCatalog } from '../../../../shared/gameLibrary';
import { matchModeName } from '../../../../shared/matchRating';
import type { GroupStats, PersonalStats } from '../../../../shared/personalStats';
import { Mark } from '../../../launcher/Glyph';
import { HeroTile } from '../../figures/Hero';
import { useZh } from '../../shell';
import { isPlain } from '../../twice';
import { SEAT_LINES, say, shade, shortName, unitOf } from '../facts';
import { useMost } from '../parts';
import { useFold } from '../useFold';
import { cellsOf, groupSaid, placeSaid, ranksOf } from './facts';

/** 打了多少局、赢了多少局：一格一格地数，深的是赢的，空心的不算输赢。旁边写着数字，图不念。 */
const Cells = memo(function Cells({ group, unit }: { group: GroupStats; unit: number }) {
  return (
    <span className="xsme-cells" aria-hidden="true">
      {/* eslint-disable-next-line react/no-array-index-key */}
      {cellsOf(group, unit).map(({ won, known, all }, i) => <i key={i} data-none={known < all || undefined} style={{ '--win': `${won}%`, '--known': `${known}%`, '--all': `${all}%` } as CSSProperties} />)}
    </span>
  );
});

/** 一格是几局，哪种样子是赢的。groups 是下面列着的，里面有不算输赢的才写。 */
function Key({ unit, groups }: { unit: number; groups: readonly GroupStats[] }) {
  const zh = useZh();
  return (
    <span className="xsme-key">
      {zh ? `一格是 ${say(unit)} 局` : unit === 1 ? 'One match each' : `${say(unit)} matches each`}
      <i data-won="" aria-hidden="true" />{zh ? '赢了' : 'Won'}
      <i aria-hidden="true" />{zh ? '没赢' : 'Not won'}
      {groups.some(({ matches, decided }) => decided < matches) && <><i data-none="" aria-hidden="true" />{zh ? '不算输赢' : 'No result'}</>}
    </span>
  );
}

const Said = ({ group }: { group: GroupStats }) => {
  const zh = useZh();
  const place = placeSaid(group.averagePvpRank, zh);
  return <span className="xsme-said">{groupSaid(group, zh)}{place && <small>{place}</small>}</span>;
};

/** 用了哪些角色、打了哪些模式、个人对战拿过第几名。few 是只有公开的最近几局。 */
export const Cast = memo(function Cast({ stats, few, onLeave }: { stats: PersonalStats; few: boolean; onLeave: (at: string) => void }) {
  const zh = useZh();
  const { byHero, byMode, pvpRankCounts, averagePvpRank } = stats;
  const wide = useMost(30, 18, 12);
  const most = few ? 10 : wide;
  const { list, count, guard, button } = useFold('cast', byHero.length, 6, zh ? `查看全部 ${byHero.length} 个角色` : `Show all ${byHero.length} characters`);
  if (!byHero.length) return null;
  const unit = unitOf(byHero[0].matches, most);
  const mostIn = few ? 10 : 24;
  const modeUnit = unitOf(byMode[0].matches, mostIn);
  const ranks = ranksOf(pvpRankCounts);
  return (
    <div className="xsr-pair" data-few={few || undefined}>
      <section className="xsme-cast" onClickCapture={guard}>
        <header>
          <h2 className="xs-serif">{few ? (zh ? '最近用的角色' : 'Recent characters') : zh ? '用过的角色' : 'Characters'}</h2>
          <Key unit={unit} groups={byHero} />
        </header>
        <ul ref={list} style={{ '--of': most } as CSSProperties}>
          {byHero.slice(0, count).map((group) => {
            const name = shortName(characterName(group.id));
            return (
              <li key={group.id}>
                <Link className="xst-row xsme-hero" to={`/stats?hero=${group.id}`} data-id={`hero:${group.id}`} title={zh ? '查看这个角色的全服数据' : 'See this character’s global stats'} onClick={(event) => isPlain(event) && onLeave(`[data-id="hero:${group.id}"]`)}>
                  <HeroTile id={group.id} name={name} />
                  <strong>{name}</strong>
                  <Cells group={group} unit={unit} />
                  <span className="xst-n">{zh ? `${say(group.matches)} 局` : `${say(group.matches)} played`}</span>
                  <Said group={group} />
                  <Mark name="go" />
                </Link>
              </li>
            );
          })}
        </ul>
        {button}
      </section>
      <div className="xsme-rest">
        <section className="xsme-modes">
          <header>
            <h2 className="xs-serif">{zh ? '模式' : 'Modes'}</h2>
            <Key unit={modeUnit} groups={byMode} />
          </header>
          <ul style={{ '--of': mostIn } as CSSProperties}>
            {byMode.map((group) => (
              <li key={group.id}>
                <strong>{matchModeName(group.id, gameCatalog.modes)}</strong>
                <span className="xst-n">{zh ? `${say(group.matches)} 局` : `${say(group.matches)} played`}</span>
                <Said group={group} />
                <Cells group={group} unit={modeUnit} />
              </li>
            ))}
          </ul>
        </section>
        {ranks.length > 0 && (
          <section>
            <h2 className="xs-serif">{zh ? '个人对战的名次' : 'Solo PvP placements'}</h2>
            <ul className="xst-seats4 xsme-ranks">
              {ranks.map(({ rank, n, share }) => (
                <li key={rank} data-heat={shade(share, SEAT_LINES)}><small>{zh ? `第 ${rank} 名` : `#${rank}`}</small><b>{zh ? `${say(n)} 局` : say(n)}</b></li>
              ))}
            </ul>
            <p>{placeSaid(averagePvpRank, zh)}{zh ? '。' : '.'}</p>
          </section>
        )}
      </div>
    </div>
  );
});
