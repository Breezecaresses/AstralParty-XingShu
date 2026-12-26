/** 账号页的六格，和地址里的 ?tab= 怎么对上。只有计算，好写测试。 */

export type TabId = 'profile' | 'game-bindings' | 'projects' | 'collections' | 'edit-profile' | 'settings';

/** 名字沿用旧网页的：收藏过的、别处写着的链接照样有效。 */
export const TABS: ReadonlyArray<{ id: TabId; zh: string; en: string }> = [
  { id: 'profile', zh: '战绩', en: 'Record' },
  { id: 'game-bindings', zh: '游戏账号', en: 'Game accounts' },
  { id: 'projects', zh: '我的模组', en: 'My mods' },
  { id: 'collections', zh: '收藏', en: 'Saved' },
  { id: 'edit-profile', zh: '资料', en: 'Profile' },
  { id: 'settings', zh: '设置', en: 'Settings' },
];

/** 只在一格里有用的参数，换一格时不带过去。 */
const LOCAL = ['tab', 'matches', 'binding', 'folder', 'q', 'category', 'tag', 'channel', 'sort', 'format'];

/** 现在是哪一格。不写、写了不认识的，都是战绩；旧的 game-data 是战绩里的对局清单。 */
export function readTab(params: URLSearchParams): { tab: TabId; matches: boolean } {
  const asked = params.get('tab');
  const tab = TABS.find(({ id }) => id === asked)?.id ?? 'profile';
  return { tab, matches: tab === 'profile' && (asked === 'game-data' || params.get('matches') === 'all') };
}

/** 去另一格的地址。不认识的参数原样留着。 */
export function toTab(params: URLSearchParams, id: TabId): string {
  const next = new URLSearchParams(params);
  for (const name of LOCAL) next.delete(name);
  if (id !== 'profile') next.set('tab', id);
  const query = next.toString();
  return query && `?${query}`;
}

/** 某一个游戏账号的战绩。地址里写着是哪一个：在新标签页里打开、刷新以后，看到的还是它。 */
export function toRecord(params: URLSearchParams, binding: string): string {
  const next = new URLSearchParams(toTab(params, 'profile'));
  next.set('binding', binding);
  return `?${next}`;
}
