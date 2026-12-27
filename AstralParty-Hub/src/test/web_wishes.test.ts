import assert from 'node:assert/strict';
import {
  EMPTY_FEEDBACK,
  EMPTY_WISH,
  fbLeadOf,
  fbTroublesOf,
  pagesOf,
  wishCategoryName,
  wishLeadOf,
  wishStatusName,
  wishTroublesOf,
} from '../xs/web/wishes/facts.ts';

// 1. Wish validation
{
  const errs = wishTroublesOf(EMPTY_WISH, true);
  assert.ok(errs.title, '空标题应当报错');
  assert.ok(errs.detail, '空说明应当报错');

  const ok = wishTroublesOf(
    {
      category: 'tool',
      platform: 'both',
      title: '合作模式一键标点路线',
      detail: '希望能直接在棋盘上右键给队友标记推荐路线与安全格。',
      referenceNote: '手牌监视同款风格',
    },
    true,
  );
  assert.deepEqual(ok, {});
}

// 2. Plugin feedback validation
{
  const errs = fbTroublesOf(EMPTY_FEEDBACK, true);
  assert.ok(errs.title);
  assert.ok(errs.detail);

  const ok = fbTroublesOf(
    {
      kind: 'crash',
      platform: 'android',
      targetModId: 'xingshu.launcher.hand-monitor',
      targetModName: '手牌监视',
      appVersion: 'v0.3.4 / preview8.98',
      title: '安卓切后台回来手牌窗口错位',
      detail: '从微信切回游戏后右侧手牌栏偏移到屏幕外半截。',
      contact: '',
    },
    true,
  );
  assert.deepEqual(ok, {});
}

// 3. Lead summaries, labels, and pagination
assert.equal(wishCategoryName('skin', true), '皮肤');
assert.equal(wishStatusName('shipped', true), '已实装');
assert.ok(wishLeadOf({ all: 12, planned: 2, building: 1, shipped: 3 }, true).includes('12'));
assert.ok(fbLeadOf({ all: 8, open: 3, investigating: 1, resolved: 4 }, true).includes('4'));
assert.equal(pagesOf(0, 15), 1);
assert.equal(pagesOf(16, 15), 2);

console.log('web wishes: ok');
