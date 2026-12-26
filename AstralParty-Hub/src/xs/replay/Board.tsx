import { memo, useContext, useEffect, useLayoutEffect, useMemo, useRef, useState, type PointerEvent, type ReactNode } from 'react';
import { Mark } from '../launcher/Glyph';
import { assetUrl } from '../../shared/runtime';
import type { ReplayAnalysisReport, ReplayStep } from '../../shared/webCloudClient';
import { useDot } from '../web/figures/Figure';
import { hitsOf, layOf, placesOf, trailOf, type Lay } from './plan.ts';
import { CastContext, foePicture, sourceOf, useCast } from './cast';

const LAND: Record<number, string> = {
  1: '108', 2: 'Start', 3: 'Teleport', 4: 'TeleportPoint', 5: 'Event', 6: 'Divine', 7: 'Shop', 8: 'Event', 9: 'Lottery', 10: 'Gamble',
  11: 'Fire', 12: 'MoveAgain', 13: 'Hospital', 14: 'Card', 15: 'Gold', 16: 'Destiny', 17: 'Damage', 18: 'Jump', 19: 'Monster', 20: 'Heal',
  21: 'TeleportPoint', 22: 'Shop', 23: 'Gift', 24: 'Relic', 25: 'Gimmick', 26: 'CandyGhost', 27: 'MindTraining', 28: 'Shop',
};
/** 格子图的文件名。数据里写了就用数据里的，没写再按格子的种类找。 */
const iconOf = (node: Node) => (node.icon && /^UT_Platform_\w+$/.test(node.icon) ? node.icon : LAND[node.type] ? `UT_Platform_${LAND[node.type]}` : '');
const ZOOM = 1.9;

const calm = () => window.matchMedia('(prefers-reduced-motion: reduce)').matches;
const signed = (n: number) => (n > 0 ? `+${n}` : `−${-n}`);

type Node = ReplayAnalysisReport['board']['nodes'][number];

const Tiles = memo(function Tiles({
  nodes, lay, stood, beasts, passed, mine, pin, onPick, onHover,
}: {
  nodes: readonly Node[];
  lay: Lay;
  stood: ReadonlySet<number>;
  beasts: ReadonlySet<number>;
  passed: ReadonlySet<number>;
  mine: number | undefined;
  pin: number | null;
  onPick: (node: number) => void;
  onHover: (node: number | null) => void;
}) {
  /** 读不到的格子图，改写字。离开这一页再回来会重新读。 */
  const [lost, setLost] = useState<ReadonlySet<string>>(new Set());
  const size = lay.tile;
  const half = size / 2;
  const pic = size * 0.64;
  return (
    <g onPointerLeave={() => onHover(null)}>
      {nodes.map((node) => {
        const spot = lay.spots.get(node.id);
        if (!spot) return null;
        const icon = iconOf(node);
        const state = node.id === mine ? 'now' : passed.has(node.id) ? 'passed' : stood.has(node.id) ? 'stood' : beasts.has(node.id) ? 'beast' : undefined;
        return (
          <g
            key={node.id}
            className="xs-replay-t"
            data-is={state}
            data-pin={node.id === pin || undefined}
            transform={`translate(${spot[0]} ${spot[1]})`}
            onClick={() => onPick(node.id)}
            onPointerEnter={(event) => event.pointerType === 'mouse' && onHover(node.id)}
          >
            <rect className="xs-replay-t-lip" x={-half} y={-half + 7} width={size} height={size} rx={size * 0.23} />
            <rect className="xs-replay-t-face" x={-half} y={-half} width={size} height={size} rx={size * 0.23} />
            {!icon || lost.has(icon) ? (
              <text y={size * 0.13} fontSize={size * 0.36}>{node.label.slice(0, 1)}</text>
            ) : (
              <image
                href={assetUrl(`platform-tiles/${icon}.webp`)}
                x={-pic / 2}
                y={-pic / 2}
                width={pic}
                height={pic}
                onError={() => setLost((old) => new Set(old).add(icon))}
              />
            )}
          </g>
        );
      })}
    </g>
  );
});

