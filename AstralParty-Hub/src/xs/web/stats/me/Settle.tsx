import { useEffect, useRef } from 'react';
import { Link } from 'react-router-dom';
import { characterName } from '../../../../shared/gameLibrary';
import { formatRatingBreakdown, rateReplayPlayers, ratingTrackName } from '../../../../shared/matchRating';
import { matchOwner } from '../../../../shared/matchResults';
import { assetUrl } from '../../../../shared/runtime';
import type { ReplaySummaryReport } from '../../../../shared/webCloudClient';
import { Mark } from '../../../launcher/Glyph';
import { useLeft } from '../../account/useLeft';
import { Wait } from '../../account/Wait';
import pictures from '../../figures/chips.generated.json' with { type: 'json' };
import { HeroTile } from '../../figures/Hero';
import { Once } from '../../Once';
import { useZh } from '../../shell';
import { tell } from '../../tell';
import { isPlain } from '../../twice';
import { isCalm, useMedia } from '../../useMedia';
import { chipText, SEAT_LINES, say, shade, shortName } from '../facts';
import { columnsOf, nickOf, rankOf, readUid, seated, seatOf, settleSaid, settleTitle, type Miss, type Settled } from './facts';

/** 没有读到这一局的结算：为什么、怎么办。官方删掉了的，重试也没有用。 */
const MISSED: Record<Miss['why'], readonly [string, string]> = {
  gone: ['官方已不再保留这一局的回放，无法查看结算。', 'The game no longer keeps this replay, so its results are gone.'],
  limit: ['查询过于频繁，请稍后再试。', 'Too many requests. Please wait a moment.'],
  busy: ['正在解析其他回放，请稍后重试。', 'Another replay is being read. Try again shortly.'],
  slow: ['这一局解析的时间太长，请稍后重试。', 'Reading this match took too long. Try again shortly.'],
  network: ['没有读到这一局的结算，请检查网络连接，然后重试。', 'The results did not load. Check your connection, then try again.'],
  failed: ['这一局的结算暂时无法读取，请稍后重试。', 'The results cannot be read right now. Try again later.'],
};

/** 一个人按先后拿的筹码。 */
function Chips({ player }: { player: Settled }) {
  const zh = useZh();
  if (!player.relics.length) return <p className="xsme-none">{zh ? '没有拿筹码' : 'No chips'}</p>;
  return (
    <ul className="xsme-chips" aria-label={zh ? '按先后拿的筹码' : 'Chips in the order taken'}>
      {player.relics.map(({ id, name, desc, description }, i) => {
        const picture = (pictures as Record<string, string>)[id];
        return (
          // 同一个筹码可以拿两次。
          // eslint-disable-next-line react/no-array-index-key
          <li key={`${id}:${i}`} title={chipText(desc || description || '') || undefined}>
            {picture && <img src={assetUrl(`catalog/UT_Relic_${picture}.webp`)} alt="" width="248" height="248" loading="lazy" draggable={false} />}
            {name || (zh ? `筹码 #${id}` : `Chip #${id}`)}
          </li>
        );
      })}
    </ul>
  );
}

/** 一个人是谁：小人、名字、名次或者号位、角色。点了看这个人的战绩；正在看的就是这个人的，不能点。放不下的写在提示里。 */
function Who({ player, report, self, tall, onLeave }: { player: Settled; report: ReplaySummaryReport; self: boolean; tall: boolean; onLeave: (at: string) => void }) {
  const zh = useZh();
  const nick = nickOf(player, zh);
  const hero = shortName(characterName(player.heroId));
  const rank = rankOf(report, player);
  const seat = seatOf(player);
  const sat = seat ? (zh ? `${seat} 号位` : `Seat ${seat}`) : '';
  const place = rank ? (zh ? `第 ${rank} 名` : `#${rank}`) : sat;
  const full = [nick, sat, player.level > 0 && (zh ? `${player.level} 级` : `Level ${player.level}`)].filter(Boolean).join(zh ? '，' : ', ');
  const { uid } = typeof player.pid === 'number' && !Number.isSafeInteger(player.pid) ? { uid: '' } : readUid(String(player.pid ?? ''));
  const inside = (
    <>
      <HeroTile id={player.heroId} name={hero} />
      <span>
        <strong>{nick}</strong>
        {tall ? <>{place && <small>{place}</small>}<small>{hero}</small></> : <small>{[place, hero].filter(Boolean).join(zh ? '，' : ', ')}</small>}
      </span>
    </>
  );
  if (self || !uid) return <span className="xsme-who" data-self={self || undefined} title={full}>{inside}{self && <span className="xs-sr">{zh ? '，正在看的就是这位玩家' : ', the player being viewed'}</span>}</span>;
  return (
    <Link className="xsme-who" to={{ search: `?uid=${uid}` }} data-id={`seat:${player.id}`} title={zh ? `${full}。查看这位玩家的战绩` : `${full}. See this player’s record`} onClick={(event) => isPlain(event) && onLeave(`[data-id="seat:${player.id}"]`)}>
      {inside}
      <Mark name="go" />
    </Link>
  );
}

