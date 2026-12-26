/** 画排行图用得到的颜色和字体，都是 tokens.css、web.css 和 stats.css 里的变量。 */
const NAMES = [
  '--xs-bg', '--xs-surface', '--xs-raised', '--xs-tile', '--xs-line', '--xs-outline', '--xs-text', '--xs-text-2', '--xs-text-3', '--xs-pink', '--xs-yellow',
  '--xs-font-serif', '--xs-font-sans', '--xsw-piece-side', '--side',
] as const;
export type Look = Record<(typeof NAMES)[number], string>;

/** at 这个元素现在的颜色和字体：网页是夜间的，图也是夜间的。按下的时候就要读好，图过一会儿才画，那时可能已经换了页。 */
export function lookAt(at: Element): Look {
  const style = getComputedStyle(at);
  return Object.fromEntries(NAMES.map((name) => [name, style.getPropertyValue(name).trim()])) as Look;
}
