import { useId, useLayoutEffect, useRef, useState, type KeyboardEvent, type ReactNode, type RefObject } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { Mark } from '../../../launcher/Glyph';
import { useFlying } from '../../flight';
import { installableOf, onPhone } from '../../install';
import { InstallButton } from '../../InstallButton';
import { ModArt } from '../../mods/Face';
import { EVERYTHING, formatName, type Counts, type ModFilters } from '../../mods/filters';
import { channelName } from '../../mods/platforms';
import { paintOf, TYPES, typeOf, type TypeId } from '../../mods/types';
import type { WebMod } from '../../mods/webMod';
import { LEAD, sentence, widthOf } from '../../mods/words';
import { Once } from '../../Once';
import { Lens, Shape, SHAPES } from '../../shapes';
import { useShell, useZh } from '../../shell';
import { FINGER, isCalm, useMedia } from '../../useMedia';
import { leaveFor, lookAt } from '../kept';
import { CORNERS, type Corner } from './corners';
import type { Desk, DeskStore } from './desk';
import { Pips } from './Die';
import type { BoardPlan, StagePlan } from './plan';
import { emptyTitle, type Status } from './status';
import { useDesk } from './useDesk';

/** 正在找什么，和找到了哪些。棋盘和下面的清单用同一份。 */
export interface Asked {
  filters: ModFilters;
  change: (next: Partial<ModFilters>) => void;
  /** 对得上的是圈上的第几个，最对得上的在前。什么条件都没有时是 null。 */
  hits: readonly number[] | null;
  /** 四类各有几个、不分类一共几个，平台和标签的条件算在里面。 */
  counts: Counts;
  /** 同上，再加上搜索词：清单上的类别按钮写的是这一份。 */
  found: Counts;
  /** 按现在的条件搜不到时，在全部模组里能搜到几个。 */
  wider: number;
}

const EASE = 'cubic-bezier(.2,0,0,1)';

/** 一句话按标点切成几段，每段不从中间断开：窄的屏幕上不会把一个词拆在两行。 */
const clauses = (text: string) => (text.match(/[^，；。：、]+[，；。：、]*/gu) ?? [text]).map((part, i) => <span key={i} className="cl">{part}</span>);

const shorter = (text: string) => {
  const chars = Array.from(text);
  return chars.length > 8 ? `${chars.slice(0, 7).join('')}…` : text;
};

/**
 * 大字有多宽，以字号为 1。英文的 m、w 特别宽，照平均数估会伸到骰子底下。
 * 格子里换行用的是 words.ts 的 widthOf，那边不用这么准。
 */
const broad = (text: string) => Array.from(text).reduce((sum, char) => sum + (/[mMW]/u.test(char) ? 1 : char === 'w' ? 0.9 : widthOf(char) < 1 ? 0.58 : 1), 0);

/** 字号四个像素一档：每多用一种字号，浏览器都要把宋体重新准备一遍，指过一格就顿一下。 */
const even = (size: number) => Math.floor(size / 4) * 4;

/**
 * 大字：“吉星派对里，”和它的后半句。一行放不下就收小一点；英文长，要收得太小时改排两行。
 * alone：只有后半句，读起来不接在引子后面的。
 */
function Says({ text, alone, at }: { text: string; alone: boolean; at: StagePlan }) {
  const zh = useZh();
  const line = useRef<HTMLSpanElement>(null);
  const shown = useRef('');
  useLayoutEffect(() => {
    const was = shown.current;
    shown.current = text;
    if (was && was !== text && !isCalm()) line.current?.animate([{ opacity: 0, transform: 'translateY(.16em)' }, {}], { duration: 130, easing: EASE });
  }, [text]);
  const wide = broad(text) + 0.05;
  const one = at.left / wide >= at.h ? at.h : even(at.left / wide);
  const two = !zh && one < at.h * 0.7;
  const size = two ? even(Math.min(at.h * 0.62, at.left / (wide / 2 + 2))) : one;
  // 右引号后面跟着句号时，两个标点各占一整格，中间会空出一块。
  const [head, tail] = text.endsWith('”。') ? [text.slice(0, -2), <><i>”</i>。</>] : [text, null];
  return (
    <h1 className="xsb-h1 xs-serif" data-en={!zh || undefined}>
      {!alone && <span className="xsb-lead-in">{zh ? LEAD.zh : `${LEAD.en} `}</span>}
      <span ref={line} className="xsb-answer" data-two={two || undefined} style={size < at.h ? { fontSize: size } : undefined}>{head}{tail}</span>
    </h1>
  );
}

