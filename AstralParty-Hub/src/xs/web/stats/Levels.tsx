import { Fragment, memo, useMemo, useState, type RefObject } from 'react';
import { Link } from 'react-router-dom';
import { Clauses } from '../Clauses';
import { usePointed } from '../mods/Rows';
import { useZh } from '../shell';
import { City } from './City';
import { levelName, levelSaid, levelsTitle, levelRows, lostOf, matchesOf, mean, notesOf, pct, say, shares } from './facts';
import { Frame, type Now } from './Frame';
import { Months } from './Months';
import { LevelTile } from './parts';
import type { LevelRow } from './types';
import { useWent } from './went';

/** 一百格是每 100 局，每种难度占几格。正说着的那一种亮着，其余的暗下去。 */
const Hundred = memo(function Hundred({ rows, matches, on }: { rows: readonly LevelRow[]; matches: number; on?: LevelRow['key'] }) {
  const cells = useMemo(() => {
    const known = rows.reduce((sum, row) => sum + row.matches, 0);
    // 从最容易的铺起：最上面几排是最难的。
    const parts = [...rows].reverse();
    const counts = shares([...parts.map((row) => row.matches), Math.max(0, matches - known)]);
    return counts.flatMap((n, i) => Array.from({ length: n }, () => parts[i]?.key)).reverse();
  }, [rows, matches]);
  return (
    <div className="xsl-art xst-hundred" aria-hidden="true">
      {(cells.length ? cells : Array.from({ length: 100 }, () => undefined)).map((key, i) => <i key={i} data-level={key} data-on={(key && key === on) || undefined} />)}
    </div>
  );
});

const Row = memo(function Row({ row, on, to }: { row: LevelRow; on: boolean; to: string }) {
  const zh = useZh();
  const name = levelName(row.key, zh);
  const common = { className: 'xst-row xst-level', 'data-id': row.key, 'data-on': on || undefined };
  if (!row.matches) {
    return <li><div {...common}><LevelTile level={row.key} /><strong>{name}</strong><span className="xst-soon">{zh ? '尚未收录对局' : 'No matches yet'}</span></div></li>;
  }
  const one = (value: number | null, told: (n: number) => string) => (value === null ? '—' : told(value));
  const label = zh
    ? `${name}，${say(row.matches)} 局，胜率 ${one(row.winRate, pct)}，平均 ${one(row.avgTurns, mean)} 轮，平均伤害 ${one(row.avgDamage, mean)}，中途离开 ${one(row.giveUpRate, pct)}。查看这个难度的角色`
    : `${name}, ${matchesOf(row.matches)}, win rate ${one(row.winRate, pct)}, ${one(row.avgTurns, mean)} rounds, damage ${one(row.avgDamage, mean)}, left early ${one(row.giveUpRate, pct)}. See its characters`;
  return (
    <li>
      <Link {...common} to={{ search: to }} aria-label={label}>
        <LevelTile level={row.key} />
        <strong>{name}</strong>
        <span className="xst-n xst-main">{say(row.matches)}</span>
        <span className="xst-n">{one(row.winRate, pct)}</span>
        <span className="xst-n xst-wide-only">{one(row.avgTurns, mean)}</span>
        <span className="xst-n xst-wide-only">{one(row.avgDamage, mean)}</span>
        <span className="xst-n">{one(row.giveUpRate, pct)}</span>
      </Link>
    </li>
  );
});

