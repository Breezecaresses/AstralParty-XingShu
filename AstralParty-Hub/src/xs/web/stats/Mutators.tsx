import { memo, useMemo } from 'react';
import { Link } from 'react-router-dom';
import { HeroTile } from '../figures/Hero';
import { MutatorTile } from '../figures/Mutator';
import {
  mutatorKind,
  mutatorLines,
  mutatorName,
  mutatorOf,
  mutatorToneLabel,
  poolMutatorsFor,
  type MutatorKind,
  type MutatorMeta,
} from '../figures/mutators';
import { Pick } from '../Pick';
import { useZh } from '../shell';
import type { Level, View } from './address';
import { counted, matchesOf, mean, pct, say, shortName } from './facts';
import type { MutatorStat } from './types';
import { useFold } from './useFold';
import { useKept } from './useKept';

type MutatorSort = 'core' | 'matches' | 'winRateAsc' | 'winRateDesc' | 'turnsDesc';
type MutatorFilter = '' | 'core' | MutatorKind;

interface MergedMutator {
  id: number;
  meta?: MutatorMeta;
  stat?: MutatorStat;
}

function deltaText(delta: number | null, zh: boolean): { text: string; dir?: 'up' | 'down' } {
  if (delta === null || !Number.isFinite(delta)) return { text: '' };
  const rounded = Math.round(delta * 10) / 10;
  if (rounded === 0) return { text: zh ? '持平' : '±0%' };
  const sign = rounded > 0 ? '+' : '';
  return {
    text: `${sign}${rounded}%`,
    dir: rounded > 0 ? 'up' : 'down',
  };
}

/** 单张地图畸变卡片：沿用 ChipCard 视觉节奏，展示出现率、胜率差值、均轮/被击倒、代表角色与多行词条说明。 */
export const MutatorCard = memo(function MutatorCard({
  item,
  active,
  onPick,
  heroLink,
}: {
  item: MergedMutator;
  active: boolean;
  onPick: (id: number) => void;
  heroLink?: (heroId: number) => string;
}) {
  const zh = useZh();
  const { id, meta, stat } = item;
  const name = mutatorName(id, zh);
  const kind = meta ? mutatorKind(meta.tone) : 'twist';
  const lines = meta ? mutatorLines(meta.desc) : [];
  const delta = stat ? deltaText(stat.winRateDelta, zh) : { text: '' };
  const hasData = Boolean(stat && stat.matches > 0);

  return (
    <li className="xst-mutator" data-core={meta?.core || undefined} data-active={active || undefined} data-empty={!hasData || undefined}>
      <button
        type="button"
        className="xst-mutator-btn"
        aria-pressed={active}
        onClick={() => onPick(active ? 0 : id)}
      >
        <MutatorTile id={id} size="md" />
        <span className="xst-mutator-title">
          <strong>{name}</strong>
          <small className="xst-mutator-tags">
            {meta?.core && <span className="xsm-pill xsm-pill--core">{zh ? '核心' : 'Core'}</span>}
            {meta && <span className="xsm-pill" data-kind={kind}>{mutatorToneLabel(meta.tone, zh)}</span>}
          </small>
        </span>
        {hasData && stat ? (
          <span className="xst-mutator-rate">
            <b>{stat.winRate === null ? '—' : pct(stat.winRate)}</b>
            {delta.text && <em data-dir={delta.dir}>{delta.text}</em>}
          </span>
        ) : (
          <span className="xst-mutator-rate xst-mutator-rate--none">
            <span>{zh ? '暂无样本' : 'No data'}</span>
          </span>
        )}
      </button>

      {hasData && stat && (
        <div className="xst-mutator-metrics">
          <span>{zh ? `${say(stat.matches)} 局` : matchesOf(stat.matches)}</span>
          <span>{zh ? `出现 ${pct(stat.appearanceRate)}` : `${pct(stat.appearanceRate)} seen`}</span>
          {stat.avgTurns !== null && <span>{zh ? `均 ${mean(stat.avgTurns)} 轮` : `${mean(stat.avgTurns)} rds`}</span>}
          {stat.avgDeaths !== null && <span>{zh ? `均倒 ${mean(stat.avgDeaths)}` : `${mean(stat.avgDeaths)} downs`}</span>}
          {stat.avgDamage !== null && <span>{zh ? `均伤 ${mean(stat.avgDamage)}` : `${mean(stat.avgDamage)} dmg`}</span>}
        </div>
      )}

      {lines.length > 0 && (
        <div className="xst-mutator-desc">
          {lines.map((line, idx) => <p key={idx}>{line}</p>)}
        </div>
      )}

      {hasData && stat && stat.topHeroes.length > 0 && (
        <div className="xst-mutator-heroes">
          <span className="xst-mutator-heroes-label">{zh ? '常见角色' : 'Top picks'}</span>
          <ul>
            {stat.topHeroes.slice(0, 3).map(({ heroId, name: hName, winRate }) => (
              <li key={heroId}>
                {heroLink ? (
                  <Link to={{ search: heroLink(heroId) }}>
                    <HeroTile id={heroId} name={hName} />
                    <span>{shortName(hName)}</span>
                    {winRate !== null && <small>{pct(winRate)}</small>}
                  </Link>
                ) : (
                  <span className="xst-mutator-hero-plain">
                    <HeroTile id={heroId} name={hName} />
                    <span>{shortName(hName)}</span>
                    {winRate !== null && <small>{pct(winRate)}</small>}
                  </span>
                )}
              </li>
            ))}
          </ul>
        </div>
      )}
    </li>
  );
});

