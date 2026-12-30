import assert from 'node:assert/strict';
import { hasNews, mergedMine, withMine } from '../xs/feedback/facts.ts';
import { leftToAsk } from '../xs/launcher/feedback/news.ts';
import { escIsMine, firstStep, LIST, seedOf, stepBack, type Step } from '../xs/launcher/feedback/steps.ts';

// 1. 从哪一步开始，往回退到哪
{
  assert.deepEqual(firstStep(null), LIST);
  assert.deepEqual(firstStep({}), { at: 'write' }, '带着东西来的，哪怕是空的，也直接写');
  const one: Step = { at: 'one', row: { id: 'a', item: null } };
  assert.deepEqual(stepBack(one), LIST);
  assert.deepEqual(stepBack({ at: 'write' }), LIST, '直接来写的，也先退到清单');
  assert.equal(stepBack(LIST), null, '在清单上再退就是关掉');
}

// 2. Esc 归不归面板
{
  const plain = { dialog: false, prevented: false, composing: false, inside: true };
  assert.equal(escIsMine(plain), true);
  assert.equal(escIsMine({ ...plain, dialog: true }), false, '对话框开着，归对话框');
  assert.equal(escIsMine({ ...plain, prevented: true }), false, '菜单已经用掉了');
  assert.equal(escIsMine({ ...plain, composing: true }), false, '正在选字');
  assert.equal(escIsMine({ ...plain, inside: false }), false, '焦点在后面的页面里');
}

// 3. 替人先填上的
{
  assert.deepEqual(seedOf(null, '', ''), { platform: 'pc', mod: undefined, version: undefined });
  assert.deepEqual(seedOf(null, 'a', 'v1 / r2'), { platform: 'pc', mod: 'a', version: 'v1 / r2' }, '清单正按哪个模组筛，就先填哪个');
  assert.deepEqual(seedOf({ mod: 'system.launcher', kind: 'crash', version: 'v1' }, 'a', ''), { mod: 'system.launcher', kind: 'crash', platform: 'pc', version: 'v1' }, '带来的在前，版本没有读到就用带来的');
  assert.equal(seedOf({ version: 'v1' }, '', 'v1 / r2').version, 'v1 / r2', '读到的比带来的全');
  assert.equal(seedOf(null, '', 'x'.repeat(60)).version?.length, 48, '不超过那一格的上限');
}

// 4. 有没有新进展：清单里有的不再问，已经了结的不单独去问
{
  const item = (id: string, more = {}) => ({ id, title: id, createdAt: 1, status: 'open', repliedAt: 0, ...more }) as Parameters<typeof withMine>[1];
  const mine = [item('a'), item('b', { status: 'investigating' }), item('c', { status: 'resolved' }), item('d', { status: 'closed' })].reduce(withMine, []);
  assert.deepEqual(leftToAsk(mine, []).map(({ id }) => id), ['b', 'a']);
  assert.deepEqual(leftToAsk(mine, [{ id: 'a' }, { id: '别人的' }]).map(({ id }) => id), ['b']);
  assert.deepEqual(leftToAsk([], [{ id: 'a' }]), []);
  assert.equal(mine.some(hasNews), false);
  assert.equal(mergedMine(mine, [item('a', { repliedAt: 9 })]).some(hasNews), true, '读到新回复，小猫要亮');
}

console.log('launcher feedback panel: ok');
