import { useEffect, useRef, useState } from 'react';
import { fetchAdminUsers, refreshPlatformAccount, updateAdminUserRole, type AdminOverviewResponse, type AdminUserEntry, type AdminUserSort, type PlatformUser } from '../../../shared/platformAccountClient';
import { Head } from '../account/Head';
import { Avatar } from '../Avatar';
import { Pick } from '../Pick';
import { useZh } from '../shell';
import { TwoStep } from '../TwoStep';
import { useNoted } from './desk';
import { Cell, Filter, Heads, Pages, Search, Stamp, Told, useTurned } from './parts';
import { Password } from './Password';
import { countOf, FOUNDER, recast, roleName, roleOf, ROLES, type RoleId } from './rules';
import { useRead, type Reading } from './useRead';
import { useWork } from './useWork';

const SORTS: ReadonlyArray<{ id: AdminUserSort; zh: string; en: string }> = [
  { id: 'uid_asc', zh: '先注册的在前', en: 'Oldest first' },
  { id: 'uid_desc', zh: '后注册的在前', en: 'Newest first' },
  { id: 'active_desc', zh: '最近活跃的在前', en: 'Recently active' },
];
const SIZES = [20, 50, 100] as const;

/** 注册用户：按身份筛选、搜索、翻页；改身份；最早的那个账号还可以重置密码。 */
export function Users({ round, overview, me }: { round: number; overview: Reading<AdminOverviewResponse>; me: PlatformUser }) {
  const zh = useZh();
  const [role, setRole] = useNoted('users:role', 'all');
  const [q, setQ] = useNoted('users:q', '');
  const [sort, setSort] = useNoted<AdminUserSort>('users:sort', 'uid_asc');
  const [size, setSize] = useNoted<number>('users:size', 50);
  const [page, setPage] = useNoted('users:page', 1);
  const read = useRead(`users|${role}|${sort}|${size}|${page}|${q}`, () => fetchAdminUsers({ query: q, role, page, pageSize: size, sort }), round);
  const { data } = read;
  const [locked, setLocked] = useState<AdminUserEntry | null>(null);
  const top = useRef<HTMLDivElement>(null);
  const turning = useTurned(top, !read.old && !read.busy);

  /** 换了筛选、排序、每页个数：从第一页看起。 */
  const first = <T,>(set: (value: T) => void) => (value: T) => {
    set(value);
    setPage(1);
  };
  // 别处删掉、改掉了一些人，现在这一页可能已经没有了：退到最后一页。
  useEffect(() => {
    if (data && !read.old && !read.busy && page > Math.max(1, data.totalPages)) setPage(Math.max(1, data.totalPages));
    // setPage 每次都是新的，不用跟着它。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [data, page, read.busy, read.old]);

  const all = data?.totalAll ?? overview.data?.platform.totalUsers;
  const line = all === undefined ? (zh ? '注册用户。' : 'Users.') : zh ? `有 ${countOf(all)} 人注册了星枢。` : `${countOf(all)} people signed up.`;
  const from = data ? (data.page - 1) * data.pageSize + 1 : 0;
  const said = !data?.items.length ? (zh ? '没有找到符合条件的用户。' : 'No matching users.')
    : zh ? `第 ${countOf(from)} 到 ${countOf(from + data.items.length - 1)} 位，共 ${countOf(data.total)} 位。` : `${countOf(from)} to ${countOf(from + data.items.length - 1)} of ${countOf(data.total)}.`;
  const counts = data?.roleCounts;

  return (
    <>
      <Head lines={[line]} />
      <div className="xsl-bar xsg-bar xsg-bar--users">
        <Filter
          label={zh ? '按身份看' : 'Show by role'}
          value={role}
          onChange={first(setRole)}
          steps={[{ id: 'all', label: zh ? '全部' : 'All', count: data?.totalAll }, ...ROLES.map((one) => ({ id: one.id, label: zh ? one.zh : one.en, count: counts?.[one.id] }))]}
        />
        <Search value={q} label={zh ? '搜索用户' : 'Search users'} placeholder={zh ? 'UID、名字或邮箱' : 'UID, name or email'} onSearch={first(setQ)} />
      </div>
      <div className="xsg-order" ref={top} tabIndex={-1}>
        <Told read={read} said={said} next={top} />
        <Pick label={zh ? '排列顺序' : 'Order'} boxed value={sort} onChange={(value) => first(setSort)(value as AdminUserSort)}>{SORTS.map((one) => <option key={one.id} value={one.id}>{zh ? one.zh : one.en}</option>)}</Pick>
        <Pick label={zh ? '每页显示几位' : 'Users per page'} boxed value={String(size)} onChange={(value) => first(setSize)(Number(value))}>{SIZES.map((n) => <option key={n} value={n}>{zh ? `每页 ${n} 位` : `${n} per page`}</option>)}</Pick>
      </div>
      {data && data.items.length > 0 && !(read.old && read.trouble) && (
        <>
          <div className="xsg-table xsg-users" data-old={read.old || undefined}>
            <Heads names={zh ? ['用户', '邮箱', '注册时间', '使用情况', '身份'] : ['User', 'Email', 'Signed up', 'Activity', 'Role']} />
            <ul>
              {data.items.map((user) => (
                <Row
                  key={user.id}
                  user={user}
                  me={me}
                  onRole={(next) => {
                    read.change((list) => recast(list, user.id, next));
                    overview.again();
                    // 改的是自己：重新读一次自己是谁，不能再管的马上看得到。
                    if (user.id === me.id) void refreshPlatformAccount();
                  }}
                  onReset={Number(me.uid) === FOUNDER ? () => setLocked(user) : undefined}
                />
              ))}
            </ul>
          </div>
          <Pages page={page} pages={data.totalPages} label={zh ? '用户的翻页' : 'Pages of users'} onTurn={(next) => { turning(); setPage(next); }} />
        </>
      )}
      {locked && <Password user={locked} onClose={() => setLocked(null)} onDone={() => { read.again(); overview.again(); }} />}
    </>
  );
}

function Row({ user, me, onRole, onReset }: { user: AdminUserEntry; me: PlatformUser; onRole: (role: RoleId) => void; onReset?: () => void }) {
  const zh = useZh();
  const now = roleOf(user.role);
  const [role, setRole] = useState(now);
  const box = useRef<HTMLLIElement>(null);
  const [settledAt] = useState(() => ({ current: -Infinity }));
  // 别处改了这个人的身份，重新读到以后跟着变。
  useEffect(() => setRole(now), [now]);
  const name = user.displayName || user.username;
  const fixed = Number(user.uid) === FOUNDER;
  const own = user.id === me.id;
  const changed = role !== now;
  // “保存”跟着就没有了：焦点回到旁边的下拉框。
  const { busy, said, setSaid, work } = useWork({ name: zh ? `“${name}”的身份` : `Role of ${name}`, box, next: () => box.current?.querySelector('select'), settledAt });
  const save = () => work(async () => {
    await updateAdminUserRole(user.id, role);
    onRole(role);
    return zh ? '已保存。' : 'Saved.';
  });
  const numbers = zh
    ? [`绑定 ${countOf(user.gameBindingsCount)} 个游戏账号`, `投稿 ${countOf(user.submissionCount)} 个`, `登录中 ${countOf(user.activeSessionCount)} 处`]
    : [`Game accounts ${countOf(user.gameBindingsCount)}`, `mods ${countOf(user.submissionCount)}`, `sessions ${countOf(user.activeSessionCount)}`];
  return (
    <li ref={box}>
      <div className="xsg-cell xsg-who">
        <Avatar name={name} url={user.avatarUrl} size={40} lazy />
        <strong>{name}</strong>
        <small>UID {user.uid}{user.username !== name && ` @${user.username}`}</small>
      </div>
      <Cell name={zh ? '邮箱' : 'Email'} className="xsg-mail"><span>{user.email || (zh ? '没有填写' : 'None')}</span></Cell>
      <Cell name={zh ? '注册时间' : 'Signed up'}><Stamp at={user.createdAt} /></Cell>
      <Cell name={zh ? '使用情况' : 'Activity'} className="xsg-wide"><span>{numbers.join(zh ? '，' : ', ')}</span><small>{user.lastActiveAt ? <>{zh ? '最近活跃 ' : 'Active '}<Stamp at={user.lastActiveAt} /></> : zh ? '最近没有登录' : 'No recent sign-in'}</small></Cell>
      <Cell name={zh ? '身份' : 'Role'} className="xsg-role">
        {fixed ? <span>{roleName(user.role, zh)}<small>{zh ? '创始账号，身份不能修改' : 'Founding account; role is fixed'}</small></span> : (
          <>
            <Pick label={zh ? `“${name}”的身份` : `Role of ${name}`} boxed value={role} onChange={(value) => { setRole(value as RoleId); setSaid(null); }}>{ROLES.map((one) => <option key={one.id} value={one.id}>{zh ? one.zh : one.en}</option>)}</Pick>
            {changed && (
              <TwoStep
                className="xs-btn xs-btn--primary xs-btn--sm"
                label={busy ? (zh ? '正在保存…' : 'Saving…') : zh ? '保存' : 'Save'}
                sure={role === 'banned' ? (zh ? '确定封禁？' : 'Ban this user?') : own ? (zh ? '确定改自己的？' : 'Change your own?') : zh ? '确定保存？' : 'Save it?'}
                busy={busy}
                onSure={() => void save()}
              />
            )}
            {onReset && <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" aria-label={zh ? `重置“${name}”的密码` : `Reset the password of ${name}`} onClick={onReset}>{zh ? '重置密码' : 'Reset password'}</button>}
            <small role="status">{said?.good && !changed ? said.text : ''}</small>
            {said && !said.good && <small className="xsf-bad" role="alert">{said.text}</small>}
          </>
        )}
      </Cell>
    </li>
  );
}
