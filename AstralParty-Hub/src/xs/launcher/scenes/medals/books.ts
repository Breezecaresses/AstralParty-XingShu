import { RARE } from '../rare/index.ts';
import { SCENES } from '../scenes.ts';
import type { Season } from '../season.ts';
import type { ArtId } from './art.ts';

/** 1 普通，2 稀有，3 传说，4 大奖章。 */
export type Tier = 1 | 2 | 3 | 4;

export interface Words {
  zh: string;
  en: string;
}

/** 发奖章时查的几样东西，见 case.ts 的 factsOf。 */
export interface Facts {
  /** 这些场景里看过几个。 */
  seen: (ids: readonly string[]) => number;
  /** 这样开头的记号有几个。 */
  count: (start: string) => number;
  /** 这一枚拿到了没有。 */
  got: (medal: string) => boolean;
}

export interface Medal {
  /** 存在玩家电脑上，定了就不能改。 */
  id: string;
  name: Words;
  how: Words;
  tier: Tier;
  /** 上面画的是什么，见 art.ts。 */
  art: ArtId;
  /** have 到了这么多就拿到。进度和发放用的是同一个数。 */
  need: number;
  have: (facts: Facts) => number;
  /** 没拿到之前一个字也不提。大奖章也不等它，不然全看运气。 */
  hidden?: boolean;
}

/** 一批场景的奖章。不隐藏的都拿到，就合成大的那一枚。 */
export interface Book {
  id: string;
  name: Words;
  medals: readonly Medal[];
  large: Medal;
}

const medal = (id: string, zh: string, en: string, howZh: string, howEn: string, tier: Tier, art: ArtId, need: number, have: Medal['have'], hidden?: boolean): Medal => ({
  id,
  name: { zh, en },
  how: { zh: howZh, en: howEn },
  tier,
  art,
  need,
  have,
  hidden,
});

function book(id: string, name: Words, large: Words, art: ArtId, medals: readonly Medal[]): Book {
  const open = medals.filter((one) => !one.hidden);
  return {
    id,
    name,
    medals,
    large: {
      id: `${id}-large`,
      name: large,
      how: { zh: '集齐这一批的奖章后合成，还没发现的成就不计入', en: 'Collect every medal in this set to forge this one. Medals not discovered yet do not count.' },
      tier: 4,
      art,
      need: open.length,
      have: (facts) => open.filter((one) => facts.got(one.id)).length,
    },
  };
}

const ALL = SCENES.map((scene) => scene.id);
const RARES = RARE.map((scene) => scene.id);
const of = (season: Season) => SCENES.filter((scene) => scene.season === season).map((scene) => scene.id);
const [WINTER, SPRING] = [of('winter'), of('spring')];
const SNOWY = ['snowman', 'snowfight', 'skating', 'pawprints'];

/**
 * 所有的奖章。有了新的场景，在末尾加一批，别的都不用改，已经拿到的也不收回。
 * 条件不能写只在某一天才有的场景：玩家拿到新版时，那天可能已经过了。
 */
