import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import type { ReplayHistoryRecord } from '../../pages/player/replay/replayHistory';
import type { ReplayMoment } from '../../pages/player/replay/replayMoments';
import { formatDuration, replayOutcome, replayReportPerspective, replayRoundLabel } from '../../pages/player/replay/replayShared';
import { Choice, Swap } from '../launcher/controls';
import { Mark } from '../launcher/Glyph';
import { MutatorStrip } from '../web/figures/Mutator';
import { CastContext, castOf } from './cast';
import { Economy } from './Economy';
import { ChipsView, ExportView } from './Extras';
import type { ReplayFocus } from './focus';
import { Overview } from './Overview';
import { withNames } from './names.ts';
import { CopyLink, NoteInput, useReveal, type Report, type ReplayView } from './parts';
import { Playback } from './Playback';
import { sayer } from './say.ts';
import { plain } from './stepText';
import './replay.css';

const VIEWS: Array<[ReplayView, string]> = [
  ['overview', '总览'],
  ['economy', '经济与转账'],
  ['board', '逐步回看'],
  ['chips', '筹码'],
  ['export', '导出'],
];

/** 从哪一步看起。index 是空的，就是没有指定，先看总览。 */
export interface Start {
  index: number | null;
  focus: ReplayFocus | null;
  notice: string;
}

