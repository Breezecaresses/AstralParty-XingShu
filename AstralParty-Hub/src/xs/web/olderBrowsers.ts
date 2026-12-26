/**
 * 旧一点的浏览器（iOS 15、几年前的手机内核）没有的几个接口。读取模组清单和账号时要用，没有的话永远读不到。
 * 只给网页用：启动器自带的内核够新。浏览器自己有的就用它自己的。
 */
if (typeof AbortSignal === 'function') {
  const signals = AbortSignal as unknown as {
    timeout?: (ms: number) => AbortSignal;
    any?: (list: Iterable<AbortSignal>) => AbortSignal;
  };

  signals.timeout ??= (ms) => {
    const stop = new AbortController();
    window.setTimeout(() => stop.abort(new DOMException('The operation timed out.', 'TimeoutError')), ms);
    return stop.signal;
  };

  signals.any ??= (list) => {
    const stop = new AbortController();
    for (const signal of list) {
      if (signal.aborted) {
        stop.abort(signal.reason);
        break;
      }
      signal.addEventListener('abort', () => stop.abort(signal.reason), { once: true, signal: stop.signal });
    }
    return stop.signal;
  };

  const each = AbortSignal.prototype as { aborted: boolean; reason?: unknown; throwIfAborted?: () => void };
  each.throwIfAborted ??= function (this: typeof each) {
    if (this.aborted) throw this.reason ?? new DOMException('The operation was aborted.', 'AbortError');
  };
}

export {};
