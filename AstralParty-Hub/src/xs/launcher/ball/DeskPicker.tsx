import { useEffect, useLayoutEffect, useMemo, useRef, useState, type CSSProperties, type KeyboardEvent } from 'react';
import { drawStill, FIGURES, figureOf, LOOKS, type BallFigure, type LookId } from './paint';
import { PICKER_HEIGHT, PICKER_WIDTH, pickerScale } from './sizes';
import { deskBall, type DeskBallState } from './useDeskBall';
import { useLiveBall } from './useLiveBall';

const ACROSS = 10;
/** 大图和右边小图里的球各多大。 */
const SEEN = 192;
const SMALL = 64;
const FIGURE_SIDE = 16;

const partOf = (size: number) => Math.max(1, Math.round((size * (window.devicePixelRatio || 1)) / 21));

/** 一个小人，16 格见方。画布就是一格一个点，放大交给样式。 */
function FigureArt({ figure, size }: { figure: BallFigure; size: number }) {
  const canvas = useRef<HTMLCanvasElement>(null);
  useLayoutEffect(() => {
    const ctx = canvas.current?.getContext('2d');
    if (!ctx) return;
    const data = new ImageData(FIGURE_SIDE, FIGURE_SIDE);
    figure.ink.forEach((colour, i) => {
      if (colour >= 0) data.data.set([colour >> 16, (colour >> 8) & 255, colour & 255, 255], i * 4);
    });
    ctx.putImageData(data, 0, 0);
  }, [figure]);
  return <canvas ref={canvas} className="xs-pick-figure" width={FIGURE_SIDE} height={FIGURE_SIDE} style={{ width: size, height: size }} aria-hidden="true" />;
}

function StillBall({ look, figure }: { look: LookId; figure: BallFigure }) {
  const canvas = useRef<HTMLCanvasElement>(null);
  useLayoutEffect(() => {
    if (canvas.current) drawStill(canvas.current, look, figure, partOf(SMALL));
  }, [look, figure]);
  return <canvas ref={canvas} aria-hidden="true" />;
}

/** 会动的球：换样式、换小人时和桌面上那个一起变。 */
function MovingBall({ look, figure, size, open = false, speed = '' }: { look: LookId; figure: BallFigure; size: number; open?: boolean; speed?: string }) {
  const host = useRef<HTMLDivElement>(null);
  const part = partOf(size);
  const wake = useLiveBall(host, true, () => ({
    want: { look, figure, open, press: false, drag: false, vx: 0, hover: false, speed, mirror: false },
    part,
    x: 0,
    y: 0,
  }));
  useEffect(wake, [wake, look, figure, open, speed, part]);
  const side = (part * 21) / (window.devicePixelRatio || 1);
  return <div ref={host} className="xs-pick-ball" style={{ width: side, height: side }} aria-hidden="true" />;
}