/** 四个类别。再按一下就不只看这一类了。清单还没读到时，个数的位置先空着，读到了旁边几个才不会挪。 */
function Kinds({ asked, numbers, ready }: { asked: Asked; numbers: boolean; ready: boolean }) {
  const zh = useZh();
  const { filters, change, counts } = asked;
  const overlap = ready && TYPES.reduce((acc, type) => acc + counts[type.id], 0) > counts.all;
  const overlapHint = overlap
    ? (zh ? '部分模组同时属于多个分类，按分类查看时会分别计入' : 'Some mods belong to multiple categories and are counted in each')
    : undefined;
  return (
    <div className="xsb-kinds" role="group" aria-label={zh ? '按类别看' : 'Browse by type'}>
      {TYPES.map((type) => {
        const on = filters.category === type.category;
        return (
          <Once key={type.id} data-type={type.id} aria-pressed={on} title={overlapHint} onPick={() => change({ q: '', category: on ? '' : type.category })}>
            {zh ? type.zh : type.en}{numbers && <b data-wait={!ready || undefined}>{ready ? counts[type.id] : '00'}</b>}
          </Once>
        );
      })}
    </div>
  );
}

interface Token {
  /** 去掉这一块，就是把这几项清空。 */
  off: Partial<ModFilters>;
  text: string;
  paint?: TypeId;
}

/**
 * 正在只看哪些：类别，还有从清单或旧链接带来的平台、标签、格式。各是一小块，能单独去掉；
 * 多于 most 块就合成一块一起去掉，不然打字的地方就没有了。
 */
function tokensOf({ category, channel, tag, format }: ModFilters, zh: boolean, most: number): Token[] {
  const type = typeOf(category);
  const each: Token[] = [
    { off: { category: '' }, text: type ? (zh ? type.zh : type.en) : '', paint: type?.id },
    { off: { channel: '' }, text: channel && channelName(channel, zh) },
    { off: { tag: '' }, text: tag },
    { off: { format: '' }, text: format && formatName(format, zh) },
  ];
  const tokens = each.filter((token) => token.text);
  if (tokens.length <= most) return tokens;
  return [{ off: Object.assign({}, ...tokens.map((token) => token.off)), text: tokens.map((token) => token.text).join(zh ? '、' : ', ') }];
}

interface SearchProps {
  asked: Asked;
  small: boolean;
  /** 搜索框窄：条件合成一块，不放清空按钮。 */
  tight: boolean;
  /** 正说着的那个模组，回车就去看它。 */
  mod: WebMod | undefined;
  desk: RefObject<Desk | null>;
  input: RefObject<HTMLInputElement | null>;
  board: RefObject<HTMLElement | null>;
}

