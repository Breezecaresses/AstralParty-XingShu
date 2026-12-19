import { useId, useMemo, useState } from 'react';
import type { ReplayChipInfo } from '../../../shared/webCloudClient';
import { GameImage } from '../LibraryUI';
import { replayChipIcons } from './replayChipIcons';

export function ReplayHeldChips({ relics, seat }: { relics: ReplayChipInfo[]; seat: string }) {
  const chips = useMemo(() => replayChipIcons(relics), [relics]);
  const [selected, setSelected] = useState<string>();
  const detailsId = useId();
  if (!chips.length) return null;
  const active = chips.find(chip => chip.key === selected);
  return (
    <div className="replay-relics" role="group" aria-label={`${seat} 结算持有筹码，共 ${chips.length} 枚`}>
      <div className="replay-relics-heading">结算持有筹码 · {chips.length} 枚</div>
      <div className="replay-relics-icons">
        {chips.map(chip => (
          <button type="button" className={`replay-relic is-${chip.tone}`} key={chip.key}
            aria-label={chip.label} title={[chip.label, chip.text].filter(Boolean).join('\n')}
            aria-expanded={chip === active} aria-controls={detailsId}
            onClick={() => setSelected(chip === active ? undefined : chip.key)}
            onKeyDown={event => { if (event.key === 'Escape') setSelected(undefined); }}>
            {chip.asset && <GameImage asset={chip.asset} name="" />}
            <span className="replay-relic-fallback" aria-hidden="true">{chip.name}</span>
          </button>
        ))}
      </div>
      <div id={detailsId} role="status">
        {active && <div className="replay-relic-details">
          <strong>{active.label}</strong>
          {active.text && <div>{active.text}</div>}
        </div>}
      </div>
    </div>
  );
}
