import { ChevronLeft, ChevronRight, ChevronsLeft, ChevronsRight, Pause, Play, SkipBack } from 'lucide-react';
import { memo, useCallback, useContext, useEffect, useLayoutEffect, useMemo, useRef, useState, type RefObject } from 'react';
import type { ReplayStep } from '../../shared/webCloudClient';
import { emptyEventText } from '../../pages/player/replay/replayBoard';
import { buildReplayShare } from '../../pages/player/replay/replayLink';
import type { ReplayMoment } from '../../pages/player/replay/replayMoments';
import { playbackTargets, roundStarts } from '../../pages/player/replay/replayNavigation';
import { Board, BoardLine } from './Board';
import { CastContext, type Actor } from './cast';
import { Face } from './Face';
import { focusRange, momentFocus, type ReplayFocus } from './focus';
import { CopyLink, type Report } from './parts';
import { sayer } from './say.ts';
import { KindIcon, TeamStates, stepWhere } from './States';
import { stepText } from './stepText';
import { Track } from './Track';
import { useMedia } from '../web/useMedia';

const SPEEDS = [1, 2, 4] as const;
const KINDS: Array<[string, string]> = [
  ['battle', '只看战斗'],
  ['economy', '商店、转账、升星'],
  ['chip', '选择筹码'],
  ['mission', '地图任务'],
  ['card', '出牌'],
  ['skill', '使用技能'],
  ['event', '事件与拼点'],
];

const StepRow = memo(function StepRow({
  step,
  position,
  isKey,
  title,
  actor,
  activeRef,
  onSelect,
}: {
  step: ReplayStep;
  position: number;
  isKey: boolean;
  title: string;
  /** 这一步是谁做的。轮次开始这类没有人的步骤没有。 */
  actor?: Actor;
  activeRef?: RefObject<HTMLButtonElement | null>;
  onSelect: (position: number) => void;
}) {
  const { kind } = stepText(step);
  return (
    <button
      ref={activeRef}
      type="button"
      className="xs-replay-step"
      data-kind={kind}
      aria-current={activeRef ? 'step' : undefined}
      title={`${stepWhere(kind, step.round, position)}\n${title}`}
      onClick={() => onSelect(position)}
    >
      <span className="xs-replay-step-icon">
        <KindIcon kind={kind} size={14} />
      </span>
      <span className="xs-replay-step-who">{actor && <Face of={actor} />}</span>
      <span className="xs-replay-step-title">{title}</span>
      {isKey && <span className="xs-tag xs-tag--plain xs-replay-inline-tag">关键</span>}
      <span className="xs-replay-step-no">{position + 1}</span>
    </button>
  );
});

/**
 * 让整个回看区正好占满一屏：棋盘、进度条、右边的状态都不用滚页面就能看到。
 * 高度 = 滚动区的高度 − 上面那排页签和提示占掉的。
 */
function fitScreen(element: HTMLElement) {
  const scroller = element.closest<HTMLElement>('.xs-shell-content') ?? document.documentElement;
  const tabs = element.closest('.xs-replay')?.querySelector<HTMLElement>('.xs-replay-tabs');
  const above = tabs ? element.getBoundingClientRect().top - tabs.getBoundingClientRect().top : 0;
  // 手机上底部那排导航会盖住一截，盖多高由外面的页面写。
  const under = parseFloat(getComputedStyle(element).getPropertyValue('--xs-replay-under')) || 0;
  element.style.setProperty('--xs-replay-stage-h', `${Math.max(430, scroller.clientHeight - above - under - 24)}px`);
}

