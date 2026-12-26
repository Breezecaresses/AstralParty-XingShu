import { useRef } from 'react';
import { createAdminCreditAdjustment, revokeAdminCreditAdjustment, type AdminCreditAdjustment, type AdminCreditPlayerDetail } from '../../../shared/platformAccountClient';
import { plainRichGameName } from '../../../shared/richGameName';
import { Field, Result } from '../form/parts';
import { useZh } from '../shell';
import { TwoStep } from '../TwoStep';
import { useOnce } from '../useOnce';
import { useDraft } from './desk';
import { Cell, Heads, Stamp } from './parts';
import { banName, countOf, deltaSaid, RULINGS, signed, USUAL } from './rules';
import { useWork, type Settled } from './useWork';

/** 一名玩家的信誉档案：分数、拔线、标签；可以直接裁定，也可以撤销以前的裁定。 */
export function Player({ detail, settledAt, onDone }: { detail: AdminCreditPlayerDetail; settledAt: Settled; onDone: (detail: AdminCreditPlayerDetail, undone?: string) => void }) {
  const zh = useZh();
  const { profile, adjustments } = detail;
  return (
    <div className="xsg-player">
      <div className="xsg-player-head">
        <p className="xsg-score"><strong className="xs-serif">{profile.score}</strong><span>{zh ? '信誉分' : 'Conduct score'}</span></p>
        <div>
          <h3 className="xs-serif">{plainRichGameName(profile.nick, profile.uid)}</h3>
          <p className="xsg-facts">
            <span>UID {profile.uid}</span>
            <span>{profile.tierLabel}</span>
            <span>{zh ? `已记录 ${countOf(profile.recordedMatches)} 局，拔线 ${countOf(profile.giveUpCount)} 次（${profile.giveUpRate}%）` : `${countOf(profile.recordedMatches)} matches, left ${countOf(profile.giveUpCount)} (${profile.giveUpRate}%)`}</span>
            <span>{zh ? `获得点赞 ${countOf(profile.likesCount)} 次` : `${countOf(profile.likesCount)} likes`}</span>
            <span>{zh ? `被玩家避雷 ${countOf(profile.blacklistCount)} 次` : `Avoided by ${countOf(profile.blacklistCount)}`}</span>
          </p>
          {(profile.fleetBanned || profile.tags.length > 0) && (
            <p className="xsg-tags">
              {profile.fleetBanned && <span className="xsg-state" data-on>{banName(zh)}</span>}
              {profile.tags.map((tag) => <span key={tag} className="xsg-state">{tag}</span>)}
            </p>
          )}
        </div>
      </div>
      <Ruling uid={profile.uid} settledAt={settledAt} onDone={onDone} />
      {adjustments.length > 0 ? (
        <div className="xsg-table xsg-rulings">
          <Heads names={zh ? ['时间', '分值', '标签和限制', '原因', '操作人', '状态'] : ['Time', 'Points', 'Badge and limits', 'Reason', 'By', 'Status']} />
          <ul>{adjustments.map((one) => <Row key={one.id} one={one} settledAt={settledAt} onDone={onDone} />)}</ul>
        </div>
      ) : <p className="xsg-said">{zh ? '这名玩家没有裁定记录。' : 'No rulings on this player.'}</p>}
    </div>
  );
}

const NOTHING = { delta: USUAL, badge: '', ban: false, reason: '' };

