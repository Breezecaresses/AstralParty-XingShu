import assert from 'node:assert/strict';
import type { WorkshopLocalItemState } from '../shared/api/tauri.ts';
import type { WorkshopModItem } from '../shared/workshopClient.ts';
import { areModVersionsEquivalent, detectWorkshopModUpdate } from '../shared/workshopUpdate.ts';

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

console.log('workshop_mod_update: all assertions passed');
