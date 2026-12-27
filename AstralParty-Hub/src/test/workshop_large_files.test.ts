import assert from 'node:assert/strict';
import type { WorkshopLocalItemState } from '../shared/api/tauri.ts';
import type { WorkshopModItem } from '../shared/workshopClient.ts';
import { detectWorkshopModUpdate } from '../shared/workshopUpdate.ts';

const first = 'a'.repeat(64), newer = 'b'.repeat(64);
const targets: Record<string, string> = Object.fromEntries(
  Array.from({ length: 3000 }, (_, i) => ['image/' + i, first]),
);
let reads = 0, lists = 0;
const observed = new Proxy(targets, {
  ownKeys(source) {
    lists++;
    return Reflect.ownKeys(source);
  },
  get(source, property, receiver) {
    if (typeof property === 'string') reads++;
    return Reflect.get(source, property, receiver);
  },
});
const local: WorkshopLocalItemState = {
  modId: 'm', phase: 'installed', installKind: 'bundle_mod', canRestore: true, installedFileHashes: observed,
};
const remote = (entries: [string, string][]): WorkshopModItem => ({
  id: 'm', name: 'Bundle', author: '', category: 'card', categoryLabel: '', installKind: 'bundle_mod',
  status: 'approved', isSeed: false, downloadable: true, version: '2.0', gameVersion: '3.3.0', platforms: ['STEAM_CN'],
  sizeBytes: 12, sha256: '', tags: [], description: '', targetInfo: '', assets: [], targets: [],
  files: entries.map(([target, sha256]) => ({ target, sha256, size: 12, assets: [] })),
});
const check = (...entries: [string, string][]) => detectWorkshopModUpdate(local, remote(entries)).hasUpdate;

const broken = remote([['image/2', 'invalid']]);
broken.files.push(null as never, { sha256: first, target: null } as never);
assert.equal(detectWorkshopModUpdate(local, broken).hasUpdate, false);
assert.equal(lists, 0, '没有可比的远端文件，不枚举本机清单');
broken.files.push(...remote([['image/13', newer]]).files);
assert.equal(detectWorkshopModUpdate(local, broken).hasUpdate, true);
reads = 0;
assert.equal(check([' IMAGE\\17  ', first.toUpperCase()]), false);
console.log('3000 installed files, one requested hash, local values read:', reads);
assert.equal(reads, 1, '只比较指定路径的值');
reads = 0;
assert.equal(check(['absent', first], ['image/2', 'invalid']), false);
assert.equal(reads, 0);
assert.equal(check(['image/2', first], ['image/2', newer]), true, '远端同名条目仍逐份比较');

// 不改变老收据的规则。忽略无效值，同一目标以最后一份有效值为准。
targets['IMAGE\\17'] = newer;
targets[' image/17 '] = 'invalid';
assert.equal(check(['image/17', first]), true);
assert.equal(check(['image/17', newer]), false);
const dense: [string, string][] = Array.from({ length: 3000 }, (_, i) => ['IMAGE/' + i, i === 17 ? newer : first]);
assert.equal(check(...dense), false);
dense[dense.length - 1][1] = newer;
assert.equal(check(...dense), true);
local.name = 'Legacy v1.0';
assert.equal(check(['not-installed', newer]), true, '没有相同路径时仍走旧名称比较');
assert.equal(check(['image/17', newer]), false);
reads = 0;
local.installedVersion = '2.0';
assert.equal(check(['image/17', first]), false);
local.installedSha256 = first;
const other = remote([['image/17', newer]]);
other.sha256 = newer;
assert.equal(detectWorkshopModUpdate(local, other).hasUpdate, true);
assert.equal(reads, 0, '有包校验值或明确版本时不读逐文件记录');
console.log('PASS sparse and full workshop comparisons, conflicts, fallbacks and precedence');
