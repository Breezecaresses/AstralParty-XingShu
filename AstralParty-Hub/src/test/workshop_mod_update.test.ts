import assert from 'node:assert/strict';
import type { WorkshopLocalItemState } from '../shared/api/tauri.ts';
import type { WorkshopModItem } from '../shared/workshopClient.ts';
import { areModVersionsEquivalent, detectWorkshopModUpdate, pickWorkshopVersion } from '../shared/workshopUpdate.ts';

const SHA_OLD = 'b23d0db74c79a385ecda0d3902f405ae1cf33820fb05c820340e43cfe80de524';
const SHA_NEW = '1497dd5aa86866a82868dc4b76677cc2da436e6025febfd5dd443a823ba78b80';

function makeMod(overrides: Partial<WorkshopModItem> = {}): WorkshopModItem {
  return {
    id: 'xingshu.community.nunnan-cards',
    name: 'NunNan 系列卡牌替换汉化 Mod v1.4',
    author: '抚夏不是拂夏',
    category: 'card',
    categoryLabel: '卡牌替换',
    installKind: 'bundle_mod',
    status: 'approved',
    isSeed: false,
    version: '1.4.0',
    gameVersion: '3.3.0',
    platforms: ['STEAM_CN', 'TAPTAP', 'ANDROID_CN'],
    sizeBytes: 14523626,
    sha256: SHA_NEW,
    tags: [],
    description: 'v1.4',
    targetInfo: 'PC / PE',
    assets: [],
    targets: [],
    files: [],
    downloadable: true,
    downloadUrl: '/api/workshop/mods/xingshu.community.nunnan-cards/download',
    downloads: 160,
    ...overrides,
  };
}

function makeLocal(overrides: Partial<WorkshopLocalItemState> = {}): WorkshopLocalItemState {
  return {
    modId: 'xingshu.community.nunnan-cards',
    name: 'NunNan 系列卡牌替换汉化 Mod v1.3',
    source: 'workshop',
    phase: 'installed',
    installKind: 'bundle_mod',
    canRestore: true,
    ...overrides,
  };
}

// 1. Semver trailing-zero equivalence
assert.equal(areModVersionsEquivalent('v1.4', '1.4.0'), true);
assert.equal(areModVersionsEquivalent('1.3', '1.4.0'), false);
assert.equal(areModVersionsEquivalent('3.3.0-r1', '3.3.0-r2'), false);

// 2. Archive SHA-256 mismatch flags update; identical SHA reports up-to-date
const shaChanged = detectWorkshopModUpdate(
  makeLocal({ installedVersion: '1.3.0', installedSha256: SHA_OLD }),
  makeMod(),
);
assert.equal(shaChanged.hasUpdate, true);
assert.equal(shaChanged.installedVersion, '1.3.0');
assert.equal(shaChanged.remoteVersion, '1.4.0');

const shaSame = detectWorkshopModUpdate(
  makeLocal({ installedVersion: '1.4.0', installedSha256: SHA_NEW }),
  makeMod(),
);
assert.equal(shaSame.hasUpdate, false);

// 3. Legacy pre-v0.2.5 receipts without version/archiveSha256 fall back to embedded name version
const legacyOutdated = detectWorkshopModUpdate(
  makeLocal({ name: 'NunNan 系列卡牌替换汉化 Mod v1.3' }),
  makeMod({ version: '1.4.0' }),
);
assert.equal(legacyOutdated.hasUpdate, true);
assert.equal(legacyOutdated.installedVersion, '1.3');

const legacyCurrent = detectWorkshopModUpdate(
  makeLocal({ name: 'NunNan 系列卡牌替换汉化 Mod v1.4' }),
  makeMod({ version: '1.4.0' }),
);
assert.equal(legacyCurrent.hasUpdate, false);

