import { Link } from 'react-router-dom';
import type { AdminOverviewResponse } from '../../../shared/platformAccountClient';
import { plainRichGameName } from '../../../shared/richGameName';
import { Head } from '../account/Head';
import { useZh } from '../shell';
import { Cell, Heads, Stamp, Told } from './parts';
import { countOf, ROLES, shareOf } from './rules';
import { toTab, type TabId } from './tabs';
import type { Reading } from './useRead';

/** 一个数字，下面是它的两样细目。能去处理的，整块都能点；有事等着的，数字垫上黄底。 */
function Figure({ name, n, lines, to, waiting = false }: { name: string; n: number; lines: ReadonlyArray<readonly [string, number]>; to?: string; waiting?: boolean }) {
  const inner = (
    <>
      <span>{name}</span>
      <strong className="xs-serif"><b data-waiting={waiting || undefined}>{countOf(n)}</b></strong>
      {lines.map(([label, value]) => <small key={label}>{label}<b>{countOf(value)}</b></small>)}
    </>
  );
  return <li>{to === undefined ? <div>{inner}</div> : <Link to={{ search: to }}>{inner}</Link>}</li>;
}

/** 数据总览：五组数字、各种身份的人数、最近的管理记录。 */
export function Overview({ read, params }: { read: Reading<AdminOverviewResponse>; params: URLSearchParams }) {
  const zh = useZh();
  const { data } = read;
  const to = (id: TabId) => toTab(params, id);
  const todo = data ? data.workshop.pendingQueueTotal + (data.credit?.pendingReports ?? 0) : 0;
  const line = !data ? (zh ? '数据总览。' : 'Overview.') : todo ? (zh ? `有 ${countOf(todo)} 件事等你处理。` : `${countOf(todo)} thing${todo === 1 ? '' : 's'} need you.`) : zh ? '没有等你处理的事。' : 'Nothing needs you now.';
  return (
    <>
      <Head lines={[line]} />
      <Told read={read} said="" />
      {data && (
        <>
          <ul className="xsg-figures">
            <Figure name={zh ? '注册用户' : 'Users'} n={data.platform.totalUsers} to={to('users')} lines={zh ? [['24 小时内新注册', data.platform.todayUsers], ['登录中的设备', data.platform.activeSessions]] : [['New in 24 hours', data.platform.todayUsers], ['Active sessions', data.platform.activeSessions]]} />
            <Figure name={zh ? '授权的游戏账号' : 'Game accounts'} n={data.gameAuth.authorizedAccounts} lines={zh ? [['渠道绑定', data.gameAuth.channelBindings], ['存档的对局', data.gameAuth.archivedMatches]] : [['Channel links', data.gameAuth.channelBindings], ['Saved matches', data.gameAuth.archivedMatches]]} />
            <Figure name={zh ? '等待审核的投稿' : 'To review'} n={data.workshop.pendingQueueTotal} waiting={data.workshop.pendingQueueTotal > 0} to={to('queue')} lines={zh ? [['新模组', data.workshop.pendingCount], ['新版本', data.workshop.pendingVersionUpdates]] : [['New mods', data.workshop.pendingCount], ['New versions', data.workshop.pendingVersionUpdates]]} />
            <Figure name={zh ? '工坊里的模组' : 'Mods'} n={data.workshop.totalSeed + data.workshop.approvedCount} to={to('mods')} lines={zh ? [['官方内置', data.workshop.totalSeed], ['累计下载', data.workshop.totalDownloads]] : [['Built in', data.workshop.totalSeed], ['Downloads', data.workshop.totalDownloads]]} />
            {data.credit && <Figure name={zh ? '等待处理的反馈' : 'Player reports'} n={data.credit.pendingReports} waiting={data.credit.pendingReports > 0} to={to('credit')} lines={zh ? [['生效中的裁定', data.credit.activeSanctions], ['在线车队', data.credit.activeFleetRooms]] : [['Active rulings', data.credit.activeSanctions], ['Squads online', data.credit.activeFleetRooms]]} />}
          </ul>

          <section className="xsg-part">
            <h2 className="xs-serif">{zh ? '注册用户的身份' : 'Users by role'}</h2>
            <ul className="xsg-roles">
              {ROLES.map(({ id, zh: name, en }) => {
                const n = data.platform.roleCounts[id] ?? 0;
                return (
                  <li key={id}>
                    <span>{zh ? name : en}</span>
                    <strong>{countOf(n)}</strong>
                    <small>{shareOf(n, data.platform.totalUsers)}</small>
                    <i aria-hidden="true"><i style={{ width: data.platform.totalUsers ? `${Math.min(100, (n / data.platform.totalUsers) * 100)}%` : 0 }} data-some={n > 0 || undefined} /></i>
                  </li>
                );
              })}
            </ul>
            <p className="xsg-said">
              {zh ? `用户一共绑定了 ${countOf(data.platform.totalGameBindings)} 个游戏账号，给模组留下了 ${countOf(data.platform.totalReactions)} 个表情。` : `They linked ${countOf(data.platform.totalGameBindings)} game accounts and left ${countOf(data.platform.totalReactions)} reactions on mods.`}
              {' '}<Link className="xsg-link" to={{ search: to('users') }}>{zh ? '查看全部用户' : 'See all users'}</Link>
            </p>
          </section>

          <section className="xsg-part">
            <h2 className="xs-serif">{zh ? '最近的管理记录' : 'Recent admin actions'}</h2>
            {data.auditLog.length ? (
              <div className="xsg-table xsg-log">
                <Heads names={zh ? ['时间', '操作人', '动作', '对象', '说明'] : ['Time', 'By', 'Action', 'Target', 'Note']} />
                <ul>
                  {data.auditLog.map((entry) => (
                    <li key={entry.id}>
                      <Cell name={zh ? '时间' : 'Time'}><Stamp at={entry.at} /></Cell>
                      <Cell name={zh ? '操作人' : 'By'}><span>{entry.actorName}</span>{entry.actorUid ? <small>UID {entry.actorUid}</small> : null}</Cell>
                      <Cell name={zh ? '动作' : 'Action'}><code>{entry.action}</code></Cell>
                      <Cell name={zh ? '对象' : 'Target'}><span title={entry.targetId}>{plainRichGameName(entry.targetName, entry.targetId)}</span></Cell>
                      {entry.detail && <Cell name={zh ? '说明' : 'Note'} className="xsg-wide"><span>{entry.detail}</span></Cell>}
                    </li>
                  ))}
                </ul>
              </div>
            ) : <p className="xsg-said">{zh ? '还没有记录。审核、下架、修改身份等操作会写在这里。' : 'Nothing yet. Reviews, takedowns and role changes will show up here.'}</p>}
          </section>
        </>
      )}
    </>
  );
}
