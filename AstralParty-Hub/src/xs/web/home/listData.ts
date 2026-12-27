import { dayOf } from '../mod/when.ts';
import { updatedOf } from '../mods/filters.ts';
import type { WebMod } from '../mods/webMod.ts';

/** 清单里的一段。lead 是名字下面的一句说明。 */
export interface Part {
  name: string;
  lead?: string;
  mods: readonly WebMod[];
}

/** 今年不显示年份。翻到下一年或本地时差变化时，原来的日期文字不能再用。 */
export function listCalendar(): string {
  const local = new Date();
  return `${local.getFullYear()}/${local.getTimezoneOffset()}`;
}

/** 指针移动时只换选中的行和旁边的介绍。每份清单只整理一次位置和日期。 */
export function listData(parts: readonly Part[], dated: boolean, zh: boolean) {
  const byId = new Map<string, WebMod>();
  const labels = new Map<WebMod, string>();
  const groups = parts.map((part) => {
    const ids = new Set<string>();
    for (const mod of part.mods) {
      // 保留原来从上往下找的顺序，换筛选后找不到就看第一行。
      if (!byId.has(mod.id)) byId.set(mod.id, mod);
      ids.add(mod.id);
      if (dated) {
        const day = dayOf(updatedOf(mod.item), zh);
        labels.set(mod, day && (zh ? `${day}更新` : `Updated ${day}`));
      }
    }
    return { part, ids };
  });
  const first = byId.values().next().value;
  return {
    groups,
    pointed: (id: string) => byId.get(id) ?? first,
    last: dated ? (mod: WebMod) => labels.get(mod) ?? '' : undefined,
  };
}
