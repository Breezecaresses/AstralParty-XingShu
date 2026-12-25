import {
  ArrowLeftRight,
  Coins,
  Dice5,
  Flag,
  Footprints,
  Gem,
  Layers,
  MapPin,
  Play,
  RotateCw,
  Shield,
  Sparkles,
  Star,
  Store,
  Sword,
  Swords,
  User,
  type LucideIcon,
} from 'lucide-react';
import { useMemo, useState } from 'react';
import type { ReplayStep, ReplayStepPlayerState } from '../../../../shared/webCloudClient';
import type { boardSeats } from '../../../../pages/player/replay/replayBoard';
import { replayChipIcon } from '../../../../pages/player/replay/replayChipIcons';
import { heroDisplayName, lookupCard, lookupChip, stepKindMeta } from '../../../../pages/player/replay/replayShared';
import { plainGameText } from '../../../../shared/gameLibrary';
import { GameArt } from '../codex/art';

/** 已经知道读不到的怪物图。每走一步都会重画，不记下来就会一直去读。 */
const lostArt = new Set<string>();

function FoeArt({ src }: { src?: string }) {
  const [, redraw] = useState(0);
  if (!src || lostArt.has(src)) return <Swords size={14} aria-hidden="true" />;
  return (
    <img
      src={src}
      alt=""
      onError={() => {
        lostArt.add(src);
        redraw((times) => times + 1);
      }}
    />
  );
}

const KIND_ICONS: Record<string, LucideIcon> = {
  init: Play,
  turn: User,
  roll: Dice5,
  move: Footprints,
  shop: Store,
  transfer: ArrowLeftRight,
  battle: Swords,
  skill: Sparkles,
  card: Layers,
  chip: Gem,
  mission: Flag,
  round: RotateCw,
  star: Star,
};

/** 一步是什么类型，用一个小图标表示：掷骰、移动、商店、战斗…… */
export function KindIcon({ kind, size = 16 }: { kind: string; size?: number }) {
  const Icon = KIND_ICONS[kind] ?? Play;
  return <Icon size={size} aria-hidden="true" />;
}

/** 比上一步多了还是少了，比如 +5、−2。没变就不显示。 */
function Delta({ value }: { value: number }) {
  if (!value) return null;
  return (
    <span className="xs-replay-delta" data-up={value > 0}>
      {value > 0 ? `+${value}` : `−${-value}`}
    </span>
  );
}

function Stat({ icon: Icon, label, value, delta = 0 }: { icon: LucideIcon; label: string; value: number | string; delta?: number }) {
  return (
    <span className="xs-replay-stat" title={label} data-changed={delta !== 0}>
      <Icon size={14} aria-hidden="true" />
      <span className="xs-replay-sr">{label}</span>
      <b>{value}</b>
      <Delta value={delta} />
    </span>
  );
}

type BoardSeat = ReturnType<typeof boardSeats> extends Map<string, infer Seat> ? Seat : never;

/** 正在看的那张牌或那枚筹码。 */
interface Picked {
  key: string;
  seat: string;
  name: string;
  text?: string;
  asset?: string;
  tone?: string;
  kind: '手牌' | '筹码';
}

/** a 里有、b 里没有的那几个位置（按张数算，同一张牌多拿一张也算新的）。 */
function gained(now: readonly number[], before: readonly number[] | undefined) {
  const fresh = new Set<number>();
  if (!before) return fresh;
  const left = new Map<number, number>();
  for (const id of before) left.set(id, (left.get(id) ?? 0) + 1);
  now.forEach((id, index) => {
    const count = left.get(id) ?? 0;
    if (count > 0) left.set(id, count - 1);
    else fresh.add(index);
  });
  return fresh;
}

