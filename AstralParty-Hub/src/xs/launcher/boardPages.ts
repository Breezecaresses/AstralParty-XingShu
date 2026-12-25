/**
 * 主页的模组棋盘一页放不下时，分成几页。同一类的尽量放在一起：这一页剩下的地方不够放一整类，就从下一页开始放。
 * 一类多到一页怎么都放不下的，反正要拆开，这一页还空着一半以上时就接着往下放。
 * 每页留出两格，给“上一页”“下一页”和最后的“浏览工坊”。
 *
 * @param size 一页一共有几格
 */
export function intoPages<T>(groups: T[][], size: number): T[][] {
  const all = groups.flat();
  if (all.length < size) return [all];
  const room = size - 2;
  const pages: T[][] = [[]];
  for (const group of groups) {
    const used = pages[pages.length - 1].length;
    if (used > 0 && used + group.length > room && (group.length <= room || used * 2 > room)) pages.push([]);
    for (const item of group) {
      if (pages[pages.length - 1].length === room) pages.push([]);
      pages[pages.length - 1].push(item);
    }
  }
  return pages;
}
