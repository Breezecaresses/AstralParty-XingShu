import assert from 'node:assert/strict';
import type { AdminCreditReportItem, AdminUsersListResponse, CreditProfileSummary } from '../shared/platformAccountClient.ts';
import type { WorkshopModItem, WorkshopVersionEntry } from '../shared/workshopClient.ts';
import {
  countOf, deltaSaid, filesOf, hasCode, installName, momentOf, pagesOf, passwordTrouble, recast, reportState, roleName, roleOf, seenHash,
  settledItem, settledReport, shareOf, signed, stampOf, stateName, strongPassword, swapped, uidOf, versionHasCode, versionsOf, waitingOf,
} from '../xs/web/admin/rules.ts';
import { readTab, TABS, toTab } from '../xs/web/admin/tabs.ts';

/* -- 五格和地址 -- */
const at = (query: string) => readTab(new URLSearchParams(query));
assert.deepEqual(TABS.map(({ id }) => id), ['overview', 'queue', 'credit', 'users', 'mods']);
for (const { id } of TABS) assert.equal(at(`tab=${id}`), id);
assert.equal(at(''), 'overview');
assert.equal(at('tab=nothing'), 'overview');
assert.equal(toTab(new URLSearchParams('tab=users'), 'overview'), '');
assert.equal(toTab(new URLSearchParams('from=mail&tab=users'), 'queue'), '?from=mail&tab=queue');

/* -- 身份 -- */
assert.equal(roleOf(' Admin '), 'admin');
assert.equal(roleOf(undefined), 'member');
assert.equal(roleOf('superuser'), 'member');
assert.equal(roleName('official', true), '官方');
assert.equal(roleName('banned', false), 'Banned');
const people = {
  items: [{ id: 'a', role: 'member' }, { id: 'b', role: 'creator' }],
  roleCounts: { all: 2, member: 1, creator: 1 },
} as unknown as AdminUsersListResponse;
const cast = recast(people, 'a', 'banned');
assert.deepEqual(cast.items.map(({ role }) => role), ['banned', 'creator']);
assert.equal(cast.roleCounts.member, 0);
assert.equal(cast.roleCounts.banned, 1);
assert.equal(people.items[0].role, 'member', '原来那一份不改');
assert.equal(recast(people, 'a', 'creator').roleCounts.creator, 2);
assert.equal(recast({ ...people, roleCounts: {} } as AdminUsersListResponse, 'a', 'admin').roleCounts.member, 0, '服务器没有给个数，也不写出 NaN');
assert.equal(recast(people, 'a', 'member'), people, '没有变就还是同一份');
assert.equal(recast(people, 'nobody', 'admin'), people);

/* -- 时间：秒、毫秒、写成字的都认得 -- */
const noon = new Date(2026, 11, 26, 2, 33).getTime();
assert.equal(momentOf(noon / 1000), noon);
assert.equal(momentOf(noon), noon);
assert.equal(momentOf(String(noon / 1000)), noon);
assert.equal(momentOf(new Date(noon).toISOString()), noon);
for (const none of [null, undefined, '', 0, -5, '不是时间']) assert.equal(momentOf(none), null);
assert.equal(stampOf(noon, true, noon), '12 月 26 日 02:33');
assert.equal(stampOf(noon, true, new Date(2027, 0, 1).getTime()), '2026 年 12 月 26 日 02:33');
assert.equal(stampOf(noon, false, noon), 'Dec 26, 02:33');
assert.equal(stampOf(null, true), '');

/* -- 百分比、翻页 -- */
assert.equal(countOf(128430), '128,430');
assert.equal(countOf(undefined), '0');
assert.equal(shareOf(223, 268), '83.2%');
assert.equal(shareOf(0, 268), '0%');
assert.equal(shareOf(1, 100000), '<0.1%');
assert.equal(shareOf(3, 0), '0%');
assert.equal(shareOf(5, 5), '100%');
assert.deepEqual(pagesOf(1, 0), [1]);
assert.deepEqual(pagesOf(3, 7), [1, 2, 3, 4, 5, 6, 7]);
assert.deepEqual(pagesOf(1, 14), [1, 2, 0, 14]);
assert.deepEqual(pagesOf(5, 14), [1, 0, 4, 5, 6, 0, 14]);
assert.deepEqual(pagesOf(4, 14), [1, 2, 3, 4, 5, 0, 14], '只跳过一页的，写出那一页');
assert.deepEqual(pagesOf(14, 14), [1, 0, 13, 14]);
for (let of = 1; of < 30; of += 1) {
  for (let page = 1; page <= of; page += 1) {
    const shown = pagesOf(page, of).filter(Boolean);
    assert.ok(shown.includes(page) && shown.includes(1) && shown.includes(of));
    assert.deepEqual(shown, [...new Set(shown)].sort((a, b) => a - b));
  }
}