function PlayerCard({
  state,
  before,
  seat,
  acting,
  picked,
  onPick,
  onLocate,
}: {
  state: ReplayStepPlayerState;
  before?: ReplayStepPlayerState;
  seat: BoardSeat;
  acting: boolean;
  picked?: string;
  onPick: (item: Picked | null) => void;
  onLocate: (node: number) => void;
}) {
  const name = seat.player ? heroDisplayName(seat.player) : '未列入结算的玩家';
  const hp = state.maxHp > 0 ? Math.max(0, Math.min(100, (state.hp / state.maxHp) * 100)) : 0;
  const down = state.hp <= 0;
  const newCards = useMemo(() => gained(state.cards, before?.cards), [state.cards, before?.cards]);
  const newChips = useMemo(() => gained(state.relics, before?.relics), [state.relics, before?.relics]);
  const stars = Math.max(3, state.stars);
  const toggle = (item: Picked) => onPick(picked === item.key ? null : item);

  return (
    <li className="xs-replay-card" data-acting={acting} data-down={down} style={{ borderTopColor: seat.color }}>
      <button
        type="button"
        className="xs-replay-card-head"
        onClick={() => onLocate(state.node)}
        title={`在棋盘上定位 ${name}（第 ${state.node} 格）`}
      >
        <span className="xs-replay-card-seat" style={{ background: seat.color }}>
          {seat.label}
        </span>
        <b className="xs-replay-card-name">{name}</b>
        {acting && <span className="xs-tag xs-tag--plain xs-replay-card-acting">行动中</span>}
        <span className="xs-replay-stars" role="img" aria-label={`${state.stars} 星`}>
          {Array.from({ length: stars }, (_, index) => (
            <Star key={index} size={13} data-on={index < state.stars} aria-hidden="true" />
          ))}
        </span>
      </button>

      <div className="xs-replay-card-hp">
        <span className="xs-data-track" aria-hidden="true">
          <span style={{ width: `${hp}%`, background: down ? 'var(--xs-text-3)' : seat.color }} />
        </span>
        <span className="xs-replay-card-hpnum" title="血量">
          {down ? '倒下' : `${state.hp}/${state.maxHp}`}
          <Delta value={before ? state.hp - before.hp : 0} />
        </span>
      </div>

      <div className="xs-replay-stats">
        <Stat icon={Sword} label="攻击" value={state.atk} delta={before ? state.atk - before.atk : 0} />
        <Stat icon={Shield} label="防御" value={state.def} delta={before ? state.def - before.def : 0} />
        <Stat icon={Coins} label="星币" value={state.gold} delta={before ? state.gold - before.gold : 0} />
        <Stat icon={MapPin} label="所在格" value={state.node} delta={0} />
      </div>

      {state.cards.length > 0 && (
        <div className="xs-replay-thumbs" role="group" aria-label={`${name} 的手牌，${state.cards.length} 张`}>
          {state.cards.map((id, index) => {
            const card = lookupCard(id);
            const item: Picked = {
              key: `${state.pid}:card:${index}:${id}`,
              seat: `${seat.label} ${name}`,
              name: card.name,
              text: card.description ? plainGameText(card.description) : undefined,
              asset: card.image,
              kind: '手牌',
            };
            return (
              <button
                type="button"
                key={item.key}
                className="xs-replay-thumb"
                data-new={newCards.has(index)}
                aria-pressed={picked === item.key}
                aria-label={card.name}
                title={newCards.has(index) ? `${card.name}（这一步新获得）\n点击查看说明` : `${card.name}\n点击查看说明`}
                onClick={() => toggle(item)}
              >
                <GameArt asset={card.image} name={card.name} />
              </button>
            );
          })}
        </div>
      )}

      {state.relics.length > 0 && (
        <div className="xs-replay-thumbs" role="group" aria-label={`${name} 的筹码，${state.relics.length} 枚`}>
          {state.relics.map((id, index) => {
            const chip = replayChipIcon(lookupChip(id), index);
            const item: Picked = {
              key: `${state.pid}:chip:${index}:${id}`,
              seat: `${seat.label} ${name}`,
              name: chip.name,
              text: chip.text,
              asset: chip.asset,
              tone: chip.tone,
              kind: '筹码',
            };
            return (
              <button
                type="button"
                key={item.key}
                className="xs-replay-thumb xs-replay-thumb--chip"
                data-tone={chip.tone}
                data-new={newChips.has(index)}
                aria-pressed={picked === item.key}
                aria-label={chip.name}
                title={newChips.has(index) ? `${chip.name}（这一步新获得）\n点击查看说明` : `${chip.name}\n点击查看说明`}
                onClick={() => toggle(item)}
              >
                <GameArt asset={chip.asset} name={chip.name} />
              </button>
            );
          })}
        </div>
      )}
    </li>
  );
}