/** 有的名字比格子宽，留下能分得清的那一段。 */
function shorter(name: string): string {
  if (name.length <= 7) return name;
  const cut = Math.max(name.lastIndexOf('—'), name.lastIndexOf('-'));
  if (cut >= 0 && cut < name.length - 1) return name.slice(cut + 1);
  const open = name.search(/[（(·]/);
  return open > 0 ? name.slice(0, open) : name;
}

const bare = (text: string) => text.trim().toLowerCase().replace(/\s+/g, '');

/** 换小人和样式，点了马上变，不用保存。和游戏里的是同一个窗口的样子，两边选的是同一个。 */
export function DeskPicker({ state, zh, onClose }: { state: DeskBallState; zh: boolean; onClose: () => void }) {
  const { figure: picked, usual, cells } = state;
  const [monsters, setMonsters] = useState(() => FIGURES.some((one) => one.id === picked && one.monster));
  const [words, setWords] = useState('');
  const [stop, setStop] = useState(0);
  const grid = useRef<HTMLDivElement>(null);
  const scale = pickerScale();

  const named = useMemo(() => FIGURES.map((one) => ({ ...one, name: zh ? one.name.zh : one.name.en })), [zh]);
  const find = (half: boolean, text = words) => named.filter((one) => one.monster === half && (!bare(text) || bare(one.name).includes(bare(text))));
  const heroes = find(false);
  const others = find(true);
  const list = monsters ? others : heroes;
  const at = list.find((one) => one.id === stop) ?? list.find((one) => one.id === picked) ?? list[0];

  const id = picked || usual || cells?.id || 0;
  const figure = useMemo(() => figureOf(id, cells?.id === id ? cells.cells : undefined), [id, cells]);
  const most = useMemo(() => figureOf(usual, cells?.id === usual ? cells.cells : undefined), [usual, cells]);
  const sits = named.find((one) => one.id === id);
  const often = named.find((one) => one.id === usual);
  const look = (LOOKS.find((one) => one.id === state.look) ?? LOOKS[0]).id;

  // 打开时把现在选的那个露出来。
  useLayoutEffect(() => {
    grid.current?.querySelector('[aria-pressed="true"]')?.scrollIntoView({ block: 'nearest' });
  }, []);

  const search = (text: string) => {
    setWords(text);
    // 这一类里没有、另一类里有，就换过去。
    if (!find(monsters, text).length && find(!monsters, text).length) setMonsters(!monsters);
  };

  /** 格子只占一个 Tab 位，方向键在里面走。 */
  const walk = (event: KeyboardEvent) => {
    const step = { ArrowLeft: -1, ArrowRight: 1, ArrowUp: -ACROSS, ArrowDown: ACROSS }[event.key];
    if (!step || !at) return;
    event.preventDefault();
    const next = list[list.indexOf(at) + step];
    if (!next) return;
    setStop(next.id);
    grid.current?.querySelector<HTMLElement>(`[data-id="${next.id}"]`)?.focus();
  };

  const size: CSSProperties = { width: PICKER_WIDTH * scale, height: PICKER_HEIGHT * scale };
  return (
    <div style={size}>
      <section className="xs-pick" style={{ width: PICKER_WIDTH, height: PICKER_HEIGHT, transform: `scale(${scale})` }}>
        <header>
          <h1>{zh ? '换小人' : 'Change the figure'}</h1>
          <span>{zh ? '选中后悬浮球马上变' : 'The ball changes at once'}</span>
          <label className="xs-pick-find">
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="3.4" strokeLinecap="round" aria-hidden="true">
              <circle cx="10" cy="10" r="6.5" />
              <path d="M15 15L21 21" />
            </svg>
            <input
              value={words}
              placeholder={zh ? '搜角色或怪物的名字' : 'Find a character or monster'}
              aria-label={zh ? '搜角色或怪物的名字' : 'Find a character or monster'}
              onChange={(event) => search(event.target.value)}
            />
          </label>
          <button type="button" className="xs-pick-close" aria-label={zh ? '关闭' : 'Close'} onClick={onClose}>
            <svg width="20" height="20" viewBox="0 0 20 20" stroke="currentColor" strokeWidth="4" strokeLinecap="round" aria-hidden="true">
              <path d="M4 4L16 16M16 4L4 16" />
            </svg>
          </button>
        </header>
        <div className="xs-pick-body">
          <div className="xs-pick-left">
            <div className="xs-pick-top">
              <button type="button" className="xs-pick-auto" aria-pressed={!picked} onClick={() => void deskBall.figure(0)}>
                {often && <FigureArt figure={most} size={48} />}
                <span>
                  <b>{zh ? '自动：我最常用的角色' : 'Automatic: the character I play most'}</b>
                  <small>{often ? (zh ? `现在是${often.name}` : `Now ${often.name}`) : zh ? '进入大厅后才知道是谁' : 'Known once you have been in the lobby'}</small>
                </span>
              </button>
              <div className="xs-pick-tabs" role="group" aria-label={zh ? '分类' : 'Kind'}>
                {([[false, zh ? '角色' : 'Characters', heroes.length], [true, zh ? '怪物' : 'Monsters', others.length]] as const).map(([half, name, count]) => (
                  <button key={name} type="button" aria-pressed={monsters === half} onClick={() => setMonsters(half)}>
                    {name} {count}
                  </button>
                ))}
              </div>
            </div>
            <div ref={grid} className="xs-pick-grid" onKeyDown={walk}>
              {list.map((one) => (
                <button
                  key={one.id}
                  type="button"
                  data-id={one.id}
                  aria-pressed={one.id === picked}
                  aria-label={one.name}
                  title={one.name}
                  tabIndex={one === at ? 0 : -1}
                  onFocus={() => setStop(one.id)}
                  onClick={() => void deskBall.figure(one.id)}
                >
                  <FigureArt figure={figureOf(one.id)} size={64} />
                  <span>{shorter(one.name)}</span>
                </button>
              ))}
              {!list.length && <p>{zh ? '没有找到，换个名字试试。' : 'Nothing found. Try another name.'}</p>}
            </div>
          </div>
          <div className="xs-pick-right">
            <div className="xs-pick-seen">
              <MovingBall look={look} figure={figure} size={SEEN} />
            </div>
            <h2>{sits?.name ?? ''}</h2>
            <p>
              {!picked
                ? zh ? '以后常用的角色变了，这里也跟着变。' : 'It follows the character you play most.'
                : sits?.monster ? (zh ? '怪物' : 'Monster') : zh ? '角色' : 'Character'}
            </p>
            <h3>{zh ? '样式' : 'Style'}</h3>
            <div className="xs-pick-looks">
              {LOOKS.map((one) => (
                <button key={one.id} type="button" aria-pressed={one.id === look} onClick={() => void deskBall.look(one.id)}>
                  <StillBall look={one.id} figure={figure} />
                  <span>{zh ? one.name.zh : one.name.en}</span>
                </button>
              ))}
            </div>
            <h3>{zh ? '几种情况' : 'How it changes'}</h3>
            <div className="xs-pick-stands">
              {([
                [zh ? '平时' : 'Usual', false, ''],
                [zh ? '打开' : 'Open', true, ''],
                [zh ? '加速' : 'Sped up', false, '1.5x'],
              ] as const).map(([name, open, speed]) => (
                <div key={name}>
                  <MovingBall look={look} figure={figure} size={SMALL} open={open} speed={speed} />
                  <span>{name}</span>
                </div>
              ))}
            </div>
          </div>
        </div>
      </section>
    </div>
  );
}
