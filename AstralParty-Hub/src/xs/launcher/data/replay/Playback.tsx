import { ChevronLeft, ChevronRight, ChevronsLeft, ChevronsRight, Pause, Play, SkipBack } from 'lucide-react';
import { memo, useCallback, useEffect, useLayoutEffect, useMemo, useReducer, useRef, useState, type CSSProperties, type RefObject } from 'react';
import type { ReplayStep } from '../../../../shared/webCloudClient';
import { ReplayBoardCanvas } from '../../../../pages/player/replay/ReplayBoardCanvas';
import { boardSeats, emptyEventText, monsterPortrait } from '../../../../pages/player/replay/replayBoard';
import { buildReplayShare } from '../../../../pages/player/replay/replayLink';
import type { ReplayMoment } from '../../../../pages/player/replay/replayMoments';
import { playbackTargets, roundStarts, updateBoardDisplay } from '../../../../pages/player/replay/replayNavigation';
import { focusRange, momentFocus, type ReplayFocus } from './focus';
import { CopyLink, type Report } from './parts';
import { KindIcon, TeamStates, stepWhere } from './States';
import { stepText } from './stepText';

const SPEEDS = [1, 2, 4] as const;
const KINDS: Array<[string, string]> = [
  ['battle', '只看战斗'],
  ['economy', '商店、转账、升星'],
  ['chip', '选择筹码'],
  ['mission', '地图任务'],
  ['card', '出牌'],
  ['skill', '使用技能'],
];

const StepRow = memo(function StepRow({
  step,
  position,
  isKey,
  color,
  activeRef,
  onSelect,
}: {
  step: ReplayStep;
  position: number;
  isKey: boolean;
  /** 这一步是谁做的，用他的席位颜色标一下。轮次开始这类没有人的步骤没有。 */
  color?: string;
  activeRef?: RefObject<HTMLButtonElement | null>;
  onSelect: (position: number) => void;
}) {
  const text = stepText(step);
  return (
    <button
      ref={activeRef}
      type="button"
      className="xs-replay-step"
      data-kind={text.kind}
      aria-current={activeRef ? 'step' : undefined}
      title={`${stepWhere(text.kind, step.round, position)}\n${text.title}`}
      onClick={() => onSelect(position)}
    >
      <span className="xs-replay-step-icon" style={color ? { borderColor: color, color } : undefined}>
        <KindIcon kind={text.kind} size={14} />
      </span>
      <span className="xs-replay-step-title">{text.title}</span>
      {isKey && <span className="xs-tag xs-tag--plain xs-replay-inline-tag">关键</span>}
      <span className="xs-replay-step-no">{position + 1}</span>
    </button>
  );
});

/**
 * 让整个回看区正好占满一屏：棋盘、进度条、右边的状态都不用滚页面就能看到。
 * 高度 = 滚动区的高度 − 上面那排视图按钮。
 */
function useFitScreen(root: RefObject<HTMLDivElement | null>) {
  useLayoutEffect(() => {
    const element = root.current;
    const scroller = element?.closest<HTMLElement>('.xs-shell-content');
    if (!element || !scroller) return;
    const tabs = element.closest('.xs-replay')?.querySelector<HTMLElement>('.xs-replay-tabs');
    const fit = () => {
      const height = scroller.clientHeight - (tabs?.offsetHeight ?? 0) - 36;
      element.style.setProperty('--xs-replay-stage-h', `${Math.max(460, height)}px`);
    };
    fit();
    // 窗口变大变小（比如点了最大化）以后，把回看区重新对齐到一屏里。
    // 不能只在“已经滚下来了”时才对齐：窗口变大的那一下页面会先变矮，滚动位置被浏览器归零。
    // 对齐要稍等一下再做：在尺寸回调里直接滚，浏览器这时还没按新高度排好版，滚不动。
    let timer = 0;
    const observer = new ResizeObserver(() => {
      fit();
      window.clearTimeout(timer);
      timer = window.setTimeout(() => tabs?.scrollIntoView({ block: 'start' }), 0);
    });
    observer.observe(scroller);
    if (tabs) observer.observe(tabs);
    return () => {
      window.clearTimeout(timer);
      observer.disconnect();
    };
  }, [root]);
}

