import { useMemo, useState } from 'react';
import { hasCompleteRoster } from '../../shared/replayEvidence';
import { plainRichGameName } from '../../shared/richGameName';
import { formatPre6Counts, formatPre6Rate, pre6Rate } from '../../pages/player/replay/replayExports';
import {
  recordedTransfers,
  replayEventTargets,
  transferParticipants,
  transferSummaryNotice,
} from '../../pages/player/replay/replayNavigation';
import { economyTotals, opportunityStatus, recordedOpportunities, replayOverview } from '../../pages/player/replay/replayOverview';
import { analyzeReplayTransfers } from '../../pages/player/replay/replayTransfers';
import { formatInt, formatRatio, formatSignedInt } from '../../pages/player/replay/replayShared';
import { Choice } from '../launcher/controls';
import { Mark } from '../launcher/Glyph';
import { EconomyChart } from './Charts';
import { nameInTable, useCast } from './cast';
import { Face, Who } from './Face';
import { focusAround } from './focus';
import { nameOf, withNames } from './names.ts';
import { JumpRow, SortHead, useSort, type Jump, type Report } from './parts';
import { plain } from './stepText';

type LedgerKey = 'slot' | 'totalDamage' | 'netEconomy' | 'totalGold' | 'starSpend' | 'shopTotal' | 'conversionRatio' | 'movePoint' | 'pre6Willingness';

const ECO_KIND_LABELS: Record<string, string> = {
  shop: '卡牌商店',
  chip_shop: '筹码商店',
  kill: '击杀怪物',
  monster_drop: '怪物掉落',
  transfer_out: '转出星币',
  transfer_in: '收到星币',
  star: '升星花费',
  star_bonus: '升星返币',
  chip: '筹码收益',
  skill: '技能/被动',
  reward: '回合奖励',
  tile: '地块奖励',
  stolen: '被偷星币',
};