export const BOOKS: readonly Book[] = [
  book('winter', { zh: '冬天', en: 'Winter' }, { zh: '冬日大奖章', en: 'Grand Winter Medal' }, 'winter-large', [
    medal('first', '开张大吉', 'Open for Business', '看到第一个小场景', 'See your first launch bar scene', 1, 'ribbon', 1, (facts) => facts.seen(ALL)),
    medal('teru', '被炉时间', 'Kotatsu Time', '看过照在被炉里打盹', 'See Teru nap at the kotatsu', 1, 'kotatsu', 1, (facts) => facts.seen(['teru'])),
    medal('mochi', '捣年糕', 'Mochi Makers', '看过米米捣年糕', 'See Mimi pound rice cakes', 1, 'mochi', 1, (facts) => facts.seen(['mochi'])),
    medal('poke', '打个招呼', 'Say Hello', '点一下正在演的小场景', 'Click a scene while it plays', 1, 'penguin', 1, (facts) => facts.count('poke-')),
    medal('snow', '下雪天', 'Snow Day', '看过 3 个雪地里的小场景', 'See 3 scenes set in the snow', 2, 'snowman', 3, (facts) => facts.seen(SNOWY)),
    medal('days-3', '常来常往', 'Regular Visitor', '过节时有 3 天看到小场景', 'See a scene on 3 days during the holidays', 2, 'visits', 3, (facts) => facts.count('day-')),
    medal('winter-6', '冬日常客', 'Winter Regular', '看过 6 个冬天的小场景', 'See 6 winter scenes', 2, 'cocoa', 6, (facts) => facts.seen(WINTER)),
    medal('midnight', '零点守岁', 'Midnight Watch', '过节时，零点后 10 分钟内看到小场景', 'During the holidays, see a scene within 10 minutes after midnight', 3, 'midnight', 1, (facts) => facts.count('midnight')),
    medal('winter-12', '围炉夜话', 'Fireside Stories', '看过 12 个冬天的小场景', 'See 12 winter scenes', 3, 'hearth', 12, (facts) => facts.seen(WINTER)),
    medal('rare-1', '百里挑一', 'One in a Hundred', '看到 1 个隐藏款', 'See a rare scene', 2, 'capsules', 1, (facts) => facts.seen(RARES), true),
  ]),
  book('spring', { zh: '春节', en: 'Spring Festival' }, { zh: '春节大奖章', en: 'Grand Spring Medal' }, 'spring-large', [
    medal('lion', '狮子迎门', 'Lion at the Door', '看过舞狮嘎呜', 'See Lion Gawu dance', 1, 'lion', 1, (facts) => facts.seen(['lion'])),
    medal('fire', '噼里啪啦', 'Snap, Crackle', '看过爆竹呱呱放鞭炮', 'See the Cracker Croaks set off firecrackers', 1, 'firecracker', 1, (facts) => facts.seen(['firewatch'])),
    medal('eve', '守到除夕', 'New Year’s Vigil', '除夕或初一看到小场景', 'See a scene on Lunar New Year’s Eve or New Year’s Day', 2, 'new-years-eve', 1, (facts) => facts.count('eve')),
    medal('spring-4', '热热闹闹', 'The More the Merrier', '看过 4 个春节的小场景', 'See 4 Spring Festival scenes', 2, 'drum', 4, (facts) => facts.seen(SPRING)),
    medal('fortune', '财神到', 'Here Comes Fortune', '看过帕露南打扮成财神', 'See Parunan dress up as the god of wealth', 2, 'fortune', 1, (facts) => facts.seen(['fortune'])),
    medal('spring-days', '天天拜年', 'Daily Greetings', '春节期间有 5 天看到小场景', 'See a scene on 5 days during the Spring Festival', 3, 'greetings', 5, (facts) => facts.count('spring-')),
    medal('spring-8', '满堂彩', 'Full House', '看过全部 8 个春节的小场景', 'See all 8 Spring Festival scenes', 3, 'pinwheel', 8, (facts) => facts.seen(SPRING)),
    medal('golden-lion', '金狮献瑞', 'Golden Blessing', '看到金光巨狮', 'See the giant golden lion', 3, 'golden-lion', 1, (facts) => facts.seen(['golden-lion']), true),
  ]),
  book('always', { zh: '常驻', en: 'All Year' }, { zh: '常驻大奖章', en: 'Grand All-Year Medal' }, 'always-large', [
    medal('again', '意犹未尽', 'Encore', '在收藏里再看一遍', 'Watch a scene again in the collection', 1, 'replay', 1, (facts) => facts.count('again')),
    medal('seen-5', '小有收藏', 'Small Collection', '看过 5 个小场景', 'See 5 launch bar scenes', 1, 'jar', 5, (facts) => facts.seen(ALL)),
    medal('poke-5', '人缘不错', 'Good Company', '点过 5 个不同的小场景', 'Click 5 different scenes', 2, 'friends', 5, (facts) => facts.count('poke-')),
    medal('night', '夜猫子', 'Night Owl', '凌晨 2 点到 5 点看到小场景', 'See a scene between 2 and 5 in the morning', 2, 'night-cat', 1, (facts) => facts.count('night')),
    medal('dawn', '早起的鸟', 'Early Bird', '早上 5 点到 8 点看到小场景', 'See a scene between 5 and 8 in the morning', 2, 'rooster', 1, (facts) => facts.count('dawn')),
    medal('seen-15', '收藏家', 'Collector', '看过 15 个小场景', 'See 15 launch bar scenes', 3, 'star-dome', 15, (facts) => facts.seen(ALL)),
    medal('rare-3', '深藏不露', 'Hidden Depths', '看到 3 个隐藏款', 'See 3 rare scenes', 2, 'chest', 3, (facts) => facts.seen(RARES), true),
    medal('rare-8', '八仙过海', 'All Eight', '看到全部 8 个隐藏款', 'See all 8 rare scenes', 3, 'gourd', 8, (facts) => facts.seen(RARES), true),
  ]),
];

/** 每一枚，大奖章排在它那一批的末尾。 */
export const MEDALS: readonly Medal[] = BOOKS.flatMap((one) => [...one.medals, one.large]);

export const findMedal = (id: string) => MEDALS.find((one) => one.id === id);

/** 到哪一步了，最多到 need。 */
export const haveOf = (one: Medal, facts: Facts) => Math.min(one.need, one.have(facts));

const TIERS: Record<Tier, Words> = {
  1: { zh: '普通成就', en: 'Common' },
  2: { zh: '稀有成就', en: 'Uncommon' },
  3: { zh: '传说成就', en: 'Legendary' },
  4: { zh: '大奖章', en: 'Grand medal' },
};

export interface Telling {
  /** 架子上写的名字。 */
  short: string;
  name: string;
  how: string;
  tier?: string;
  /** 连剪影都不给看。 */
  secret: boolean;
}

/** 页面上该怎么说这一枚。隐藏的没拿到时，名字、条件、等级都不露，所以页面上的字都从这里取。 */
export function tellingOf(one: Medal, got: boolean, zh: boolean): Telling {
  if (one.hidden && !got) {
    return zh
      ? { short: '？？？', name: '还没发现的成就', how: '继续看小场景，也许会遇到', secret: true }
      : { short: '???', name: 'Not discovered yet', how: 'Keep watching the scenes and you may come across it', secret: true };
  }
  const name = zh ? one.name.zh : one.name.en;
  return { short: name, name, how: zh ? one.how.zh : one.how.en, tier: zh ? TIERS[one.tier].zh : TIERS[one.tier].en, secret: false };
}
