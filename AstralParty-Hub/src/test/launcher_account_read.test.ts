/**
 * “游戏账号”页读到一半时登录变了，要重读，不能停在“正在读取”。
 */
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { readSettled } from '../xs/launcher/account/readSettled.ts';

let login = 1;
let reads = 0;
const session = () => login;
const cancelled = () => new DOMException('Cloud session changed', 'AbortError');

// 1. 登录没变，读一次就交出去。
assert.equal(await readSettled(session, async () => `第 ${++reads} 份`), '第 1 份');

// 2. 读到一半登录变了：第一份说的是上一个人，不用，交出重读的那一份。
reads = 0;
assert.equal(
  await readSettled(session, async () => {
    reads += 1;
    if (reads === 1) login += 1;
    return `第 ${reads} 份`;
  }),
  '第 2 份',
);

// 3. 变的时候正在读的那一次会被取消，也一样重读。只收到“已取消”、登录编号没变的也算。
for (const change of [1, 0]) {
  reads = 0;
  assert.equal(
    await readSettled(session, async () => {
      reads += 1;
      if (reads === 1) {
        login += change;
        throw cancelled();
      }
      return `第 ${reads} 份`;
    }),
    '第 2 份',
  );
}

// 4. 登录没变、真的读不出来：马上报出原因，不反复去试。
reads = 0;
await assert.rejects(
  readSettled(session, async () => {
    reads += 1;
    throw Object.assign(new Error('登录已过期'), { code: 'ACCOUNT_LOGIN_EXPIRED' });
  }),
  { code: 'ACCOUNT_LOGIN_EXPIRED' },
);
assert.equal(reads, 1);

// 5. 一直在变也会停下来，不会没完没了。
reads = 0;
assert.equal(
  await readSettled(session, async () => {
    login += 1;
    return ++reads;
  }, 3),
  3,
);
reads = 0;
await assert.rejects(
  readSettled(session, async () => {
    reads += 1;
    throw cancelled();
  }, 3),
  { name: 'AbortError' },
);
assert.equal(reads, 3);

// 6. 页面真的是这样读的，没有“变了就直接不管”的老写法。
const hook = readFileSync(new URL('../xs/launcher/account/useCloudLogin.ts', import.meta.url), 'utf8');
assert.ok(hook.includes('await readSettled('));
assert.ok(!/!== profileRequests\.privateSession\) return/.test(hook));

console.log('game account read: PASS');
