/**
 * 加速模组的按键：浏览器的编号换成游戏认的名字，再换成给玩家看的字。
 */
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { bindingLabel, bindingOf, hasUnknown, isModifierCode, keyOfCode, keyOfMouse, LONE_CTRL, takenBy } from '../xs/launcher/gameSpeedKeys.ts';

const none = { ctrlKey: false, shiftKey: false, altKey: false };

// 1. 编号换名字，换不了的返回空。
const names: Array<[string, string]> = [
  ['KeyA', 'A'], ['KeyZ', 'Z'], ['Digit0', 'Alpha0'], ['Digit9', 'Alpha9'], ['F1', 'F1'], ['F15', 'F15'],
  ['Equal', 'Equals'], ['Backquote', 'BackQuote'], ['BracketLeft', 'LeftBracket'], ['ArrowUp', 'UpArrow'], ['Enter', 'Return'],
  ['Numpad7', 'Keypad7'], ['NumpadAdd', 'KeypadPlus'], ['NumpadDecimal', 'KeypadPeriod'], ['NumpadEnter', 'KeypadEnter'],
];
for (const [code, key] of names) assert.equal(keyOfCode(code), key, code);
for (const code of ['', 'F0', 'F16', 'Escape', 'Backspace', 'CapsLock', 'ControlLeft', 'IntlBackslash', 'NumpadEqual', 'Keya']) {
  assert.equal(keyOfCode(code), '', code);
}
assert.deepEqual([0, 1, 2, 3, 4, 5].map(keyOfMouse), ['', '', '', 'Mouse3', 'Mouse4', '']);
assert.ok(isModifierCode('AltRight') && isModifierCode('MetaLeft') && !isModifierCode('KeyA'));

// 2. 修饰键的顺序固定，主键认不出来就整个不算。
assert.equal(bindingOf(none, 'F6'), 'F6');
assert.equal(bindingOf({ ctrlKey: true, shiftKey: true, altKey: true }, 'F6'), 'Ctrl+Shift+Alt+F6');
assert.equal(bindingOf({ ...none, altKey: true }, ''), '');

// 3. 给玩家看的字。
const labels: Array<[string, string, string]> = [
  ['', '', ''],
  [LONE_CTRL, '左 Ctrl', 'Left Ctrl'],
  ['Alt+Equals', 'Alt + =', 'Alt + ='],
  ['Alt+Minus', 'Alt + -', 'Alt + -'],
  ['Ctrl+Shift+F6', 'Ctrl + Shift + F6', 'Ctrl + Shift + F6'],
  ['Alpha1', '1', '1'],
  ['A', 'A', 'A'],
  ['Keypad3', '小键盘 3', 'Numpad 3'],
  ['Ctrl+KeypadPlus', 'Ctrl + 小键盘 +', 'Ctrl + Numpad +'],
  ['Space', '空格', 'Space'],
  ['Mouse3', '鼠标侧键（后退）', 'Mouse back'],
  // 游戏能用、启动器录不了的键，以及认不出来的内容，显示原名。
  ['CapsLock', 'CapsLock', 'CapsLock'],
  ['Ctrl+Backspace', 'Ctrl + Backspace', 'Ctrl + Backspace'],
  ['Mouse5', 'Mouse5', 'Mouse5'],
  ['Pause', 'Pause', 'Pause'],
  ['Win+F5', 'Win+F5', 'Win+F5'],
  ['Alt+', 'Alt+', 'Alt+'],
  ['constructor', 'constructor', 'constructor'],
];
for (const [binding, zh, en] of labels) {
  assert.equal(bindingLabel(binding, true), zh);
  assert.equal(bindingLabel(binding, false), en);
}

// 4. 四项之间不能重复；没有设的不算重复。
const keys = { toggle: LONE_CTRL, faster: 'Alt+Equals', slower: 'Alt+Minus', hold: '' };
assert.equal(takenBy(keys, 'hold', 'Alt+Equals'), 'faster');
assert.equal(takenBy(keys, 'faster', 'Alt+Equals'), null);
assert.equal(takenBy(keys, 'toggle', ''), null);
assert.equal(takenBy(keys, 'toggle', 'F6'), null);
assert.equal(takenBy({ ...keys, slower: 'CapsLock' }, 'hold', 'Alt+Minus'), null);

// 还不知道的不等于没有设，也不拿默认的按键去挡玩家。
const nothing = { on: null, engine: null, speed: null, step: null, toggle: null, faster: null, slower: null, hold: null };
assert.equal(takenBy(nothing, 'hold', 'Alt+Equals'), null);
assert.ok(hasUnknown(nothing) && hasUnknown({ ...nothing, on: false, engine: 'game', speed: 2, step: 0.5, ...keys, hold: null }));
assert.ok(!hasUnknown({ on: false, engine: 'game', speed: 0, step: 0.5, ...keys }), '关着、没有设按键，都是知道的');
assert.ok(hasUnknown({ on: false, engine: 'game', speed: 2, step: null, ...keys }), '还不知道每次加减多少');

// 5. 启动器能录下的有名字的键，后端都认；后端认的，这里都录得到。
const backend = readFileSync(new URL('../../src-tauri/src/game_speed.rs', import.meta.url), 'utf8');
const listed = /NAMED_KEYS: &\[&str\] = &\[([\s\S]*?)\];/.exec(backend)?.[1].match(/\w+/g) ?? [];
const source = readFileSync(new URL('../xs/launcher/gameSpeedKeys.ts', import.meta.url), 'utf8');
const codes = [...source.matchAll(/^ {2}\['(\w+)', '\w+',/gm)].map(([, code]) => code);
assert.deepEqual([...codes.map(keyOfCode), 'Mouse3', 'Mouse4'].sort(), [...listed].sort());

console.log('launcher game speed keys: ok');
