import { cardName } from './names.ts';

/**
 * 每个模组怎么说。
 *
 * - zh / en：接在“吉星派对里，”后面的半句，说的是装上以后能怎样：“看清队友的手牌”“让侦探变成橘雪梨”。不写句号。
 * - alt：别的叫法，只用来找。
 * - tile：格子里的名字，分两行的从“|”断开。照作者起的名字压缩，不另起名。官方模组的断法用启动器里那份（launcher/modCopy.ts）。
 * - brief：一句话说明。官方模组用启动器里那份，这里写社区的、那边还没有的，和网页上要另外说的。
 *
 * 只写它真的能做到的事：官方模组照官方说明，社区模组照作者的介绍和模组文件，不添内容。
 * 这里没有的（新上架的）自动拼一句，不用先来登记。
 */
export const LEAD = { zh: '吉星派对里，', en: 'In Astral Party,' };

type Two = readonly [zh: string, en: string];

interface Words {
  zh: string;
  en: string;
  alt: string;
  tile?: string;
  brief?: Two;
}

const w = (zh: string, en: string, alt: string, more: { tile?: string; brief?: Two } = {}): Words => ({ zh, en, alt, ...more });

/** 键是官方模组的短名，或社区模组的编号。 */
const WORDS: Record<string, Words> = {
  'hand-monitor': w('看清队友的手牌', 'see your teammates’ hands', '看牌 透视 明牌 手里有什么牌'),
  'battle-stats': w('知道谁打得最多', 'know who hits hardest', '伤害统计 输出 承伤 治疗 星币 评分 数据面板 本局战报 保存战报'),
  'shop-tracker': w('看清商店的货架', 'see what the shops sell', '贩卖机 糖果机 植物商店 买了什么牌 转账记录'),
  'chip-tracker': w('看清队友的筹码', 'see your teammates’ chips', '选了什么筹码 三选一 刷新'),
  'party-detector': w('知道谁和谁组队', 'know who teamed up', '开黑 双排 一伙 车队'),
  'battle-profile': w('局内看个人主页', 'open player profiles mid-match', '个人主页 主页 加好友 好友 拉黑 黑名单 备注 查战绩 UID'),
  'hero-tools': w('让角色更好上手', 'get more out of a character', '角色专属 邦妮 隐匿调查 真相揭露 调查目标 事件阶段 艾玛 樱羽艾玛 发牌 选牌 可能性 小眼睛 隐藏 希罗 从头开始 战斗 进度 轮次 刷怪 倒下 合作'),
  'mission-panel': w('知道任务差多少', 'see how far your missions are', '任务进度 活动任务 极限学院 刷任务 还差几次 奖励 完成没有'),
  'mutator-aid': w('看清畸变的后果', 'know what a mutator will do', '畸变提醒 词条 强制会费 抢断 晕船 谜之物体 狂风 复制卡牌 竞选募款 选举 海盗王的号令 暴雨 神秘宝藏 宝藏桶 意外之财 套利 接力棒 检查作业 临时牌'),
  'skill-choice-showcase': w('看清队友选哪张', 'see what a teammate picks', '三选一 可能性 潜能激发 选牌'),
  'select-map-name': w('知道是哪张地图', 'know which map it is', '什么地图 模式 选人'),
  'player-combat-hud': w('看清角色的血量', 'see everyone’s health', '血条 生命 冷却 攻防 移速 头顶'),
  'player-star-buffs': w('看清角色的增益', 'see every buff', '减益 状态 疾行 图标'),
  'friend-watch': w('去看好友的对局', 'watch a friend’s match', '观战 围观 直播 房号 观战码 一键观战'),

  'action-assist': w('算准落在哪一格', 'know where you will land', '遥控骰子 点数 走几步 路线 寻路 自动走 目的地 自动过商店 放过怪物 买不起 星币不够 跳过商店'),
  'landing-threat-count': w('避开挨打的格子', 'avoid the squares that hurt', '危险 安全 被怪物打 受击'),
  'defense-hint': w('算准该出哪张牌', 'know which card to play', '挡 存活率 防御 闪避 保命 进攻 攻击牌 出牌'),
  'combat-card-points': w('看清双方的点数', 'see the points on both sides', '骰子 出牌 战斗牌 对拼'),
  'combat-detail-hud': w('看清进战的状态', 'see key combat buffs', '进战 关键buff 摩西 破绽 充能 气垫 鼠鼠护盾 反击 标记 蓝海晴'),
  'knockback-preview': w('算准能不能击飞', 'know if it will be a knockout', '打死 击杀 概率 打得过'),
  'monster-route': w('算准怪物往哪走', 'know where monsters go', '仇恨 追谁 路径 索敌 怪物会往哪走'),
  'monster-fork-arrows': w('算准怪物拐哪边', 'know which way monsters turn', '怪物岔路 箭头 路口 分叉 岔路走哪边'),
  'monster-status': w('看清怪物的冷却', 'see the monsters’ cooldowns', '头像 编号 主动技能 反击 还手 击飞奖励'),
  'chip-price': w('看清筹码的价钱', 'know what a chip costs', '筹码商店 多少星币 涨价 买筹码 差多少'),
  'event-spawn-preview': w('算准哪里会刷怪', 'know where monsters appear', '出怪 怪物刷新 事件'),
  'megath-damage': w('算准技能的伤害', 'work out a skill’s damage', '伤害计算 轰炸 焚决 标靶 美工刀'),

  'credit-guard': w('看清队友的信誉', 'check your teammates’ credit', '拔线 掉线 拉黑 跟房 开房 密码'),
  'auto-thanks': w('省去手动道谢', 'stop typing thanks', '感谢 谢谢 表情 自动'),
  'quick-phrases': w('更快和队友说话', 'talk to your team faster', '一键集火 集火 标记 喊话 发言 聊天 短语 治疗 快捷键'),
  'friend-chat': w('对局里打字聊天', 'chat during a match', '好友聊天 私聊 回消息 本局聊天 打字 短语 聊天表情 Esc 草稿'),
  'auto-praise': w('省去挨个点赞', 'stop liking one by one', '自动点赞 结算'),
  'color-nickname': w('换上彩色的名字', 'wear a colorful name', '昵称 彩色 字体 流光', {
    brief: ['修复彩色昵称显示不全，支持动态配色，仅自己可见', 'Fixes color names that get cut off and adds moving colors; only you can see them'],
  }),
  'lazy-helper': w('省去每天领奖励', 'skip the daily chores', '日常 周常 签到 邮件 免费 通行证 一键领取 每日', {
    brief: ['在大厅自动领取奖励，也会用星币购买每日商品，可以按账号分别开关', 'Collects rewards and buys the daily items with coins while you are in the lobby; set it for each account'],
  }),
  'room-record-helper': w('记住常开的房间', 'remember the rooms you host', '开房 建房 创建房间 一键建房 预设 密码 地图 难度 思考时间 跳过剧情 人机 缺人开局', {
    brief: ['记住建房的设置和密码，一键建房；缺人时可以不补人机，直接开局', 'Remembers your room settings and password, opens a room in one click, and can start without bots'],
  }),
  'popup-skip-boost': w('省去开头的弹窗', 'skip the pop-ups at the start', '公告 登录 自动开始游戏 联动 推荐 广告 启动 加速 快速进入', {
    brief: ['启动游戏时自动关闭公告和推荐弹窗，直接进入大厅', 'Skips the notices and pop-ups at startup and presses Start for you'],
  }),
  'bring-to-front': w('轮到你自动跳回', 'come back on your turn', '回合置前 切回游戏 切出去 窗口 后台 切屏 提醒 轮到我 全部准备 准备好 开局', {
    brief: ['游戏在后台时，轮到你操作、房间里都准备好了就跳回最前面；要开着启动器，只有电脑版有', 'Brings the game back to the front when it is your turn or everybody in the room is ready. Needs the launcher running; PC only'],
  }),

  'hand-organizer': w('理好自己的手牌', 'sort your own hand', '整理 排序 合并 手牌太多 翻找手牌'),
  'free-camera': w('看清整张棋盘', 'see the whole board', '镜头 视角 放大 缩小 拖动'),
  'game-speed': w('缩短等待的时间', 'cut the waiting', '加速 倍速 快进 太慢 变快 速度'),
  'skip-animation': w('跳过冗长的演出', 'skip long cutscenes', '跳过动画 跳过演出 极速战斗 大招视频 合体视频 技能视频 开局登场 升星 镜头瞬切'),
  'action-guard': w('接上卡住的对局', 'get a stuck match going again', '卡死 断线 重连 掉线 没反应 卡住后重开'),
  'replay-player': w('重看刚才那一局', 'watch your last match again', '录像 回放 复盘 重看 上一局 打过的对局'),
  'static-portraits': w('换上自己的立绘', 'use your own character art', '自定义 皮肤 图片 角色的立绘'),
  'portrait-choice': w('挑选立绘的版本', 'pick which art a character uses', '纯真天使 正常版 直播模式 单独 某个角色 某套皮肤 分皮肤 两个版本 旧版 改版前 第几版'),
  'card-art-choice': w('换上自己的卡面', 'use your own card art', '自定义手牌 手牌替换 卡面替换 事件牌 图片 裁剪 强制原版 custom_cards'),
  'lobby-background': w('换掉大厅的背景', 'change the lobby background', '壁纸 主界面 动态背景 自定义背景'),
  'auto-screenshot': w('存下每局的战绩', 'keep the result of every match', '自动截图 保存战绩 结算 手动截图'),
  'voice-subtitle': w('看懂角色说的话', 'read what the characters say', '语音 台词 字幕 日文 双语 翻译 说了什么 听不懂 气泡'),
  'fps-unlock': w('解开帧率的上限', 'lift the frame rate cap', '高刷 帧数 流畅 卡顿 60帧 120帧 144帧 240帧 不限 垂直同步 fps'),
  'original-artwork': w('看到原版的立绘', 'see the original art', '反和谐 直播模式 原版 立绘 被和谐的图'),

  'xingshu.community.nunnan-cards': w('换上 NunNan 的画风', 'play with NunNan’s cards', '卡图 手牌图 表情 汉化 卡面', {
    tile: 'NunNan|卡面',
    brief: [
      '把手牌和事件卡换成画师 NunNan 的汉化卡面',
      'Card faces drawn by NunNan, in Chinese, for all hand and event cards',
    ],
  }),
  'local.25b0d52e66740e10': w('换上游戏王的卡图', 'play with Yu-Gi-Oh! cards', '卡面 事件卡 手牌的图案', {
    tile: '游戏王|妹卡卡图',
    brief: ['换成游戏王妹卡卡图，电脑版分成手牌和事件卡两份', 'Yu-Gi-Oh! style card art; on PC, hand and event cards are separate files'],
  }),
  'local.a5cdc8a439968d2d': w('让姬梦枫换上黑旗袍', 'give 姬梦枫 a black qipao', '旗袍 凤凰 换一套皮肤', {
    tile: '黑旗袍|姬梦枫',
    brief: [
      '把姬梦枫换成失控凤凰，含大招演出；原皮和赛季皮各有一个版本',
      'Turns 姬梦枫 into the rampaging phoenix, ultimate included; one version each for the original and the season skin',
    ],
  }),
  'local.658bfbc2cf723c8b': w('给修女换上联动皮肤', 'give 修女 the collab skin', '阿兰娜 猫耳 电锯 换一套皮肤 日服', {
    tile: '修女|日服联动皮',
    brief: ['把修女的原皮换成日服联动皮肤，含立绘、局内小人和大招演出', 'Replaces the original skin of 修女 with the Japanese collab skin: art, in-match model and ultimate'],
  }),
  'xingshu.community.misaki-jp-collab': w('给美咲换上联动皮肤', 'give 美咲 the collab skin', '太刀 魔女兵器 换一套皮肤 日服', {
    tile: '太刀|日服联动皮',
    brief: [
      '把美咲的原皮换成日服联动皮肤“魔女兵器”，含立绘、局内小人和技能演出',
      'Replaces the original skin of 美咲 with the Japanese collab skin: art, in-match model and skill effects',
    ],
  }),
  'local.e0494a7183d9b8e5': w('让侦探变成橘雪梨', 'turn 侦探 into 橘雪梨', '芬妮 雪莉 橘雪莉 魔裁 换一套皮肤 声音', {
    tile: '橘雪梨|替换侦探',
    brief: ['把侦探换成橘雪梨，含立绘、模型、技能动画和中日语音；手机版只换立绘', 'Art, model, skill animation and voice in Chinese and Japanese; art only on mobile'],
  }),
  'local.9a9ec9c4450ac585': w('让凛变成汉娜', 'turn 凛 into 汉娜', '魔裁 换一套皮肤 声音', {
    tile: '汉娜|替换凛',
    brief: ['把凛换成汉娜，含立绘、模型、技能动画和语音；手机版只换立绘', 'Art, model, skill animation and voice; art only on mobile'],
  }),
  'xingshu.community.witch-trial-anan-bonnie': w('让邦妮变成夏目安安', 'turn 邦妮 into 夏目安安', '毒苹果 魔裁 换一套皮肤 声音', {
    tile: '夏目安安|替换邦妮',
    brief: ['把邦妮换成夏目安安，含立绘、局内小人、技能演出和语音；手机版只换立绘', 'Art, in-match model, skill effects and voice; art only on mobile'],
  }),
  'xingshu.community.english-emma': w('让邦妮变成英语艾玛', 'turn 邦妮 into 英语艾玛', '毒苹果 樱羽艾玛 英语 换一套皮肤 声音 配音', {
    tile: '英语艾玛',
    brief: ['换的是邦妮（毒苹果），含立绘、模型、技能动画和语音；手机版只换图片', 'Replaces 邦妮: art, model, skill animation and voice; pictures only on mobile'],
  }),
  'local.a785a1251249cb56': w('给梅加斯换个颜色', 'give 梅加斯 new colors', '皮肤 魔枪 改颜色 换一套皮肤', {
    tile: '梅加斯|魔枪改色',
    brief: ['给梅加斯的皮肤“魔枪表演”改色，其他皮肤不变', 'Recolors one skin of 梅加斯 (魔枪表演); the others stay the same'],
  }),
  'local.f5aefdf1bc5cada3': w('让多萝西变成小叶子', 'turn 多萝西 into 小叶子', '立绘 皮肤 换一套皮肤', {
    tile: '小叶子|替换多萝西',
    brief: ['把多萝西的立绘换成小叶子，模型和动画不变', 'Changes the art of 多萝西 only; the model and animation stay the same'],
  }),
  'xingshu.community.misaki-bike-walk': w('让美咲骑着车走路', 'put 美咲 on a bike', '太刀 骑车 皮肤 动作 走路 走姿', {
    tile: '太刀骑车',
    brief: ['把美咲三款皮肤的走路动画换成骑车，仅限电脑版', 'Three skins of 美咲 ride a bike instead of walking; PC only'],
  }),
  'local.7129524130e4982a': w('给风水换两张手牌', 'change two of 风水’s cards', '姬梦朝 吉 厄 卡图 卡面', {
    tile: '风水|吉厄手牌',
    brief: ['替换风水的吉、厄两张手牌', 'New faces for the two hand cards of 风水, 吉 and 厄'],
  }),
  'xingshu.community.lowhp-music': w('半血时换一首歌', 'change the song at half health', '配乐 歌曲 残血 声音 雨爱 关羽之歌 音乐', {
    tile: '半血|换音乐',
    brief: ['生命值不超过一半时自动换背景音乐，可以自己换歌', 'Changes the music at half health or below; you can pick the songs'],
  }),
};

