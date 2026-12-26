import { useContext, useMemo, useState } from 'react';
import { replayMissions } from '../../shared/replayEvidence';
import { plainRichGameName } from '../../shared/richGameName';
import { chipPoolLabel, chosenChip, heldChipNames, replayChipIcons } from '../../pages/player/replay/replayChipIcons';
import {
  buildStandaloneHtmlReport,
  formatPre6Rate,
  individualRank,
  posterPages,
  pre6Rate,
  renderChipPoster,
  reportObservations,
  rerollSummary,
  rerollText,
} from '../../pages/player/replay/replayExports';
import { replayEventTargets } from '../../pages/player/replay/replayNavigation';
import { bossFinisher, formatBossDamage, missionProgress } from '../../pages/player/replay/replayOverview';
import {
  bossDamageValue,
  formatDuration,
  formatInt,
  formatSignedInt,
  isCooperativeReplay,
  replayOutcome,
  replayReportPerspective,
  replayRoundLabel,
  reportBossTotal,
} from '../../pages/player/replay/replayShared';
import { Choice, Swap } from '../launcher/controls';
import { Mark } from '../launcher/Glyph';
import { CastContext, useCast } from './cast';
import { Face, Who } from './Face';
import { focusAround } from './focus';
import { ChipIcons, SortHead, replayTitle, usePeek, useSort, type Jump, type Report } from './parts';
import { sayer } from './say.ts';
import { plain } from './stepText';