/**
 * 棋盘放大以后，按住鼠标拖着看。棋盘画布是沿用的现成部件，这里从外面给它加上拖动。
 * 拖动超过几个像素才算拖，这样单击格子照常能点；拖完松手的那一下不算点击。
 */
function useDragPan(host: RefObject<HTMLElement | null>) {
  useEffect(() => {
    const element = host.current;
    if (!element) return;
    let frame: HTMLElement | null = null;
    let pointer = -1;
    let startX = 0;
    let startY = 0;
    let left = 0;
    let top = 0;
    let dragging = false;
    const swallowClick = (event: MouseEvent) => {
      event.stopPropagation();
      event.preventDefault();
    };
    const down = (event: PointerEvent) => {
      if (event.button !== 0) return;
      const target = (event.target as Element).closest<HTMLElement>('.replay-svg-frame.is-zoomed');
      if (!target) return;
      // 点在滚动条上的不管。
      const box = target.getBoundingClientRect();
      if (event.clientX - box.left > target.clientWidth || event.clientY - box.top > target.clientHeight) return;
      frame = target;
      pointer = event.pointerId;
      startX = event.clientX;
      startY = event.clientY;
      left = target.scrollLeft;
      top = target.scrollTop;
      dragging = false;
    };
    const move = (event: PointerEvent) => {
      if (!frame || event.pointerId !== pointer) return;
      const dx = event.clientX - startX;
      const dy = event.clientY - startY;
      if (!dragging) {
        if (Math.hypot(dx, dy) < 5) return;
        dragging = true;
        frame.dataset.dragging = 'true';
      }
      event.preventDefault();
      frame.scrollLeft = left - dx;
      frame.scrollTop = top - dy;
    };
    const up = (event: PointerEvent) => {
      if (!frame || event.pointerId !== pointer) return;
      if (dragging) {
        delete frame.dataset.dragging;
        element.addEventListener('click', swallowClick, { capture: true, once: true });
        window.setTimeout(() => element.removeEventListener('click', swallowClick, { capture: true }), 0);
      }
      frame = null;
      dragging = false;
    };
    element.addEventListener('pointerdown', down);
    window.addEventListener('pointermove', move);
    window.addEventListener('pointerup', up);
    window.addEventListener('pointercancel', up);
    return () => {
      element.removeEventListener('pointerdown', down);
      window.removeEventListener('pointermove', move);
      window.removeEventListener('pointerup', up);
      window.removeEventListener('pointercancel', up);
    };
  }, [host]);
}

