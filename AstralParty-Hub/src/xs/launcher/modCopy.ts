import { OFFICIAL_SUB_GROUPS, normalizeModuleSlug } from '../../pages/launcher/launcherModMeta';
import { WORKSHOP_CATEGORIES, formatWorkshopChannelName } from '../../shared/workshopClient';
import type { ModGroup, ModItem } from './modsController';

/**
 * 官方模组在棋盘和清单里用的短文字。
 *
 * - name：名字太长、格子里要分两行时从“|”断开，免得断成“怪物索｜敌路线”。
 * - brief：一句话说它做什么，不超过一行。照官方说明写，不添东西；完整说明在右边的卡片和介绍页里。
 *
 * 这里没有的模组（作者新加的、社区的、导入的）自动用它自己的名字和说明，不用先来这里登记。
 */
const COPY: Record<string, { name?: string; brief: string }> = {
  // 局内信息
  'hand-monitor': { brief: '查看合作局队友的手牌，要先登录游戏账号' },
  'battle-stats': { name: '对局伤害|统计', brief: '统计各玩家的输出、承伤、治疗和星币' },
  'shop-tracker': { name: '商店购牌|追踪', brief: '显示商店货架、已购卡牌和队友转账' },
  'chip-tracker': { name: '筹码选择|追踪', brief: '显示全员的筹码三选一和刷新历史' },
  'party-detector': { name: '组队开黑|查询', brief: '识别其他玩家中谁与谁组队' },
  'battle-profile': { name: '局内查看|主页', brief: '对局与选人时直接查看真人玩家个人主页，加好友、拉黑与查战绩' },
  'hero-tools': { brief: '为某个角色单独做的功能。邦妮：隐匿调查阶段；艾玛：发牌页面可点小眼睛隐藏；希罗：战斗中看进度' },
  'mission-panel': { brief: '在对局菜单、建房页和房间里查看活动任务还差多少' },
  'mutator-aid': { brief: '这一局的畸变会影响你当前的选择时，提前说明后果' },
  'skill-choice-showcase': { name: '技能选牌|透视', brief: '队友用技能选牌时，显示选项和结果' },
  'select-map-name': { name: '选人地图|提示', brief: '选人时显示本局的地图和模式' },
  'player-combat-hud': { name: '角色状态|头顶显示', brief: '在角色头顶显示血量、攻防和技能冷却' },
  'player-star-buffs': { name: '角色Buff|显示', brief: '在角色头像旁显示增益和减益状态' },
  // 战斗推演
  'action-assist': { brief: '预览落点和路线，确认后自动前往' },
  'landing-threat-count': { name: '落点受击|预警', brief: '写出停在每个落点会被怪物打到的可能性' },
  'defense-hint': { name: '防御闪避|提示助手', brief: '计算进攻、防御和闪避的胜算，建议出哪张牌' },
  'combat-card-points': { name: '战斗牌|点数提示', brief: '战斗中显示双方出牌的点数' },
  'combat-detail-hud': { name: '更详细的|进战数据', brief: '被挑战和进战时显示双方关键Buff、充能气垫、护盾与反击' },
  'knockback-preview': { brief: '计算击飞怪物的概率和期望伤害' },
  'monster-route': { name: '怪物|索敌路线', brief: '推演怪物的追击目标和行走路线' },
  'monster-fork-arrows': { name: '分叉路口|走向箭头', brief: '在分叉路口标出各方向的优先顺序' },
  'monster-status': { brief: '在怪物头顶显示像素头像、技能冷却、击飞奖励与反击标识' },
  'chip-price': { brief: '在筹码商店上标出现在买一枚要多少星币' },
  'event-spawn-preview': { name: '事件刷怪|预警', brief: '标出近 2 轮由事件出现的怪物和落点' },
  'megath-damage': { name: '角色伤害|理解', brief: '计算角色技能效果和叠加伤害' },
  // 互动效率
  'credit-guard': { name: '信誉分|与车队', brief: '显示信誉分和拔线率，支持拉黑和跟房' },
  'auto-thanks': { name: '自动快捷|致谢', brief: '收到赠牌、转账或治疗时自动致谢' },
  'quick-phrases': { brief: '一键喊“集火”，怪物和队友都行，短语列表里有更多句子可选' },
  'friend-chat': { brief: '对局里按 Esc 就能回好友消息，没打完的字会留着' },
  'auto-praise': { name: '结算|自动点赞', brief: '结算时自动为选中的玩家点赞' },
  'color-nickname': { name: '彩色动态|名字', brief: '修复彩色昵称显示不全，支持动态配色' },
  'lazy-helper': { brief: '在大厅自动领取奖励、购买每日商品' },
  'room-record-helper': { name: '房间记录|助手', brief: '记录一键建房模式与密码，支持缺人不补人机直接开局' },
  'popup-skip-boost': { name: '弹窗跳过|加速', brief: '启动自动跳过官方公告与首进大厅联动弹窗，快速进入游戏' },
  'bring-to-front': { name: '自动|置前', brief: '需要你操作时，把后台的游戏窗口跳到最前面' },
  'friend-watch': { name: '好友一键|观战', brief: '从好友和房间列表直接进入观战' },
  // 画面与控制
  'hand-organizer': { brief: '筛选、合并和排序自己的手牌' },
  'free-camera': { brief: '拖动和缩放棋盘视角' },
  'game-speed': { brief: '调节对局速度和思考时间' },
  'skip-animation': { brief: '跳过战斗过场、大招和技能视频，加快登场、掷骰和走棋，牌和结果仍看得清' },
  'action-guard': { brief: '动作或连接卡住时，协助恢复操作' },
  'replay-player': { brief: '在游戏内回放对局录像' },
  'static-portraits': { brief: '使用自定义的角色立绘和卡面' },
  'portrait-choice': { brief: '给单个角色或单套皮肤指定立绘版本' },
  'card-art-choice': { brief: '给单张手牌或事件牌看图指定自定义卡面或强制原版' },
  'lobby-background': { name: '自定义|大厅背景', brief: '将大厅背景更换为自己的图片或视频' },
  'auto-screenshot': { name: '结算|自动截图', brief: '结算时自动保存战绩截图' },
  'voice-subtitle': { name: '角色语音|字幕', brief: '对局中显示角色语音中文字幕与可选日文对照' },
  'fps-unlock': { brief: '解除游戏帧率上限与垂直同步，支持多档位与 F10 切换' },
  // 不靠星枢插件的那一个
  'original-artwork': { brief: '显示未和谐的原版立绘和卡面' },
};

