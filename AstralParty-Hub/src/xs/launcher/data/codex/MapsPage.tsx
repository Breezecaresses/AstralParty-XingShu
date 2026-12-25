import { useState } from 'react';
import { Choice } from '../../controls';
import { Found } from '../../ModRows';
import {
  chips,
  chipText,
  CodexCell,
  CodexNothing,
  CodexPage,
  CodexSide,
  CodexWall,
  effects,
  Fact,
  GameArt,
  GameProse,
  gameText,
  Goto,
  maps,
  ModArt,
  ModArtBar,
  ModNote,
  modes,
  near,
  ranked,
  rulesOf,
  useArtMods,
  useCells,
  useCodex,
  useKept,
  usePicked,
  type ArtMods,
  type CodexMap,
  type CodexMode,
} from './art';

type View = 'maps' | 'modes' | 'effects';

const modesOf = (map: CodexMap) => modes.filter((mode) => map.modeIds?.includes(mode.id) || mode.mapIds?.includes(map.id));
const mapsOf = (mode: CodexMode) => maps.filter((map) => modesOf(map).includes(mode));

/** 地图与场地：地图（带图）、玩法规则、场地效果三样分开看。 */
export function MapsPage() {
  const codex = useCodex('maps');
  const { zh, hits, needle, setQuery } = codex;
  const mods = useArtMods('map');
  // 带着搜索过来时，直接打开搜得到的那一样。
  const found: View = !hits || hits.map.size ? 'maps' : hits.effect.size ? 'effects' : hits.mode.size ? 'modes' : 'maps';
  const [view, setView] = useKept<View>('maps.view', found);
  const [modeId, setModeId] = useKept('maps.mode', 'all');
  const [selected, setSelected] = useKept('maps.selected', 0);

  const replaced = maps.filter((map) => mods.pick(map.id, map.image, map.sceneImage));
  const visible = ranked(mods.onlyReplaced ? replaced : maps, hits?.map).filter((map) => modeId === 'all' || modesOf(map).some((mode) => mode.id === Number(modeId)));
  const rules = ranked(modes, hits?.mode);
  const fields = ranked(effects, hits?.effect);
  const shown = visible.find((map) => map.id === selected) ?? visible[0];
  const cells = useCells(visible.map((map) => String(map.id)), String(shown?.id), (key) => setSelected(Number(key)));
  const openMap = (id: number) => {
    setView('maps');
    setQuery('');
    setModeId('all');
    mods.setOnlyReplaced(false);
    setSelected(id);
    cells.reveal(String(id), { focus: true });
  };
  usePicked(openMap, () => cells.reveal(String(selected)));
  /** 点名要看的是哪一种玩法。只有它的小标题放得了焦点，鼠标点在别的标题上不会跟着变粉。 */
  const [aimed, setAimed] = useState(0);
  /** 看某一种玩法的规则：搜索词可能正好把它挡住，先清掉，再停到它那里。 */
  const openMode = (id: number) => {
    setView('modes');
    setQuery('');
    setAimed(id);
    requestAnimationFrame(() => {
      const mode = document.querySelector<HTMLElement>(`.xs-codex-modes > [data-mode="${id}"]`);
      mode?.scrollIntoView({ block: 'start' });
      mode?.querySelector<HTMLElement>('h2')?.focus({ preventScroll: true });
    });
  };

  const views: Array<[View, string, string?]> = [
    ['maps', zh ? '地图' : 'Maps', hits ? String(hits.map.size) : undefined],
    ['modes', zh ? '玩法规则' : 'Modes', hits ? String(hits.mode.size) : undefined],
    ['effects', zh ? '场地效果' : 'Field effects', hits ? String(hits.effect.size) : undefined],
  ];
  const counts: Record<View, string> = {
    maps: zh ? `${visible.length} 张` : `${visible.length}`,
    modes: zh ? `${rules.length} 种` : `${rules.length}`,
    effects: zh ? `${fields.length} 种` : `${fields.length}`,
  };
  const names: Record<View, string> = zh
    ? { maps: '地图', modes: '玩法规则', effects: '场地效果' }
    : { maps: 'maps', modes: 'modes', effects: 'field effects' };
  const nothing = (
    <CodexNothing
      codex={codex}
      what={names[view]}
      behind={hits ? { maps: hits.map, modes: hits.mode, effects: hits.effect }[found].size : 0}
      onReset={() => {
        setView(found);
        setModeId('all');
        mods.setOnlyReplaced(false);
      }}
    />
  );

  return (
    <CodexPage
      codex={codex}
      title={
        zh
          ? `${maps.length} 张地图，${modes.length} 种玩法，${effects.length} 种场地效果。`
          : `${maps.length} maps, ${modes.length} modes, ${effects.length} field effects.`
      }
      mods={view === 'maps' && <ModArtBar mods={mods} count={replaced.length} unit="张" zh={zh} />}
      filters={
        <>
          <Choice<View> label={zh ? '显示内容' : 'Show'} value={view} options={views} onChange={setView} />
          {view === 'maps' && (
            <select className="xs-select" aria-label={zh ? '玩法' : 'Mode'} value={modeId} onChange={(event) => setModeId(event.target.value)}>
              <option value="all">{zh ? '所有玩法' : 'All modes'}</option>
              {modes.map((mode) => (
                <option key={mode.id} value={mode.id}>
                  {mode.name}
                </option>
              ))}
            </select>
          )}
        </>
      }
      hint={zh ? '搜索名称或说明' : 'Search names and text'}
      count={counts[view]}
      view={`${view} ${modeId} ${mods.onlyReplaced}`}
      onEnter={cells.enter}
      side={view === 'maps' && shown && <MapSide map={shown} mods={mods} zh={zh} onMode={openMode} />}
    >
      {view === 'maps' &&
        (visible.length ? (
          <div {...cells.area}>
            <CodexWall
              rows={visible}
              hits={hits?.map}
              label={zh ? '地图' : 'Maps'}
              mentioned={zh ? '说明中提到' : 'Mentioned in descriptions'}
              className="xs-codex-grid xs-codex-grid--map"
            >
              {(map, line) => (
                <CodexCell
                  shape="map"
                  name={map.name}
                  needle={needle}
                  note={line ? near(line, needle) : modesOf(map).map((mode) => mode.name).join('、') || (zh ? '未标注玩法' : 'No mode listed')}
                  aria-pressed={shown?.id === map.id}
                  onClick={() => setSelected(map.id)}
                  {...cells.cell(String(map.id))}
                >
                  <ModArt mods={mods} override={mods.pick(null, map.image)} asset={map.image} name={map.name} />
                </CodexCell>
              )}
            </CodexWall>
          </div>
        ) : (
          nothing
        ))}

      {view === 'modes' &&
        (rules.length ? (
          <div className="xs-codex-modes">
            {rules.map((mode) => (
              <section key={mode.id} className="xs-codex-column" data-mode={mode.id}>
                <h2 tabIndex={mode.id === aimed ? -1 : undefined}>
                  <span>
                    <Found text={mode.name} needle={needle} />
                  </span>
                </h2>
                <div className="xs-codex-stack">
                  <GameProse text={mode.description} needle={needle} />
                  <GameProse text={rulesOf(mode)} needle={needle} />
                </div>
                <ul className="xs-codex-grid xs-codex-grid--small" aria-label={zh ? `${mode.name}可用的地图` : `Maps for ${mode.name}`}>
                  {mapsOf(mode).map((map) => (
                    <li key={map.id}>
                      <CodexCell shape="map" name={map.name} onClick={() => openMap(map.id)}>
                        <GameArt asset={map.image} name={map.name} />
                      </CodexCell>
                    </li>
                  ))}
                </ul>
              </section>
            ))}
          </div>
        ) : (
          nothing
        ))}

      {view === 'effects' &&
        (fields.length ? (
          <>
            <p className="xs-codex-lead">{zh ? '场地效果是部分玩法中额外生效的特殊规则。' : 'Field effects are extra rules that apply in some modes.'}</p>
            <CodexWall
              rows={fields}
              hits={hits?.effect}
              label={zh ? '场地效果' : 'Field effects'}
              mentioned={zh ? '说明中提到' : 'Mentioned in descriptions'}
              className="xs-codex-rows"
            >
              {(effect) => (
                <div className="xs-codex-row">
                  <span className="xs-codex-icon xs-codex-icon--night" aria-hidden="true">
                    <GameArt asset={effect.image} name={effect.name} />
                  </span>
                  <strong className="xs-codex-row-name">
                    <span>
                      <Found text={effect.name} needle={needle} />
                    </span>
                  </strong>
                  <span className="xs-codex-row-say">
                    <Found text={gameText(effect.description)} needle={needle} />
                  </span>
                </div>
              )}
            </CodexWall>
          </>
        ) : (
          nothing
        ))}
    </CodexPage>
  );
}