/** 一小块字牌：血量、受伤的数字、格号。棋盘缩得很小时，字在屏幕上也不小于 least。 */
function Plate({ is, x, y, text, font, real, least = 10 }: { is: string; x: number; y: number; text: string | number; font: number; real: number; least?: number }) {
  const width = Math.max(String(text).length * font * 0.62 + font * 0.7, font * 1.5);
  const height = font * 1.25;
  return (
    <g className="xs-replay-plate" data-is={is} transform={`translate(${x} ${y}) scale(${real ? Math.max(1, least / (font * real)).toFixed(3) : 1})`}>
      <rect x={-width / 2} y={-height / 2} width={width} height={height} rx={font * 0.36} />
      <text y={font * 0.36} fontSize={font}>{text}</text>
    </g>
  );
}

/**
 * 棋盘：角色和怪物站在格子上。点一格就固定看它，再点一次松开。
 * 放大以后按住拖着看，滚轮上下移动；平时跟着正在行动的人。
 */
export function Board({
  report, step, before, stepIndex, speed, pin, onPin, onHover,
}: {
  report: ReplayAnalysisReport;
  step: ReplayStep;
  before?: ReplayStep;
  stepIndex: number;
  speed: number;
  pin: number | null;
  onPin: (node: number | null) => void;
  /** 鼠标指着哪一格。 */
  onHover: (node: number | null) => void;
}) {
  const dot = useDot();
  const cast = useCast();
  const everyone = useContext(CastContext);
  const lay = useMemo(() => layOf(report.board), [report.board]);
  const svg = useRef<SVGSVGElement>(null);
  const slab = useRef<HTMLDivElement>(null);
  const men = useRef(new Map<string, SVGGElement>());
  const [room, setRoom] = useState({ width: 0, height: 0 });
  const [zoomed, setZoomed] = useState(false);
  const [ids, setIds] = useState(false);
  /** 拖开以后停在哪。行动的人换了格子才重新跟上。 */
  const [look, setLook] = useState<readonly [number, number] | null>(null);
  const drag = useRef<{ x: number; y: number; from: readonly [number, number]; on: boolean } | null>(null);
  const dropped = useRef(false);

  useLayoutEffect(() => {
    const box = svg.current;
    if (!box) return;
    const measure = () => {
      const { width, height } = box.getBoundingClientRect();
      setRoom((old) => (old.width === width && old.height === height ? old : { width, height }));
    };
    measure();
    const observer = new ResizeObserver(measure);
    observer.observe(box);
    return () => observer.disconnect();
  }, []);

  const me = step.players.find(({ pid }) => pid === step.actorPid);
  const mine = me?.node;
  /** 没有人行动的步骤，画面留在上一个人那里。 */
  const lastMine = useRef(mine);
  useEffect(() => {
    if (mine == null) return;
    if (lastMine.current !== mine) setLook(null);
    lastMine.current = mine;
  }, [mine]);
  useEffect(() => setLook(null), [pin]);

  const stood = useMemo(() => new Set(step.players.map(({ node }) => node)), [step]);
  const beasts = useMemo(() => new Set(step.monsters.map(({ node }) => node)), [step]);
  const path = useMemo(() => (lay ? trailOf(lay, step, before) : []), [lay, step, before]);
  const passed = useMemo(() => new Set(path), [path]);
  const places = useMemo(() => (lay ? placesOf(lay, step, [...everyone.keys()]) : { men: new Map(), foes: [] }), [lay, step, everyone]);

  // 往后走了一步，而且走过了格子：小人一格一格跳过去。
  const shownIndex = useRef(stepIndex);
  useLayoutEffect(() => {
    const came = shownIndex.current;
    shownIndex.current = stepIndex;
    const man = men.current.get(step.actorPid);
    const end = places.men.get(step.actorPid);
    if (!lay || !man || !end || came !== stepIndex - 1 || path.length < 2 || calm()) return;
    const stops = path.map((id, i) => (i === path.length - 1 ? ([end.x, end.y] as const) : lay.spots.get(id)!));
    const frames = stops.flatMap(([x, y], i): Keyframe[] => {
      if (!i) return [{ transform: `translate(${x}px, ${y}px)` }];
      const [oldX, oldY] = stops[i - 1];
      return [
        { transform: `translate(${(oldX + x) / 2}px, ${Math.min(oldY, y) - 34}px)`, easing: 'ease-in' },
        { transform: `translate(${x}px, ${y}px)`, easing: 'ease-out' },
      ];
    });
    const hop = man.animate(frames, { duration: Math.min(620, 150 * (path.length - 1)) / speed });
    return () => hop.cancel();
    // 只在换了一步时跳，改播放速度时不重跳。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [stepIndex]);

  /* —— 放大和拖动 —— */
  const view = useMemo(() => {
    if (!lay) return [0, 0, 1, 1] as const;
    const [x, y, width, height] = lay.box;
    if (!zoomed || !room.width) return lay.box;
    const fit = Math.max(width / room.width, height / room.height);
    const across = (room.width * fit) / ZOOM;
    const down = (room.height * fit) / ZOOM;
    const [cx, cy] = look ?? lay.spots.get(pin ?? mine ?? lastMine.current ?? -1) ?? [x + width / 2, y + height / 2];
    const within = (centre: number, size: number, start: number, all: number) => (size >= all ? start + (all - size) / 2 : Math.max(start, Math.min(start + all - size, centre - size / 2)));
    return [within(cx, across, x, width), within(cy, down, y, height), across, down] as const;
  }, [lay, zoomed, room, look, pin, mine]);
  const real = room.width ? Math.min(room.width / view[2], room.height / view[3]) : 0;
  /** 小人的一个点要正好是屏幕上的整数个点。站在前面的，棋盘再小也有 24 像素左右。 */
  const sharp = (want: number, front: boolean, side = 16) => {
    const unit = real / dot;
    const least = front ? Math.max(2, Math.round(24 / dot / side)) : 1;
    return unit ? (Math.max(least, Math.round((want * unit) / side)) * side) / unit : want;
  };

  /** 字牌的放大倍数：棋盘缩得很小时，字在屏幕上也不小于 least。 */
  const enlarge = (font: number, least: number) => (real ? Math.max(1, least / (font * real)) : 1);
  /** 脚底下那块字牌的中间在哪：字牌变大时往下长，只压住脚边一点。 */
  const under = (font: number) => 26 + (font * 0.625 - 5) * enlarge(font, 10);

  const viewNow = useRef(view);
  viewNow.current = view;
  const height = room.height;
  useEffect(() => {
    const box = slab.current;
    if (!box || !zoomed || !lay) return;
    // 滚轮上下移动棋盘，到了边上再滚页面。
    const wheel = (event: WheelEvent) => {
      // 按着 Ctrl 是在缩放整个网页，触控板上捏合也是。
      if (event.ctrlKey) return;
      const [x, y, across, down] = viewNow.current;
      const top = Math.max(lay.box[1], Math.min(lay.box[1] + lay.box[3] - down, y + (event.deltaY * down) / height));
      if (Math.abs(top - y) < 0.5) return;
      event.preventDefault();
      setLook([x + across / 2, top + down / 2]);
    };
    box.addEventListener('wheel', wheel, { passive: false });
    return () => box.removeEventListener('wheel', wheel);
  }, [zoomed, lay, height]);

  if (!lay) return <p className="xs-replay-empty xs-muted">这一局没有地图记录。</p>;

  const dragging = {
    onPointerDown(event: PointerEvent<HTMLDivElement>) {
      if (!event.isPrimary) return;
      dropped.current = false;
      if (!zoomed || event.button || (event.target as Element).closest('button')) return;
      drag.current = { x: event.clientX, y: event.clientY, from: [view[0] + view[2] / 2, view[1] + view[3] / 2], on: false };
    },
    onPointerMove(event: PointerEvent<HTMLDivElement>) {
      const now = drag.current;
      if (!now || !event.isPrimary) return;
      // 在棋盘外面松的手，这里收不到，回来时才看得出已经松开了。
      if (!event.buttons) {
        drag.current = null;
        delete event.currentTarget.dataset.dragging;
        return;
      }
      const dx = event.clientX - now.x;
      const dy = event.clientY - now.y;
      if (!now.on) {
        if (Math.hypot(dx, dy) < 5) return;
        now.on = true;
        event.currentTarget.setPointerCapture(event.pointerId);
        event.currentTarget.dataset.dragging = '';
      }
      setLook([now.from[0] - dx / real, now.from[1] - dy / real]);
    },
    onPointerUp(event: PointerEvent<HTMLDivElement>) {
      if (!event.isPrimary) return;
      // 拖完松手的那一下不算点。
      dropped.current = Boolean(drag.current?.on);
      drag.current = null;
      delete event.currentTarget.dataset.dragging;
    },
    onPointerCancel(event: PointerEvent<HTMLDivElement>) {
      if (!event.isPrimary) return;
      drag.current = null;
      delete event.currentTarget.dataset.dragging;
    },
  };
  const pick = (node: number) => {
    if (!dropped.current) onPin(pin === node ? null : node);
  };
  /** 小人和怪盖在格子上面：指着、点着它们，和指着脚下那一格一样。 */
  const onTile = (node: number) => ({
    onClick: () => pick(node),
    onPointerEnter: (event: PointerEvent) => event.pointerType === 'mouse' && onHover(node),
    onPointerLeave: () => onHover(null),
  });

  const order = [...step.players].sort((a, b) => Number(a.pid === step.actorPid) - Number(b.pid === step.actorPid));
  const hits = hitsOf(lay, step, before, places.men);
  const jumped = path.length === 2 && !lay.near.get(path[0])?.includes(path[1]);
  const [from, to] = jumped ? [lay.spots.get(path[0])!, lay.spots.get(path[1])!] : [null, null];

  return (
    <div className="xs-replay-slab" ref={slab} data-zoomed={zoomed || undefined} data-rough={!lay.official || undefined} {...dragging}>
      <svg ref={svg} viewBox={view.join(' ')} role="img" aria-label={`${report.meta.mapName}的棋盘`}>
        <path className="xs-replay-road" d={lay.roads} />
        <Tiles nodes={report.board.nodes} lay={lay} stood={stood} beasts={beasts} passed={passed} mine={mine} pin={pin} onPick={pick} onHover={onHover} />
        {/* 只知道从哪到哪时画一条弧，不假装知道走过哪几格。 */}
        {from && to && <path className="xs-replay-leap" d={`M${from.join(' ')}Q${(from[0] + to[0]) / 2} ${Math.min(from[1], to[1]) - 90} ${to.join(' ')}`} />}
        {/* 棋盘两种配色都是深色底，小人和怪一直用画在深色底上的那一份，不跟着配色换。 */}
        <g className="xs-replay-folk">
          {places.foes.map(({ foe, node, x, y, size, back }, i) => {
            const picture = foePicture(foe);
            const side = sharp(size, !back, picture?.side);
            return (
              <g key={`${foe.id}-${i}`} data-back={back || undefined} transform={`translate(${x} ${y})`} {...onTile(node)}>
                {picture ? <image href={sourceOf(picture, true)} x={-side / 2} y={(foe.isBoss ? 32 : 26) - side} width={side} height={side} /> : <Block text="怪" />}
              </g>
            );
          })}
          {order.map(({ pid, node, hp }) => {
            const one = cast(pid);
            const place = places.men.get(pid);
            if (!place) return null;
            const side = sharp(place.size, !place.back);
            return (
              <g
                key={pid}
                ref={(element) => {
                  if (element) men.current.set(pid, element);
                  else men.current.delete(pid);
                }}
                data-back={place.back || undefined}
                data-out={hp <= 0 || undefined}
                style={{ transform: `translate(${place.x}px, ${place.y}px)` }}
                {...onTile(node)}
              >
                {one.picture ? <image href={sourceOf(one.picture, true)} x={-side / 2} y={22 - side} width={side} height={side} /> : <Block text={one.sign} />}
                {one.mark && <Plate is="mark" x={28} y={-44} text={one.mark} font={19} real={real} />}
              </g>
            );
          })}
        </g>
        <g className="xs-replay-over">
          {places.foes.map(({ foe, x, y, many }, i) => (
            <g key={`${foe.id}-${i}`}>
              <Plate is={foe.isBoss ? 'boss' : 'hp'} x={x} y={y + under(foe.isBoss ? 25 : 21)} text={foe.hp} font={foe.isBoss ? 25 : 21} real={real} />
              {many > 1 && <Plate is="many" x={x + 27} y={y - 34} text={`×${many}`} font={19} real={real} />}
            </g>
          ))}
          {step.players.map(({ pid, hp }) => {
            const place = hp <= 0 ? places.men.get(pid) : undefined;
            return place && <Plate key={pid} is="down" x={place.x} y={place.y + under(19)} text="倒下" font={19} real={real} />;
          })}
          {ids &&
            report.board.nodes.map(({ id }) => {
              const spot = lay.spots.get(id);
              return spot && <Plate key={id} is="id" x={spot[0] - lay.tile / 2 + 9} y={spot[1] - lay.tile / 2 + 5} text={id} font={17} real={real} />;
            })}
          {hits.map(({ x, y, change, up }, i) => (
            <Plate key={i} is={change > 0 ? 'heal' : 'hurt'} x={x} y={Math.max(lay.box[1] + 16 * enlarge(23, 11), y + 20 - sharp(96, true) - (15 + up * 31) * enlarge(23, 11))} text={signed(change)} font={23} real={real} least={11} />
          ))}
        </g>
      </svg>
      <span className="xs-replay-tools">
        <button type="button" aria-pressed={ids} onClick={() => setIds((on) => !on)}>
          格号
        </button>
        <button
          type="button"
          aria-pressed={zoomed}
          title={zoomed ? '恢复为整张棋盘' : '放大后按住棋盘可以拖动'}
          onClick={() => {
            setLook(null);
            setZoomed((on) => !on);
          }}
        >
          放大
        </button>
      </span>
      {!lay.official && <span className="xs-replay-rough">这一局没有记录格子的位置，棋盘按格子的相连关系画出。</span>}
    </div>
  );
}

/** 还没有小人的，写字代替。 */
function Block({ text }: { text: string }) {
  return (
    <g className="xs-replay-block">
      <rect x={-32} y={-44} width={64} height={58} rx={16} />
      <text y={-7} fontSize={24}>{text}</text>
    </g>
  );
}

/** 棋盘下面那一行：固定的、指着的，或者正在行动的人所在的那一格是什么，现在站着谁。 */
export function BoardLine({
  report, step, node, pinned, onFree, children,
}: {
  report: ReplayAnalysisReport;
  step: ReplayStep;
  node: number | undefined;
  pinned: boolean;
  onFree: () => void;
  /** 这一行右边写的：看到第几步了。 */
  children: ReactNode;
}) {
  const cast = useCast();
  const lay = useMemo(() => layOf(report.board), [report.board]);
  const one = report.board.nodes.find(({ id }) => id === node);
  if (!one || !lay) {
    return (
      <div className="xs-replay-line">
        <span className="xs-muted">{lay && '点击棋盘上的格子，可查看格子说明。'}</span>
        {children}
      </div>
    );
  }
  const owner = typeof one.spawn === 'number' ? report.players.find(({ label }) => label === `P${one.spawn! + 1}`) : undefined;
  const near = lay.near.get(one.id) ?? [];
  const who = [
    ...step.players.filter((man) => man.node === one.id).map((man) => `${cast(man.pid).name}（${man.hp > 0 ? `血量 ${man.hp} / ${man.maxHp}` : '倒下'}）`),
    ...step.monsters.filter((foe) => foe.node === one.id).map((foe) => `${foe.isBoss ? 'Boss ' : ''}${foe.name}（血量 ${foe.hp} / ${foe.maxHp}）`),
  ];
  const facts = [owner && `${cast(owner.id).name}的起始点`, one.jumpTo ? `跳到第 ${one.jumpTo} 格` : '', near.length > 0 && `通往第 ${near.join('、')} 格`].filter(Boolean).join('，');
  return (
    <div className="xs-replay-line">
      <span title={[`第 ${one.id} 格，${one.label}`, who.join('、'), facts].filter(Boolean).join('\n')}>
        <b>
          第 {one.id} 格，{one.label}
        </b>
        {who.length > 0 && <span>{who.join('、')}</span>}
        {facts && <span className="xs-muted">{facts}</span>}
      </span>
      {pinned && (
        <button type="button" className="xs-link" onClick={onFree}>
          <Mark name="close" />
          取消固定
        </button>
      )}
      {children}
    </div>
  );
}