/**
 * 官方模组的英文名字和一句话说明。作者只写了中文，这里照启动器里那份短说明（launcher/modCopy.ts）翻，不添内容。
 * 没有的（作者新加的）照样显示中文。
 */
const OFFICIAL_EN: Record<string, Two> = {
  'hand-monitor': ['Hand Monitor', 'See your teammates’ hands in co‑op matches; needs a game account sign-in'],
  'battle-stats': ['Match Stats', 'Damage dealt and taken, healing and coins for every player'],
  'shop-tracker': ['Shop Tracker', 'What the shops sell, cards already bought and teammates’ transfers'],
  'chip-tracker': ['Chip Tracker', 'The chips everyone is offered and what they rerolled'],
  'party-detector': ['Party Detector', 'Tells you which of the other players teamed up'],
  'battle-profile': ['In-Match Profile', 'Open any human player’s profile mid-match to add friend, edit remarks, block or check records'],
  'hero-tools': ['Character Extras', 'Made for one character each. Bonnie: investigation stages in co-op; Emma: hide-UI eye toggle on her card-selection popup; Hiro: match progress and the next monsters during her fights'],
  'mission-panel': ['Mission Panel', 'How far your event missions have come, in the match menu, where you set up a room and while you wait in it'],
  'mutator-aid': ['Mutator Aid', 'Tells you what will happen when a mutator of this match affects the choice in front of you'],
  'skill-choice-showcase': ['Skill Pick Viewer', 'The options and the choice when a teammate picks cards with a skill'],
  'select-map-name': ['Map Name', 'Shows the map and mode while you pick a character'],
  'player-combat-hud': ['Character Status', 'Health, attack, defense and cooldowns above every character'],
  'player-star-buffs': ['Buff Display', 'Buffs and debuffs next to every portrait'],
  'action-assist': ['Move Preview', 'Previews where you will land and the way there, then walks you there once you confirm'],
  'landing-threat-count': ['Landing Warning', 'How likely monsters are to hit you on each square you may land on'],
  'defense-hint': ['Defense Helper', 'Which cards to play when you attack or defend, and the odds of a block or a dodge'],
  'combat-card-points': ['Battle Card Points', 'The points of the cards both sides play'],
  'combat-detail-hud': ['Combat Details', 'Shows key buffs, shields, counters and marks when challenged or in a fight'],
  'knockback-preview': ['Knockout Forecast', 'The odds of knocking a monster out and the damage to expect'],
  'monster-route': ['Monster Route', 'Who each monster goes after and the way it takes'],
  'monster-fork-arrows': ['Fork Arrows', 'Marks which way monsters prefer at every fork'],
  'monster-status': ['Monster Status', 'Portrait, skill cooldown, knockout reward and counterattack marks above every monster'],
  'chip-price': ['Chip Prices', 'What your next chip costs at every chip shop, and how many coins you are short'],
  'event-spawn-preview': ['Spawn Warning', 'Where event monsters will appear in the next 2 rounds'],
  'megath-damage': ['Skill Damage', 'Works out skill effects and stacked damage'],
  'credit-guard': ['Credit and Rooms', 'Credit score and disconnect rate; block players or follow them into rooms'],
  'auto-thanks': ['Auto Thanks', 'Says thanks when someone gives you cards, coins or healing'],
  'quick-phrases': ['Quick Phrases', 'Call for focus on a monster or a teammate with one key, and pick from more of the game’s own phrases'],
  'friend-chat': ['Match Chat', 'Talk to the players of a match and to your friends from its Esc menu; unfinished messages wait for you'],
  'auto-praise': ['Auto Like', 'Likes the players you marked when the match ends'],
  'color-nickname': ['Color Names', 'Fixes color names that get cut off and adds moving colors'],
  'lazy-helper': ['Daily Helper', 'Collects rewards and buys the daily items while you are in the lobby'],
  'room-record-helper': ['Room Presets', 'Remembers your room settings and password, opens a room in one click, and can start without bots'],
  'popup-skip-boost': ['Pop-up Skipper', 'Skips the notices and pop-ups at startup and presses Start for you'],
  'bring-to-front': ['Bring to Front', 'Brings the game window back when it is your turn or everybody in the room is ready'],
  'hand-organizer': ['Hand Organizer', 'Filter, stack and sort your own hand'],
  'free-camera': ['Free Camera', 'Drag and zoom the board'],
  'game-speed': ['Game Speed', 'Adjust match speed and thinking time'],
  'skip-animation': ['Skip Animations', 'Skips battle cutscenes and videos, keeps cards and results readable, and never changes timers'],
  'action-guard': ['Match Guard', 'Helps you recover when an action or the connection gets stuck'],
  'replay-player': ['Match Replay', 'Plays match recordings inside the game'],
  'static-portraits': ['Custom Art', 'Use your own character art and card faces'],
  'portrait-choice': ['Art Versions', 'Choose the angel or the regular artwork for individual characters or skins'],
  'card-art-choice': ['Custom Card Art', 'Assign custom pictures or force vanilla art for individual hand and event cards inside the game'],
  'lobby-background': ['Lobby Backdrop', 'Use your own picture or video as the lobby background'],
  'auto-screenshot': ['Auto Screenshot', 'Saves a screenshot of the results when the match ends'],
  'original-artwork': ['Original Artwork', 'Shows the original, uncensored character and card art'],
  'friend-watch': ['Friend Watch', 'Click Watch in the friend or room list to enter a match already under way'],
  'voice-subtitle': ['Voice Subtitles', 'Shows what the characters say as Chinese subtitles, in four styles, with the Japanese if you like'],
  'fps-unlock': ['Frame Rate Unlock', 'Removes the frame rate cap: 90, 120, 144, 240 or no limit'],
};

