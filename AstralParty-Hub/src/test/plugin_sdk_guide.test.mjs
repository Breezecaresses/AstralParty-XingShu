import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';
import ts from 'typescript';
import { createElement as h } from 'react';
import { renderToStaticMarkup } from 'react-dom/server';
import { MemoryRouter } from 'react-router-dom';
import * as guideData from '../pages/tools/pluginSdkGuideData.ts';
import * as sdkSubmission from '../pages/extensions/sdkSubmission.ts';
const { SDK_COMMANDS, SDK_LINKS, CONFIG_EXAMPLE } = guideData;

// Render both real entry points in memory. Keep the desktop bridge and translations local.
let locale = 'zh-CN';
const browser = {};
function loadPage(path, overrides = {}, archive = '', base = '/') {
  const url = new URL(path, import.meta.url);
  const require = createRequire(url);
  const { outputText } = ts.transpileModule(readFileSync(url, 'utf8'), {
    fileName: fileURLToPath(url),
    compilerOptions: { jsx: ts.JsxEmit.ReactJSX, target: ts.ScriptTarget.ES2022, module: ts.ModuleKind.CommonJS },
  });
  const imports = {
    '../../i18n': { useTranslation: () => ({ locale }) },
    '../../shared/runtime': {
      assetUrl: path => base + path,
      isTauriRuntime: () => false,
      openExternalUrl: () => assert.fail('Guide must not open URLs while rendering'),
    },
    './pluginSdkGuide.css': {},
    './pluginSdkGuideData': guideData,
    ...overrides,
  };
  const exports = {};
  const load = new Function('require', 'exports', 'navigator', '__COMMUNITY_SDK_ARCHIVE__', outputText);
  load((name) => imports[name] ?? require(name), exports, browser, archive);
  return exports;
}

const desktop = loadPage('../pages/tools/PluginSdkGuidePage.tsx');
const web = loadPage('../pages/workshop-web/ModrinthPluginGuidePage.tsx', { '../tools/PluginSdkGuidePage': desktop });
const creator = loadPage('../pages/extensions/WorkshopCreatorPage.tsx', {
  '../../shared/platformAccountClient': {
    usePlatformAccount: () => ({ user: null }),
    isPlatformAdmin: () => false,
  },
  '../../shared/workshopClient': {
    WORKSHOP_UPLOAD_CHANNEL_PRESETS: [{ value: 'STEAM_CN,TAPTAP,BILIBILI,WEGAME', labelZh: 'PC 全渠道', labelEn: 'PC All Channels' }],
    formatWorkshopChannelName: code => code,
  },
  './sdkSubmission': sdkSubmission,
  './extensions.css': {},
});

// Missing clipboard and rejected writes must both select just the code and offer manual copying.
const selected = [];
const code = {
  isConnected: true,
  ownerDocument: { getSelection: () => ({ selectAllChildren: node => selected.push(node) }) },
};
assert.equal(await desktop.copySdkSnippet(SDK_COMMANDS.check, code), 'manual');
browser.clipboard = { writeText: async () => { throw new Error('Denied'); } };
assert.equal(await desktop.copySdkSnippet(CONFIG_EXAMPLE, code), 'manual');
assert.deepEqual(selected, [code, code]);
const written = [];
browser.clipboard.writeText = async text => { written.push(text); };
assert.equal(await desktop.copySdkSnippet(SDK_COMMANDS.packWithRefs, code), 'copied');
assert.deepEqual(written, [SDK_COMMANDS.packWithRefs]);
assert.equal(selected.length, 2);