function MapSide({ map, mods, zh, onMode }: { map: CodexMap; mods: ArtMods; zh: boolean; onMode: (id: number) => void }) {
  // 换一张地图，难度停在原来选的那一档，方便几张地图比着看。
  const [rank, setRank] = useKept('maps.rank', '0');
  const levels = map.difficulties ?? [];
  const level = levels[Math.min(Number(rank), levels.length - 1)];
  const special = chips.filter((chip) => map.specialChipIds?.includes(chip.id));
  const twoImages = !!map.image && !!map.sceneImage && map.image !== map.sceneImage;
  const board = map.image || map.sceneImage;
  return (
    <CodexSide id={String(map.id)} label={map.name}>
      <div className="xs-codex-figure">
        {twoImages && (
          <div className="xs-codex-scene">
            <ModArt key={map.id} mods={mods} override={mods.pick(null, map.sceneImage)} asset={map.sceneImage} name={zh ? `${map.name}的场景` : `${map.name}, scene`} preview />
          </div>
        )}
        <div className="xs-codex-board">
          <ModArt key={map.id} mods={mods} override={mods.pick(null, board)} asset={board} name={map.name} preview />
        </div>
      </div>
      <h2 className="xs-figure-line">{map.name}</h2>
      {modesOf(map).length > 0 && (
        <ul className="xs-codex-links" aria-label={zh ? '可用玩法' : 'Modes'}>
          {modesOf(map).map((mode) => (
            <li key={mode.id}>
              <button type="button" title={zh ? `查看“${mode.name}”的规则` : `Rules of ${mode.name}`} onClick={() => onMode(mode.id)}>
                {mode.name}
              </button>
            </li>
          ))}
        </ul>
      )}
      <GameProse text={map.description} />
      <ModNote override={mods.pick(map.id, map.image, map.sceneImage)} showing={mods.showMod && Boolean(mods.pick(null, map.image, map.sceneImage))} zh={zh} />

      {level && (
        <section>
          <h3 className="xs-h-section">{zh ? '挑战难度' : 'Difficulty'}</h3>
          <Choice
            label={zh ? '挑战难度' : 'Difficulty'}
            value={String(levels.indexOf(level))}
            options={levels.map((entry, index): [string, string] => [String(index), entry.name?.replace(/^难度\s*/, '') || String(index + 1)])}
            onChange={setRank}
          />
          <GameProse text={level.description} />
          {!!level.turnLimit && <Fact name={zh ? '回合上限' : 'Turn limit'}>{level.turnLimit}</Fact>}
          {!!level.monsters?.length && <Fact name={zh ? '会遇到' : 'Enemies'}>{level.monsters.map((monster) => monster.name || monster.title).join('、')}</Fact>}
        </section>
      )}

      {special.length > 0 && (
        <section>
          <h3 className="xs-h-section">{zh ? '地图专属筹码' : 'Map-only chips'}</h3>
          <ul className="xs-codex-rows">
            {special.map((chip) => (
              <li key={chip.id}>
                <Goto book="chips" id={chip.id} className="xs-codex-row">
                  <span className="xs-codex-icon" aria-hidden="true">
                    <GameArt asset={chip.image} name={chip.name} />
                  </span>
                  <strong className="xs-codex-row-name">
                    <span>{chip.name}</span>
                    {chip.qualityName && <small>{chip.qualityName}</small>}
                  </strong>
                  <span className="xs-codex-row-say">{chipText(chip)}</span>
                </Goto>
              </li>
            ))}
          </ul>
        </section>
      )}

      {map.galleryDescription && map.galleryDescription !== map.description && (
        <section>
          <h3 className="xs-h-section">{zh ? '背景' : 'Background'}</h3>
          <GameProse text={map.galleryDescription} />
        </section>
      )}
    </CodexSide>
  );
}