// 4. Legacy multi-file bundle receipts detect changed file SHA-256
const multiFileChanged = detectWorkshopModUpdate(
  makeLocal({
    name: 'BA 音乐包',
    installedFileHashes: {
      'AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64/a.bundle': SHA_OLD,
    },
  }),
  makeMod({
    id: 'xingshu.community.ba-music',
    name: 'BA 音乐包',
    version: '3.3.0-r2',
    files: [
      {
        target: 'AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64/a.bundle',
        sha256: SHA_NEW,
        size: 1024,
        assets: [],
      },
    ],
  }),
);
assert.equal(multiFileChanged.hasUpdate, true);

// 5. Official xingshu.launcher.* modules never trigger community workshop update badges
const officialMod = detectWorkshopModUpdate(
  makeLocal({
    modId: 'xingshu.launcher.hand-monitor',
    installedVersion: '1.0.0',
    installedSha256: SHA_OLD,
  }),
  makeMod({
    id: 'xingshu.launcher.hand-monitor',
    version: '1.1.0',
    sha256: SHA_NEW,
  }),
);
assert.equal(officialMod.hasUpdate, false);

const changedGame = makeLocal({
  installedSha256: SHA_OLD, needsAdaptation: true, adaptationReason: '原件已变化',
});
const sameVersion = detectWorkshopModUpdate(changedGame, makeMod({ sha256: SHA_OLD }));
assert.equal(sameVersion.hasUpdate, false);
assert.equal(sameVersion.needsAdaptation, true);
assert.equal(sameVersion.adaptationReason, '原件已变化');
assert.equal(detectWorkshopModUpdate(changedGame, makeMod({ sha256: SHA_NEW })).hasUpdate, true);
assert.equal(detectWorkshopModUpdate({ ...changedGame, phase: 'restored' }, makeMod()).needsAdaptation, undefined);

// The list describes the default package. A different digest can mean another channel or variant.
const localTap = makeLocal({ installedSha256: SHA_OLD, installedVersion: '3.3.0-r1', phase: 'disabled' });
const summary = makeMod({ versionCount: 3, version: '3.3.0-r3' });
const entry = (id: string, version: string, sha256: string, date: string, platforms = ['TAPTAP']) => ({
  id, version, sha256, platforms, publishedAt: date + 'T00:00:00Z', installKind: 'bundle_mod',
  sizeBytes: 123, fileName: id + '.zip', gameVersion: '3.3.0', channel: 'release',
  downloadUrl: '/api/workshop/mods/' + summary.id + '/versions/' + id + '/download',
});
const older = entry('season-full-taptap-r1', '3.3.0-r1', SHA_OLD, '2026-10-10');
const otherPlatform = entry('season-full-steam-r3', '3.3.0-r3', SHA_NEW, '2026-10-16', ['STEAM_CN']);
const otherStyle = entry('portrait-taptap-r3', '3.3.0-r3', 'c'.repeat(64), '2026-10-16');
const detail = makeMod({ ...summary, versions: [otherPlatform, otherStyle, older] });
assert.equal(detectWorkshopModUpdate(localTap, summary).hasUpdate, false, 'wait for detail');
assert.equal(detectWorkshopModUpdate(localTap, summary).needsDetail, true);
assert.equal(detectWorkshopModUpdate(localTap, detail).hasUpdate, false, 'another style or channel');
assert.equal(detectWorkshopModUpdate(localTap, { ...summary, versions: [] }).hasUpdate, false);
assert.equal(detectWorkshopModUpdate(localTap, { ...summary, sha256: SHA_OLD }).needsDetail, undefined);
assert.equal(detectWorkshopModUpdate({ ...localTap, phase: 'restored' }, summary).needsDetail, undefined);
assert.equal(detectWorkshopModUpdate({ ...localTap, source: 'library' }, summary).needsDetail, undefined);
assert.equal(detectWorkshopModUpdate({ ...localTap, needsAdaptation: true }, summary).needsAdaptation, true);

