import { pictureOf, type Picture } from './draw';
import rows from './heroes.generated.json' with { type: 'json' };

const known = new Map<number, Picture>();

/** 一个角色的小方格画。游戏刚出的角色这里还没有。 */
export function heroPicture(id: number): Picture | undefined {
  const text = (rows as Record<string, string>)[id];
  if (text && !known.has(id)) known.set(id, pictureOf(text));
  return known.get(id);
}