/* -- 投稿 -- */
const version = (more: Partial<WorkshopVersionEntry>) => ({ id: 'v2', version: '2.0', reviewStatus: 'pending', sha256: 'new', ...more }) as WorkshopVersionEntry;
const post = (more: Partial<WorkshopModItem> = {}) => ({ id: 'm', name: '模组', status: 'pending', sha256: 'old', versions: [], ...more }) as WorkshopModItem;

const mixed = [{ name: 'a.png' }, { name: 'b.dll', isDll: true }, { name: 'c.txt' }, { name: 'd.dat', suspiciousPe: true }] as WorkshopModItem['archiveFiles'];
assert.deepEqual(filesOf({ archiveFiles: mixed }).map(({ name }) => name), ['d.dat', 'b.dll', 'a.png', 'c.txt']);
assert.deepEqual(mixed?.map(({ name }) => name), ['a.png', 'b.dll', 'c.txt', 'd.dat'], '原来的次序不动');
const old = filesOf({ dllFiles: [{ name: 'x.dll', sizeBytes: 1, sha256: '1' }], archiveFiles: [] } as unknown as WorkshopModItem);
assert.deepEqual(old.map(({ name, isDll }) => [name, isDll]), [['x.dll', true]], '旧的投稿只有代码文件，也要列出来');
assert.deepEqual(filesOf({}), []);

assert.equal(hasCode(post()), false);
assert.equal(hasCode(post({ containsCode: true })), true);
assert.equal(hasCode(post({ archiveFiles: mixed })), true, '没有标，但包里有程序');
assert.equal(hasCode(post({ versions: [version({ containsCode: true })] })), true);
assert.equal(hasCode(post({ versions: [version({ containsCode: true, reviewStatus: 'approved' })] })), false, '审核过的旧版本不算');
assert.equal(versionHasCode(version({})), false);
assert.deepEqual(waitingOf(post({ versions: [version({}), version({ id: 'v1', reviewStatus: 'approved' }), version({ id: '' })] })).map(({ id }) => id), ['v2']);

