import { useContext, useMemo } from 'react';
import { replayChipIcons } from '../../pages/player/replay/replayChipIcons';
import { individualRank } from '../../pages/player/replay/replayExports';
import { bossContribution, bossFinisher, type replayOverview } from '../../pages/player/replay/replayOverview';
import {
  bossDamageValue,
  formatInt,
  formatSignedInt,
} from '../../pages/player/replay/replayShared';
import { formatRatingBreakdown, rateReplayPlayers, ratingTrackName, type MatchRatingDetail } from '../../shared/matchRating';
import { plainRichGameName } from '../../shared/richGameName';
import { CastContext, useCast } from './cast';
import { Stand } from './Face';
import { ChipIcons, usePeek, type Player, type Report } from './parts';
import { sayer } from './say.ts';

interface Column {
  label: string;
  value: (player: Player) => number | null | undefined;
  /** 自定义数值显示（例如评分保留两位小数）。 */
  format?: (value: number) => string;
  /** 单元格下方一行精简小字。 */
  sub?: (player: Player) => string | undefined;
  /** 指着这一格时写出来的明细。 */
  detail?: (player: Player) => string | undefined;
  /** 带正负号显示。 */
  signed?: boolean;
  /** 数字大不代表打得好，不标最高。 */
  neutral?: boolean;
  /** 极值类数字不能跨人相加，全队合计行留短横。 */
  noSum?: boolean;
}

const damageBreakdownText = (player: Player) => {
  const b = player.damageBreakdown;
  if (!b) return undefined;
  const parts = [
    b.combat > 0 && `战斗 ${formatInt(b.combat)}`,
    b.skill > 0 && `技能 ${formatInt(b.skill)}`,
    b.card > 0 && `卡牌 ${formatInt(b.card)}`,
    b.chip > 0 && `筹码 ${formatInt(b.chip)}`,
    b.other > 0 && `其他 ${formatInt(b.other)}`,
  ].filter(Boolean);
  return parts.length ? parts.join('，') : undefined;
};

const killMonstersText = (player: Player) =>
  player.killMonsters?.length
    ? player.killMonsters.slice(0, 6).map((m) => `${m.name} ×${m.count}`).join('，')
    : undefined;

const healText = (player: Player) => {
  const parts = [
    known(player.healGiven) && player.healGiven > 0 && `回血/治疗 ${formatInt(player.healGiven)}`,
    known(player.healReceived) && player.healReceived > 0 && `受疗 ${formatInt(player.healReceived)}`,
  ].filter(Boolean);
  return parts.length ? parts.join('，') : undefined;
};

const maxHitText = (player: Player) => {
  const parts = [
    player.maxHitRound ? `第 ${player.maxHitRound} 轮` : '',
    player.maxHitTarget ? `目标：${player.maxHitTarget}` : '',
  ].filter(Boolean);
  return parts.length ? parts.join('，') : undefined;
};

