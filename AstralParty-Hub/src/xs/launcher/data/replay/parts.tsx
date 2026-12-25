import { useEffect, useRef, useState, type CSSProperties, type KeyboardEvent, type ReactNode } from 'react';
import type { ReplayAnalysisReport, ReplayPlayerReport } from '../../../../shared/webCloudClient';
import type { replayChipIcon } from '../../../../pages/player/replay/replayChipIcons';
import { clearsSavedReplay, type ReplayHistoryRecord } from '../../../../pages/player/replay/replayHistory';
import { heroDisplayName, playerSeatColor } from '../../../../pages/player/replay/replayShared';
import { Swap } from '../../controls';
import { Mark } from '../../Glyph';
import { GameArt } from '../codex/art';
import type { ReplayFocus } from './focus';
import { plain } from './stepText';

/**
 * 回放分析各个视图共用的小部件。
 * 算数和判断都在 pages/player/replay 下面的那些 .ts 里，这里只管怎么摆。
 */

export type Report = ReplayAnalysisReport;
export type Player = ReplayPlayerReport;
export type ReplayView = 'overview' | 'economy' | 'board' | 'chips' | 'export';
/** 跳到“一步一步看”：落在哪一步，以及带过去的那一段（没有就看整局）。 */
export type Jump = (stepIndex: number, focus?: ReplayFocus | null) => void;
/** 一枚筹码显示时要用的那几样：图、名字、品质、说明。note 是它在这一局里打出的伤害，只有对比表里有。 */
type Chip = ReturnType<typeof replayChipIcon> & { note?: string };

/** “海盗湾（困难）”。 */
export function replayTitle({ mapName, difficultyName }: { mapName: string; difficultyName?: string }) {
  return difficultyName ? `${mapName}（${difficultyName}）` : mapName;
}

/** 席位颜色的小方块。四个席位各一种颜色，图表和列表里都用它认人。 */
export function SeatDot({ color }: { color: string }) {
  return <i className="xs-replay-dot" style={{ background: color }} aria-hidden="true" />;
}

/** “P1 角色名”，前面带席位颜色。 */
export function Who({ player, fallbackSlot }: { player: Player; fallbackSlot?: number }) {
  return (
    <span className="xs-replay-who">
      <SeatDot color={playerSeatColor(player, fallbackSlot)} />
      <b>{player.label}</b> {heroDisplayName(player)}
    </span>
  );
}

/**
 * 能跳到棋盘上去看的一行：整行都能点，右边写着点了会看到哪里。
 * 行里别的按钮（复制链接）盖在整行的点击区上面。回放里没定位到的，就是普通的一行。
 */
export function JumpRow({
  round,
  title,
  precise = false,
  onJump,
  aside,
  children,
}: {
  round: number;
  title: ReactNode;
  precise?: boolean;
  onJump?: () => void;
  aside?: ReactNode;
  children?: ReactNode;
}) {
  const where = precise ? '回看这一步' : '回看本轮';
  return (
    <li className="xs-row xs-replay-jump">
      <span className="xs-tile" aria-hidden="true">
        {round}
      </span>
      <span className="xs-row-main">
        {onJump ? (
          <button type="button" className="xs-row-title xs-replay-jump-key" onClick={onJump}>
            {title}
            <span className="xs-sr">，{where}</span>
          </button>
        ) : (
          <span className="xs-row-title">{title}</span>
        )}
        {children}
      </span>
      {aside}
      <span className="xs-replay-jump-go" aria-hidden="true">
        {onJump && (
          <>
            {where}
            <Mark name="go" />
          </>
        )}
      </span>
    </li>
  );
}

