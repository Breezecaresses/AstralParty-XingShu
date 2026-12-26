import { createPlatformCollection, deletePlatformCollection, getPlatformAccountSnapshot, togglePlatformModFavorite, updatePlatformCollectionMod, type usePlatformAccount } from '../../../shared/platformAccountClient.ts';
import { inTurn } from '../inTurn.ts';

/**
 * 旧网页上“关注”和“收藏”是两样东西，做的事一样。新网页合成一样：有一个就算收藏过，取消时两个都取消。
 * 收藏夹是另一回事：放进收藏夹的，不一定点过收藏。
 */

type Account = Pick<ReturnType<typeof usePlatformAccount>, 'follows' | 'bookmarks' | 'collections'>;

export const isSaved = ({ follows, bookmarks }: Pick<Account, 'follows' | 'bookmarks'>, id: string) => bookmarks.includes(id) || follows.includes(id);

/** 收藏、关注和所有收藏夹里的，合起来去掉重复的。先放进来的在前面。 */
export const everySaved = ({ follows, bookmarks, collections }: Account): string[] => [...new Set([...bookmarks, ...follows, ...collections.flatMap((folder) => folder.modIds)])];

/* 下面几件都排在一条队里：每次答复都带着一整份清单，连着点几个时，晚到的旧清单会盖掉新的。 */
const LINE = 'saved';

/** 接口只有“切换”。以为没收藏、其实早就收藏过的，这一下会变成取消，再切回来。 */
export const save = (id: string): Promise<void> =>
  inTurn(LINE, async () => {
    const { active } = await togglePlatformModFavorite(id, 'bookmark');
    if (!active) await togglePlatformModFavorite(id, 'bookmark');
  });

/** 同样，别处已经取消了的，这一下会变成收藏，再切回去。 */
async function drop(id: string) {
  const { follows, bookmarks } = getPlatformAccountSnapshot();
  for (const [kind, list] of [['bookmark', bookmarks], ['follow', follows]] as const) {
    if (!list.includes(id)) continue;
    const { active } = await togglePlatformModFavorite(id, kind);
    if (active) await togglePlatformModFavorite(id, kind);
  }
}

export const unsave = (id: string): Promise<void> => inTurn(LINE, () => drop(id));

export const moveInto = (folder: string, id: string, inside: boolean) => inTurn(LINE, () => updatePlatformCollectionMod(folder, id, inside ? 'add' : 'remove'));

export const newFolder = (name: string) => inTurn(LINE, () => createPlatformCollection({ name, description: '' }));

export const dropFolder = (folder: string) => inTurn(LINE, () => deletePlatformCollection(folder));

/** 全都拿掉：收藏和每一个收藏夹里的。 */
export const forget = (id: string): Promise<void> =>
  inTurn(LINE, async () => {
    await drop(id);
    for (const folder of getPlatformAccountSnapshot().collections) if (folder.modIds.includes(id)) await updatePlatformCollectionMod(folder.id, id, 'remove');
  });
