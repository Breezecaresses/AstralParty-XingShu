import assert from 'node:assert/strict';
import {
  LICENSE_PRESET_OPTIONS,
  normalizeSafeExternalUrl,
  resolveLicenseInfo,
} from '../shared/licenseCatalog.ts';

// 1. All Creative Commons variants (with/without version, spacing, casing)
assert.equal(resolveLicenseInfo('CC BY-NC-SA 4.0').id, 'CC-BY-NC-SA-4.0');
assert.equal(resolveLicenseInfo('cc by-nc-sa').id, 'CC-BY-NC-SA-4.0');
assert.equal(resolveLicenseInfo('CC BY-NC').id, 'CC-BY-NC-4.0');
assert.equal(resolveLicenseInfo('cc-by-nc-4.0').id, 'CC-BY-NC-4.0');
assert.equal(resolveLicenseInfo('CC BY-NC-ND 4.0').id, 'CC-BY-NC-ND-4.0');
assert.equal(resolveLicenseInfo('CC BY-SA 4.0').id, 'CC-BY-SA-4.0');
assert.equal(resolveLicenseInfo('CC BY 4.0').id, 'CC-BY-4.0');
assert.equal(resolveLicenseInfo('CC BY-ND').id, 'CC-BY-ND-4.0');
assert.equal(resolveLicenseInfo('CC0 1.0').id, 'CC0-1.0');
assert.ok(resolveLicenseInfo('CC BY-NC-SA 4.0').officialUrl?.includes('creativecommons.org/licenses/by-nc-sa/4.0'));
assert.ok(resolveLicenseInfo('cc by-nc').officialUrl?.includes('creativecommons.org/licenses/by-nc/4.0'));

// 2. Open source + community + proprietary licenses currently in workshop
assert.equal(resolveLicenseInfo('MIT').id, 'MIT');
assert.equal(resolveLicenseInfo('Apache-2.0').id, 'Apache-2.0');
assert.equal(resolveLicenseInfo('GPL-3.0').id, 'GPL-3.0');
assert.equal(resolveLicenseInfo('LGPL-3.0').id, 'LGPL-3.0');
assert.equal(resolveLicenseInfo('MPL-2.0').id, 'MPL-2.0');
assert.equal(resolveLicenseInfo('BSD-3-Clause').id, 'BSD-3-Clause');
assert.equal(resolveLicenseInfo('社区授权').id, 'COMMUNITY');
assert.equal(resolveLicenseInfo('社区非商用分享').id, 'COMMUNITY_NC');
assert.equal(resolveLicenseInfo('All Rights Reserved').id, 'ARR');
assert.equal(resolveLicenseInfo('保留所有权利').id, 'ARR');

// 3. Every preset resolves to a non-custom known license
for (const preset of LICENSE_PRESET_OPTIONS) {
  const info = resolveLicenseInfo(preset);
  assert.notEqual(info.category, 'custom', `Preset ${preset} should resolve to a known license`);
  assert.ok(info.summaryZh.length > 10);
  assert.ok(info.permissionsZh.length > 0);
}

// 4. Community keyword & truly custom string both resolve cleanly
assert.equal(resolveLicenseInfo('个人同人二创声明').category, 'community');
const custom = resolveLicenseInfo('作者专属约定 v1');
assert.equal(custom.category, 'custom');
assert.equal(custom.displayName, '作者专属约定 v1');
assert.equal(custom.officialUrl, null);

// 5. External URL normalization & XSS protocol blocking
assert.equal(normalizeSafeExternalUrl('https://www.bilibili.com/video/BV1xx'), 'https://www.bilibili.com/video/BV1xx');
assert.equal(normalizeSafeExternalUrl('www.bilibili.com/video/BV1xx'), 'https://www.bilibili.com/video/BV1xx');
assert.equal(normalizeSafeExternalUrl('javascript:alert(1)'), '');
assert.equal(normalizeSafeExternalUrl('data:text/html,hi'), '');
assert.equal(normalizeSafeExternalUrl(''), '');

console.log('license_catalog tests passed');
