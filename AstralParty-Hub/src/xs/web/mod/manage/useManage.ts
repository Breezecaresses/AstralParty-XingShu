import { createContext, useContext, useEffect, useId, useState } from 'react';
import { openPlatformAuthModal } from '../../../../shared/platformAccountClient';
import type { WorkshopModItem } from '../../../../shared/workshopClient';
import { useEdits, type Troubles } from '../../form/useEdits';
import { useSaving, type Saving } from '../../form/useSaving';
import type { WebMod } from '../../mods/webMod';
import { useZh } from '../../shell';

/** 管理界面的几节，也是左边那列节名的顺序。 */
export type PartId = 'version' | 'intro' | 'pictures' | 'updates' | 'details' | 'remove';

/** 现在登录的是谁：能管理它的（作者或者管理员）、别人、没有登录。刚换了账号，还没有读到的是 unsure。 */
export type Who = 'author' | 'other' | 'out' | 'unsure';

/** 还没有落定的东西：draft 是写了没有保存的，task 是正在保存或上传的。 */
export type Loose = 'draft' | 'task';

export interface Manage {
  item: WorkshopModItem;
  mod: WebMod;
  /** 管理员传的版本不用等审核。 */
  admin: boolean;
  /** 是不是作者自己。管理员替别人管理时不是。 */
  own: boolean;
  /** 现在登录的是谁。登录过期了、换成了别人的账号，填了一半的这一屏还留着，但不能保存。 */
  who: Who;
  /** 哪一节里有还没落定的东西，没有了就给 null。key 用来分开同一节里的几处。 */
  mark: (part: PartId, key: string, what: Loose | null) => void;
  /** 服务器给了新数据。 */
  took: (item: WorkshopModItem) => void;
  /** 向服务器写东西都从这里过，好知道是不是有几个同时在进行、哪一节没有成功。 */
  during: <T>(part: PartId, job: () => Promise<T>) => Promise<T>;
}

export const ManageContext = createContext<Manage | null>(null);

export function useManage(): Manage {
  const manage = useContext(ManageContext);
  if (!manage) throw new Error('这个部件只能放在管理界面里');
  return manage;
}

/** 保存一次。没有登录时先请人登录；登录的是别人时就地说明，填的东西都不动。 */
export function useTask(part: PartId): Saving<WorkshopModItem | null> {
  const zh = useZh();
  const { who, mark, took, during } = useManage();
  const key = useId();
  const saving = useSaving();
  const { busy } = saving;
  /** 登录的是别人时点了保存。换回原来的账号以后，这句说明自己收起来。 */
  const [refused, setRefused] = useState(false);
  useEffect(() => {
    if (who !== 'other') setRefused(false);
  }, [who]);

  useEffect(() => {
    if (!busy) return undefined;
    mark(part, key, 'task');
    return () => mark(part, key, null);
  }, [busy, key, mark, part]);

  return {
    ...saving,
    said: refused ? { good: false, text: zh ? '当前登录的账号不能管理这个模组，换回原来的账号后才能保存。' : 'This account cannot manage this mod. Switch back to the one you used before to save.' } : saving.said,
    run: async (job, done) => {
      if (busy) return false;
      if (who === 'other') {
        setRefused(true);
        return false;
      }
      if (who === 'out') {
        openPlatformAuthModal('login');
        return false;
      }
      return saving.run(async () => {
        const result = await during(part, job);
        if (result) took(result);
        return result;
      }, done);
    },
  };
}

/** 一节里的一张表。写了没保存的，记在这一节的名下。 */
export function useForm<T extends object>(part: PartId, base: T, check: (now: T, changes: Partial<T>) => Troubles<T>) {
  const { mark } = useManage();
  const key = useId();
  const { loose, ...form } = useEdits(base, check, useTask(part));
  useEffect(() => {
    if (!loose) return undefined;
    mark(part, key, 'draft');
    return () => mark(part, key, null);
  }, [loose, key, mark, part]);
  return form;
}