const newer = entry('season-full-taptap-r2', '3.3.0-r2', 'd'.repeat(64), '2026-10-11');
const next = { ...detail, versions: [otherPlatform, newer, older, otherStyle] };
const updated = detectWorkshopModUpdate(localTap, next, 'TAPTAP');
assert.equal(updated.hasUpdate, true);
assert.equal(updated.targetVersionId, newer.id);
assert.equal(updated.remoteVersion, newer.version);
assert.equal(detectWorkshopModUpdate({ ...localTap, installedSha256: newer.sha256 }, next, 'TAPTAP').hasUpdate, false);
for (const ignored of [
  { ...newer, version: older.version },
  { ...newer, publishedAt: '2026-09-10T00:00:00Z' },
  { ...newer, publishedAt: 'invalid' },
  { ...newer, platforms: ['STEAM_CN'] },
  { ...newer, channel: 'beta' },
  { ...newer, sha256: 'bad' },
  { ...newer, sha256: SHA_OLD },
]) {
  assert.equal(detectWorkshopModUpdate(localTap, { ...detail, versions: [ignored, older] }, 'TAPTAP').hasUpdate, false, ignored.id);
}
const saved = { ...localTap, installedVersionId: older.id };
const replaced = { ...next, versions: [otherStyle, newer, otherPlatform] };
assert.equal(detectWorkshopModUpdate(saved, replaced, 'TAPTAP').targetVersionId, newer.id);
assert.equal(detectWorkshopModUpdate(localTap, replaced, 'TAPTAP').hasUpdate, true);
assert.equal(detectWorkshopModUpdate(saved, { ...detail, versions: [otherPlatform, otherStyle] }, 'TAPTAP').targetVersionId, undefined);
const common = entry('portrait-ui', '1.0', SHA_OLD, '2026-10-10', ['STEAM_CN', 'TAPTAP']);
const common2 = entry('portrait-ui-v2.0', '2.0', 'e'.repeat(64), '2026-10-16', ['TAPTAP', 'STEAM_CN']);
assert.equal(detectWorkshopModUpdate(localTap, { ...detail, versions: [common2, common, newer] }, 'TAPTAP').targetVersionId, common2.id);

// A formerly multi-package mod may shrink to one package. Never switch series on a bulk update.
const oneLeft = { ...summary, versionCount: 1 };
assert.equal(detectWorkshopModUpdate(saved, oneLeft, 'TAPTAP').hasUpdate, false);
assert.equal(detectWorkshopModUpdate(saved, oneLeft, 'TAPTAP').needsDetail, true);
assert.equal(detectWorkshopModUpdate(saved, { ...oneLeft, versions: [otherStyle] }, 'TAPTAP').needsVersionChoice, true);
assert.equal(detectWorkshopModUpdate(saved, { ...oneLeft, versions: [newer] }, 'TAPTAP').targetVersionId, newer.id);
assert.equal(detectWorkshopModUpdate(localTap, replaced, 'TAPTAP').needsVersionChoice, true);
assert.equal(detectWorkshopModUpdate({ ...localTap, installedSha256: undefined }, summary).hasUpdate, false);
assert.equal(detectWorkshopModUpdate({ ...localTap, installedSha256: 'bad' }, summary).needsDetail, undefined);
assert.equal(detectWorkshopModUpdate(saved, { ...next, versions: [{ ...newer, downloadUrl: null }, older] }, 'TAPTAP').hasUpdate, false);
assert.equal(detectWorkshopModUpdate(saved, { ...next, versions: [{ ...newer, reviewStatus: 'pending' }, older] }, 'TAPTAP').hasUpdate, false);
assert.equal(detectWorkshopModUpdate(saved, { ...next, versions: [{ ...newer, installKind: 'plugin_mod' }, older] }, 'TAPTAP').hasUpdate, false);
const newest = entry('season-full-taptap-r4', '3.3.0-r4', 'e'.repeat(64), '2026-10-19');
assert.equal(detectWorkshopModUpdate(saved, { ...next, versions: [newer, newest, older] }, 'TAPTAP').targetVersionId, newest.id);
const sameArchive = { ...otherStyle, sha256: older.sha256 };
assert.equal(detectWorkshopModUpdate(saved, { ...next, versions: [sameArchive, older, newer] }, 'TAPTAP').targetVersionId, newer.id);
assert.equal(detectWorkshopModUpdate(localTap, { ...next, versions: [sameArchive, older, newer] }, 'TAPTAP').hasUpdate, false);
assert.equal(detectWorkshopModUpdate(saved, { ...next, versions: [older, { ...newer, id: 'season-full-taptap-..' }] }, 'TAPTAP').hasUpdate, false);
// A revision disappearing must not cause an automatic downgrade or a change of edition.
const choose = (versions: typeof older[], local = saved) => detectWorkshopModUpdate(
  local, { ...summary, versionCount: versions.length, versions }, 'TAPTAP');
