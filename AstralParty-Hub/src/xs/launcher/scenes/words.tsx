/* 收藏和成就两页都要写的话。 */

/** when：见 album.ts，可能只有日子。 */
export function whenText(when: string, zh: boolean): string {
  const [year, month, date, hour, minute] = when.split(/[- :]/).map(Number);
  if (zh) return [`${year} 年 ${month} 月 ${date} 日`, when.slice(11)].filter(Boolean).join(' ');
  return new Date(year, month - 1, date, hour ?? 0, minute ?? 0).toLocaleString('en-US', { dateStyle: 'long', timeStyle: hour === undefined ? undefined : 'short' });
}

/** 标题一行放不下时，从逗号后面换行。 */
export const Halved = ({ head, tail }: { head: string; tail: string }) => (
  <>
    <span className="xs-scene-half">{head}</span>
    <span className="xs-scene-half">{tail}</span>
  </>
);
