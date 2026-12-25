import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
// @ts-expect-error type error without @types/node package
import process from "node:process";
// @ts-expect-error type error without @types/node package
import { existsSync, readFileSync, readdirSync } from "node:fs";
import { communitySdkArchive } from './scripts/communitySdkArchive.mjs';
const host = process.env.TAURI_DEV_HOST;

// https://vite.dev/config/
export default defineConfig(({ command, mode }) => {
  const launcher = mode === 'launcher';
  const sdkArchive = command === 'build' ? communitySdkArchive(new URL('../', import.meta.url)) : null;
  const profileArt = new URL('./public/profile-art/', import.meta.url);
  const profilePngs = !launcher && existsSync(profileArt)
    ? readdirSync(profileArt).filter((file: string) => /^UT_(?:Hero_ProfilePhoto_|Item_Emoji_)\w+\.png$/.test(file))
    : [];
  const replayArt = new URL('./public/catalog/', import.meta.url);
  const replayPngs = !launcher && existsSync(replayArt)
    ? readdirSync(replayArt).filter((file: string) => /^UT_AccountHeadShot_(Boss|Monster)_\d{2}\.png$/.test(file))
    : [];
  const devProxyTarget = process.env.VITE_DEV_PROXY_TARGET || 'http://127.0.0.1:8769';
  const proxyCfg = devProxyTarget.startsWith('https://')
    ? { target: devProxyTarget, changeOrigin: true, secure: false }
    : devProxyTarget;

  return {
  base: launcher ? '/' : process.env.VITE_BASE || '/',
  define: {
    __PROFILE_PNGS__: JSON.stringify(profilePngs),
    __REPLAY_PNGS__: JSON.stringify(replayPngs),
    __COMMUNITY_SDK_ARCHIVE__: JSON.stringify(sdkArchive?.fileName ?? ''),
  },
  publicDir: launcher && command === 'build' ? false : 'public',
  build: {
    outDir: launcher ? 'dist-launcher' : 'dist',
    ...(!launcher ? { cssTarget: ['chrome87', 'safari14'] } : {}),
  },
  plugins: [{
    name: 'launcher-artwork-catalog',
    enforce: 'pre',
    transform(source, id) {
      if (!launcher || !id.endsWith('/src/shared/gameCatalog.generated.json')) return;
      const catalog = JSON.parse(source) as {
        assets: Record<string, string>;
        spineAssets?: Record<string, Record<string, unknown>>;
      };
      catalog.assets = Object.fromEntries(Object.entries(catalog.assets)
        .filter(([, url]) => url.startsWith('/catalog/video/') || url.startsWith('/catalog/spine/')));
      if (catalog.spineAssets) {
        for (const spine of Object.values(catalog.spineAssets)) {
          delete spine.images;
          delete spine.poster;
        }
      }
      return JSON.stringify(catalog);
    },
  }, react(), {
    name: 'community-sdk-archive',
    apply: 'build',
    generateBundle() {
      if (sdkArchive) this.emitFile({ type: 'asset', ...sdkArchive });
    },
  }, {
    name: 'launcher-public-assets',
    apply: 'build',
    generateBundle() {
      if (!launcher) return;
      for (const fileName of [
        'brand/xingshu.svg',
        'brand/xingshu-mark.svg',
        'brand/astral-party-logo-zh.png',
        'brand/astral-party-logo-en.png',
        'cards/card_fallback.svg',
      ]) {
        this.emitFile({ type: 'asset', fileName, source: readFileSync(new URL(`./public/${fileName}`, import.meta.url)) });
      }
    },
  }],

  // Vite options tailored for Tauri development and only applied in `tauri dev` or `tauri build`
  //
  // 1. prevent Vite from obscuring rust errors
  clearScreen: false,
  // 2. tauri expects a fixed port, fail if that port is not available
  server: {
    port: 1420,
    strictPort: true,
    proxy: {
      '/api': proxyCfg,
      '/auth': proxyCfg,
      '/account': proxyCfg,
    },
    host: host || false,
    hmr: host
      ? {
          protocol: "ws",
          host,
          port: 1421,
        }
      : undefined,
    watch: {
      // 3. tell Vite to ignore watching `src-tauri`
      ignored: ["**/src-tauri/**"],
    },
  },
  };
});
