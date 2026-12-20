import assert from 'node:assert/strict';
import { existsSync, writeFileSync } from 'node:fs';
import { dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import * as sdkSubmission from '../pages/extensions/sdkSubmission.ts';
import { communitySdkArchive } from '../../scripts/communitySdkArchive.mjs';

// Resetting after success keeps SDK mode but never silently carries test results to the next project.
const { submissionDefaults, sdkArchiveId, sdkSubmissionError, sdkTargets, toggleSdkChannel } = sdkSubmission;
const initial = submissionDefaults('?source=sdk');
const android = {
  ...initial, gameVersion: '3.3.0', pluginId: 'org.demo.map', platforms: toggleSdkChannel(initial.platforms, 'ANDROID_CN'),
};
assert.equal(android.platforms, 'ANDROID_CN');
assert.equal(toggleSdkChannel(android.platforms, 'ANDROID_CN'), '');
assert.equal(toggleSdkChannel(android.platforms, 'STEAM_CN'), 'STEAM_CN,ANDROID_CN');
assert.equal(sdkArchiveId('org.demo.my-plugin-1.2.3.zip'), 'org.demo.my-plugin');
assert.equal(sdkSubmission.pluginIdForUpload('', '', 'org.demo.map-1.0.0.zip'), 'org.demo.map');
assert.equal(sdkSubmission.pluginIdForUpload('org.demo.map', 'org.demo.map-1.0.0.zip', 'org.demo.other-1.0.0.zip'), 'org.demo.other');
assert.equal(sdkSubmission.pluginIdForUpload('org.demo.manual', '', 'org.demo.other-1.0.0.zip'), 'org.demo.manual');
assert.equal(sdkTargets('../org.demo.map'), '');
assert.equal(submissionDefaults('?source=sdk&pluginId=..%2Fx').pluginId, '');
assert.equal(sdkSubmissionError(android, 'org.demo.map-1.2.3.zip', true), '');
assert.match(sdkSubmissionError({ ...android, platforms: '' }, '', true), /渠道/);
assert.match(sdkSubmissionError({ ...android, gameVersion: ' ' }, '', true), /版本/);
assert.match(sdkSubmissionError({ ...android, gameVersion: '3.3.0 (资源 160)' }, '', true), /版本/);
assert.match(sdkSubmissionError({ ...android, pluginId: 'com.example.hello' }, '', true), /示例 ID/);
assert.match(sdkSubmissionError(android, 'com.example.hello-1.0.0.zip', true), /示例 ID/);
assert.match(sdkSubmissionError(android, 'org.demo.other-1.0.0.zip', true), /文件名/);
assert.match(sdkSubmissionError(android, 'XingShu-SDK.zip', true), /pack/);
assert.match(sdkSubmissionError(android, 'preview.zip', true), /pack/);
assert.equal(sdkSubmissionError(submissionDefaults(''), 'mod.xspkg', true), '');
const refused = '压缩包禁止包含可执行脚本或二进制';
assert.match(sdkSubmission.sdkWorkshopNotice(true), /托管 C# DLL.*普通 ZIP.*人工审核.*源码仓库/);
assert.match(sdkSubmission.sdkWorkshopNotice(false), /managed C# DLLs.*standard ZIP.*manual review.*source repository/);
assert.match(sdkSubmission.sdkSubmissionFailure(refused, true), /压缩包禁止.*保留原 ZIP.*原生 DLL.*工坊管理员/);
assert.match(sdkSubmission.sdkSubmissionFailure(refused, false), /Keep the original ZIP.*native DLLs.*Workshop admins/);
assert.match(sdkSubmission.sdkSubmissionFailure('Binaries are not accepted', true), /保留原 ZIP/);
assert.equal(sdkSubmission.sdkSubmissionFailure('Network unavailable', false), 'Network unavailable');
assert.deepEqual(submissionDefaults('?source=sdk&pluginId=org.demo.map', true), {
  sdk: true, category: 'optimization', platforms: '', tags: '星枢插件', targetInfo: '', pluginId: '', gameVersion: '',
});
for (const id of ['system.test', '0harmony.patch', 'unityengine.demo', 'bepinex.helper', 'melonloader.bridge', 'com1.demo', 'prn.name', 'org.test_']) {
  assert.equal(sdkTargets(id), '');
  assert.equal(submissionDefaults('?source=sdk&pluginId=' + id).pluginId, '');
}
assert.equal(submissionDefaults('?source=sdk&pluginId=systeminfo.monitor').pluginId, 'systeminfo.monitor');

// Exercise the build helper independently of Python availability. The CLI has its own ZIP tests.
const root = new URL('../../../', import.meta.url);
const standalone = new URL('../', import.meta.url);
const failure = () => ({ status: 1, stderr: 'simulated failure' });
const warnings = [];
const warn = console.warn;
const fullSource = ['tools/xingshu_sdk.py', 'tools/community_sdk/workspace.py', 'tools/test_community_sdk.py', 'docs/community-sdk.md', 'LICENSE']
  .every(f => existsSync(new URL(f, root)));
try {
  console.warn = message => warnings.push(message);
  assert.equal(communitySdkArchive(standalone, failure, false), null);
  assert.deepEqual(warnings, []);
  assert.throws(() => communitySdkArchive(standalone, failure, true), /missing.*LICENSE/);
  if (fullSource) {
    assert.equal(communitySdkArchive(root, failure, false), null);
    assert.match(warnings[0], /simulated failure.*XINGSHU_REQUIRE_SDK=1/);
    assert.throws(() => communitySdkArchive(root, failure, true), /simulated failure/);
  }
} finally {
  console.warn = warn;
}
if (fullSource) {
  const contents = Buffer.from('PK\x03\x04' + 'example archive payload');
  let invocation;
  const sdk = communitySdkArchive(root, (python, args, options) => {
    invocation = { python, args, options };
    writeFileSync(args.at(-1), contents);
    return { status: 0 };
  });
  assert.ok(sdk);
  assert.deepEqual(invocation.args.slice(0, -1), ['-B', 'tools/xingshu_sdk.py', 'bundle']);
  assert.equal(invocation.options.cwd, fileURLToPath(root));
  assert.match(sdk.fileName, /^assets\/XingShu-SDK-[0-9a-f]{12}\.zip$/);
  assert.deepEqual(sdk.source, contents);
  assert.ok(!existsSync(dirname(invocation.args.at(-1))), 'temporary SDK directory was not removed');
}

console.log('SDK submission and archive helper checks passed.');
