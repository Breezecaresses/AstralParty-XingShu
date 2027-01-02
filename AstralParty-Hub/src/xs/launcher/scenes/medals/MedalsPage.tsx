import { type CSSProperties, useEffect, useLayoutEffect, useRef, useState } from 'react';
import { useDot } from '../../../web/figures/Figure';
import { CALM, useMedia } from '../../../web/useMedia';
import { useCells } from '../../data/codex/art';
import { useLaunch } from '../../launchController';
import { useDockFigures } from '../dockFigures';
import { Halved, whenText } from '../words';
import { type Book, BOOKS, type Facts, findMedal, haveOf, type Medal, MEDALS, tellingOf } from './books';
import { factsOf, lookedAt, type MedalCase, medalCase, tallyOf, useMedalCase } from './case';
import { coinSide, tierInk } from './coin';
import { alignCoins, cellOf, type Coins, LiveCoin, ShelfCoin, useTurns } from './MedalCoin';
import MedalMerge from './MedalMerge';
import './medals.css';

/** 一层最多放几枚。 */
const ROW = 5;
/** 大奖章和旁边的架子隔多远，像素。 */
const GAP = 16;

/** 架子上的、大奖章，宽高各多少格。 */
const [SMALL, LARGE] = [coinSide(), coinSide(BOOKS[0].large.art)];

interface Room {
  cols: number;
  /** 架子上的、大奖章，一格各有几个像素。 */
  cell: number;
  grand: number;
  /** 大奖章在架子右边，单独一列；放不下时站在最后一层的末尾，占两个位子。 */
  beside: boolean;
}

/** 台子里面有这么宽时，奖章画多大。一格只能是整数个屏幕上的点，所以不跟着宽度一点点变。 */
function roomOf(wide: number, dot: number): Room {
  const rest = (cell: number, grand: number) => wide - ROW * SMALL * cell - LARGE * grand - GAP;
  for (let cell = cellOf(3, dot); cell >= 1.5 - 1e-6; cell -= dot) {
    if (rest(cell, cell) < 0) continue;
    let grand = cell;
    while (grand + dot <= 1.5 * cell && rest(cell, grand + dot) >= 0) grand += dot;
    return { cols: ROW, cell, grand, beside: true };
  }
  const cell = cellOf(2, dot);
  return { cols: Math.max(3, Math.min(ROW, Math.floor(wide / (SMALL * cell)))), cell, grand: cell, beside: false };
}

/** 先看刚拿到的里面最好的，没有就看最近拿到的，都没有就看第一枚。 */
function firstOf({ got }: MedalCase, fresh: readonly string[]): string {
  const news = fresh.flatMap((id) => findMedal(id) ?? []);
  if (news.length) return news.reduce((best, one) => (one.tier > best.tier ? one : best)).id;
  const had = MEDALS.filter((medal) => got[medal.id]);
  return had.length ? had.reduce((best, one) => (got[one.id] >= got[best.id] ? one : best)).id : MEDALS[0].id;
}

/** 没放东西的位子，板子从它下面过。 */
const Gaps = ({ count }: { count: number }) => Array.from({ length: count }, (_, i) => <li key={i} aria-hidden="true" />);

/** 右边：选中的那枚，放大了，拿到了的会跳起来转。 */
function Side({ medal, box, facts, still, merging, cell, again, zh }: { medal: Medal; box: MedalCase; facts: Facts; still: boolean; merging: boolean; cell: number; again?: () => void; zh: boolean }) {
  const when = box.got[medal.id];
  const { name, how, tier, secret } = tellingOf(medal, Boolean(when), zh);
  const have = haveOf(medal, facts);
  return (
    <aside className="xs-page-side xs-medal-side" aria-label={zh ? '选中的奖章' : 'Selected medal'}>
      {/* 上面空 9 格，跳起来才不会被切掉。 */}
      <div className="xs-medal-stage" style={{ paddingTop: 9 * cell }}>
        {/* 图的最下面，大奖章空 1 格，扭蛋空 3 格，往下挪 2 格就站得一样低。 */}
        <span className="xs-medal-show" style={{ height: LARGE * cell, '--foot': medal.tier === 4 ? undefined : `${-2 * cell}px` } as CSSProperties}>
          <LiveCoin key={medal.id} medal={medal} lit={Boolean(when)} still={still} merging={merging} cell={cell} />
        </span>
        <h2 className="xs-medal-name" style={{ color: when ? tierInk(medal.tier) : undefined }}>{name}</h2>
        {tier && <p>{tier}</p>}
      </div>
      <p className="xs-medal-how">{how}</p>
      {when ? (
        <p className="xs-medal-when">{zh ? `获得于 ${whenText(when, zh)}` : `Earned on ${whenText(when, zh)}`}</p>
      ) : !secret && medal.need > 1 && (
        <div className="xs-medal-way">
          <span aria-hidden="true">{Array.from({ length: medal.need }, (_, i) => <i key={i} data-on={i < have || undefined} />)}</span>
          <p>{zh ? `进度 ${have} / ${medal.need}` : `Progress ${have} / ${medal.need}`}</p>
        </div>
      )}
      {again && <button type="button" className="xs-btn xs-btn--outline" onClick={again}>{zh ? '再合成一次' : 'Replay the merge'}</button>}
    </aside>
  );
}

