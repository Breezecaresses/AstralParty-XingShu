import { execSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const distDir = path.join(root, 'dist');
const args = process.argv.slice(2);
const deployFlag = args.includes('--deploy');
const explicitDeployDir = (process.env.XINGSHU_DEPLOY_WEB_DIR || '').trim();
const defaultLocalDeployDir = path.resolve(root, '../../星引擎插件/XingShu-Server/xingshu_server/web_hub');

console.log('[build-web] Running TypeScript check + Vite build (VITE_BASE=/xingshu-hub/)...');
execSync('npx tsc && npx vite build', {
  cwd: root,
  stdio: 'inherit',
  env: {
    ...process.env,
    VITE_BASE: process.env.VITE_BASE || '/xingshu-hub/',
  },
});

if (!fs.existsSync(path.join(distDir, 'index.html'))) {
  throw new Error(`Missing built index.html at ${distDir}`);
}

const targetDeployDir = explicitDeployDir
  ? path.resolve(explicitDeployDir)
  : (deployFlag ? defaultLocalDeployDir : '');

if (targetDeployDir) {
  const parentDir = path.dirname(targetDeployDir);
  if (!fs.existsSync(parentDir)) {
    throw new Error(`Deploy parent directory does not exist: ${parentDir}`);
  }
  console.log(`[build-web] Deploying dist/ -> ${targetDeployDir}`);
  fs.rmSync(targetDeployDir, { recursive: true, force: true });
  fs.mkdirSync(targetDeployDir, { recursive: true });
  fs.cpSync(distDir, targetDeployDir, { recursive: true });
} else {
  console.log(`[build-web] Built static site at ${distDir} (pass --deploy or XINGSHU_DEPLOY_WEB_DIR to copy externally).`);
}
console.log('[build-web] Done.');