/** 五种难度各打了多少。下面是每天打了多少，和每个月。 */
export function Levels({ now, box }: { now: Now; box: RefObject<HTMLElement | null> }) {
  const zh = useZh();
  const { wire, stats, at } = now;
  const { overview, dailyTrend, availableMonths } = stats;
  const { back, leave } = useWent();
  const { at: pointed, hear } = usePointed(box, back);
  /** 鼠标还在表上：下面的楼也只亮正指着的那一种。 */
  const [over, setOver] = useState(false);
  const { uniqueMatches: matches, difficultySummary, modeBreakdown } = overview;
  const rows = useMemo(() => levelRows(difficultySummary), [difficultySummary]);
  const top = rows.length ? rows.reduce((a, b) => (b.matches > a.matches ? b : a)) : undefined;
  const on = rows.find(({ key }) => key === pointed) ?? top;
  const sum = rows.reduce((all, row) => all + row.matches, 0);
  // 表上没有的：玩家对战不分难度，限时玩法也不分，还有很早的合作局没有记录难度。
  const fights = Math.min(modeBreakdown.pvp, matches - sum);
  const lost = Math.min(lostOf(difficultySummary), matches - sum - fights);
  const others = matches - sum - fights - lost;
  const left = [
    fights > 0 && { key: 'fights', to: at({ tab: 'heroes', mode: 'pvp' }), text: zh ? `玩家对战 ${say(fights)} 局` : `${say(fights)} player vs player` },
    lost > 0 && { key: 'lost', to: at({ tab: 'heroes', mode: 'coop', level: 'unknown' }), text: zh ? `没有记录难度的 ${say(lost)} 局` : `${say(lost)} with no difficulty recorded` },
    others > 0 && { key: 'others', to: at({ tab: 'heroes', mode: 'other' }), text: zh ? `其他模式 ${say(others)} 局` : `${say(others)} in other modes` },
  ].filter((one) => one !== false);
  // 点了去看那些对局里的角色。其他玩法没有单独的筛选，只写个数。
  const leftSaid = left.map(({ key, to, text }, i) => (
    <Fragment key={key}>{i > 0 && (zh ? '，' : ', ')}{to ? <Link to={{ search: to }}>{text}</Link> : text}</Fragment>
  ));
  const said = on && (
    <>
      <Hundred rows={rows} matches={matches} on={on.key} />
      <h3 className="xs-serif">{levelName(on.key, zh)}</h3>
      <p><Clauses text={levelSaid(on, matches, zh)} /></p>
    </>
  );

  return (
    <Frame
      now={now}
      hold={[1500, 1700]}
      lines={levelsTitle(rows, matches, lost, zh)}
      notes={notesOf('overview', stats, wire, zh)}
      top={said}
      side={said || <Hundred rows={rows} matches={matches} />}
      below={matches > 0 && (
        <>
          <City days={dailyTrend} wire={wire} mixed={modeBreakdown.pvp > 0} over={over && on ? on.key : undefined} />
          {/* 每个月的不照时间筛，这段时间里没有玩家对战，别的月份里可能有。 */}
          <Months months={availableMonths} mixed={!wire.arenaId || modeBreakdown.pvp > 0} chosen={wire.month} at={at} />
        </>
      )}
    >
      {rows.length > 0 && (
        <div
          className="xst-list"
          {...hear}
          onPointerEnter={({ pointerType }) => setOver(pointerType !== 'touch')}
          onPointerLeave={() => {
            hear.onPointerLeave();
            setOver(false);
          }}
          onClickCapture={leave}
        >
          <div className="xst-row xst-level xst-head" aria-hidden="true">
            <span className="xst-name">{zh ? '难度' : 'Difficulty'}</span>
            <span className="xst-n">{zh ? '局数' : 'Matches'}</span>
            <span className="xst-n">{zh ? '胜率' : 'Won'}</span>
            <span className="xst-n xst-wide-only">{zh ? '平均轮数' : 'Rounds'}</span>
            <span className="xst-n xst-wide-only">{zh ? '平均伤害' : 'Damage'}</span>
            <span className="xst-n">{zh ? '中途离开' : 'Left early'}</span>
          </div>
          <ul>{rows.map((row) => (
            <Row
              key={row.key}
              row={row}
              on={row === on}
              to={row.key === 'extreme' ? at({ tab: 'extreme', map: wire.arenaId || 82012 }) : at({ tab: 'heroes', level: row.key })}
            />
          ))}</ul>
        </div>
      )}
      {/* 一行都没有、又只有一种原因的，标题已经说了。 */}
      {left.length > (rows.length ? 0 : 1) && <p className="xst-none">{rows.length ? (zh ? '还有' : 'Not listed above: ') : zh ? '其中' : ''}{leftSaid}{zh ? (rows.length ? '，没有列在上面。' : '。') : '.'}</p>}
    </Frame>
  );
}
