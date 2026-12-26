import { useEffect, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent, type MouseEvent } from 'react';
import { Link, useNavigate, useNavigation } from 'react-router-dom';
import { preloadPage } from '../../../app/preload';
import { Mark } from '../../launcher/Glyph';
import { setFlight, useFlying } from '../flight';
import { Pips } from '../home/board/Die';
import { kept } from '../home/kept';
import { useRing } from '../home/useRing';
import { ModFace } from '../mods/Face';
import { paintOf } from '../mods/types';
import type { WebMod } from '../mods/webMod';
import { useZh } from '../shell';
import { isPlain, oncePerPress } from '../twice';
import { isCalm } from '../useMedia';
import { useBackTo, useCame } from './came';
import { hop, lineOf } from './line';

/** 这么多格以内，不滑也看得见，或者换模组时会滑过去。再往外的刚打开时先空着。 */
const NEAR = 12;
const EASE = 'cubic-bezier(.2,0,0,1)';

/** 右端的骰子：掷出去的时候点数一直在变，停下来是五点。 */
function Dice({ rolling }: { rolling: boolean }) {
  const [n, setN] = useState(5);
  useEffect(() => {
    if (!rolling) return undefined;
    const timer = window.setInterval(() => setN((old) => ((old + Math.floor(Math.random() * 5)) % 6) + 1), 80);
    return () => {
      window.clearInterval(timer);
      setN(5);
    };
  }, [rolling]);
  return <Pips n={n} />;
}

/**
 * 介绍页最上面的一行：首页那一圈格子拉直了放在这里，正在看的这一格是粉的，在正中间。
 * 左端回首页，右端掷骰子换一个。换了模组整行滑过去，不重新画。
 */
