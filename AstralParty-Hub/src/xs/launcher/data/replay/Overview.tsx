import { useMemo, useState } from 'react';
import { hasCompleteRoster, replayMissions } from '../../../../shared/replayEvidence';
import { buildReplayShare } from '../../../../pages/player/replay/replayLink';
import { momentBreakdown, momentParticipants, unplacedHit, type ReplayMoment } from '../../../../pages/player/replay/replayMoments';
import { missionProgress, replayOverview } from '../../../../pages/player/replay/replayOverview';
import { replayReview, reviewText } from '../../../../pages/player/replay/replayReview';
import { formatInt, isCooperativeReplay, playerSeatColor, replayActor, replayMode } from '../../../../pages/player/replay/replayShared';
import { Choice } from '../../controls';
import { TREND_METRICS, TrendChart, type TrendMetric } from './Charts';
import { Compare } from './Compare';
import { momentFocus } from './focus';
import { CopyLink, JumpRow, SeatDot, type Jump, type Report } from './parts';
import { plain } from './stepText';

/** 一个名场面说的是谁、发生了什么，写成一两行字。 */
function MomentText({ moment, report }: { moment: ReplayMoment; report: Report }) {
  const { player, funding } = moment;
  if (funding && player) {
    return (
      <>
        <b>{replayActor(player, report.players)}</b> {funding.paid}
        {funding.recipients.map(({ player: to, upgrades }) => (
          <span key={to.id}>
            ，<b>{replayActor(to, report.players)}</b>
            {upgrades.map(({ round, stars }) => ` 第 ${round} 轮升到 ${stars} 星`).join('、')}
          </span>
        ))}
      </>
    );
  }
  const rows = momentBreakdown(moment, report.players);
  if (rows.length) {
    return (
      <>
        {plain(moment.detail)}
        {moment.kind === 'turning' && '，任务伤害'}：
        {rows.map(({ player: member, name, value }, index) => (
          <span key={member.id} className="xs-replay-keep">
            {name} <b>{plain(value)}</b>
            {index < rows.length - 1 && '、'}
          </span>
        ))}
      </>
    );
  }
  if (moment.kind === 'support' && moment.participants?.length === 2) {
    const [from, to] = moment.participants;
    return (
      <>
        <b>{replayActor(from, report.players)}</b> 为 <b>{replayActor(to, report.players)}</b> {plain(moment.detail)}
      </>
    );
  }
  const names = momentParticipants(moment, report.players);
  return (
    <>
      {names && <b>{names} </b>}
      {plain(moment.detail)}
    </>
  );
}

