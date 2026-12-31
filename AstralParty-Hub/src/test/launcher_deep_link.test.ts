import assert from 'node:assert/strict';
import {
  buildLauncherModDeepLink,
  buildLauncherRouteForMod,
  HANDS_GUIDE_ROUTE,
  HANDS_GUIDE_URI,
  isSafeLauncherModRef,
  parseLauncherDeepLink,
} from '../shared/launcherDeepLink.ts';

// 1. Safe build & round-trip
assert.equal(buildLauncherModDeepLink('hand-monitor'), 'xingshu://mod/hand-monitor');
assert.equal(
  buildLauncherModDeepLink('xingshu.launcher.shop-tracker', 'v1.2.0'),
  'xingshu://mod/xingshu.launcher.shop-tracker?version=1.2.0',
);
assert.equal(
  buildLauncherRouteForMod('landing-threat-count', 'v1.0.0'),
  '/extensions/launcher?openMod=landing-threat-count&openVer=1.0.0',
);

// 2. Parser accepts canonical & open forms
assert.deepEqual(parseLauncherDeepLink('xingshu://mod/hand-monitor'), {
  modRef: 'hand-monitor',
});
assert.deepEqual(parseLauncherDeepLink('XINGSHU://MOD/nunnan-pack?version=v1.5'), {
  modRef: 'nunnan-pack',
  version: '1.5',
});
assert.deepEqual(parseLauncherDeepLink('xingshu://open/mod/shop-tracker?ver=1.1.0'), {
  modRef: 'shop-tracker',
  version: '1.1.0',
});

// 3. Rejects traversal, invalid schemes, and unsafe characters
assert.equal(isSafeLauncherModRef('../evil'), false);
assert.equal(isSafeLauncherModRef('-flag'), false);
assert.equal(isSafeLauncherModRef('foo/bar'), false);
assert.equal(buildLauncherModDeepLink('../evil'), 'xingshu://open');
assert.equal(parseLauncherDeepLink('https://example.com/mod/hand-monitor'), null);
assert.equal(parseLauncherDeepLink('xingshu://mod/../evil'), null);
assert.equal(parseLauncherDeepLink('xingshu://mod/%2e%2e'), null);
assert.equal(parseLauncherDeepLink('xingshu://exec/calc'), null);
assert.equal(parseLauncherDeepLink(`xingshu://mod/${'a'.repeat(550)}`), null);

// 4. The hands guide has an address of its own and is never mistaken for a mod
assert.equal(HANDS_GUIDE_URI, 'xingshu://hands');
assert.equal(HANDS_GUIDE_ROUTE, '/hands');
assert.equal(parseLauncherDeepLink(HANDS_GUIDE_URI), null);

console.log('launcher_deep_link.test.ts passed');
