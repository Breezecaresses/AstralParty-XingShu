/** 六个面上的点：九宫格里的第几格。 */
const PIPS: Record<number, readonly number[]> = { 0: [], 1: [4], 2: [2, 6], 3: [2, 4, 6], 4: [0, 2, 6, 8], 5: [0, 2, 4, 6, 8], 6: [0, 2, 3, 5, 6, 8] };
const AT = [25.5, 50, 74.5];

/** 骰子朝上那一面的点。0 是一个点都没有。 */
export function Pips({ n }: { n: number }) {
  return PIPS[n].map((i) => <b key={i} style={{ left: `${AT[i % 3]}%`, top: `${AT[Math.floor(i / 3)]}%` }} />);
}
