import { sameSnapshot, serialRefresh } from '../../../shared/serialRefresh.ts';
import type { BridgeConnectionState, BridgeLogEntry } from '../../../shared/types/index.ts';

type Snapshot = BridgeConnectionState | null;
type Probe = {
  started: number;
  previous: Set<string>;
  message: string;
  sent?: { id: string; timestamp: number };
  timer: ReturnType<typeof setTimeout>;
  resolve: (elapsed: number | null) => void;
};

// 每次 IPC 都会给出新对象。日志没变时保留整个列表，滚动更新时只替换实际变化的行。
function reuseLog(before: BridgeLogEntry[], next: BridgeLogEntry[]) {
  if (!before.length) return next.length ? next : before;
  if (sameSnapshot(before, next)) return before;
  const byId = new Map(before.map((row) => [row.id, row]));
  return next.map((row) => {
    const old = byId.get(row.id);
    return old && sameSnapshot(old, row) ? old : row;
  });
}

function requestId(entry: BridgeLogEntry, event: string, message?: string): string {
  try {
    const { requestId, payload } = JSON.parse(entry.rawJson) as {
      requestId?: unknown;
      payload?: { eventName?: string; message?: string };
    };
    // 老日志只记编号。带明细时还要排除反向测试的自动回执和其他窗口的消息。
    if (payload?.eventName && payload.eventName !== event) return '';
    if (message !== undefined && typeof payload?.message === 'string' && payload.message !== message) return '';
    return typeof requestId === 'string' ? requestId : '';
  } catch {
    return '';
  }
}

// 发送接口没有返回编号。只在本次操作后出现的新测试消息里，按收发两端的编号核对。
function answerTime(messages: BridgeLogEntry[], test: Probe): number | null {
  if (!test.sent) {
    for (const row of messages) {
      if (row.messageType !== 'TEST_EVENT' || row.direction !== 'OUT' || row.timestamp < test.started || test.previous.has(row.id)) continue;
      const id = requestId(row, 'PING_TEST', test.message);
      if (!id) continue;
      test.sent = { id, timestamp: row.timestamp };
      break;
    }
  }
  // 只等这条回执。即使发送行已滚出日志，后到的回复仍能核对。
  const sent = test.sent;
  if (!sent) return null;
  const answer = messages.find((row) => row.messageType === 'TEST_EVENT' && row.direction === 'IN'
    && row.timestamp >= sent.timestamp && !test.previous.has(row.id) && requestId(row, 'PING_TEST_ACK') === sent.id);
  return answer ? answer.timestamp - sent.timestamp : null;
}

/** 自动更新、清空后的重读和测试消息共用一条串行读取。离页后清理等待，不再发起 IPC。 */
export function bridgeRefresh(
  read: () => Promise<Snapshot>,
  receive: (snapshot: Snapshot) => void,
  page?: EventTarget & { readonly hidden: boolean },
) {
  let live = true;
  let manual = false;
  let stopped = false;
  let reading = false;
  let messages: BridgeLogEntry[] = [];
  let test: Probe | undefined;
  let poll: ReturnType<typeof serialRefresh> | undefined;
  const needed = () => live || manual || Boolean(test);

  function rest() {
    if (reading || needed()) return;
    poll?.stop();
    poll = undefined;
  }

  function finish(elapsed: number | null) {
    if (!test) return;
    clearTimeout(test.timer);
    test.resolve(elapsed);
    test = undefined;
    rest();
  }

  async function load(current: () => boolean) {
    reading = true;
    const next = await read().catch(() => null);
    reading = false;
    if (!current() || !needed()) return rest();
    manual = false;
    if (next) messages = reuseLog(messages, next.recentMessages ?? []);
    receive(next ? { ...next, recentMessages: messages } : null);
    if (next && test) {
      const elapsed = answerTime(messages, test);
      if (elapsed !== null) finish(elapsed);
    }
    rest();
  }

  function wake(delay = 0) {
    if (stopped) return;
    if (poll) poll.refresh(delay);
    // 发完测试切回游戏时仍等这一次回执，最长 5 秒。普通状态刷新照常在后台暂停。
    else poll = serialRefresh(load, () => test ? 250 : 1500, page, delay, () => Boolean(test));
  }

  wake();
  return {
    setLive(enabled: boolean) {
      if (stopped || enabled === live) return;
      live = enabled;
      if (enabled) wake();
      else rest();
    },
    refresh() {
      if (stopped) return;
      manual = true;
      wake();
    },
    waitForAnswer(started: number, before: readonly BridgeLogEntry[], message: string): Promise<number | null> {
      if (stopped) return Promise.resolve(null);
      finish(null);
      return new Promise((resolve) => {
        test = {
          started, message, previous: new Set(before.map((row) => row.id)), resolve,
          timer: setTimeout(() => finish(null), 5000),
        };
        wake(250);
      });
    },
    stop() {
      stopped = true;
      poll?.stop();
      poll = undefined;
      finish(null);
    },
  };
}
