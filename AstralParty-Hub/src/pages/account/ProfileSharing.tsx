import { useEffect, useLayoutEffect, useMemo, useRef, useState, type Ref } from 'react';
import { confirmProfileBinding, currentQqBinding, profileBindingRetryAt, type PlatformGameBinding } from '../../shared/platformAccountClient';
import { qqBotGrant } from '../../shared/qqBotProtocol';
import { Link, useLocation } from 'react-router-dom';
import { Check, Copy, Gamepad2, Orbit, Share2, ShieldCheck, Sparkles, Target, Trophy, X } from 'lucide-react';
import { useTranslation } from '../../i18n';
import { isTauriRuntime, routerBasename, webApiBaseUrl } from '../../shared/runtime';
import { characterName } from '../../shared/gameLibrary';
import { heroCareerResults, type CareerHero } from '../../shared/heroUsage';
import type { ProfilePeriod } from '../../shared/playerProfile';
import type { ShareRange } from '../../shared/profileView';
import type { CareerTotals } from '../../shared/personalStats';
import { cardActiveDays, createCard, decodeCard, shareableCardHash, validCardUid, type ProfileCard, type ShareFields } from '../../shared/profileCard';
import { ActivityCalendar, dayText, HeroHeading, HeroIcon, percent, ProfileSky, ProfileTrend } from './ProfileVisuals';
import { ProfileMetrics } from './ProfileMetrics';
import '../../components/platform/platform-account.css';
import './player-profile.css';

// Replay IDs stay in the owner's preview. They are never part of ProfileCard.
function PlayerCard({ card, previewReplays, onReplay }: {
  card: ProfileCard; previewReplays?: (string | undefined)[]; onReplay?: () => void;
}) {
  const zh = useTranslation().locale === 'zh-CN';
  const { career, results, game } = card;
  const portraits = card.careerHeroes ?? card.heroes?.map(id => ({ id, fightCount: undefined }));
  // Only the explicitly shared ranking can supply the cover portrait.
  const favorite = portraits?.[0]?.id;
  const hasRecords = !!(results || card.days || card.heroes?.length);
  return (
    <article className="pp-public pp-overview">
      <header className="pp-signature">
        <ProfileSky />
        <div className="pp-identity">
          <div className="pp-avatar" aria-hidden="true">
            {favorite ? <HeroIcon id={favorite} /> : <Sparkles size={30} />}
          </div>
          <div>
            <h2>
              <bdi>{game?.nick || card.name || (game?.uid ? (zh ? '游戏玩家' : 'Player') : (zh ? '匿名玩家' : 'Anonymous player'))}</bdi>
              {game?.uid && <span className="pp-game-uid" dir="ltr">UID {game.uid}</span>}
              {card.filtered && <span>{zh ? '仅含筛选后的对局' : 'Filtered matches only'}</span>}
            </h2>
            {game?.nick && card.name && <p className="pp-note">{zh ? '星枢昵称' : 'XingShu name'} <bdi>{card.name}</bdi></p>}
            <p className="pp-note">{hasRecords ? <>
              <span>{zh ? '星枢记录' : 'XingShu records'}</span>
              <span><time>{dayText(card.start)}</time>
                {card.start !== card.end && <> — <time>{dayText(card.end)}</time></>}
              </span>
            </> : (zh ? '游戏生涯' : 'Game career')}</p>
          </div>
        </div>
        <span className="pp-card-brand"><Orbit size={18} />{zh ? '星枢 · 玩家名片' : 'XINGSHU · PLAYER CARD'}</span>
      </header>
      {results ? <ProfileMetrics {...results} active={cardActiveDays(card)}
        overview={career ? { career, loading: false } : undefined} />
        : career && <dl className="pp-metrics pp-career">
          <div><dt><Gamepad2 />{zh ? '生涯总场次' : 'Career matches'}</dt><dd>{career.matches}</dd></div>
          <div><dt><Target />{zh ? '生涯总胜率' : 'Career win rate'}</dt><dd>{percent(career.wins, career.matches)}</dd></div>
          <div><dt><Trophy />{zh ? '生涯总胜场' : 'Career wins'}</dt><dd>{career.wins}</dd></div>
        </dl>}
      {(!!portraits?.length || results) && <div className="pp-columns">
        {!!portraits?.length && <section className="pp-section pp-card-heroes">
          <HeroHeading career={!!card.careerHeroes} />
          <ol className="pp-portraits">{portraits.map((hero, index) => {
            const { id, fightCount } = hero;
            const result = heroCareerResults(hero);
            return <li key={id}>
              <div className="pp-rank-portrait"><HeroIcon id={id} /><span className="pp-place">{index + 1}</span></div>
              <span>{characterName(id)}</span>
              {fightCount != null && <small>{fightCount}{zh ? ' 场' : ' played'}</small>}
              {result && <b title={zh ? result.wins + ' 胜 / ' + result.matches + ' 场已结算' : result.wins + ' W / ' + result.matches + ' completed'}>
                {percent(result.wins, result.matches)}<small>{zh ? ' 生涯胜率' : ' career win rate'}</small>
              </b>}
            </li>;
          })}</ol>
          {card.careerHeroes?.some(hero => hero.doneCount != null && hero.doneCount !== hero.fightCount) &&
            <p className="pp-note">{zh ? '按生涯出场次数排名，胜率仅计算已结算的生涯对局。'
              : 'Ranked by lifetime appearances. Win rates use completed career matches.'}</p>}
        </section>}
        {results && <ProfileTrend form={results.form} heroIds={results.formHeroIds} replayIds={previewReplays} onReplay={onReplay} />}
      </div>}
      {card.days && (card.days.length === 1
        ? <p className="pp-card-day">{zh ? '当天记录 ' + card.days[0] + ' 场' : card.days[0] + ' matches that day'}</p>
        : <ActivityCalendar start={card.start} counts={card.days} />)}
      <footer className="pp-note">{zh ? '玩家自行分享的战绩快照，可能只包含部分对局。内容未经官方核验。'
        : 'Player-shared snapshot. Records may be incomplete and are not independently verified.'}</footer>
    </article>
  );
}

