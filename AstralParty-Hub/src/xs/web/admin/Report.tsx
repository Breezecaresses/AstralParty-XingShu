import { useId, useRef } from 'react';
import { Link } from 'react-router-dom';
import { matchReplayPath } from '../../../pages/player/replay/replayLink';
import { reviewAdminCreditReport, revokeAdminCreditAdjustment, type AdminCreditPlayerDetail, type AdminCreditReportItem } from '../../../shared/platformAccountClient';
import { plainRichGameName } from '../../../shared/richGameName';
import { Field } from '../form/parts';
import { Shape, SHAPES } from '../shapes';
import { useZh } from '../shell';
import { TwoStep } from '../TwoStep';
import { useOnce } from '../useOnce';
import { useDraft } from './desk';
import { Stamp } from './parts';
import { banName, deltaSaid, PENALTIES, reportState, settledReport, signed, USUAL } from './rules';
import { useWork, type Settled } from './useWork';

const NOTHING = { delta: USUAL, badge: '', ban: false, note: '' };

/** 一条玩家反馈：说的是谁、发生了什么、现在的信誉怎样；没处理的可以采纳或驳回，处理过的写着结果。 */
export function Report({ report, revoked, settledAt, onDone, onUndone, onLost, onLook }: {
  report: AdminCreditReportItem;
  /** 采纳时的处罚后来撤销了。 */
  revoked: boolean;
  settledAt: Settled;
  onDone: (report: AdminCreditReportItem) => void;
  onUndone: (detail: AdminCreditPlayerDetail) => void;
  onLost: (why: string) => void;
  onLook: () => void;
}) {
  const zh = useZh();
  const id = useId();
  const { draft: { delta, badge, ban, note }, write, clear } = useDraft(`report|${report.id}`, NOTHING);
  const head = useRef<HTMLHeadingElement>(null);
  const nick = plainRichGameName(report.targetNick, report.targetUid);
  const { busy, said, work } = useWork({ name: zh ? `对“${nick}”的反馈` : `Report on ${nick}`, box: head, next: () => head.current, settledAt, onLost });
  const { targetProfile: profile } = report;
  const replay = matchReplayPath('STEAM_CN', report.replayId);

  const review = (action: 'approve' | 'reject') => work(async () => {
    const good = action === 'approve';
    const answer = await reviewAdminCreditReport(report.id, { action, reviewNote: note.trim(), scoreDelta: good ? delta : 0, badge: good ? badge.trim() : '', fleetBan: good && ban });
    clear();
    onDone(settledReport(report, answer.report, action));
    return good ? (zh ? `已采纳，${deltaSaid(delta, zh)}。` : `Accepted: ${deltaSaid(delta, zh)}.`) : zh ? '已驳回这条反馈。' : 'Report rejected.';
  });
  const approve = useOnce(() => void review('approve'));
  const undo = () => work(async () => {
    onUndone(await revokeAdminCreditAdjustment(report.adjustmentId));
    return zh ? '处罚已撤销。' : 'Penalty revoked.';
  });

  return (
    <li>
      <article aria-labelledby={id}>
        <header>
          <div>
            <h3 id={id} ref={head} tabIndex={-1} className="xs-serif">{nick}</h3>
            <p className="xsg-tags">
              <span className="xsg-state" data-on={report.status === 'pending' || undefined}>{reportState(report.status, zh)}</span>
              <span className="xs-tag">{report.reasonLabel || report.reason}</span>
              {revoked && <span className="xsg-state">{zh ? '处罚已撤销' : 'Penalty revoked'}</span>}
            </p>
          </div>
          <div className="xsg-look">
            {replay && (
              <Link
                className="xs-btn xs-btn--outline xsg-replay-btn"
                to={replay}
                target="_blank"
                rel="noopener noreferrer"
                aria-label={zh ? `快捷打开对局回放 ${report.replayId}，在新标签页打开` : `Open replay ${report.replayId} in a new tab`}
              >
                <Shape paths={SHAPES.play} />
                {zh ? '打开回放' : 'Open replay'}
              </Link>
            )}
            <button type="button" className="xs-btn xs-btn--outline" aria-describedby={id} onClick={onLook}>{zh ? '查这名玩家' : 'Look up player'}</button>
          </div>
        </header>
        <p className="xsg-prose">{report.detail || (zh ? '没有填写文字描述。' : 'No description was given.')}</p>
        <p className="xsg-facts">
          <span>UID {report.targetUid}</span>
          {profile && <span>{zh ? `当前信誉 ${profile.score}，${profile.tierLabel}` : `Score ${profile.score}, ${profile.tierLabel}`}</span>}
          {profile && <span>{zh ? `拔线率 ${profile.giveUpRate}%，共 ${profile.recordedMatches} 局` : `Left ${profile.giveUpRate}% of ${profile.recordedMatches} matches`}</span>}
        </p>
        <p className="xsg-facts">
          <span>{zh ? '反馈人 ' : 'From '}{plainRichGameName(report.reporterNick, report.reporterUid)}{zh ? `（UID ${report.reporterUid}）` : ` (UID ${report.reporterUid})`}</span>
          {report.created > 0 && <span>{zh ? '提交于 ' : 'Sent '}<Stamp at={report.created} /></span>}
          <span>
            {zh ? '对局回放ID ' : 'Replay ID '}
            {replay
              ? <Link className="xsg-link xsg-replay-id" to={replay} target="_blank" rel="noopener noreferrer" title={zh ? '在新标签页打开该局回放' : 'Open this replay in a new tab'}><code>{report.replayId}</code></Link>
              : (zh ? '暂未生成' : 'Pending')}
          </span>
          <span>{zh ? '工单号 ' : 'Report '}<code>{report.id}</code></span>
        </p>

        {report.status === 'pending' ? (
          <form className="xsg-ruling" onSubmit={(event) => event.preventDefault()}>
            <Field label={zh ? '采纳后的分值' : 'Points if accepted'}>
              {(control) => (
                <select className="xs-input xs-select" value={delta} onChange={(event) => write({ delta: Number(event.target.value) })} {...control}>
                  {PENALTIES.map((n) => <option key={n} value={n}>{n ? signed(n) : zh ? '0，只记录' : '0, record only'}</option>)}
                </select>
              )}
            </Field>
            <Field label={zh ? '标签（可选）' : 'Badge (optional)'}>
              {(control) => <input className="xs-input" value={badge} maxLength={40} onChange={(event) => write({ badge: event.target.value })} {...control} />}
            </Field>
            <Field label={zh ? '审核说明（可选）' : 'Review note (optional)'}>
              {(control) => <input className="xs-input" value={note} maxLength={400} placeholder={zh ? '核实到了什么' : 'What you found'} onChange={(event) => write({ note: event.target.value })} {...control} />}
            </Field>
            <label className="xsw-check"><input type="checkbox" checked={ban} onChange={(event) => write({ ban: event.target.checked })} /><span>{banName(zh)}</span></label>
            <div className="xsf-save">
              {/* 不是 submit：在上面的格子里按回车，不能替人采纳。 */}
              <button type="button" className="xs-btn xs-btn--primary" aria-describedby={id} aria-disabled={busy || undefined} aria-busy={busy || undefined} {...approve}>{zh ? `采纳，${deltaSaid(delta, zh)}` : `Accept: ${deltaSaid(delta, zh)}`}</button>
              <TwoStep className="xs-btn xs-btn--outline" label={zh ? '驳回' : 'Reject'} sure={zh ? '确定驳回？' : 'Reject it?'} describedby={id} busy={busy} onSure={() => void review('reject')} />
            </div>
          </form>
        ) : (
          <div className="xsg-outcome">
            <p className="xsg-facts">
              <span>{zh ? '审核人 ' : 'By '}{report.reviewer || (zh ? '没有记录' : 'not recorded')}</span>
              {report.reviewedAt > 0 && <span><Stamp at={report.reviewedAt} /></span>}
              {report.status === 'approved' && <span>{deltaSaid(report.scoreDelta, zh)}</span>}
              {report.badge && <span>{zh ? `标签“${report.badge}”` : `Badge “${report.badge}”`}</span>}
              {report.fleetBan && <span>{banName(zh)}</span>}
            </p>
            {report.reviewNote && <p className="xsg-prose">{zh ? '审核说明：' : 'Note: '}{report.reviewNote}</p>}
            {report.adjustmentId && !revoked && <TwoStep className="xs-btn xs-btn--outline" label={zh ? '撤销处罚' : 'Revoke penalty'} sure={zh ? '确定撤销？' : 'Revoke it?'} describedby={id} busy={busy} onSure={() => void undo()} />}
          </div>
        )}
        <p className="xsg-said xsg-result" role="status">{busy ? (zh ? '正在处理…' : 'Working…') : said?.good ? said.text : ''}</p>
        {said && !said.good && <p className="xsw-error" role="alert">{said.text}</p>}
      </article>
    </li>
  );
}
