import React, { useCallback, useEffect, useMemo, useReducer, useRef, useState } from 'react';
import {
  ChevronLeft,
  ChevronRight,
  ChevronsLeft,
  ChevronsRight,
  Pause,
  Play,
  Shield,
  Skull,
  Swords,
} from 'lucide-react';
import type { ReplayAnalysisReport, ReplayStep } from '../../../shared/webCloudClient';
import { GameImage } from '../LibraryUI';
import {
  heroDisplayName,
  heroImageKey,
  lookupCard,
  lookupChip,
  stepKindMeta,
} from './replayShared';
import { ReplayBoardCanvas } from './ReplayBoardCanvas';
import { boardSeats, emptyEventText, monsterPortrait } from './replayBoard';
import { ReplayMomentBar } from './ReplayMomentsPanel';
import type { ReplayMoment } from './replayMoments';
import { playbackTargets, roundStarts, updateBoardDisplay } from './replayNavigation';

const failedHudMonsterIcons = new Set<string>();

const StepRow = React.memo(function StepRow({ step, position, activeRef, onSelect }: {
  step: ReplayStep;
  position: number;
  activeRef?: React.RefObject<HTMLButtonElement | null>;
  onSelect: (position: number) => void;
}) {
  const km = stepKindMeta(step.kind);
  return (
    <button
      ref={activeRef}
      type="button"
      aria-current={activeRef ? 'step' : undefined}
      className={'replay-step-row' + (activeRef ? ' active' : '')}
      onClick={() => onSelect(position)}
    >
      <span style={{ display: 'flex', justifyContent: 'space-between', gap: 8 }}>
        <span className={'replay-badge ' + km.tone}>{km.label}</span>
        <span style={{ fontSize: 11, color: 'var(--text-muted)' }}>
          R{step.round} · #{position + 1}
        </span>
      </span>
      <strong>{step.title}</strong>
    </button>
  );
});

export interface ReplayBoardViewProps {
  report: ReplayAnalysisReport;
  moments: ReplayMoment[];
  canShare: boolean;
  stepIndex: number;
  onSelectStep: (idx: number) => void;
}

