import { useLayoutEffect, useRef, useState } from 'react';
import { fetchAdminCreditPlayer, fetchAdminCreditReports, type AdminCreditPlayerDetail, type AdminCreditReportItem, type AdminOverviewResponse } from '../../../shared/platformAccountClient';
import { Head } from '../account/Head';
import { useHandOver } from '../focus';
import { useZh } from '../shell';
import { useOnce } from '../useOnce';
import { plainRichGameName } from '../../../shared/richGameName';
import { useNoted } from './desk';
import { Filter, Search, Told } from './parts';
import { Player } from './Player';
import { Report } from './Report';
import { countOf, reportState, uidOf } from './rules';
import { useCounts } from './useCounts';
import { useList } from './useList';
import { useRead, type Reading } from './useRead';

const SHOWN = ['pending', 'approved', 'rejected'] as const;

/** 信誉审核：上面按 UID 查一名玩家、直接裁定；下面是玩家交上来的反馈，一条一条处理。 */
export function Credit({ round, overview }: { round: number; overview: Reading<AdminOverviewResponse> }) {
  const zh = useZh();
  const [uid, setUid] = useNoted('player:uid', '');
  const [text, setText] = useState(uid);
  const [bad, setBad] = useState(false);
  const field = useRef<HTMLInputElement>(null);
  const top = useRef<HTMLElement>(null);
  const player = useRead(uid ? `player|${uid}` : '', () => fetchAdminCreditPlayer(uid), round);

  const [status, setStatus] = useNoted('reports:status', 'pending');
  const [q, setQ] = useNoted('reports:q', '');
  const reports = useRead(`reports|${status}|${q}`, () => fetchAdminCreditReports(status, q), round);
  const { items, top: list, settledAt, onLost, settle: settleOne } = useList(reports, (one) => (zh ? `对“${plainRichGameName(one.targetNick, one.targetUid)}”的反馈` : `Report on ${plainRichGameName(one.targetNick, one.targetUid)}`));
  useCounts(overview, reports, (one, credit) => ({ ...one, credit: { ...one.credit, ...credit } }));
  const hand = useHandOver();
  /** 现在查着的是谁。裁定、采纳的答复回来时，人可能已经换了一个查，不能写到别人的档案上。 */
  const looking = useRef(uid);
  useLayoutEffect(() => {
    looking.current = uid;
  }, [uid]);
  /** 在这里撤销过的裁定：反馈里只写着编号，不知道它已经撤销了。 */
  const [undone, setUndone] = useNoted<readonly string[]>('reports:undone', []);
  const revoked = (id: string) => undone.includes(id) || Boolean(player.data?.adjustments.some((one) => one.id === id && !one.active));

  const look = (next: string) => {
    setText(next);
    setBad(false);
    if (next === uid) player.again();
    else setUid(next);
  };
  const ask = useOnce(() => {
    const next = uidOf(text);
    if (next) look(next);
    else {
      setBad(true);
      field.current?.focus();
    }
  });

  /** 裁定、撤销以后：这名玩家的档案、清单里说到同一个人的，信誉都跟着变。 */
  const judged = (detail: AdminCreditPlayerDetail, undo?: string) => {
    if (undo) setUndone((last) => [...last, undo]);
    if (detail.profile.uid === looking.current) player.change((now) => (now.profile.uid === detail.profile.uid ? detail : now));
    reports.change((data) => ({ ...data, items: data.items.map((one) => (one.targetUid === detail.profile.uid ? { ...one, targetProfile: detail.profile } : one)) }));
    overview.again();
  };
  const settle = (next: AdminCreditReportItem) => {
    const { targetProfile } = next;
    settleOne(next, (one) => (targetProfile && one.targetUid === next.targetUid ? { ...one, targetProfile } : one));
    if (next.targetUid === looking.current) player.again();
    overview.again();
  };

  const todo = overview.data?.credit?.pendingReports;
  const line = todo === undefined ? (zh ? '信誉审核。' : 'Conduct.') : todo ? (zh ? `有 ${countOf(todo)} 条反馈等你处理。` : `${countOf(todo)} report${todo === 1 ? '' : 's'} to handle.`) : zh ? '反馈都处理完了。' : 'No reports are waiting.';
  const said = items.length
    ? (zh ? `${q ? '找到' : '共'} ${items.length} 条反馈。` : `${items.length} report${items.length === 1 ? '' : 's'}.`)
    : q ? (zh ? '没有找到符合条件的反馈。' : 'No matching reports.')
      : status === 'pending' ? (zh ? '现在没有等待处理的反馈。玩家在游戏里提交的反馈会出现在这里。' : 'Nothing is waiting. Reports sent from the game show up here.') : zh ? '这一类现在没有反馈。' : 'Nothing here right now.';

  return (
    <>
      <Head lines={[line]} />
      <section ref={top} className="xsg-part xsg-lookup" tabIndex={-1} aria-label={zh ? '查一名玩家' : 'Look up a player'}>
        <h2 className="xs-serif">{zh ? '查一名玩家' : 'Look up a player'}</h2>
        <form onSubmit={(event) => event.preventDefault()}>
          <input ref={field} className="xs-input" inputMode="numeric" autoComplete="off" value={text} placeholder={zh ? '游戏内的 UID' : 'In-game UID'} aria-label={zh ? '要查的玩家的 UID' : 'UID of the player'} aria-invalid={bad || undefined} aria-describedby={bad ? 'xsg-uid-bad' : undefined} onChange={(event) => { setText(event.target.value); setBad(false); }} />
          <button type="submit" className="xs-btn xs-btn--primary" {...ask}>{zh ? '查询' : 'Look up'}</button>
          {uid && <button type="button" className="xs-btn xs-btn--quiet" onClick={() => { setUid(''); setText(''); setBad(false); field.current?.focus(); }}>{zh ? '收起' : 'Clear'}</button>}
        </form>
        {bad && <p id="xsg-uid-bad" className="xsw-error" role="alert">{zh ? 'UID 只有数字，最多 20 位。' : 'A UID has digits only, 20 at most.'}</p>}
        {uid && <Told read={player} said="" next={top} />}
        {uid && player.data && !player.old && <Player key={uid} detail={player.data} settledAt={settledAt} onDone={judged} />}
      </section>

      <section className="xsg-part">
        <h2 className="xs-serif">{zh ? '玩家提交的反馈' : 'Reports from players'}</h2>
        <div className="xsl-bar xsg-bar">
          <Filter label={zh ? '按处理情况看' : 'Show by status'} value={status} onChange={setStatus} steps={[...SHOWN.map((id) => ({ id, label: reportState(id, zh) })), { id: 'all', label: zh ? '全部' : 'All' }]} />
          <Search value={q} label={zh ? '搜索反馈' : 'Search reports'} placeholder={zh ? 'UID、昵称、对局回放ID或描述' : 'UID, name, replay ID or text'} onSearch={setQ} />
        </div>
        <Told read={reports} said={said} next={list} />
        {!(reports.old && reports.trouble) && (
          <ul ref={list} className="xsg-posts" tabIndex={-1} aria-label={zh ? '反馈' : 'Reports'} data-old={reports.old || undefined}>
            {items.map((report) => (
              <Report
                key={report.id}
                report={report}
                revoked={revoked(report.adjustmentId)}
                settledAt={settledAt}
                onDone={settle}
                onUndone={(detail) => judged(detail, report.adjustmentId)}
                onLost={(why) => onLost(report, why)}
                onLook={() => {
                  look(report.targetUid);
                  top.current?.scrollIntoView({ block: 'start' });
                  hand(() => top.current);
                }}
              />
            ))}
          </ul>
        )}
      </section>
    </>
  );
}
