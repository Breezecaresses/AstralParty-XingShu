import React, { useLayoutEffect, useMemo, useRef, useState } from 'react';
import { Hash, LocateFixed, MapPin, ZoomIn, ZoomOut } from 'lucide-react';
import type {
  ReplayAnalysisReport,
  ReplayBoardNode,
  ReplayStep,
  ReplayStepMonsterState,
} from '../../../shared/webCloudClient';
import { assetUrl } from '../../../shared/runtime';
import { boardGeometry, boardOccupancy, boardOccupants, boardTokenLayout, GRID_PATTERN, TEMP_SEAT_COLOR, type boardSeats } from './replayBoard';
import { tileLabel, type BoardAction, type BoardDisplay } from './replayNavigation';

export interface ReplayBoardCanvasProps {
  board: ReplayAnalysisReport['board'];
  display: BoardDisplay;
  dispatch: React.Dispatch<BoardAction>;
  seats: ReturnType<typeof boardSeats>;
  monsterImages: ReadonlyMap<ReplayStepMonsterState, string | undefined>;
  current: ReplayStep;
  prevStep?: ReplayStep;
}

const LAND_ICON_BY_TYPE: Record<number, string> = {
  1: 'UT_Platform_108',
  2: 'UT_Platform_Start',
  3: 'UT_Platform_Teleport',
  4: 'UT_Platform_TeleportPoint',
  5: 'UT_Platform_Event',
  6: 'UT_Platform_Divine',
  7: 'UT_Platform_Shop',
  8: 'UT_Platform_Event',
  9: 'UT_Platform_Lottery',
  10: 'UT_Platform_Gamble',
  11: 'UT_Platform_Fire',
  12: 'UT_Platform_MoveAgain',
  13: 'UT_Platform_Hospital',
  14: 'UT_Platform_Card',
  15: 'UT_Platform_Gold',
  16: 'UT_Platform_Destiny',
  17: 'UT_Platform_Damage',
  18: 'UT_Platform_Jump',
  19: 'UT_Platform_Monster',
  20: 'UT_Platform_Heal',
  21: 'UT_Platform_TeleportPoint',
  22: 'UT_Platform_Shop',
  23: 'UT_Platform_Gift',
  24: 'UT_Platform_Relic',
  25: 'UT_Platform_Gimmick',
  26: 'UT_Platform_CandyGhost',
  27: 'UT_Platform_MindTraining',
  28: 'UT_Platform_Shop',
};

const SPAWN_STYLES: Record<number, { fill: string; text: string }> = {
  0: { fill: '#e53935', text: '#ffffff' },
  1: { fill: '#8bc34a', text: '#ffffff' },
  2: { fill: '#2563eb', text: '#ffffff' },
  3: { fill: '#f59e0b', text: '#ffffff' },
};

const LAND_FALLBACK_COLORS: Record<number, string> = {
  0: '#94a3b8',
  1: '#ef4444',
  2: '#94a3b8',
  3: '#38bdf8',
  4: '#3b82f6',
  6: '#7c3aed',
  7: '#10b981',
  8: '#ec4899',
  9: '#eab308',
  10: '#f59e0b',
  11: '#ef4444',
  12: '#2563eb',
  13: '#ef4444',
  14: '#22c55e',
  15: '#f59e0b',
  16: '#a855f7',
  17: '#dc2626',
  18: '#06b6d4',
  19: '#7c3aed',
  20: '#10b981',
  21: '#0ea5e9',
  22: '#10b981',
  23: '#f43f5e',
  24: '#d97706',
  25: '#db2777',
  26: '#d946ef',
  27: '#22c55e',
  28: '#10b981',
};

const TOKEN_FRAME = 'M-14 -20H14V-17H17V-14H20V14H17V17H14V20H-14V17H-17V14H-20V-14H-17V-17H-14Z';

