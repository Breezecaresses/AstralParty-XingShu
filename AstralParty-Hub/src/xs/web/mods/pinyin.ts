/**
 * 用拼音找模组：打“shoupai”或者“sp”都能找到“手牌监视”。输入法里还没选字的时候，搜索框里已经有拼音了，
 * 这时就能先把结果列出来。
 *
 * 汉字的拼音不用另外带一份字典：浏览器按拼音给汉字排序，下面这 401 个字是每个音节排在最前面的那一个，
 * 一个字落在哪两个中间，就是哪个音节。常用的 6,763 个字里有 55 个对不上，都是多音字或很少见的字；
 * 模组名字里会用到的多音字另外写在 MORE 里。
 * 这张表是用 Windows 自带的文字库（ICU 的 Han-Latin）和 Intl.Collator('zh-Hans-CN') 算出来的。
 */
const HEADS = [
  '吖哎安肮凹丷挀扳邦勹卑奔伻屄边灬憋汃冫癶峬嚓偲参仓撡冊嵾曽叉芆辿伥抄车抻阷吃充抽出歘巛刅吹旾逴呲匆凑粗汆崔邨搓咑呆丹当刀嘚扥氐嗲刁爹丁丟东吺',
  '厾耑垖吨多妸诶奀鞥发帆匚飞分丰覅夫旮侅甘冈皋戈鉻根刯工勾估瓜乖关光归丨呙哈咍佄夯茠诃黒拫亨噷齁乎花怀欢巟灰昏吙丌加戋江艽阶巾坕冂丩凥姢噘军咔',
  '开刊忼尻匼剋劥空抠扝夸蒯宽匡亏坤扩垃来兰啷捞仂勒崚哩俩奁良撩毟拎伶溜囖瞜噜驴娈掠抡啰呣埋嫚牤猫嚒呅椚擝咪宀喵乜民名谬摸哞毪拏腉囡囔孬疒娞恁能',
  '嗯妮拈娘鸟捏囜宁妞农羺奴女奻疟黁喔讴妑拍眅乓抛呸喷匉丕囨剽蔈姘乒钋剖仆七掐千呛悄苆亲靑卭丘区奍炔夋呥穣娆惹人扔日戎厹邚挼婑瞤捼仨毢三桒掻閪森',
  '僧杀筛山伤弰奢谁申升尸収书刷衰闩双脽吮说厶忪凁苏狻夊孙唆他囼坍汤夲忑熥剔天旫帖厅囲偷凸湍推吞乇屲歪弯尢危昷翁挝乌夕呷仙乡灱些心星凶休吁吅削坃',
  '丫恹央幺倻一囙应哟佣优込囦曰晕帀災兂匨傮则贼怎増扎夈枬张佋蜇贞凧之中州朱抓跩专妆隹宒拙乲宗邹租钻厜尊嘬',
].join('');

const SYLLABLES = (
  'a ai an ang ao ba bai ban bang bao bei ben beng bi bian biao bie bin bing bo bu ca cai can cang cao ce cen ceng cha ' +
  'chai chan chang chao che chen cheng chi chong chou chu chuai chuan chuang chui chun chuo ci cong cou cu cuan cui cun ' +
  'cuo da dai dan dang dao de deng di dian diao die ding diu dong dou du duan dui dun duo e ei en er fa fan fang fei fen ' +
  'feng fou fu ga gai gan gang gao ge gei gen geng gong gou gu gua guai guan guang gui gun guo ha hai han hang hao he hei ' +
  'hen heng hong hou hu hua huai huan huang hui hun huo ji jia jian jiang jiao jie jin jing jiong jiu ju juan jue jun ka ' +
  'kai kan kang kao ke ken keng kong kou ku kua kuai kuan kuang kui kun kuo la lai lan lang lao le lei leng li lia lian ' +
  'liang liao lie lin ling liu long lou lu lv luan lve lun luo ma mai man mang mao me mei men meng mi mian miao mie min ' +
  'ming miu mo mou mu na nai nan nang nao ne nei nen neng n ni nian niang niao nie nin ning niu nong nou nu nv nuan nve ' +
  'nuo o ou pa pai pan pang pao pei pen peng pi pian piao pie pin ping po pou pu qi qia qian qiang qiao qie qin qing ' +
  'qiong qiu qu quan que qun ran rang rao re ren reng ri rong rou ru ruan rui run ruo sa sai san sang sao se sen seng sha ' +
  'shai shan shang shao she shei shen sheng shi shou shu shua shuai shuan shuang shui shun shuo si song sou su suan sui ' +
  'sun suo ta tai tan tang tao te teng ti tian tiao tie ting tong tou tu tuan tui tun tuo wa wai wan wang wei wen weng wo ' +
  'wu xi xia xian xiang xiao xie xin xing xiong xiu xu xuan xue xun ya yan yang yao ye yi yin ying yo yong you yu yuan ' +
  'yue yun za zai zan zang zao ze zei zen zeng zha zhai zhan zhang zhao zhe zhen zheng zhi zhong zhou zhu zhua zhuai ' +
  'zhuan zhuang zhui zhun zhuo zi zong zou zu zuan zui zun zuo'
).split(' ');