const copyOf = (id: string) => (id.startsWith('xingshu.launcher.') ? COPY[normalizeModuleSlug(id)] : undefined);

/** 名字按意思分成的几段。作者改了名字、这里还没跟上时，用新名字，不分段。 */
export function nameParts(item: Pick<ModItem, 'id' | 'name'>): string[] {
  const parts = copyOf(item.id)?.name?.split('|');
  return parts && parts.join('') === item.name ? parts : [item.name];
}

/** 清单和棋盘下面那一行用的说明。 */
export function shortBrief(item: Pick<ModItem, 'id' | 'brief'>, zh: boolean): string {
  return (zh && copyOf(item.id)?.brief) || item.brief;
}

/** 工坊里的一个模组归在哪几类：一个主要的，还可以有几个次要的。 */
interface Filed {
  category: string;
  categoryLabel?: string;
  secondaryCategories?: string[];
}

/** 工坊里的大类叫什么。清单共用网页的那一份，只把里面的标点和英文换掉；工坊新加的、清单里还没有的，用工坊给的名字（given）。 */
export function categoryName(id: string, zh: boolean, given = ''): string {
  const found = WORKSHOP_CATEGORIES.find((entry) => entry.id === id);
  const label = found ? (zh ? found.labelZh : found.labelEn) : given;
  return (label || '').replace(' Mod', '').replace('·', '和');
}

/** 归在哪几类，写成一句：“角色皮肤、语音和特效”。 */
export const categoryNames = (mod: Filed, zh: boolean): string =>
  [...new Set([categoryName(mod.category, zh, mod.categoryLabel), ...(mod.secondaryCategories ?? []).map((id) => categoryName(id, zh))])].filter(Boolean).join(zh ? '、' : ', ');

/** 在不在这一类里。次要的分类也算，和网页一致。 */
export const inCategory = (mod: Filed, id: string): boolean => id === 'all' || mod.category === id || Boolean(mod.secondaryCategories?.includes(id));

/** 可以按哪几类筛选。这些模组里有工坊新加的分类时，接在后面。 */
export function categoriesOf(mods: Filed[], zh: boolean): Array<{ id: string; label: string }> {
  const all = new Map<string, string>(WORKSHOP_CATEGORIES.map(({ id }) => [id, categoryName(id, zh)]));
  for (const mod of mods) if (mod.categoryLabel && !all.has(mod.category)) all.set(mod.category, categoryName(mod.category, zh, mod.categoryLabel));
  return [...all].map(([id, label]) => ({ id, label }));
}

/** 渠道的叫法。手机那一项后面本来带一长串括号，这里只写“安卓”。 */
export const channelNames = (codes: readonly string[], zh: boolean): string[] => [
  ...new Set(codes.map((code) => formatWorkshopChannelName(code, zh).replace(/^(手机端|Mobile) .*/, zh ? '安卓' : 'Android'))),
];

/** 灵感来自别人作品的官方模组，介绍页上要写明原作者。仓库的 README 里也有同样的致谢。 */
export const INSPIRED_BY: Record<string, { author: string; url: string }> = {
  'monster-route': { author: '一路走来 (Glyceryl6)', url: 'https://github.com/Glyceryl6/AstralParty-MonsterRoutePreview-Cesium' },
  'hand-organizer': { author: '一路走来 (Glyceryl6)', url: 'https://github.com/Glyceryl6/AstralParty-MonsterRoutePreview-Cesium' },
  'combat-detail-hud': { author: '一路走来 (Glyceryl6)', url: 'https://github.com/Glyceryl6' },
};

/** 模组的分类，按模组页的顺序。棋盘、清单、方案里的小方格都照这个排，一个模组的位置不会变来变去。 */
export function modGroups(zh: boolean): Array<{ id: ModGroup; label: string }> {
  return [
    ...OFFICIAL_SUB_GROUPS.map((group) => ({ id: group.id, label: zh ? group.labelZh : group.labelEn })),
    { id: 'community', label: zh ? '社区和导入' : 'Community' },
  ];
}
