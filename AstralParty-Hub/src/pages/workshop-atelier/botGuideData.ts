export type BotAuthRequirement = 'public' | 'uid' | 'login';

export interface BotCommandItem {
  id: string;
  command: string;
  aliases?: string[];
  summary: string;
  details: string;
  auth: BotAuthRequirement;
  supportsAt?: boolean;
  examples: Array<{ cmd: string; note: string }>;
  tips?: string[];
}

export interface BotCategorySpec {
  id: string;
  navTitle: string;
  title: string;
  subtitle: string;
  menuCommand: string;
  accent: 'rose' | 'cobalt' | 'mint' | 'amber';
  commands: BotCommandItem[];
}

export interface BotFaqItem {
  id: string;
  question: string;
  answer: string;
  bullets?: string[];
}

export const BOT_EXPERIENCE_GROUPS = [
  { id: 'qq1', name: '星枢官方交流群 1', qq: '1080908767', note: '主力体验群 · 内置星枢 Bot 全量免 @ 响应' },
  { id: 'qq2', name: '星枢官方交流群 2', qq: '1022045661', note: '社区交流群 · 模组讨论与车队招募' },
  { id: 'qq-test', name: '星枢测试群', qq: '540929823', note: '抢先体验 Bot 新指令与运行时预览版' },
] as const;

export const BOT_DISCORD_INVITE = 'https://discord.gg/dxVS6ZF393';