const cli = 'python tools/xingshu_sdk.py';
assert.deepEqual(SDK_COMMANDS, {
  openStudio: `${cli} studio`,
  environment: `${cli} env`,
  visual: `${cli} new VisualNote --id org.me.visualnote --template visual`,
  design: `${cli} design VisualNote`,
  demo: `${cli} demo`,
  studio: `${cli} studio HelloParty`,
  deployPreview: `${cli} deploy HelloParty --game "D:\\Games\\AstralParty"`,
  console: `${cli} console HelloParty --game "D:\\Games\\AstralParty" --follow`,
  replayPreview: `${cli} replay tools/community_sdk/examples/replay.json --events`,
  replayRun: `${cli} replay tools/community_sdk/examples/replay.json --run MyPlugin --from-round 2 --events --expect-log "回合 2"`,
  version: `${cli} --version`,
  doctor: `${cli} doctor`,
  create: `${cli} new HelloParty --id com.example.hello`,
  ide: `${cli} ide HelloParty`,
  examples: `${cli} examples`,
  events: `${cli} new MyPlugin --id org.me.plugin --template events`,
  settings: `${cli} new MapSettings --id org.me.mapsettings --template settings`,
  check: `${cli} check HelloParty`,
  test: `${cli} test HelloParty`,
  doctorProject: `${cli} doctor HelloParty`,
  compile: `${cli} check HelloParty --compile`,
  dev: `${cli} dev HelloParty`,
  restore: `${cli} dev HelloParty --restore`,
  pack: `${cli} pack HelloParty`,
  packWithRefs: `${cli} pack HelloParty --refs "D:\\XingShuRefs"`,
  verify: `${cli} check HelloParty/dist/com.example.hello-1.0.0.zip`,
  preflight: `${cli} preflight HelloParty`,
});

