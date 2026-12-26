import { useMemo, useState } from 'react';
import { hasCompleteRoster, replayMissions } from '../../shared/replayEvidence';
import { buildReplayShare } from '../../pages/player/replay/replayLink';
import { momentBreakdown, momentParticipants, unplacedHit, type ReplayMoment } from '../../pages/player/replay/replayMoments';
import { missionProgress, replayOverview } from '../../pages/player/replay/replayOverview';
import { replayReview, reviewText } from '../../pages/player/replay/replayReview';
import { formatInt, isCooperativeReplay, replayMode } from '../../pages/player/replay/replayShared';
import { Choice } from '../launcher/controls';
import { TREND_METRICS, TrendChart, type TrendMetric } from './Charts';
import { Compare } from './Compare';
import { useCast } from './cast';
import { Face } from './Face';
import { focusAround, momentFocus } from './focus';
import { nameOf, withNames } from './names.ts';
import { CopyLink, JumpRow, type Jump, type Report } from './parts';
import { plain, withoutSeats } from './stepText';

/** 一个名场面说的是谁、发生了什么，写成一两行字。 */
function MomentText({ moment, report }: { moment: ReplayMoment; report: Report }) {
  const { player, funding } = moment;
  const detail = withNames(moment.detail, report.players);
  if (funding && player) {
    return (
      <>
        <b>{nameOf(player, report.players)}</b> {funding.paid}
        {funding.recipients.map(({ player: to, upgrades }) => (
          <span key={to.id}>
            ，<b>{nameOf(to, report.players)}</b>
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
        {plain(detail)}
        {moment.kind === 'turning' && '，任务伤害'}：
        {rows.map(({ player: member, value }, index) => (
          <span key={member.id} className="xs-replay-keep">
            {nameOf(member, report.players)} <b>{plain(value)}</b>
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
        <b>{nameOf(from, report.players)}</b> 为 <b>{nameOf(to, report.players)}</b> {plain(withoutSeats(moment.detail))}
      </>
    );
  }
  const names = momentParticipants(moment, report.players);
  return (
    <>
      {names && <b>{names} </b>}
      {plain(detail)}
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
  const cast = useCast();
  const [metric, setMetric] = useState<TrendMetric>('totalDamage');
  const [cumulative, setCumulative] = useState(false);
  const complete = hasCompleteRoster(report);
  const overview = useMemo(() => replayOverview(report.meta.modeId, report.players, complete), [report, complete]);
  const cooperative = isCooperativeReplay(report.meta.modeId, report.players.length);
  const mode = replayMode(report.meta.modeId, report.players.length);
  const missions = replayMissions(report);
  const observations = useMemo(() => replayReview(report), [report]);
  const hit = !complete || cooperative || moments.some((moment) => moment.kind === 'damage') ? undefined : unplacedHit(report);
  const momentsHeading = !complete ? '已记录成员的名场面' : cooperative ? '团队名场面' : mode === 'pvp' ? '竞技名场面' : '本局名场面';

  /** 点走势里的一格：去看那一整轮。 */
  const toRound = (round: number) => {
    const at = report.steps.findIndex((step) => step.round === round);
    if (at >= 0) onJump(at, focusAround(report.steps, at, false, `第 ${round} 轮`));
  };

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
                  <span className="xs-replay-bar" aria-hidden="true">
                    <span style={{ width: `${percent}%` }} />
                  </span>
                )}
                {report.players.some((player) => mission.damageByPlayer?.[player.id] != null) && (
                  <span className="xs-replay-mission-damage xs-small">
                    {report.players.map((player) => (
                      <span key={player.id} title={cast(player.id).name}>
                        <Face of={cast(player.id)} />
                        <span className="xs-sr">{cast(player.id).name}</span>
                        <b>{formatInt(mission.damageByPlayer?.[player.id])}</b>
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
    <div className="xs-replay-cols xs-replay-view xs-replay-overview">
      <div className="xs-replay-main">
        <section aria-labelledby="xs-replay-players">
          <Compare report={report} overview={overview} complete={complete} />
        </section>

        <section aria-labelledby="xs-replay-moments">
          <h2 className="xs-h-section xs-replay-gap" id="xs-replay-moments">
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
              单次最高伤害为 {nameOf(hit.player, report.players)} 的 {hit.value} 点，结算数据中无法确定发生在哪一轮。
            </p>
          )}
        </section>

        <section aria-labelledby="xs-replay-trend">
          <div className="xs-replay-section-head xs-replay-gap">
            <h2 className="xs-h-section" id="xs-replay-trend">
              逐轮走势
            </h2>
            <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-pressed={cumulative} onClick={() => setCumulative((on) => !on)}>
              逐轮累加
            </button>
          </div>
          <Choice label="查看哪一项" value={metric} options={TREND_METRICS} onChange={setMetric} />
          <TrendChart report={report} metric={metric} cumulative={cumulative} onRound={report.steps.length ? toRound : undefined} />
        </section>
      </div>

      <aside className="xs-replay-aside">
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
                  <b>{plain(withNames(item.heading, report.players))}</b>
                  {item.detail && <span className="xs-muted">{plain(withNames(item.detail, report.players))}</span>}
                </li>
              ))}
            </ul>
          ) : (
            <ul className="xs-replay-points">
              {observations.map((item, index) => (
                <li key={index}>{plain(withNames(reviewText(item), report.players))}</li>
              ))}
            </ul>
          )}
        </section>
        {!cooperative && tasks}
      </aside>
    </div>
  );
}