export const BOT_CATEGORIES: BotCategorySpec[] = [
  {
    id: 'profile',
    navTitle: 'UID 与玩家资料',
    title: '非登录系 · UID 与玩家资料',
    subtitle: '无需登录游戏账号，只要绑定你的游戏 UID，即可随时查玩家名片、在线状态与群友资料。',
    menuCommand: 'uid',
    accent: 'cobalt',
    commands: [
      {
        id: 'uid',
        command: 'uid',
        aliases: ['uid123456', 'uid @群友'],
        summary: '绑定或查看游戏 UID、在线状态与完整玩家资料卡片',
        details: '首次使用发送 `uid你的游戏UID`（如 `uid1556514`）即可将当前 QQ 与游戏 UID 绑定；绑定后直接发 `uid` 查看本人资料卡，发 `uid @群友` 可查询同群已绑定群友的公开资料。',
        auth: 'public',
        supportsAt: true,
        examples: [
          { cmd: 'uid1556514', note: '查询并绑定该游戏 UID 为本人默认账号' },
          { cmd: 'uid', note: '查看自己已绑定 UID 的完整资料卡片与在线状态' },
          { cmd: 'uid @群友', note: '查看群友在本群已绑定的公开资料（需开启免 @ 全量消息）' },
        ],
        tips: ['异画数量字段仅在本人完成授权同步后展示，公开查询他人时未提供字段显示“—”。'],
      },
      {
        id: 'query-uid',
        command: '查询UID?123456',
        aliases: ['查询UID'],
        summary: '临时查询指定 UID 资料，不修改自己的绑定关系',
        details: '想顺手查一下路人或好友的公开名片但不想覆盖自己已绑定的 UID 时使用此指令。',
        auth: 'public',
        examples: [
          { cmd: '查询UID?1556514', note: '仅查询该 UID 资料卡片，不改变本人当前绑定' },
        ],
      },
      {
        id: 'identity',
        command: '趴身份',
        summary: '查看当前 QQ 身份标识、已绑定 UID 与授权凭证状态',
        details: '用于快速确认你当前绑定的游戏 UID、是否已开启有效 `趴登录` 授权以及授权过期状态。',
        auth: 'public',
        examples: [
          { cmd: '趴身份', note: '查看当前 openid、绑定 UID 与授权有效状态' },
        ],
      },
    ],
  },
  {
    id: 'match',
    navTitle: '战绩与实时对局',
    title: '非登录系 · 战绩与当前对局',
    subtitle: '绑好 UID 即可查最近 10 场公开战绩、单局复盘与实时对局的手牌、筹码和数据面板。',
    menuCommand: '/战绩',
    accent: 'rose',
    commands: [
      {
        id: 'history',
        command: '/战绩',
        aliases: ['/xshistory', '战绩'],
        summary: '查询最近 10 场公开历史战绩列表',
        details: '展示最近 10 场对局的地图、模式、角色、胜负与时间，方便挑选场次序号进一步看单局详细复盘。开头的 `/` 可省略。',
        auth: 'uid',
        supportsAt: true,
        examples: [
          { cmd: '/战绩', note: '查看自己最近 10 场战绩' },
          { cmd: '战绩 @群友', note: '查看已绑定群友的最近 10 场公开战绩' },
        ],
      },
      {
        id: 'match-detail',
        command: '趴战绩 0',
        aliases: ['趴战绩 1..9'],
        summary: '查看指定场次的单局结算、筹码构筑与对局分析',
        details: '配合 `/战绩` 使用，`0` 代表最新一局，`1` 代表上一局，依此类推，输出完整结算数据与筹码详情。',
        auth: 'uid',
        examples: [
          { cmd: '趴战绩 0', note: '查看最新一局的完整结算与筹码详情' },
          { cmd: '趴战绩 2', note: '查看倒数第 3 局的对局分析' },
        ],
      },
      {
        id: 'live-hands',
        command: '趴手牌 / 趴筹码 / 趴数据',
        aliases: ['趴手牌', '趴筹码', '趴数据'],
        summary: '实时查看当前正在进行的对局手牌、筹码与局内数据',
        details: '对局进行中直接发送即可通过云端观战池静默读取当局实时信息（手牌卡面图、筹码组合、经济与战斗数据），无需手动开观战。',
        auth: 'uid',
        supportsAt: true,
        examples: [
          { cmd: '趴手牌', note: '生成当前对局的实时手牌卡片图' },
          { cmd: '趴筹码', note: '查看当局各角色已装配的筹码详情' },
          { cmd: '趴数据', note: '查看当前对局的回合、伤害与实时统计' },
        ],
        tips: ['自动关联你已绑定的账号当局，资料刷新与观战读取均静默等待并直接回复最终图片。'],
      },
      {
        id: 'watch-room',
        command: '趴看房 C103921',
        aliases: ['趴观战码', '趴观战'],
        summary: '输入游戏内观战码，直查该房间实时战局',
        details: '即使没有绑定该房内玩家的 UID，只要拿到房间观战码即可一键查看实时对局状态。',
        auth: 'public',
        examples: [
          { cmd: '趴看房 C103921', note: '通过观战码直接读取对应房间的实时对局' },
        ],
      },
    ],
  },
  {
    id: 'account',
    navTitle: '登录授权与云端操作',
    title: '登录系 · 账号授权与云端助手',
    subtitle: '通过一次性安全授权解锁深度场次图、好友动态、全量收藏同步以及离线打小镇与扫店。',
    menuCommand: '趴登录',
    accent: 'mint',
    commands: [
      {
        id: 'login',
        command: '趴登录',
        aliases: ['趴登录 换号', '趴绑定 8位码'],
        summary: '全端通用的安全快捷授权（电脑 / 手机 / 群聊 / 私聊通用）',
        details: '优先复用当前 QQ 的有效授权；需要重新授权时仅发送一条带「立即登录」按钮、可点击链接和临时二维码的消息，打开或超时后整条自动撤回。网页支持电脑快捷助手、手机助手直达、填满验证码自动登录及 Steam 扫码。',
        auth: 'public',
        examples: [
          { cmd: '趴登录', note: '复用有效授权或获取一次性安全授权卡片' },
          { cmd: '趴登录 换号', note: '主动切换为其他游戏账号重新授权' },
          { cmd: '趴绑定 12345678', note: '未适配快捷助手的手游渠道，在游戏内获取 8 位码后绑定' },
        ],
        tips: ['请只在官方授权页面填写手机号和验证码，切勿将验证码或凭据直接发到群聊中！'],
      },
      {
        id: 'matches-summary',
        command: '趴场次',
        aliases: ['趴场次 角色', '趴场次 地图', '趴场次 文字'],
        summary: '生成角色胜场统计图、地图胜场图或可复制文字汇总',
        details: '统计账号全量历史对局中各角色与各合作/标准地图的出场与胜率分布，支持视觉卡片与纯文字两种输出。',
        auth: 'login',
        supportsAt: true,
        examples: [
          { cmd: '趴场次', note: '生成角色场次与胜率统计图' },
          { cmd: '趴场次 地图', note: '查看按地图维度的场次与通关统计' },
          { cmd: '趴场次 文字', note: '输出纯文本版本方便复制分享' },
        ],
      },
      {
        id: 'friends',
        command: '趴好友',
        aliases: ['趴好友 刷新'],
        summary: '查看游戏内好友列表与实时在线/对局动态',
        details: '默认读取近期缓存快速响应，发送 `趴好友 刷新` 可立即拉取最新好友在线状态。',
        auth: 'login',
        examples: [
          { cmd: '趴好友', note: '查看好友在线与对局状态' },
          { cmd: '趴好友 刷新', note: '强制刷新最新好友动态' },
        ],
      },
      {
        id: 'sync',
        command: '趴同步',
        summary: '离线同步账号全量角色、等级、收藏与背包数据',
        details: '更新你的全量角色练度、异画与皮肤收藏记录，同步后可用于 `趴收集` 与全库/本群角色排行榜。',
        auth: 'login',
        examples: [
          { cmd: '趴同步', note: '立即离线同步账号全量角色与收藏快照' },
        ],
      },
      {
        id: 'town',
        command: '趴小镇',
        aliases: ['吉星小镇'],
        summary: '离线自动打满 10 次吉星小镇',
        details: '无需打开游戏客户端，由云端按当前授权静默完成每日 10 次吉星小镇并回报战果与奖励。',
        auth: 'login',
        examples: [
          { cmd: '趴小镇', note: '触发云端离线自动完成 10 次吉星小镇' },
        ],
        tips: ['执行离线云端操作前建议确保游戏客户端未同时登录，避免互相顶号。'],
      },
      {
        id: 'shop',
        command: '趴扫店',
        aliases: ['清空商店'],
        summary: '离线自动扫荡每日免费与星币商店',
        details: '自动购买每日免费福利与星币商店可购条目并汇总消耗与收获明细。',
        auth: 'login',
        examples: [
          { cmd: '趴扫店', note: '云端离线自动清空当日星币商店' },
        ],
      },
      {
        id: 'auto-host',
        command: '趴托管',
        aliases: ['自动托管'],
        summary: '配置每日云端定时自动托管（小镇 / 扫店等日常）',
        details: '开启后按个人设定自动执行每日云端日常托管，再也不怕忘记清每日小镇和星币商店。',
        auth: 'login',
        examples: [
          { cmd: '趴托管', note: '查看当前云端托管状态与开关选项' },
        ],
      },
    ],
  },
  {
    id: 'social',
    navTitle: '信誉、车队与战报',
    title: '信誉、车队、战报与工坊检索',
    subtitle: '集合星枢社区信誉验人、双排默契分析、个人/群周报、拼车发车与模组工坊速查。',
    menuCommand: '趴信誉',
    accent: 'amber',
    commands: [
      {
        id: 'credit',
        command: '趴信誉',
        aliases: ['趴验人', '查信誉', '信誉分'],
        summary: '查询星枢社区信誉分、拔线率与风控标记',
        details: '打合作前快速验人！整合社区点赞、拔线率与星枢官方风控档案，支持直接填 UID 或 `@群友`。',
        auth: 'uid',
        supportsAt: true,
        examples: [
          { cmd: '趴信誉', note: '查询本人的星枢社区信誉档案' },
          { cmd: '趴信誉 1556514', note: '查询指定 UID 玩家的信誉分与拔线风险' },
          { cmd: '趴信誉 @群友', note: '验证同群群友的社区信誉分' },
        ],
      },
      {
        id: 'duo',
        command: '趴开黑',
        aliases: ['趴双排', '趴车友', '开黑默契'],
        summary: '统计两名玩家之间的开黑场次、共同胜率与双排默契度',
        details: '支持 `趴开黑 @群友`、`趴开黑 151220`（默认与自己对比）或 `趴开黑 UID1 UID2`（任意两人对比）。',
        auth: 'uid',
        supportsAt: true,
        examples: [
          { cmd: '趴开黑 @群友', note: '查看你与该群友的双排开黑默契度' },
          { cmd: '趴开黑 1556514 151220', note: '统计两位指定 UID 玩家的历史同队数据' },
        ],
      },
      {
        id: 'collection',
        command: '趴收集',
        aliases: ['趴终突', '趴收藏', '趴皮肤'],
        summary: '生成全角色收集、突破与皮肤收藏总览图',
        details: '将账号已同步的全角色解锁状态、突破进度与皮肤收藏绘制成一张清晰的可视化海报图。',
        auth: 'login',
        supportsAt: true,
        examples: [
          { cmd: '趴收集', note: '生成本人全角色收集进度图' },
        ],
      },
      {
        id: 'reports',
        command: '趴今日 / 趴周报 / 趴群周报',
        aliases: ['趴今日', '趴日报', '趴周报', '趴群日报', '趴群周报'],
        summary: '个人今日/本周战报，以及全群活跃与高光周报',
        details: '自动汇总当日或本周的胜率、常用角色、连胜/连败走势与群内活跃排行海报。',
        auth: 'uid',
        supportsAt: true,
        examples: [
          { cmd: '趴今日', note: '查看本人今天的对局战报' },
          { cmd: '趴周报', note: '查看本人本周的完整战绩周报' },
          { cmd: '趴群周报', note: '生成本群本周群友战绩与肝度榜单' },
        ],
      },
      {
        id: 'fleet',
        command: '趴开车 / 趴车队',
        aliases: ['趴开房', '趴车队', '车队'],
        summary: '群内快速招募线上车队与高信誉开房发车',
        details: '打开游戏上线开房后，在群里发 `趴开车 地图 难度 [房号/密码]` 即可发布带快捷上车按钮的招募卡片；直接发 `趴车队` 查看当前本群活跃车队。',
        auth: 'uid',
        examples: [
          { cmd: '趴开车 森秋 疯狂', note: '在群内发起森秋幻境疯狂难度招募车队' },
          { cmd: '趴车队', note: '查看本群当前正在招募的活跃车队' },
        ],
      },
      {
        id: 'mod-search',
        command: '趴mod',
        aliases: ['趴工坊', 'mod工坊', '查mod'],
        summary: '在 QQ 群内直接检索星枢 Mod 工坊作品与直达链接',
        details: '按关键词搜索星枢工坊中的官方优化模块、立绘、卡面与 BGM 整合包，一键查看版本与工坊详情页。',
        auth: 'public',
        examples: [
          { cmd: '趴mod 手牌', note: '搜索星枢工坊中与「手牌」相关的模组' },
          { cmd: '趴mod NunNan', note: '查找 NunNan 卡牌替换汉化 Mod 最新版本' },
        ],
      },
    ],
  },
  {
    id: 'rank',
    navTitle: '排行与公会统计',
    title: '排行、拔线统计与官方公会',
    subtitle: '支持 36 位角色本群榜与全库总榜（直接输外号黑话也能搜！）、拔线榜与官方公会查询。',
    menuCommand: '趴排行',
    accent: 'cobalt',
    commands: [
      {
        id: 'rank-hero',
        command: '趴排行 / 趴总排行',
        aliases: ['趴排行', '趴总排行', '总排行'],
        summary: '查询本群或全库 36 角色胜场排行榜（全面支持角色黑话）',
        details: '默认查看综合榜或追加任意角色名/外号查看单角色榜单（例如 `趴排行 垃圾桶`、`趴总排行 打炮女`、`趴总排行 活跃`）。',
        auth: 'public',
        examples: [
          { cmd: '趴排行', note: '查看本群角色胜场排行' },
          { cmd: '趴总排行 垃圾桶', note: '用黑话查询 Z3000 的全库角色排行' },
          { cmd: '趴总排行 活跃', note: '查看全库活跃玩家分布榜' },
        ],
      },
      {
        id: 'giveup-rank',
        command: '趴排行 拔线 / 趴拔线 / 趴匿名',
        aliases: ['趴排行 拔线', '趴拔线', '拔线率', '趴匿名', '排行匿名'],
        summary: '查看拔线率榜单、个人拔线率及排行榜匿名隐私开关',
        details: '不想在公开排行榜暴露昵称时，可发送 `趴匿名 开启` 隐藏个人名字（发送 `趴匿名 关闭` 恢复显示）。',
        auth: 'public',
        supportsAt: true,
        examples: [
          { cmd: '趴排行 拔线', note: '查看本群拔线率榜单' },
          { cmd: '趴拔线', note: '查询个人历史拔线率统计' },
          { cmd: '趴匿名 开启', note: '在排行榜中匿名隐藏自己的昵称' },
        ],
      },
      {
        id: 'guild',
        command: '趴工会 / 趴查公会',
        aliases: ['趴工会', '趴公会', '趴查公会', '搜公会'],
        summary: '搜索官方公会列表或查询指定公会 / 群友所属公会详情',
        details: '支持按关键词翻页搜索官方公会，也支持通过公会 ID、公会名称或 `@群友` 直查对应公会的成员与详情。',
        auth: 'public',
        supportsAt: true,
        examples: [
          { cmd: '趴工会', note: '浏览官方公会排行列表' },
          { cmd: '趴工会 星枢', note: '按关键词搜索包含「星枢」的公会' },
          { cmd: '趴查公会 @群友', note: '查询该群友当前所在的官方公会详情' },
        ],
      },
    ],
  },
  {
    id: 'watch',
    navTitle: '视奸与上线提醒',
    title: '非登录系 · 视奸与特别关注',
    subtitle: '盯梢车友上线动态：普通视奸上线私聊提醒，特别关注位更可在每轮实时私聊推送手牌与筹码。',
    menuCommand: '趴视奸列表',
    accent: 'rose',
    commands: [
      {
        id: 'stalk-add',
        command: '趴视奸123456',
        aliases: ['趴视奸 @群友'],
        summary: '将指定 UID 或群友加入视奸提醒列表（仅私聊推送上线提醒）',
        details: '当目标玩家上线或开局时，星枢会悄悄通过私聊通知你，不会在群里刷屏。',
        auth: 'public',
        supportsAt: true,
        examples: [
          { cmd: '趴视奸1556514', note: '添加该 UID 到你的上线提醒列表' },
          { cmd: '趴视奸 @群友', note: '关注同群已绑定群友的上线动态' },
        ],
      },
      {
        id: 'special-watch',
        command: '趴特别关注123456',
        aliases: ['趴取消特别关注'],
        summary: '设置 1 个特别关注位，每轮私聊推送其手牌、筹码与数据',
        details: '每人拥有 1 个专属特别关注位，目标进入对局后每回合自动私聊推送实时手牌、筹码与局内数据卡片。',
        auth: 'public',
        supportsAt: true,
        examples: [
          { cmd: '趴特别关注1556514', note: '设为特别关注位，对局每轮私聊推送实时情报' },
          { cmd: '趴取消特别关注', note: '取消当前的特别关注位' },
        ],
      },
      {
        id: 'stalk-manage',
        command: '趴视奸列表 / 趴取消视奸123456',
        aliases: ['趴视奸列表', '趴取消视奸'],
        summary: '查看当前视奸列表、特别关注位与实时在线状态，或移除目标',
        details: '生成一张可视化列表卡片，一眼看清所有关注目标当前是否在线、在房间还是对局中。',
        auth: 'public',
        supportsAt: true,
        examples: [
          { cmd: '趴视奸列表', note: '查看所有已关注目标的实时在线状态' },
          { cmd: '趴取消视奸1556514', note: '从视奸列表中移除该 UID' },
        ],
      },
    ],
  },
  {
    id: 'catalog',
    navTitle: '图鉴、焚决与娱乐',
    title: '全量图鉴、焚决速查与互动娱乐',
    subtitle: '内置与星枢 Hub 同源的全 36 角色、筹码、地图图鉴，以及《吉星派对焚决 v1.3》黑话库和群聊小游戏。',
    menuCommand: '/帮助 2',
    accent: 'mint',
    commands: [
      {
        id: 'char-catalog',
        command: '/xschars · /xschar102',
        aliases: ['/xschars', '/xschars2', '/xschar102', '/xschar102_pvp', '/xschar102_pve', '/xschar102_skills', '/xschar102_growth', '/xschar102_bond', '/xschar102_skins', '/xschar102_archive', '/xschar102_emotes'],
        summary: '查询全 36 角色基础属性、标准/合作技能、潜能成长、羁绊皮肤与表情目录',
        details: '支持按角色编号（如 `102`）或角色名/外号查询，并可加后缀直达对应子页：`_pvp`（标准技能）、`_pve`（合作技能）、`_skills`（技能汇总）、`_growth`（合作成长与潜能）、`_bond`（羁绊与突破材料）、`_skins`（皮肤）、`_archive`（角色档案）、`_emotes`（游戏表情目录）。',
        auth: 'public',
        examples: [
          { cmd: '/xschars', note: '浏览全部角色列表（下一页用 /xschars2）' },
          { cmd: '/xschar102', note: '查看 102 号角色（芬妮）的基础资料' },
          { cmd: '/xschar102_pve', note: '查看芬妮的合作/PVE 技能与潜能' },
          { cmd: '/xschar102_skins', note: '查看芬妮的全部皮肤图鉴' },
        ],
      },
      {
        id: 'chip-map-catalog',
        command: '/xschips · /xsmaps',
        aliases: ['/xschips', '/xschips2', '/xschip50009', '/xsmaps', '/xsmaps2', '/xsmap82017'],
        summary: '查询游戏内筹码词条效果与全地图事件机制',
        details: '直接读取本地官方图鉴快照，无需打开游戏即可查阅任意筹码效果与合作/标准地图机制。',
        auth: 'public',
        examples: [
          { cmd: '/xschips', note: '查看筹码列表（下一页用 /xschips2）' },
          { cmd: '/xschip50009', note: '按编号或名称查指定筹码机制' },
          { cmd: '/xsmaps', note: '查看全部地图列表' },
          { cmd: '/xsmap82017', note: '查看森秋幻境（82017）等地图详细机制' },
        ],
      },
      {
        id: 'fenjue',
        command: '趴焚决',
        aliases: ['焚决', '趴黑话', '黑话', '趴攻略'],
        summary: '《吉星派对焚决 v1.3》与社区黑话/角色外号秒查',
        details: '看不懂群友说的「垃圾桶」「打炮女」「美刀」「龙宫」「0」「ymycc」？直接 `趴焚决 + 关键词` 秒查完整解释与关联角色/地图/筹码！',
        auth: 'public',
        examples: [
          { cmd: '趴焚决 垃圾桶', note: '速查外号对应的角色（Z3000）与核心机制' },
          { cmd: '趴焚决 美刀', note: '速查黑话对应的筹码与玩法说明' },
          { cmd: '趴焚决 龙宫', note: '速查地图简称与要点' },
        ],
      },
      {
        id: 'random-team',
        command: '趴随机',
        aliases: ['随机车队', '趴抽签'],
        summary: '随机抽取 4 人合作车队阵容、地图或单个角色',
        details: '不知道玩什么或者想和群友整活挑战时，一键摇出随机角色、随机地图或完整 4 人车队配置。',
        auth: 'public',
        examples: [
          { cmd: '趴随机', note: '随机生成角色或车队方案' },
          { cmd: '趴随机 4人', note: '一键摇出 4 人随机合作车队阵容' },
          { cmd: '趴随机 地图', note: '随机抽取一张地图挑战' },
        ],
      },
      {
        id: 'guess-hero',
        command: '趴猜角色',
        aliases: ['猜角色', '趴盲猜', '盲猜'],
        summary: '群内猜角色线索抢答小游戏',
        details: '机器人按角色特性、技能、黑话逐条给出线索，群友直接在群里抢答角色名或常用外号即可得分！',
        auth: 'public',
        examples: [
          { cmd: '趴猜角色', note: '在当前群开启一轮猜角色抢答' },
        ],
      },
    ],
  },
  {
    id: 'tools',
    navTitle: '聊天、联网与帮助',
    title: 'AI 对话、联网检索与内置帮助',
    subtitle: '支持 @星枢 自由聊天、公开网页与 B 站内容联网速读（来源按需折叠展开），以及群内菜单指令。',
    menuCommand: '/帮助',
    accent: 'amber',
    commands: [
      {
        id: 'web-search',
        command: '/搜索 关键词',
        aliases: ['/search', '/读网页 网址', '/read'],
        summary: '联网搜索公开网页或速读指定页面/视频内容',
        details: '联网回答默认只展示精炼正文并附带「查看来源」按钮（点击另发参考链接清单，不刷屏）；来源记录保留 24 小时，普通闲聊不会附带多余来源按钮。',
        auth: 'public',
        examples: [
          { cmd: '/搜索 吉星派对 3.3.0 更新', note: '联网检索公开网页并附带可展开来源' },
          { cmd: '/读网页 https://example.com', note: '读取并总结指定公开网页要点' },
        ],
      },
      {
        id: 'reset-chat',
        command: '/reset',
        summary: '仅清除你自己的 AI 对话上下文记忆',
        details: '想让星枢忘掉刚才的话题重新聊时发送即可，只重置个人上下文，不影响群内其他成员。',
        auth: 'public',
        examples: [
          { cmd: '/reset', note: '清空自己的聊天上下文记忆' },
        ],
      },
      {
        id: 'help-cmds',
        command: '/帮助',
        aliases: ['/help', '/xshelp', '趴帮助', '/星枢', '/免at', '/趴详细帮助'],
        summary: '打开 QQ 内交互式蓝字帮助菜单与免 @ 指引',
        details: '群内与私聊均直接可用，点击蓝字即可把指令自动填入 QQ 输入框，编辑参数后回车发送。可用 `/帮助 2`（图鉴）、`/帮助 3`（对局）、`/帮助 4`（联网）分页翻阅。',
        auth: 'public',
        examples: [
          { cmd: '/帮助', note: '打开主菜单（点击蓝字一键填入指令）' },
          { cmd: '/免at', note: '在群内查看全量消息开启步骤' },
          { cmd: '/趴详细帮助', note: '查看精简全量说明卡片' },
        ],
      },
    ],
  },
];