/** 每一项谁占得多，用深浅表示。电脑上一人一行；窄的屏幕上倒过来，一项一行。 */
function Sheet({ report, uid, onLeave }: { report: ReplaySummaryReport; uid: string; onLeave: (at: string) => void }) {
  const zh = useZh();
  const tall = useMedia('(max-width: 1180px)');
  const players = seated(report);
  const own = matchOwner(players, uid);
  const stats = columnsOf(report);
  const ratings = players.length > 1 ? rateReplayPlayers(players) : players.map(() => null);
  const hasRatings = ratings.some((r) => r != null);
  const hasSynergy = players.some((p) => (p.supportSynergy?.points ?? 0) > 0);
  /** 有的模式没有筹码：谁都没有的，整行不画。 */
  const chips = players.some(({ relics }) => relics.length > 0);
  const cell = ({ value, share }: { value: number | null; share: number }, key: string) => (
    <td key={key} data-heat={value === null ? undefined : shade(share, SEAT_LINES)}>{value === null ? '—' : say(value)}</td>
  );
  const ratingCell = (i: number) => {
    const r = ratings[i];
    if (!r) return <td key="rating">—</td>;
    return (
      <td key="rating" data-heat={r.mvp ? '4' : undefined} title={formatRatingBreakdown(r, zh)}>
        {r.score.toFixed(2)}
        <small style={{ display: 'block', fontSize: '11px', opacity: 0.72 }}>
          {r.mvp ? `MVP · ${ratingTrackName(r.track, zh, true)}` : ratingTrackName(r.track, zh, true)}
        </small>
      </td>
    );
  };
  const synergyCell = (player: Settled) => {
    const ss = player.supportSynergy;
    if (!ss || ss.points <= 0) return <td key="synergy">0</td>;
    const tip = ss.items.map((it) => `${it.label} ×${it.count}${it.equivAtk > 0 ? ` (+${it.equivAtk}攻)` : ''}`).join(' · ');
    return (
      <td key="synergy" title={tip || undefined}>
        {ss.points.toFixed(1)}
        {ss.equivAtk > 0 && (
          <small style={{ display: 'block', fontSize: '11px', opacity: 0.72 }}>
            +{Number.isInteger(ss.equivAtk) ? ss.equivAtk : ss.equivAtk.toFixed(1)}{zh ? '攻' : ' ATK'}
          </small>
        )}
      </td>
    );
  };
  const who = (player: Settled) => <Who player={player} report={report} self={player === own} tall={tall} onLeave={onLeave} />;
  const caption = <caption className="xs-sr">{zh ? '这一局每个人的结算' : 'Everyone’s results for this match'}</caption>;
  if (tall) {
    return (
      <>
        <table className="xsme-sheet" data-tall="">
          {caption}
          <thead>
            <tr>
              <td />
              {players.map((player) => <th key={player.id} scope="col">{who(player)}</th>)}
            </tr>
          </thead>
          <tbody>
            {hasRatings && (
              <tr>
                <th scope="row">{zh ? '星枢评分' : 'Rating'}</th>
                {players.map((_, i) => ratingCell(i))}
              </tr>
            )}
            {hasSynergy && (
              <tr>
                <th scope="row">{zh ? '团队增益' : 'Buff Sup'}</th>
                {players.map((player) => synergyCell(player))}
              </tr>
            )}
            {stats.map(({ key, zh: name, en, cells }) => (
              <tr key={key}>
                <th scope="row">{zh ? name : en}</th>
                {cells.map((one, i) => cell(one, players[i].id))}
              </tr>
            ))}
          </tbody>
        </table>
        {chips && (
          <>
            <h4 className="xsme-sub">{zh ? '每个人拿的筹码' : 'Chips they took'}</h4>
            <ul className="xsme-packs">
              {players.map((player) => (
                <li key={player.id}>
                  <strong>{nickOf(player, zh)}<small>{shortName(characterName(player.heroId))}</small></strong>
                  <Chips player={player} />
                </li>
              ))}
            </ul>
          </>
        )}
      </>
    );
  }
  const extraCols = (hasRatings ? 1 : 0) + (hasSynergy ? 1 : 0);
  return (
    <table className="xsme-sheet">
      {caption}
      <thead>
        <tr>
          <th scope="col"><span className="xs-sr">{zh ? '玩家' : 'Player'}</span></th>
          {hasRatings && <th scope="col">{zh ? '星枢评分' : 'Rating'}</th>}
          {hasSynergy && <th scope="col">{zh ? '团队增益' : 'Buff Sup'}</th>}
          {stats.map(({ key, zh: name, en }) => <th key={key} scope="col">{zh ? name : en}</th>)}
        </tr>
      </thead>
      {players.map((player, i) => (
        <tbody key={player.id}>
          <tr>
            <th scope="row">{who(player)}</th>
            {hasRatings && ratingCell(i)}
            {hasSynergy && synergyCell(player)}
            {stats.map(({ key, cells }) => cell(cells[i], key))}
          </tr>
          {chips && (
            <tr>
              <td colSpan={stats.length + extraCols + 1}><Chips player={player} /></td>
            </tr>
          )}
        </tbody>
      ))}
    </table>
  );
}

