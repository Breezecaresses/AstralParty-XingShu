import { useZh } from '../web/shell';

/** 自己写的这一条有新进展，还没有看过。 */
export function NewDot() {
  const zh = useZh();
  return <em className="xsws-new"><b className="xs-sr">{zh ? '有新进展' : 'New progress'}</b></em>;
}