/** 复制链接。剪贴板用不了时给一个能手动复制的框。 */
export function CopyLink({
  url,
  label,
  context,
  quiet = false,
  onCopy,
}: {
  url: string;
  label: string;
  context: string;
  /** 列表里每行都有一个时用轻的样子，不和整行的点击抢。 */
  quiet?: boolean;
  onCopy?: () => void;
}) {
  const [feedback, setFeedback] = useState<{ url: string; status: 'copied' | 'manual' }>();
  const status = feedback?.url === url ? feedback.status : 'idle';
  const revision = useRef(0);
  useEffect(
    () => () => {
      revision.current++;
    },
    [url],
  );
  useEffect(() => {
    if (!feedback) return;
    if (feedback.url !== url) {
      setFeedback(undefined);
      return;
    }
    if (feedback.status !== 'copied') return;
    const timeout = window.setTimeout(() => setFeedback(undefined), 1800);
    return () => window.clearTimeout(timeout);
  }, [feedback, url]);

  async function copy() {
    const attempt = ++revision.current;
    onCopy?.();
    try {
      await navigator.clipboard.writeText(url);
      if (attempt === revision.current) setFeedback({ url, status: 'copied' });
    } catch {
      if (attempt === revision.current) setFeedback({ url, status: 'manual' });
    }
  }

  return (
    <span className="xs-replay-copy">
      <button
        type="button"
        className={`xs-btn xs-btn--sm ${quiet ? 'xs-btn--quiet' : 'xs-btn--outline'}`}
        onClick={copy}
        aria-label={`${context}，${label}`}
        title="链接中包含对局编号，获得链接的人可查看整局公开回放"
      >
        <Swap words={[label, '已复制']} now={status === 'copied' ? '已复制' : label} />
      </button>
      <span className="xs-sr" role="status">
        {status === 'copied' ? '已复制' : ''}
      </span>
      {status === 'manual' && (
        <input
          className="xs-input"
          readOnly
          aria-label="请手动复制回放链接"
          value={url}
          onFocus={(event) => event.currentTarget.select()}
          onClick={(event) => event.currentTarget.select()}
          autoFocus
        />
      )}
    </span>
  );
}

/** 一局的备注。清空备注可能把这条记录一起移除，所以那一步要再点一次确认。 */
export function NoteInput({
  item,
  recent,
  current,
  save,
}: {
  item: ReplayHistoryRecord;
  recent: boolean;
  current?: boolean;
  save: (key: string, value: string, original: string) => boolean;
}) {
  const [draft, setDraft] = useState<{ value: string; original: string } | null>(null);
  const [failed, setFailed] = useState(false);
  const removesRecord = draft && clearsSavedReplay(item, recent, draft.value);
  const cancel = () => {
    setDraft(null);
    setFailed(false);
  };
  const commit = () => {
    if (!draft || draft.original === draft.value || save(item.key, draft.value, draft.original)) cancel();
    else setFailed(true);
  };

  return (
    <span className="xs-replay-note">
      <input
        type="text"
        className="xs-input"
        placeholder={current ? '为本局添加备注…' : '添加备注…'}
        aria-label={`对局 ${item.replayId} 的备注`}
        value={draft?.value ?? item.note}
        maxLength={200}
        onChange={(event) => {
          setDraft({ value: event.target.value, original: draft?.original ?? item.note });
          setFailed(false);
        }}
        onBlur={() => {
          if (!removesRecord) commit();
        }}
        onKeyDown={(event) => {
          if (event.nativeEvent.isComposing) return;
          if (event.key === 'Enter' && !removesRecord) event.currentTarget.blur();
          if (event.key === 'Escape') cancel();
        }}
      />
      {removesRecord && (
        <>
          <span className="xs-small" role="status">
            这一局已不在最近记录中，清空备注会同时删除这条记录。
          </span>
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={commit}>
            清空并删除
          </button>
          <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={cancel}>
            取消
          </button>
        </>
      )}
      {failed && (
        <span className="xs-small" role="alert">
          备注保存失败。
          <button type="button" className="xs-link xs-inline-link" onClick={cancel}>
            恢复为已保存的备注
          </button>
        </span>
      )}
    </span>
  );
}

const PEEK_WIDTH = 300;

/**
 * 指着一枚筹码时浮出来的名字和说明。浮层挂在 host 上，不挂在筹码自己身上：
 * 表格窄了会横向滚动，挂在里面会被裁掉。
 */
