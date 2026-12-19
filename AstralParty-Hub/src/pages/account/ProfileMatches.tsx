import { useId, useMemo, type Ref } from 'react';
import { Link } from 'react-router-dom';
import { ArrowUpRight, ChevronDown, ChevronLeft, ChevronRight, ChevronUp, ListFilter, X } from 'lucide-react';
import { useTranslation } from '../../i18n';
import { characterName, gameCatalog } from '../../shared/gameLibrary';
import { matchModeName } from '../../shared/matchRating';
import { matchResult } from '../../shared/matchResults';
import { profileEmotes } from '../../shared/profileArt';
import { profileReplayPath, type MatchFilters, type ProfilePeriod } from '../../shared/playerProfile';
import { dayText, HeroIcon } from './ProfileVisuals';

export function ProfileMatches({ ref, period, items, filters, setFilters, day, clearDay, expanded, toggle, cn, page, setPage, onReplay }: {
  ref: Ref<HTMLElement>;
  period: ProfilePeriod; day?: number; clearDay: () => void;
  items: ProfilePeriod['matches']; filters: MatchFilters; setFilters: (next: MatchFilters) => void;
  expanded: boolean; toggle: () => void; cn: boolean;
  page: number; setPage: (page: number) => void; onReplay: () => void;
}) {
  const zh = useTranslation().locale === 'zh-CN';
  const listId = useId();
  const { hero = '', mode = '', outcome = '' } = filters;
  const change = (patch: MatchFilters) => setFilters({ ...filters, ...patch });
  const size = expanded ? 10 : 5;
  const pages = Math.ceil(items.length / size);
  const current = expanded ? Math.max(0, Math.min(page, pages - 1)) : 0;
  const emotes = useMemo(() => profileEmotes(items.map(m => m.heroId)), [items]);
  const daily = day == null ? null : period.days[day - period.start];
  const clock = new Intl.DateTimeFormat(zh ? 'zh-CN' : 'en-GB', {
    month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', hourCycle: 'h23',
  });

  return (
    <section className="pp-section pp-matches" ref={ref} tabIndex={-1} aria-labelledby={listId + '-heading'}>
      <header>
        <h3 id={listId + '-heading'}><ListFilter />{day != null ? dayText(day) : expanded ? (zh ? '对局明细' : 'Match history') : (zh ? '最近对局' : 'Recent matches')}
          <small aria-live="polite">{!expanded && items.length > size ? size + ' / ' : ''}{items.length}</small>
        </h3>
        <div className="pp-controls">
          {day != null && <button className="pp-button" type="button" onClick={clearDay}>
            <X size={14} />{zh ? '取消日期' : 'Clear date'}
          </button>}
          <button className="pp-button" type="button" onClick={toggle} aria-expanded={expanded} aria-controls={listId}>
            {expanded ? (zh ? '收起' : 'Collapse') : (zh ? '查看全部' : 'View all')}
            {expanded ? <ChevronUp size={14} /> : <ChevronDown size={14} />}
          </button>
        </div>
      </header>
      {daily && <p className="pp-note">
        {zh ? '当天共 ' + daily.count + ' 场 · ' + daily.wins + ' 胜 · ' + (daily.decided - daily.wins) + ' 负'
          : daily.count + ' matches that day · ' + daily.wins + 'W · ' + (daily.decided - daily.wins) + 'L'}
        {daily.count > daily.decided && ' · ' + (daily.count - daily.decided) + (zh ? ' 场结果未知' : ' pending')}
      </p>}
      {expanded && <div className="pp-controls">
        <select aria-label={zh ? '筛选角色' : 'Filter by hero'} value={hero} onChange={e => change({ hero: e.target.value })}>
          <option value="">{zh ? '全部角色' : 'All heroes'}</option>
          {period.heroes.map(g => <option key={g.id} value={g.id}>{characterName(g.id)}</option>)}
        </select>
        <select aria-label={zh ? '筛选模式' : 'Filter by mode'} value={mode} onChange={e => change({ mode: e.target.value })}>
          <option value="">{zh ? '全部模式' : 'All modes'}</option>
          {period.stats.byMode.map(g => <option key={g.id} value={g.id}>{matchModeName(g.id, gameCatalog.modes)}</option>)}
        </select>
        <select aria-label={zh ? '筛选胜负' : 'Filter by outcome'} value={outcome} onChange={e => change({ outcome: e.target.value })}>
          <option value="">{zh ? '全部结果' : 'All results'}</option>
          <option value="win">{zh ? '胜利' : 'Victory'}</option>
          <option value="loss">{zh ? '失败' : 'Defeat'}</option>
          <option value="unknown">{zh ? '未知' : 'Unknown'}</option>
        </select>
        {(hero || mode || outcome) && <button type="button" className="pp-button" onClick={() => setFilters({})}>
          <X size={14} />{zh ? '清除筛选' : 'Reset filters'}</button>}
      </div>}
      <ol id={listId} className="pp-list">
        {items.slice(current * size, (current + 1) * size).map((m, index) => {
          const result = matchResult(m.rank, m.mapId, gameCatalog.modes);
          const replay = cn && profileReplayPath(m.replayId);
          const label = zh || result.kind !== 'pve' ? result.label :
            result.outcome === 'win' ? 'Win' : result.outcome === 'loss' ? 'Loss' : '—';
          return <li key={m.replayId ?? [m.time, m.heroId, m.mapId].join('-')}>
            <HeroIcon id={m.heroId} emote={emotes[current * size + index]} />
            <div className="pp-match-info">
              <strong>{characterName(m.heroId)}</strong>
              <span>{matchModeName(m.mapId, gameCatalog.modes)}</span>
              <time dateTime={new Date(m.time).toISOString()}>{clock.format(m.time)}</time>
            </div>
            <b className={'pp-' + result.outcome}>{label}</b>
            {replay
              ? <Link className="pp-replay" to={replay} state={{ fromProfile: true }} onClick={event => {
                  if (!event.defaultPrevented && event.button === 0 && !event.altKey && !event.ctrlKey &&
                      !event.metaKey && !event.shiftKey && event.currentTarget.target !== '_blank') onReplay();
                }}>
                  {zh ? '回放' : 'Replay'}<ArrowUpRight size={14} />
                </Link>
              : <span className="pp-replay" title={zh ? '暂无可用回放' : 'Replay unavailable'}>—</span>}
          </li>;
        })}
      </ol>
      {!items.length && <p className="pp-note">{zh ? '没有符合条件的对局。' : 'No matches for these filters.'}</p>}
      {expanded && pages > 1 && <div className="pp-controls pp-pages">
        <button type="button" className="pp-button" aria-label={zh ? '上一页' : 'Previous'} disabled={!current}
          onClick={() => setPage(current - 1)}><ChevronLeft size={15} /></button>
        <span>{current + 1} / {pages}</span>
        <button type="button" className="pp-button" aria-label={zh ? '下一页' : 'Next'} disabled={current + 1 === pages}
          onClick={() => setPage(current + 1)}><ChevronRight size={15} /></button>
      </div>}
    </section>
  );
}
