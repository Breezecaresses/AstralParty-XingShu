// Pass the extracted current-channel directory, not the entire multi-version library.
import { copyFileSync, mkdirSync, readdirSync } from 'node:fs';
import { join, resolve } from 'node:path';
import catalog from '../src/shared/gameCatalog.generated.json' with { type: 'json' };

if (!process.argv[2]) throw new Error('Usage: node scripts/sync-profile-art.mjs <extracted channel directory>');
const source = resolve(process.argv[2]);
const target = new URL('../public/profile-art/', import.meta.url);
const wanted = new Set();
for (const hero of catalog.characters) {
  if (hero.preview || !hero.name.trim()) continue;
  wanted.add('UT_Hero_ProfilePhoto_' + hero.id + '.png');
  for (const e of hero.emotes) {
    if (!e.animated && e.image) wanted.add(e.image + '.png');
  }
}

const found = new Map();
for (const file of readdirSync(source, { recursive: true, withFileTypes: true })) {
  if (!file.isFile() || !wanted.has(file.name)) continue;
  if (found.has(file.name)) throw new Error('Ambiguous source for ' + file.name);
  found.set(file.name, join(file.parentPath, file.name));
}
const missing = [...wanted].filter(name => !found.has(name));
if (missing.length) throw new Error('Missing profile art: ' + missing.join(', '));
mkdirSync(target, { recursive: true });
for (const [name, path] of found) copyFileSync(path, new URL(name, target));
console.log('Copied ' + found.size + ' original profile PNGs.');
