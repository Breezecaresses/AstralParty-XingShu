import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { BRAND_HERO, BRAND_PATHS, inksOfHero, SIDE } from '../xs/brand/figure.ts';
import { CAST, CELL, LEAVE_MS, PLAY_MS, sceneAt, WINDOW } from '../xs/launcher/splash/scene.ts';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');

{
  const svg = read('../../public/brand/xingshu.svg');
  const drawn = [...svg.matchAll(/fill="(#[0-9a-f]{6})" d="([^"]+)"/gu)].map(([, colour, path]) => [colour, path]);
  assert.deepEqual(drawn, BRAND_PATHS, '图标文件和界面里的标志要一样，改了以后运行 tools/export_brand_icons.py');
  assert.equal(svg, read('../../public/brand/xingshu-mark.svg'));
}

{
  const splash = JSON.parse(read('../../src-tauri/tauri.conf.json')).app.windows.find((one: { label: string }) => one.label === 'splash');
  assert.deepEqual([splash.width, splash.height], [WINDOW, WINDOW], '画布和启动窗口一样大');
  assert.match(read('../xs/launcher/splash/splash.css'), new RegExp(`opacity ${LEAVE_MS}ms`, 'u'));
}

{
  for (const [, hero] of CAST) assert.equal(inksOfHero(hero).length, SIDE * SIDE, `${hero} 号没有像素小人`);
  const shown = [];
  for (let t = 0; t <= PLAY_MS; t += 5) {
    const { hero, x, y, width, height } = sceneAt(t);
    if (shown.at(-1) !== hero) shown.push(hero);
    assert.ok(x >= 0 && y >= 0 && x + width <= WINDOW && y + height <= WINDOW, `${t} 毫秒超出了窗口`);
  }
  assert.deepEqual(shown, CAST.map(([, hero]) => hero), '每个角色都露过面');
  const stays = CAST.slice(1).map(([at], i) => at - CAST[i][0]);
  assert.ok(stays.slice(2).every((stay, i) => stay >= stays[i + 1]), '越换越慢');
}

{
  const still = { alpha: 1, stand: 0, hero: BRAND_HERO, x: 50, y: 50, width: SIDE * CELL, height: SIDE * CELL };
  for (let t = 1000; t <= PLAY_MS; t += 10) assert.deepEqual(sceneAt(t), still, '最后停在标志上不动');
}

console.log('[PASS] brand mark, icon files and startup animation');
