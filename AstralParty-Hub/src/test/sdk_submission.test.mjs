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
for (const edition of ['', '-Portable-win-x64', '-Full-win-x64']) {
  for (const suffix of ['', '-0123456789ab']) {
    const archive = `XingShu-SDK${edition}${suffix}.zip`;
    assert.match(sdkSubmissionError(android, archive, true), /pack/);
    assert.match(sdkSubmissionError(android, archive.toUpperCase(), false), /pack/);
    assert.equal(sdkSubmissionError({ ...android, sdk: false }, archive, true), '');
  }
}
assert.equal(sdkSubmissionError(android, 'org.demo.map-1.4.0.zip', true), '');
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
const envKeys = ['XINGSHU_SDK_FLAVOR', 'XINGSHU_REQUIRE_SDK', 'XINGSHU_SDK_RUNTIME_CACHE'];
const originalEnv = envKeys.map(k => [k, process.env[k]]);
for (const k of envKeys) delete process.env[k];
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
try {
  for (const bad of ['', 'SOURCE', ' full ', 'auto', '__proto__', '--full']) {
    process.env.XINGSHU_SDK_FLAVOR = bad;
    assert.throws(() => communitySdkArchive(standalone, failure, false), /XINGSHU_SDK_FLAVOR/);
  }
  if (fullSource) {
    const contents = Buffer.from('PK\x03\x04' + 'example archive payload');
    for (const [flavor, flag, name, timeout] of [
      [undefined, '--source-only', 'XingShu-SDK', 15_000],
      ['source', '--source-only', 'XingShu-SDK', 15_000],
      ['portable', '--portable', 'XingShu-SDK-Portable-win-x64', 60_000],
      ['full', '--full', 'XingShu-SDK-Full-win-x64', 180_000],
    ]) {
      if (flavor === undefined) delete process.env.XINGSHU_SDK_FLAVOR;
      else process.env.XINGSHU_SDK_FLAVOR = flavor;
      for (const required of ['0', '1']) {
        process.env.XINGSHU_REQUIRE_SDK = required;
        for (const cache of [false, true]) {
          if (cache) process.env.XINGSHU_SDK_RUNTIME_CACHE = fileURLToPath(root);
          else delete process.env.XINGSHU_SDK_RUNTIME_CACHE;
          let invocation;
          const sdk = communitySdkArchive(root, (python, args, options) => {
            invocation = { python, args, options };
            writeFileSync(args.at(-1), contents);
            return { status: 0 };
          });
          assert.ok(sdk);
          assert.deepEqual(invocation.args.slice(0, -1), ['-B', 'tools/xingshu_sdk.py', 'bundle', flag]);
          assert.equal(invocation.options.cwd, fileURLToPath(root));
          assert.equal(invocation.options.timeout, timeout);
          assert.match(sdk.fileName, new RegExp(`^assets/${name}-[0-9a-f]{12}\\.zip$`));
          assert.deepEqual(sdk.source, contents);
          assert.ok(!existsSync(dirname(invocation.args.at(-1))), 'temporary SDK directory was not removed');
        }
        console.warn = message => warnings.push(message);
        const tried = [];
        const unavailable = (_, args) => { tried.push(args.at(-2)); return failure(); };
        if (required === '1') assert.throws(() => communitySdkArchive(root, unavailable), /simulated failure/);
        else assert.equal(communitySdkArchive(root, unavailable), null);
        assert.deepEqual(tried, [flag], 'a failed request must not substitute a different SDK');
      }
    }
  }
} finally {
  console.warn = warn;
  for (const [key, value] of originalEnv) {
    if (value === undefined) delete process.env[key];
    else process.env[key] = value;
  }
}

console.log('SDK submission and archive helper checks passed.');
