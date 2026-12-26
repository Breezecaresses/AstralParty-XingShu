/** 没有读到统计的原因：limit 要等到 until（毫秒）才能再查，failed 是网络或服务器的问题。 */
export interface Trouble {
  kind: 'limit' | 'failed';
  until: number;
}

/** 读取用的 statsRequests.ts 只给一句中文，受限的那一句里写着还要等几秒。 */
export function troubleOf(error: unknown, now: number = Date.now()): Trouble {
  const seconds = /请在 (\d+) 秒后重试/u.exec(error instanceof Error ? error.message : '')?.[1];
  return seconds ? { kind: 'limit', until: now + Number(seconds) * 1000 } : { kind: 'failed', until: 0 };
}