assert.equal(SDK_LINKS.creatorRoute, '/extensions/creator?source=sdk');
assert.equal(SDK_LINKS.creator, 'https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub' + SDK_LINKS.creatorRoute);
for (locale of ['zh-CN', 'en-US']) {
  for (const [kind, page] of [['desktop', desktop.PluginSdkGuidePage], ['web', web.ModrinthPluginGuidePage]]) {
    const markup = renderToStaticMarkup(h(MemoryRouter, null, h(page))).replaceAll('&quot;', '"');
    for (const flag of ['--id', '--template', '--follow', '--events', '--run', '--from-round', '--expect-log']) {
      assert.ok(markup.includes(`<span class="sdk-option">${flag}</span>`), `keep ${flag} on one line`);
    }
    // Ignoring only non-breaking flag wrappers, the selection must still match each command verbatim.
    const html = markup.replace(/<span class="sdk-option">(--[a-z-]+)<\/span>/g, '$1');
    assert.doesNotMatch(html, /download="XingShu-SDK.zip"/);
    for (const text of [...Object.values(SDK_COMMANDS), CONFIG_EXAMPLE]) {
      assert.ok(html.includes(`<code>${text}</code>`), `${kind} ${locale} missing ${text}`);
    }
    for (const key of ['source', 'docs', 'cli', 'plugin', 'pages']) {
      assert.ok(html.includes(`href="${SDK_LINKS[key]}"`), key);
    }
    assert.ok(html.includes(`href="${SDK_LINKS.creatorRoute}"`) === (kind === 'web'));
    assert.ok(html.includes(`href="${SDK_LINKS.creator}"`) === (kind === 'desktop'));
    assert.doesNotMatch(html, /extensions\/launcher\?section=inspect/);
    assert.match(html, /DLL/);
    assert.match(html, /GitHub main/);
    assert.match(html, /com\.example\.hello[^<]*Community/);
    assert.match(html, /Python 3\.10\+.*\.NET SDK 8\+/);
    assert.match(html, /Windows.*\.NET Framework 4\.x/);
    assert.match(html, /HelloParty\/XingShu\.Plugin\.csproj/);
    assert.match(html, /dist\/demo/);
    assert.match(html, /XingShu SDK 1\.4\.0/);
    assert.match(html, /design\.json/);
    assert.match(html, /\.xingshu-designer/);
    assert.match(html, /OnBeforeSettings/);
    assert.match(html, /导出草稿|Export a draft/);
    assert.match(html, /src\/Extensions\.cs/);
    assert.match(html, locale === 'en-US'
      ? /Development environment.*Project wizard.*UI editor.*Event rules.*rule tester/s
      : /开发环境.*新建项目向导.*界面设计.*事件规则.*试用规则/s);
    assert.ok(html.indexOf(SDK_COMMANDS.openStudio) < html.indexOf(SDK_COMMANDS.demo));
    assert.ok(html.indexOf(SDK_COMMANDS.demo) < html.indexOf(SDK_COMMANDS.create));
    const optionals = [...html.matchAll(/<details>(.*?)<\/details>/gs)].map(match => match[1]);
    assert.ok(optionals.some(section => section.includes(`<code>${SDK_COMMANDS.environment}</code>`) &&
      section.indexOf(SDK_COMMANDS.environment) < section.indexOf(SDK_COMMANDS.visual) &&
      section.indexOf(SDK_COMMANDS.visual) < section.indexOf(SDK_COMMANDS.design)));
    assert.doesNotMatch(SDK_COMMANDS.environment + SDK_COMMANDS.design, /--save|--write|--compile/);
    assert.ok(optionals.some(section => section.includes(`<code>${SDK_COMMANDS.ide}</code>`)));
    assert.ok(optionals.some(section => section.includes(`<code>${SDK_COMMANDS.packWithRefs}</code>`)));
    assert.ok(!optionals.some(section => section.includes(`<code>${SDK_COMMANDS.pack}</code>`)));
    assert.match(html, /xingshu\/plugins\/com\.example\.hello\//);
    assert.match(html, /32 MiB/);
    assert.match(html, /CS0122/);
    assert.match(html, /RoomWait/);
    assert.ok(!SDK_COMMANDS.deployPreview.includes('--apply'));
    assert.ok(!SDK_COMMANDS.replayPreview.includes('--run'));
    assert.match(html, /--apply/);
    assert.match(html, /Ctrl\+C/);
    assert.ok(html.indexOf(SDK_COMMANDS.replayPreview) < html.indexOf(SDK_COMMANDS.replayRun));
    assert.match(html, /fixtures\//);
    assert.match(html, locale === 'en-US' ? /snapshot.*RoundStarted/ : /开局快照.*RoundStarted/);
    assert.match(html, locale === 'en-US' ? /PASS only means dispatch/ : /PASS 只表示派发/);
    assert.match(html, /MapEventTriggered/);
    assert.match(html, /bool IsAvailable\(\)/);
    assert.match(html, /void BuildContent\(GameObject parent\)/);
    assert.match(html, /CreatePageScrollContainer.*CreateCard.*RectTransform/);
    assert.match(html, /category.*order/);
    assert.ok(html.includes(sdkSubmission.sdkWorkshopNotice(locale === 'zh-CN')));
    assert.ok(html.indexOf('RoomWait') < html.indexOf(SDK_COMMANDS.preflight));
    assert.doesNotMatch(html, /XingShuUIFactory|XingShuViewCardHelper|XingShuGlassSkin|MyPluginView|BuildView\(|\.xspkg/);
    if (locale === 'en-US') {
      // The events template logs this literal in both locales. Leave the command copyable.
      assert.doesNotMatch(html.replaceAll(SDK_COMMANDS.replayRun, ''), /[\u4e00-\u9fff]/);
      assert.match(html, /trusted source/);
      assert.match(html, /Some released PC cores omit external quick actions/);
      assert.match(html, /after Plugins &amp; Engine/);
      assert.match(html, /no live source for MapEventTriggered/);
    } else {
      assert.match(html, /可信源码/);
      assert.match(html, /复制/);
      assert.match(html, /部分已发布的 PC 核心.*不会.*快捷按钮/);
      assert.match(html, /「插件与引擎」之后/);
      assert.match(html, /尚未接通 MapEventTriggered/);
    }
  }
  const renderForm = path => renderToStaticMarkup(h(MemoryRouter, { initialEntries: [path] }, h(creator.WorkshopCreatorPage)));
  const sdkForm = renderForm(SDK_LINKS.creatorRoute + '&pluginId=org.demo.map');
  assert.match(sdkForm, /value="optimization" selected=""/);
  assert.match(sdkForm, /value="星枢插件"/);
  assert.match(sdkForm, /value="xingshu\/plugins\/org\.demo\.map\/"/);
  assert.match(sdkForm, /accept="\.zip"/);
  assert.match(sdkForm, /value="ANDROID_CN"/);
  assert.ok(sdkForm.includes(sdkSubmission.sdkWorkshopNotice(locale === 'zh-CN')));
  assert.ok(sdkForm.indexOf('role="note"') < sdkForm.indexOf('accept=".zip"'));
  assert.match(sdkForm, locale === 'zh-CN' ? /实测游戏版本/ : /Tested game version/);
  assert.match(sdkForm, locale === 'zh-CN' ? /请勿添加 \.xspkg 清单/ : /Omit the \.xspkg manifest/);
  assert.doesNotMatch(sdkForm, /尚未开放|开放投稿后|When submissions open|not yet accept/);
  assert.doesNotMatch(sdkForm, /checked=""|PE,ANDROID_CN/);
  const ordinary = renderForm('/extensions/creator');
  assert.match(ordinary, /value="skin" selected=""/);
  assert.match(ordinary, /value="STEAM_CN,TAPTAP,BILIBILI,WEGAME" selected=""/);
  assert.match(ordinary, /accept="\.zip,\.xspkg"/);
  assert.match(ordinary, locale === 'zh-CN' ? /托管程序集头.*SHA-256.*人工审核/ : /managed assembly headers.*SHA-256.*manual review/);
  assert.match(ordinary, locale === 'zh-CN' ? /源码仓库链接/ : /source repository link/);
  assert.doesNotMatch(ordinary, /sdk-submission|workshop-sdk-notice/);
}


// Production assets must resolve under either the website's base path or the app's local root.
const archive = 'assets/XingShu-SDK-0123456789ab.zip';
for (const base of ['/', '/xingshu-hub/']) {
  const built = loadPage('../pages/tools/PluginSdkGuidePage.tsx', {}, archive, base);
  const html = renderToStaticMarkup(h(MemoryRouter, null, h(built.PluginSdkGuidePage, { web: base !== '/' })));
  assert.ok(html.includes(`href="${base}${archive}"`));
  assert.ok(html.includes('download="XingShu-SDK.zip"'));
  assert.ok(html.includes(`href="${SDK_LINKS.source}"`));
  assert.ok(html.includes('python tools/xingshu_sdk.py studio'));
  assert.ok(!html.includes('启动星枢 SDK.cmd'));
  for (const language of ['zh-CN', 'en-US']) {
    locale = language;
    for (const edition of ['Portable', 'Full']) {
      const name = `XingShu-SDK-${edition}-win-x64`;
      const file = `assets/${name}-0123456789ab.zip`;
      const page = loadPage('../pages/tools/PluginSdkGuidePage.tsx', {}, file, base);
      const view = renderToStaticMarkup(h(MemoryRouter, null, h(page.PluginSdkGuidePage, { web: base !== '/' })));
      assert.ok(view.includes(`href="${base}${file}"`));
      assert.ok(view.includes(`download="${name}.zip"`));
      assert.ok(view.includes('COMPONENT-TERMS.txt') && view.includes('启动星枢 SDK.cmd'));
      assert.ok(view.includes('.\\runtime\\python.exe tools/xingshu_sdk.py studio'));
      assert.ok(!view.includes('python tools/xingshu_sdk.py'));
      assert.ok(!view.includes('Python 3.10+'));
      assert.ok(view.includes(edition === 'Portable'
        ? (language === 'zh-CN' ? '下载 SDK 便携版' : 'Download portable SDK')
        : (language === 'zh-CN' ? '下载 SDK 完整版' : 'Download full SDK')));
      assert.equal(view.includes('.NET SDK 8+'), edition === 'Portable');
    }
  }
}


console.log('SDK guide passed for web and desktop in Chinese and English.');
