import { spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { existsSync, mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

// A standalone Hub can be built without the repository. Releases can require a complete SDK.
export function communitySdkArchive(repository, run = spawnSync, required = process.env.XINGSHU_REQUIRE_SDK === '1') {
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
    const output = join(temp, 'XingShu-SDK.zip');
    const args = ['-B', cli, 'bundle', output];
    const options = { cwd: root, windowsHide: true, timeout: 15000, stdio: ['ignore', 'ignore', 'pipe'] };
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
    return { fileName: `assets/XingShu-SDK-${id}.zip`, source };
  } catch (error) {
    const message = `[community-sdk] XingShu-SDK.zip unavailable (${error.message}). Check Python 3.10+ and the source export.`;
    if (required) throw new Error(message, { cause: error });
    console.warn(`${message} Using the source link only. Set XINGSHU_REQUIRE_SDK=1 to require the ZIP for release.`);
    return null;
  } finally {
    if (temp) {
      try { rmSync(temp, { recursive: true, force: true }); } catch { /* Best effort in locked-down build environments. */ }
    }
  }
}
