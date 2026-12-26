/**
 * 从名场面、转账、筹码跳到“一步一步看”时，圈出来的是哪一段；编号怎么换回技能和卡牌的名字。
 */
import assert from 'node:assert/strict';
import { gameCatalog } from '../shared/gameLibrary.ts';
import type { ReplayStep } from '../shared/webCloudClient.ts';
import { focusAround, focusRange } from '../xs/replay/focus.ts';
import { plain, stepText } from '../xs/replay/stepText.ts';

const step = (kind: string, round: number, title = ''): ReplayStep => ({
  index: 0, round, kind, actorPid: '', targetPid: '', title, detail: '', players: [], monsters: [],
});
const range = (steps: ReplayStep[], position: number, more: number[] = []) => {
  const focus = focusAround(steps, position, true, '', undefined, more);
  assert.ok(focus);
  return [focus.start, focus.end];
};

// 1. 有“某人开始行动”的：从这个人开始行动，到下一个人开始之前。
const marked = [
  step('init', 1), step('turn', 1), step('move', 1), step('battle', 1), step('turn', 1), step('move', 1),
  step('round', 2), step('turn', 2), step('card', 2), step('battle', 2),
];
assert.deepEqual(range(marked, 3), [1, 3]);
assert.deepEqual(range(marked, 1), [1, 3]);
assert.deepEqual(range(marked, 5), [4, 5]);
assert.deepEqual(range(marked, 9), [7, 9]);

// 2. “第 N 轮开始”不属于谁的回合，不算进来；点的就是它时，从它开始圈。
const roundsOnly = [step('round', 3), step('move', 3), step('battle', 3), step('round', 4), step('move', 4)];
assert.deepEqual(range(roundsOnly, 2), [1, 2]);
assert.deepEqual(range(roundsOnly, 3), [3, 4]);
assert.deepEqual(range(marked, 6), [6, 6]);

// 3. 什么标记都没有的回放，圈的是整轮，第一步也在里面。
const bare = [step('move', 4), step('move', 5), step('battle', 5), step('shop', 5), step('move', 6)];
assert.deepEqual(range(bare, 2), [1, 3]);
assert.deepEqual(range(bare, 3), [1, 3]);
assert.deepEqual(range([step('move', 1), step('battle', 1)], 1), [0, 1]);

// 4. 同一件事有好几步时，从第一步那一回合圈到最后一步那一回合；不在范围里的位置不要。
const many = focusAround(marked, 9, true, '连着几笔', '说明', [3, 3, 99, -1]);
assert.deepEqual(many && [many.start, many.end, many.keys, many.title, many.detail], [1, 9, [3, 9], '连着几笔', '说明']);

// 5. 只知道在哪一轮的，圈整轮并写明是第几轮。
const whole = focusAround(marked, 7, false, '');
assert.deepEqual(whole && [whole.start, whole.end, whole.keys, whole.round], [6, 9, [], 2]);
assert.equal(whole && focusRange(whole), '第 2 轮整轮，第 7 到 10 步，共 4 步');
assert.equal(whole && focusRange({ ...whole, title: '第 2 轮' }), '整轮，第 7 到 10 步，共 4 步', '标题写了第几轮，不再说一遍');
assert.equal(focusAround([], 0, true, ''), null);

// 6. 解析把放技能记成“使用卡牌加编号”：换成技能的名字，类型也改成技能。认不出的编号原样留着。
const skill = gameCatalog.characters.flatMap((one) => one.skills).find((one) => one.id >= 100 && one.name);
assert.ok(skill);
const cast = stepText(step('card', 1, `P1 使用「卡牌 ${skill.id}」`));
assert.equal(cast.kind, 'skill');
assert.equal(cast.title, `P1 使用「${skill.name}」`);
const card = gameCatalog.cards.find((one) => one.id >= 100 && one.name && !gameCatalog.characters.some((who) => who.skills.some((own) => own.id === one.id)));
assert.ok(card);
assert.equal(stepText(step('card', 1, `P1 使用「卡牌 #${card.id}」`)).kind, 'card');
assert.equal(stepText(step('card', 1, 'P1 使用「卡牌 987654321」')).title, 'P1 使用「卡牌 987654321」');

// 7. 算数的文件用符号连着的几段话，界面上换成标点和字。
assert.equal(plain('P1 → P2 · 12 → 30 星币'), 'P1 转给 P2，从 12 增至 30 星币');
assert.equal(plain('掷出 6 点 · +5 星币'), '掷出 6 点（+5 星币）');

console.log('replay focus and step text: PASS');