export function Strip({ mod }: { mod: WebMod | null }) {
  const zh = useZh();
  const mods = useRing();
  const navigate = useNavigate();
  const going = useNavigation().location;
  const { came, stay, next } = useCame();
  const backTo = useBackTo();
  const lane = useRef<HTMLDivElement>(null);
  const rail = useRef<HTMLDivElement>(null);
  /** 点的是离中间第几格；换过去以后，整行从那里滑回中间。 */
  const picked = useRef(0);
  const before = useRef(mod?.id ?? '');
  /** 掷出去还没有停下来的那一次。 */
  const thrown = useRef<Animation | null>(null);
  const [rolling, setRolling] = useState(false);
  /**
   * 两边远处的格子也写上名字和图形了。七十多格一起写，要占打开这一页的一半时间，
   * 所以等这一页安顿下来再补；在那之前就滚这一行、掷骰子的，马上补。
   */
  const [full, setFull] = useState(false);
  useEffect(() => {
    const timer = window.setTimeout(() => {
      setFull(true);
      preloadPage('/dashboard');
    }, 1200);
    return () => window.clearTimeout(timer);
  }, []);
  /** 念给读屏软件听：骰子停在了哪个。 */
  const [told, setTold] = useState('');
  const flying = useFlying(mod?.to ?? '');

  const { on, left, right, side, roll } = useMemo(() => lineOf(mods, mod), [mods, mod]);
  const spots = useMemo(() => Array.from({ length: side * 2 + 1 }, (_, i) => i - side), [side]);
  /** 圈上一共几格。 */
  const round = left + right + 1;

  const cell = (k: number) => rail.current?.children[k + side] as HTMLElement | undefined;
  /** 滚到哪里，正在看的这一格就在正中间。 */
  const middle = () => {
    const [box, here] = [lane.current, cell(0)];
    return box && here ? here.offsetLeft + (here.offsetWidth - box.clientWidth) / 2 : 0;
  };
  const pitch = () => {
    const [a, b] = [cell(0), cell(1)];
    return a && b ? b.offsetLeft - a.offsetLeft : 0;
  };

  /** 掷出去的这一次不算了，整行回到原处。 */
  const drop = () => {
    thrown.current?.cancel();
    thrown.current = null;
    setRolling(false);
  };
  // 骰子还没停，人又去了别处，只是那一页的代码还没有取到：去人要去的地方。
  useEffect(() => {
    if (going) drop();
  }, [going]);

  // 换了模组：新的那一格摆在中间，看上去是从刚才的位置滑过来的。
  const id = mod?.id ?? '';
  useLayoutEffect(() => {
    const box = lane.current;
    if (!box) return;
    const slid = box.scrollLeft - middle();
    box.scrollLeft = middle();
    const last = before.current;
    before.current = id;
    const landed = thrown.current;
    drop();
    const k = picked.current || hop(mods, last, id); // 不是在这一行上点的（比如点了页尾的）：从近的那一边滑过来
    picked.current = 0;
    if (!last || last === id) return;
    if (box.contains(document.activeElement)) cell(0)?.focus({ preventScroll: true });
    if (landed) setTold(mod?.name ?? '');
    if (isCalm()) return;
    if (landed) {
      cell(0)?.animate([{ transform: 'translateY(-16px)' }, {}], { duration: 180, easing: EASE });
      return;
    }
    const far = k && k * pitch() - slid;
    if (far) rail.current?.animate([{ transform: `translateX(${far}px)` }, {}], { duration: Math.min(420, 200 + Math.abs(far) * 0.2), easing: EASE });
    // 只在换了模组时滑；清单后来才读到、重新排过，不算换。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [id]);

  // 头一次摆出来、清单读到了、窗口变宽变窄：让正在看的这一格回到正中间。
  // 手机上地址栏一收一放也会报“窗口变了”，宽度没变就不动，不然刚划过去的又弹回来。
  useLayoutEffect(() => {
    let width = -1;
    const center = () => {
      const box = lane.current;
      if (!box || box.clientWidth === width) return;
      width = box.clientWidth;
      box.scrollLeft = middle();
    };
    center();
    window.addEventListener('resize', center);
    return () => window.removeEventListener('resize', center);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [round]);
  useEffect(() => () => thrown.current?.cancel(), []);

  const goHome = (event: MouseEvent) => {
    if (!isPlain(event)) return;
    drop();
    // 从哪儿点开的，回去就在哪儿标出刚看过的这一个：棋盘上粉块站在那一格，清单里焦点在那一行。
    if (mod) {
      kept.id = mod.id;
      if (came.from === 'list') kept.row = { key: '', id: mod.id };
      setFlight(mod.to, came.from ?? 'board');
    }
    if (came.home === undefined) return;
    event.preventDefault();
    backTo(came.home, '/dashboard');
  };

  const throwDie = () => {
    if (thrown.current) return;
    const k = roll(Math.random());
    const target = on(k);
    const box = lane.current;
    if (!target || !box || target.id === mod?.id) return;
    const from = window.location.href;
    const go = () => {
      // 停下来之前，人已经去了别处，只是这一页还没来得及换掉：不把人带走。
      if (window.location.href === from) navigate(target.to, { state: next });
      else drop();
    };
    setTold('');
    if (isCalm() || !rail.current) {
      setTold(target.name);
      go();
      return;
    }
    setRolling(true);
    const run = rail.current.animate([{}, { transform: `translateX(${box.scrollLeft - middle() - k * pitch()}px)` }], { duration: 640 + Math.abs(k) * 14, easing: 'cubic-bezier(.3,.3,.1,1)', fill: 'forwards' });
    thrown.current = run;
    run.finished.then(go, () => {});
  };

  const onScroll = () => {
    if (!full && lane.current && Math.abs(lane.current.scrollLeft - middle()) > pitch()) setFull(true);
  };

  /** 左右键一格一格走，回车看它。 */
  const onKeyDown = (event: KeyboardEvent) => {
    if (event.key === 'Enter') oncePerPress(event);
    const by = event.key === 'ArrowLeft' ? -1 : event.key === 'ArrowRight' ? 1 : 0;
    if (!by || !(event.target instanceof HTMLElement)) return;
    const k = Number(event.target.dataset.k) + by;
    if (!(k >= -left && k <= right)) return;
    event.preventDefault();
    cell(k)?.focus();
  };

  return (
    <nav className="xsw-wrap xsd-strip" aria-label={zh ? '其他模组' : 'Other mods'} data-rolling={rolling || undefined}>
      <Link className="xsd-end" to="/dashboard" viewTransition aria-label={zh ? '回到首页' : 'Back to the home page'} title={zh ? '回到首页' : 'Back to the home page'} onKeyDown={oncePerPress} onClick={goHome}><Mark name="back" /><span className="nm">{zh ? '首页' : 'Home'}</span></Link>
      <div ref={lane} className="xsd-lane" onKeyDown={onKeyDown} onScroll={onScroll}>
        <div ref={rail} className="xsd-rail">
          {spots.map((k) => {
            const one = on(k);
            if (!one) return <span key={k} className="xsd-cell" />;
            return (
              <Link
                key={k}
                className="xsd-cell"
                data-k={k}
                data-type={paintOf(one.kind)}
                to={one.to}
                state={k ? next : stay}
                replace={!k}
                tabIndex={k ? -1 : 0}
                draggable={false}
                aria-hidden={k < -left || k > right || undefined}
                aria-current={k ? undefined : 'page'}
                aria-label={one.name}
                style={k ? undefined : { viewTransitionName: flying ? 'xsw-piece' : undefined }}
                onClick={(event) => {
                  if (!isPlain(event)) return;
                  drop();
                  picked.current = k;
                }}
              >
                {(full || rolling || Math.abs(k) <= NEAR) && <><ModFace mod={one} /><span className="nm">{one.tile.map((line) => <b key={line}>{line}</b>)}</span></>}
              </Link>
            );
          })}
        </div>
      </div>
      <button type="button" className="xsd-end xsd-dice" disabled={round < 2} aria-label={zh ? '掷骰子，随机看一个模组' : 'Roll the die to see a random mod'} title={zh ? '掷骰子，随机看一个' : 'See a random mod'} onKeyDown={oncePerPress} onClick={throwDie}><Dice rolling={rolling} /></button>
      <span className="xs-sr" role="status">{told}</span>
    </nav>
  );
}