/** 总览：先看四个人的成绩，再看名场面和逐轮走势。 */
export function Overview({
  report,
  moments,
  canShare,
  onJump,
}: {
  report: Report;
  moments: ReplayMoment[];
  canShare: boolean;
  onJump: Jump;
}) {
  const [metric, setMetric] = useState<TrendMetric>('totalDamage');
  const complete = hasCompleteRoster(report);
  const overview = useMemo(() => replayOverview(report.meta.modeId, report.players, complete), [report, complete]);
  const cooperative = isCooperativeReplay(report.meta.modeId, report.players.length);
  const mode = replayMode(report.meta.modeId, report.players.length);
  const missions = replayMissions(report);
  const observations = useMemo(() => replayReview(report), [report]);
  const hit = !complete || cooperative || moments.some((moment) => moment.kind === 'damage') ? undefined : unplacedHit(report);
  const momentsHeading = !complete ? '已记录成员的名场面' : cooperative ? '团队名场面' : mode === 'pvp' ? '竞技名场面' : '本局名场面';

  const tasks = (overview.mode !== 'pvp' || missions.length > 0) && (
    <section aria-labelledby="xs-replay-missions">
      <h2 className="xs-h-section" id="xs-replay-missions">
        {overview.cooperative && complete ? '团队任务' : '地图任务'}
      </h2>
      {missions.length === 0 ? (
        <p className="xs-muted">本局未记录到地图任务。</p>
      ) : (
        <ul className="xs-replay-missions">
          {missions.map((mission, index) => {
            const { status, completed, percent } = missionProgress(mission, report.meta.rounds);
            return (
              <li key={`${mission.id}-${index}`}>
                <span className="xs-replay-mission-head">
                  <b>{mission.title}</b>
                  <span className="xs-replay-mission-count">
                    {completed && percent == null ? '已完成' : `${formatInt(mission.progress)} / ${formatInt(mission.total)}`}
                  </span>
                </span>
                <span className="xs-muted xs-small">{plain(status)}</span>
                {percent != null && (
                  <span className="xs-data-track" aria-hidden="true">
                    <span style={{ width: `${percent}%` }} />
                  </span>
                )}
                {report.players.some((player) => mission.damageByPlayer?.[player.id] != null) && (
                  <span className="xs-replay-mission-damage xs-small">
                    {report.players.map((player) => (
                      <span key={player.id}>
                        <SeatDot color={playerSeatColor(player)} />
                        {player.label} <b>{formatInt(mission.damageByPlayer?.[player.id])}</b>
                      </span>
                    ))}
                  </span>
                )}
              </li>
            );
          })}
        </ul>
      )}
    </section>
  );

  return (
    <div className="xs-page xs-replay-view xs-replay-overview">
      <div className="xs-page-main">
        <section aria-labelledby="xs-replay-players">
          <Compare report={report} overview={overview} complete={complete} />
        </section>

        <section aria-labelledby="xs-replay-moments">
          <h2 className="xs-h-section xs-page-section" id="xs-replay-moments">
            {momentsHeading}
          </h2>
          {moments.length > 0 ? (
            <ul className="xs-rows">
              {moments.map((moment) => {
                const precise = moment.precision === 'step';
                const share = canShare ? buildReplayShare(report, moment.stepIndex, moment.precision === 'round', moment.kind) : null;
                const position = `第 ${moment.round} 轮${precise ? `第 ${moment.stepIndex + 1} 步` : ''}`;
                return (
                  <JumpRow
                    key={moment.kind}
                    round={moment.round}
                    title={moment.title}
                    precise={precise}
                    onJump={() => onJump(moment.stepIndex, momentFocus(report, moment))}
                    aside={
                      share && (
                        <CopyLink quiet url={share.url} context={`${moment.title}，${position}`} label={share.roundOnly ? '复制本轮链接' : '复制链接'} />
                      )
                    }
                  >
                    <span className="xs-row-note">
                      <MomentText moment={moment} report={report} />
                      {`，${moment.series ? `从${position}看起` : position}`}
                    </span>
                  </JumpRow>
                );
              })}
            </ul>
          ) : (
            <p className="xs-muted">本局没有可定位到具体步骤的名场面。</p>
          )}
          {hit && (
            <p className="xs-muted xs-small">
              单次最高伤害为 {replayActor(hit.player, report.players)} 的 {hit.value} 点，结算数据中无法确定发生在哪一轮。
            </p>
          )}
        </section>

        <section aria-labelledby="xs-replay-trend">
          <div className="xs-replay-section-head xs-page-section">
            <h2 className="xs-h-section" id="xs-replay-trend">
              逐轮走势
            </h2>
            <span className="xs-muted xs-small">均为累计值</span>
          </div>
          <Choice label="查看哪一项" value={metric} options={TREND_METRICS} onChange={setMetric} />
          <TrendChart report={report} metric={metric} />
        </section>
      </div>

      <aside className="xs-page-side xs-data-side xs-replay-side">
        {/* 合作局的输赢看任务，放在前面；对战局先看谁领先。 */}
        {cooperative && tasks}
        <section aria-labelledby="xs-replay-review">
          <h2 className="xs-h-section" id="xs-replay-review">
            {overview.analysis}
          </h2>
          {observations.length === 0 ? (
            <p className="xs-muted">本局没有自动整理出的要点。</p>
          ) : overview.cooperative && complete ? (
            <ul className="xs-replay-points">
              {observations.map((item) => (
                <li key={item.kind}>
                  <b>{plain(item.heading)}</b>
                  {item.detail && <span className="xs-muted">{plain(item.detail)}</span>}
                </li>
              ))}
            </ul>
          ) : (
            <ul className="xs-replay-points">
              {observations.map((item, index) => (
                <li key={index}>{plain(reviewText(item))}</li>
              ))}
            </ul>
          )}
        </section>
        {!cooperative && tasks}
      </aside>
    </div>
  );
}