const savedNew = { ...saved, installedVersionId: newer.id, installedVersion: newer.version, installedSha256: newer.sha256 };
assert.equal(choose([older, { ...newer, publishedAt: newest.publishedAt }, newest]).targetVersionId, newest.id,
  'simultaneous uploads must not depend on catalog order');
assert.equal(choose([older, newest, { ...newer, publishedAt: newest.publishedAt }]).targetVersionId, newest.id);
assert.equal(choose([older, { ...newer, version: newest.version, publishedAt: newest.publishedAt }, newest]).needsVersionChoice, true,
  'same label and timestamp with different contents cannot be chosen by list order');
assert.equal(choose([older, otherStyle], savedNew).needsVersionChoice, true, 'only a downgrade is left');
assert.equal(choose([newer, { ...older, publishedAt: newest.publishedAt }], savedNew).hasUpdate, false);
assert.equal(choose([sameArchive, newer, { ...otherStyle, id: 'portrait-taptap-r4' }]).targetVersionId, newer.id, 'same bytes in another edition');
assert.equal(choose([older, newer, { ...newer, sha256: newest.sha256 }]).hasUpdate, false, 'duplicate target ID');
assert.equal(choose([older, { ...newer, platforms: ['TAPTAP', 'BILIBILI'] }]).targetVersionId, newer.id);
assert.equal(detectWorkshopModUpdate(saved, { ...summary, versionCount: undefined }, 'TAPTAP').needsDetail, true, 'do not forget the saved ID');
assert.equal(detectWorkshopModUpdate(saved, { ...next, sha256: SHA_OLD }, 'TAPTAP').targetVersionId, newer.id, 'use details already open');
for (const downloadUrl of [undefined, '', 'https://example.invalid/alt', older.downloadUrl, newer.downloadUrl + '?bad']) {
  assert.equal(choose([older, { ...newer, downloadUrl } as typeof newer]).hasUpdate, false, 'uninstallable link');
}
assert.equal(choose([older, { ...newer, downloadUrl: newer.downloadUrl + '?h=aabbcc' }]).targetVersionId, newer.id);
assert.equal(choose([older, { ...newer, downloadUrl: summary.downloadUrl! }]).targetVersionId, newer.id);
assert.equal(choose([older, otherPlatform]).hasUpdate, false);
for (const sizeBytes of [0, -1, NaN, 15.9]) {
  assert.equal(choose([older, { ...newer, sizeBytes }]).hasUpdate, false, 'unusable archive size');
}
const sharedLabel = { ...otherStyle, version: newer.version };
const labelMatchingId = { ...older, version: newer.id };
assert.equal(pickWorkshopVersion([sharedLabel, newer], newer.version), undefined, 'ambiguous web label');
assert.equal(pickWorkshopVersion([sharedLabel, newer], newer.id.toUpperCase()), newer);
assert.equal(pickWorkshopVersion([labelMatchingId, newer], newer.id), newer, 'prefer ID to label');
assert.equal(pickWorkshopVersion([older, newer, { ...newer }], newer.id), undefined, 'ambiguous web ID');
assert.equal(pickWorkshopVersion([older, newer], 'v' + older.version), older);
assert.equal(pickWorkshopVersion([older, newer], ''), undefined);
console.log('workshop_mod_update: all assertions passed');
