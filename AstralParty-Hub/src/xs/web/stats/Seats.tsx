import { memo, useMemo, type RefObject } from 'react';
import { Link } from 'react-router-dom';
import { Clauses } from '../Clauses';
import { HeroTile } from '../figures/Hero';
import { usePointed } from '../mods/Rows';
import { Once } from '../Once';
import { useZh } from '../shell';
import type { Slot, View } from './address';
import { bySeat, counted, isFight, notesOf, pct, rateWord, say, SEAT_LINES, seatName, seatPercents, seatSaid, seatsOf, seatsTitle, shade, shortName } from './facts';
import { Frame, type Now } from './Frame';
import type { Hero } from './types';
import { useWent } from './went';

const FOUR = ['0', '1', '2', '3'] as const;

const Row = memo(function Row({ hero, seat, to }: { hero: Hero; seat: number; to: string }) {
  const zh = useZh();
  const seats = seatsOf(hero);
  const percents = seatPercents(seats);
  const { picks, winRate } = seats[seat];
  return (
    <li>
      <Link
        className="xst-row xst-seat"
        to={{ search: to }}
        data-id={hero.heroId}
        aria-label={zh
          ? `${hero.name}，${seats.map(({ slot }, i) => `${slot + 1} 号位 ${percents[i]}%`).join('，')}，${seat + 1} 号位出场 ${say(picks)} 次`
          : `${hero.name}, ${seats.map(({ slot }, i) => `seat ${slot + 1} ${percents[i]}%`).join(', ')}, ${counted(picks, 'pick')} in seat ${seat + 1}`}
      >
        <HeroTile id={hero.heroId} name={hero.name} />
        <strong>{shortName(hero.name)}</strong>
        {seats.map(({ slot, share }, i) => <span key={slot} className="xst-cell" data-heat={shade(share, SEAT_LINES)} data-mine={slot === seat || undefined}><b>{percents[i]}%</b></span>)}
        <span className="xst-n xst-wide-only">{say(picks)}</span>
        <span className="xst-n xst-wide-only">{winRate === null ? '—' : pct(winRate)}</span>
      </Link>
    </li>
  );
});

/** 谁常坐哪个位子。右边的四格就是四个位子，点哪个就照哪个排。 */
export function Seats({ now, box }: { now: Now; box: RefObject<HTMLElement | null> }) {
  const zh = useZh();
  const { view, wire, stats, go, at } = now;
  const { overview, heroes } = stats;
  const { back, leave } = useWent();
  usePointed(box, back);
  const seat = Math.max(0, FOUR.indexOf(view.slot as '0'));
  const fight = isFight(wire, overview);
  const rows = useMemo(() => bySeat(heroes, seat), [heroes, seat]);
  const pick = (slot: Slot) => go({ slot: slot === '0' ? 'all' : slot });
  const hero = (id: number): Partial<View> => ({ tab: 'heroes', hero: id });

  return (
    <Frame
      now={now}
      hold={[2450, 2450]}
      lines={seatsTitle(seat, rows[0], zh)}
      notes={notesOf('slots', stats, wire, zh)}
      beside={{ onClickCapture: leave }}
      side={(
        <>
          <div className="xsl-art xst-table" aria-hidden="true">
            {FOUR.map((slot, i) => <button key={slot} type="button" className="xs-serif" tabIndex={-1} data-on={i === seat || undefined} onClick={() => pick(slot)}>{i + 1}</button>)}
          </div>
          <h3 className="xs-serif">{seatName(FOUR[seat], zh)}</h3>
          <p><Clauses text={seatSaid(seat, overview.slotTotals, fight, zh)} /></p>
          {rows.length > 0 && (
            <>
              <h4>{zh ? '坐得最多的' : 'Here most often'}</h4>
              <ul className="xst-faces">
                {rows.slice(0, 4).map(({ heroId, name }) => <li key={heroId} data-id={heroId}><Link to={{ search: at(hero(heroId)) }}><HeroTile id={heroId} name={name} /><span>{shortName(name)}</span></Link></li>)}
              </ul>
            </>
          )}
        </>
      )}
    >
      {rows.length > 0 && (
        <div className="xst-list" onClickCapture={leave}>
          <div className="xst-row xst-seat xst-head">
            <span className="xst-name">{zh ? '角色' : 'Character'}</span>
            <div className="xst-pickseat" role="group" aria-label={zh ? '按哪个号位排序' : 'Sort by seat'}>
              {FOUR.map((slot, i) => <Once key={slot} aria-pressed={i === seat} onPick={() => pick(slot)}>{seatName(slot, zh)}</Once>)}
            </div>
            <span className="xst-n xst-wide-only">{zh ? `${seat + 1} 号位出场` : `Picks in ${seat + 1}`}</span>
            <span className="xst-n xst-wide-only">{fight ? (zh ? '第一名' : 'First') : rateWord(false, zh)}</span>
          </div>
          <ol>{rows.map((one) => <Row key={one.heroId} hero={one} seat={seat} to={at(hero(one.heroId))} />)}</ol>
        </div>
      )}
    </Frame>
  );
}
