/** 网页上的“在启动器里安装”和“下载文件”：哪些装得了，点了以后怎么知道启动器有没有打开，什么时候要问“要离开吗”，下载完怎么装。 */
import assert from 'node:assert/strict';

/** 只够这几份代码用的窗口和页面。 */
class Page extends EventTarget {
  asked: string[] = [];
  focused = true;
  /** 浏览器打开 xingshu:// 之前，也会先问“要离开吗”。 */
  location = Object.defineProperty({}, 'href', { set: (to: string) => this.asked.push(`${to}${this.leave() ? '（先问了）' : ''}`) }) as { href: string };
  setTimeout = setTimeout;
  clearTimeout = clearTimeout;
  hasFocus = () => this.focused;
  /** 现在离开这一页，会不会先问。 */
  leave() {
    const event = new Event('beforeunload', { cancelable: true });
    this.dispatchEvent(event);
    return event.defaultPrevented;
  }
}
const page = new Page();
Object.assign(globalThis, { window: page, document: page });
const { canInstall, installableOf, leftWithin, onApple, onPhone, openInLauncher } = await import('../xs/web/install.ts');
const { goOut, guard, guarded } = await import('../xs/web/leaving.ts');
const { cancelDownload, failedText, howToInstall, startDownload } = await import('../xs/web/downloads.ts');
const soon = (ms: number) => new Promise((done) => setTimeout(done, ms));

// 1. 官方模组、有站内文件的装得了；只有外部链接的、编号认不出来的装不了
const of = (id: string, downloadUrl: string | null, ref = 'some-mod') => canInstall({ id, ref, downloadUrl });
assert.deepEqual([of('xingshu.launcher.hand-monitor', null), of('local.1', '/api/workshop/mods/1/download'), of('local.1', 'https://example.test/a.zip'), of('local.1', '//example.test/a.zip'), of('local.1', null), of('local.1', '/api/x', '../x')], [true, true, false, false, false, false]);
const item = { id: 'local.1', slug: 'some-mod', version: '1.2.0', downloadUrl: '/api/x', installKind: 'xspkg', status: 'approved' } as unknown as Parameters<typeof installableOf>[0];
assert.deepEqual(installableOf(item, '名字'), { ref: 'some-mod', name: '名字', turnsOn: false }, '不带版本：装哪一份由启动器照渠道挑');
assert.equal(installableOf({ ...item, slug: '' }, '名字')?.ref, 'local.1');
assert.equal(installableOf({ ...item, id: 'xingshu.launcher.original-artwork', downloadUrl: '', installKind: 'native_config' }, '名字')?.turnsOn, true);
assert.equal(installableOf({ ...item, downloadUrl: '' }, '名字'), null);
assert.ok(installableOf({ ...item, status: 'approved' }, '名字'));
for (const status of ['pending', 'rejected', 'unpublished', 'draft']) assert.equal(installableOf({ ...item, status }, '名字'), null, '没有上架的，启动器里也没有');

// 2. 启动器到了前面，网页会失去焦点；一直没有，就当作没有打开
const mod = installableOf(item, '名字')!;
const opened = openInLauncher(mod, 5000);
setTimeout(() => page.dispatchEvent(new Event('blur')), 20);
const before = performance.now();
assert.equal(await opened, true);
assert.ok(performance.now() - before < 2500, '失去焦点以后马上就知道，不用等满');
assert.equal(await openInLauncher(mod, 30), false);
page.focused = false;
assert.equal(await openInLauncher(mod, 30), true, '本来就不在前面的，看不出来，不说没打开');
page.focused = true;
assert.deepEqual(new Set(page.asked), new Set(['xingshu://mod/some-mod']));
// 不想等了，就当作没有离开
const stop = new AbortController();
const waiting = leftWithin(5000, stop.signal);
stop.abort();
assert.equal(await waiting, false);

// 3. 正在下载、有没保存的内容，离开前要问；打开启动器、写邮件不问，之后照旧要问
assert.equal(page.leave(), false);
guard('download', true);
guard('manage', true);
assert.equal(page.leave(), true);
page.asked = [];
await openInLauncher(mod, 10);
assert.deepEqual(page.asked, ['xingshu://mod/some-mod']);
await soon(420);
assert.equal(page.leave(), true);
guard('download', false);
assert.equal(page.leave(), true, '还有没保存的内容');
guard('manage', false);
assert.equal(page.leave(), false);
goOut(() => {});
guard('download', true);
await soon(420);
assert.equal(page.leave(), true);
guard('download', false);
await soon(10);
assert.equal(page.leave(), false);
// 两处一起在提交：都做完了才不问，没有成功的也算做完
const sending = [guarded(() => soon(15)), guarded(() => soon(40).then(() => Promise.reject(new Error('没有成功'))))];
assert.equal(page.leave(), true);
await sending[0];
assert.equal(page.leave(), true);
await assert.rejects(sending[1], /没有成功/);
assert.equal(page.leave(), false);

