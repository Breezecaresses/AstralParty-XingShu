import assert from 'node:assert/strict';
import { mock } from 'node:test';
import { downloadWorkshopModWithVerification as download } from '../shared/workshopClient.ts';

const MiB = 1024 * 1024;
const original = new Map<string, PropertyDescriptor | undefined>();
function assign(name: string, value: unknown) {
  if (!original.has(name)) original.set(name, Object.getOwnPropertyDescriptor(globalThis, name));
  Object.defineProperty(globalThis, name, { value, writable: true, configurable: true });
}

const NativeBlob = Blob;
let captured: Blob | undefined;
let biggest = 0, selected = 0, saved = 0, receipts = 0, revoked = 0, fetched = 0;
const written: Uint8Array[] = [];
let closes = 0, aborts = 0, cancels = 0, releases = 0;
let failWrite = false, failClose = false;
let duringWrite = () => {};
let reply: () => Promise<Response>;
const success = { modId: 'm', urlOrPath: '/api/workshop/file', fileName: 'mod.zip' };
const disk = { ...success, expectedBytes: 64 * MiB };
const writable = {
  async write(data: Uint8Array) {
    if (failWrite) throw Error('disk');
    await Promise.resolve();
    written.push(data.slice());
    duringWrite();
  },
  async close() { closes++; if (failClose) throw Error('close'); },
  async abort() { aborts++; },
};
const picker = async () => { selected++; return { createWritable: async () => writable }; };
function stream(bytes: Uint8Array, block: number, header = bytes.byteLength, onEnd?: () => void) {
  let index = 0;
  reply = async () => ({
    ok: true, headers: new Headers(header ? { 'Content-Length': String(header) } : {}),
    body: { getReader: () => ({
      read: async () => {
        if (index >= bytes.byteLength) { onEnd?.(); return { done: true }; }
        const start = index;
        index += block;
        return { done: false, value: bytes.subarray(start, index) };
      },
      cancel: async () => { cancels++; },
      releaseLock: () => { releases++; },
    }) },
  }) as unknown as Response;
}
const oneShot = (load: () => Promise<ArrayBuffer>) => {
  reply = async () => ({ ok: true, body: null, headers: new Headers(), arrayBuffer: load }) as Response;
};
function reset() {
  written.length = 0;
  closes = aborts = cancels = releases = receipts = biggest = saved = 0;
  failWrite = failClose = false;
  captured = undefined;
  duringWrite = () => {};
}
const objectUrl = URL.createObjectURL, revoke = URL.revokeObjectURL;
const bytes = Uint8Array.from({ length: 5 * MiB + 13 }, (_, n) => n % 239);