/** 选中的单个畸变详情提示条（支持一键取消筛选）。 */
export const ActiveMutatorBanner = memo(function ActiveMutatorBanner({
  mutatorId,
  stat,
  onClear,
}: {
  mutatorId: number;
  stat?: MutatorStat;
  onClear: () => void;
}) {
  const zh = useZh();
  if (!mutatorId) return null;
  const meta = mutatorOf(mutatorId);
  const name = mutatorName(mutatorId, zh);
  const kind = meta ? mutatorKind(meta.tone) : 'twist';
  const lines = meta ? mutatorLines(meta.desc) : [];
  const delta = stat ? deltaText(stat.winRateDelta, zh) : { text: '' };

  return (
    <section className="xst-mutator-banner" aria-label={zh ? '当前筛选的地图畸变' : 'Active map mutator filter'}>
      <MutatorTile id={mutatorId} size="lg" />
      <div className="xst-mutator-banner-main">
        <div className="xst-mutator-banner-head">
          <h3 className="xs-serif">{name}</h3>
          {meta?.core && <span className="xsm-pill xsm-pill--core">{zh ? '极限核心畸变' : 'Extreme core'}</span>}
          {meta && <span className="xsm-pill" data-kind={kind}>{mutatorToneLabel(meta.tone, zh)}</span>}
          {stat && stat.matches > 0 && (
            <span className="xst-mutator-banner-nums">
              {zh ? `${say(stat.matches)} 局` : matchesOf(stat.matches)}
              {stat.winRate !== null && <> · {zh ? '胜率 ' : 'Win '}{pct(stat.winRate)}{delta.text && <em data-dir={delta.dir}> ({delta.text})</em>}</>}
            </span>
          )}
        </div>
        {lines.length > 0 && (
          <div className="xst-mutator-banner-desc">
            {lines.map((line, i) => <p key={i}>{line}</p>)}
          </div>
        )}
      </div>
      <button type="button" className="xs-btn xs-btn--outline" onClick={onClear}>
        {zh ? '取消畸变筛选' : 'Clear mutator'}
      </button>
    </section>
  );
});

