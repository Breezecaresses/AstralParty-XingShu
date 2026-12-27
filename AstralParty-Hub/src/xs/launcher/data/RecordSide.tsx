import { useMemo, useState } from 'react';
import { characterName, gameCatalog, type PlayedMatch } from '../../../shared/gameLibrary';
import { matchModeName } from '../../../shared/matchRating';
import { matchResult } from '../../../shared/matchResults';
import type { GroupStats, PersonalStats } from '../../../shared/personalStats';
import { counted } from '../counted';
import { resultWords, whenWords } from './matchWords';

/** 少于这么多局分出胜负时，胜率只能当参考。 */
const SMALL_SAMPLE = 5;
const HERO_PREVIEW = 5;

const percent = (value: number | null) => (value == null ? '—' : `${Math.round(value)}%`);

/** 一行一个角色或模式。点一下，左边的清单只留它的对局；再点一下恢复。 */
function Groups({ groups, name, picked, onPick, zh }: { groups: GroupStats[]; name: (id: number) => string; picked: string; onPick: (id: string) => void; zh: boolean }) {
  return (
    <ul className="xs-record-rows">
      {groups.map((group) => {
        const on = picked === String(group.id);
        const few = group.decided < SMALL_SAMPLE;
        const hint = on ? (zh ? '再次点击，显示全部对局' : 'Click again to show every match') : zh ? `只看${name(group.id)}的对局` : `Only show ${name(group.id)}`;
        const caution = few ? (zh ? '。局数较少，胜率仅供参考' : '. Few matches; take the rate as a hint') : '';
        return (
          <li key={group.id}>
            <button type="button" className="xs-record-row" aria-pressed={on} title={hint + caution} onClick={() => onPick(on ? 'all' : String(group.id))}>
              <span className="xs-record-name">{name(group.id)}</span>
              <span className="xs-record-track" aria-hidden="true">
                <span style={{ width: `${group.winRate ?? 0}%` }} />
              </span>
              <span className="xs-record-rate" data-few={few || undefined}>
                {percent(group.winRate)}
              </span>
              <span className="xs-record-count">{zh ? `${group.matches} 局` : group.matches}</span>
            </button>
          </li>
        );
      })}
    </ul>
  );
}

/**
 * 对战记录右边那一栏：胜率、最近走势、常用角色、各个模式。
 * records 从新到旧。角色和模式能点，点了筛左边的清单；最近几局的方块点开就是那一局。
 */
