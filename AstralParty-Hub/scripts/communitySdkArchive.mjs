import { spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { existsSync, mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

// Always tell the CLI which kit to produce. A maintainer's cache is never a release setting.
const kits = new Map([
  ['source', { flag: '--source-only', name: 'XingShu-SDK', timeout: 15_000 }],
  ['portable', { flag: '--portable', name: 'XingShu-SDK-Portable-win-x64', timeout: 60_000 }],
  ['full', { flag: '--full', name: 'XingShu-SDK-Full-win-x64', timeout: 180_000 }],
]);

// Missing source trees are allowed for a standalone Hub. An invalid release selection never is.
export function communitySdkArchive(repository, run = spawnSync, required = process.env.XINGSHU_REQUIRE_SDK === '1') {
  const flavor = process.env.XINGSHU_SDK_FLAVOR ?? 'source';
  const kit = kits.get(flavor);
  if (!kit) throw new Error('[community-sdk] XINGSHU_SDK_FLAVOR must be source, portable or full.');
  const root = fileURLToPath(repository);
  const cli = 'tools/xingshu_sdk.py';
  const found = path => existsSync(join(root, path));
  if (!required && ![cli, 'tools/community_sdk', 'XingShu-Dev', 'docs/community-sdk.md'].some(found)) return null;

  let temp;
  try {
    const missing = [cli, 'tools/community_sdk/workspace.py', 'docs/community-sdk.md', 'tools/test_community_sdk.py', 'LICENSE']
      .filter(path => !found(path));
    if (missing.length) throw new Error(`missing ${missing.join(', ')}`);
    temp = mkdtempSync(join(tmpdir(), 'xingshu-sdk-'));
    const output = join(temp, `${kit.name}.zip`);
    const args = ['-B', cli, 'bundle', kit.flag, output];
    const options = { cwd: root, windowsHide: true, timeout: kit.timeout, stdio: ['ignore', 'ignore', 'pipe'] };
    let result = run('python', args, options);
    if (result.error?.code === 'ENOENT' && process.platform !== 'win32') {
      result = run('python3', args, options);
    } else if (
      process.platform === 'win32' &&
      (result.error?.code === 'ENOENT' || result.status === 9009 || /Microsoft Store/i.test(result.stderr?.toString() || ''))
    ) {
      result = run('py', ['-3', ...args], options);
    }
    if (result.error) throw result.error;
    if (result.status !== 0) throw new Error(result.stderr?.toString().trim() || `bundle exited with status ${result.status}`);
    const source = readFileSync(output);
    if (source.length < 22 || source.readUInt32LE(0) !== 0x04034b50) throw new Error('invalid SDK ZIP');
    const id = createHash('sha256').update(source).digest('hex').slice(0, 12);
    return { fileName: `assets/${kit.name}-${id}.zip`, source };
  } catch (error) {
    const message = `[community-sdk] ${kit.name}.zip unavailable (${error.message}). Check Python 3.10+, the source export and inputs for ${flavor}.`;
    if (required) throw new Error(message, { cause: error });
    console.warn(`${message} Using the source link only. Set XINGSHU_REQUIRE_SDK=1 to require the ZIP for release.`);
    return null;
  } finally {
    if (temp) {
      try { rmSync(temp, { recursive: true, force: true }); } catch { /* Best effort in locked-down build environments. */ }
    }
  }
}
