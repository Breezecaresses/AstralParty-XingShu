import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
// @ts-expect-error type error without @types/node package
import process from "node:process";
// @ts-expect-error type error without @types/node package
import { readFileSync } from "node:fs";
import { communitySdkArchive } from './scripts/communitySdkArchive.mjs';
const host = process.env.TAURI_DEV_HOST;

// 脚本取回来之前页面是空的，浏览器给的是白底：选了夜间的人每次打开都先闪一下白。
// 先把底色定好。认的键和 src/xs/scheme.ts 是同一个，两个颜色和 src/xs/web/web.css 开头的 --xsw-paper 是同一组。
const FIRST_PAPER = `html[data-xs-scheme]{background:#f7f5fa}html[data-xs-scheme="dark"]{background:#14111c;color-scheme:dark}`;
const FIRST_SCHEME = `(function(){var s;try{s=localStorage.getItem("xingshu.ui.scheme")}catch(e){}if(s!=="light"&&s!=="dark")s=matchMedia("(prefers-color-scheme: dark)").matches?"dark":"light";document.documentElement.setAttribute("data-xs-scheme",s);var m=document.querySelector('meta[name="theme-color"]');if(s==="dark"&&m)m.setAttribute("content","#14111c")})()`;

// https://vite.dev/config/
export default defineConfig(({ command, mode }) => {
  const launcher = mode === 'launcher';
  const sdkArchive = command === 'build' ? communitySdkArchive(new URL('../', import.meta.url)) : null;
  const devProxyTarget = process.env.VITE_DEV_PROXY_TARGET || 'http://127.0.0.1:8769';
  const proxyCfg = devProxyTarget.startsWith('https://')
    ? { target: devProxyTarget, changeOrigin: true, secure: false }
    : devProxyTarget;
  const devCommunityTarget = process.env.VITE_DEV_COMMUNITY_PROXY_TARGET;
  const communityProxy = devCommunityTarget
    ? {
        '/api/workshop/wishes': devCommunityTarget,
        '/api/workshop/feedback': devCommunityTarget,
      }
    : {};

  return {
  base: launcher ? '/' : process.env.VITE_BASE || '/',
  define: {
    __COMMUNITY_SDK_ARCHIVE__: JSON.stringify(sdkArchive?.fileName ?? ''),
  },
  publicDir: launcher && command === 'build' ? false : 'public',
  build: {
    outDir: launcher ? 'dist-launcher' : 'dist',
    // 网页会在旧手机的内核里打开（QQ、微信里直接点开的）。不写的话断点会压成 (width<=900px)，那些内核不认，手机上就是电脑版的排版。
    // 不写得更低：低于 88 时 :is() 会被改写成 :-webkit-any()，两种写法轻重不同，新浏览器里样式的先后也会跟着变。
    ...(launcher ? {} : { cssTarget: ['chrome89', 'edge89', 'firefox89', 'safari15', 'ios15'] }),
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
    name: 'web-first-paint',
    transformIndexHtml: launcher ? undefined : () => [
      { tag: 'style', children: FIRST_PAPER, injectTo: 'head' as const },
      { tag: 'script', children: FIRST_SCHEME, injectTo: 'head' as const },
    ],
  }, {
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
      ...communityProxy,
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
