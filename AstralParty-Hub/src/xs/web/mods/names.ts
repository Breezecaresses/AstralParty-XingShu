/** 模组的名字和说明怎么拆开来用。官方模组有写好的断行和短说明（见 launcher/modCopy.ts），这里管其余的。 */

/** 清单和牌上写的名字：版本号、“Mod”和“by 某某”不写，旁边都另有地方写着。介绍页里仍然写全。 */
export function tidyName(name: string): string {
  const tidy = name
    .replace(/\s+/gu, ' ')
    .replace(/\s*[（(]\s*by\s*[^（）()]*[）)]/iu, '')
    .replace(/\s*[-—–]\s*by\s*.*$/iu, '')
    .replace(/\s+v?\d+(\.\d+)+\s*$/iu, '')
    .replace(/\s*(\bmods?\b|的?模组)\s*(?=$|[（(])/iu, '')
    .trim();
  return [...tidy].length >= 2 ? tidy : name.trim();
}

/** 牌上的名字，最多两行。“魔女审判 · 橘雪梨替换侦探整合包”这种，后半句才说清是哪一个。 */
export function cardName(name: string): string {
  const { title, sub } = splitName(tidyName(name));
  const said = (sub.includes('替换') ? sub : title).replace(/整合包$/u, '').trim();
  return [...said].length >= 2 ? said : title;
}

/** “黑旗袍（失控凤凰）· 姬梦枫原皮与赛季皮全量整合包”拆成前面的名字和后面的补充。 */
export function splitName(name: string): { title: string; sub: string } {
  const [title, ...rest] = name.split(/\s*[·|｜]\s*/u).filter(Boolean);
  return rest.length && [...title].length >= 2 ? { title, sub: rest.join('，') } : { title: name.trim(), sub: '' };
}

/** 名字写在前，补充写在后。“魔女审判 · 橘雪梨替换侦探整合包”这种，后半句才说清是哪一个，放到前面来。 */
export function headAndSub(name: string): { head: string; sub: string } {
  const { title, sub } = splitName(name);
  return sub.includes('替换') ? { head: cardName(name), sub: title } : { head: title, sub };
}

/**
 * 去掉开头的“原作者：某某（许可证）。”。清单和首页旁边已经写了作者，说明从正文说起；介绍页里仍然写全。
 */
export function plainText(text: string, author = ''): string {
  const whole = text.trim();
  const credit = whole.match(/^原作者[：:]\s*/u);
  if (!credit) return whole;
  const after = whole.slice(credit[0].length);
  const rest = author && after.startsWith(author) ? after.slice(author.length) : after.replace(/^[^，。；;,\n]*/u, '');
  return rest.replace(/^(\s*[（(][^（）()]*[）)])+/u, '').replace(/^[\s，。；;,]+/u, '') || whole;
}

/** 介绍里的第一句，给一行说明用。句子太长就不截，由样式省略。 */
export function firstSentence(text: string, author = ''): string {
  // 整行只有“功能：”这种小标题的不算一句，看下一行；列成一条条的，去掉前面的点和编号。
  const line = plainText(text, author)
    .split('\n')
    .map((one) => one.replace(/^\s*(?:[-*•]|\d+[.、)）](?!\d))\s*/u, '').trim())
    .find((one) => one && !/[：:]$/u.test(one)) ?? '';
  // 不用“前面是句号”那种写法（后行断言）：iOS 16.3 及更早不认识，整个页面都会打不开。
  const first = line.match(/^[^。！？!?；;]*[。！？!?；;]?/u)?.[0] ?? '';
  return first.replace(/[。；;\s]+$/u, '');
}