/** 地图畸变完整统计架：支持按核心/极性筛选、按胜率/局数/轮数排序、点击任意词条按 mutator 钻取。 */
export function MutatorShelf({
  mutators,
  sampleMatches = 0,
  arenaId,
  difficulty,
  activeId,
  onPick,
  at,
  compact = false,
}: {
  mutators?: readonly MutatorStat[];
  sampleMatches?: number;
  arenaId: number;
  difficulty: Level | 'all';
  activeId: number;
  onPick: (id: number) => void;
  at?: (change: Partial<View>) => string;
  compact?: boolean;
}) {
  const zh = useZh();
  const [filter, setFilter] = useKept<MutatorFilter>('mutator-filter', '');
  const [sort, setSort] = useKept<MutatorSort>('mutator-sort', 'core');

  const merged = useMemo<MergedMutator[]>(() => {
    const byStat = new Map<number, MutatorStat>();
    for (const row of mutators ?? []) byStat.set(row.mutatorId, row);

    const pool = poolMutatorsFor(arenaId, difficulty);
    const seen = new Set<number>();
    const list: MergedMutator[] = [];

    for (const meta of pool) {
      seen.add(meta.id);
      list.push({ id: meta.id, meta, stat: byStat.get(meta.id) });
    }
    for (const row of mutators ?? []) {
      if (seen.has(row.mutatorId)) continue;
      list.push({ id: row.mutatorId, meta: mutatorOf(row.mutatorId), stat: row });
    }
    return list;
  }, [mutators, arenaId, difficulty]);

  const filtered = useMemo(() => {
    return merged.filter(({ meta }) => {
      if (!filter) return true;
      if (filter === 'core') return Boolean(meta?.core);
      return meta ? mutatorKind(meta.tone) === filter : false;
    });
  }, [merged, filter]);

  const ordered = useMemo(() => {
    const list = [...filtered];
    const score = (m: MergedMutator) => {
      const s = m.stat;
      if (!s || !s.matches) return null;
      if (sort === 'matches') return s.matches;
      if (sort === 'winRateAsc' || sort === 'winRateDesc') return s.winRate;
      if (sort === 'turnsDesc') return s.avgTurns;
      return s.matches;
    };
    list.sort((a, b) => {
      if (sort === 'core') {
        const coreDiff = Number(Boolean(b.meta?.core)) - Number(Boolean(a.meta?.core));
        if (coreDiff !== 0) return coreDiff;
        const matchDiff = (b.stat?.matches ?? 0) - (a.stat?.matches ?? 0);
        if (matchDiff !== 0) return matchDiff;
        return a.id - b.id;
      }
      const va = score(a);
      const vb = score(b);
      if ((va === null) !== (vb === null)) return va === null ? 1 : -1;
      if (va !== null && vb !== null && va !== vb) {
        return sort === 'winRateAsc' ? va - vb : vb - va;
      }
      return (b.stat?.matches ?? 0) - (a.stat?.matches ?? 0) || a.id - b.id;
    });
    return list;
  }, [filtered, sort]);

  const hasCore = useMemo(() => merged.some(({ meta }) => meta?.core), [merged]);
  const initialCount = compact ? 9 : 12;
  const { list, count, guard, button } = useFold(
    'mutators',
    ordered.length,
    initialCount,
    zh ? `查看全部 ${ordered.length} 条地图畸变` : `Show all ${ordered.length} map mutators`,
  );

  if (!merged.length) return null;

  const hasSamples = sampleMatches > 0 || (mutators?.some((m) => m.matches > 0) ?? false);

  return (
    <section className="xst-sec" onClickCapture={guard}>
      <header data-picks="">
        <h2 className="xs-serif">{zh ? '地图畸变' : 'Map mutators'}</h2>
        <Pick boxed label={zh ? '畸变类型' : 'Category'} value={filter} onChange={(v) => setFilter(v as MutatorFilter)}>
          <option value="">{zh ? '全部畸变' : 'All mutators'}</option>
          {hasCore && <option value="core">{zh ? '极限核心畸变' : 'Extreme core'}</option>}
          <option value="hazard">{zh ? '高危 / 增压' : 'Hazard / Pressure'}</option>
          <option value="twist">{zh ? '规则变动' : 'Rule twist'}</option>
          <option value="buff">{zh ? '增益词条' : 'Buffs'}</option>
        </Pick>
        <Pick boxed label={zh ? '排序' : 'Sort'} value={sort} onChange={(v) => setSort(v as MutatorSort)}>
          <option value="core">{zh ? '核心优先' : 'Core first'}</option>
          <option value="winRateAsc">{zh ? '最难通关（胜率从低到高）' : 'Hardest (lowest win rate)'}</option>
          <option value="winRateDesc">{zh ? '胜率从高到低' : 'Highest win rate'}</option>
          <option value="matches">{zh ? '按出现局数' : 'By matches'}</option>
          <option value="turnsDesc">{zh ? '按平均轮数' : 'By average rounds'}</option>
        </Pick>
      </header>

      <p className="xst-mutator-hint">
        {hasSamples ? (
          zh
            ? `已解析 ${say(sampleMatches)} 局对局的地图畸变。点击任意词条可单独筛选该词条下的角色、筹码与组合表现${activeId ? '（再次点击取消）' : ''}。`
            : `Based on ${matchesOf(sampleMatches)} with recorded mutators. Click any mutator to filter characters, chips, and pairs${activeId ? ' (click again to clear)' : ''}.`
        ) : (
          zh
            ? '当前展示该地图官方畸变池图鉴（历史对局的畸变词条正在陆续提取入库，入库后将自动显示各词条胜率与均轮）。'
            : 'Showing the official mutator pool for this map. Per-mutator win rates and round averages will appear automatically as match tags finish syncing.'
        )}
      </p>

      <ul ref={list} className="xst-mutators">
        {ordered.slice(0, count).map((item) => (
          <MutatorCard
            key={item.id}
            item={item}
            active={activeId === item.id}
            onPick={onPick}
            heroLink={at ? (heroId) => at({ tab: 'heroes', hero: heroId, mutator: item.id }) : undefined}
          />
        ))}
      </ul>
      {button}
      {!ordered.length && <p className="xst-none">{zh ? '没有符合条件的地图畸变。' : 'No map mutators match.'}</p>}
      <p className="xs-sr" role="status">{filter ? (zh ? `${ordered.length} 条地图畸变` : counted(ordered.length, 'mutator')) : ''}</p>
    </section>
  );
}