/** 多音字的其他读法。 */
const MORE: Record<string, string[]> = {
  长: ['chang'], 重: ['chong'], 行: ['hang'], 率: ['shuai'], 角: ['jue'], 传: ['zhuan'], 弹: ['tan'], 藏: ['zang'], 乐: ['yue'], 调: ['tiao'],
  还: ['huan'], 了: ['liao'], 的: ['di'], 得: ['dei'], 都: ['du'], 会: ['kuai'], 觉: ['jiao'], 差: ['chai'], 降: ['xiang'], 强: ['jiang'],
  朝: ['zhao'], 单: ['shan'], 著: ['zhe'], 椎: ['chui'], 卡: ['qia'], 盛: ['cheng'], 薄: ['bo'], 血: ['xie'], 数: ['shuo'], 种: ['chong'],
};

let collator: Intl.Collator | null | undefined;
const known = new Map<string, string[]>();
const isHan = (char: string) => /\p{Script=Han}/u.test(char);

/** 一个汉字的读音，第一个是最常用的。浏览器不会按拼音排序时，返回空的。 */
export function readingsOf(char: string): string[] {
  const cached = known.get(char);
  if (cached) return cached;
  if (collator === undefined) {
    collator = Intl.Collator.supportedLocalesOf('zh-Hans-CN').length ? new Intl.Collator('zh-Hans-CN') : null;
    // 有的精简浏览器说支持，其实按编码排。用两个字试一下：阿应该在中前面，而编码正好相反。
    if (collator && collator.compare('阿', '中') > 0) collator = null;
  }
  let readings: string[] = [];
  if (collator && isHan(char)) {
    let low = 0;
    let high = SYLLABLES.length - 1;
    while (low < high) {
      const middle = (low + high + 1) >> 1;
      if (collator.compare(HEADS[middle], char) <= 0) low = middle;
      else high = middle - 1;
    }
    readings = [SYLLABLES[low], ...(MORE[char] ?? [])];
  }
  known.set(char, readings);
  return readings;
}

/** 查询里只有字母时才按拼音找。输入法里没选字时，音节之间可能有撇号或空格。 */
export function asPinyin(query: string): string {
  const letters = query.toLowerCase().replace(/[\s'’]/gu, '').replace(/ü/gu, 'v');
  return /^[a-z]{2,}$/u.test(letters) ? letters : '';
}

/**
 * 这段文字里有没有 query：照原样找；只有字母的，再按拼音找。
 * 输入法里选好了前一半字、后一半还是拼音的（“赛ke'si”），两半分开找，都有才算。
 */
export function holds(text: string, query: string): boolean {
  const word = query.trim().toLowerCase();
  const has = (part: string) => {
    const letters = asPinyin(part) || (/^[a-z]$/u.test(part) ? part : '');
    return text.toLowerCase().includes(part) || (letters !== '' && spotPinyin(text, letters) !== null);
  };
  if (!word || has(word)) return true;
  const parts = word.replace(/(\p{Script=Han})(?=[a-z])/gu, '$1 ').replace(/([a-z'’])(?=\p{Script=Han})/gu, '$1 ').split(' ');
  return parts.length > 1 && parts.every(has);
}

/** 从第 from 个字开始，每个字读全，最后一个字可以只打一半：shoup 找得到“手牌”。返回对到第几个字为止，对不上是 -1。 */
function spelled(chars: readonly string[], from: number, letters: string): number {
  if (!letters) return from;
  if (from >= chars.length) return -1;
  const char = chars[from];
  const readings = readingsOf(char);
  if (!readings.length) return !/\s/u.test(char) && letters.startsWith(char.toLowerCase()) ? spelled(chars, from + 1, letters.slice(1)) : -1;
  for (const reading of readings) {
    if (letters.length <= reading.length) {
      if (reading.startsWith(letters)) return from + 1;
    } else if (letters.startsWith(reading)) {
      const to = spelled(chars, from + 1, letters.slice(reading.length));
      if (to >= 0) return to;
    }
  }
  return -1;
}

/** 每个字只打第一个字母：sp、spjs 找得到“手牌监视”。 */
const initials = (chars: readonly string[], from: number, letters: string) =>
  from + letters.length <= chars.length && [...letters].every((letter, i) => readingsOf(chars[from + i]).some((reading) => reading[0] === letter))
    ? from + letters.length
    : -1;

/** 拼音在这段文字里对上了第几个字到第几个字；没有就是 null。short 为真时也认只打首字母的。 */
export function spotPinyin(text: string, letters: string, short = true): [from: number, to: number] | null {
  const chars = Array.from(text);
  for (let from = 0; from < chars.length; from += 1) {
    if (!isHan(chars[from])) continue;
    const to = Math.max(spelled(chars, from, letters), short ? initials(chars, from, letters) : -1);
    if (to > from) return [from, to];
  }
  return null;
}