const OFFICIAL = 'xingshu.launcher.';
export const isOfficial = (id: string) => id.startsWith(OFFICIAL);
const shortId = (id: string) => (isOfficial(id) ? id.slice(OFFICIAL.length) : id);

/** 官方模组在英文界面里叫什么。 */
export const officialEn = (id: string) => (isOfficial(id) ? OFFICIAL_EN[shortId(id)]?.[0] : undefined);

/** 玩家常说的叫法，写给新皮肤拼句子用：先找模组名字里有没有，长的在前。 */
export const CHARACTERS: readonly string[] = (
  '多萝西 梅加斯 赛克斯 樱羽艾玛 艾玛 帕露南 老板娘 蓝海晴 鲸鱼 阿尔 少主 希罗 南希露 哈基米 星魅琉华 琉华 摩托 吉尔 酒保 邦妮 毒苹果 汉娜 苍鲤 芬妮 侦探 ' +
  '橘雪莉 雪莉 真梦梓 小雷 凛 超天酱 姬梦朝 风水 摩西 枪匠 Z3000 垃圾桶 璐璐 史莱姆 小狐狸 小町 忍者 糖糖 墨影 玲玲 娜蒂斯 女王 茉莉 潘大猛 熊猫 米米 姬梦枫 旗袍 ' +
  '美咲 太刀 帕帕拉 辣妹 阿兰娜 修女 派德曼 叔叔'
).split(' ').sort((a, b) => b.length - a.length);