function fileToken(raw: string): string {
  const cleaned = String(raw || '')
    .replace(/[\\/:*?"<>|\x00-\x1f]+/g, '_')
    .replace(/^\.+|\.+$/g, '')
    .trim();
  return (cleaned || 'replay').slice(0, 80);
}

function download(filename: string, content: BlobPart, mime: string) {
  const url = URL.createObjectURL(new Blob([content], { type: mime }));
  const link = document.createElement('a');
  link.href = url;
  link.download = filename;
  document.body.appendChild(link);
  link.click();
  document.body.removeChild(link);
  window.setTimeout(() => URL.revokeObjectURL(url), 30_000);
}

/** 把整局的筹码选择存成一张长图。记录多的时候分几页。 */
function usePoster(report: Report) {
  const pages = useMemo(() => posterPages(report), [report]);
  const [page, setPage] = useState(1);
  const [busy, setBusy] = useState(false);
  const [failed, setFailed] = useState(false);
  async function save() {
    if (busy) return;
    setBusy(true);
    setFailed(false);
    try {
      const image = await renderChipPoster(report, page);
      const suffix = pages.length > 1 ? `-${page}-of-${pages.length}` : '';
      download(`xingshu-chips-${fileToken(report.replayId)}${suffix}.png`, image, 'image/png');
    } catch {
      setFailed(true);
    } finally {
      setBusy(false);
    }
  }
  return { pages, page, setPage, busy, failed, save };
}

function PosterPagePicker({ poster }: { poster: ReturnType<typeof usePoster> }) {
  if (poster.pages.length <= 1) return null;
  return (
    <select className="xs-select" aria-label="保存哪一页" value={poster.page} disabled={poster.busy} onChange={(event) => poster.setPage(Number(event.target.value))}>
      {poster.pages.map((part, index) => (
        <option key={index} value={index + 1}>
          第 {index + 1} / {poster.pages.length} 页（{part.end > part.start ? `第 ${part.start + 1} 到 ${part.end} 次选择` : '玩家战绩'}）
        </option>
      ))}
    </select>
  );
}

/** 筹码：每一次选筹码时摆出来的是哪几枚、选了哪枚、刷新了几次。按轮次分段，同一轮的几个人并排。 */
export function ChipsView({ report, onJump }: { report: Report; onJump: Jump }) {
  const cast = useCast();
  const [who, setWho] = useState('all');
  const targets = useMemo(() => replayEventTargets(report), [report]);
  const events = useMemo(() => (who === 'all' ? report.chipEvents : report.chipEvents.filter((event) => event.pid === who)), [report.chipEvents, who]);
  const rounds = useMemo(() => {
    const groups = new Map<number, Report['chipEvents']>();
    for (const event of events) groups.set(event.round, [...(groups.get(event.round) ?? []), event]);
    return [...groups];
  }, [events]);
  const poster = usePoster(report);
  const peek = usePeek();

  return (
    <div className="xs-replay-view xs-replay-wide">
      <p className="xs-figure-line">
        {who === 'all' ? '本局共' : '该玩家共'}选择 {events.length} 次筹码，{rerollSummary(events)}。
      </p>
      <div className="xs-replay-filterbar">
        <Choice
          label="查看哪位玩家"
          value={who}
          options={[['all', '所有人'], ...report.players.map((player): [string, string] => [player.id, cast(player.id).name])]}
          onChange={setWho}
        />
        <span className="xs-replay-actions">
          <PosterPagePicker poster={poster} />
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-disabled={poster.busy || undefined} aria-busy={poster.busy || undefined} onClick={poster.save}>
            <Swap words={['保存为长图', '正在生成…']} now={poster.busy ? '正在生成…' : '保存为长图'} />
          </button>
        </span>
      </div>
      {poster.failed && (
        <p className="xs-note xs-replay-note-box" role="alert">
          图片生成失败。请重试，或在“导出”中保存为网页战报。
        </p>
      )}

      {events.length === 0 ? (
        <p className="xs-replay-empty xs-muted">当前筛选下没有筹码选择记录。</p>
      ) : (
        <div className="xs-replay-peek-host" ref={peek.host}>
          {rounds.map(([round, picks]) => (
            <section key={round} className="xs-replay-round" aria-labelledby={`xs-replay-round-${round}`}>
              <h2 className="xs-h-section" id={`xs-replay-round-${round}`}>
                第 {round} 轮
              </h2>
              <ul className="xs-replay-picks">
                {picks.map((event, index) => {
                  const chosen = chosenChip(event);
                  const target = targets.get(event);
                  const one = cast(event.pid);
                  // 不在结算名单里的，回放写了名字就用那个名字。
                  const name = one.player ? one.name : event.playerName?.trim() || one.name;
                  const title = (
                    <>
                      <Face of={one} />
                      {name}
                      {chosen.id != null ? ` 选择了 ${chosen.name}` : `：${chosen.name}`}
                    </>
                  );
                  return (
                    <li key={`${event.pid}-${event.order}-${index}`}>
                      <div className="xs-replay-jump xs-replay-pick-head">
                        <span className="xs-row-main">
                          {target ? (
                            <button
                              type="button"
                              className="xs-row-title xs-replay-jump-key"
                              onClick={() =>
                                onJump(
                                  target.position,
                                  focusAround(
                                    report.steps,
                                    target.position,
                                    target.precision === 'step',
                                    `${name} 选择筹码`,
                                    chosen.id != null ? `第 ${round} 轮，选择了 ${chosen.name}` : `第 ${round} 轮`,
                                  ),
                                )
                              }
                            >
                              {title}
                              <span className="xs-sr">，{target.precision === 'step' ? '回看这一步' : '回看本轮'}</span>
                            </button>
                          ) : (
                            <span className="xs-row-title">{title}</span>
                          )}
                          <span className="xs-muted xs-small">
                            来自{event.source || '筹码'}
                            {event.order != null && `，第 ${event.order} 次`}，{rerollText(event.rerollCount)}
                          </span>
                        </span>
                        {target && (
                          <span className="xs-replay-jump-go" aria-hidden="true">
                            {target.precision === 'step' ? '回看这一步' : '回看本轮'}
                            <Mark name="go" />
                          </span>
                        )}
                      </div>
                      {(event.pools || []).map((pool, poolIndex) => {
                        const [label, count] = chipPoolLabel(event, poolIndex).split(' · ');
                        // 选中的一定在最后一次摆出来的里面。同一枚摆了两个时只标一个。
                        const chosenAt = poolIndex === event.pools.length - 1 ? pool.findIndex((chip) => chip.id === chosen.id) : -1;
                        return (
                          <div key={poolIndex} className="xs-replay-pool">
                            <span className="xs-muted xs-small">{pool.length ? label : `${label}，${count}`}</span>
                            <ChipIcons named chips={replayChipIcons(pool)} label={`${name}，${label}`} peek={peek} picked={(at) => at === chosenAt} />
                          </div>
                        );
                      })}
                    </li>
                  );
                })}
              </ul>
            </section>
          ))}
          {peek.card}
        </div>
      )}
    </div>
  );
}

type ReportKey = 'slot' | 'totalDamage' | 'bossDamage' | 'killCount' | 'netEconomy' | 'pre6Willingness';

/** 导出：一张能打印的整局总表，外加网页、数据和图片三种文件。 */
export function ExportView({ report }: { report: Report }) {
  const everyone = useContext(CastContext);
  const sort = useSort<ReportKey>('slot');
  const poster = usePoster(report);
  const observations = useMemo(() => reportObservations(report), [report]);
  const missions = replayMissions(report);
  const finisher = bossFinisher(report);
  const bossTotal = reportBossTotal(report);
  const coop = isCooperativeReplay(report.meta.modeId, report.players.length);

  const players = useMemo(() => {
    const value = (player: Report['players'][number]) =>
      sort.key === 'pre6Willingness' ? pre6Rate(player, report.meta.rounds) : sort.key === 'bossDamage' ? bossDamageValue(player.bossDamage) : player[sort.key];
    return [...report.players].sort((a, b) => {
      const av = value(a);
      const bv = value(b);
      if (av == null || bv == null) return av == null && bv == null ? a.slot - b.slot : av == null ? 1 : -1;
      if (av === bv) return a.slot - b.slot;
      return sort.dir === 'asc' ? av - bv : bv - av;
    });
  }, [report.players, report.meta.rounds, sort.key, sort.dir]);

  return (
    <div className="xs-replay-view xs-replay-wide xs-replay-export">
      <section aria-labelledby="xs-replay-files" className="xs-replay-noprint">
        <h2 className="xs-h-section" id="xs-replay-files">
          保存为文件
        </h2>
        <p className="xs-muted xs-small">文件均在本机生成，不会上传。文件中包含对局编号和玩家昵称，分享前请先自行查看。</p>
        <ul className="xs-rows">
          <li className="xs-row">
            <span className="xs-row-main">
              <span className="xs-row-title">网页战报</span>
              <span className="xs-row-note">可直接打开的网页，包含每位玩家的战斗数据、经济表、要点和筹码记录，适合分享到群里留存。</span>
            </span>
            <button
              type="button"
              className="xs-btn xs-btn--primary xs-btn--sm"
              onClick={() => download(`xingshu-report-${fileToken(report.replayId)}.html`, buildStandaloneHtmlReport(report), 'text/html;charset=utf-8')}
            >
              保存为 .html
            </button>
          </li>
          <li className="xs-row">
            <span className="xs-row-main">
              <span className="xs-row-title">筹码长图</span>
              <span className="xs-row-note">
                {poster.pages.length > 1 ? `宽 1080 像素的长图，共 ${poster.pages.length} 页，每次保存一页。` : '一张宽 1080 像素的长图。'}包含 {report.players.length} 个角色的战绩和{' '}
                {report.chipEvents.length} 次筹码选择。
              </span>
            </span>
            <span className="xs-replay-actions">
              <PosterPagePicker poster={poster} />
              <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-disabled={poster.busy || undefined} aria-busy={poster.busy || undefined} onClick={poster.save}>
                <Swap words={['保存为 .png', '正在生成…']} now={poster.busy ? '正在生成…' : '保存为 .png'} />
              </button>
            </span>
          </li>
          <li className="xs-row">
            <span className="xs-row-main">
              <span className="xs-row-title">完整数据</span>
              <span className="xs-row-note">
                适合懂数据处理的玩家：包含玩家 UID、手牌、转账、任务，以及全部 {report.steps.length} 步的棋盘。其中信息最完整，公开前请考虑清楚。
              </span>
            </span>
            <button
              type="button"
              className="xs-btn xs-btn--outline xs-btn--sm"
              onClick={() => download(`xingshu-analysis-${fileToken(report.replayId)}.json`, JSON.stringify(report, null, 2), 'application/json;charset=utf-8')}
            >
              保存为 .json
            </button>
          </li>
        </ul>
        {poster.failed && (
          <p className="xs-note xs-replay-note-box" role="alert">
            图片生成失败。请重试，或先保存为网页战报。
          </p>
        )}
      </section>

      <section aria-labelledby="xs-replay-sheet" className="xs-replay-print">
        <div className="xs-replay-section-head xs-replay-gap">
          <h2 className="xs-h-section" id="xs-replay-sheet">
            {replayTitle(report.meta)}整局总表
          </h2>
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm xs-replay-noprint" onClick={() => window.print()}>
            打印，或另存为 PDF
          </button>
        </div>
        <p className="xs-muted xs-small">
          {plain(replayReportPerspective(report))}，对局编号 {report.replayId}，{replayRoundLabel(report.meta.rounds)}，{formatDuration(report.meta.durationSec)}，
          {sayer(everyone).words(replayOutcome(report).label)}，{report.meta.roomMode}，版本 {report.meta.version}。
        </p>
        <div className="xs-replay-table-wrap">
          <table className="xs-replay-table xs-replay-sheet">
            <thead>
              <tr>
                <SortHead id="slot" sort={sort} num={false}>
                  玩家
                </SortHead>
                <SortHead id="totalDamage" sort={sort}>
                  输出伤害 / 有效
                </SortHead>
                <SortHead id="bossDamage" sort={sort}>
                  任务怪 / Boss{bossTotal ? '（占比）' : ''}
                </SortHead>
                <SortHead id="killCount" sort={sort}>
                  击倒 / 倒下 / 治疗
                </SortHead>
                <SortHead id="netEconomy" sort={sort}>
                  净经济 / 升星
                </SortHead>
                <SortHead id="pre6Willingness" sort={sort}>
                  {coop && '转出 / '}前 6 轮代付率
                </SortHead>
              </tr>
            </thead>
            {players.map((player) => {
              const rank = individualRank(report, player);
              const who = [plainRichGameName(player.nick), rank != null && `第 ${rank} 名`, player === finisher && 'Boss 最后一击'].filter(Boolean).join('，');
              return (
                <tbody key={player.id}>
                  <tr>
                    <td role="rowheader">
                      <Who id={player.id} />
                    </td>
                    <td className="is-num">
                      <b>{formatInt(player.totalDamage)}</b> / {formatInt(player.realDamage)}
                    </td>
                    <td className="is-num">
                      {formatInt(player.taskMonsterDamage)} / {formatBossDamage(player.bossDamage, bossTotal)}
                    </td>
                    <td className="is-num">
                      {formatInt(player.killCount)} / {formatInt(player.totalDie)} / {formatInt(player.treatmentScore)}
                    </td>
                    <td className="is-num">
                      <b>{formatSignedInt(player.netEconomy)}</b> / {formatInt(player.starSpend)}
                    </td>
                    <td className="is-num">
                      {coop && `${formatInt(player.transferOut)} / `}
                      {formatPre6Rate(player, report.meta.rounds)}
                    </td>
                  </tr>
                  <tr>
                    <td colSpan={6} className="xs-muted xs-small">
                      {who}。结算时的筹码：{heldChipNames(player.relics).split(' · ').join('、') || '无'}
                    </td>
                  </tr>
                </tbody>
              );
            })}
          </table>
        </div>
        <div className="xs-replay-sheet-notes">
          {observations.length > 0 && (
            <div>
              <h3 className="xs-replay-h3">{coop ? '协作记录' : '本局要点'}</h3>
              <ul className="xs-replay-points">
                {observations.map((line, index) => (
                  <li key={index}>{plain(line)}</li>
                ))}
              </ul>
            </div>
          )}
          {missions.length > 0 && (
            <div>
              <h3 className="xs-replay-h3">地图任务</h3>
              <ul className="xs-replay-points">
                {missions.map((mission, index) => {
                  const { completed, percent, status } = missionProgress(mission, report.meta.rounds);
                  return (
                    <li key={index}>
                      {mission.title}
                      {(!completed || percent != null) && `，${formatInt(mission.progress)} / ${formatInt(mission.total)}`}，{plain(status)}
                    </li>
                  );
                })}
              </ul>
            </div>
          )}
        </div>
      </section>
    </div>
  );
}
