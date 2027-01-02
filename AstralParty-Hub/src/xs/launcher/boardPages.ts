/**
 * 主页的模组棋盘一页放不下时，分成几页：铺满一页再翻下一页，只有最后一页会有空格子。
 * 模组按分类的先后排，同一类的挨在一起；排到一页的末尾放不下时，剩下的接着排在下一页。
 *
 * 一页用几行：在不多翻一页的前提下，用最少的行数。行数少，格子就大，最后一页也不会只有孤零零的一两个。
 *
 * @param columns 一行几格
 * @param most 这个窗口一页最多放得下几行
 * @param least 一页至少几行
 */
export function intoPages<T>(groups: T[][], columns: number, most: number, least = 5): T[][] {
  const all = groups.flat();
  const pages = fill(all, columns * most);
  for (let rows = least; rows < most; rows++) {
    const fewer = fill(all, columns * rows);
    if (fewer.length === pages.length) return fewer;
  }
  return pages;
}

/** 第一页留一格给“下一页”，后面每页留两格：“上一页”，和“下一页”或者“浏览工坊”。只有一页时留一格给“浏览工坊”。 */
function fill<T>(all: T[], size: number): T[][] {
  const pages = [all.slice(0, size - 1)];
  for (let from = size - 1; from < all.length; from += size - 2) pages.push(all.slice(from, from + size - 2));
  return pages;
}