/** 展开着的那一局：在哪儿打的、谁打得多、各拿了什么筹码。issue 是战绩和结算对不上的地方。 */
export function Settle({ id, isNew, report, miss, issue, career, uid, onAgain, onLeave }: {
  id: string;
  /** 是刚刚点开的，不是打开这一页时就开着的。 */
  isNew: () => boolean;
  report?: ReplaySummaryReport;
  miss: Miss | null;
  issue: string;
  /** 上面的胜率用的是生涯总数，不受这一局影响。 */
  career: boolean;
  /** 看的是谁的战绩。 */
  uid: string;
  onAgain: () => void;
  onLeave: (at: string) => void;
}) {
  const zh = useZh();
  const box = useRef<HTMLElement>(null);
  const wait = useLeft(miss?.until ?? 0);
  // 刚点开的多半在屏幕下面：往上挪到看得见，但上面那十局也要留着，好接着点别的。
  useEffect(() => {
    if (!isNew()) return;
    const [here, road] = [box.current, box.current?.previousElementSibling].map((one) => one?.getBoundingClientRect());
    if (!here || !road) return;
    const by = Math.min(here.bottom + 24 - window.innerHeight, road.top - 20);
    if (by > 0) window.scrollBy({ top: by, behavior: isCalm() ? 'auto' : 'smooth' });
  }, [id, isNew]);
  // 读到了念一声是哪一局。没有读到的，下面那句自己会念。
  const title = report ? settleTitle(report, zh) : '';
  useEffect(() => {
    if (title && isNew()) tell(title);
  }, [id, title, isNew]);
  return (
    <section ref={box} className="xsme-settle" tabIndex={-1} aria-busy={(!report && !miss) || undefined}>
      <header>
        <h3 className="xs-serif">{title || (miss ? (zh ? '没有读到这一局的结算。' : 'No results for this match.') : zh ? '正在读取这一局的结算。' : 'Loading the results.')}</h3>
        {!miss && <p>{report ? settleSaid(report, zh) : zh ? '服务器要解析整局回放，通常需要几秒。' : 'The server reads the whole replay, which usually takes a few seconds.'}</p>}
      </header>
      {issue && (
        <p className="xsw-error">
          {zh ? `${issue}，这一局没有计入${career ? '下面的角色、模式和名次' : '胜率和名次'}。` : `The record and the results disagree, so this match is left out of the ${career ? 'characters, modes and placements below' : 'win rate and placements'}.`}
        </p>
      )}
      {report ? <Sheet report={report} uid={uid} onLeave={onLeave} /> : miss ? (
        <div className="xsme-miss">
          <p className="xsw-error" role="alert">{MISSED[miss.why][zh ? 0 : 1]}</p>
          {miss.why !== 'gone' && (
            <Once
              className="xs-btn xs-btn--outline"
              aria-disabled={wait > 0 || undefined}
              onPick={() => {
                if (wait > 0) return;
                // 按钮马上就没有了，焦点先交给这一块。
                box.current?.focus({ preventScroll: true });
                onAgain();
              }}
            >
              {zh ? '重试' : 'Try again'}<Wait seconds={wait} />
            </Once>
          )}
        </div>
      ) : (
        <div className="xsme-wait" aria-hidden="true">{[0, 1, 2, 3].map((i) => <i key={i} />)}</div>
      )}
      {report && (
        <p className="xst-scale">
          <span>{zh ? '在这一局里占得少' : 'Smaller share of the match'}{[0, 1, 2, 3, 4].map((heat) => <i key={heat} data-heat={heat} aria-hidden="true" />)}{zh ? '占得多' : 'bigger'}</span>
          <span>{zh ? '点名字可以查看这位玩家的战绩' : 'Pick a name to see that player’s record'}</span>
        </p>
      )}
    </section>
  );
}
