/**
 * 小号没进成房时，玩家看到的是插件说的真正原因和下一步，不是一句笼统的“游戏拒绝了”。
 */
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { PLUGIN_REASONS, refusalText } from '../xs/launcher/tools/spectator/refusal.ts';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const plugin = read('../../../XingShu-Dev/src/XingShu.Runtime/XingShu/Runtime/NativeSpectatorFollow.cs');

// 1. 认的每一句都是插件现在真的会说的话。插件换了说法，这里要跟着换，不然玩家又只能看到笼统的一句。
for (const [said, zh, en] of PLUGIN_REASONS) {
  assert.ok(plugin.includes(`"${said}`), `插件里已经没有这一句：${said}`);
  assert.equal(refusalText(said, true), zh);
  assert.equal(refusalText(said, false), en);
  assert.ok(!/[A-Za-z]{3,}/.test(zh), `中文说法里混进了英文：${zh}`);
}

// 2. 原话后面跟着编号的也认得，游戏给的错误码要让玩家看到，好拿去问人。
assert.ok(plugin.includes('"Official watch join errId=" + join.errId'));
assert.match(refusalText('Official watch join errId=1024', true), /错误码 1024/);
assert.match(refusalText('Official watch join errId=1024', false), /code 1024/);
assert.equal(
  refusalText('Official same-room refresh did not produce a new hand snapshot: errId=7', true),
  refusalText('Official same-room refresh did not produce a new hand snapshot', true),
);

// 3. 指令没送到，或者被星枢自己拦下的，不能说成游戏拒绝。
const bridge = read('../../src-tauri/src/xing_shu/bridge/server.rs');
assert.ok(bridge.includes('Failed to send WATCH_TARGET to connection') && bridge.includes("Runtime connection '{}' not found"));
for (const said of ['Failed to send WATCH_TARGET to connection c1: connection channel closed or disconnected', "Runtime connection 'c1' not found"]) {
  assert.match(refusalText(said, true), /未能将观战指令发送到小号的游戏/);
}
assert.match(refusalText('SECURITY_VIOLATION: Runtime player ID 1 does not match bound USER_SPECTATOR 2!', true), /星枢已拦截/);

// 4. 不认得的、没有给原因的返回空，由页面用原来笼统的说法，不把英文摆给玩家看。
for (const said of ['', '  ', null, undefined, 'NullReferenceException: Object reference not set', '观战加入请求被服务端拒绝 (房间观战人数可能已满或无权限)']) {
  assert.equal(refusalText(said, true), '');
}

console.log('watch refusal wording: PASS');
