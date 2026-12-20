import { useEffect, useRef, useState } from 'react';
import { ArrowDown, ArrowUpRight, Check, Coins, Crown, Flag, HandCoins, Link2, Sparkles, Swords, Users, Zap } from 'lucide-react';
import type { ReplayAnalysisReport } from '../../../shared/webCloudClient';
import { hasCompleteRoster } from '../../../shared/replayEvidence';
import { GameImage } from '../LibraryUI';
import { heroImageKey, isCooperativeReplay, replayActor, replayMode } from './replayShared';
import { buildReplayShare } from './replayLink';
import { replayRoundPositionLabel } from './replayNavigation';
import { cooperativeContributions, unplacedHit, momentBreakdown, momentParticipants, type ReplayMoment } from './replayMoments';
import './replayMoments.css';

const icons = {
  comeback: Crown, multi: Swords, turning: Flag, economy: Coins, damage: Zap, burst: Zap,
  support: HandCoins, teamDamage: Users, teamEconomy: Coins, teamBurst: Zap,
};

export function CopyReplayLink({ url, label, context, onCopy }: {
  url: string; label: string; context: string; onCopy?: () => void;
}) {
  const [feedback, setFeedback] = useState<{ url: string; status: 'copied' | 'manual' }>();
  const status = feedback?.url === url ? feedback.status : 'idle';
  const revision = useRef(0);
  useEffect(() => () => { revision.current++; }, [url]);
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

  return <div className="replay-copy">
    <button className="replay-copy-btn" type="button" onClick={copy} aria-label={context + '，' + label}
      title="链接包含对局编号，持有者可查看整局公开回放">
      {status === 'copied' ? <Check size={14} /> : <Link2 size={14} />}
      <span role="status">{status === 'copied' ? '已复制' : label}</span>
    </button>
    {status === 'manual' && <input readOnly aria-label="请手动复制回放链接" value={url}
      onFocus={e => e.currentTarget.select()} onClick={e => e.currentTarget.select()} autoFocus />}
  </div>;
}

interface MomentsProps {
  report: ReplayAnalysisReport;
  moments: ReplayMoment[];
  canShare: boolean;
  onJump: (step: number) => void;
}

function MomentBody({ moment: m, report }: { moment: ReplayMoment; report: ReplayAnalysisReport }) {
  const { player, funding } = m;
  const face = (p: ReplayAnalysisReport['players'][number]) =>
    <GameImage key={p.id} asset={heroImageKey(p.heroId, m.kind + m.round + p.slot)} name="" className="replay-moment-face" />;
  if (funding && player) {
    return <span className="replay-moment-route">
      <span className="replay-moment-body">
        {face(player)}
        <span><b>{replayActor(player, report.players)}</b>{funding.paid}</span>
      </span>
      <ArrowDown size={15} aria-hidden="true" />
      {funding.recipients.map(({ player: to, upgrades }) => (
        <span key={to.id} className="replay-moment-body">
          {face(to)}
          <span>
            <b>{replayActor(to, report.players)}</b>
            {upgrades.map(({ round, stars }) => <span key={stars}>第 {round} 轮升到 {stars} 星</span>)}
          </span>
        </span>
      ))}
    </span>;
  }
  const rows = momentBreakdown(m, report.players);
  if (rows.length) {
    return <span className="replay-moment-stats">
      <strong>{m.detail}{m.kind === 'turning' && ' · 任务伤害'}</strong>
      <span className="replay-moment-rows">
        {rows.map(({ player: p, name, value }) => <span className="replay-moment-member" key={p.id}>
          {face(p)}
          <span>{name}</span>
          <b>{value}</b>
        </span>)}
      </span>
    </span>;
  }
  const names = momentParticipants(m, report.players);
  return <span className="replay-moment-body">
    {player && face(player)}
    {m.participants && <span className="replay-moment-group" aria-hidden="true">{m.participants.map(face)}</span>}
    <span>
      {names && <b>{names}</b>}
      <span>{m.detail}</span>
    </span>
  </span>;
}