mock.timers.enable({ apis: ['setTimeout'] });
try {
  assign('window', { showSaveFilePicker: picker });
  assign('document', {
    body: { appendChild() {}, removeChild() {} },
    createElement() { return { style: {}, click() { saved++; } }; },
  });
  assign('Blob', class extends NativeBlob {
    constructor(parts: BlobPart[] = [], options?: BlobPropertyBag) {
      super(parts, options);
      let raw = 0;
      for (const part of parts) if (ArrayBuffer.isView(part)) raw += part.byteLength;
      biggest = Math.max(raw, biggest);
    }
  });
  URL.createObjectURL = (data) => { captured = data as Blob; return 'blob:local'; };
  URL.revokeObjectURL = () => { revoked++; };
  assign('fetch', async (url: string, opts?: RequestInit) => {
    if (url.endsWith('/download-complete')) {
      assert.ok(JSON.parse(String(opts?.body)).bytesReceived > 0);
      receipts++;
      return Response.json({ counted: true, downloads: 17 });
    }
    fetched++;
    return reply();
  });

  // 取消恰好发生在最后一次 read() 期间，不能再保存或上报。
  const leaving = new AbortController();
  stream(bytes, 64 * 1024, bytes.length, () => leaving.abort());
  const end = await download({ ...disk, signal: leaving.signal });
  console.log('Late cancellation:', end.cancelled, 'close:', closes, 'receipts:', receipts);
  assert.equal(end.cancelled, true);
  assert.equal(closes + receipts, 0);
  assert.equal(aborts, 1);
  assert.equal(cancels, 1);
  assert.equal(releases, 1);

  // 旧环境可能在 abort 后没有让已发出的 read 结束。主动取消流，避免下一次下载一直等。
  reset();
  const slow = new AbortController();
  const entered = Promise.withResolvers<void>();
  const pending = Promise.withResolvers<{ done: true }>();
  reply = async () => ({
    ok: true, headers: new Headers(), body: { getReader: () => ({
      read() { entered.resolve(); return pending.promise; },
      async cancel() { cancels++; pending.resolve({ done: true }); },
      releaseLock() { releases++; },
    }) },
  }) as unknown as Response;
  const active = download({ ...disk, signal: slow.signal });
  await entered.promise;
  slow.abort();
  await Promise.resolve();
  assert.equal(cancels, 1);
  assert.equal((await active).cancelled, true);
  assert.equal(aborts, 1);
  assert.equal(releases, 1);
  assert.equal(receipts, 0);

  // 真实的流会先结束 read，再等待底层连接清理。后者迟迟未返回，也要能开始下一次下载。
  reset();
  const pulling = Promise.withResolvers<void>();
  const background = Promise.withResolvers<void>();
  const waiting = new ReadableStream<Uint8Array>({
    pull() { pulling.resolve(); },
    cancel() { return background.promise; },
  }, { highWaterMark: 0 });
  reply = async () => new Response(waiting);
  const abort = new AbortController();
  let returned = false;
  const stopped = download({ ...disk, signal: abort.signal }).then((result) => {
    returned = result.cancelled;
  });
  await pulling.promise;
  abort.abort();
  await new Promise<void>((done) => setImmediate(done));
  assert.equal(returned, true);
  assert.equal(waiting.locked, false);
  assert.equal(aborts, 1);
  assert.equal(closes + receipts, 0);
  background.reject(Error('slow transport cleanup'));
  await stopped;

  reset();
  oneShot(async () => { throw Error('offline'); });
  await assert.rejects(() => download(disk), /offline/);
  assert.equal(aborts, 1);
  assert.equal(closes + receipts, 0);

  reset();
  const events: Array<number | null> = [];
  stream(bytes, 4093);
  const completed = await download({ ...disk, onProgress(v) { events.push(v.percent); } });
  assert.equal(completed.completed, true);
  assert.equal(completed.bytesReceived, bytes.length);
  assert.equal(completed.downloads, 17);
  assert.equal(closes, 1);
  assert.equal(receipts, 1);
  assert.equal(aborts + cancels, 0);
  assert.equal(releases, 1);
  assert.equal(events[0], 0);
  assert.equal(events.at(-1), 100);
  assert.deepEqual(new Uint8Array(Buffer.concat(written)), bytes);
  console.log('Tiny chunks:', Math.ceil(bytes.length / 4093), 'disk writes:', written.length);
  assert.ok(written.length < 24);

  for (const size of [1, 257, 65_536, 262_144, 262_145, 1_048_579]) {
    reset();
    const data = size === 1 ? bytes.slice(0, 1003) : bytes;
    stream(data, size);
    const outcome = await download({ ...disk, countCompletion: false });
    assert.equal(outcome.completed, true);
    assert.deepEqual(new Uint8Array(Buffer.concat(written)), data);
    assert.equal(receipts, 0);
  }

  for (const fault of ['write', 'close', 'length', 'empty', 'http', 'fetch', 'lock']) {
    reset();
    failWrite = fault === 'write';
    failClose = fault === 'close';
    stream(fault === 'empty' ? new Uint8Array(0) : bytes, 4096, fault === 'length' ? bytes.length + 1 : bytes.length);
    if (fault === 'http') reply = async () => Response.json({ error: 'failed' }, { status: 500 });
    if (fault === 'fetch') reply = async () => { throw Error('fetch'); };
    if (fault === 'lock') reply = async () => ({ ok: true, headers: new Headers(), body: { getReader() { throw Error('locked'); } } }) as unknown as Response;
    await assert.rejects(() => download(disk));
    assert.equal(aborts, 1, fault);
    assert.equal(receipts, 0);
  }

  reset();
  let exhausted = false;
  stream(bytes, 262144, 1024, () => { exhausted = true; });
  await assert.rejects(() => download(disk), /未完整/);
  assert.equal(exhausted, false, '超出声明长度时不用继续读到结尾');
  assert.equal(aborts, 1);
  assert.equal(cancels, 1);
  assert.equal(written.length + receipts, 0);

  reset();
  const pause = new AbortController();
  duringWrite = () => pause.abort();
  stream(bytes.slice(0, 25), 25);
  assert.equal((await download({ ...disk, signal: pause.signal })).cancelled, true);
  assert.equal(aborts, 1);
  assert.equal(closes + receipts, 0);
  const before = [fetched, selected];
  assert.equal((await download({ ...disk, signal: pause.signal })).cancelled, true);
  assert.deepEqual([fetched, selected], before);
  assign('window', { showSaveFilePicker: async () => { throw new DOMException('cancelled', 'AbortError'); } });
  assert.equal((await download(disk)).cancelled, true);
  assert.deepEqual([fetched, selected], before);

  // 不支持直接写入时，分组生成 Blob。核对最后保存的每个字节和对象地址释放。
  reset();
  assign('window', {});
  stream(bytes, 16_391, 0);
  const progress: Array<number | null> = [];
  assert.equal((await download({ ...success, onProgress(v) { progress.push(v.percent); } })).completed, true);
  assert.equal(saved, 1);
  assert.equal(receipts, 1);
  assert.ok(progress.every((x) => x === null));
  assert.deepEqual(new Uint8Array(await captured!.arrayBuffer()), bytes);
  console.log('Blob max raw input:', biggest, 'total:', bytes.length);
  assert.ok(biggest <= 2 * MiB);
  mock.timers.tick(10_000);
  assert.equal(revoked, 1);

  reset();
  oneShot(async () => bytes.slice(0, 17).buffer);
  assert.equal((await download(success)).bytesReceived, 17);
  assert.equal(saved, 1);
  assert.equal(receipts, 1);
  reset();
  reply = async () => ({
    ok: true, body: {}, headers: new Headers(), arrayBuffer: async () => bytes.slice(0, 27).buffer,
  }) as Response;
  assert.equal((await download(success)).bytesReceived, 27, '旧环境没有 getReader，仍能下载');
  assert.equal(saved, 1);
  assert.equal(receipts, 1);
  reset();
  const cancelled = new AbortController();
  oneShot(async () => { cancelled.abort(); return bytes.slice(0, 11).buffer; });
  assert.equal((await download({ ...success, signal: cancelled.signal })).cancelled, true);
  assert.equal(saved + receipts, 0);

  // 缓存里整包一次到达，也应在拼接期间给取消事件处理时间。用可控时钟避免机器快慢影响结果。
  let time = 0;
  assign('performance', { now: () => time += 12 });
  for (const streamed of [true, false]) {
    reset();
    const interrupt = new AbortController();
    let turns = 0;
    assign('scheduler', { async yield() { turns++; interrupt.abort(); } });
    if (streamed) stream(bytes, bytes.length);
    else oneShot(async () => bytes.slice().buffer);
    const result = await download({ ...success, signal: interrupt.signal });
    assert.equal(result.cancelled, true);
    assert.equal(turns, 1);
    assert.equal(biggest, 2 * MiB);
    assert.equal(saved + receipts, 0);
    assert.equal(releases, Number(streamed));
  }
  console.log('PASS streaming and legacy downloads, progress, bytes, cancellation, errors and cleanup');
} finally {
  mock.timers.reset();
  URL.createObjectURL = objectUrl;
  URL.revokeObjectURL = revoke;
  for (const [name, descriptor] of original) {
    if (descriptor) Object.defineProperty(globalThis, name, descriptor);
    else Reflect.deleteProperty(globalThis, name);
  }
}
