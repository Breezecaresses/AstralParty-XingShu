import { PAGE_GLYPHS } from '../../../launcher/glyphPaths';
import { SHAPES } from '../../shapes';

type Two = readonly [zh: string, en: string];

export interface Corner {
  /** 去哪一页。没有写的是“下载启动器”，直接打开下载窗口。 */
  to?: string;
  glyph: readonly string[];
  /** 格子里的名字，要分两行的从“|”断开。 */
  name: Two;
  /** 接在“吉星派对里，”后面的半句。 */
  say: Two;
  lead: Two;
  /** 中间那个按钮。 */
  act: Two;
}

/** 棋盘的四个角：左上、右上、右下、左下。它们不跟着外圈走。 */
export const CORNERS: readonly Corner[] = [
  {
    glyph: SHAPES.download,
    name: ['下载|启动器', 'Get the|launcher'],
    say: ['先装好星枢启动器。', 'start with the launcher.'],
    lead: [
      '有了启动器，点一下就能安装模组，随时可以停用。启动器支持 Windows 和安卓。',
      'The launcher installs mods in one click and turns them off at any time. It runs on Windows and Android.',
    ],
    act: ['下载启动器', 'Get the launcher'],
  },
  {
    to: '/stats',
    glyph: PAGE_GLYPHS.ranking,
    name: ['数据统计', 'Stats'],
    say: ['谁出场最多？', 'who gets played the most?'],
    lead: [
      '每个角色的出场和胜率，每张地图的难度，还有你自己的战绩和回放。',
      'Play and win rates, how hard each map is, and your own matches and replays.',
    ],
    act: ['查看数据统计', 'See the stats'],
  },
  {
    to: '/extensions/creator',
    glyph: PAGE_GLYPHS.plugins,
    name: ['投稿', 'Submit|a mod'],
    say: ['也放进你做的模组。', 'add a mod of your own.'],
    lead: [
      '皮肤、卡图、语音和插件都可以投稿。通过审核后，它也会出现在这一圈上。',
      'Skins, card art, voices and plugins are all welcome. Once approved, yours joins this ring.',
    ],
    act: ['投稿你的模组', 'Submit your mod'],
  },
  {
    to: '/bot',
    glyph: SHAPES.bot,
    name: ['Bot', 'Bot'],
    say: ['想查什么，问 Bot。', 'just ask the Bot.'],
    lead: [
      '查战绩、查角色、查筹码：在 QQ 群里发一条指令，星枢 Bot 马上回答。',
      'Matches, characters, chips: send a command in the QQ group and the Bot answers right away.',
    ],
    act: ['查看可用指令', 'See the commands'],
  },
];