/** 逐步回看：左边棋盘和进度条，右边这一步发生了什么、每个人此刻的状态。整块占满一屏。 */
export function Playback({
  report,
  moments,
  canShare,
  stepIndex,
  onSelectStep,
  focus,
  onFocus,
}: {
  report: Report;
  moments: ReplayMoment[];
  canShare: boolean;
  stepIndex: number;
  onSelectStep: (index: number) => void;
  /** 从名场面、转账、筹码跳过来时带着的那一段。 */
  focus: ReplayFocus | null;
  onFocus: (focus: ReplayFocus | null) => void;
}) {
  const steps = report.steps || [];
  const last = steps.length - 1;
  const safeIndex = Math.max(0, Math.min(last, stepIndex));
  const current: ReplayStep | undefined = steps[safeIndex];
  const [playing, setPlaying] = useState(false);
  const [speed, setSpeed] = useState<(typeof SPEEDS)[number]>(1);
  const [kind, setKind] = useState(focus ? 'focus' : 'all');
  const [display, dispatch] = useReducer(updateBoardDisplay, { pinnedNodeId: null, showIds: false });
  const root = useRef<HTMLDivElement>(null);
  const feed = useRef<HTMLDivElement>(null);
  const activeRow = useRef<HTMLButtonElement>(null);
  const board = useRef<HTMLElement>(null);
  useFitScreen(root);
  useDragPan(board);

  const inClip = !!focus && safeIndex >= focus.start && safeIndex <= focus.end;
  // 只有一步的片段没什么可“放”的，播放键照常放整局。
  const clip = focus && focus.end > focus.start ? focus : null;
  const stopAt = clip && inClip ? clip.end : last;

  const select = useCallback(
    (position: number | undefined) => {
      if (position == null) return;
      setPlaying(false);
      onSelectStep(position);
    },
    [onSelectStep],
  );

  useEffect(() => {
    if (!playing) return;
    if (safeIndex >= stopAt) {
      setPlaying(false);
      return;
    }
    const delay = speed === 4 ? 220 : speed === 2 ? 450 : 900;
    const timer = window.setTimeout(() => onSelectStep(Math.min(last, safeIndex + 1)), delay);
    return () => window.clearTimeout(timer);
  }, [playing, speed, safeIndex, stopAt, last, onSelectStep]);

  // 换了一段（或者退出这一段），右边的步骤列表跟着换。
  useEffect(() => {
    setKind(focus ? 'focus' : 'all');
  }, [focus]);

  const roundFirst = useMemo(() => roundStarts(steps), [steps]);
  const rounds = useMemo(() => Array.from(roundFirst.keys()), [roundFirst]);
  const seats = useMemo(() => boardSeats(report), [report]);
  const monsterImages = useMemo(() => new Map((current?.monsters ?? []).map((monster) => [monster, monsterPortrait(monster)])), [current?.monsters]);
  const shownSteps = useMemo(
    () =>
      steps
        .map((step, position) => ({ step, position }))
        .filter(({ step, position }) =>
          kind === 'all'
            ? true
            : kind === 'focus'
              ? !focus || (position >= focus.start && position <= focus.end)
              : kind === 'economy'
                ? ['shop', 'transfer', 'star'].includes(step.kind)
                : stepText(step).kind === kind,
        ),
    [steps, kind, focus],
  );

  // 播放时让选中的那一步留在列表里看得见，但不带着整页一起滚。
  useEffect(() => {
    const list = feed.current;
    const row = activeRow.current;
    if (!list || !row) return;
    const area = list.getBoundingClientRect();
    const rect = row.getBoundingClientRect();
    if (rect.top < area.top || rect.bottom > area.bottom) list.scrollTop += rect.top - area.top;
  }, [safeIndex, shownSteps]);

  if (steps.length === 0 || !current) {
    return <p className="xs-look-empty xs-muted">本局回放未解析出逐步行动记录。</p>;
  }

  const { previousRound, nextRound, previousStep, nextStep, canPlay } = playbackTargets(roundFirst, current.round, safeIndex, steps.length);
  const atEnd = canPlay && nextStep == null;
  const replayClip = !!clip && (!inClip || safeIndex >= clip.end);
  const currentMoment = moments.find((moment) => moment.stepIndex === safeIndex && moment.precision === 'step');
  const share = canShare ? buildReplayShare(report, safeIndex, false, currentMoment?.kind) : null;
  /** 这一步在进度条上的位置，0 到 1。滑块方块宽 18px，两头各要让出一半。 */
  const along = (position: number) => (last > 0 ? position / last : 0);
  const actor = seats.get(current.actorPid);
  const text = stepText(current);
  // “回到开头”：正在看一段时回到这一段的第一步，否则回到整局第一步。
  const head = clip && inClip ? clip.start : 0;

  const togglePlay = () => {
    if (playing) {
      setPlaying(false);
      return;
    }
    if (replayClip) onSelectStep(clip!.start);
    else if (atEnd) onSelectStep(0);
    setPlaying(true);
  };
  const openMoment = (moment: ReplayMoment) => {
    dispatch({ type: 'follow' });
    onFocus(momentFocus(report, moment));
    select(moment.stepIndex);
  };

  return (
    <div className="xs-replay-view xs-replay-playback" ref={root}>
      <div className="xs-replay-left">
        {focus ? (
          <div className="xs-replay-clip" role="status">
            <span className="xs-dot" aria-hidden="true" />
            <span className="xs-row-main">
              <span>
                <span className="xs-muted">{inClip ? '正在查看这一段：' : '已离开这一段：'}</span>
                <b>{focus.title}</b>
                <span className="xs-replay-clip-range">{focusRange(focus)}</span>
              </span>
              {focus.detail && (
                <span className="xs-muted xs-small xs-replay-clip-detail" title={focus.detail}>
                  {focus.detail}
                </span>
              )}
            </span>
            <span className="xs-replay-actions">
              {!inClip && (
                <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={() => select(focus.keys[0] ?? focus.start)}>
                  回到这一段
                </button>
              )}
              <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={() => onFocus(null)}>
                查看整局
              </button>
            </span>
          </div>
        ) : (
          moments.length > 0 && (
            <div className="xs-replay-clip xs-replay-clip--idle">
              <span className="xs-muted">当前查看的是整局。只看某个名场面：</span>
              <select
                className="xs-select"
                aria-label="只看某个名场面"
                value=""
                onChange={(event) => {
                  const moment = moments.find((candidate) => candidate.kind === event.target.value);
                  if (moment) openMoment(moment);
                }}
              >
                <option value="" disabled>
                  选择名场面
                </option>
                {moments.map((moment) => (
                  <option key={moment.kind} value={moment.kind}>
                    第 {moment.round} 轮 {moment.title}
                  </option>
                ))}
              </select>
            </div>
          )
        )}

        <section className="xs-replay-board" aria-label="棋盘" ref={board}>
          <ReplayBoardCanvas
            board={report.board}
            display={display}
            dispatch={dispatch}
            seats={seats}
            monsterImages={monsterImages}
            current={current}
            prevStep={safeIndex > 0 ? steps[safeIndex - 1] : undefined}
          />
        </section>

        <section className="xs-replay-controls" aria-label="播放控制">
          <div className="xs-replay-scrub">
            <span className="xs-replay-scrub-track">
              {focus && (
                <span
                  className="xs-replay-scrub-clip"
                  style={{ left: `calc(9px + (100% - 18px) * ${along(focus.start)})`, width: `calc((100% - 18px) * ${along(focus.end) - along(focus.start)})` }}
                  aria-hidden="true"
                />
              )}
              <input
                className="xs-slider xs-replay-slider"
                type="range"
                style={{ '--xs-range-fill': `calc(9px + (100% - 18px) * ${along(safeIndex)})` } as CSSProperties}
                min={0}
                max={last}
                value={safeIndex}
                disabled={!canPlay}
                onChange={(event) => select(Number(event.target.value))}
                aria-label="拖动到指定步骤"
              />
            </span>
            <span className="xs-replay-position">
              第 {safeIndex + 1} / {steps.length} 步
            </span>
            <select className="xs-select" aria-label="跳转到指定轮次" value={current.round} onChange={(event) => select(roundFirst.get(Number(event.target.value)))}>
              {rounds.map((round) => (
                <option key={round} value={round}>
                  第 {round} 轮
                </option>
              ))}
            </select>
          </div>
          <div className="xs-replay-transport">
            <button
              type="button"
              className="xs-btn xs-btn--outline xs-btn--sm"
              aria-disabled={safeIndex === head || undefined}
              title={clip && inClip ? '回到这一段的第一步' : '回到整局的第一步'}
              onClick={() => select(head)}
            >
              <SkipBack size={14} aria-hidden="true" />
              回到开头
            </button>
            <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-disabled={previousRound == null || undefined} onClick={() => select(previousRound)}>
              <ChevronsLeft size={15} aria-hidden="true" />
              上一轮
            </button>
            <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-disabled={previousStep == null || undefined} onClick={() => select(previousStep)}>
              <ChevronLeft size={15} aria-hidden="true" />
              上一步
            </button>
            <button type="button" className="xs-btn xs-btn--primary xs-btn--sm xs-replay-play" aria-disabled={!canPlay || undefined} onClick={() => canPlay && togglePlay()}>
              {playing ? <Pause size={14} aria-hidden="true" /> : <Play size={14} aria-hidden="true" />}
              {playing ? '暂停' : clip ? (replayClip ? '重放这一段' : '播放这一段') : atEnd ? '从头播放' : '播放'}
            </button>
            <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-disabled={nextStep == null || undefined} onClick={() => select(nextStep)}>
              下一步
              <ChevronRight size={15} aria-hidden="true" />
            </button>
            <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-disabled={nextRound == null || undefined} onClick={() => select(nextRound)}>
              下一轮
              <ChevronsRight size={15} aria-hidden="true" />
            </button>
            <button
              type="button"
              className="xs-btn xs-btn--outline xs-btn--sm xs-replay-speed"
              aria-disabled={!canPlay || undefined}
              title="点击切换播放速度"
              onClick={() => canPlay && setSpeed(SPEEDS[(SPEEDS.indexOf(speed) + 1) % SPEEDS.length])}
            >
              {speed} 倍速
            </button>
          </div>
        </section>
      </div>

      <aside className="xs-replay-now">
        <section className="xs-replay-step-now" aria-label="当前步骤">
          <span className="xs-replay-step-now-icon" style={actor ? { borderColor: actor.color, color: actor.color } : undefined}>
            <KindIcon kind={text.kind} size={20} />
          </span>
          <span className="xs-row-main">
            <span className="xs-muted xs-small">
              {stepWhere(text.kind, current.round, safeIndex)}
              {focus?.keys.includes(safeIndex) && <span className="xs-tag xs-tag--plain xs-replay-inline-tag">这一段的关键步骤</span>}
            </span>
            <h2 className="xs-h-section">{text.title}</h2>
            {current.detail && <span className="xs-muted xs-small">{current.detail}</span>}
            {text.about && (
              <span className="xs-muted xs-small xs-replay-step-about" title={text.about}>
                {text.about}
              </span>
            )}
          </span>
          {share && (
            <CopyLink
              url={share.url}
              onCopy={() => setPlaying(false)}
              context={`第 ${safeIndex + 1} 步`}
              label={share.roundOnly ? '复制本轮链接' : '复制这一步的链接'}
            />
          )}
        </section>

        <TeamStates
          current={current}
          previous={safeIndex > 0 ? steps[safeIndex - 1] : undefined}
          seats={seats}
          monsterImages={monsterImages}
          onLocate={(node) => dispatch({ type: 'tile', id: node })}
        />

      </aside>

      <section className="xs-replay-feed-box" aria-labelledby="xs-replay-feed">
        <div className="xs-replay-section-head">
          <h2 className="xs-h-section" id="xs-replay-feed">
            步骤
          </h2>
          <select className="xs-select" aria-label="筛选步骤" value={kind} onChange={(event) => setKind(event.target.value)}>
            {focus && <option value="focus">只看这一段（{focus.end - focus.start + 1}）</option>}
            <option value="all">整局全部步骤（{steps.length}）</option>
            {KINDS.map(([id, text]) => (
              <option key={id} value={id}>
                {text}
              </option>
            ))}
          </select>
        </div>
        <div className="xs-replay-feed" ref={feed}>
          {shownSteps.map(({ step, position }) => (
            <StepRow
              key={position}
              step={step}
              position={position}
              isKey={!!focus && focus.keys.includes(position)}
              color={seats.get(step.actorPid)?.color}
              onSelect={select}
              activeRef={position === safeIndex ? activeRow : undefined}
            />
          ))}
          {!shownSteps.length && <span className="xs-muted xs-small">{emptyEventText(kind, report)}</span>}
        </div>
      </section>
    </div>
  );
}
