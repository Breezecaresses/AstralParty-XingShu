// The same library can contain seconds and milliseconds. Normalize only
// for comparison. Detail requests and replay keys use the original value.
export const matchMillis = (time: number) => time < 1e12 ? time * 1000 : time;

export function newestFirst<T extends { time: number }>(rows: readonly T[]): readonly T[] {
  for (let i = 1; i < rows.length; i++) {
    if (matchMillis(rows[i - 1].time) < matchMillis(rows[i].time)) {
      return [...rows].sort((a, b) => matchMillis(b.time) - matchMillis(a.time));
    }
  }
  return rows;
}