function useFitScreen(root: RefObject<HTMLDivElement | null>) {
  useLayoutEffect(() => {
    const element = root.current;
    if (!element) return;
    // 启动器里是外壳中间那一块在滚，网页是整个窗口在滚。
    const scroller = element.closest<HTMLElement>('.xs-shell-content') ?? document.documentElement;
    const tabs = element.closest('.xs-replay')?.querySelector<HTMLElement>('.xs-replay-tabs');
    const whole = scroller === document.documentElement;
    const align = () => tabs?.scrollIntoView({ block: 'start' });
    // 窗口变大变小（比如点了最大化）以后，把回看区重新对齐到一屏里。
    // 不能只在“已经滚下来了”时才对齐：窗口变大的那一下页面会先变矮，滚动位置被浏览器归零。
    // 对齐要稍等一下再做：在尺寸回调里直接滚，浏览器这时还没按新高度排好版，滚不动。
    let timer = 0;
    if (whole) {
      // 手机上地址栏收起、展开也算窗口变了高度，这时不能动滚动位置，所以只认宽度。
      let { innerWidth: wide } = window;
      const resized = () => {
        fitScreen(element);
        if (window.innerWidth === wide) return;
        wide = window.innerWidth;
        window.clearTimeout(timer);
        timer = window.setTimeout(align, 0);
      };
      window.addEventListener('resize', resized);
      return () => {
        window.clearTimeout(timer);
        window.removeEventListener('resize', resized);
      };
    }
    const observer = new ResizeObserver(() => {
      fitScreen(element);
      window.clearTimeout(timer);
      timer = window.setTimeout(align, 0);
    });
    observer.observe(scroller);
    if (tabs) observer.observe(tabs);
    return () => {
      window.clearTimeout(timer);
      observer.disconnect();
    };
  }, [root]);
  // 上面的提示出现或收起以后，重新算一次。
  useLayoutEffect(() => {
    if (root.current) fitScreen(root.current);
  });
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
  const everyone = useContext(CastContext);
  const say = useMemo(() => sayer(everyone), [everyone]);
  /** 固定看着的那一格，和鼠标指着的那一格。 */
  const [pin, setPin] = useState<number | null>(null);
  const [hover, setHover] = useState<number | null>(null);
  /** 窗口不够宽时，步骤清单收在按钮后面。 */
  const [listing, setListing] = useState(false);
  const wide = useMedia('(min-width: 1500px)');
  const root = useRef<HTMLDivElement>(null);
  const feedBox = useRef<HTMLElement>(null);
  const feed = useRef<HTMLDivElement>(null);
  const activeRow = useRef<HTMLButtonElement>(null);
  useFitScreen(root);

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
  const kindCounts = useMemo(() => {
    const counts: Record<string, number> = { battle: 0, economy: 0, chip: 0, mission: 0, card: 0, skill: 0, event: 0 };
    for (const step of steps) {
      if (['shop', 'transfer', 'star'].includes(step.kind)) counts.economy++;
      const resolved = stepText(step).kind;
      if (Object.prototype.hasOwnProperty.call(counts, resolved)) counts[resolved]++;
    }
    return counts;
  }, [steps]);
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
  }, [safeIndex, shownSteps, listing, wide]);

  // 上下排的窄窗口里，状态和清单都在棋盘下面：点开清单时把它露出来，在下面点了哪一步、哪个人，再回到棋盘。
  const isBelow = useCallback((part: '.xs-replay-now' | '.xs-replay-feed-box') => {
    const [board, under] = ['.xs-replay-left', part].map((name) => root.current?.querySelector(name)?.getBoundingClientRect());
    return !!board && !!under && under.top >= board.bottom;
  }, []);
  const toBoard = useCallback(() => {
    root.current?.closest('.xs-replay')?.querySelector('.xs-replay-tabs')?.scrollIntoView({ block: 'start' });
  }, []);
  useEffect(() => {
    if (listing && isBelow('.xs-replay-feed-box')) feedBox.current?.scrollIntoView({ block: 'nearest' });
  }, [listing, isBelow]);
  const pick = useCallback(
    (position: number) => {
      select(position);
      if (isBelow('.xs-replay-feed-box')) toBoard();
    },
    [select, isBelow, toBoard],
  );
  const locate = useCallback(
    (node: number) => {
      setPin(node);
      if (isBelow('.xs-replay-now')) toBoard();
    },
    [isBelow, toBoard],
  );

  const togglePlayRef = useRef<(() => void) | null>(null);

  // 左右方向键走一步，空格播放/暂停。带着别的键按下时是浏览器自己的快捷键，不拦。
  useEffect(() => {
    const press = (event: KeyboardEvent) => {
      if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey || event.defaultPrevented || event.isComposing) return;
      // 弹窗和菜单开着时，按键是给它们的。启动器的弹窗不是 dialog 标签，要另外认。
      if (document.querySelector('.xs-dialog-backdrop, dialog[open], [role="menu"]')) return;
      const target = event.target as Element | null;
      if (target?.closest?.('input, select, textarea, [role="slider"]')) return;
      if (event.key === ' ' || event.code === 'Space') {
        if (target?.closest?.('button, a, [role="button"]')) return;
        if (!togglePlayRef.current) return;
        event.preventDefault();
        togglePlayRef.current();
        return;
      }
      const to = { ArrowRight: safeIndex + 1, ArrowLeft: safeIndex - 1, Home: 0, End: last }[event.key];
      if (event.key === 'Escape') setPin(null);
      if (to === undefined) return;
      event.preventDefault();
      if (to >= 0 && to <= last) select(to);
    };
    window.addEventListener('keydown', press);
    return () => window.removeEventListener('keydown', press);
  }, [safeIndex, last, select]);

  if (steps.length === 0 || !current) {
    togglePlayRef.current = null;
    return <p className="xs-replay-empty xs-muted">本局回放未解析出逐步行动记录。</p>;
  }

  const { previousRound, nextRound, previousStep, nextStep, canPlay } = playbackTargets(roundFirst, current.round, safeIndex, steps.length);
  const atEnd = canPlay && nextStep == null;
  const replayClip = !!clip && (!inClip || safeIndex >= clip.end);
  const currentMoment = moments.find((moment) => moment.stepIndex === safeIndex && moment.precision === 'step');
  const share = canShare ? buildReplayShare(report, safeIndex, false, currentMoment?.kind) : null;
  const actor = everyone.get(current.actorPid);
  const text = stepText(current);
  const detail = say.detail(current);
  const before = safeIndex > 0 ? steps[safeIndex - 1] : undefined;
  const actingNode = current.players.find(({ pid }) => pid === current.actorPid)?.node;
  // “回到开头”：正在看一段时回到这一段的第一步，否则回到整局第一步。
  const head = clip && inClip ? clip.start : 0;

  const togglePlay = () => {
    if (!canPlay) return;
    if (playing) {
      setPlaying(false);
      return;
    }
    if (replayClip) onSelectStep(clip!.start);
    else if (atEnd) onSelectStep(0);
    setPlaying(true);
  };
  togglePlayRef.current = canPlay ? togglePlay : null;
  const openMoment = (moment: ReplayMoment) => {
    setPin(null);
    onFocus(momentFocus(report, moment));
    select(moment.stepIndex);
  };

  const listKey = (
    <button type="button" className="xs-btn xs-btn--outline xs-btn--sm xs-replay-listing" aria-pressed={listing} onClick={() => setListing((on) => !on)}>
      步骤清单
    </button>
  );

  return (
    <div className="xs-replay-view xs-replay-playback" data-listing={listing || undefined} ref={root}>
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
              {listKey}
            </span>
          </div>
        ) : (
          moments.length > 0 ? (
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
              {listKey}
            </div>
          ) : (
            <div className="xs-replay-clip xs-replay-clip--idle xs-replay-listing">{listKey}</div>
          )
        )}

        <section className="xs-replay-board" aria-label="棋盘">
          <Board report={report} step={current} before={before} stepIndex={safeIndex} speed={speed} pin={pin} onPin={setPin} onHover={setHover} />
          <BoardLine report={report} step={current} node={hover ?? pin ?? actingNode} pinned={pin != null && (hover ?? pin) === pin} onFree={() => setPin(null)}>
            <span className="xs-replay-position">
              第 {safeIndex + 1} / {steps.length} 步
            </span>
          </BoardLine>
        </section>

        <section className="xs-replay-controls" aria-label="播放控制">
          <Track steps={steps} rounds={rounds} starts={roundFirst} moments={moments} stepIndex={safeIndex} focus={focus} say={say} onSelect={select} />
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
          <span className="xs-replay-step-now-icon">
            <KindIcon kind={text.kind} size={20} />
          </span>
          <span className="xs-row-main">
            <span className="xs-muted xs-small xs-replay-step-where">
              {stepWhere(text.kind, current.round, safeIndex)}
              {focus?.keys.includes(safeIndex) && <span className="xs-tag xs-tag--plain xs-replay-inline-tag">这一段的关键步骤</span>}
            </span>
            <h2 className="xs-h-section">
              {actor && <Face of={actor} />}
              {say.title(current)}
            </h2>
            {detail && <span className="xs-muted xs-small">{detail}</span>}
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
          previous={before}
          onLocate={locate}
        />
      </aside>

      <section className="xs-replay-feed-box" data-open={listing || undefined} aria-labelledby="xs-replay-feed" ref={feedBox}>
        <div className="xs-replay-section-head">
          <h2 className="xs-h-section" id="xs-replay-feed">
            步骤
          </h2>
          <select className="xs-select" aria-label="筛选步骤" value={kind} onChange={(event) => setKind(event.target.value)}>
            {focus && <option value="focus">只看这一段（{focus.end - focus.start + 1}）</option>}
            <option value="all">整局全部步骤（{steps.length}）</option>
            {KINDS.map(([id, text]) => (
              <option key={id} value={id}>
                {text}（{kindCounts[id] ?? 0}）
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
              title={say.title(step)}
              actor={everyone.get(step.actorPid)}
              onSelect={pick}
              activeRef={position === safeIndex ? activeRow : undefined}
            />
          ))}
          {!shownSteps.length && <span className="xs-muted xs-small">{emptyEventText(kind, report).replace('数据总览', '“总览”')}</span>}
        </div>
      </section>
    </div>
  );
}
