/**
 * 游戏文件夹里其他插件的加载文件，和第一次使用时的几步。
 * 星枢只认得文件名，说不准是哪一家的，所以界面上只说“其他插件”和文件名，停不停用由玩家决定。
 */
export interface Loader {
  file: string;
  /** 换了一份文件就会变，用来记住玩家说过保留的是哪一份。 */
  stamp: string;
}

export interface OtherLoaders {
  /** 现在会随游戏一起加载的。 */
  active: Loader[];
  /** 由星枢移走、还能恢复的。 */
  aside: Loader[];
}

/** 玩家没有说过保留的那几个。 */
export const loadersToAsk = (loaders: OtherLoaders | null, kept: string[]): Loader[] =>
  (loaders?.active ?? []).filter((item) => !kept.includes(item.stamp));

export const fileNames = (list: Loader[], zh: boolean): string => list.map((item) => item.file).join(zh ? '、' : ', ');

/** 从本机存储读回来的东西不可信：只要文字，最多留 20 条。 */
export function readKept(raw: string | null): string[] {
  try {
    const value: unknown = JSON.parse(raw ?? '[]');
    return Array.isArray(value) ? value.filter((item): item is string => typeof item === 'string' && item.length <= 200).slice(-20) : [];
  } catch {
    return [];
  }
}

const keptKey = (installationId: string) => `xingshu.loaders.kept.${installationId}`;
/** 存不进去的，只在这次打开期间记着。 */
const unsaved = new Map<string, string[]>();

/** 玩家说过保留的是哪几份。 */
export function keptFor(installationId: string): string[] {
  const here = unsaved.get(installationId);
  if (here) return here;
  try {
    return readKept(localStorage.getItem(keptKey(installationId)));
  } catch {
    return [];
  }
}

export function rememberKept(installationId: string, list: string[]) {
  try {
    localStorage.setItem(keptKey(installationId), JSON.stringify(list));
    unsaved.delete(installationId);
  } catch {
    unsaved.set(installationId, list);
  }
}

export type StepState = 'done' | 'now' | 'later';

/**
 * 四步各到了哪里：找到游戏、停用其他插件、启用模组、启动游戏。
 * 一次只有一步是“现在做的”，前面的没做完，后面的就等着。模组例外：在右边棋盘上先点了也算数。
 */
export function startSteps({ game, asking, modsOn, connected }: { game: boolean; asking: boolean; modsOn: boolean; connected: boolean }): [StepState, StepState, StepState, StepState] {
  const done = [game, game && !asking, game && modsOn, connected];
  const now = done.indexOf(false);
  return done.map((step, index) => (step ? 'done' : index === now ? 'now' : 'later')) as [StepState, StepState, StepState, StepState];
}

/** open 正在显示，linked 显示着并且已经连上过游戏，over 做完了或者收起了。 */
export type StartMemory = 'open' | 'linked' | 'over' | null;

/**
 * 第一次使用的几步要不要显示。连上游戏时还留着，让人看完最后一句，退出游戏以后收起。
 * 没做完就关掉星枢，下次打开时一个模组都没启用，会再显示；启用过的就不再打扰。
 */
export function startPhase({ memory, looking, game, ready, modsOn, connected }: {
  memory: StartMemory;
  /** 正在找游戏。 */
  looking: boolean;
  game: boolean;
  /** 模组的开关读到了。 */
  ready: boolean;
  modsOn: boolean;
  connected: boolean;
}): StartMemory {
  if (memory === 'linked') return connected ? 'linked' : 'over';
  if (memory === 'open') return connected ? 'linked' : 'open';
  if (memory) return memory;
  if (connected) return 'over';
  if (!game) return looking ? null : 'open';
  if (!ready) return null;
  return modsOn ? 'over' : 'open';
}
