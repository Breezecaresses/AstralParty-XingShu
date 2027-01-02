import { memo, useEffect, useRef, type MouseEvent, type RefObject } from 'react';
import { Link } from 'react-router-dom';
import { characterName, gameCatalog } from '../../../../shared/gameLibrary';
import { matchModeName } from '../../../../shared/matchRating';
import { profileReplayPath, type MatchFilters, type ProfileMatch, type ProfilePeriod } from '../../../../shared/playerProfile';
import { Mark } from '../../../launcher/Glyph';
import { HeroTile } from '../../figures/Hero';
import { MutatorStrip } from '../../figures/Mutator';
import { useHandOver } from '../../focus';
import { Pick } from '../../Pick';
import { useZh } from '../../shell';
import { isPlain, notYet } from '../../twice';
import { dateOf, resultOf, say, whenOf } from './facts';

/** 先列这么多局，点开以后每次再列这么多。 */
const FIRST = 6;
const MORE = 40;
/** 只多出几局的，直接列完，不用再点一下。 */
const FEW = 10;

const Row = memo(function Row({ row, today, cn, onLeave }: { row: ProfileMatch; today: number; cn: boolean; onLeave: (id: string) => void }) {
  const zh = useZh();
  const name = characterName(row.heroId);
  const result = resultOf(row, zh);
  const to = cn ? profileReplayPath(row.replayId) : undefined;
  const mutators = row.mutators && row.mutators.length > 0 ? row.mutators : undefined;
  const inside = (
    <>
      <HeroTile id={row.heroId} name={name} className="xsr-tile" />
      <strong>{name}</strong>
      <span className="xsr-res" data-won={result.won || undefined}>{result.mark}</span>
      <span className="xsr-mode">{matchModeName(row.mapId, gameCatalog.modes)}</span>
      <time dateTime={new Date(row.time).toISOString()}>{whenOf(row.time, today, zh)}</time>
      <span className="xsr-go">{to && <>{zh ? '查看回放' : 'Replay'}<Mark name="go" /></>}</span>
      {mutators && <div className="xsr-mutators"><MutatorStrip ids={mutators} compact /></div>}
    </>
  );
  return (
    <li>
      {to
        ? <Link className="xsr-row" data-has-mutators={mutators ? '' : undefined} to={to} state={{ fromProfile: true }} data-replay={`list:${row.replayId}`} onClick={(event) => isPlain(event) && onLeave(`list:${row.replayId}`)}>{inside}</Link>
        : <div className="xsr-row" data-has-mutators={mutators ? '' : undefined}>{inside}</div>}
    </li>
  );
});