function Search({ asked, small, tight, mod, desk, input, board }: SearchProps) {
  const zh = useZh();
  const id = useId();
  const navigate = useNavigate();
  const { filters, change, hits } = asked;
  const tokens = tokensOf(filters, zh, tight ? 1 : 3);
  // 框里的字先自己留着：输入法还在拼的时候，框里已经有字，但还不算要搜的。
  const [text, setText] = useState(filters.q);
  const [was, setWas] = useState(filters.q);
  if (was !== filters.q) {
    setWas(filters.q);
    if (text.trim() !== filters.q) setText(filters.q);
  }
  const ask = (value: string) => {
    if (value.trim() !== filters.q) change({ q: value.trim() });
  };
  const back = () => {
    if (!desk.current?.byTouch) input.current?.focus();
  };
  const onKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    // 输入法选字用的回车、上下键，不是给我们的。
    if (event.nativeEvent.isComposing || event.keyCode === 229) return;
    const box = event.currentTarget;
    if (event.key === 'Escape') {
      event.preventDefault();
      // 按一次退一步：先清掉打的字，再把只看的条件去掉，最后离开搜索框。
      if (box.value) {
        setText('');
        change({ q: '' });
      } else if (hits) change(EVERYTHING);
      else box.blur();
    } else if (event.key === 'Backspace' && !event.repeat && !box.value && tokens.length) {
      change(tokens[tokens.length - 1].off);
    } else if (hits?.length && (event.key === 'ArrowDown' || event.key === 'ArrowUp')) {
      event.preventDefault();
      void desk.current?.step(event.key === 'ArrowDown' ? 1 : -1);
    } else if (event.key === 'Enter' && small && desk.current?.byTouch) {
      // 手机上收起键盘，把棋盘露出来。电脑把网页放得很大时也是这个摆法，那时回车照样进介绍页。
      box.blur();
      board.current?.scrollIntoView({ block: 'start', behavior: isCalm() ? 'auto' : 'smooth' });
    } else if (event.key === 'Enter' && hits?.length && mod) {
      const { to, state, viewTransition } = lookAt(mod, 'board');
      leaveFor(mod, 'board');
      navigate(to, { state, viewTransition });
    }
  };
  const type = typeOf(filters.category);
  return (
    // 写明是哪个输入框的：不写就算第一个能点的，点一下放大镜，会变成点了条件上的“×”。
    <label className="xsb-search" htmlFor={id}>
      <Lens />
      {tokens.map(({ off, text, paint }) => (
        <span key={Object.keys(off).join()} className="xsb-token" data-type={paint}>
          <b>{text}</b>
          <button type="button" aria-label={zh ? `不再只看${text}` : `Stop showing only ${text}`} onClick={() => { change(off); back(); }}><Mark name="close" /></button>
        </span>
      ))}
      <input
        ref={input}
        id={id}
        type="text"
        value={text}
        autoComplete="off"
        spellCheck={false}
        enterKeyHint="search"
        aria-label={zh ? '搜索模组' : 'Search mods'}
        placeholder={type && !tight ? (zh ? `在${type.zh}里搜索` : `Search ${type.en.toLowerCase()}`) : small || tokens.length || (tight && !zh) ? (zh ? '搜索模组' : 'Search mods') : zh ? '搜索模组、作者或角色名' : 'Search by mod, author or character'}
        onChange={(event) => {
          setText(event.target.value);
          if (!(event.nativeEvent as InputEvent).isComposing) ask(event.target.value);
        }}
        onCompositionEnd={(event) => ask(event.currentTarget.value)}
        onKeyDown={onKeyDown}
      />
      {text && !(tight && tokens.length > 0) && <button type="button" className="xsb-wipe" aria-label={zh ? '清空搜索' : 'Clear the search'} onClick={() => { setText(''); change({ q: '' }); back(); }}><Mark name="close" /></button>}
    </label>
  );
}

/** 右边那一块是同一颗骰子：平时点数朝上，选中一格时翻过来，这一面是它的图。 */
function Seat({ store, die, mod, corner, still, ready, off, onGrip, onRoll }: {
  store: DeskStore;
  die: RefObject<HTMLButtonElement | null>;
  mod: WebMod | undefined;
  corner: Corner | undefined;
  /** 骰子正在掷，不演翻面。 */
  still: boolean;
  ready: boolean;
  /** 清单没读到，掷了也没有东西可转。 */
  off: boolean;
  onGrip: (event: PointerEvent) => void;
  onRoll: () => void;
}) {
  const zh = useZh();
  const { openDownload } = useShell();
  const pips = useDesk(store, 'pips');
  const held = useDesk(store, 'shaking') === 'die';
  const picture = useRef<HTMLAnchorElement>(null);
  const flying = useFlying(mod?.to ?? '', 'board');
  const face = mod?.id ?? corner?.act[1] ?? '';
  const shown = useRef<string | null>(null);
  useLayoutEffect(() => {
    const was = shown.current;
    shown.current = face;
    if (was === null || was === face || still || isCalm()) return;
    const turn = `perspective(1100px) rotateY(${face ? -58 : 58}deg) scale(.96)`;
    (face ? picture : die).current?.animate([{ transform: turn }, {}], { duration: was && face ? 150 : 190, easing: EASE });
  });
  const shared = { ref: picture, tabIndex: -1, 'aria-hidden': true, draggable: false, className: 'xsb-pic' } as const;
  return (
    <div className="xsb-seat" data-face={face ? 'pic' : 'die'}>
      <button
        ref={die}
        type="button"
        className="xsb-die"
        data-held={held || undefined}
        data-off={off || undefined}
        disabled={!ready}
        aria-label={zh ? '掷骰子，随机转到一个模组' : 'Roll the die to land on a random mod'}
        onPointerDown={(event) => onGrip(event.nativeEvent)}
        // 用键盘按的（鼠标和手指在松手时已经掷出去了）
        onClick={(event) => { if (event.detail === 0) onRoll(); }}
      >
        <Pips n={pips} />
      </button>
      {mod && (
        <Link {...shared} {...lookAt(mod, 'board')} data-type={mod.cover ? paintOf(mod.kind) : undefined} style={{ viewTransitionName: flying ? 'xsw-card' : undefined }}>
          <ModArt mod={mod} />
        </Link>
      )}
      {corner && (
        <Link
          {...shared}
          to={corner.to ?? '?download=1'}
          onClick={(event) => {
            if (corner.to) return;
            event.preventDefault();
            openDownload();
          }}
        >
          <Shape paths={corner.glyph} />
        </Link>
      )}
    </div>
  );
}

