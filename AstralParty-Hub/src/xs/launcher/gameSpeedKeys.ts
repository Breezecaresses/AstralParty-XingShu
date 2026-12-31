/**
 * 加速模组的按键：浏览器报的按键编号换成游戏认的名字（Unity KeyCode），再换成给玩家看的字。
 * 能用哪些键和后端 game_speed.rs 是同一份规矩，改一边要改另一边。
 */

export type SpeedKeyField = 'toggle' | 'faster' | 'slower' | 'hold';
/** 空字串是没有设，null 是还不知道：玩家更新后还没进过游戏，游戏没有写过。 */
export type SpeedKeys = Record<SpeedKeyField, string | null>;

/** 加速方式：game 是“游戏内”，system 是“系统组件”。 */
export type SpeedEngine = 'game' | 'system';

export interface GameSpeed extends SpeedKeys {
  on: boolean | null;
  engine: SpeedEngine | null;
  speed: number | null;
  /** 每按一次加减多少倍。 */
  step: number | null;
}

/** 还有哪一项不知道。知道全了才能当作游戏里现在的设置。 */
export const hasUnknown = (settings: GameSpeed): boolean =>
  [settings.on, settings.engine, settings.speed, settings.step, settings.toggle, settings.faster, settings.slower, settings.hold].some((value) => value === null);

/** 只有“开关加速”可以单独用它，别的修饰键都不能单独用。 */
export const LONE_CTRL = 'LeftControl';

/** 浏览器编号、游戏名字、中文、英文。英文不写的和中文一样。 */
const NAMED: Array<[code: string, key: string, zh: string, en?: string]> = [
  ['ArrowUp', 'UpArrow', '方向键上', 'Up'],
  ['ArrowDown', 'DownArrow', '方向键下', 'Down'],
  ['ArrowLeft', 'LeftArrow', '方向键左', 'Left'],
  ['ArrowRight', 'RightArrow', '方向键右', 'Right'],
  ['Equal', 'Equals', '='],
  ['Minus', 'Minus', '-'],
  ['Backquote', 'BackQuote', '`'],
  ['BracketLeft', 'LeftBracket', '['],
  ['BracketRight', 'RightBracket', ']'],
  ['Backslash', 'Backslash', '\\'],
  ['Semicolon', 'Semicolon', ';'],
  ['Quote', 'Quote', "'"],
  ['Comma', 'Comma', ','],
  ['Period', 'Period', '.'],
  ['Slash', 'Slash', '/'],
  ['Space', 'Space', '空格', 'Space'],
  ['Tab', 'Tab', 'Tab'],
  ['Enter', 'Return', 'Enter'],
  ['Insert', 'Insert', 'Insert'],
  ['Delete', 'Delete', 'Delete'],
  ['Home', 'Home', 'Home'],
  ['End', 'End', 'End'],
  ['PageUp', 'PageUp', 'Page Up'],
  ['PageDown', 'PageDown', 'Page Down'],
  ['NumpadAdd', 'KeypadPlus', '小键盘 +', 'Numpad +'],
  ['NumpadSubtract', 'KeypadMinus', '小键盘 -', 'Numpad -'],
  ['NumpadMultiply', 'KeypadMultiply', '小键盘 *', 'Numpad *'],
  ['NumpadDivide', 'KeypadDivide', '小键盘 /', 'Numpad /'],
  ['NumpadDecimal', 'KeypadPeriod', '小键盘 .', 'Numpad .'],
  ['NumpadEnter', 'KeypadEnter', '小键盘 Enter', 'Numpad Enter'],
];
/** 鼠标侧键：浏览器和 Unity 都从 0 数起，3 是后退，4 是前进。 */
const MOUSE: Record<number, [key: string, zh: string, en: string]> = {
  3: ['Mouse3', '鼠标侧键（后退）', 'Mouse back'],
  4: ['Mouse4', '鼠标侧键（前进）', 'Mouse forward'],
};

const KEY_OF_CODE = new Map(NAMED.map(([code, key]) => [code, key]));
const WORDS = new Map<string, [string, string]>([
  ...NAMED.map(([, key, zh, en]): [string, [string, string]] => [key, [zh, en ?? zh]]),
  ...Object.values(MOUSE).map(([key, zh, en]): [string, [string, string]] => [key, [zh, en]]),
]);

export interface HeldKeys {
  ctrlKey: boolean;
  shiftKey: boolean;
  altKey: boolean;
}

/** 按住的修饰键，按游戏要求的顺序排。 */
export const heldNames = (held: HeldKeys): string[] =>
  [held.ctrlKey && 'Ctrl', held.shiftKey && 'Shift', held.altKey && 'Alt'].filter((name): name is string => Boolean(name));

export const isModifierCode = (code: string) => /^(Control|Shift|Alt|Meta)(Left|Right)$/.test(code);

/** 主键的游戏名字；游戏不认的返回空。 */
export function keyOfCode(code: string): string {
  const letter = /^Key([A-Z])$/.exec(code);
  if (letter) return letter[1];
  const digit = /^(Digit|Numpad)(\d)$/.exec(code);
  if (digit) return (digit[1] === 'Digit' ? 'Alpha' : 'Keypad') + digit[2];
  if (/^F([1-9]|1[0-5])$/.test(code)) return code;
  return KEY_OF_CODE.get(code) ?? '';
}

export const keyOfMouse = (button: number): string => MOUSE[button]?.[0] ?? '';

export const bindingOf = (held: HeldKeys, key: string): string => (key ? [...heldNames(held), key].join('+') : '');

/** 按键框里显示的字，例如“Alt + =”“左 Ctrl”。没有设时返回空，游戏能用而这里不认识的键显示原名。 */
export function bindingLabel(binding: string, zh: boolean): string {
  if (!binding) return '';
  if (binding === LONE_CTRL) return zh ? '左 Ctrl' : 'Left Ctrl';
  const parts = binding.split('+');
  const key = parts.pop() ?? '';
  if (!key || parts.some((part) => !['Ctrl', 'Shift', 'Alt'].includes(part))) return binding;
  const pad = /^Keypad(\d)$/.exec(key);
  const word = WORDS.get(key)?.[zh ? 0 : 1] ?? (pad ? `${zh ? '小键盘' : 'Numpad'} ${pad[1]}` : key.replace(/^Alpha(?=\d$)/, ''));
  return [...parts, word].join(' + ');
}

/** 这个按键已经给了哪一项；没有就返回 null。 */
export function takenBy(keys: SpeedKeys, field: SpeedKeyField, binding: string): SpeedKeyField | null {
  if (!binding) return null;
  return (['toggle', 'faster', 'slower', 'hold'] as const).find((other) => other !== field && keys[other] === binding) ?? null;
}