export function RecordSide({
  records,
  stats,
  hero,
  mode,
  onHero,
  onMode,
  onOpen,
  zh,
}: {
  records: readonly PlayedMatch[];
  stats: PersonalStats;
  hero: string;
  mode: string;
  onHero: (id: string) => void;
  onMode: (id: string) => void;
  onOpen: (match: PlayedMatch) => void;
  zh: boolean;
}) {
  const [allHeroes, setAllHeroes] = useState(false);
  // 标题和侧栏共用整份统计。走势需要可点开的原始记录，找够最近几场就停。
  const recent = useMemo(() => {
    const picked: { match: PlayedMatch; result: ReturnType<typeof matchResult> }[] = [];
    for (const match of records) {
      if (picked.length >= stats.recentForm.length) break;
      const result = matchResult(match.rank, match.mapId, gameCatalog.modes);
      if (result.outcome !== 'unknown') picked.push({ match, result });
    }
    return picked.reverse();
  }, [records, stats.recentForm.length]);

  const rate = stats.winRate ?? 0;
  const filled = Math.round((rate / 100) * 12);
  const streak = stats.currentStreak;
  const ranks = Object.entries(stats.pvpRankCounts)
    .map(([rank, count]) => ({ rank: Number(rank), count }))
    .sort((a, b) => a.rank - b.rank);
  const rankTotal = ranks.reduce((sum, entry) => sum + entry.count, 0);
  const heroes = allHeroes ? stats.byHero : stats.byHero.slice(0, HERO_PREVIEW);

  return (
    <aside className="xs-page-side xs-record" aria-labelledby="xs-record-title">
      <section>
        {/* 主页的“我的战绩”算的是全部对局，这里只算已保存的，胜率不一样，名字要分得开。 */}
        <h2 className="xs-h-section" id="xs-record-title">
          {zh ? '已保存对局的战绩' : 'Record in saved matches'}
        </h2>
        <p className="xs-figure-line">
          {stats.winRate == null ? (zh ? '暂无胜率。' : 'No win rate yet.') : zh ? `胜率 ${rate.toFixed(1)}%。` : `${rate.toFixed(1)}% win rate.`}
        </p>
        <div
          className="xs-cells"
          role="img"
          aria-label={zh ? `胜率 ${rate.toFixed(1)}%，十二格中填满 ${filled} 格` : `Win rate ${rate.toFixed(1)}%, ${filled} of 12 cells filled`}
        >
          {Array.from({ length: 12 }, (_, index) => (
            <span key={index} data-on={index < filled} />
          ))}
        </div>
        <p className="xs-record-say">
          {stats.winRate == null
            ? zh ? '目前没有分出胜负的对局。' : 'No match has a decided result yet.'
            : zh ? `分出胜负的 ${stats.decided.toLocaleString()} 局中赢了 ${stats.wins.toLocaleString()} 局。` : `Won ${stats.wins.toLocaleString()} of ${counted(stats.decided, 'decided match', 'decided matches')}.`}
        </p>
        {streak && (
          <dl className="xs-record-now">
            <div>
              <dt>{zh ? '当前' : 'Right now'}</dt>
              <dd>{zh ? `${streak.length} 连${streak.outcome === 'win' ? '胜' : '败'}` : `${streak.length} ${streak.outcome === 'win' ? 'won' : 'lost'}`}</dd>
            </div>
            <div>
              <dt>{zh ? '最长连胜' : 'Best streak'}</dt>
              <dd>{stats.longestWinStreak ? (zh ? `${stats.longestWinStreak} 局` : stats.longestWinStreak) : '—'}</dd>
            </div>
            {stats.averagePvpRank != null && (
              <div>
                <dt>{zh ? 'PVP 平均名次' : 'Avg PvP rank'}</dt>
                <dd>{stats.averagePvpRank.toFixed(2)}</dd>
              </div>
            )}
          </dl>
        )}
        <details className="xs-fold">
          <summary>{zh ? '胜率如何计算' : 'How the win rate is counted'}</summary>
          <p>
            {zh
              ? 'PVE 按是否通关计算胜负，个人 PVP 获得第一名才算胜利。组队竞技、新手、练习和单人对战不计入胜率和平均名次。'
              : 'PvE counts clears; solo PvP counts first place as a win. Team, tutorial, practice and solo modes are left out of the win rate.'}
          </p>
        </details>
      </section>

      {recent.length > 0 && (
        <section>
          <h2 className="xs-h-section">
            {zh ? `最近 ${recent.length} 局` : `Last ${recent.length}`}
            <span>{zh ? '左侧较早，右侧较新' : 'Newest on the right'}</span>
          </h2>
          <ol className="xs-record-recent">
            {recent.map(({ match, result }) => {
              const won = result.outcome === 'win';
              const words = [characterName(match.heroId), resultWords(result, zh), whenWords(match.time, zh)].join(zh ? '，' : ', ');
              return (
                <li key={`${match.time}:${match.heroId}`}>
                  <button type="button" data-win={won || undefined} title={words} aria-label={words} onClick={() => onOpen(match)}>
                    {zh ? (won ? '胜' : '负') : won ? 'W' : 'L'}
                  </button>
                </li>
              );
            })}
          </ol>
        </section>
      )}

      <section>
        <h2 className="xs-h-section">
          {zh ? '常用角色' : 'Characters'}
          <span>{zh ? '点击可筛选对局' : 'Click to filter'}</span>
        </h2>
        <Groups groups={heroes} name={characterName} picked={hero} onPick={onHero} zh={zh} />
        {stats.byHero.length > HERO_PREVIEW && (
          <button type="button" className="xs-link" aria-expanded={allHeroes} onClick={() => setAllHeroes((value) => !value)}>
            {allHeroes ? (zh ? '收起' : 'Show fewer') : zh ? `查看全部 ${stats.byHero.length} 个角色` : `All ${stats.byHero.length} characters`}
          </button>
        )}
      </section>

      <section>
        <h2 className="xs-h-section">{zh ? '各模式' : 'Modes'}</h2>
        <Groups groups={stats.byMode} name={(id) => matchModeName(id, gameCatalog.modes)} picked={mode} onPick={onMode} zh={zh} />
      </section>

      {rankTotal > 0 && (
        <section>
          <h2 className="xs-h-section">{zh ? '个人 PVP 名次分布' : 'PvP ranks'}</h2>
          <ul className="xs-record-rows">
            {ranks.map((entry) => (
              <li key={entry.rank} className="xs-record-row">
                <span className="xs-record-name">{zh ? `第 ${entry.rank} 名` : `Rank ${entry.rank}`}</span>
                <span className="xs-record-track" aria-hidden="true">
                  <span style={{ width: `${(entry.count / rankTotal) * 100}%` }} />
                </span>
                <span className="xs-record-rate">{percent((entry.count / rankTotal) * 100)}</span>
                <span className="xs-record-count">{zh ? `${entry.count} 局` : entry.count}</span>
              </li>
            ))}
          </ul>
        </section>
      )}
    </aside>
  );
}