export const BOT_FAQS: BotFaqItem[] = [
  {
    id: 'faq-no-reply',
    question: '在群里发了指令但星枢没有回应怎么办？',
    answer: '通常有 3 种常见原因，按顺序排查即可解决：',
    bullets: [
      '群主尚未开启「全量消息」：未开启全量消息时，QQ 官方平台只会在你显式 `@星枢` 时推送消息。请先试试 `@星枢 /帮助`，或请群主按上方「免 @ 开启指引」打开全量消息。',
      '群聊处于「仅 @ 模式」：群内功能指令（如 `uid`、`趴手牌`、`/战绩`）在仅 @ 模式下仍可免 @ 使用，但普通闲聊需要真正 `@星枢` 才会回复。',
      '指令触发指向了其他机器人：如果消息同时 `@` 了群内其他机器人，星枢会主动避让避免刷屏冲突。',
    ],
  },
  {
    id: 'faq-auth-diff',
    question: '「非登录系」和「登录系（需趴登录）」有什么区别？',
    answer: '日常查战绩、看实时手牌/筹码、查信誉、看排行榜、查图鉴和焚决都完全不需要登录账号，只需要绑定你的游戏 UID（例如发送 `uid1556514`）即可使用。',
    bullets: [
      '非登录系：`uid`、`/战绩`、`趴战绩 0`、`趴手牌/筹码/数据`、`趴信誉`、`趴开黑`、`趴今日/周报`、`趴排行`、`趴视奸`、全部角色/筹码/地图图鉴与 `趴焚决`。',
      '登录系（发送 `趴登录` 解锁）：`趴场次`（全量角色/地图胜场）、`趴好友`、`趴同步`、`趴收集`、`趴小镇`（云端离线 10 次）、`趴扫店`、`趴托管`。',
    ],
  },
  {
    id: 'faq-login-safety',
    question: '使用「趴登录」授权安全吗？会被别人看到二维码或密码吗？',
    answer: '星枢采用一次性 HTTPS 安全授权页机制，保护你的账号凭证：',
    bullets: [
      '发送 `趴登录` 时若当前 QQ 已有有效授权会直接复用；需要重新授权时仅发送一条临时授权消息，打开链接或超时后会自动整条撤回。',
      '请只在星枢官方 HTTPS 授权页内输入手机号/验证码或完成扫码，绝对不要把验证码、密码或令牌直接发到 QQ 群聊中。',
      '二维码仅通过 QQ 临时素材上传，服务端不保留公开图片缓存；换号可随时发 `趴登录 换号`。',
    ],
  },
  {
    id: 'faq-mobile-bind',
    question: '手机端（TapTap / B 站 / 小米 / vivo / OPPO / 4399）如何绑定？',
    answer: '电脑与手机端均通用 `趴登录` 快捷授权页（网页支持电脑快捷助手、安卓助手直达、填满验证码自动登录与 Steam 扫码）。若遇到部分未适配快捷助手的渠道，可在游戏内通过星枢插件生成 8 位绑定码，再向机器人发送 `趴绑定 8位码` 完成绑定。',
  },
  {
    id: 'faq-slang',
    question: '记不住角色全名或编号怎么办？',
    answer: '星枢内置了《吉星派对焚决 v1.3》与全 36 角色外号黑话词典，排行、图鉴与焚决指令都支持直接输入常见简称和外号（例如「垃圾桶」= Z3000、「老板娘」= 帕露南、「打炮女」= 梅加斯、「太刀」= 美咲、「0」= 凛、「奶牛猫」= 南希露）。随时发 `趴焚决 关键词` 即可秒查！',
  },
  {
    id: 'faq-params',
    question: '教程里的指令前缀 `/` 和参数空格怎么写？',
    answer: '星枢对绝大多数功能指令都做了宽松兼容：',
    bullets: [
      '开头的 `/` 基本均可省略（例如 `/战绩` 与 `战绩`、`/帮助` 与 `趴帮助` 等效）。',
      '参数一般用空格分隔，例如 `趴战绩 0`、`趴开车 森秋 疯狂`、`趴焚决 垃圾桶`；而 `uid123456`、`趴视奸123456`、`趴开黑151220` 同时兼容带空格和不带空格写法。',
      '标有「支持 @群友」的指令在开启全量消息的群里可以直接 `@` 已绑定 UID 的群友查询对方公开数据。',
    ],
  },
];
