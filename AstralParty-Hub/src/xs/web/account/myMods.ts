import { fetchMyWorkshopProjects } from '../../../shared/platformAccountClient.ts';
import type { WorkshopModItem } from '../../../shared/workshopClient.ts';
import { soundItems } from '../mods/soundItems.ts';

/** 最多等这么久。一直没有答复的，请人重新读取。 */
const WAIT = 15_000;

type Items = readonly WorkshopModItem[];

/**
 * “我的模组”上次读到的那一份。去管理页改完回来，先照它画，同时读新的：
 * 停在刚才的地方，不用从头等。
 */
let kept: { user: string; items: Items } | null = null;

export const lastOf = (user: string) => (kept?.user === user ? kept.items : null);

/** 正在读几份，和从开始读到现在新投的（added）、改过的、删掉的（next 是空的）。读到的可能是改之前的，到了以后再套一遍。 */
let reading = 0;
const since = new Map<string, { next: WorkshopModItem | null; added: boolean }>();

/** 正开着的清单，这一份变了要跟着变。 */
const hearing = new Set<() => void>();
export const watchMine = (hear: () => void) => {
  hearing.add(hear);
  return () => {
    hearing.delete(hear);
  };
};
const tell = () => hearing.forEach((hear) => hear());

/** 人离开投稿那一页以后，没有投稿成功的那一个。那一页已经不在了，原因只能写在别处。 */
export interface Lost {
  user: string;
  name: string;
  why: string;
}
let lost: Lost | null = null;
export const lostOf = (user: string) => (lost?.user === user ? lost : null);
export function setLost(next: Lost | null) {
  if (lost === next) return;
  lost = next;
  tell();
}

const swapped = (items: Items, id: string, next: WorkshopModItem | null): Items => items.flatMap((item) => (item.id !== id ? [item] : next ? [next] : []));

export async function readMine(user: string, wait = WAIT): Promise<Items> {
  let timer: ReturnType<typeof setTimeout> | undefined;
  const late = new Promise<never>((_, reject) => {
    timer = setTimeout(() => reject(new Error('')), wait);
  });
  reading += 1;
  try {
    let items: Items = soundItems(await Promise.race([fetchMyWorkshopProjects(), late]));
    for (const [id, { next, added }] of since) items = added && next && !items.some((item) => item.id === id) ? [next, ...items] : swapped(items, id, next);
    kept = { user, items };
    tell();
    return items;
  } finally {
    clearTimeout(timer);
    reading -= 1;
    if (!reading) since.clear();
  }
}

/** 刚投的一个，排在最前面。去看清单时先照它画，同时读新的。 */
export function addMine(user: string, item: WorkshopModItem) {
  if (reading) since.set(item.id, { next: item, added: true });
  if (kept?.user !== user) return;
  kept = { user, items: [item, ...kept.items.filter(({ id }) => id !== item.id)] };
  tell();
}

/** 刚改过、刚删掉的（next 是空的）：这一份跟着变，回来时看到的就是新的。 */
export function changeMine(id: string, next: WorkshopModItem | null) {
  if (reading) since.set(id, { next, added: since.get(id)?.added ?? false });
  if (!kept) return;
  kept = { ...kept, items: swapped(kept.items, id, next) };
  tell();
}