/** 直接裁定：分值、标签、限制车队、原因。按钮上写着按下去会怎样。 */
function Ruling({ uid, settledAt, onDone }: { uid: string; settledAt: Settled; onDone: (detail: AdminCreditPlayerDetail) => void }) {
  const zh = useZh();
  const { draft: { delta, badge, ban, reason }, write, clear } = useDraft(`ruling|${uid}`, NOTHING);
  const box = useRef<HTMLFormElement>(null);
  const { busy, said, setSaid, work } = useWork({ name: `UID ${uid}`, box, next: () => box.current?.querySelector('button'), settledAt });
  const send = useOnce(() => {
    if (!delta && !badge.trim() && !ban) {
      setSaid({ good: false, text: zh ? `不改分数时，请写一个标签，或者勾选“${banName(zh)}”。` : `With no points changed, add a badge or tick “${banName(zh)}”.` });
      return;
    }
    void work(async () => {
      const detail = await createAdminCreditAdjustment({ targetUid: uid, scoreDelta: delta, badge: badge.trim(), fleetBan: ban, reason: reason.trim() });
      clear(); // 填过的清掉，免得再点一次又裁定一遍
      onDone(detail);
      return zh ? `已裁定：${deltaSaid(delta, zh)}。` : `Ruled: ${deltaSaid(delta, zh)}.`;
    });
  });
  return (
    <form ref={box} className="xsg-ruling" onSubmit={(event) => event.preventDefault()}>
      <Field label={zh ? '分值' : 'Points'}>
        {(control) => (
          <select className="xs-input xs-select" value={delta} onChange={(event) => write({ delta: Number(event.target.value) })} {...control}>
            {RULINGS.map((one) => <option key={one.delta} value={one.delta}>{signed(one.delta)}{zh ? `，${one.zh}` : `, ${one.en}`}</option>)}
          </select>
        )}
      </Field>
      <Field label={zh ? '标签（可选）' : 'Badge (optional)'}>
        {(control) => <input className="xs-input" value={badge} maxLength={40} placeholder={zh ? '例如：恶意挂机' : 'Such as: idling'} onChange={(event) => write({ badge: event.target.value })} {...control} />}
      </Field>
      <Field label={zh ? '原因（可选）' : 'Reason (optional)'}>
        {(control) => <input className="xs-input" value={reason} maxLength={400} placeholder={zh ? '写给以后查记录的人' : 'For whoever reads the record later'} onChange={(event) => write({ reason: event.target.value })} {...control} />}
      </Field>
      <label className="xsw-check"><input type="checkbox" checked={ban} onChange={(event) => write({ ban: event.target.checked })} /><span>{banName(zh)}</span></label>
      <div className="xsf-save">
        {/* 不是 submit：在上面的格子里按回车，不能替人裁定。 */}
        <button type="button" className="xs-btn xs-btn--primary" aria-busy={busy || undefined} aria-disabled={busy || undefined} {...send}>{busy ? (zh ? '正在裁定…' : 'Saving…') : zh ? `裁定，${deltaSaid(delta, zh)}` : `Rule: ${deltaSaid(delta, zh)}`}</button>
        <Result said={said} />
      </div>
    </form>
  );
}

/** 一条裁定。生效的能撤销，撤销以后留在原处，写着已撤销。 */
function Row({ one, settledAt, onDone }: { one: AdminCreditAdjustment; settledAt: Settled; onDone: (detail: AdminCreditPlayerDetail, undone?: string) => void }) {
  const zh = useZh();
  const box = useRef<HTMLLIElement>(null);
  const now = useRef<HTMLSpanElement>(null);
  // 按钮换成了“已撤销”三个字：焦点放到它上面，也就念出来了。
  const { busy, said, work } = useWork({ name: zh ? '撤销裁定' : 'Revoking a ruling', box, next: () => now.current, settledAt });
  const undo = () => work(async () => {
    onDone(await revokeAdminCreditAdjustment(one.id), one.id);
    return zh ? '已撤销。' : 'Revoked.';
  });
  const limits = [one.badge, one.fleetBan && banName(zh)].filter(Boolean);
  return (
    <li ref={box} data-over={!one.active || undefined}>
      <Cell name={zh ? '时间' : 'Time'}><Stamp at={one.created} /></Cell>
      <Cell name={zh ? '分值' : 'Points'}><strong>{signed(one.scoreDelta)}</strong></Cell>
      <Cell name={zh ? '标签和限制' : 'Badge and limits'}><span>{limits.length ? limits.join(zh ? '、' : ', ') : zh ? '无' : 'None'}</span></Cell>
      <Cell name={zh ? '原因' : 'Reason'}><span>{one.reason || (zh ? '没有写' : 'Not given')}</span></Cell>
      <Cell name={zh ? '操作人' : 'By'}><span>{one.actor}</span></Cell>
      <Cell name={zh ? '状态' : 'Status'}>
        {one.active
          ? <TwoStep className="xs-btn xs-btn--outline xs-btn--sm" label={zh ? '撤销裁定' : 'Revoke'} sure={zh ? '确定撤销？' : 'Revoke it?'} busy={busy} onSure={() => void undo()} />
          : <span ref={now} tabIndex={-1}>{zh ? '已撤销' : 'Revoked'}</span>}
        {said && !said.good && <small className="xsf-bad" role="alert">{said.text}</small>}
      </Cell>
    </li>
  );
}
