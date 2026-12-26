import { Small } from '../web/figures/Figure';
import { foePicture, useCast, type Actor } from './cast';

/** 一个人的小人，写在名字前面。名字在旁边，这里不念。 */
export function Face({ of }: { of: Actor }) {
  return (
    <span className="xs-replay-face" aria-hidden="true">
      {of.picture ? <Small picture={of.picture} /> : <b>{of.sign}</b>}
      {of.mark && <i>{of.mark}</i>}
    </span>
  );
}

/** 站在小方块上的人：表格每一行的开头、四个人的状态。 */
export function Stand({ of }: { of: Actor }) {
  return (
    <span className="xs-tile xs-replay-stand" data-sign={!of.picture || undefined} aria-hidden="true">
      {of.picture ? <Small picture={of.picture} /> : of.sign}
      {of.mark && <i>{of.mark}</i>}
    </span>
  );
}

/** 小人加名字。 */
export function Who({ id }: { id: string }) {
  const one = useCast()(id);
  return (
    <span className="xs-replay-who">
      <Face of={one} />
      <b>{one.name}</b>
    </span>
  );
}

/** 一只怪物的像素头像。 */
export function Foe({ foe }: { foe: { heroId?: number | string; name: string } }) {
  const picture = foePicture(foe);
  return (
    <span className="xs-replay-face" aria-hidden="true">
      {picture ? <Small picture={picture} /> : <b>怪</b>}
    </span>
  );
}
