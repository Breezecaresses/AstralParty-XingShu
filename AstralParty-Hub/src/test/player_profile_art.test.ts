import assert from 'node:assert/strict';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { characterStaticEmoteAssets, gameCatalog, isPreviewCharacter } from '../shared/gameLibrary.ts';
import { profileEmotes, profileIcon } from '../shared/profileArt.ts';

const source = new URL('../../public/profile-art/', import.meta.url);
const local = new Set(existsSync(source) ? readdirSync(source) : []);
function originalPng(url: string, key: string, size: number) {
  assert.equal(url, '/profile-art/' + key + '.png');
  if (!local.has(key + '.png')) return;
  const png = readFileSync(new URL('../../public' + url, import.meta.url));
  assert.equal(png.subarray(0, 8).toString('hex'), '89504e470d0a1a0a');
  assert.equal(png.readUInt32BE(16), size, key);
  assert.equal(png.readUInt32BE(20), size, key);
}

for (const hero of gameCatalog.characters) {
  if (isPreviewCharacter(hero)) {
    assert.equal(profileIcon(hero.id), null);
    continue;
  }
  const { id } = hero;
  const portrait = profileIcon(id)!;
  const key = 'UT_Hero_ProfilePhoto_' + id;
  assert.equal(portrait.src, gameCatalog.assets[hero.image]);
  assert.ok(existsSync(new URL('../../public' + portrait.src, import.meta.url)));
  originalPng(profileIcon(id, undefined, new Set([key + '.png']))!.src, key, 220);
  assert.equal(portrait.fallback, hero.image);
  const pool = characterStaticEmoteAssets(id);
  if (!pool.length) continue;
  const ids = Array(pool.length + 1).fill(id);
  const run = profileEmotes(ids);
  assert.deepEqual(run, profileEmotes(ids));
  assert.deepEqual(new Set(run.slice(0, -1)), new Set(pool));
  assert.equal(run.at(-1), run[0]);
  for (const key of pool) {
    const catalogUrl = profileIcon(id, key)!.src;
    assert.equal(catalogUrl, gameCatalog.assets[key]);
    assert.ok(existsSync(new URL('../../public' + catalogUrl, import.meta.url)));
    originalPng(profileIcon(id, key, new Set([key + '.png']))!.src, key, 160);
  }
}

const repeated = profileEmotes([129, 129, 129]);
assert.equal(new Set(repeated).size, 3);
const other = profileEmotes([104])[0];
assert.deepEqual(profileEmotes([129, null, 104, 129, 999999, 129]),
  [repeated[0], '', other, repeated[1], '', repeated[2]]);
assert.deepEqual(profileIcon(129, other), profileIcon(129));
assert.equal(profileIcon(999999), null);
console.log('PASS catalog portraits, emote rotation and optional original PNGs:', local.size);
