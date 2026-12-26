/** 管理后台的五格，和地址里的 ?tab= 怎么对上。只有计算，好写测试。 */

export type TabId = 'overview' | 'queue' | 'credit' | 'users' | 'mods';

/** 名字沿用旧网页的：别处写着的 /admin?tab=queue 照样有效。 */
export const TABS: ReadonlyArray<{ id: TabId; zh: string; en: string }> = [
  { id: 'overview', zh: '数据总览', en: 'Overview' },
  { id: 'queue', zh: '审核队列', en: 'Reviews' },
  { id: 'credit', zh: '信誉审核', en: 'Conduct' },
  { id: 'users', zh: '注册用户', en: 'Users' },
  { id: 'mods', zh: '全站模组', en: 'All mods' },
];

/** 现在是哪一格。不写、写了不认识的，都是总览。 */
export function readTab(params: URLSearchParams): TabId {
  const asked = params.get('tab');
  return TABS.find(({ id }) => id === asked)?.id ?? 'overview';
}

/** 去另一格的地址。不认识的参数原样留着。 */
export function toTab(params: URLSearchParams, id: TabId): string {
  const next = new URLSearchParams(params);
  next.delete('tab');
  if (id !== 'overview') next.set('tab', id);
  const query = next.toString();
  return query && `?${query}`;
}