// 4. 下载：连点两下，第二下不会把刚开始的取消掉；存好了就算完，不等服务器记次数
const calls: string[] = [];
const kept = { saved: 0, dropped: 0 };
let send = () => {};
let answer = () => {};
Object.assign(page, {
  showSaveFilePicker: async () => ({ createWritable: async () => ({ write: async () => {}, close: async () => { kept.saved += 1; }, abort: async () => { kept.dropped += 1; } }) }),
});
globalThis.fetch = (async (url: string, init?: RequestInit) => {
  calls.push(`${init?.method ?? 'GET'} ${url}`);
  if (url.endsWith('/download-complete')) {
    await new Promise<void>((done) => { answer = done; });
    return new Response(JSON.stringify({ counted: true, downloads: 8, versionDownloads: 3 }));
  }
  const body = new ReadableStream({
    start(stream) {
      init?.signal?.addEventListener('abort', () => stream.error(new DOMException('', 'AbortError')));
      send = () => { stream.enqueue(new Uint8Array(4)); stream.close(); };
    },
  });
  return new Response(body, { headers: { 'Content-Length': '4' } });
}) as typeof fetch;
const counted: unknown[] = [];
const big = { key: 'k', modId: 'local.1', modName: '名字', to: '/mod/some-mod', url: '/api/workshop/mods/1/download', fileName: 'a.zip', bytes: 64 * 1024 * 1024, device: 'pc' as const, onCount: (...now: unknown[]) => counted.push(now) };
// 隔多久算“过了一会儿”，由这里拨表，电脑忙的时候也一样
let clock = performance.now();
performance.now = () => clock;
const first = startDownload(big);
await soon(20);
cancelDownload();
await startDownload({ ...big, url: '/api/another' });
send();
await first;
assert.deepEqual([kept, page.leave(), counted.length], [{ saved: 1, dropped: 0 }, false, 0], '第二下没有取消，也没有另下一个；次数还没有回来，已经算下载完');
assert.deepEqual(calls, ['GET /api/workshop/mods/1/download', 'POST /api/workshop/mods/local.1/download-complete']);
answer();
await soon(20);
assert.deepEqual(counted, [[8, 3]]);
// 过了一会儿再点，是真的要取消；等着审核的文件不计次数
const second = startDownload({ ...big, review: true });
await soon(20);
clock += 650;
assert.equal(page.leave(), true);
cancelDownload();
await second;
assert.deepEqual([kept, page.leave()], [{ saved: 1, dropped: 1 }, false]);
const third = startDownload({ ...big, review: true });
await soon(20);
send();
await third;
assert.equal(calls.filter((call) => call.startsWith('POST')).length, 1);
assert.equal(failedText(new TypeError('Failed to fetch'), true), '没有下载成功。网络中断了，请检查网络后再试。');
assert.equal(failedText(new Error('下载失败 (404)'), false), 'The download failed. The file is no longer there.');
assert.equal(failedText(new Error('这个版本正在审核'), true), '没有下载成功。这个版本正在审核');
assert.equal(failedText(new Error('这个版本正在审核'), false), 'The download failed. Try again later.', '英文界面里不出现中文');

// 大文件下载期间登录、切换后又切回。模拟平台和文件请求，账号仅存在测试进程中。
const accounts = await import('../shared/platformAccountClient.ts');
const normalFetch = globalThis.fetch;
const auth: Array<string | null> = [];
globalThis.fetch = async (input, init) => {
  if (String(input) === '/api/platform/login') {
    const { username } = JSON.parse(String(init?.body));
    return Response.json({ token: 'mock-' + username, user: { id: username, username } });
  }
  auth.push(new Headers(init?.headers).get('Authorization'));
  return normalFetch(input, init);
};
const login = (username: string) => accounts.loginPlatformAccount({ username, password: 'synthetic-only', rememberLogin: false });
const tick = () => new Promise<void>((done) => setImmediate(done));
const guest = startDownload(big);
await tick();
await login('A');
send();
await guest;
assert.deepEqual(auth, [null], '不能用刚刚登录的账号上报之前开始的下载');
const a = startDownload(big);
await tick();
send();
await a;
assert.deepEqual(auth.slice(1), ['Bearer mock-A', 'Bearer mock-A']);
await login('B');
await login('A');
answer();
await tick();
assert.deepEqual(counted, [[8, 3]], '切回同一个账号后也不写入旧回执');
const external = startDownload({ ...big, url: 'https://example.test/fixture.zip' });
await tick();
send();
await external;
answer();
await tick();
assert.deepEqual(auth.slice(3), [null, null], '站外下载和对应的回执不附登录凭据');
assert.deepEqual(counted, [[8, 3], [8, 3]]);
assert.equal(kept.saved, 5);
assert.equal(page.leave(), false);
globalThis.fetch = normalFetch;

// 5. 怎么安装：看文件是给什么设备的，也看现在用的是什么设备
const using = (userAgent: string, maxTouchPoints = 0) => {
  Object.defineProperty(globalThis, 'navigator', { value: { userAgent, maxTouchPoints }, configurable: true });
  return [onPhone(), onApple()];
};
const said = () => (['pc', 'phone', 'both'] as const).map((device) => howToInstall(device, true).slice(0, 9));
assert.deepEqual(using('Mozilla/5.0 (Windows NT 10.0; Win64; x64)'), [false, false]);
assert.deepEqual(said(), ['把文件拖进星枢启动', '把文件传到安卓手机', '把文件拖进星枢启动']);
assert.deepEqual(using('Mozilla/5.0 (Linux; Android 14; Pixel 8) Mobile', 5), [true, false]);
assert.deepEqual(said(), ['这是电脑版文件，请', '在安卓启动器的“模', '在安卓启动器的“模']);
assert.deepEqual(using('Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) Mobile/15E148', 5), [true, true]);
assert.deepEqual(said(), ['这是电脑版文件，请', '把文件传到安卓手机', '请在 Window']);
assert.deepEqual(using('Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)', 5), [true, true], 'iPad 自称是苹果电脑');
assert.deepEqual(using('Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)'), [false, false]);

console.log('web_install ok');