export interface StageProps {
  mods: readonly WebMod[];
  status: Status;
  reload: () => void;
  asked: Asked;
  plan: BoardPlan;
  at: StagePlan;
  store: DeskStore;
  desk: RefObject<Desk | null>;
  die: RefObject<HTMLButtonElement | null>;
  input: RefObject<HTMLInputElement | null>;
  board: RefObject<HTMLElement | null>;
}

/** 棋盘中间：左边说话、找东西，右边一颗骰子。外圈停在哪一格，这里就说哪一格。 */
export function Stage({ mods, status, reload, asked, plan, at, store, desk, die, input, board }: StageProps) {
  const zh = useZh();
  const { openDownload } = useShell();
  const finger = useMedia(FINGER);
  const hot = useDesk(store, 'hot');
  const rolling = useDesk(store, 'rolling');
  const shaking = useDesk(store, 'shaking');
  const rolled = useDesk(store, 'rolled');
  const stopped = useDesk(store, 'stopped');
  const laid = useDesk(store, 'laid');
  const again = useRef<HTMLButtonElement>(null);

  const { small } = plan;
  const { filters, change, hits, wider } = asked;
  const ready = status === 'ready';
  const mod = !rolling && hot !== null && hot >= 0 ? mods[hot] : undefined;
  const corner = !rolling && hot !== null && hot < 0 ? CORNERS[~hot] : undefined;
  const type = typeOf(filters.category);
  const nothing = ready && hits?.length === 0;

  const onGrip = (event: PointerEvent, on: 'die' | 'button') => desk.current?.grip(event, on);
  const onRoll = () => void desk.current?.roll();
  const showAll = () => {
    change(EVERYTHING);
    if (!desk.current?.byTouch) input.current?.focus();
  };

  // 按了“重新载入”：按钮留在原处写着正在载入，有了结果再换掉，焦点不会半路落空。
  const [tried, setTried] = useState(false);
  const retrying = tried && status === 'loading';
  useLayoutEffect(() => {
    if (status === 'loading') return;
    if (tried && ready && document.activeElement === document.body) die.current?.focus({ preventScroll: true });
    setTried(false);
  }, [status]);

  /* ---------- 大字和下面的说明 ---------- */
  let says = zh ? '你想要什么？' : 'what are you after?';
  let note: ReactNode = null;
  if (rolling) says = zh ? '会转到什么？' : 'where will it stop?';
  else if (mod) {
    says = sentence(mod.say, zh);
    note = (
      <>
        <p className="xsb-name xs-serif">
          <span>{mod.official ? mod.name : mod.title}</span>
          <small><span>{mod.official ? (zh ? '星枢官方' : 'XingShu') : mod.author}</span><span className="num">{zh ? `${mod.downloads.toLocaleString()} 次下载` : `${mod.downloads.toLocaleString()} downloads`}</span></small>
        </p>
        <p className="xsb-lead one">{sentence(mod.brief, zh)}</p>
      </>
    );
  } else if (corner) {
    says = corner.say[zh ? 0 : 1];
    note = corner.lead[zh ? 0 : 1];
  } else if (status === 'loading') note = zh ? '正在读取模组清单。' : 'Loading the mods.';
  else if (status === 'failed') note = zh ? '模组清单没有读到，可能是网络中断。请检查网络后重新载入。' : 'The list of mods did not load. Check your connection, then reload.';
  else if (status === 'empty') {
    says = emptyTitle(zh);
    note = zh ? '新模组上架后会出现在这里。' : 'New mods will appear here when published.';
  } else if (nothing) {
    says = filters.q ? (zh ? `没有找到“${shorter(filters.q)}”。` : `Nothing for “${shorter(filters.q)}”.`) : zh ? '没有符合条件的。' : 'nothing matches.';
    if (wider) note = zh ? `${type ? `${type.zh}里` : '当前条件下'}没有相关的，全部模组里有 ${wider} 个。` : `Nothing here, but ${wider} of all mods match.`;
    else if (filters.q) note = zh ? '目前没有相关的模组。可以试试“怪物”“手牌”“截图”，或者按下面的类别看。' : 'No mod matches yet. Try “monster”, “hand” or “screenshot”, or browse by type below.';
    else note = zh ? '可以换一个类别或平台，也可以查看全部模组。' : 'Try another type or platform, or look at every mod.';
  } else if (hits) {
    if (type) says = zh ? type.sayZh : type.sayEn;
    const where = laid
      ? small ? (zh ? '点一格看看。' : 'Tap one to see it.') : finger ? (zh ? '都摆在这一圈上，点一格看看。' : 'Tap one to see it.') : zh ? '都摆在这一圈上。指到哪格，就看哪格。' : 'Point at one to see it.'
      : small ? (zh ? '左右滑，可以看到其余的。' : 'Swipe to see the rest.') : zh ? '这一圈摆不下，其余的会接着转出来。' : 'The ones that do not fit come around.';
    note = zh ? `一共 ${hits.length} 个${type ? type.zh : '符合条件的'}模组，${where}` : `${hits.length} ${hits.length === 1 ? 'mod' : 'mods'}. ${where}`;
  } else if (small) note = zh ? '星枢是玩家自己做的模组平台。点一格看看，左右滑，或者掷一次骰子。' : 'A mod platform made by players. Tap a square, or roll the die.';
  else {
    // 说明只有两行：照一行放得下几个字，决定说到哪里。用手指的那一句短一点。
    const chars = at.narrow ? 0 : at.left / (17 * at.k);
    const roomy = chars >= (zh ? 34.5 : 45.5) - (finger ? 4 : 0);
    note = zh
      ? `星枢是玩家自己做的模组平台${roomy ? '，每一格是一个模组。' : '。'}${finger ? '点一格看看' : '指到哪格，外圈就停在哪格'}，也可以按住拖动${roomy ? '；喜欢的，在启动器里点一下即可安装。' : '。'}`
      : `XingShu is a mod platform made by players${chars >= 33 ? ', and every square is a mod' : ''}. ${finger ? 'Tap a square to see it' : 'Point at a square and the ring stops there'}, or drag it around.${roomy ? ' Like one? Install it from the launcher in one click.' : ''}`;
  }

  /* ---------- 说明下面的一行：能做什么 ---------- */
  let act: ReactNode = null;
  if (mod) {
    const install = onPhone() ? null : installableOf(mod.item, mod.name);
    act = (
      <>
        {install && <InstallButton key={mod.id} mod={install} short={small || at.narrow} />}
        <Link {...lookAt(mod, 'board')} className={`xs-btn ${install ? 'xs-btn--outline' : 'xs-btn--primary'}`}>{zh ? '查看介绍' : 'Read more'}</Link>
      </>
    );
  } else if (corner) {
    const label = corner.act[zh ? 0 : 1];
    act = corner.to ? <Link className="xs-btn xs-btn--primary" to={corner.to}>{label}</Link> : <button type="button" className="xs-btn xs-btn--primary" onClick={openDownload}>{label}</button>;
  } else if (status === 'failed' || status === 'empty' || retrying) {
    const again = () => {
      if (retrying) return;
      setTried(true);
      reload();
    };
    act = <button type="button" className="xs-btn xs-btn--primary" aria-busy={retrying || undefined} onClick={again}>{retrying ? (zh ? '正在载入…' : 'Loading…') : zh ? '重新载入' : 'Reload'}</button>;
  }
  else if (nothing && wider) act = <button type="button" className="xs-btn xs-btn--primary" onClick={() => { showAll(); change({ q: filters.q }); }}>{zh ? '在全部模组里找' : 'Search every mod'}</button>;
  else if (nothing && !filters.q) act = <button type="button" className="xs-btn xs-btn--primary" onClick={showAll}>{zh ? '查看全部模组' : 'See every mod'}</button>;
  const kinds = !rolling && !act;
  const doing = act ? 'acts' : kinds && !small ? 'kinds' : 'none';

  /* ---------- 骰子下面的一行 ---------- */
  // 按着骰子、正在掷的时候保持原样：手指底下的按钮不能换掉。
  const busy = rolling || shaking !== null;
  const n = hits && hot !== null && hot >= 0 ? hits.indexOf(hot) : -1;
  const now = n >= 0 && hits!.length > 1 ? 'step' : hot !== null ? 'roll' : 'hint';
  const [last, setLast] = useState<'step' | 'roll' | 'hint'>(now);
  if (!busy && last !== now) setLast(now);
  const row = !busy ? now : last === 'step' ? 'hint' : last;
  // 手机上它和类别排在一行：清单还没读到时先占着地方，不然读到了那几个要让一让。
  const play = (ready || (small && status === 'loading')) && !laid && !(small && hits) && !(small && row === 'step') && (
    <button type="button" className="xs-btn xsb-play" disabled={!ready} aria-label={stopped ? (zh ? '让外圈接着转' : 'Let the ring turn') : zh ? '停住外圈' : 'Stop the ring'} title={stopped ? (zh ? '让外圈接着转' : 'Let the ring turn') : zh ? '停住外圈' : 'Stop the ring'} onClick={() => desk.current?.toggle()}>
      <Shape paths={stopped ? SHAPES.play : SHAPES.pause} />
    </button>
  );
  const step = (by: 1 | -1) => (
    <button type="button" className="xs-btn xs-btn--outline xsb-step" aria-label={by < 0 ? (zh ? '上一个' : 'Previous') : zh ? '下一个' : 'Next'} onClick={() => void desk.current?.step(by)}>
      <Mark name={by < 0 ? 'back' : 'arrow'} />
    </button>
  );
  const picked = Boolean(mod || corner) || (small && shaking !== null && row === 'roll');

  // 用键盘掷的：骰子翻到有图的一面就按不到了，焦点移到“再掷一次”上。
  useLayoutEffect(() => {
    if ((mod || corner) && document.activeElement === die.current) again.current?.focus({ preventScroll: true });
  }, [mod, corner, die]);

  return (
    <div className="xsb-stage" data-do={doing} data-picked={picked || undefined}>
      <div className="xsb-say">
        <Says text={says} alone={nothing && Boolean(filters.q)} at={at} />
        <div className="xsb-note">{typeof note === 'string' ? <p className="xsb-lead">{zh ? clauses(note) : note}</p> : note}</div>
      </div>
      <div className="xsb-do">{act || (kinds && !small && <Kinds asked={asked} numbers={!at.narrow} ready={ready} />)}</div>
      <Search asked={asked} small={small} tight={small || at.narrow} mod={mod} desk={desk} input={input} board={board} />
      <Seat
        store={store}
        die={die}
        mod={mod}
        corner={corner}
        still={rolling}
        ready={ready}
        off={status === 'failed' || status === 'empty'}
        onGrip={(event) => onGrip(event, 'die')}
        onRoll={onRoll}
      />
      {(!small || !act || picked) && (
        <div className="xsb-slot" data-tight={(row === 'step' && play && !small) || undefined}>
          {row === 'step' ? (
            <>
              {step(-1)}
              <span className="xsb-count"><span className="xs-sr">{zh ? `第 ${n + 1} 个，共 ${hits!.length} 个` : `${n + 1} of ${hits!.length}`}</span><span aria-hidden="true">{n + 1} / {hits!.length}</span></span>
              {step(1)}
            </>
          ) : row === 'roll' ? (
            <button ref={again} type="button" className="xs-btn xsb-roll" onPointerDown={(event) => onGrip(event.nativeEvent, 'button')} onClick={(event) => { if (event.detail === 0) onRoll(); }}>
              <SmallDie store={store} />
              <span>{rolled ? (zh ? '再掷一次' : 'Roll again') : zh ? '掷一次骰子' : 'Roll the die'}</span>
            </button>
          ) : small ? (
            <Kinds asked={asked} numbers={false} ready={ready} />
          ) : (
            ready && (
              <p className="xsb-hint">
                {at.narrow && at.big < 165
                  ? zh ? '按住骰子摇一摇。' : 'Hold it, then let go.'
                  : zh ? '还没想好？按住骰子摇一摇，松手就转。' : 'Not sure? Hold the die to shake it, then let go.'}
              </p>
            )
          )}
          {play}
        </div>
      )}
    </div>
  );
}

/** 按钮上的小骰子。按着这个按钮摇的时候，它跟着换点数。 */
function SmallDie({ store }: { store: DeskStore }) {
  const held = useDesk(store, 'shaking') === 'button';
  const pips = useDesk(store, 'pips');
  return <span className="xsb-die" data-held={held || undefined} aria-hidden="true"><Pips n={held ? pips : 5} /></span>;
}
