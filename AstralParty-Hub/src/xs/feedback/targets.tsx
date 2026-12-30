import { SYSTEM_TARGETS } from './facts';

/** 能选“哪里有问题”的模组。 */
export interface TargetMod {
  id: string;
  slug?: string;
  name: string;
}

export const modOf = (mods: readonly TargetMod[], id: string | undefined) => (id ? mods.find((mod) => mod.id === id || mod.slug === id) : undefined);

/** 下拉框里“哪里有问题”的几组。写成函数，不写成组件：网页的下拉框要直接读到 option。 */
export const targetOptions = (mods: readonly TargetMod[], zh: boolean) => (
  <>
    <optgroup label={zh ? '星枢' : 'XingShu'}>
      {SYSTEM_TARGETS.map((s) => (
        <option key={s.id} value={s.id}>
          {zh ? s.zh : s.en}
        </option>
      ))}
    </optgroup>
    {mods.length > 0 && (
      <optgroup label={zh ? '模组' : 'Mods'}>
        {mods.map((m) => (
          <option key={m.id} value={m.id}>
            {m.name}
          </option>
        ))}
      </optgroup>
    )}
  </>
);