/**
 * 这一步时全队的状态：一人一张小卡片。数字旁边的 +5 / −2 是和上一步比的变化，
 * 粉色描边的牌和筹码是这一步新拿到的。点名字在棋盘上找人，点牌或筹码看说明。
 */
export function TeamStates({
  current,
  previous,
  seats,
  monsterImages,
  onLocate,
}: {
  current: ReplayStep;
  previous?: ReplayStep;
  seats: Map<string, BoardSeat>;
  monsterImages: Map<ReplayStep['monsters'][number], string | undefined>;
  onLocate: (node: number) => void;
}) {
  const [picked, setPicked] = useState<Picked | null>(null);
  const before = useMemo(() => new Map((previous?.players ?? []).map((state) => [state.pid, state])), [previous]);
  // 选中的那张牌换了步以后可能已经不在手里了，那就不再显示它。
  const stillThere =
    picked &&
    current.players.some((state) => {
      const [pid, type, index, id] = picked.key.split(':');
      const list = type === 'card' ? state.cards : state.relics;
      return state.pid === pid && list[Number(index)] === Number(id);
    });
  const shown = stillThere ? picked : null;

  return (
    <section className="xs-replay-team" aria-label="这一步各玩家的状态">
      <ul className="xs-replay-cards">
        {current.players.map((state) => (
          <PlayerCard
            key={state.pid}
            state={state}
            before={before.get(state.pid)}
            seat={seats.get(state.pid)!}
            acting={current.actorPid === state.pid}
            picked={shown?.key}
            onPick={setPicked}
            onLocate={onLocate}
          />
        ))}
      </ul>

      <div role="status">
        {shown && (
          <div className="xs-replay-inspect">
            <span className={`xs-replay-thumb${shown.kind === '筹码' ? ' xs-replay-thumb--chip' : ''}`} data-tone={shown.tone}>
              <GameArt asset={shown.asset} name={shown.name} />
            </span>
            <span className="xs-row-main">
              <b>
                {shown.name}
                <span className="xs-muted xs-replay-inspect-who">
                  {shown.seat} 的{shown.kind}
                </span>
              </b>
              <span className="xs-muted xs-small">{shown.text || '游戏中没有提供说明。'}</span>
            </span>
            <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={() => setPicked(null)}>
              收起
            </button>
          </div>
        )}
      </div>

      {current.monsters.length > 0 && (
        <ul className="xs-replay-foes" aria-label="场上的怪物">
          {current.monsters.map((monster, index) => {
            const hp = monster.maxHp > 0 ? Math.max(0, Math.min(100, (monster.hp / monster.maxHp) * 100)) : 0;
            const image = monsterImages.get(monster);
            return (
              <li key={`${monster.id}-${index}`}>
                <button type="button" className="xs-replay-foe" onClick={() => onLocate(monster.node)} title={`在棋盘上定位 ${monster.name}（第 ${monster.node} 格）`}>
                  <FoeArt src={image} />
                  <span className="xs-replay-foe-main">
                    <span>
                      {monster.isBoss && <span className="xs-tag xs-tag--plain xs-replay-inline-tag">Boss</span>}
                      <b>{monster.name}</b>
                      <span className="xs-replay-foe-hp">
                        {monster.hp}/{monster.maxHp}
                      </span>
                    </span>
                    <span className="xs-data-track" aria-hidden="true">
                      <span style={{ width: `${hp}%` }} />
                    </span>
                  </span>
                </button>
              </li>
            );
          })}
        </ul>
      )}
    </section>
  );
}

/** 步骤列表里的一行用的标题：类型加位置。 */
export function stepWhere(kind: string, round: number, position: number) {
  return `${stepKindMeta(kind).label}，第 ${round} 轮第 ${position + 1} 步`;
}