export function ReplayMomentsPanel({ report, moments, canShare, onJump }: MomentsProps) {
  const cooperative = isCooperativeReplay(report.meta.modeId, report.players.length);
  const complete = hasCompleteRoster(report);
  const mode = replayMode(report.meta.modeId, report.players.length);
  const heading = !complete ? '已记录成员名场面' : cooperative ? '团队名场面' : mode === 'pvp' ? '竞技名场面' : '本局名场面';
  const settlement = cooperativeContributions(report);
  const hit = !complete || cooperative || moments.some(m => m.kind === 'damage') ? undefined : unplacedHit(report);
  return <section className="replay-moments no-print" aria-label="本局名场面">
    <div className="replay-moment-heading">
      <h3><Sparkles size={17} />{heading}</h3>
      {moments.length > 0 && <span>点击查看棋盘 · 按轮统计的片段从本轮首条记录开始</span>}
    </div>
    {moments.length > 0 ? <div className="replay-moment-list">
      {moments.map(m => {
        const Icon = icons[m.kind];
        const share = canShare ? buildReplayShare(report, m.stepIndex, m.precision === 'round', m.kind) : null;
        const position = `第 ${m.round} 轮 · ${m.precision === 'step' ? '第 ' + (m.stepIndex + 1) + ' 步' : replayRoundPositionLabel(report.steps[m.stepIndex])}`;
        return <article className={`replay-moment is-${m.kind}`} key={m.kind}>
          <button type="button" className="replay-moment-open" onClick={() => onJump(m.stepIndex)}>
            <span className="replay-moment-top"><Icon size={16} /><strong>{m.title}</strong><ArrowUpRight size={15} /></span>
            <MomentBody moment={m} report={report} />
            <span className="replay-moment-position">{m.series ? '从' + position + '回看' : position}</span>
          </button>
          {share && <CopyReplayLink url={share.url} context={m.title + '，' + position}
            label={share.roundOnly ? '复制本轮链接' : '复制链接'} />}
        </article>;
      })}
    </div> : <p>这局缺少可定位的关键事件，可在下方查看结算数据。</p>}
    {settlement.length > 0 && <div className="replay-coop-settlement">
      <strong>{complete ? '整局贡献' : '已记录成员贡献'}</strong>
      {settlement.map(note => <span key={note}>{note}</span>)}
    </div>}
    {hit && <p>单次最高伤害 · {replayActor(hit.player, report.players)} {hit.value} 点，结算数据无法确定发生轮次。</p>}
  </section>;
}

export function ReplayMomentBar({ report, moments, canShare, onJump, stepIndex, onPause }: MomentsProps & {
  stepIndex: number; onPause: () => void;
}) {
  const currentMoment = moments.find(m => m.stepIndex === stepIndex && m.precision === 'step');
  const share = canShare ? buildReplayShare(report, stepIndex, false, currentMoment?.kind) : null;
  const captions = new Map<number, string[]>();
  const buttons = moments.map(m => {
    const who = momentParticipants(m, report.players);
    const position = m.precision === 'round' ? `（第 ${m.round} 轮 · ${replayRoundPositionLabel(report.steps[m.stepIndex])}）` : '';
    const text = (m.breakdown ? [m.detail, who] : [who, m.detail]).filter(Boolean).join(' · ') + position;
    captions.set(m.stepIndex, [...(captions.get(m.stepIndex) || []), text]);
    return { m, text };
  });
  if (!moments.length && !share) return null;
  return <div className="replay-moment-bar no-print">
    <div className="replay-moment-heading">
      {moments.length > 0 && <div className="replay-pill-tabs" role="group" aria-label="跳转到名场面">
        {buttons.map(({ m, text }) => <button key={m.kind} type="button" aria-pressed={m.stepIndex === stepIndex}
          className={'replay-pill-tab' + (m.stepIndex === stepIndex ? ' active' : '')}
          onClick={() => onJump(m.stepIndex)} title={text}>
          第 {m.round} 轮 · {m.title}
        </button>)}
      </div>}
      {share && <CopyReplayLink url={share.url} onCopy={onPause}
        context={'第 ' + (stepIndex + 1) + ' 步'} label={share.roundOnly ? '复制本轮链接' : '复制这一步'} />}
    </div>
    {moments.length > 0 && <div className="replay-moment-captions">
      <p aria-hidden={captions.has(stepIndex)}>选择名场面可暂停并跳转。按轮统计的片段从本轮首条记录开始。</p>
      {Array.from(captions, ([position, lines]) =>
        <p key={position} aria-hidden={position !== stepIndex}>{lines.join('　/　')}</p>)}
    </div>}
  </div>;
}
