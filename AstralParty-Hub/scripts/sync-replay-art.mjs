// Import one extracted game version/channel. Without a source, --check
// validates only the files served by the current web checkout.
import { existsSync, mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { crc32, inflateSync } from 'node:zlib';
import catalog from '../src/shared/gameCatalog.generated.json' with { type: 'json' };
import portraits from '../src/pages/player/replay/replayMonsterPortraits.generated.json' with { type: 'json' };

const args = process.argv.slice(2);
const check = args.includes('--check');
const paths = args.filter(arg => arg !== '--check');
if (args.length !== paths.length + Number(check) || paths.length > 1 || (!check && !paths.length) ||
    paths.some(arg => !arg.trim() || arg.startsWith('--'))) {
  throw new Error('Usage: node scripts/sync-replay-art.mjs [--check] <extracted channel directory> or --check');
}
const target = fileURLToPath(new URL('../public/catalog/', import.meta.url));
const source = paths.length ? resolve(paths[0]) : target;
const wanted = new Set();
for (const { image } of portraits) {
  if (Object.hasOwn(catalog.assets, image)) continue;
  if (!/^UT_AccountHeadShot_(Boss|Monster)_\d{2}$/.test(image)) throw new Error('Unexpected artwork key: ' + image);
  wanted.add(image + '.png');
}

// Original sprites are square, non-interlaced, 8-bit RGBA PNGs.
function validatePng(data, name) {
  const invalid = () => { throw new Error('Invalid replay PNG: ' + name); };
  if (data.length < 45 || data.subarray(0, 8).toString('hex') !== '89504e470d0a1a0a' ||
      data.readUInt32BE(8) !== 13 || data.toString('latin1', 12, 16) !== 'IHDR') invalid();
  const size = data.readUInt32BE(16);
  if (![160, 200].includes(size) || size !== data.readUInt32BE(20) ||
      data.subarray(24, 29).toString('hex') !== '0806000000') invalid();
  const pixels = [];
  for (let i = 8; i + 12 <= data.length;) {
    const end = i + 8 + data.readUInt32BE(i);
    if (end + 4 > data.length || crc32(data.subarray(i + 4, end)) !== data.readUInt32BE(end)) invalid();
    const type = data.toString('latin1', i + 4, i + 8);
    if (type === 'IDAT') pixels.push(data.subarray(i + 8, end));
    if (type === 'IEND') {
      if (end !== i + 8 || end + 4 !== data.length || !pixels.length) invalid();
      const expected = size * (size * 4 + 1);
      if (inflateSync(Buffer.concat(pixels), { maxOutputLength: expected }).length !== expected) invalid();
      return;
    }
    i = end + 4;
  }
  invalid();
}

const found = new Set();
const pending = new Map();
for (const file of readdirSync(source, { recursive: source !== target, withFileTypes: true })) {
  if (!file.isFile() || !wanted.has(file.name)) continue;
  if (found.has(file.name)) throw new Error('Ambiguous source for ' + file.name);
  found.add(file.name);
  const data = readFileSync(join(file.parentPath, file.name));
  validatePng(data, file.name);
  const output = join(target, file.name);
  if (!existsSync(output)) pending.set(output, data);
  else if (!readFileSync(output).equals(data)) throw new Error('Conflicting file: ' + output);
}
const missing = [...wanted].filter(name => !found.has(name));
if (missing.length) throw new Error('Missing replay art: ' + missing.join(', '));
if (!check && pending.size) {
  mkdirSync(target, { recursive: true });
  for (const [file, data] of pending) writeFileSync(file, data, { flag: 'wx' });
}
console.log(`Validated ${found.size} replay PNGs. ${check ? 'Would add' : 'Added'} ${pending.size}.`);