/** 经济与转账：谁给谁转了钱、每轮赚亏多少、整局的经济表。 */
export function Economy({ report, onJump }: { report: Report; onJump: Jump }) {
  const cast = useCast();
  const [view, setView] = useState<'actual' | 'opportunities' | 'ledger'>('actual');
  const [who, setWho] = useState('all');
  const [round, setRound] = useState('all');
  const sort = useSort<LedgerKey>('slot');

  const complete = hasCompleteRoster(report);
  const overview = useMemo(() => replayOverview(report.meta.modeId, report.players, complete), [report, complete]);
  const targets = useMemo(() => replayEventTargets(report), [report]);
  const transfers = useMemo(() => recordedTransfers(report), [report]);
  const participants = useMemo(() => transferParticipants(report), [report]);
  const summaryNotice = transferSummaryNotice(report.transferSummary, transfers);
  const { roles, reviews, best, incompletePayments } = useMemo(() => analyzeReplayTransfers(report), [report]);
  const opportunities = useMemo(() => recordedOpportunities(report.transferSummary, report.meta.rounds), [report]);
  const totals = useMemo(() => economyTotals(report), [report]);
  const rounds = useMemo(() => Array.from({ length: Math.max(0, report.meta.rounds) }, (_, i) => i + 1), [report.meta.rounds]);

  const shownTransfers = transfers.rows.filter(
    (row) => (who === 'all' || row.fromPid === who || row.toPid === who) && (round === 'all' || String(row.round) === round),
  );
  const shownOpportunities = opportunities.rows.filter((row) => (who === 'all' || row.pid === who) && (round === 'all' || String(row.round) === round));
  const economyEvents = report.economyEvents ?? [];
  const shownLedger = useMemo(
    () => economyEvents.filter((ev) => (who === 'all' || ev.pid === who) && (round === 'all' || String(ev.round) === round)),
    [economyEvents, who, round],
  );
  const hasShopSpend = report.players.some((p) => p.shopSpend != null || p.chipShopSpend != null);
  const hasStolen = report.players.some((p) => p.stolenGold > 0);

  const ledger = useMemo(() => {
    const value = (player: Report['players'][number]) =>
      sort.key === 'pre6Willingness'
        ? pre6Rate(player, report.meta.rounds)
        : sort.key === 'shopTotal'
          ? (player.shopSpend ?? 0) + (player.chipShopSpend ?? 0)
          : player[sort.key];
    return [...report.players].sort((a, b) => {
      const av = value(a);
      const bv = value(b);
      if (av === bv || (av == null && bv == null)) return a.slot - b.slot;
      if (av == null) return 1;
      if (bv == null) return -1;
      return sort.dir === 'asc' ? av - bv : bv - av;
    });
  }, [report.players, report.meta.rounds, sort.key, sort.dir]);

  /** 点每轮净经济里的一格：去看那一整轮。 */
  const toRound = (one: number) => {
    const at = report.steps.findIndex((step) => step.round === one);
    if (at >= 0) onJump(at, focusAround(report.steps, at, false, `第 ${one} 轮`));
  };

  return (
    <div className="xs-replay-view xs-replay-wide xs-replay-economy">
      <section aria-labelledby="xs-replay-transfers">
        <h2 className="xs-h-section" id="xs-replay-transfers">
          {overview.transfers}
        </h2>
        <p className="xs-figure-line">
          共记录 {formatInt(transfers.count)} 笔，合计 {formatInt(transfers.total)} 星币。
        </p>
        <p className="xs-muted xs-small">
          可到店但未去：{opportunities.missed}
          {transfers.omitted > 0 && `；另有 ${transfers.omitted} 条记录无法核实，未计入实际转账`}
          {transfers.duplicates ? `；已合并 ${transfers.duplicates} 条重复记录` : ''}。
        </p>
        {(summaryNotice || opportunities.incomplete) && (
          <p className="xs-muted xs-small">
            {summaryNotice}
            {opportunities.incomplete && '部分到店记录缺失或不一致，机会仅列出可核实的。'}
          </p>
        )}

        <div className="xs-replay-table-wrap">
          <table className="xs-replay-table xs-replay-paid">
            <thead>
              <tr>
                <th>玩家</th>
                <th className="is-num">转出</th>
                <th className="is-num">收到</th>
                <th className="is-num">前 6 轮代付率</th>
                <th>可到店但未去的轮次</th>
                {roles.size > 0 && <th>推测分工</th>}
              </tr>
            </thead>
            <tbody>
              {report.players.map((player) => {
                const role = roles.get(player.id);
                return (
                  <tr key={player.id}>
                    <td role="rowheader">
                      <Who id={player.id} />
                    </td>
                    <td className="is-num">{formatInt(player.transferOut)}</td>
                    <td className="is-num">{formatInt(player.transferIn)}</td>
                    <td className="is-num">
                      <b>{formatPre6Rate(player, report.meta.rounds)}</b>
                      <span className="xs-muted xs-small xs-replay-sub">{formatPre6Counts(player, report.meta.rounds)}</span>
                    </td>
                    <td>{player.missedShopRounds.length > 0 ? player.missedShopRounds.map((r) => `第 ${r} 轮`).join('、') : '无'}</td>
                    {roles.size > 0 && (
                      <td>
                        {role && (
                          <details className="xs-fold xs-replay-role">
                            <summary>{role.label}</summary>
                            <span className="xs-muted xs-small">
                              {role.reason}
                              {role.weights &&
                                `（筹码倾向：攻击 ${role.weights.attack}，卡牌 ${role.weights.card}，辅助 ${role.weights.support}，坦克 ${role.weights.tank}）`}
                            </span>
                          </details>
                        )}
                      </td>
                    )}
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
        <p className="xs-muted xs-small">
          代付率 = 前 6 轮中代付的轮数 ÷ 有机会的轮数。持有星币且按投出的点数可到达商店，即计为一次机会；同一轮可有多人有机会。
          {roles.size > 0 && '分工根据筹码倾向、角色技能和本局表现推测，仅供参考，点击可查看依据。'}
        </p>

        {best?.funding && (
          <div className="xs-replay-funding">
            <span>
              <b>本局升星支援：{nameOf(best.from, report.players)}</b>
              <span className="xs-muted">{plain(withNames(best.funding.detail, report.players))}。</span>
            </span>
            <span className="xs-replay-row">
              {Array.from(best.funding.items, ([transfer, { play, stars, round: starRound }]) => (
                <button
                  key={play.target.position}
                  type="button"
                  className="xs-btn xs-btn--outline xs-btn--sm"
                  title={`${nameOf(play.to, report.players)} 在第 ${starRound} 轮升到 ${stars} 星`}
                  onClick={() =>
                    onJump(
                      play.target.position,
                      focusAround(
                        report.steps,
                        play.target.position,
                        play.target.precision === 'step',
                        `${nameOf(best.from, report.players)} 的升星支援`,
                        `${nameOf(play.to, report.players)} 在第 ${starRound} 轮升到 ${stars} 星`,
                      ),
                    )
                  }
                >
                  回看第 {transfer.round} 轮第 {play.target.position + 1} 步
                </button>
              ))}
            </span>
          </div>
        )}

        <div className="xs-replay-filterbar xs-replay-filters">
          <Choice
            label="查看内容"
            value={view}
            options={[
              ['actual', '实际转账', String(transfers.rows.length)],
              ['opportunities', '转账机会', String(opportunities.rows.length)],
              ...(economyEvents.length > 0 ? [['ledger', '收支明细', String(economyEvents.length)] as ['ledger', string, string]] : []),
            ]}
            onChange={setView}
          />
          <select className="xs-select" aria-label="相关玩家" value={who} onChange={(event) => setWho(event.target.value)}>
            <option value="all">所有人</option>
            {Array.from(participants.keys(), (id) => (
              <option key={id} value={id}>
                {nameInTable(cast(id))}
              </option>
            ))}
          </select>
          <select className="xs-select" aria-label="轮次" value={round} onChange={(event) => setRound(event.target.value)}>
            <option value="all">所有轮次</option>
            {rounds.map((r) => (
              <option key={r} value={String(r)}>
                第 {r} 轮
              </option>
            ))}
          </select>
        </div>
        {view === 'actual' && incompletePayments && <p className="xs-muted xs-small">部分转账记录缺失，或与回放不一致。</p>}
        {view === 'opportunities' && <p className="xs-muted xs-small">共 {opportunities.total}。</p>}
        {view === 'ledger' && <p className="xs-muted xs-small">按时间顺序记录每一笔星币变动与变动后余额，共 {formatInt(shownLedger.length)} 条。</p>}

        {view === 'actual' ? (
          shownTransfers.length === 0 ? (
            <p className="xs-replay-empty xs-muted">当前筛选下没有转账记录。</p>
          ) : (
            <ul className="xs-rows">
              {shownTransfers.map((transfer, index) => {
                const from = cast(transfer.fromPid);
                const to = cast(transfer.toPid);
                const target = targets.get(transfer);
                const review = reviews.get(transfer);
                const featured = best?.funding ? best.funding.items.has(transfer) : best?.event === transfer;
                const [fromName, toName] = [nameInTable(from), nameInTable(to)];
                return (
                  <JumpRow
                    key={`${transfer.index}-${transfer.stepIndex}-${index}`}
                    round={transfer.round}
                    precise={target?.precision === 'step'}
                    title={
                      <>
                        <Face of={from} />
                        {fromName}
                        <Mark name="arrow" />
                        <span className="xs-sr">转给</span>
                        <Face of={to} />
                        {toName}
                      </>
                    }
                    aside={<span className="xs-replay-amount">{transfer.amount} 星币</span>}
                    onJump={
                      target &&
                      (() =>
                        onJump(
                          target.position,
                          focusAround(
                            report.steps,
                            target.position,
                            target.precision === 'step',
                            `${fromName} 向 ${toName} 转账 ${transfer.amount} 星币`,
                            `第 ${transfer.round} 轮，${transfer.source}`,
                          ),
                        ))
                    }
                  >
                    <span className="xs-row-note">
                      第 {transfer.round} 轮，{transfer.source}
                      {featured && `，${best?.funding ? '升星支援的一笔' : '本局最值得看的一笔'}`}
                      {review && (
                        <>
                          。<b>{review.title}</b>：{plain(review.reason)}
                        </>
                      )}
                    </span>
                  </JumpRow>
                );
              })}
            </ul>
          )
        ) : view === 'opportunities' ? (
          shownOpportunities.length === 0 ? (
            <p className="xs-replay-empty xs-muted">当前筛选下没有转账机会。</p>
          ) : (
            <ul className="xs-rows">
              {shownOpportunities.map((opportunity, index) => {
                const target = targets.get(opportunity);
                const one = cast(opportunity.pid);
                const name = nameInTable(one);
                return (
                  <JumpRow
                    key={`${opportunity.round}-${opportunity.pid}-${index}`}
                    round={opportunity.round}
                    precise={target?.precision === 'step'}
                    title={
                      <>
                        <Face of={one} />
                        {name}，{opportunityStatus(opportunity)}
                      </>
                    }
                    onJump={
                      target &&
                      (() =>
                        onJump(
                          target.position,
                          focusAround(
                            report.steps,
                            target.position,
                            target.precision === 'step',
                            `${name} 的转账机会`,
                            `第 ${opportunity.round} 轮，${opportunityStatus(opportunity)}`,
                          ),
                        ))
                    }
                  >
                    <span className="xs-row-note">
                      第 {opportunity.round} 轮，{opportunity.isRemote ? '远程商店' : `投出 ${formatInt(opportunity.roll)} 点`}，持有 {formatInt(opportunity.gold)}{' '}
                      星币；可到达的商店格：
                      {opportunity.reachableShops.length > 0 ? opportunity.reachableShops.join('、') : opportunity.isRemote ? '远程' : '无'}
                    </span>
                  </JumpRow>
                );
              })}
            </ul>
          )
        ) : shownLedger.length === 0 ? (
          <p className="xs-replay-empty xs-muted">当前筛选下没有收支明细。</p>
        ) : (
          <div className="xs-replay-table-wrap xs-replay-ledger-scroll">
            <table className="xs-replay-table">
              <thead>
                <tr>
                  <th>轮次</th>
                  <th>玩家</th>
                  <th>项目</th>
                  <th className="is-num">变动</th>
                  <th className="is-num">余额</th>
                </tr>
              </thead>
              <tbody>
                {shownLedger.map((ev, index) => {
                  const baseLabel = ev.label || ECO_KIND_LABELS[ev.kind] || ev.kind;
                  const extra = ev.cards?.length ? `：${ev.cards.join('、')}` : '';
                  return (
                    <tr key={`${ev.round}-${ev.pid}-${ev.kind}-${index}`}>
                      <td className="xs-muted xs-small">第 {ev.round} 轮</td>
                      <td>
                        <Who id={ev.pid} />
                      </td>
                      <td className="xs-small">
                        {baseLabel}
                        {extra && <b>{extra}</b>}
                      </td>
                      <td className="is-num xs-replay-ledger-delta" data-up={ev.delta > 0 || undefined} data-down={ev.delta < 0 || undefined}>
                        {formatSignedInt(ev.delta)}
                      </td>
                      <td className="is-num xs-muted">{formatInt(ev.gold)}</td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </section>

      <section aria-labelledby="xs-replay-economy">
        <h2 className="xs-h-section xs-replay-gap" id="xs-replay-economy">
          每轮净经济
        </h2>
        <p className="xs-muted xs-small">
          {!complete && '仅统计有记录的成员。'}开局星币 {totals.opening}，正式轮净经济 {totals.net}
          {totals.coverage && `（${totals.coverage}）`}。其中打怪 {totals.monster}，转账收入 {totals.transfer}，筹码 {totals.chip}，其他 {totals.other}，流出{' '}
          {totals.out}。
        </p>
        <EconomyChart report={report} rows={totals.rows} onRound={report.steps.length ? toRound : undefined} />
      </section>

      <section aria-labelledby="xs-replay-ledger">
        <div className="xs-replay-section-head xs-replay-gap">
          <h2 className="xs-h-section" id="xs-replay-ledger">
            {overview.ledger}
          </h2>
          <span className="xs-muted xs-small">点击表头可排序</span>
        </div>
        <div className="xs-replay-table-wrap">
          <table className="xs-replay-table">
            <thead>
              <tr>
                <SortHead id="slot" sort={sort} num={false}>
                  玩家
                </SortHead>
                <SortHead id="totalDamage" sort={sort}>
                  输出伤害 / 有效
                </SortHead>
                <SortHead id="netEconomy" sort={sort}>
                  净经济
                </SortHead>
                <SortHead id="totalGold" sort={sort}>
                  累计星币
                </SortHead>
                <SortHead id="starSpend" sort={sort}>
                  升星花费
                </SortHead>
                {hasShopSpend && (
                  <SortHead id="shopTotal" sort={sort}>
                    商店花费
                  </SortHead>
                )}
                {hasStolen && <th className="is-num">被偷</th>}
                <th className="is-num">转出 / 收到</th>
                <SortHead id="conversionRatio" sort={sort}>
                  转化比
                </SortHead>
                <SortHead id="movePoint" sort={sort}>
                  移动点数
                </SortHead>
                <SortHead id="pre6Willingness" sort={sort}>
                  前 6 轮代付率
                </SortHead>
              </tr>
            </thead>
            <tbody>
              {ledger.map((player) => (
                <tr key={player.id}>
                  <td role="rowheader">
                    <Who id={player.id} />
                    <span className="xs-muted xs-small xs-replay-sub">{plainRichGameName(player.nick)}</span>
                  </td>
                  <td className="is-num">
                    <b>{formatInt(player.totalDamage)}</b> / {formatInt(player.realDamage)}
                  </td>
                  <td className="is-num">
                    <b>{formatSignedInt(player.netEconomy)}</b>
                  </td>
                  <td className="is-num">{formatInt(player.totalGold)}</td>
                  <td className="is-num">{formatInt(player.starSpend)}</td>
                  {hasShopSpend && (
                    <td
                      className="is-num"
                      title={`卡牌商店 ${formatInt(player.shopSpend ?? 0)}，筹码商店 ${formatInt(player.chipShopSpend ?? 0)}`}
                    >
                      {formatInt((player.shopSpend ?? 0) + (player.chipShopSpend ?? 0))}
                    </td>
                  )}
                  {hasStolen && <td className="is-num">{formatInt(player.stolenGold)}</td>}
                  <td className="is-num">
                    {formatInt(player.transferOut)} / {formatInt(player.transferIn)}
                  </td>
                  <td className="is-num">{formatRatio(player.conversionRatio)}</td>
                  <td className="is-num">{formatInt(player.movePoint)}</td>
                  <td className="is-num">{formatPre6Rate(player, report.meta.rounds)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </section>
    </div>
  );
}