export const ReplayBoardView: React.FC<ReplayBoardViewProps> = ({
  report,
  moments,
  canShare,
  stepIndex,
  onSelectStep,
}) => {
  const steps = report.steps || [];
  const safeIndex = Math.max(0, Math.min(steps.length - 1, stepIndex));
  const current: ReplayStep | undefined = steps[safeIndex];
  const [playing, setPlaying] = useState(false);
  const [speed, setSpeed] = useState<1 | 2 | 4>(1);
  const [kindFilter, setKindFilter] = useState<string>('all');
  const [display, dispatch] = useReducer(updateBoardDisplay, { pinnedNodeId: null, showIds: false });
  const feed = useRef<HTMLDivElement>(null);
  const activeRow = useRef<HTMLButtonElement>(null);
  const controls = useRef<HTMLElement>(null);
  const select = useCallback((position: number | undefined) => {
    if (position == null) return;
    setPlaying(false);
    onSelectStep(position);
  }, [onSelectStep]);

  useEffect(() => {
    if (!playing) return;
    if (safeIndex >= steps.length - 1) {
      setPlaying(false);
      return;
    }
    const ms = speed === 4 ? 220 : speed === 2 ? 450 : 900;
    const id = window.setTimeout(() => {
      onSelectStep(Math.min(steps.length - 1, safeIndex + 1));
    }, ms);
    return () => window.clearTimeout(id);
  }, [playing, speed, safeIndex, steps.length, onSelectStep]);

  const roundFirstIndex = useMemo(() => roundStarts(steps), [steps]);

  const rounds = useMemo(() => Array.from(roundFirstIndex.keys()), [roundFirstIndex]);

  const seats = useMemo(() => boardSeats(report), [report]);
  const monsterImages = useMemo(() => new Map(
    (current?.monsters ?? []).map(m => [m, monsterPortrait(m)]),
  ), [current?.monsters]);

  const filteredSteps = useMemo(() => steps.map((step, position) => ({ step, position }))
    .filter(({ step }) => kindFilter === 'all' || (kindFilter === 'economy'
      ? ['shop', 'transfer', 'star'].includes(step.kind)
      : step.kind === kindFilter)), [steps, kindFilter]);

  useEffect(() => {
    // Keep the selected event in view without scrolling the surrounding page during playback.
    const list = feed.current;
    const row = activeRow.current;
    if (!list || !row) return;
    const area = list.getBoundingClientRect();
    const rect = row.getBoundingClientRect();
    if (rect.top < area.top || rect.bottom > area.bottom) list.scrollTop += rect.top - area.top;
  }, [safeIndex, filteredSteps]);

  useEffect(() => {
    // Reveal the jump inside each strip, without moving the tabs or link notice.
    const active = controls.current?.querySelectorAll<HTMLElement>(
      '.replay-round-list .active, .replay-moment-heading .active',
    );
    active?.forEach(button => {
      const strip = button.parentElement;
      if (!strip?.clientWidth || strip.scrollWidth <= strip.clientWidth) return;
      const area = strip.getBoundingClientRect();
      const rect = button.getBoundingClientRect();
      if (rect.left < area.left) strip.scrollLeft += rect.left - area.left;
      else if (rect.right > area.right) strip.scrollLeft += rect.right - area.right;
    });
  }, [safeIndex]);

  if (steps.length === 0 || !current) {
    return (
      <section className="panel">
        <p style={{ color: 'var(--text-secondary)', fontSize: 13.5 }}>
          该回放未解析出逐轮行动序列。
        </p>
      </section>
    );
  }

  const currentMeta = stepKindMeta(current.kind);
  const { previousRound, nextRound, previousStep, nextStep, canPlay } =
    playbackTargets(roundFirstIndex, current.round, safeIndex, steps.length);
  const restart = canPlay && nextStep == null;

  return (
    <div className="replay-playback">
      <section ref={controls} className="panel replay-playback-controls">
        <ReplayMomentBar report={report} moments={moments} canShare={canShare} stepIndex={safeIndex}
          onPause={() => setPlaying(false)}
          onJump={(position) => {
            dispatch({ type: 'follow' });
            setKindFilter('all');
            select(position);
          }} />
        <div className="replay-playback-toolbar">
          <div className="replay-playback-actions">
            <button type="button" className="btn btn-sm" disabled={previousRound == null}
              onClick={() => select(previousRound)} title="上一轮" aria-label="上一轮">
              <ChevronsLeft size={14} />
              <span>上一轮</span>
            </button>
            <button
              type="button"
              className="btn btn-sm"
              disabled={previousStep == null}
              onClick={() => select(previousStep)}
              title="上一步"
              aria-label="上一步"
            >
              <ChevronLeft size={14} />
              <span>上一步</span>
            </button>
            <button
              type="button"
              className="btn btn-primary btn-sm"
              disabled={!canPlay}
              onClick={() => {
                if (!playing && restart) onSelectStep(0);
                setPlaying(!playing);
              }}
            >
              {playing ? <Pause size={14} /> : <Play size={14} />}
              <span>{playing ? '暂停' : restart ? '重播' : '播放'}</span>
            </button>
            <button
              type="button"
              className="btn btn-sm"
              disabled={nextStep == null}
              onClick={() => select(nextStep)}
              title="下一步"
              aria-label="下一步"
            >
              <span>下一步</span>
              <ChevronRight size={14} />
            </button>
            <button type="button" className="btn btn-sm" disabled={nextRound == null}
              onClick={() => select(nextRound)} title="下一轮" aria-label="下一轮">
              <span>下一轮</span>
              <ChevronsRight size={14} />
            </button>
          </div>

          <div className="replay-playback-position">
            <div className="replay-pill-tabs">
              {([1, 2, 4] as const).map((spd) => (
                <button
                  key={spd}
                  type="button"
                  disabled={!canPlay}
                  aria-pressed={speed === spd}
                  className={`replay-pill-tab${speed === spd ? ' active' : ''}`}
                  onClick={() => setSpeed(spd)}
                >
                  {spd}x
                </button>
              ))}
            </div>
            <select className="replay-select replay-round-select" value="" aria-label={`跳转轮次，当前第 ${current.round} 轮`}
              onChange={event => select(roundFirstIndex.get(Number(event.target.value)))}>
              <option value="" disabled>R{current.round}</option>
              {rounds.map(r => <option value={r} key={r}>第 {r} 轮</option>)}
            </select>
            <span>
              <span className="replay-round-number">第 {current.round} 轮 · </span>
              步 {safeIndex + 1} / {steps.length}
            </span>
          </div>
        </div>

        <input
          type="range"
          min={0}
          max={steps.length - 1}
          value={safeIndex}
          disabled={!canPlay}
          onChange={(e) => select(Number(e.target.value))}
          aria-label="回放步进滑块"
          style={{ width: '100%', accentColor: '#10b981' }}
        />

        <div className="replay-pill-tabs replay-round-list" role="group" aria-label="跳转轮次">
          {rounds.map((r) => (
            <button
              key={r}
              type="button"
              className={`replay-pill-tab${current.round === r ? ' active' : ''}`}
              aria-pressed={current.round === r}
              onClick={() => select(roundFirstIndex.get(r))}
            >
              R{r}
            </button>
          ))}
        </div>
      </section>

      <div className="replay-board-layout">
        <section className="panel replay-board-card">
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

        <div style={{ display: 'grid', gap: 14, minWidth: 0 }}>
          <section className="panel" style={{ display: 'grid', gap: 8 }}>
            <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 8 }}>
              <span className={`replay-badge ${currentMeta.tone}`}>{currentMeta.label}</span>
              <span style={{ fontSize: 12, color: 'var(--text-secondary)' }}>
                第 {current.round} 轮 · #{safeIndex + 1}
              </span>
            </div>
            <strong style={{ fontSize: 15 }}>{current.title}</strong>
            {current.detail && (
              <p style={{ fontSize: 12.5, color: 'var(--text-secondary)', margin: 0, lineHeight: 1.5 }}>
                {current.detail}
              </p>
            )}
          </section>

          <section className="panel" style={{ display: 'grid', gap: 10 }}>
            <strong style={{ fontSize: 14 }}>当前步骤的角色状态与手牌</strong>
            {(current.players || []).map(sp => {
              const { player: meta, label, color } = seats.get(sp.pid)!;
              const hpPct = sp.maxHp > 0 ? Math.max(0, Math.min(100, (sp.hp / sp.maxHp) * 100)) : 0;
              return (
                <div
                  key={`hud-${sp.pid}`}
                  style={{
                    border: `1px solid ${current.actorPid === sp.pid ? color : 'var(--border-color)'}`,
                    borderRadius: 10,
                    padding: '10px 12px',
                    background: 'var(--bg-input)',
                  }}
                >
                  <div style={{ display: 'flex', alignItems: 'center', gap: '6px 10px', justifyContent: 'space-between', flexWrap: 'wrap' }}>
                    <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
                      <div className="replay-hud-avatar">
                        {meta && (
                          <GameImage asset={heroImageKey(meta.heroId, `hud:${sp.pid}`)} name={heroDisplayName(meta)} className="portrait" />
                        )}
                      </div>
                      <strong style={{ fontSize: 13 }}>
                        <span style={{ color }}>{label}</span> {meta ? heroDisplayName(meta) : '结算未收录'}
                      </strong>
                    </div>
                    <div style={{ fontSize: 12, fontVariantNumeric: 'tabular-nums', color: 'var(--text-secondary)' }}>
                      格#{sp.node} · ★{sp.stars} · {sp.gold}币 ·{' '}
                      <Swords size={11} style={{ verticalAlign: 'middle' }} /> {sp.atk} /{' '}
                      <Shield size={11} style={{ verticalAlign: 'middle' }} /> {sp.def}
                    </div>
                  </div>

                  <div style={{ display: 'flex', alignItems: 'center', gap: 8, marginTop: 6 }}>
                    <div style={{ flex: 1, height: 5, borderRadius: 99, background: 'var(--border-color)', overflow: 'hidden' }}>
                      <div style={{ width: `${hpPct}%`, height: '100%', background: sp.hp <= 0 ? '#94a3b8' : '#10b981' }} />
                    </div>
                    <span style={{ fontSize: 11, fontVariantNumeric: 'tabular-nums' }}>
                      HP {sp.hp}/{sp.maxHp}
                    </span>
                  </div>

                  {sp.cards.length > 0 && (
                    <div className="replay-card-chip-list">
                      {sp.cards.map((cid, ci) => {
                        const card = lookupCard(cid);
                        return (
                          <span
                            key={`${cid}-${ci}`}
                            className="replay-hand-pill"
                            title={card.description || card.name}
                          >
                            {card.name}
                          </span>
                        );
                      })}
                    </div>
                  )}

                  {sp.relics.length > 0 && (
                    <div style={{ fontSize: 11, color: 'var(--text-muted)', marginTop: 5 }}>
                      此步筹码记录：{sp.relics.map((rid) => lookupChip(rid).name).join(' · ')}
                    </div>
                  )}
                </div>
              );
            })}

            {current.monsters.length > 0 && (
              <div style={{ display: 'grid', gap: 6, marginTop: 4 }}>
                <strong style={{ fontSize: 13, display: 'flex', alignItems: 'center', gap: 6 }}>
                  <Skull size={14} color="#ef4444" />
                  <span>场上怪物 ({current.monsters.length})</span>
                </strong>
                {current.monsters.map((m, i) => (
                  <div
                    key={`m-${m.id}-${i}`}
                    style={{
                      display: 'flex',
                      alignItems: 'center',
                      gap: 6,
                      flexWrap: 'wrap',
                      fontSize: 12,
                      padding: '6px 10px',
                      borderRadius: 8,
                      border: '1px solid var(--border-color)',
                      background: 'var(--bg-input)',
                    }}
                  >
                    {monsterImages.get(m) && !failedHudMonsterIcons.has(monsterImages.get(m)!) && (
                      <img key={monsterImages.get(m)} src={monsterImages.get(m)} width={26} height={26} alt=""
                        style={{ imageRendering: 'pixelated' }} onError={e => {
                          failedHudMonsterIcons.add(monsterImages.get(m)!);
                          e.currentTarget.hidden = true;
                        }} />
                    )}
                    <span style={{ overflowWrap: 'anywhere' }}>
                      {m.isBoss && <strong style={{ color: '#ef4444', marginRight: 5 }}>[BOSS]</strong>}
                      {m.name} · 格#{m.node}
                    </span>
                    <span style={{ fontVariantNumeric: 'tabular-nums', marginLeft: 'auto' }}>
                      HP {m.hp}/{m.maxHp}
                    </span>
                  </div>
                ))}
              </div>
            )}
          </section>

          <section className="panel" style={{ display: 'grid', gap: 10 }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', gap: 8, alignItems: 'center', flexWrap: 'wrap' }}>
              <strong style={{ fontSize: 14 }}>对局事件轴</strong>
              <select
                className="replay-select"
                aria-label="筛选对局事件"
                value={kindFilter}
                onChange={(e) => setKindFilter(e.target.value)}
                style={{ padding: '4px 8px', fontSize: 12 }}
              >
                <option value="all">全部事件 ({steps.length})</option>
                <option value="battle">仅战斗</option>
                <option value="economy">商店 / 转账 / 升星</option>
                <option value="chip">筹码选择</option>
                <option value="mission">地图任务</option>
                <option value="skill">技能</option>
                <option value="card">出牌</option>
              </select>
            </div>
            <div className="replay-step-feed" ref={feed}>
              {filteredSteps.map(({ step, position }) => (
                <StepRow key={position} step={step} position={position} onSelect={select}
                  activeRef={position === safeIndex ? activeRow : undefined} />
              ))}
              {!filteredSteps.length && <span>{emptyEventText(kindFilter, report)}</span>}
            </div>
          </section>
        </div>
      </div>
    </div>
  );
};
