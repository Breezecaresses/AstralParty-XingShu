import { memo } from 'react';
import { assetUrl } from '../../../shared/runtime';
import pictures from '../figures/chips.generated.json' with { type: 'json' };
import { Pick } from '../Pick';
import { useZh } from '../shell';
import { CHIP_KINDS, chipsLike, chipText, counted, kindName, pct, QUALITIES, qualityName, shortName } from './facts';
import type { Chip, ChipUse } from './types';
import { useFold } from './useFold';
import { useKept } from './useKept';

/** 一个筹码：游戏里的小图标、名字、品质、说明。many 是拿得最多的几个角色。 */
export const ChipCard = memo(function ChipCard({ chip, many = '' }: { chip: ChipUse; many?: string }) {
  const zh = useZh();
  const picture = (pictures as Record<string, string>)[chip.chipId];
  return (
    <li className="xst-chip">
      <span className="xs-tile" aria-hidden="true">{picture && <img src={assetUrl(`catalog/UT_Relic_${picture}.webp`)} alt="" width="248" height="248" loading="lazy" draggable={false} />}</span>
      <strong>{chip.name}<small>{zh ? `${chip.quality}色` : qualityName(chip.quality, false)}</small></strong>
      <span className="xst-n">{pct(chip.pickRate)}<span className="xs-sr">{zh ? '的人拿过' : ' of players took it'}</span></span>
      <p>{chipText(chip.desc)}{many && <small>{many}</small>}</p>
    </li>
  );
});

/** 常用的筹码，拿得最多的在前。 */
export function ChipShelf({ chips }: { chips: readonly Chip[] }) {
  const zh = useZh();
  const [quality, setQuality] = useKept('quality', '');
  const [kind, setKind] = useKept('kind', '');
  const shown = chipsLike(chips, quality, kind);
  const { list, count, guard, button } = useFold('chips', shown.length, 12, zh ? `查看全部 ${shown.length} 个筹码` : `Show all ${shown.length} chips`);
  return (
    <section className="xst-sec" onClickCapture={guard}>
      <header data-picks="">
        <h2 className="xs-serif">{zh ? '常用筹码' : 'Popular chips'}</h2>
        <Pick boxed label={zh ? '品质' : 'Quality'} value={quality} onChange={setQuality}>
          <option value="">{zh ? '全部品质' : 'Any quality'}</option>
          {QUALITIES.map((one) => <option key={one} value={one}>{zh ? `${one}色` : qualityName(one, false)}</option>)}
        </Pick>
        <Pick boxed label={zh ? '类型' : 'Type'} value={kind} onChange={setKind}>
          <option value="">{zh ? '全部类型' : 'Any type'}</option>
          {CHIP_KINDS.map((one) => <option key={one} value={one}>{kindName(one, zh)}</option>)}
        </Pick>
      </header>
      <ul ref={list} className="xst-chips">
        {shown.slice(0, count).map((chip) => {
          const names = chip.topHeroes.map(({ name }) => shortName(name));
          return <ChipCard key={chip.chipId} chip={chip} many={names.length ? (zh ? `拿得最多的是${names.join('、')}` : `Mostly ${names.join(', ')}`) : ''} />;
        })}
      </ul>
      {button}
      {!shown.length && <p className="xst-none">{zh ? '没有这样的筹码。' : 'No chips like this.'}</p>}
      <p className="xs-sr" role="status">{quality || kind ? (zh ? `${shown.length} 个筹码` : counted(shown.length, 'chip')) : ''}</p>
    </section>
  );
}
