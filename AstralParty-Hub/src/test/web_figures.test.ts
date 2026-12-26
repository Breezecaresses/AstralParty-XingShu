import assert from 'node:assert/strict';
import { readdirSync } from 'node:fs';
import { cellAt, gifOf, lift, pathsOf, pictureOf } from '../xs/web/figures/draw.ts';
import gameCatalog from '../shared/gameCatalog.generated.json' with { type: 'json' };
import chips from '../xs/web/figures/chips.generated.json' with { type: 'json' };
import heroes from '../xs/web/figures/heroes.generated.json' with { type: 'json' };
import maps from '../xs/web/figures/maps.generated.json' with { type: 'json' };

/** 照 GIF 的规定读回来：一格一个颜色，透明的是 null。只认这里写得出来的那种。 */
function readGif(address: string) {
  const bytes = Buffer.from(address.replace('data:image/gif;base64,', ''), 'base64');
  assert.equal(bytes.toString('latin1', 0, 6), 'GIF89a');
  const [wide, high] = [bytes.readUInt16LE(6), bytes.readUInt16LE(8)];
  assert.equal(bytes[10], 0xf6, '有一张 128 种颜色的表');
  let at = 13 + 128 * 3;
  assert.deepEqual([...bytes.subarray(at, at + 8)], [0x21, 0xf9, 4, 1, 0, 0, 0, 0], '第 0 种颜色是透明');
  at += 8;
  assert.equal(bytes[at], 0x2c);
  assert.deepEqual([bytes.readUInt16LE(at + 5), bytes.readUInt16LE(at + 7), bytes[at + 9]], [wide, high, 0]);
  at += 10;
  assert.equal(bytes[at], 7);
  at += 1;
  const codes: number[] = [];
  while (bytes[at]) {
    codes.push(...bytes.subarray(at + 1, at + 1 + bytes[at]));
    at += 1 + bytes[at];
  }
  assert.equal(bytes[at + 1], 0x3b);
  assert.equal(at + 2, bytes.length, '后面没有多余的');
  assert.equal(codes[0], 128, '先清空编码表');
  assert.equal(codes.pop(), 129, '最后是结束');
  // 清空以后每读一个编码（头一个除外）表里多一项，到第 256 项编码就变成 9 位：不能走到那里。
  let since = 0;
  const cells: number[] = [];
  for (const code of codes) {
    if (code === 128) since = 0;
    else {
      since += 1;
      assert.ok(since <= 126, '两次清空之间太长，后面会读错');
      assert.ok(code < 128);
      cells.push(code);
    }
  }
  assert.equal(cells.length, wide * high);
  return { wide, high, cells: cells.map((code) => (code ? bytes.toString('hex', 13 + code * 3, 16 + code * 3) : null)) };
}

// 图鉴里每个角色、每张地图都要有。游戏出了新的，重新运行 tools/export_web_figures.py。
const files = readdirSync(new URL('../../public/catalog/', import.meta.url));
const heroIds = files.flatMap((name) => name.match(/^UT_AccountHeadShot_709(\d+)\.webp$/u)?.[1] ?? []).map((tail) => (Number(tail) > 100 ? Number(tail) : 100 + Number(tail)));
const mapIds = files.flatMap((name) => name.match(/^UT_MapPreview_(\d+)\.webp$/u)?.[1] ?? []).map(Number);
assert.ok(heroIds.length >= 38 && mapIds.length >= 17);
assert.deepEqual(Object.keys(heroes).map(Number), [...heroIds].sort((a, b) => a - b), '角色的小人和图鉴对不上，要重新生成');
assert.deepEqual(Object.keys(maps).map(Number), [...mapIds].sort((a, b) => a - b), '地图的小图和图鉴对不上，要重新生成');

// 筹码：编号和图名照着图鉴，图都在。
assert.deepEqual(chips, Object.fromEntries(gameCatalog.chips.map(({ id, image }) => [id, image.replace('UT_Relic_', '')])), '筹码的图名和图鉴对不上，要重新生成');
assert.deepEqual(Object.values(chips).filter((name) => !files.includes(`UT_Relic_${name}.webp`)), [], '有筹码的图不在');

const all = [
  ...Object.entries(heroes).map(([id, text]) => ({ id, text, side: 16 })),
  ...Object.entries(maps).flatMap(([id, [small, big]]) => [{ id, text: small, side: 16 }, { id, text: big, side: 30 }]),
];
for (const { id, text, side } of all) {
  const picture = pictureOf(text);
  assert.equal(picture.side, side, id);
  assert.ok(picture.colours.length > 2 && picture.colours.length <= 40, id);
  assert.ok(picture.colours.every((colour) => /^[\da-f]{6}$/u.test(colour)), id);
  assert.ok(picture.cells.every((cell) => Number.isInteger(cell) && cell >= -2 && cell < picture.colours.length), id);
  assert.ok(picture.cells.includes(-2), `${id} 有描边`);
  assert.ok(picture.cells.filter((cell) => cell > -1).length > side * side * 0.3, `${id} 不是空的`);
  for (const dark of [false, true]) {
    const read = readGif(gifOf(picture, dark));
    assert.deepEqual([read.wide, read.high], [side, side]);
    assert.deepEqual(read.cells, picture.cells.map((cell) => (cell === -1 ? null : cell === -2 ? (dark ? '0d0a14' : '221e2e') : dark ? lift(picture.colours[cell]) : picture.colours[cell])), `${id} 画出来和存着的一样`);
  }
}

// 太暗的提亮，亮的不动，提亮以后还是原来的先后。
assert.equal(lift('ffffff'), 'ffffff');
assert.equal(lift('3affff'), '3affff');
const light = (colour: string) => parseInt(colour.slice(0, 2), 16);
assert.ok(light(lift('000000')) > 40 && light(lift('2b2b2b')) > light('2b2b2b'));
assert.ok(light(lift('101010')) < light(lift('303030')) && light(lift('505050')) < light(lift('5a5a5a')));
assert.match(lift('050a0f'), /^[\da-f]{6}$/u);

// 放大：一格不多一格不少，两个叠在一起时后面的盖住前面的。
const dot = pictureOf('ff0000|0#.0');
const [R, E] = ['ff0000', '221e2e'];
assert.deepEqual(readGif(gifOf(dot, false, 3)), {
  wide: 6,
  high: 6,
  cells: [...Array(3).fill([R, R, R, E, E, E]), ...Array(3).fill([null, null, null, R, R, R])].flat(),
}, '一格画成三个点宽');
assert.deepEqual(dot, { side: 2, colours: ['ff0000'], cells: [0, -2, -1, 0] });
const alone = new Map(pathsOf([{ picture: dot, x: 3, y: 5 }]));
assert.deepEqual([...alone.keys()], [lift('ff0000'), '0d0a14']);
assert.equal(alone.get(lift('ff0000')), cellAt(3, 5) + cellAt(4, 6));
assert.equal(alone.get('0d0a14'), cellAt(4, 5));
const over = new Map(pathsOf([{ picture: dot, x: 0, y: 0 }, { picture: pictureOf('ffffff|0000'), x: 1, y: 0 }]));
assert.equal(over.get('ffffff'), [cellAt(1, 0), cellAt(1, 1), cellAt(2, 0), cellAt(2, 1)].join(''), '盖住的那两格换成后面的颜色');
assert.equal(over.get(lift('ff0000')), cellAt(0, 0));
assert.equal(over.has('0d0a14'), false);
assert.match(cellAt(10, 0), /^M10\.21 0\.05h/u);

console.log('[OK] 角色和地图的小方格画、筹码的图：齐全、画得对');