const COPY_COOLDOWN_MS = 5000;

export function ProfileSharing({
  binding, viaBot, cn, period, scope, career, careerHeroes, displayName, gameNick, close, fields, setFields, range, setRange, panelRef, onReplay,
}: {
  binding: PlatformGameBinding;
  gameNick: string;
  viaBot?: boolean;
  cn: boolean;
  career?: CareerTotals;
  careerHeroes?: CareerHero[];
  period: ProfilePeriod; scope: ProfilePeriod; displayName: string; close: () => void;
  fields: ShareFields; setFields: (next: ShareFields) => void;
  range: ShareRange; setRange: (next: ShareRange) => void;
  panelRef?: Ref<HTMLElement>; onReplay?: () => void;
}) {
  const zh = useTranslation().locale === 'zh-CN';
  const [copy, setCopy] = useState<{ link: string; ok: boolean }>();
  const canShareCareer = !!(career || careerHeroes?.length);
  // Keep the user's choice across refreshes. Do not silently substitute a
  // whole period for a lost filter or a new ranking for missing career data.
  const missingFilter = range === 'filtered' && scope === period;
  const missingCareer = range === 'career' && !canShareCareer;
  const missingScope = missingFilter || missingCareer;
  const chosen = range === 'filtered' ? scope : period;
  const lifetimeHeroes = range === 'career' ? careerHeroes : undefined;
  const gameUid = binding?.gameUid;
  const card = useMemo(() => createCard(chosen, displayName, fields, range === 'filtered',
    range === 'career' ? career : undefined, lifetimeHeroes, { nick: gameNick, uid: gameUid }),
    [chosen, displayName, fields, range, career, lifetimeHeroes, gameNick, gameUid]);
  const previewReplays = cn && card.results ? chosen.stats.recentReplayIds : undefined;
  const base = isTauriRuntime() ? webApiBaseUrl() + '/xingshu-hub' : window.location.origin + (routerBasename() || '');
  const hasData = !!(card.career || card.results || card.heroes?.length || card.careerHeroes || card.days);
  const hash = useMemo(() => hasData && !missingScope ? shareableCardHash(card) : null, [card, hasData, missingScope]);
  const link = hash ? base + '/player/card' + hash : '';
  const enabled = !!link;
  const [phase, setPhase] = useState<'idle' | 'confirming' | 'writing'>('idle');
  const [retryAt, setRetryAt] = useState(profileBindingRetryAt);
  const [now, setNow] = useState(Date.now);
  const remaining = Math.max(0, Math.ceil((retryAt - now) / 1000));
  const checking = phase !== 'idle' || remaining > 0;
  const writing = phase === 'writing';
  const locking = phase !== 'idle';
  useEffect(() => {
    if (!remaining) return;
    const timer = window.setTimeout(() => setNow(Date.now()), Math.max(0, Math.min(1000, retryAt - Date.now())));
    return () => window.clearTimeout(timer);
  }, [remaining, retryAt, now]);
  const [denied, setDenied] = useState(false);
  const copyRevision = useRef(0);
  const busy = useRef(false);
  const mounted = useRef(false);
  useLayoutEffect(() => {
    mounted.current = true;
    setCopy(undefined);
    setDenied(false);
    return () => { mounted.current = false; copyRevision.current++; };
  }, [link]);
  const choices: [keyof ShareFields, string, boolean?][] = [
    ['gameNick', zh ? '游戏昵称' : 'Game nickname', !gameNick],
    ['gameUid', zh ? '游戏 UID' : 'Game UID', !validCardUid(gameUid)],
    ['name', zh ? '平台昵称' : 'XingShu name'],
    ['results', chosen.stats.recentHeroIds.some(id => id != null)
      ? (zh ? '战绩和走势（含每场角色）' : 'Results and form with match heroes')
      : (zh ? '战绩和走势' : 'Results and form')],
    ['heroes', lifetimeHeroes?.length
      ? fields.results && lifetimeHeroes.some(hero => hero.winCount != null)
        ? (zh ? '常用角色、生涯场次和胜率' : 'Favorite heroes, career matches and win rates')
        : (zh ? '常用角色和生涯场次' : 'Favorite heroes and career counts')
      : (zh ? '时段出场排行（星枢记录）' : 'Heroes in this period (recorded)'), !lifetimeHeroes?.length && !chosen.heroes.length],
    ['calendar', zh ? '每日场次' : 'Daily activity', !chosen.stats.total],
  ];
  const copyLink = async () => {
    if (!enabled || busy.current || checking) return;
    setCopy(undefined);
    const blockedUntil = profileBindingRetryAt();
    if (blockedUntil > Date.now()) {
      setNow(Date.now());
      setRetryAt(blockedUntil);
      setDenied(true);
      return;
    }
    const revision = ++copyRevision.current;
    busy.current = true;
    setPhase('confirming');
    setDenied(false);
    try {
      const confirmed = await confirmProfileBinding(binding, true).catch(() => false);
      if (revision !== copyRevision.current) return;
      if (!confirmed) { setDenied(true); return; }
      if (viaBot) {
        try {
          if (!qqBotGrant(currentQqBinding(binding))) { setDenied(true); return; }
        } catch { setDenied(true); return; }
      }
      // A pending system clipboard operation cannot be revoked. Keep the
      // displayed fields fixed and the copy button locked until it settles.
      setPhase('writing');
      try {
        await navigator.clipboard.writeText(link);
        if (revision === copyRevision.current) setCopy({ link, ok: true });
      } catch {
        if (revision === copyRevision.current) setCopy({ link, ok: false });
      }
    } finally {
      // Changing the scope invalidates the old response, but cannot end an
      // in-flight account check or system write. Only that operation unlocks.
      if (mounted.current) {
        const finished = Date.now();
        busy.current = false;
        setNow(finished);
        const minRetry = revision === copyRevision.current ? finished + COPY_COOLDOWN_MS : 0;
        setRetryAt(Math.max(minRetry, profileBindingRetryAt()));
        setPhase('idle');
      }
    }
  };

  return (
    <section className="pp-section pp-share" ref={panelRef} tabIndex={-1}>
      <header>
        <h3><Share2 />{zh ? '分享名片 · 预览' : 'Share card · Preview'}</h3>
        <label className="pp-share-scope">
          {zh ? '分享范围' : 'Share scope'}
          <select value={range} disabled={locking} onChange={e => {
            setCopy(undefined);
            const value = e.target.value;
            setRange(value === 'filtered' || value === 'career' ? value : 'all');
          }}>
            {canShareCareer && <option value="career">
              {period.stats.total ? (zh ? '星枢记录 + 游戏生涯' : 'XingShu records + career') : (zh ? '游戏生涯' : 'Game career')}
            </option>}
            {missingCareer && <option value="career" disabled>{zh ? '生涯数据不可用' : 'Career data unavailable'}</option>}
            {missingFilter && <option value="filtered" disabled>{zh ? '筛选已失效' : 'Filter unavailable'}</option>}
            {scope !== period && <option value="filtered">
              {zh ? '当前筛选 · ' + scope.stats.total + ' 场' : 'Filtered · ' + scope.stats.total + ' matches'}
            </option>}
            <option value="all">{zh ? '仅星枢记录 · ' + period.stats.total + ' 场' : 'Recorded only · ' + period.stats.total + ' matches'}</option>
          </select>
        </label>
        <button type="button" className="pp-button" onClick={close}><X size={15} />{zh ? '关闭' : 'Close'}</button>
      </header>
      <div className="pp-choices">{choices.map(([key, label, unavailable]) => (
        <label key={key}>
          <input type="checkbox" checked={!!fields[key] && !unavailable} disabled={locking || unavailable}
            onChange={e => { setCopy(undefined); setFields({ ...fields, [key]: e.target.checked }); }} />
          {label}
        </label>
      ))}</div>
      {(card.career || card.careerHeroes) && <p className="pp-note">
        {zh ? '生涯数据涵盖全部对局，星枢记录仅统计所选时段内已收录的对局。' : 'Career totals cover all dates. XingShu records cover the selected period.'}
      </p>}
      {!career && fields.results && <p className="pp-note">
        {zh ? '暂未取得生涯总场次和胜场，胜率仅统计已收录的对局。' : 'Career totals unavailable. Win rate uses recorded matches only.'}
      </p>}
      {!missingScope && range !== 'filtered' && scope !== period && <p className="pp-note" role="status">
        {zh ? '名片会包含当前筛选范围之外的对局统计。' : 'This card also includes matches outside your current filters.'}
      </p>}
      {missingScope ? <p className="pp-note" role="status">{zh ? '所选范围暂不可用，请重新选择分享范围。' : 'Selected scope unavailable. Choose a new share scope.'}</p>
        : !chosen.stats.total && !card.career && !card.careerHeroes && !lifetimeHeroes?.length ? <p role="status">{zh ? '筛选结果为空，请调整筛选条件或分享范围。' : 'No matches. Change filters or sharing scope.'}</p>
        : !hasData ? <p>{zh ? '请至少选一项游戏数据。' : 'Choose at least one game statistic.'}</p>
        : !enabled ? <p className="pp-note" role="status">{zh ? '名片数据过长或格式异常，请减少分享内容或刷新战绩。' : 'Invalid or oversized card. Share fewer fields or refresh your records.'}</p>
        : <PlayerCard card={card} previewReplays={previewReplays} onReplay={onReplay} />}
      <p className="pp-note pp-privacy"><ShieldCheck size={16} /><span>
        {card.game?.uid && <strong>{zh ? '这张名片会公开游戏 UID。' : 'This card shows your game UID. '}</strong>}
        {zh ? '拿到链接的人都能查看和转发所选内容。链接不含邮箱、对局时间和回放编号，不会自动更新，发出后无法撤回。'
          : 'Anyone with the link can view and forward the selected details. Email, match times and replay IDs are excluded. Shared copies cannot be updated or revoked.'}
      </span></p>
      {denied && <p role="status">{zh ? '暂时无法确认账号绑定，请稍后重试。' : 'Could not verify the linked account. Please retry later.'}</p>}
      <button type="button" className="xp-btn-primary" disabled={!enabled || checking} onClick={copyLink}>
        {writing ? (zh ? '正在复制…' : 'Copying…')
          : phase === 'confirming' ? (zh ? '正在确认绑定…' : 'Checking account…')
          : remaining && copy?.ok && copy.link === link ? <><Check size={16} />{zh ? '链接已复制' : 'Link copied'}</>
          : <><Copy size={16} />{zh ? '复制名片链接' : 'Copy card link'}</>}
        {remaining > 0 && ' (' + remaining + 's)'}
      </button>
      {copy && !copy.ok && copy.link === link && <label className="pp-note">
        {zh ? '无法访问剪贴板，请手动复制' : 'Clipboard unavailable. Copy manually'}
        <input readOnly value={link} onFocus={e => e.currentTarget.select()} />
      </label>}
    </section>
  );
}

export function SharedPlayerPage() {
  const zh = useTranslation().locale === 'zh-CN';
  const { hash } = useLocation();
  const card = decodeCard(hash);
  return (
    <div className={'xp-scope' + (isTauriRuntime() ? ' is-desktop' : '')}>
      <div className="xp-acc-wrap pp-root">
        {card ? <PlayerCard card={card} /> : <section role="alert" className="pp-section">
          {zh ? '名片链接无效或不完整，请让分享者重新复制。' : 'Invalid or incomplete card. Ask the sender for a new link.'}
        </section>}
        <Link className="pp-button" to={isTauriRuntime() ? '/platform-account' : '/account'}>
          {zh ? '前往我的主页' : 'My profile'}
        </Link>
      </div>
    </div>
  );
}
