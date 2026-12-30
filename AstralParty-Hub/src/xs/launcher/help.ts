import { feedbackSearch, type FeedbackSeed } from '../../shared/feedbackLink.ts';

/** 求助要用的几句话：这台电脑装的是哪些版本，反馈页的地址。只有计算，好写测试。 */
export interface Versions {
  launcher: string;
  /** 游戏里装着的星枢插件。没装是空的，没有查出来是 null。 */
  plugin?: string | null;
  game?: string;
  channel: string;
}

/** 页面上给人看的一行，也是“复制版本信息”复制走的那一行。 */
export function versionLine({ launcher, plugin, game, channel }: Versions, zh: boolean): string {
  return zh
    ? [`启动器 ${launcher}`, plugin ? `插件 ${plugin}` : plugin === null ? '插件版本未读到' : '未安装插件', game && `游戏 ${game}`, channel].filter(Boolean).join('，')
    : [`Launcher ${launcher}`, plugin ? `plugin ${plugin}` : plugin === null ? 'plugin unknown' : 'no plugin', game && `game ${game}`, channel].filter(Boolean).join(', ');
}

/** 反馈表单的“版本号”一格最多 48 个字，写短一些。 */
export function versionShort({ launcher, plugin, game, channel }: Versions, zh: boolean): string {
  return [`v${launcher}`, plugin || (plugin === null ? (zh ? '插件未知' : 'plugin unknown') : zh ? '无插件' : 'no plugin'), game && (zh ? `游戏 ${game}` : `game ${game}`), channel].filter(Boolean).join(' / ');
}

export function feedbackUrl(base: string, seed: FeedbackSeed): string {
  return `${base}/feedback?${feedbackSearch(seed)}`;
}

/** 诊断包里分的几类。base 一直有：没有它，别的看不懂。编号和后端 diagnostics/bundle.rs 里的一样。 */
export type BundlePart = 'launcher' | 'plugin' | 'game' | 'installs';

export const BUNDLE_PARTS: ReadonlyArray<{ id: BundlePart; zh: string; en: string; noteZh: string; noteEn: string }> = [
  { id: 'plugin', zh: '星枢插件的运行记录', en: 'XingShu plugin logs', noteZh: '模组在游戏里不生效、显示不对时最有用。', noteEn: 'Most useful when a mod does not work or looks wrong in the game.' },
  { id: 'game', zh: '游戏最近两次的运行记录', en: 'Logs of the last two game runs', noteZh: '游戏闪退、卡住时最有用。', noteEn: 'Most useful when the game crashes or hangs.' },
  { id: 'launcher', zh: '启动器最近三天的运行记录', en: 'Launcher logs of the last three days', noteZh: '启动器打不开、连不上时最有用。', noteEn: 'Most useful when the launcher itself misbehaves.' },
  { id: 'installs', zh: '安装和更新的记录', en: 'Install and update history', noteZh: '装不上、更新失败时最有用。', noteEn: 'Most useful when installing or updating fails.' },
];