/** 一段字有多宽，以一个汉字为 1。字母和数字按半个多一点算，百分号和一个汉字差不多宽。 */
export const widthOf = (text: string) => Array.from(text).reduce((sum, char) => sum + (char !== '%' && /[\u0020-\u007e]/u.test(char) ? 0.56 : 1), 0);

/** 从头取，最多这么宽。 */
function cut(text: string, most: number): string {
  let kept = '';
  for (const char of text) {
    if (widthOf(kept + char) > most) break;
    kept += char;
  }
  return kept.trim();
}

/**
 * 名字里最要紧的那一段：不要括号和“·”后面的补充，也不要开头的“吉星派对”（大字的前半句就是它）。
 * 太长的一个词一个词地留，不从词中间断开；第一个词就放不下的，是空的。
 */
function mainName(name: string): string {
  const parts = name.replace(/【[^】]*】|\[[^\]]*\]|（[^）]*）|\([^)]*\)/gu, ' ').split(/\s*[·|｜:：—]\s*/u);
  const main = (parts.find((part) => part.trim())?.trim() || name.trim()).replace(/^吉星派对\s*(?=.)/u, '');
  if (widthOf(main) <= 8) return main;
  let kept = '';
  for (const word of main.split(/\s+/u)) {
    const longer = kept ? `${kept} ${word}` : word;
    if (widthOf(longer) > 8) break;
    kept = longer;
  }
  return kept;
}