/** 打开着的一局：上面是标题和五个页签，下面整页铺开。网页和启动器共用。 */
export function Match({
  report, moments, start, startKey, shareUrl, entry, recent, issue, error, hint, back, onFavorite, onNote,
}: {
  report: Report;
  moments: ReplayMoment[];
  start: Start;
  /** 换了一局，或者换到了另一步的链接，它就变：正在看的位置要重新定。 */
  startKey: string;
  shareUrl: string | null;
  /** 这一局在本机记录里的那一条。从分享的链接进来的没有。 */
  entry?: ReplayHistoryRecord;
  recent: boolean;
  issue: string;
  error: string;
  /** 正看着一局时外面有话要说，比如又拖了一个文件进来。每次给一份新的，就再说一次。 */
  hint?: { words: string } | null;
  /** 标题上面那一行：返回哪里。启动器的返回键在窗口左上角，不用写。 */
  back?: ReactNode;
  onFavorite: (item: ReplayHistoryRecord) => void;
  onNote: (item: ReplayHistoryRecord, value: string, original: string) => boolean;
}) {
  const tabs = useRef<HTMLDivElement>(null);
  const cast = useMemo(() => castOf(report), [report]);
  const [view, setView] = useState<ReplayView>(start.index === null ? 'overview' : 'board');
  const [stepIndex, setStepIndex] = useState(start.index ?? 0);
  const [focus, setFocus] = useState<ReplayFocus | null>(start.focus);
  const [notice, setNotice] = useState(start.notice);
  const [placed, setPlaced] = useState(startKey);
  if (placed !== startKey) {
    setPlaced(startKey);
    setView(start.index === null ? 'overview' : 'board');
    setStepIndex(start.index ?? 0);
    setFocus(start.focus);
    setNotice(start.notice);
  }
  /** 外面说的话，和“看的是哪一步”分开放：播放时一步步往下走，它也留着，关掉或者换了页签才收起。 */
  const [heard, setHeard] = useState(hint);
  const [told, setTold] = useState<typeof hint>(null);
  if (heard !== hint) {
    setHeard(hint);
    setTold(hint);
  }
  const toldAt = useReveal<HTMLDivElement>(told);

  const selectStep = useCallback((index: number) => {
    setNotice('');
    setStepIndex(Math.max(0, index));
  }, []);
  const jump = useCallback((index: number, next: ReplayFocus | null = null) => {
    setNotice('');
    setTold(null);
    setStepIndex(Math.max(0, index));
    setFocus(next);
    setView('board');
    tabs.current?.focus({ preventScroll: true });
  }, []);

  // 从某一步的链接进来：键盘接着从页签往下走。
  useEffect(() => {
    if (start.index !== null) tabs.current?.focus({ preventScroll: true });
    // 只在重新定位时。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [startKey]);

  // “逐步回看”占满一屏。进到这一页时把那排页签顶到最上面，棋盘和进度条才都在屏幕里。
  useEffect(() => {
    if (view === 'board') tabs.current?.scrollIntoView({ block: 'start' });
  }, [view, focus]);

  const { meta } = report;
  return (
    <CastContext value={cast}>
      <div className="xs-replay">
        <header className="xs-replay-head">
          {back}
          <h1 className="xs-h-page">{[meta.mapName, meta.difficultyName, replayRoundLabel(meta.rounds), sayer(cast).words(replayOutcome(report).label)].filter(Boolean).join('，')}。</h1>
          <p className="xs-muted">
            {plain(withNames(replayReportPerspective(report), report.players))}，用时 {formatDuration(meta.durationSec)}，{meta.roomMode}，版本 {meta.version}，对局编号 {report.replayId}。共 {report.steps.length} 步
            {report.battles && report.battles.length > 0 ? `（含 ${report.battles.length} 场战斗）` : ''}、{report.chipEvents.length} 次筹码选择。
          </p>
          {meta.mutators && meta.mutators.length > 0 && (
            <MutatorStrip ids={meta.mutators} label="本局畸变" />
          )}
          <div className="xs-replay-headbar xs-replay-noprint">
            {shareUrl ? <CopyLink key={shareUrl} url={shareUrl} context="本局" label="复制本局链接" /> : <span className="xs-muted xs-small">这一局没有可分享的链接。</span>}
            {entry && (
              <>
                <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-pressed={entry.favorite} onClick={() => onFavorite(entry)}>
                  <Mark name="star" />
                  <Swap words={['收藏本局', '已收藏']} now={entry.favorite ? '已收藏' : '收藏本局'} />
                </button>
                <NoteInput key={entry.key} current item={entry} recent={recent} save={(_, value, original) => onNote(entry, value, original)} />
              </>
            )}
          </div>
          {[issue, error && `解析失败：${error}`].filter(Boolean).map((words) => (
            <p key={words} className="xs-note xs-replay-note-box xs-replay-noprint" role="alert">
              {words}
            </p>
          ))}
        </header>

        <div className="xs-replay-tabs xs-replay-noprint" ref={tabs} tabIndex={-1}>
          <Choice
            label="查看本局的哪一部分"
            value={view}
            options={VIEWS}
            onChange={(next) => {
              setNotice('');
              setTold(null);
              setView(next);
            }}
          />
          <span className="xs-muted xs-small">部分地图规则和卡牌效果记录不全，请以游戏内回放为准。</span>
        </div>
        {told && (
          <div className="xs-note xs-replay-note-box xs-replay-heard xs-replay-noprint" role="status" ref={toldAt}>
            <span>{told.words}</span>
            <button
              type="button"
              className="xs-link"
              onClick={() => {
                setTold(null);
                tabs.current?.focus({ preventScroll: true });
              }}
            >
              关闭
            </button>
          </div>
        )}
        {notice && (
          <p className="xs-note xs-replay-note-box xs-replay-noprint" role="status">
            {notice}
          </p>
        )}

        {view === 'overview' && <Overview report={report} moments={moments} canShare={Boolean(shareUrl)} onJump={jump} />}
        {view === 'economy' && <Economy report={report} onJump={jump} />}
        {view === 'board' && (
          <Playback key={startKey} report={report} moments={moments} canShare={Boolean(shareUrl)} stepIndex={stepIndex} onSelectStep={selectStep} focus={focus} onFocus={setFocus} />
        )}
        {view === 'chips' && <ChipsView report={report} onJump={jump} />}
        {view === 'export' && <ExportView report={report} />}
      </div>
    </CastContext>
  );
}
