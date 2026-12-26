import { memo, useEffect, useRef, useState, type CSSProperties, type MouseEvent, type PointerEvent } from 'react';
import { Link } from 'react-router-dom';
import { characterName, gameCatalog } from '../../../../shared/gameLibrary';
import { matchModeName } from '../../../../shared/matchRating';
import { profileReplayPath, type ProfileMatch } from '../../../../shared/playerProfile';
import { Hero } from '../../figures/Hero';
import { Once } from '../../Once';
import { useZh } from '../../shell';
import { isPlain, oncePerPress } from '../../twice';
import { resultOf, whenOf, type Told } from './facts';

/** 鼠标在方块上停住这么久才换，去右边点“查看回放”时路过的不算。毫秒。 */
const HOVER = 50;
/** 慢慢划的，在一个方块上走了这么久也算。 */
const LINGER = 250;

/** 点一个方块不是去看回放，而是在下面展开这一局的结算。 */
export interface Opening {
  /** 展开着的是哪一局，都收起来的是空的。 */
  id: string;
  /** 空的是收起。 */
  onOpen: (id: string) => void;
}

/** 最近十局：十个方块，粉块站在正看着的那一局，旁边写着是哪一局。有回放的整块能点进去，给了 opening 的点开结算。 */
export const Ten = memo(function Ten({ rows, today, cn, link = profileReplayPath, result: resultOne = resultOf, opening, onLeave }: {
  rows: readonly ProfileMatch[];
  today: number;
  /** 这个渠道有没有回放。 */
  cn: boolean;
  /** 一局的回放在哪个地址。 */
  link?: (id: string | undefined) => string | undefined;
  /** 一局的结果怎么说。 */
  result?: (row: ProfileMatch, zh: boolean) => Told;
  opening?: Opening;
  /** 去看回放之前记一下现在的样子。 */
  onLeave: (id: string) => void;
}) {
  const zh = useZh();
  /** 还没有人动过的时候是 -1，看的是第一局。 */
  const [picked, setPicked] = useState(-1);
  /** 展开着结算的，粉块就停在那一局。 */
  const held = opening?.id ? rows.findIndex(({ replayId }) => replayId === opening.id) : -1;
  const at = held >= 0 ? held : Math.min(Math.max(picked, 0), rows.length - 1);
  const timer = useRef(0);
  /** 手指按下去的时候，看着的已经是这一局：这一下才算进去看。 */
  const again = useRef(false);
  /** 鼠标是什么时候进到现在这个方块的。 */
  const came = useRef(0);
  useEffect(() => () => clearTimeout(timer.current), []);
  const look = (i: number, wait = 0) => {
    clearTimeout(timer.current);
    if (wait) timer.current = window.setTimeout(() => setPicked(i), wait);
    else setPicked(i);
  };

  const told = rows.map((row) => ({ row, name: characterName(row.heroId), result: resultOne(row, zh), when: whenOf(row.time, today, zh), to: cn ? link(row.replayId) : undefined }));
  const one = told[at];
  if (!one) return null;
  return (
    <section className="xsr-ten">
      <h2 className="xs-serif">{rows.length === 10 ? (zh ? '最近十局' : 'Last ten matches') : zh ? `最近 ${rows.length} 局` : `Last ${rows.length} ${rows.length === 1 ? 'match' : 'matches'}`}</h2>
      <ol className="xsr-road" data-moved={picked >= 0 || undefined} data-open={held >= 0 || undefined} style={{ '--n': at, '--x': at % 5, '--y': Math.floor(at / 5) } as CSSProperties}>
        <li className="xsr-piece" aria-hidden="true" />
        {told.map(({ row, name, result, when, to }, i) => {
          const inside = <><Hero id={row.heroId} name={name} /><small>{result.mark}</small></>;
          const does = !to ? '' : opening ? (zh ? '，查看结算' : ', see the results') : zh ? '，查看回放' : ', open the replay';
          const common = {
            'data-won': result.won || undefined,
            'aria-current': i === at || undefined,
            'aria-label': zh ? `${when}，${name}，${result.said}${does}` : `${when}, ${name}, ${result.said}${does}`,
            onPointerEnter: ({ timeStamp }: PointerEvent) => {
              came.current = timeStamp;
            },
            onPointerMove: ({ pointerType, timeStamp }: PointerEvent) => {
              if (pointerType === 'mouse' && i !== at && held < 0) look(i, timeStamp - came.current > LINGER ? 0 : HOVER);
            },
            onPointerLeave: () => clearTimeout(timer.current),
            onPointerDown: ({ pointerType }: PointerEvent) => {
              again.current = pointerType === 'mouse' || i === at;
            },
            onFocus: () => look(i),
          } as const;
          return (
            <li key={`${row.time}:${row.replayId ?? i}`}>
              {to && opening ? (
                <button
                  type="button"
                  {...common}
                  aria-expanded={i === held}
                  data-replay={`ten:${row.replayId}`}
                  onKeyDown={oncePerPress}
                  onClick={({ detail }) => {
                    if (detail > 1) return;
                    look(i);
                    // 手机上第一下是看看这一局，再点一下才展开；已经展开着一局的，直接换过去。
                    if (!detail || again.current || held >= 0) opening.onOpen(i === held ? '' : row.replayId ?? '');
                  }}
                >
                  {inside}
                </button>
              ) : to ? (
                <Link
                  {...common}
                  to={to}
                  state={{ fromProfile: true }}
                  data-replay={`ten:${row.replayId}`}
                  onClick={(event: MouseEvent) => {
                    // 手机上第一下是看看这一局，再点一下才进去。
                    if (event.detail && !again.current) {
                      event.preventDefault();
                      look(i);
                    } else if (isPlain(event)) onLeave(`ten:${row.replayId}`);
                  }}
                >
                  {inside}
                </Link>
              ) : (
                <button
                  type="button"
                  {...common}
                  onClick={() => {
                    look(i);
                    if (held >= 0) opening?.onOpen('');
                  }}
                >
                  {inside}
                </button>
              )}
            </li>
          );
        })}
      </ol>
      <div className="xsr-told">
        <p>{one.when}</p>
        <h3 className="xs-serif">{zh ? `${one.name}，${one.result.short ?? one.result.said}。` : `${one.name}, ${one.result.short ?? one.result.said}.`}</h3>
        <p>{matchModeName(one.row.mapId, gameCatalog.modes)}{one.result.note && (zh ? `，${one.result.note}` : `, ${one.result.note}`)}</p>
        {one.to ? (
          <div className="xsr-told-acts">
            {opening && (
              <Once className="xs-btn xs-btn--outline" aria-expanded={held >= 0} onPick={() => opening.onOpen(held >= 0 ? '' : one.row.replayId ?? '')}>
                {held >= 0 ? (zh ? '收起结算' : 'Hide results') : zh ? '查看结算' : 'Results'}
              </Once>
            )}
            <Link className="xs-btn xs-btn--outline" to={one.to} state={{ fromProfile: true }} onClick={(event) => isPlain(event) && onLeave(`ten:${one.row.replayId}`)}>{zh ? '查看回放' : opening ? 'Replay' : 'Open the replay'}</Link>
          </div>
        ) : <span>{cn ? (zh ? '这一局没有回放' : 'No replay for this one') : zh ? '这个渠道没有回放' : 'No replays on this platform'}</span>}
      </div>
    </section>
  );
});