function MonsterToken({ monster, portrait, portraitScale, failIcon }: {
  monster: ReplayStepMonsterState; portrait?: string; failIcon: (key: string) => void;
  portraitScale: number;
}) {
  const { isBoss, hp, maxHp, name } = monster;
  const border = isBoss ? '#ffca47' : '#f5ae5c';
  const ink = isBoss ? '#971b38' : '#713608';
  const digits = String(hp);
  return <>
    <title>{isBoss ? 'BOSS · ' : ''}{name} · HP {hp}/{maxHp}</title>
    <rect x={-10} y={-11} width={45} height={22} rx={5} fill={ink} stroke={border} strokeWidth={2} />
    <g transform={`translate(-19 0) scale(${0.8 * portraitScale})`}>
      <path d={TOKEN_FRAME} fill={border} stroke={ink} strokeWidth={1.5} />
      <path d={TOKEN_FRAME} transform="scale(.86)" fill={isBoss ? '#fff1db' : '#fffaf3'} />
      {portrait ? (
        <image href={portrait} x={-20} y={-20} width={40} height={40}
          style={{ imageRendering: 'pixelated' }} preserveAspectRatio="xMidYMid meet"
          onError={() => failIcon(portrait)} />
      ) : (
        <g fill={ink} shapeRendering="crispEdges">
          {isBoss ? (
            <path d="M-14 -10H-10V-6H-6V-2H-4V-8H-2V-12H2V-8H4V-2H6V-6H10V-10H14V2H11V10H-11V2H-14Z" />
          ) : (
            <path d="M-10 -12H-6V-8H6V-12H10V-4H14V6H10V10H4V6H-4V10H-10V6H-14V-4H-10Z" />
          )}
          <path fill="#fff" transform={isBoss ? 'translate(0 4)' : undefined} d="M-7 -2H-3V2H-7ZM3 -2H7V2H3Z" />
        </g>
      )}
    </g>
    {isBoss ? (
      <path d="M-1 -5L2 -2L4.5 -6L7 -2L10 -5L9 4H0Z" fill="#ffdc61" />
    ) : (
      <path d="M0 -3H2V-5H4V-3H6V-5H8V-3H10V1H8V3H6V5H4V3H2V1H0Z" fill="#ffb5a4" />
    )}
    <text x={22} y={4.6} textAnchor="middle" fontWeight={900} fontSize={14} fill="#ffffff"
      textLength={digits.length >= 3 ? 21 : undefined} lengthAdjust="spacingAndGlyphs">{digits}</text>
  </>;
}