/** 每一局。可以只看一天、一个角色、一种模式，或者只看赢的、输的。 */
export const Matches = memo(function Matches({ period, scope, day, filters, open, page, today, cn, title, onFilters, onAll, onOpen, onLeave }: {
  period: ProfilePeriod;
  /** 挑剩下的。 */
  scope: ProfilePeriod;
  day?: number;
  filters: MatchFilters;
  open: boolean;
  /** 点开以后又列了几次。 */
  page: number;
  today: number;
  cn: boolean;
  title: RefObject<HTMLHeadingElement | null>;
  onFilters: (next: MatchFilters) => void;
  onAll: () => void;
  onOpen: (open: boolean, page: number) => void;
  onLeave: (id: string) => void;
}) {
  const zh = useZh();
  const hand = useHandOver();
  const more = useRef<HTMLButtonElement>(null);
  const fold = useRef<HTMLButtonElement>(null);
  const box = useRef<HTMLOListElement>(null);
  /** 清单是什么时候变长、变短的。双击的第二下正好落在新出来的那一局上，会直接点进回放。 */
  const moved = useRef(-Infinity);
  /** 用键盘点开的：从第几局起是新列出来的。 */
  const jump = useRef(-1);
  const { matches } = scope;
  const total = matches.length;
  const whole = day !== undefined || total <= FEW;
  const count = whole ? total : open ? FIRST + (page + 1) * MORE : FIRST;
  const left = Math.max(0, total - count);
  // 用键盘点开的，焦点到新列出来的第一局，不然要从按钮往回走。排在 hand 后面，以这里为准。
  useEffect(() => {
    if (jump.current < 0) return;
    const fresh = Array.from(box.current?.children ?? []).slice(jump.current);
    jump.current = -1;
    fresh.map((row) => row.querySelector('a')).find(Boolean)?.focus();
  }, [count]);
  const narrow = Boolean(filters.hero || filters.mode || filters.outcome);
  const head = day !== undefined
    ? zh ? `${dateOf(day, today, true)}的 ${total} 局` : `${dateOf(day, today, false)}: ${total} ${total === 1 ? 'match' : 'matches'}`
    : narrow ? (zh ? `找到 ${say(total)} 局` : `${say(total)} found`) : zh ? '每一局' : 'Every match';
  const set = (part: MatchFilters) => onFilters({ ...filters, ...part });
  return (
    <section className="xsr-list" onClickCapture={(event) => notYet(event, moved.current)}>
      <header>
        <h2 ref={title} tabIndex={-1} className="xs-serif">{head}</h2>
        {(day !== undefined || narrow) && (
          <button type="button" className="xs-btn xs-btn--quiet" onClick={({ timeStamp }) => { moved.current = timeStamp; onAll(); hand(() => title.current); }}>
            {zh ? '查看全部对局' : 'Show every match'}
          </button>
        )}
        <div className="xsr-picks">
          <Pick boxed label={zh ? '角色' : 'Character'} value={filters.hero ?? ''} onChange={(hero) => set({ hero })}>
            <option value="">{zh ? '全部角色' : 'Any character'}</option>
            {period.heroes.map(({ id }) => <option key={id} value={id}>{characterName(id)}</option>)}
          </Pick>
          <Pick boxed label={zh ? '模式' : 'Mode'} value={filters.mode ?? ''} onChange={(mode) => set({ mode })}>
            <option value="">{zh ? '全部模式' : 'Any mode'}</option>
            {period.stats.byMode.map(({ id }) => <option key={id} value={id}>{matchModeName(id, gameCatalog.modes)}</option>)}
          </Pick>
          <Pick boxed label={zh ? '输赢' : 'Result'} value={filters.outcome ?? ''} onChange={(outcome) => set({ outcome })}>
            <option value="">{zh ? '全部结果' : 'Any result'}</option>
            <option value="win">{zh ? '只看赢的' : 'Won'}</option>
            <option value="loss">{zh ? '只看输的' : 'Lost'}</option>
            <option value="unknown">{zh ? '只看不算输赢的' : 'No result'}</option>
          </Pick>
        </div>
      </header>
      {total ? (
        <ol ref={box} className="xsr-rows">
          {matches.slice(0, count).map((row, i) => <Row key={`${row.time}:${row.replayId ?? i}`} row={row} today={today} cn={cn} onLeave={onLeave} />)}
        </ol>
      ) : <p className="xsr-none">{zh ? '没有符合条件的对局。' : 'No matches fit.'}</p>}
      {!whole && (
        <div className="xsw-acts xsr-more">
          {left > 0 && (
            <button
              ref={more}
              type="button"
              className="xs-btn xs-btn--outline"
              onClick={({ detail, timeStamp }: MouseEvent) => {
                moved.current = timeStamp;
                if (!detail) jump.current = count;
                onOpen(true, open ? page + 1 : 0);
                // 全部列出来以后，这个按钮就没有了。
                hand(() => more.current ?? fold.current);
              }}
            >
              {open ? (zh ? `再列出 ${Math.min(MORE, left)} 局` : `Show ${Math.min(MORE, left)} more`) : zh ? `查看全部 ${say(total)} 局` : `Show all ${say(total)}`}
            </button>
          )}
          {open && (
            <button
              ref={fold}
              type="button"
              className="xs-btn xs-btn--quiet"
              onClick={({ timeStamp }) => {
                moved.current = timeStamp;
                onOpen(false, 0);
                title.current?.scrollIntoView({ block: 'nearest' });
                hand(() => more.current);
              }}
            >
              {zh ? '收起' : 'Show fewer'}
            </button>
          )}
          {open && left > 0 && <span>{zh ? `已列出 ${say(count)} 局，一共 ${say(total)} 局` : `${say(count)} of ${say(total)} shown`}</span>}
        </div>
      )}
      <p className="xs-sr" role="status">{day !== undefined || narrow ? head : ''}</p>
    </section>
  );
});
