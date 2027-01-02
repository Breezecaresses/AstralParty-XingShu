import { useSyncExternalStore } from 'react';
import { type Album, album, isMoment, momentOf, noteSeen } from '../album.ts';
import { RARE } from '../rare/index.ts';
import { SCENES } from '../scenes.ts';
import { aroundNewYear, seasonOf } from '../season.ts';
import { type Book, BOOKS, type Facts, findMedal, haveOf, type Medal } from './books.ts';
import { callParade, KEY } from './waiting.ts';

/* 拿到了哪些奖章，只记在这台电脑上。拿到的不收回，以后名单变了也一样。 */

/** 每次有变化都换一个新的，所以可以直接拿来比。 */
export interface MedalCase {
  /** 奖章的 id → 什么时候拿到的，写法和 album.ts 里的一样。 */
  got: Readonly<Record<string, string>>;
  /** 收藏记录里看不出来的事：哪几天看到过、几点看到的、点过哪些。 */
  marks: readonly string[];
  /** 还没演过的，和在成就页里还没看过的，先拿到的在前。 */
  untold: readonly string[];
  fresh: readonly string[];
  /** 看过哪些场景。它存在 album.ts 那里，放在这里是为了算进度。 */
  seen: Album;
}

const isId = (id: unknown): id is string => typeof id === 'string' && /^[a-z0-9-]{1,60}$/.test(id);
const ids = (list: unknown) => (Array.isArray(list) ? [...new Set(list.filter(isId))] : []);

/** 记录里可能有别的东西，只认写对了的。名单里没有的奖章也留着：可能是新版记下的。 */
export function readCase(text: string | null, seen: Album): MedalCase {
  let all: Record<string, unknown> = {};
  try {
    const read: unknown = JSON.parse(text ?? '{}');
    if (read && typeof read === 'object' && !Array.isArray(read)) all = read as Record<string, unknown>;
  } catch {
    // 坏了就当没有。
  }
  const had = all.got && typeof all.got === 'object' && !Array.isArray(all.got) ? Object.entries(all.got) : [];
  const got = Object.fromEntries(had.filter(([id, when]) => isId(id) && isMoment(when)).slice(0, 1000)) as Record<string, string>;
  const known = (list: unknown) => ids(list).filter((id) => got[id] && findMedal(id));
  return { got, marks: ids(all.marks).slice(0, 2000), untold: known(all.untold), fresh: known(all.fresh), seen };
}

export const writeCase = ({ got, marks, untold, fresh }: MedalCase) => JSON.stringify({ got, marks, untold, fresh });

export const factsOf = ({ got, marks, seen }: MedalCase): Facts => ({
  seen: (scenes) => scenes.filter((id) => seen[id]).length,
  count: (start) => marks.filter((mark) => mark.startsWith(start)).length,
  got: (medal) => Boolean(got[medal]),
});

/** 这个时候看到小场景，该记下什么。早期的收藏记录只有日子，说不清几点的就不算时间。 */
export function marksAt(when: string): string[] {
  const [day, time] = when.split(' ');
  const [year, month, date] = day.split('-').map(Number);
  const on = new Date(year, month - 1, date);
  const season = seasonOf(on);
  const marks: string[] = [];
  if (season) marks.push(`day-${day}`);
  if (season === 'spring') marks.push(`spring-${day}`);
  if (aroundNewYear(on)) marks.push('eve');
  // 时和分都补足了两位，按字比就是按时间比。
  if (!time) return marks;
  if (season && time < '00:10') marks.push('midnight');
  if (time >= '02:00' && time < '05:00') marks.push('night');
  if (time >= '05:00' && time < '08:00') marks.push('dawn');
  return marks;
}

/** 添上记号，把够条件的奖章发了。什么都没变就还是原来那个。 */
export function advance(box: MedalCase, marks: readonly string[], when: string, books: readonly Book[] = BOOKS): MedalCase {
  const news = [...new Set(marks)].filter((mark) => !box.marks.includes(mark));
  const next = news.length ? { ...box, marks: [...box.marks, ...news] } : box;
  const got = { ...next.got };
  const facts = factsOf({ ...next, got });
  const given: string[] = [];
  // 大奖章排在最后，这一批刚发的也数得到。
  for (const medal of books.flatMap((book) => [...book.medals, book.large])) {
    if (got[medal.id] || haveOf(medal, facts) < medal.need) continue;
    got[medal.id] = when;
    given.push(medal.id);
  }
  return given.length ? { ...next, got, untold: [...next.untold, ...given], fresh: [...next.fresh, ...given] } : next;
}