export const ReplayBoardCanvas: React.FC<ReplayBoardCanvasProps> = ({
  board,
  display: { showIds, pinnedNodeId },
  dispatch,
  seats,
  monsterImages,
  current,
  prevStep,
}) => {
  const [failedIcons, setFailedIcons] = useState<Record<string, boolean>>({});
  const failIcon = (key: string) => setFailedIcons(prev => prev[key] ? prev : { ...prev, [key]: true });

  const roster = useMemo(() => [...seats.values()].filter(s => s.player), [seats]);

  const nodes = board.nodes;
  const geometry = useMemo(() => boardGeometry(board), [board]);
  const { isOfficialGrid } = geometry;

  const nodeMap = useMemo(() => {
    const map = new Map<number, ReplayBoardNode>();
    for (const n of nodes) map.set(n.id, n);
    return map;
  }, [nodes]);

  const { playersByNode, monstersByNode } = useMemo(() => boardOccupants(current, seats), [current, seats]);

  const actorCur = useMemo(
    () => (current.players || []).find((p) => p.pid === current.actorPid),
    [current.players, current.actorPid],
  );
  const actorPrev = useMemo(
    () => (prevStep?.players || []).find((p) => p.pid === current.actorPid),
    [prevStep?.players, current.actorPid],
  );
  const movedArc = useMemo(() => {
    if (!actorCur || !actorPrev || actorCur.node === actorPrev.node) return null;
    const from = geometry.coords.get(actorPrev.node);
    const to = geometry.coords.get(actorCur.node);
    if (!from || !to) return null;
    const dx = to.cx - from.cx;
    const dy = to.cy - from.cy;
    const dist = Math.hypot(dx, dy);
    if (dist < 1) return null;
    const midX = (from.cx + to.cx) / 2 - (dy / dist) * Math.min(48, dist * 0.22);
    const midY = (from.cy + to.cy) / 2 + (dx / dist) * Math.min(48, dist * 0.22);
    return { fromNode: actorPrev.node, toNode: actorCur.node, from, to, midX, midY };
  }, [actorCur, actorPrev, geometry.coords]);

  const pinned = pinnedNodeId !== null && nodeMap.has(pinnedNodeId);
  const activeNodeId = pinned ? pinnedNodeId : actorCur?.node;
  const activeNode = activeNodeId != null ? nodeMap.get(activeNodeId) : undefined;
  const activeOccupants = activeNode ? playersByNode.get(activeNode.id) || [] : [];
  const activeMonsters = activeNode ? monstersByNode.get(activeNode.id) || [] : [];

  const [zoomed, setZoomed] = useState(false);
  const frame = useRef<HTMLDivElement>(null);
  const focus = activeNodeId == null ? undefined : geometry.coords.get(activeNodeId);
  // Keep the selected cell in view without scrolling the surrounding page.
  // Manual panning stays put until the focus moves to another cell.
  useLayoutEffect(() => {
    const el = frame.current;
    if (!el) return;
    if (!zoomed) {
      el.scrollLeft = el.scrollTop = 0;
      return;
    }
    if (!focus) return;
    const center = () => {
      el.scrollLeft = focus.cx / geometry.vbW * el.scrollWidth - el.clientWidth / 2;
      el.scrollTop = focus.cy / geometry.vbH * el.scrollHeight - el.clientHeight / 2;
    };
    center();
    const observer = new ResizeObserver(center);
    observer.observe(el);
    return () => observer.disconnect();
  }, [zoomed, focus, geometry]);

  const halfTile = geometry.tileSize / 2;
  const iconRadius = isOfficialGrid ? geometry.tileSize * 0.39 : 16;

  return (
    <div className="replay-board-panel">
      <div className="replay-board-header">
        <div className="replay-board-title-group">
          <strong>
            {isOfficialGrid ? '标准棋盘拓扑' : '棋盘实时拓扑'} ({nodes.length} 格)
          </strong>
          {isOfficialGrid ? (
            <span className="replay-badge ok">官方地图布局</span>
          ) : (
            <span className="replay-badge">自动拓扑</span>
          )}
        </div>
        <div className="replay-board-tools">
          <span className="replay-board-legend" title="点击格子固定查看，再点一次恢复跟随行动角色">
            {roster.map(seat => (
              <span key={seat.label} title={seat.name}>
                {seat.portrait && !failedIcons[seat.portrait] ? (
                  <img src={seat.portrait} alt={seat.name} style={{ borderColor: seat.color }}
                    onError={() => failIcon(seat.portrait!)} />
                ) : <i className="dot" style={{ background: seat.color }} />}
                {seat.label}
              </span>
            ))}
            {seats.size > roster.length && <span><i className="dot" style={{ background: TEMP_SEAT_COLOR }} />临时席位</span>}
          </span>
          <button
            type="button"
            className="btn btn-sm replay-board-toggle"
            disabled={!pinned}
            onClick={() => dispatch({ type: 'follow' })}
            title={pinned ? '取消固定格子，恢复跟随行动角色' : '正在跟随行动角色，点击格子可固定查看'}
          >
            <LocateFixed size={13} />
            <span>{pinned ? '恢复跟随' : '自动跟随'}</span>
          </button>
          <button
            type="button"
            className={`btn btn-sm replay-board-toggle ${showIds ? 'active' : ''}`}
            aria-pressed={showIds}
            onClick={() => dispatch({ type: 'toggleIds' })}
            title="切换显示每个格子的编号"
          >
            <Hash size={13} />
            <span>{showIds ? '隐藏格号' : '显示格号'}</span>
          </button>
          {nodes.length > 0 && (
            <button type="button" className={`btn btn-sm replay-board-toggle${zoomed ? ' active' : ''}`}
              aria-pressed={zoomed} onClick={() => setZoomed(v => !v)}
              title={zoomed ? '恢复完整棋盘' : '放大查看角色和血量，可滚动查看其他格子'}>
              {zoomed ? <ZoomOut size={14} /> : <ZoomIn size={14} />}
              <span>{zoomed ? '全图' : '放大'}</span>
            </button>
          )}
        </div>
      </div>

      <div ref={frame} className={`replay-svg-frame${zoomed ? ' is-zoomed' : ''}`}>
        <svg
          viewBox={`0 0 ${geometry.vbW} ${geometry.vbH}`}
          className="replay-board-svg"
          role="img"
          aria-label="对战棋盘地图"
        >
          <defs>
            <pattern id="replay-grid" patternUnits="userSpaceOnUse"
              width={GRID_PATTERN.cell} height={GRID_PATTERN.cell}>
              <path d={`M${GRID_PATTERN.start} 0v${GRID_PATTERN.cell} M0 ${GRID_PATTERN.start}h${GRID_PATTERN.cell}`}
                stroke="#e7ebf2" strokeWidth={1} />
            </pattern>
            <clipPath id="replay-tile-circle" clipPathUnits="objectBoundingBox">
              <circle cx="0.5" cy="0.5" r="0.49" />
            </clipPath>
            <marker
              id="replay-move-arrow"
              markerWidth="8"
              markerHeight="8"
              refX="6"
              refY="4"
              orient="auto"
            >
              <path d="M0,1 L7,4 L0,7 z" fill="#f97316" />
            </marker>
          </defs>

          {isOfficialGrid && (
            <rect width={geometry.vbW} height={geometry.vbH} fill="url(#replay-grid)" aria-hidden="true" />
          )}

          {/* Connected track joints */}
          <g className="replay-board-edges">
            {(board.edges || []).map(([u, v]) => {
              const p1 = geometry.coords.get(u);
              const p2 = geometry.coords.get(v);
              if (!p1 || !p2) return null;
              if (isOfficialGrid) {
                return (
                  <g key={`e-${u}-${v}`}>
                    <line
                      x1={p1.cx}
                      y1={p1.cy}
                      x2={p2.cx}
                      y2={p2.cy}
                      stroke="#4b5160"
                      strokeWidth={19}
                      strokeLinecap="round"
                    />
                    <line
                      x1={p1.cx}
                      y1={p1.cy}
                      x2={p2.cx}
                      y2={p2.cy}
                      stroke="#6d7382"
                      strokeWidth={14}
                      strokeLinecap="round"
                    />
                  </g>
                );
              }
              return (
                <line
                  key={`e-${u}-${v}`}
                  x1={p1.cx}
                  y1={p1.cy}
                  x2={p2.cx}
                  y2={p2.cy}
                  stroke="#cbd5e1"
                  strokeWidth={3}
                  strokeLinecap="round"
                />
              );
            })}
          </g>

          {/* Tiles */}
          <g className="replay-board-tiles">
            {nodes.map((n) => {
              const pos = geometry.coords.get(n.id);
              if (!pos) return null;
              const { cx, cy } = pos;
              const iconKey = n.icon && /^UT_Platform_[a-zA-Z0-9_]+$/.test(n.icon) ? n.icon : LAND_ICON_BY_TYPE[n.type] || '';
              const isSelected = activeNodeId === n.id;
              const isActorTile = actorCur?.node === n.id;
              const spawnIdx = typeof n.spawn === 'number' ? n.spawn : 0;
              const spawnStyle = SPAWN_STYLES[spawnIdx] || SPAWN_STYLES[0];
              const fallbackFill = LAND_FALLBACK_COLORS[n.type] || '#94a3b8';

              const occupants = playersByNode.get(n.id)?.map(p => {
                const seat = seats.get(p.pid)!;
                return seat.name || seat.label;
              });
              const monsters = monstersByNode.get(n.id)?.map(m =>
                `${m.isBoss ? 'BOSS ' : ''}${m.name} (HP ${m.hp}/${m.maxHp})`);
              const tileTitle = `#${n.id} ${n.label}` +
                (typeof n.spawn === 'number' ? ` (P${n.spawn + 1})` : '') +
                (occupants?.length ? ' · ' + occupants.join('、') : '') +
                (monsters?.length ? ' · ' + monsters.join('、') : '');
              if (!isOfficialGrid) {
                return (
                  <g
                    key={`n-${n.id}`}
                    className="replay-tile-hit"
                    onClick={() => dispatch({ type: 'tile', id: n.id })}
                  >
                    <title>{tileTitle}</title>
                    {!!(occupants?.length || monsters?.length) &&
                      <rect x={cx - 24} y={cy - 24} width={48} height={48} fill="transparent" />}
                    <circle
                      cx={cx}
                      cy={cy}
                      r={n.isShop || n.isHome ? 20 : 15}
                      fill={n.isShop ? '#fef3c7' : n.isHome ? '#dcfce7' : '#ffffff'}
                      stroke={isSelected ? '#6366f1' : n.isShop ? '#f59e0b' : n.isHome ? '#10b981' : '#94a3b8'}
                      strokeWidth={isSelected ? 3 : n.isShop || n.isHome ? 2.4 : 1.5}
                    />
                    <text
                      x={cx}
                      y={cy + 3.5}
                      textAnchor="middle"
                      fontSize="10"
                      fontWeight={700}
                      fill="#1e293b"
                    >
                      {tileLabel(n, showIds)}
                    </text>
                  </g>
                );
              }

              return (
                <g
                  key={`n-${n.id}`}
                  className="replay-tile-hit"
                  onClick={() => dispatch({ type: 'tile', id: n.id })}
                >
                  <title>{tileTitle}</title>
                  {/* Tile square body */}
                  <rect
                    x={cx - halfTile}
                    y={cy - halfTile}
                    width={geometry.tileSize}
                    height={geometry.tileSize}
                    rx={9}
                    fill={isActorTile ? '#4d5568' : '#656a78'}
                    stroke={isSelected ? '#f97316' : isActorTile ? '#6366f1' : '#ffffff'}
                    strokeWidth={isSelected ? 3.5 : isActorTile ? 3 : 2.2}
                  />
                  {/* Subtle top bevel */}
                  <rect
                    x={cx - halfTile + 2}
                    y={cy - halfTile + 2}
                    width={geometry.tileSize - 4}
                    height={geometry.tileSize - 4}
                    rx={7}
                    fill="none"
                    stroke="rgba(255,255,255,0.16)"
                    strokeWidth={1}
                  />

                  {/* Center circular tile emblem */}
                  {n.type === 1 ? (
                    <g>
                      <circle
                        cx={cx}
                        cy={cy}
                        r={iconRadius}
                        fill={spawnStyle.fill}
                        stroke="#ffffff"
                        strokeWidth={2.2}
                      />
                      <text
                        x={cx}
                        y={cy + 7}
                        textAnchor="middle"
                        fontSize="20"
                        fontWeight={900}
                        letterSpacing="-0.5"
                        fill={spawnStyle.text}
                        stroke="#111827"
                        strokeWidth={0.7}
                        paintOrder="stroke"
                      >
                        P{spawnIdx + 1}
                      </text>
                    </g>
                  ) : iconKey && !failedIcons[iconKey] ? (
                    <g>
                      <circle cx={cx} cy={cy} r={iconRadius} fill={fallbackFill} />
                      <image
                        href={assetUrl(`platform-tiles/${iconKey}.webp`)}
                        x={cx - iconRadius}
                        y={cy - iconRadius}
                        width={iconRadius * 2}
                        height={iconRadius * 2}
                        clipPath="url(#replay-tile-circle)"
                        preserveAspectRatio="xMidYMid slice"
                        onError={() => failIcon(iconKey)}
                      />
                      <circle
                        cx={cx}
                        cy={cy}
                        r={iconRadius}
                        fill="none"
                        stroke="rgba(255,255,255,0.85)"
                        strokeWidth={1.6}
                      />
                    </g>
                  ) : (
                    <g>
                      <circle
                        cx={cx}
                        cy={cy}
                        r={iconRadius * 0.85}
                        fill={fallbackFill}
                        stroke="#ffffff"
                        strokeWidth={1.8}
                      />
                      <text
                        x={cx}
                        y={cy + 5}
                        textAnchor="middle"
                        fontSize="14"
                        fontWeight={800}
                        fill="#ffffff"
                      >
                        {tileLabel(n, false)}
                      </text>
                    </g>
                  )}

                  {/* Optional corner node ID badge */}
                  {showIds && (
                    <g pointerEvents="none">
                      <rect
                        x={cx - halfTile + 2}
                        y={cy - halfTile + 2}
                        width={n.id >= 100 ? 28 : 22}
                        height={15}
                        rx={4}
                        fill="rgba(15, 23, 42, 0.86)"
                      />
                      <text
                        x={cx - halfTile + 2 + (n.id >= 100 ? 14 : 11)}
                        y={cy - halfTile + 12.5}
                        textAnchor="middle"
                        fontSize="10"
                        fontWeight={700}
                        fill="#f8fafc"
                      >
                        {n.id}
                      </text>
                    </g>
                  )}
                </g>
              );
            })}
          </g>

          {/* Movement trail for current actor */}
          {movedArc && (
            <g pointerEvents="none">
              <path
                d={`M ${movedArc.from.cx} ${movedArc.from.cy} Q ${movedArc.midX} ${movedArc.midY} ${movedArc.to.cx} ${movedArc.to.cy}`}
                fill="none"
                stroke="#f97316"
                strokeWidth={3.5}
                strokeDasharray="7 5"
                strokeLinecap="round"
                markerEnd="url(#replay-move-arrow)"
              />
            </g>
          )}

          {/* Monster / Boss tokens */}
          <g className="replay-board-monsters" pointerEvents="none">
            {Array.from(monstersByNode.entries()).map(([nid, mList]) => {
              const pos = geometry.coords.get(nid);
              if (!pos) return null;
              const { firstY, pitch, scale, portraitScale } = boardOccupancy(
                geometry.tileSize, showIds && isOfficialGrid, mList.length, playersByNode.get(nid)?.length ?? 0,
              );
              return mList.map((m, idx) => {
                const portrait = monsterImages.get(m);
                return (
                  <g key={`mon-${nid}-${m.id}-${idx}`}
                    transform={`translate(${pos.cx} ${pos.cy + firstY + idx * pitch}) scale(${scale})`}>
                    <MonsterToken monster={m} portrait={portrait && !failedIcons[portrait] ? portrait : undefined}
                      portraitScale={portraitScale} failIcon={failIcon} />
                  </g>
                );
              });
            })}
          </g>

          {/* Player tokens */}
          <g className="replay-board-players" pointerEvents="none">
            {Array.from(playersByNode.entries()).flatMap(([nid, list]) => {
              const pos = geometry.coords.get(nid);
              if (!pos) return [];
              const monsters = monstersByNode.get(nid)?.length ?? 0;
              return list.map((p, idx) => {
                const { label, color, name, portrait } = seats.get(p.pid)!;
                const { x, y, size } = boardTokenLayout(geometry.tileSize, list.length, idx, showIds && isOfficialGrid, monsters);
                const isActor = p.pid === current.actorPid;
                const dead = p.hp <= 0;
                return (
                  <g key={p.pid} transform={`translate(${pos.cx + x} ${pos.cy + y}) scale(${size / 40})`}>
                    <title>{name || label}{isActor ? ' · 行动中' : ''}{dead ? ' · 休息中' : ''}</title>
                    <g opacity={dead ? 0.6 : 1}>
                      <path d={TOKEN_FRAME} fill={color} stroke={isActor ? '#ffb020' : '#fff'}
                        strokeWidth={isActor ? 4 : 1.8} paintOrder="stroke" />
                      <path d={TOKEN_FRAME} transform="scale(.84)" fill="#fff" fillOpacity={0.94} />
                      {portrait && !failedIcons[portrait] ? (
                        <image href={portrait} x={-20} y={-20} width={40} height={40}
                          style={{ imageRendering: 'pixelated' }} preserveAspectRatio="xMidYMid meet"
                          onError={() => failIcon(portrait)} />
                      ) : (
                        <text textAnchor="middle" y={5} fontSize={label.length > 2 ? 11 : 14}
                          fontWeight={900} fill="#1e293b">{label.length <= 3 ? label : '?'}</text>
                      )}
                    </g>
                    {isActor && (
                      <path d="M-9 -28H9V-23H6V-20H3V-17H-3V-20H-6V-23H-9Z"
                        fill="#ffb020" stroke="#573411" strokeWidth={1.5} />
                    )}
                    {dead && (
                      <g transform="translate(11 12)">
                        <rect x={-10} y={-9} width={20} height={18} rx={3} fill="#334155" stroke="#fff" strokeWidth={1.5} />
                        <text textAnchor="middle" y={5} fontWeight={900} fontSize={14} fill="#fff">休</text>
                      </g>
                    )}
                  </g>
                );
              });
            })}
          </g>
        </svg>
      </div>

      {/* A round marker may have no actor. Do not highlight an arbitrary tile. */}
      {activeNode ? (
        <div className="replay-board-inspector">
          <div className="replay-board-inspector-main">
            <MapPin size={14} />
            <strong>
              #{activeNode.id} · {activeNode.label}
            </strong>
            {typeof activeNode.spawn === 'number' && (
              <span className="replay-badge info">P{activeNode.spawn + 1} 出生点</span>
            )}
            {activeNode.isShop && <span className="replay-badge gold">商店格</span>}
            {activeNode.jumpTo ? (
              <span className="replay-badge accent">跳跃目标 #{activeNode.jumpTo}</span>
            ) : null}
          </div>
          <div className="replay-board-inspector-meta">
            {activeNode.neighbors && activeNode.neighbors.length > 0 && (
              <span>相邻格：{activeNode.neighbors.join('、')}</span>
            )}
            {activeOccupants.length > 0 && (
              <span>
                角色：
                {activeOccupants
                  .map((p) => {
                    const seat = seats.get(p.pid)!;
                    return `${seat.name || seat.label + '（结算未收录）'} (HP ${p.hp}/${p.maxHp})`;
                  })
                  .join(' / ')}
              </span>
            )}
            {activeMonsters.length > 0 && (
              <span>
                怪物：{activeMonsters.map((m) => `${m.isBoss ? 'BOSS · ' : ''}${m.name} (HP ${m.hp}/${m.maxHp})`).join(' / ')}
              </span>
            )}
          </div>
        </div>
      ) : nodes.length > 0 ? (
        <div className="replay-board-inspector">
          当前步骤没有行动角色的位置，点击格子可查看详情。
        </div>
      ) : null}
    </div>
  );
};