/** 启动栏小场景的奖章：一批一块台子，下面几层架子，最后站着这一批集齐以后合成的那枚。 */
export default function MedalsPage() {
  const { zh } = useLaunch();
  const box = useMedalCase();
  const [figures] = useDockFigures();
  const still = useMedia(CALM);
  // 这次打开时有哪些是新的。看着的时候记录会清掉，页面上的标记留到离开。
  const [fresh] = useState(() => medalCase().fresh);
  const [merging, setMerging] = useState(() => (still ? undefined : BOOKS.find((book) => fresh.includes(book.large.id))));
  const [opening] = useState(merging);
  // 合成时架子上的换成剪影，飞到一起以后就亮回来。
  const [met, setMet] = useState(false);
  const flying = met ? undefined : merging;
  const [on, setOn] = useState(() => merging?.large.id ?? firstOf(box, fresh));
  const main = useRef<HTMLDivElement>(null);
  const page = useRef<HTMLDivElement>(null);
  // 台子和右边的深色块里面各有多宽。
  const [[wide, stageWide], setWide] = useState([0, 0]);
  const coins = useRef<Coins>(new Map());
  const cells = useCells(MEDALS.map((medal) => medal.id), on);
  const facts = factsOf(box);
  const { all, had } = tallyOf(box);
  const picked = findMedal(on) ?? MEDALS[0];
  const dot = useDot();
  const { cols, cell, grand, beside } = roomOf(wide, dot);

  // 合成时量的是它们站着的位置，所以也都别动；还没有拿到奖章时不空跑帧循环。
  useTurns(coins, still || Boolean(merging) || had === 0);
  useEffect(() => { if (still && merging) setMerging(undefined); }, [still, merging]);
  // 一进来就记下看过了：停在这一页直接退出启动器时，离开的那一步是不会走的。
  useEffect(() => lookedAt(), []);
  useLayoutEffect(() => {
    const area = main.current;
    if (!area) return undefined;
    const inside = (one: Element | null | undefined) => {
      if (!one) return 0;
      const { paddingLeft, paddingRight } = getComputedStyle(one);
      return one.clientWidth - parseFloat(paddingLeft) - parseFloat(paddingRight);
    };
    const measure = () => {
      const next: [number, number] = [inside(area.querySelector('.xs-medal-case')), inside(page.current?.querySelector('.xs-medal-stage'))];
      setWide((was) => (was[0] === next[0] && was[1] === next[1] ? was : next));
    };
    measure();
    const watch = new ResizeObserver(measure);
    watch.observe(area);
    return () => watch.disconnect();
  }, []);
  // 上面的字折了几行、窗口多宽，都会把它们挪开，所以布局变化后对一遍。
  useLayoutEffect(() => { if (page.current) alignCoins(page.current, dot); }, [wide, stageWide, dot, zh, box, picked, merging]);
  useEffect(() => {
    // 只在打开时滚过去。要合成的由 MedalMerge 滚。
    if (fresh.length && !merging) cells.reveal(on);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const merge = (book: Book) => {
    setMerging(book);
    setMet(false);
  };
  const [show, setShow] = useState<{ medals: readonly Medal[]; large: Medal; shelf: HTMLElement; stage: HTMLElement }>();
  useLayoutEffect(() => {
    const stage = page.current?.querySelector<HTMLElement>('.xs-medal-stage');
    const shelf = merging && page.current?.querySelector<HTMLElement>(`[data-book="${merging.id}"]`);
    const { got } = medalCase();
    setShow(shelf && stage ? { medals: merging.medals.filter((medal) => got[medal.id]), large: merging.large, shelf, stage } : undefined);
  }, [merging]);

  const placeOf = (medal: Medal, book: Book) => {
    const got = Boolean(box.got[medal.id]);
    const { short, name } = tellingOf(medal, got, zh);
    const isLarge = medal === book.large;
    const have = haveOf(medal, facts);
    const isNew = fresh.includes(medal.id);
    const said = [
      name,
      got ? (zh ? '已获得' : 'earned') : zh ? '尚未获得' : 'not earned yet',
      isLarge && !got && `${have} / ${medal.need}`,
      isNew && (zh ? '新获得' : 'new'),
    ].filter(Boolean).join(zh ? '，' : ', ');
    return (
      <button type="button" className={`xs-medal${isLarge ? ' xs-medal--large' : ''}`} data-got={got || undefined} aria-pressed={medal === picked} aria-label={said} onClick={() => setOn(medal.id)} {...cells.cell(medal.id)}>
        <span className="xs-medal-spot">
          <span className="xs-medal-face" data-drop={(isNew && !still && opening !== book) || undefined}>
            <ShelfCoin medal={medal} lit={got && flying !== book} cell={isLarge ? grand : cell} coins={coins} />
          </span>
          <span className="xs-medal-label">
            {short}
            {isLarge && !got && <small>{` ${have} / ${medal.need}`}</small>}
          </span>
          {isNew && <span className="xs-medal-new">{zh ? '新获得' : 'New'}</span>}
        </span>
      </button>
    );
  };

  return (
    <div ref={page} className="xs-page xs-page--pick xs-medal-page">
      <div ref={main} className="xs-page-main">
        <header>
          <h1 className="xs-h-page">
            {zh ? <Halved head={`${all} 枚奖章，`} tail={had ? `你拿到了 ${had} 枚。` : '你还没有拿到。'} /> : had ? `You have earned ${had} of ${all} medals.` : `There are ${all} medals to earn.`}
          </h1>
          <p className="xs-scene-lead">
            {figures
              ? zh ? '看启动栏上的小场景就能获得。选择一枚，查看获得条件。' : 'You earn them by watching the launch bar scenes. Pick one to see how.'
              : zh ? '小场景现在是关闭的，无法获得新的奖章。过节时可以在设置的“反馈与关于”里打开。' : 'The scenes are turned off, so no new medals can be earned. During the holidays you can turn them on in Settings, under “Feedback and about”.'}
          </p>
        </header>
        <div {...cells.area} className="xs-medal-cases" data-beside={beside || undefined} style={{ '--cols': cols, '--cell': `${cell}px`, '--grand': `${grand}px`, '--gap': `${GAP}px` } as CSSProperties}>
          {BOOKS.map((book) => {
            const tally = tallyOf(box, book);
            return (
              <section key={book.id} className="xs-medal-case" data-book={book.id} aria-labelledby={`xs-medals-${book.id}`}>
                <h2 className="xs-h-section" id={`xs-medals-${book.id}`}>
                  {zh ? book.name.zh : book.name.en}
                  <span aria-hidden="true">{book.medals.map((medal) => <i key={medal.id} style={{ background: box.got[medal.id] && tierInk(medal.tier) }} />)}</span>
                  <small>{`${tally.had} / ${tally.all}`}</small>
                </h2>
                <ul className="xs-medal-shelf" style={{ '--rows': beside ? Math.ceil(book.medals.length / cols) : 1 } as CSSProperties}>
                  {book.medals.map((medal) => <li key={medal.id}>{placeOf(medal, book)}</li>)}
                  {/* 板子要铺满一整层。 */}
                  <Gaps count={(cols - ((book.medals.length + (beside ? 0 : 2)) % cols)) % cols} />
                  <li className="xs-medal-grand">{placeOf(book.large, book)}</li>
                </ul>
              </section>
            );
          })}
          <section className="xs-medal-case" aria-labelledby="xs-medals-next">
            <h2 className="xs-h-section" id="xs-medals-next">{zh ? '下一批' : 'Next set'}</h2>
            <ul className="xs-medal-shelf xs-medal-shelf--next" aria-hidden="true">
              {Array.from({ length: cols }, (_, i) => <li key={i}><span className="xs-medal-face"><ShelfCoin cell={cell} /></span></li>)}
            </ul>
            <p>{zh ? '敬请期待。有了新的小场景，这里会多出一批，已经获得的奖章不受影响。' : 'Coming later. New scenes will bring a new set here, and the medals you have stay yours.'}</p>
          </section>
        </div>
      </div>
      <Side
        medal={picked}
        box={box}
        facts={facts}
        still={still}
        merging={merging?.large === picked}
        cell={cellOf(stageWide / LARGE, dot)}
        again={!still && box.got[picked.id] ? BOOKS.filter((book) => book.large === picked).map((book) => () => merge(book))[0] : undefined}
        zh={zh}
      />
      {!still && merging && show && (
        <MedalMerge
          key={merging.id}
          {...show}
          onMeet={() => setMet(true)}
          onDone={() => setMerging(undefined)}
        />
      )}
    </div>
  );
}