export function usePeek() {
  const host = useRef<HTMLDivElement>(null);
  const [shown, setShown] = useState<{ chip: Chip; style: CSSProperties } | null>(null);
  const show = (chip: Chip, target: Element) => {
    const area = host.current?.getBoundingClientRect();
    if (!area) return;
    const box = target.getBoundingClientRect();
    const left = Math.max(0, Math.min(box.left - area.left - 10, area.width - PEEK_WIDTH));
    // 离窗口底边太近时放到上面。
    const below = window.innerHeight - box.bottom > 160;
    setShown({ chip, style: below ? { left, top: box.bottom - area.top + 8 } : { left, bottom: area.bottom - box.top + 8 } });
  };
  const hide = () => setShown(null);
  const card = shown && (
    <div className="xs-replay-peek" style={{ width: PEEK_WIDTH, ...shown.style }} aria-hidden="true">
      <b>{plain(shown.chip.label)}</b>
      {shown.chip.text && <span>{shown.chip.text}</span>}
      {shown.chip.note && <span>{shown.chip.note}</span>}
    </div>
  );
  return { host, show, hide, card };
}
type Peek = ReturnType<typeof usePeek>;

/** 一排筹码。整排只占一次 Tab，里面用方向键走；指着或走到哪一枚，就浮出它的说明。 */
export function ChipIcons({
  chips,
  label,
  peek,
  named = false,
  picked,
}: {
  chips: Chip[];
  label: string;
  peek: Peek;
  /** 图标旁边写上名字。 */
  named?: boolean;
  /** 选了的是第几枚。 */
  picked?: (index: number) => boolean;
}) {
  const [stop, setStop] = useState(0);
  const walk = (event: KeyboardEvent<HTMLDivElement>) => {
    if (event.key === 'Escape') {
      peek.hide();
      return;
    }
    const last = chips.length - 1;
    const to = { ArrowRight: Math.min(last, stop + 1), ArrowLeft: Math.max(0, stop - 1), Home: 0, End: last }[event.key];
    if (to === undefined) return;
    event.preventDefault();
    event.currentTarget.querySelectorAll('button')[to]?.focus();
  };
  if (!chips.length) return null;
  return (
    <div className="xs-replay-chips" role="group" aria-label={label} data-named={named || undefined} onKeyDown={walk}>
      {chips.map((chip, index) => {
        const chosen = Boolean(picked?.(index));
        return (
          <button
            key={chip.key}
            type="button"
            className="xs-replay-chip-key"
            data-picked={chosen || undefined}
            tabIndex={index === Math.min(stop, chips.length - 1) ? 0 : -1}
            aria-label={[plain(chip.label) + (chosen ? '，已选择' : ''), [chip.text, chip.note].filter(Boolean).join(' ')].filter(Boolean).join('。')}
            onFocus={(event) => {
              setStop(index);
              peek.show(chip, event.currentTarget);
            }}
            onBlur={peek.hide}
            onPointerEnter={(event) => peek.show(chip, event.currentTarget)}
            onPointerLeave={peek.hide}
          >
            <span className="xs-replay-chip" data-tone={chip.tone}>
              <GameArt asset={chip.asset} name={chip.name} />
            </span>
            {named && <span>{chip.name}</span>}
          </button>
        );
      })}
    </div>
  );
}

/** 点表头排序用的那点状态。 */
export function useSort<K extends string>(initial: K) {
  const [key, setKey] = useState<K>(initial);
  const [dir, setDir] = useState<'asc' | 'desc'>('asc');
  const toggle = (next: K) => {
    if (key === next) setDir((current) => (current === 'desc' ? 'asc' : 'desc'));
    else {
      setKey(next);
      setDir(next === initial ? 'asc' : 'desc');
    }
  };
  return { key, dir, toggle };
}

/** 能点着排序的表头。 */
export function SortHead<K extends string>({
  id,
  sort,
  children,
  num = true,
}: {
  id: K;
  sort: { key: K; dir: 'asc' | 'desc'; toggle: (key: K) => void };
  children: ReactNode;
  num?: boolean;
}) {
  const active = sort.key === id;
  return (
    <th className={num ? 'is-num' : undefined} aria-sort={active ? (sort.dir === 'asc' ? 'ascending' : 'descending') : 'none'}>
      <button type="button" className="xs-replay-sort" data-on={active} data-dir={active ? sort.dir : undefined} onClick={() => sort.toggle(id)}>
        {children}
        <Mark name="down" />
      </button>
    </th>
  );
}