const readers = new Set<() => void>();
let kept: MedalCase | undefined;

const save = (box: MedalCase) => {
  kept = box;
  try {
    localStorage.setItem(KEY, writeCase(box));
  } catch {
    // 存不了，这次打开期间也算数。
  }
  // 晚一步再说：第一次读出来时，页面可能正画到一半。
  if (box.untold.length) queueMicrotask(callParade);
};

/** 读出来，有奖章以前就看过的也补上。 */
function load(): MedalCase {
  let text: string | null = null;
  try {
    text = localStorage.getItem(KEY);
  } catch {
    // 读不了就当没有。
  }
  const seen = album();
  const read = readCase(text, seen);
  const box = advance(read, [...SCENES, ...RARE].flatMap((scene) => (seen[scene.id] ? marksAt(seen[scene.id]) : [])), momentOf(new Date()));
  kept = box;
  if (box !== read) save(box);
  return box;
}

/** 现在的记录。 */
export const medalCase = (): MedalCase => kept ?? load();

function change(next: MedalCase) {
  if (next === kept) return;
  save(next);
  readers.forEach((tell) => tell());
}

const subscribe = (tell: () => void) => {
  readers.add(tell);
  return () => { readers.delete(tell); };
};

/** 现在的记录，变了会重画。 */
export const useMedalCase = () => useSyncExternalStore(subscribe, medalCase, medalCase);

/** 在启动栏上看到了，不是第一次看到的也要说。隐藏款和它平常的样子一起写。 */
export function saw(scenes: readonly string[], now = new Date()) {
  const box = medalCase();
  noteSeen(scenes, now);
  const when = momentOf(now);
  change(advance(box.seen === album() ? box : { ...box, seen: album() }, marksAt(when), when));
}

const note = (mark: string, now: Date) => change(advance(medalCase(), [mark], momentOf(now)));

/** 点了启动栏上的小场景。隐藏款算它平常的那个。 */
export const poked = (scene: string, now = new Date()) => note(`poke-${scene}`, now);

/** 在收藏里又看了一遍。 */
export const replayed = (now = new Date()) => note('again', now);

/** 没看清就被打断的，隔多久再演，毫秒；每次打开最多放回几次。一直在点的人，不用反复看同一个开头。 */
const [AGAIN, MOST] = [20_000, 3];
let told: readonly string[] = [];
let cuts = 0;
let after = 0;

/** 还没演过的里面最好的一枚，和另外有几枚。取走就都算演过了；没有，或者刚被打断过，就是空的。 */
export function tell(now = performance.now()): { medal: Medal; others: number } | undefined {
  const box = medalCase();
  if (now < after) return undefined;
  const medals = box.untold.flatMap((id) => findMedal(id) ?? []);
  if (!medals.length) return undefined;
  told = box.untold;
  change({ ...box, untold: [] });
  return { medal: medals.reduce((best, one) => (one.tier > best.tier ? one : best)), others: medals.length - 1 };
}

/** 刚才取走的没让人看清，放回去。这期间在成就页里看过的，不用再演。 */
export function untell(now = performance.now()) {
  const box = medalCase();
  const back = told.filter((id) => box.fresh.includes(id) && !box.untold.includes(id));
  told = [];
  if (!back.length || cuts >= MOST) return;
  cuts += 1;
  after = now + AGAIN;
  change({ ...box, untold: [...back, ...box.untold] });
}

/** 还没演过的都不演了，成就页里还是新的。 */
export function forget() {
  const box = medalCase();
  if (box.untold.length) change({ ...box, untold: [] });
}

/** 看过成就页了。都看到了，就不用再演。 */
export function lookedAt() {
  const box = medalCase();
  if (box.fresh.length || box.untold.length) change({ ...box, untold: [], fresh: [] });
}

/** 一共几枚、拿到几枚，大奖章也算。给了 book 就只数那一批架子上的，不算大奖章。 */
export function tallyOf({ got }: MedalCase, book?: Book): { all: number; had: number } {
  const medals = book ? book.medals : BOOKS.flatMap((one) => [...one.medals, one.large]);
  return { all: medals.length, had: medals.filter((medal) => got[medal.id]).length };
}