/** 这一局该比哪几样：对战局看净经济，合作局看转出和收到。没人碰过的任务怪和 Boss 在对战局里不占一列；没人靠筹码打出伤害、或者回放里没有这一项时，也没有那一列。 */
function columnsFor(
  { mode, cooperative }: ReturnType<typeof replayOverview>,
  report: Report,
  words: (text: string) => string,
  ratingMap: Map<string, MatchRatingDetail>,
): Column[] {
  const { players, deathEvents } = report;
  const versus = mode === 'pvp';
  const deathDetail = (player: Player) => {
    const rows = (deathEvents ?? []).filter((d) => d.pid === player.id);
    if (!rows.length) return undefined;
    return rows.map((d) => `第 ${d.round} 轮（${d.isSelf ? '自损' : d.killerName ? words(d.killerName) : '未知'}）`).join('，');
  };
  const maxHitDetail = (player: Player) => {
    const text = maxHitText(player);
    return text ? words(text) : undefined;
  };
  const synergyDetail = (player: Player) => {
    const ss = player.supportSynergy;
    if (!ss || !ss.items.length) return undefined;
    return ss.items
      .map((it) => `${it.label} ×${it.count}${it.equivAtk > 0 ? ` (+${it.equivAtk}攻)` : ''}${it.detail ? `：${it.detail}` : ''}`)
      .join('；');
  };
  const synergySub = (player: Player) => {
    const ss = player.supportSynergy;
    if (!ss || ss.points <= 0) return undefined;
    if (ss.equivAtk > 0) return `等效攻 +${Number.isInteger(ss.equivAtk) ? ss.equivAtk : ss.equivAtk.toFixed(1)}`;
    if (ss.cardsGiven > 0) return `喂牌 ${ss.cardsGiven} 张`;
    if (ss.cureStacks > 0) return `治愈 +${ss.cureStacks} 层`;
    return undefined;
  };
  const hasRatings = ratingMap.size > 0;
  const hasSynergy = cooperative && players.some((p) => (p.supportSynergy?.points ?? 0) > 0);
  return [
    ...(hasRatings
      ? [
          {
            label: '星枢评分',
            value: (player: Player) => ratingMap.get(player.id)?.score ?? null,
            format: (v: number) => v.toFixed(2),
            sub: (player: Player) => {
              const r = ratingMap.get(player.id);
              if (!r) return undefined;
              return r.mvp ? `MVP · ${ratingTrackName(r.track, true, true)}` : ratingTrackName(r.track, true, true);
            },
            detail: (player: Player) => {
              const r = ratingMap.get(player.id);
              return r ? formatRatingBreakdown(r, true) : undefined;
            },
            noSum: true,
          },
        ]
      : []),
    { label: '输出伤害', value: (player) => player.totalDamage, detail: damageBreakdownText },
    { label: '有效伤害', value: (player) => player.realDamage, detail: damageBreakdownText },
    ...(players.some((player) => known(player.chipDamage) && player.chipDamage > 0)
      ? [{ label: '筹码伤害', value: (player: Player) => player.chipDamage, detail: chipDamageList }]
      : []),
    ...(players.some((player) => known(player.pkDamageMax) && player.pkDamageMax > 0)
      ? [{ label: '单次最高', value: (player: Player) => player.pkDamageMax, detail: maxHitDetail, noSum: true }]
      : []),
    ...(versus ? [{ label: '净经济', value: (player: Player) => player.netEconomy, signed: true }] : []),
    ...(!versus || players.some((player) => player.taskMonsterDamage > 0)
      ? [{ label: '任务怪', value: (player: Player) => player.taskMonsterDamage }]
      : []),
    ...(!versus || players.some((player) => player.bossDamage > 0) ? [{ label: 'Boss', value: (player: Player) => bossDamageValue(player.bossDamage) }] : []),
    { label: '击倒', value: (player) => player.killCount, detail: killMonstersText },
    ...(players.some((player) => known(player.totalInjured) && player.totalInjured > 0)
      ? [{ label: '承受伤害', value: (player: Player) => player.totalInjured, neutral: true }]
      : []),
    { label: '倒下', value: (player) => player.totalDie, detail: deathDetail, neutral: true },
    { label: '结算治疗', value: (player) => player.treatmentScore, detail: healText },
    ...(hasSynergy
      ? [
          {
            label: '团队增益',
            value: (player: Player) => player.supportSynergy?.points ?? 0,
            format: (v: number) => (v > 0 ? v.toFixed(1) : '0'),
            sub: synergySub,
            detail: synergyDetail,
          },
        ]
      : []),
    ...(cooperative
      ? [
          { label: '转出星币', value: (player: Player) => player.transferOut },
          { label: '收到星币', value: (player: Player) => player.transferIn },
        ]
      : []),
  ];
}

const known = (value: number | null | undefined): value is number => typeof value === 'number' && Number.isFinite(value);

/** “金色飞星 128，紫色飞星 25”。 */
const chipDamageList = (player: Player) => player.chipDamageDetails?.map((entry) => `${entry.name} ${formatInt(entry.damage)}`).join('，');

/** 身上的筹码，每一枚带上它在这一局里打出的伤害。拿了几枚一样的，写的是合计。 */
function heldChips(player: Player) {
  return replayChipIcons(player.relics).map((chip, index) => {
    const damage = (player.chipDamageDetails ?? []).reduce((total, entry) => (entry.id === player.relics[index].id ? total + entry.damage : total), 0);
    return damage > 0 ? { ...chip, note: `本局共造成 ${formatInt(damage)} 点伤害。` } : chip;
  });
}

/** 这一列最高的是多少。有人缺数字、大家一样多、都没有时不标。 */
function highest(column: Column, players: readonly Player[]) {
  const values = players.map(column.value);
  if (column.neutral || players.length < 2 || !values.every(known)) return undefined;
  const top = Math.max(...values);
  return top > 0 && values.some((value) => value < top) ? top : undefined;
}

