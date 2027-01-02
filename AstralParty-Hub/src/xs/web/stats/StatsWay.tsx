import { PAGE_GLYPHS } from '../../launcher/glyphPaths';
import { SHAPES } from '../shapes';
import { useZh } from '../shell';
import { SMALL, useMedia } from '../useMedia';
import { Way } from '../Way';
import { readView, toView, unseen, type Tab } from './address';

/** 六格看全服的，后面两格是自己的战绩和回放。手机上一格窄，换成短的叫法。 */
const STEPS: readonly { id: Tab | 'me' | 'replay'; zh: string; en: string; short?: readonly [string, string]; glyph: readonly string[] }[] = [
  { id: 'heroes', zh: '角色', en: 'Characters', short: ['角色', 'Cast'], glyph: PAGE_GLYPHS.characters },
  { id: 'extreme', zh: '极限', en: 'Extreme', short: ['极限', 'Extreme'], glyph: SHAPES.extreme },
  { id: 'overview', zh: '难度', en: 'Difficulty', short: ['难度', 'Levels'], glyph: SHAPES.stairs },
  { id: 'maps', zh: '地图', en: 'Maps', glyph: PAGE_GLYPHS.maps },
  { id: 'slots', zh: '号位', en: 'Seats', glyph: SHAPES.seats },
  { id: 'synergy', zh: '组合', en: 'Pairs', glyph: SHAPES.pair },
  { id: 'me', zh: '我的战绩', en: 'My record', short: ['战绩', 'Mine'], glyph: PAGE_GLYPHS.matches },
  { id: 'replay', zh: '回放', en: 'Replays', glyph: PAGE_GLYPHS.replay },
];

/** params 是现在的条件：换一格时，当前页与目标页看不见的条件都清回默认，避免隐藏筛选串到别的标签页。 */
export function StatsWay({ on, params = new URLSearchParams() }: { on: Tab | 'me' | 'replay'; params?: URLSearchParams }) {
  const zh = useZh();
  const small = useMedia(SMALL);
  const current = readView(params);
  return (
    <Way
      label={zh ? '数据统计' : 'Statistics'}
      on={on}
      steps={STEPS.map(({ id, short, glyph, ...name }) => ({
        id,
        label: small && short ? short[zh ? 0 : 1] : zh ? name.zh : name.en,
        to: id === 'me'
          ? '/stats/me'
          : id === 'replay'
            ? '/player/replay'
            : { pathname: '/stats', search: toView(params, { ...unseen(current), ...unseen({ tab: id, hero: 0 }), tab: id, hero: 0 }) },
        glyph,
      }))}
    />
  );
}