/** 名字里换掉的是谁：“侦探替换为橘雪莉”是写在前面的，“橘雪莉替换侦探”是写在后面的。 */
function swapped(name: string): string | undefined {
  const spot = (text = '') => CHARACTERS.find((one) => text.includes(one));
  return spot(name.match(/^(.*?)(?:替换[为成]|[换改]成|变)/u)?.[1]) ?? spot(name.match(/替换(?![为成])(.*)$/u)?.[1]) ?? spot(name);
}

interface Worded {
  id: string;
  name: string;
  /** 大类：skin、card、voice，其余都算有功能的。 */
  kind: string;
  tags: readonly string[];
  /** 作者自己写的第一句说明。 */
  brief: string;
}

/** 没有写好说法时：换谁的什么，或者就用它的名字。 */
function guess({ name, kind, tags }: Worded): Words {
  const who = swapped(name) ?? CHARACTERS.find((one) => tags.some((tag) => tag.includes(one)));
  if (kind === 'skin') return w(who ? `给${who}换一身皮肤` : '换一身皮肤', who ? `give ${who} a new look` : 'change a character’s look', '换一套皮肤');
  if (kind === 'card') return w('换一副卡面', 'change the card art', '卡图 卡面 手牌的图案');
  if (kind === 'voice') {
    // 工坊里语音和特效是一个类别，只换特效的不能说成换声音。
    const said = [name, ...tags].join(' ');
    if (said.includes('特效') && !/语音|配音|音效|声音|音乐/u.test(said)) return w(who ? `给${who}换一套特效` : '换一套特效', who ? `give ${who} new effects` : 'change the effects', '技能特效');
    return w(who ? `给${who}换一种声音` : '换一种声音', who ? `give ${who} a new voice` : 'change the sound', '配音 特效');
  }
  const main = mainName(name);
  // 名字太长放不进大字。下面一行写着全名，这里只说有个新的。
  if (!main) return w('多一个新功能', 'try something new', '');
  return w(`用上${/^[\u0020-\u007e]/u.test(main) ? ' ' : ''}${main}`, `use ${main}`, '');
}

