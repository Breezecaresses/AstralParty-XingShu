import { channelName } from '../mods/platforms.ts';

const PC = ['STEAM_CN', 'TAPTAP', 'BILIBILI', 'WEGAME'];
const PHONE = ['ANDROID_CN', 'PE', 'MOBILE'];

/**
 * 在哪里能用，写成一句：四个电脑渠道都有，就写“电脑”，不一个个列；只有其中几个的，照实写出是哪几个。
 * “电脑和安卓”“电脑”“Steam 和安卓”“Steam、TapTap 和安卓”。
 */
export function placesOf(platforms: readonly string[], zh: boolean): string {
  const pc = platforms.filter((code) => !PHONE.includes(code) && code !== 'PC');
  const every = platforms.includes('PC') || PC.every((code) => pc.includes(code));
  const names = every ? [zh ? '电脑' : 'PC'] : pc.map((code) => channelName(code, zh));
  if (platforms.some((code) => PHONE.includes(code))) names.push(channelName('ANDROID_CN', zh));
  const last = names.pop() ?? '';
  if (!names.length) return last;
  if (!zh) return `${names.join(', ')} and ${last}`;
  // 字母和汉字之间空一格。
  const and = `${/[A-Za-z]$/u.test(names[names.length - 1]) ? ' ' : ''}和${/^[A-Za-z]/u.test(last) ? ' ' : ''}`;
  return names.join('、') + and + last;
}