function sum(column: Column, players: readonly Player[]) {
  const values = players.map(column.value);
  return values.every(known) ? values.reduce((total, value) => total + value, 0) : undefined;
}

/** 每个人的成绩放在一张表里比：一行一个人，分得出名次时按名次排。合作局最后一行是全队合计。 */
export function Compare({ report, overview, complete }: { report: Report; overview: ReturnType<typeof replayOverview>; complete: boolean }) {
  const peek = usePeek();
  const cast = useCast();
  const everyone = useContext(CastContext);
  const say = useMemo(() => sayer(everyone), [everyone]);
  const { players } = report;
  const ratingMap = useMemo(() => {
    const map = new Map<string, MatchRatingDetail>();
    if (players.length > 1) {
      const rated = rateReplayPlayers(players);
      players.forEach((p, idx) => {
        if (rated[idx]) map.set(p.id, rated[idx]!);
      });
    }
    return map;
  }, [players]);
  const columns = columnsFor(overview, report, say.words, ratingMap).map((column) => ({ ...column, top: complete ? highest(column, players) : undefined }));
  const finisher = bossFinisher(report);
  const rows = players.map((player) => ({ player, one: cast(player.id), rank: individualRank(report, player) }));
  if (rows.every((row) => row.rank != null)) rows.sort((a, b) => a.rank! - b.rank!);
  const marked = columns.some((column) => column.top !== undefined);

  return (
    <>
      <div className="xs-replay-section-head">
        <h2 className="xs-h-section" id="xs-replay-players">
          {overview.heading}
        </h2>
        <span className="xs-muted xs-small">
          {/* 合作局的这一句是几项全队合计，表的最后一行已经有了。 */}
          {!(overview.cooperative && complete) && overview.summary}
          {marked && '粉色是这一列最高的。'}
        </span>
      </div>
      <div className="xs-replay-peek-host" ref={peek.host}>
        <div className="xs-replay-table-wrap">
          <table className="xs-replay-compare">
            <thead>
              <tr>
                <th scope="col">玩家</th>
                {columns.map((column) => (
                  <th scope="col" key={column.label}>
                    {column.label}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {rows.map(({ player, one, rank }) => {
                const chips = heldChips(player);
                const share = bossContribution(player.bossDamage, overview.bossTotal);
                return (
                  <tr key={player.id}>
                    <th scope="row">
                      <span className="xs-replay-compare-who">
                        <Stand of={one} />
                        <span className="xs-replay-compare-name">
                          <span>
                            <b>{one.hero}</b>
                            {rank != null && <strong data-top={rank === 1 || undefined}>第 {rank} 名</strong>}
                          </span>
                          <span className="xs-muted xs-small">
                            {[plainRichGameName(player.nick), player.level != null && `${player.level} 级`, /^P\d$/.test(player.label) && `${player.label.slice(1)} 号位`].filter(Boolean).join('，')}
                          </span>
                          <ChipIcons chips={chips} label={`${one.name} 结算时的筹码，共 ${chips.length} 枚`} peek={peek} />
                        </span>
                      </span>
                    </th>
                    {columns.map((column) => {
                      const value = column.value(player);
                      const top = known(value) && value === column.top;
                      const formatted = known(value)
                        ? column.format
                          ? column.format(value)
                          : column.signed
                            ? formatSignedInt(value)
                            : formatInt(value)
                        : '—';
                      const sub = column.sub?.(player);
                      return (
                        <td key={column.label} data-label={column.label} data-top={top || undefined} title={column.detail?.(player) || undefined}>
                          {formatted}
                          {top && <span className="xs-sr">，最高</span>}
                          {sub && <small>{sub}</small>}
                          {column.label === 'Boss' && share && <small>占全队 {share.label}</small>}
                          {column.label === 'Boss' && player === finisher && <small>打出最后一击</small>}
                        </td>
                      );
                    })}
                  </tr>
                );
              })}
            </tbody>
            {overview.cooperative && complete && (
              <tfoot>
                <tr>
                  <th scope="row">全队合计</th>
                  {columns.map((column) => {
                    const total = column.noSum ? undefined : sum(column, players);
                    return (
                      <td key={column.label} data-label={column.label}>
                        {column.noSum || total == null ? '—' : column.format ? column.format(total) : formatInt(total)}
                      </td>
                    );
                  })}
                </tr>
              </tfoot>
            )}
          </table>
        </div>
        {peek.card}
      </div>
    </>
  );
}