/** 格子里每行最多这么宽。字母的实际宽度比 widthOf 算的窄一点，整行都是字母时可以多放一点。 */
export const TILE_LINE = 5.7;
const fitsLine = (text: string) => widthOf(text) <= (/^[\u0020-\u007e]*$/u.test(text) ? 6.3 : TILE_LINE);

/**
 * 名字怎么分两行写在格子里。先看有没有“谁替换谁”，再看有没有空格（两行尽量一样长），再看是不是以角色名开头，
 * 都没有就从中间分。
 */
export function tileLines(name: string): string[] {
  const card = cardName(name).replace(/\s*[（(].*$/u, '').trim() || name.trim();
  if (widthOf(card) <= 5) return [card];
  const swap = card.match(/^(.+?)\s*替换\s*(.+)$/u);
  const words = card.split(/\s+/u);
  const who = words.length > 1 ? undefined : CHARACTERS.find((one) => card.startsWith(one) && card !== one);
  const ways = swap
    ? [[swap[1], `替换${swap[2]}`]]
    : who ? [[who, card.slice(who.length)]] : words.slice(1).map((_, i) => [words.slice(0, i + 1).join(' '), words.slice(i + 1).join(' ')]);
  const longer = ([a, b]: string[]) => Math.max(widthOf(a), widthOf(b));
  const best = ways.sort((a, b) => longer(a) - longer(b))[0];
  if (best?.every(fitsLine)) return best;
  const chars = Array.from(card.replace(/\s+/gu, ' '));
  const half = widthOf(card) / 2;
  let first = '';
  while (chars.length && widthOf(first + chars[0]) <= Math.min(TILE_LINE, Math.ceil(half))) first += chars.shift();
  return [first.trim(), cut(chars.join('').trim(), TILE_LINE)].filter(Boolean);
}

/** 皮肤都能用这几个词找到。 */
const DRESS = ['换装', '衣服', '换衣服', '时装'];

export interface ModWords {
  /** “看清队友的手牌”，不带句号。 */
  say: string;
  alt: readonly string[];
  brief: string;
  /** 格子里的名字，一行或两行。 */
  tile: readonly string[];
}

/** 宋体把弯的撇号当成占一整格的中文引号，大字里的英文用直的。 */
export const straight = (text: string) => text.replace(/’/gu, "'");

/** parts：官方模组在启动器里写好的断行，没有就不给。 */
export function modWords(mod: Worded, zh: boolean, parts?: readonly string[]): ModWords {
  const short = shortId(mod.id);
  const words = WORDS[short] ?? guess(mod);
  const english = isOfficial(mod.id) ? OFFICIAL_EN[short] : undefined;
  const brief = words.brief?.[zh ? 0 : 1] ?? (zh ? undefined : english?.[1]);
  return {
    say: zh ? words.zh : straight(words.en),
    // 另一种语言的说法也能找到。
    alt: [...words.alt.split(' '), ...(mod.kind === 'skin' ? DRESS : []), zh ? words.en : words.zh, zh ? (english?.[0] ?? '') : mod.name].filter(Boolean),
    brief: brief ?? mod.brief,
    tile: !zh && english ? tileLines(english[0]) : words.tile ? words.tile.split('|') : parts && parts.length > 1 ? parts : tileLines(mod.name),
  };
}

/** 补上句号。作者自己写了结尾的（“！”“～”）就照他的。 */
export const sentence = (text: string, zh: boolean) => (/[。！？!?….～~]$/u.test(text) ? text : `${text}${zh ? '。' : '.'}`);

/** 测试用：写好了说法的有哪些。 */
export const WORDED: ReadonlyArray<readonly [id: string, words: Words]> = Object.entries(WORDS);
export const NAMED_EN: readonly string[] = Object.keys(OFFICIAL_EN);
