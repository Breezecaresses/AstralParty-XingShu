import assert from 'node:assert/strict';
import {
  autoBindCardArtChoices,
  canonicalCardKey,
  CARD_ART_CROP_COVER,
  CARD_ART_CROP_FIT,
  CARD_ART_CROP_FOLLOW,
  CARD_ART_MODE_CUSTOM,
  CARD_ART_MODE_FOLLOW,
  CARD_ART_MODE_VANILLA,
  countCardArtChoices,
  decodeCardToken,
  effectiveCardCrop,
  encodeCardToken,
  getCardArtEntry,
  matchesCardAutoBind,
  parseCardArtChoices,
  sanitizeRelativeCardFile,
  serializeCardArtChoices,
  setCardArtCrop,
  setCardArtCustom,
  setCardArtFollow,
  setCardArtVanilla,
} from '../xs/launcher/cardArtPolicy.ts';

// 1. Canonical key normalization & _sfw stripping
assert.equal(canonicalCardKey('UT_HandCard_10001_sfw.png'), 'UT_HandCard_10001');
assert.equal(canonicalCardKey('cards/UT_HandCard_10002_SFW.jpg?v=1'), 'UT_HandCard_10002');
assert.equal(canonicalCardKey('UT_Event_30001'), 'UT_Event_30001');
assert.equal(canonicalCardKey('_sfw'), '_sfw');

// 2. Relative path sanitization (blocks traversal, drives, hidden files, deep nesting)
assert.equal(sanitizeRelativeCardFile('pack1\\猫猫 (1).png'), 'pack1/猫猫 (1).png');
assert.equal(sanitizeRelativeCardFile('/sub/card.jpg'), 'sub/card.jpg');
assert.equal(sanitizeRelativeCardFile('../secret.png'), '');
assert.equal(sanitizeRelativeCardFile('C:\\Users\\a.png'), '');
assert.equal(sanitizeRelativeCardFile('.hidden.png'), '');
assert.equal(sanitizeRelativeCardFile('a/b/c/d.png'), '');

// 3. UTF-8 percent-encoding parity with C# CardArtChoicePolicy.EncodeToken
const unicodeName = 'pack1/猫猫 (1).png';
const encoded = encodeCardToken(unicodeName);
assert.ok(!encoded.includes(' ') && !encoded.includes('猫'));
assert.ok(encoded.includes('pack1/'));
assert.equal(decodeCardToken(encoded), unicodeName);

// 4. Wire-format round-trip matching C# & Rust format:
// UT_HandCard_10001=V;UT_HandCard_10002=C:0:cat%20pic.png
let choices = '';
choices = setCardArtVanilla(choices, 'UT_HandCard_10001');
choices = setCardArtCustom(choices, 'UT_HandCard_10002', 'cat pic.png');
choices = setCardArtCustom(choices, 'UT_HandCard_10003', unicodeName, CARD_ART_CROP_FIT);
assert.equal(countCardArtChoices(choices), 3);
assert.ok(choices.startsWith('UT_HandCard_10001=V;UT_HandCard_10002=C:0:cat%20pic.png;'));

const parsed = parseCardArtChoices(choices);
assert.equal(serializeCardArtChoices(parsed), choices);

assert.deepEqual(getCardArtEntry(choices, 'ut_handcard_10001_sfw'), {
  mode: CARD_ART_MODE_VANILLA,
  crop: CARD_ART_CROP_FOLLOW,
  file: '',
});
assert.deepEqual(getCardArtEntry(choices, 'UT_HandCard_10002'), {
  mode: CARD_ART_MODE_CUSTOM,
  crop: CARD_ART_CROP_FOLLOW,
  file: 'cat pic.png',
});
assert.deepEqual(getCardArtEntry(choices, 'UT_HandCard_10003'), {
  mode: CARD_ART_MODE_CUSTOM,
  crop: CARD_ART_CROP_FIT,
  file: unicodeName,
});

// Preserves unknown future keys untouched across edits
const withUnknown = `${choices};UT_HandCard_99999=C:1:future.png`;
const afterEdit = setCardArtCrop(withUnknown, 'UT_HandCard_10002', CARD_ART_CROP_COVER);
assert.equal(getCardArtEntry(afterEdit, 'UT_HandCard_10002').crop, CARD_ART_CROP_COVER);
assert.equal(getCardArtEntry(afterEdit, 'UT_HandCard_99999').file, 'future.png');

const afterFollow = setCardArtFollow(afterEdit, 'UT_HandCard_10001');
assert.equal(getCardArtEntry(afterFollow, 'UT_HandCard_10001').mode, CARD_ART_MODE_FOLLOW);
assert.equal(countCardArtChoices(afterFollow), 3);

// 5. Effective crop resolution
assert.equal(effectiveCardCrop(CARD_ART_CROP_FOLLOW, 0), CARD_ART_CROP_COVER);
assert.equal(effectiveCardCrop(CARD_ART_CROP_FOLLOW, 1), CARD_ART_CROP_FIT);
assert.equal(effectiveCardCrop(CARD_ART_CROP_FIT, 0), CARD_ART_CROP_FIT);
assert.equal(effectiveCardCrop(CARD_ART_CROP_COVER, 1), CARD_ART_CROP_COVER);

// 6. Auto-bind filename matching (key, ID, normalized title)
assert.equal(matchesCardAutoBind('UT_HandCard_10001.png', 'UT_HandCard_10001', 10001, '攻击'), true);
assert.equal(matchesCardAutoBind('sub/10001.jpg', 'UT_HandCard_10001', 10001, '攻击'), true);
assert.equal(matchesCardAutoBind('全力 攻击（加强）.png', 'UT_HandCard_10009', 10009, '全力攻击(加强)'), true);
assert.equal(matchesCardAutoBind('unrelated.png', 'UT_HandCard_10001', 10001, '攻击'), false);

const bound = autoBindCardArtChoices(
  '',
  ['UT_HandCard_10001.png', '防御.jpg', 'extra.png'],
  [
    { imageKey: 'UT_HandCard_10001', id: 10001, name: '攻击' },
    { imageKey: 'UT_HandCard_10002', id: 10002, name: '防御' },
  ],
);
assert.equal(bound.matched, 2);
assert.equal(getCardArtEntry(bound.choices, 'UT_HandCard_10001').file, 'UT_HandCard_10001.png');
assert.equal(getCardArtEntry(bound.choices, 'UT_HandCard_10002').file, '防御.jpg');

console.log('card_art_policy ok');
