/** 一格算多少：1、2、5、10、20、50……最多的那个，画出来不超过 most 格。 */
export function unitOf(top: number, most: number): number {
  let unit = 1;
  for (let round = 0; top / unit > most; round += 1) unit *= round % 3 === 1 ? 2.5 : 2;
  return unit;
}
