import { platformSessionGeneration } from '../../shared/platformAccountClient.ts';

/** 前一件最多做这么久。网络卡住、一直没有答复的，后面的不陪着等。 */
const WAIT = 30_000;

/** 每条队里排在最后的一件：什么时候轮到它，什么时候做完。 */
const lines = new Map<string, { start: Promise<void>; job: Promise<unknown> }>();

const settled = (job: Promise<unknown>, wait: number) =>
  new Promise<void>((done) => {
    const timer = setTimeout(done, wait);
    void job.catch(() => {}).then(() => {
      clearTimeout(timer);
      done();
    });
  });

/**
 * 同一条队里的事一件一件做，上一件做完了，不管成没成功，才开始下一件：
 * 服务器每次收的、送回的都是一整份，同时做的话，后到的那一份会把先存好的盖掉。
 * 轮到时已经换了账号的不做：接口用的是发出那一刻的登录，会存到别人名下。
 */
export function inTurn<T>(line: string, job: () => Promise<T>, wait = WAIT): Promise<T> {
  const asked = platformSessionGeneration();
  // 前一件自己可能也还在排着：从轮到它的那一刻算起，不然排第三的会和它同时开始。
  const before = lines.get(line);
  const start = before ? before.start.then(() => settled(before.job, wait)) : Promise.resolve();
  const next = start.then(() => {
    if (platformSessionGeneration() !== asked) throw new Error('账号已切换，已忽略过期请求。');
    return job();
  });
  const over = () => {
    if (lines.get(line)?.job === next) lines.delete(line);
  };
  lines.set(line, { start, job: next });
  next.then(over, over);
  return next;
}
