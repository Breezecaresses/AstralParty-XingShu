import { useZh } from '../shell';
import { agoOf } from './when';

/** 多久以前。停在上面看准确的时间；没有时间的什么都不写。 */
export function Ago({ at }: { at: number }) {
  const zh = useZh();
  const date = new Date(at * 1000);
  return at > 0 && !Number.isNaN(date.getTime()) ? <time dateTime={date.toISOString()} title={date.toLocaleString()}>{agoOf(at, zh)}</time> : null;
}
