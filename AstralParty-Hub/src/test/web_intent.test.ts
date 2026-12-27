import assert from 'node:assert/strict';
import { preloadOnIntent, preloadPage } from '../app/preload.ts';

const saved = new Map<string, PropertyDescriptor | undefined>();
class Link {
  origin = 'https://workshop.test';
  pathname = '/hub/mod/one';
  closest() { return this; }
}
const link = new Link();
const doc = Object.assign(new EventTarget(), { hidden: false });
const browser = { connection: { saveData: true }, onLine: true };
const point = (type = 'pointerover') => {
  const event = new Event(type);
  Object.defineProperty(event, 'target', { value: link });
  doc.dispatchEvent(event);
};

let pathReads = 0;
let mods = 0;
let stats = 0;
let loaders = 0;
try {
  for (const [k, value] of Object.entries({
    Element: Link, navigator: browser, document: doc, window: { location: { origin: link.origin } },
  })) {
    saved.set(k, Object.getOwnPropertyDescriptor(globalThis, k));
    Object.defineProperty(globalThis, k, { value, configurable: true });
  }
  const leave = preloadOnIntent({
    basename: '/hub',
    routes: [{
      get path() { pathReads++; return 'mod/:id'; },
      lazy: async () => { if (++mods === 1) throw new Error('暂时断网'); return {}; },
      loader: () => { loaders++; return null; },
    }, {
      path: 'stats', lazy: async () => { stats++; return {}; },
      loader: () => { loaders++; return null; },
    }],
  });
  point();
  assert.equal(mods, 0);
  browser.connection.saveData = false;
  point();
  await Promise.resolve();
  assert.equal(mods, 1);
  const once = pathReads;
  assert.ok(once > 0);
  point('focusin');
  assert.equal(mods, 2, '代码预取失败，仍可重试');
  for (let i = 0; i < 500; i++) point();
  assert.equal(pathReads, once);
  link.pathname = '/hub/stats';
  browser.connection.saveData = true;
  point();
  browser.connection.saveData = false;
  doc.hidden = true;
  preloadPage('/stats');
  doc.hidden = false;
  browser.onLine = false;
  point('touchstart');
  browser.onLine = true;
  link.origin = 'https://outside.test';
  point();
  assert.equal(stats, 0);
  link.origin = 'https://workshop.test';
  point('touchstart');
  assert.equal(stats, 1);
  preloadPage('/stats');
  assert.equal(stats, 1);
  for (let n = 0; n < 135; n++) preloadPage('/mod/' + n);
  link.pathname = '/hub/mod/one';
  const after = pathReads;
  point();
  assert.ok(pathReads > after, '切换很多地址后不永久保留早期匹配');
  assert.equal(mods, 2);
  assert.equal(loaders, 0, '悬停只取代码，不请求页面数据');
  leave();
  const stopped = pathReads;
  link.pathname = '/hub/mod/end';
  point();
  preloadPage('/mod/last');
  assert.equal(pathReads, stopped);
} finally {
  for (const [k, descriptor] of saved) {
    if (descriptor) Object.defineProperty(globalThis, k, descriptor);
    else Reflect.deleteProperty(globalThis, k);
  }
}
console.log('PASS intent cache, route retries, live save-data, keyboard, touch and cleanup');
