import { Choice } from '../../controls';
import { Found } from '../../ModRows';
import {
  chips,
  chipText,
  CodexNothing,
  CodexPage,
  CodexSide,
  CodexWall,
  GameProse,
  Goto,
  maps,
  ModArt,
  ModArtBar,
  ModNote,
  ranked,
  useArtMods,
  useCells,
  useCodex,
  useKept,
  usePicked,
} from './art';

const qualities = [...new Map(chips.flatMap((chip) => (chip.quality === undefined ? [] : [[chip.quality, chip.qualityName || `品质 ${chip.quality}`] as const])))].sort(
  (a, b) => a[0] - b[0],
);

/** 筹码图鉴：左边一条一个筹码，效果直接写全，局里三选一时扫一眼就够；右边是大图、分类和所属的地图。 */
export function ChipsPage() {
  const codex = useCodex('chips');
  const { zh, hits, needle, setQuery } = codex;
  const mods = useArtMods('chip');
  const [quality, setQuality] = useKept('chips.quality', 'all');
  const [selected, setSelected] = useKept('chips.selected', 0);

  const replaced = chips.filter((chip) => mods.pick(chip.id, chip.image));
  const visible = ranked(mods.onlyReplaced ? replaced : chips, hits?.chip).filter((chip) => quality === 'all' || chip.quality === Number(quality));
  const shown = visible.find((chip) => chip.id === selected) ?? visible[0];
  const shownMod = shown ? mods.pick(shown.id, shown.image) : null;
  const homes = shown ? maps.filter((map) => map.specialChipIds?.includes(shown.id)) : [];
  const cells = useCells(visible.map((chip) => String(chip.id)), String(shown?.id), (key) => setSelected(Number(key)));
  const openChip = (id: number) => {
    setQuery('');
    setQuality('all');
    mods.setOnlyReplaced(false);
    setSelected(id);
    cells.reveal(String(id), { focus: true });
  };
  usePicked(openChip, () => cells.reveal(String(selected)));

  return (
    <CodexPage
      codex={codex}
      title={
        chips.length
          ? zh ? `合作挑战里一共有 ${chips.length} 个筹码。` : `${chips.length} chips in co-op challenges.`
          : zh ? '这个版本的图鉴里还没有筹码。' : 'This codex has no chips yet.'
      }
      mods={<ModArtBar mods={mods} count={replaced.length} unit="个" zh={zh} />}
      filters={
        <Choice
          label={zh ? '品质' : 'Quality'}
          value={quality}
          options={[['all', zh ? '全部' : 'All'], ...qualities.map(([id, name]): [string, string] => [String(id), name])]}
          onChange={setQuality}
        />
      }
      hint={zh ? '搜索名称或效果' : 'Search names and effects'}
      count={zh ? `${visible.length} 个` : `${visible.length}`}
      view={`${quality} ${mods.onlyReplaced}`}
      onEnter={cells.enter}
      side={
        shown && (
          <CodexSide id={String(shown.id)} label={shown.name}>
            <div className="xs-codex-chip">
              <div className="xs-codex-figure">
                <ModArt key={shown.id} mods={mods} override={shownMod} asset={shown.image} name={shown.name} preview />
              </div>
              <h2 className="xs-figure-line">{shown.name}</h2>
              <div className="xs-chip-row">
                {[shown.qualityName, shown.typeName, ...(shown.tags ?? [])].map(
                  (tag) =>
                    typeof tag === 'string' &&
                    tag && (
                      <span className="xs-tag xs-tag--plain" key={tag}>
                        {tag}
                      </span>
                    ),
                )}
              </div>
            </div>
            <GameProse text={chipText(shown)} needle={needle} except={shown.id} empty={zh ? '游戏未提供这个筹码的效果说明。' : 'The game gives no description.'} />
            <ModNote override={shownMod} showing={mods.showMod} zh={zh} />
            {homes.length > 0 && (
              <section>
                <h3 className="xs-h-section">{zh ? '所属地图' : 'From these maps'}</h3>
                <ul className="xs-codex-links">
                  {homes.map((map) => (
                    <li key={map.id}>
                      <Goto book="maps" id={map.id}>
                        {map.name}
                      </Goto>
                    </li>
                  ))}
                </ul>
              </section>
            )}
            <p className="xs-codex-number">{zh ? `筹码编号 ${shown.id}` : `Chip ${shown.id}`}</p>
          </CodexSide>
        )
      }
    >
      {visible.length ? (
        <div {...cells.area}>
          <CodexWall rows={visible} hits={hits?.chip} label={zh ? '筹码' : 'Chips'} mentioned={zh ? '效果中提到' : 'Mentioned in effects'} className="xs-codex-rows">
            {(chip) => (
              <button
                type="button"
                className="xs-codex-row"
                aria-pressed={shown?.id === chip.id}
                onClick={() => setSelected(chip.id)}
                {...cells.cell(String(chip.id))}
              >
                <span className="xs-codex-icon" aria-hidden="true">
                  <ModArt mods={mods} override={mods.pick(chip.id, chip.image)} asset={chip.image} name={chip.name} />
                </span>
                <span className="xs-codex-row-name">
                  <span>
                    <Found text={chip.name} needle={needle} />
                  </span>
                  {chip.qualityName && <small>{chip.qualityName}</small>}
                </span>
                <span className="xs-codex-row-say">
                  <Found text={chipText(chip)} needle={needle} />
                </span>
              </button>
            )}
          </CodexWall>
        </div>
      ) : (
        <CodexNothing
          codex={codex}
          what={zh ? '筹码' : 'chips'}
          behind={hits?.chip.size ?? 0}
          onReset={() => {
            setQuality('all');
            mods.setOnlyReplaced(false);
          }}
        />
      )}
    </CodexPage>
  );
}
