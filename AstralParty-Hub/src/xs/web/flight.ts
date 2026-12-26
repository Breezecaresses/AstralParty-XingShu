import { useViewTransitionState } from 'react-router-dom';

/**
 * 点开一个模组，它的图会直接飞到介绍页上；返回时再飞回来。
 * 浏览器要求同一时刻只有一个东西叫这个名字，而同一个模组的图可能在棋盘中间和清单旁边各有一张，
 * 所以记下去的是哪一页、从哪儿点的。
 */
let flight = { to: '', from: '' };

/** 点下去的时候写。旁边没有图可以飞的，就不用写。 */
export const setFlight = (to: string, from = '') => {
  flight = { to, from };
};

/** 这一处的图现在要不要飞：正往这个地址去，或者正从它那里回来。介绍页上的那张不用写 from。 */
export function useFlying(to: string, from = ''): boolean {
  const moving = useViewTransitionState(to);
  return moving && to !== '' && flight.to === to && (!from || flight.from === from);
}