// 没有给新的那一份时，照做了什么来算。
assert.equal(settledItem(post(), 'approve', undefined, {}).status, 'approved');
assert.equal(settledItem(post({ status: 'unpublished' }), 'restore', undefined, {}).status, 'approved');
assert.equal(settledItem(post({ status: 'approved' }), 'unpublish', undefined, {}).status, 'unpublished');
assert.deepEqual([settledItem(post(), 'reject', undefined, {}, '缺图').status, settledItem(post(), 'reject', undefined, {}, '缺图').reviewNote], ['rejected', '缺图']);
assert.equal(settledItem(post(), 'delete', undefined, { deleted: true }).status, 'deleted');
assert.equal(settledItem(post(), 'delete', undefined, {}).status, 'deleted');
assert.equal(settledItem(post(), 'reject', undefined, { deleted: true }).status, 'deleted');
assert.equal(settledItem(post(), 'approve', undefined, { status: 'pending', item: post({ status: 'approved', downloads: 3 }) }).downloads, 3);
// 处理的是新版本：模组自己的状态不变，那个版本不再等着。
const live = post({ status: 'approved', pendingVersionCount: 2, versions: [version({}), version({ id: 'v3' })] });
const passed = settledItem(live, 'approve', 'v2', {});
assert.equal(passed.status, 'approved');
assert.equal(passed.pendingVersionCount, 1);
assert.deepEqual(waitingOf(passed).map(({ id }) => id), ['v3']);
assert.equal(settledItem(live, 'reject', 'v2', {}, '缺图').versions?.[0].reviewNote, '缺图');
assert.equal(settledItem(live, 'reject', 'v2', {}).status, 'approved', '驳回新版本不影响已经公开的');
// 通过和恢复带上看到的那一份的校验值，别的动作不带。
assert.equal(seenHash('approve', post()), 'old');
assert.equal(seenHash('restore', post()), 'old');
assert.equal(seenHash('approve', version({})), 'new');
assert.equal(seenHash('approve', post({ sha256: '' })), undefined);
assert.equal(seenHash('reject', post()), undefined);
assert.equal(stateName('unpublished', true), '已下架');
assert.equal(stateName(undefined, true), '已通过');
assert.equal(stateName('odd', true), 'odd');
assert.equal(installName('plugin_mod', true), '星枢插件（DLL）');
assert.equal(installName('something', true), 'something');
assert.equal(installName('native_config', true), '独立模组', '和模组页同一个叫法');
assert.equal(installName(undefined, true), '模组包');
assert.equal(versionsOf({ versionCount: 1, platformLabels: ['Steam 国服'] }, true), '', '只有一个的不写');
assert.equal(versionsOf({ versionCount: 2, platformLabels: ['PC', '安卓 / iOS'] }, true), '2 个版本（PC、安卓）');
assert.equal(versionsOf({ versionCount: 4, platformLabels: ['PC', '安卓', 'B 站'] }, true), '4 个版本（PC、安卓等）');
assert.equal(versionsOf({ versionCount: 3 }, false), '3 versions');
assert.equal(versionsOf({ versionCount: 3, platformLabels: ['iOS', 'PC'] }, false), '3 versions (PC…)');
assert.deepEqual(swapped([{ id: 'a', n: 1 }, { id: 'b', n: 1 }], { id: 'b', n: 2 }), [{ id: 'a', n: 1 }, { id: 'b', n: 2 }]);

/* -- 信誉 -- */
assert.deepEqual([-10, 0, 5].map(signed), ['−10', '0', '+5']);
assert.deepEqual([-10, 0, 5].map((n) => deltaSaid(n, true)), ['扣 10 分', '不扣分', '加 5 分']);
assert.equal(uidOf(' #10086421 '), '10086421');
for (const bad of ['', 'abc', '12 34', '1'.repeat(21), '-5']) assert.equal(uidOf(bad), '');
const profile = { uid: '1', score: 80 } as CreditProfileSummary;
const report = { id: 'r', status: 'pending', targetUid: '1', scoreDelta: 0, targetProfile: profile } as AdminCreditReportItem;
assert.equal(settledReport(report, undefined, 'approve').status, 'approved');
assert.equal(settledReport(report, { status: 'pending' }, 'reject').status, 'rejected');
const kept = settledReport(report, { status: 'approved', scoreDelta: -10, targetProfile: undefined }, 'approve');
assert.equal(kept.scoreDelta, -10);
assert.equal(kept.targetProfile, profile, '答复里没有信誉的，留着原来的');
assert.equal(reportState('approved', true), '已采纳');

/* -- 重置密码 -- */
assert.equal(passwordTrouble('abcd1234', true), '');
for (const bad of ['', '        ', 'abc1234', 'a'.repeat(129)]) assert.notEqual(passwordTrouble(bad, true), '');
assert.equal(passwordTrouble('a'.repeat(128), true), '');
const made = Array.from({ length: 300 }, () => strongPassword());
assert.equal(new Set(made).size, 300);
for (const one of made) {
  assert.equal(one.length, 14);
  assert.match(one, /^[A-HJ-NP-Za-kmnp-z2-9]+$/u, '不用容易认错的字');
  assert.ok((one.match(/[A-Z]/gu) ?? []).length >= 2 && (one.match(/[a-z]/gu) ?? []).length >= 2 && (one.match(/\d/gu) ?? []).length >= 2);
}
assert.ok(made.some((one) => !/^[A-Z]{2}[a-z]{2}\d{2}/u.test(one)), '先后是打乱的');
assert.ok(made.some((one) => new Set(one.match(/[b-z]/gu)).size > 2), '后面补的字，大写、小写、数字都会用到');

console.log('web admin: ok');
