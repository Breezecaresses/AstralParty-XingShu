import { Component, lazy, memo, Suspense, useCallback, useEffect, useMemo, useState, type ReactNode } from 'react';
import { Link, useLocation } from 'react-router-dom';
import { cardTypes, gameCatalog, libraryCharacterName } from '../../../../shared/gameLibrary';
import type { LibraryCard } from '../../../../shared/gameLibrary';
import { assetUrl, installedArtworkUrl } from '../../../../shared/runtime';
import { Choice } from '../../controls';
import { useLibrary, type Library } from '../useLibrary';
import {
  altArts,
  cardById,
  cards,
  cardText,
  characters,
  CodexCell,
  CodexNothing,
  CodexPage,
  CodexSide,
  CodexWall,
  GameArt,
  GameProse,
  Goto,
  ModArt,
  ModArtBar,
  ModNote,
  near,
  ranked,
  useArtMods,
  useCells,
  useCodex,
  useKept,
  usePicked,
  type AltArt,
  type ArtMods,
} from './art';

const SpineCardArt = lazy(() => import('../../../../pages/player/SpineCardArt'));

type SpineAsset = { skeleton: string; atlas: string; animation?: string; poster?: string };
/** 左边的一格：一张卡，或者它的一张异画。 */
type Entry = { id: number; card: LibraryCard; art: AltArt | null };
type Tab = 'cards' | 'dedicated' | 'art';

const spineAssets = (gameCatalog as unknown as { spineAssets?: Record<string, SpineAsset> }).spineAssets ?? {};
const usedTypes = [...new Set(cards.map((card) => card.type))].sort((a, b) => a - b);
const typeName = (card: LibraryCard) => cardTypes[card.type] || '其他';
const entryOf = (card: LibraryCard, art: AltArt | null = null): Entry => ({ id: art?.id ?? card.id, card, art });
type CardVersion = { owner: Entry; art: AltArt | null };
// 搜索、类型或模组筛选可能直接换掉选中格。临时切换的原画和异画都只属于原来的格子。
function shownEntry(picked: Entry, version?: CardVersion): Entry {
  return version?.owner === picked ? entryOf(picked.card, version.art) : picked;
}

const cardShelf = cards.map(card => entryOf(card));
const dedicatedShelf = cardShelf.filter(entry => entry.card.dedicated);
const artShelf = altArts.flatMap(art => {
  const card = cardById.get(art.cardId);
  return card ? [entryOf(card, art)] : [];
});
/** 异画都叫“某某（异画）”，在写明了是异画的地方，括号里的是多余的。 */
const artName = (art: AltArt) => art.name.replace(/（异画）$/, '');
/** 哪些角色的技能会用到这张卡。 */
const usersOf = (card: LibraryCard) =>
  characters.filter((one) => [...one.skills, ...one.pveSkills].some((skill) => skill.description.includes(`[Astral=Card:${card.id}]`)));

/** 这张卡面被哪个模组换了。原卡面和异画是两张图，换了一张，另一张还是原来的。 */
const modOf = (mods: Pick<ArtMods, 'pick'>, { card, art }: Pick<Entry, 'card' | 'art'>) => (art ? mods.pick(null, art.image || card.image) : mods.pick(card.id, card.image));

// 方向键只会改变选中格和焦点格。保留其他格的图片、名称和高亮，不重复查素材。
const CardTile = memo(function CardTile({
  entry, mods, needle, line, zh, ownership, active, select, ...cell
}: ReturnType<ReturnType<typeof useCells>['cell']> & {
  entry: Entry; mods: ArtMods; needle: string; line: string; zh: boolean;
  ownership: string; active: boolean; select: (id: number) => void;
}) {
  const { card, art, id } = entry;
  return (
    <CodexCell
      name={art ? artName(art) : card.name || `#${card.id}`}
      needle={needle}
      note={
        line
          ? near(line, needle)
          : art
            ? ownership || (zh ? '异画' : 'Alternate art')
            : `${typeName(card)}${card.cost > 0 ? (zh ? `，费用 ${card.cost}` : `, cost ${card.cost}`) : ''}`
      }
      aria-pressed={active}
      onClick={() => select(id)}
      {...cell}
    >
      <CardStill entry={entry} mods={mods} />
    </CodexCell>
  );
});

/** 一张卡面的静态图。异画没有现成的图时，用它动画的封面垫上。preview 见 ModArt。 */
function CardStill({ entry, mods, preview = false }: { entry: Entry; mods: ArtMods; preview?: boolean }) {
  const { card, art } = entry;
  const asset = art?.image || card.image;
  const name = art?.name || card.name;
  const override = modOf(mods, entry);
  const replaced = !!override && (override.enabled || preview) && mods.showMod;
  const poster = !replaced && art?.spine && !installedArtworkUrl(asset, mods.installationId) ? spineAssets[art.spine]?.poster : undefined;
  if (poster) {
    const back = art?.image && gameCatalog.assets[art.image] ? assetUrl(gameCatalog.assets[art.image], mods.installationId) : undefined;
    return (
      <img
        className="xs-art"
        src={assetUrl(poster, mods.installationId)}
        alt={name}
        loading="lazy"
        style={back ? { backgroundImage: `url("${back}")`, backgroundSize: 'cover', backgroundPosition: 'center' } : undefined}
      />
    );
  }
  return <ModArt mods={mods} override={override} asset={asset} name={name} preview={preview} />;
}

/** 一张异画的动画：视频或者 Spine，也可能没有。 */
const videoOf = (art: AltArt | null) => (art?.video && gameCatalog.assets[art.video] ? assetUrl(gameCatalog.assets[art.video]) : undefined);
const spineOf = (art: AltArt | null) => (art?.spine ? spineAssets[art.spine] : undefined);

/** 动画出了错只丢掉动画。从游戏里读不到动画文件时，播放器收场会抛错，不拦住的话整个启动器都变成报错画面。 */
class MotionOnly extends Component<{ children: ReactNode }, { broken: boolean }> {
  state = { broken: false };
  static getDerivedStateFromError = () => ({ broken: true });
  render() {
    return this.state.broken ? null : this.props.children;
  }
}

/** 右边的大卡面。play：把动画叠在静态图上；放不了就告诉外面，停在静态图。 */
function CardFigure({ entry, mods, play, onFail }: { entry: Entry; mods: ArtMods; play: boolean; onFail: () => void }) {
  const { card, art } = entry;
  const [ready, setReady] = useState(false);
  const video = videoOf(art);
  const spine = spineOf(art);
  useEffect(() => setReady(false), [play]);
  return (
    <div className="xs-codex-figure xs-codex-figure--card">
      {play && ready ? <GameArt asset={art?.image || card.image} name={art?.name || card.name} /> : <CardStill entry={entry} mods={mods} preview />}
      {play && video && <video src={video} muted autoPlay loop playsInline preload="metadata" onError={onFail} aria-label={art?.name || card.name} />}
      {spine && (
        <MotionOnly>
          {play && (
            <Suspense fallback={null}>
              <SpineCardArt
                asset={{ ...spine, skeleton: assetUrl(spine.skeleton, mods.installationId), atlas: assetUrl(spine.atlas, mods.installationId) }}
                onReady={() => setReady(true)}
                onError={onFail}
              />
            </Suspense>
          )}
        </MotionOnly>
      )}
    </div>
  );
}

/** 标不出哪些异画是自己的时，最底下写什么：“玩家资料”前后的两截。还在读就先不写。 */
function footWords(phase: Library['phase'], zh: boolean): [string, string] | null {
  if (phase === 'reading') return null;
  if (phase === 'failed') {
    return zh
      ? ['未能读取账号资料，暂时无法标出你拥有的异画。请前往', '查看原因。']
      : ['Your account data could not be read, so the art you own is not marked. See why in ', '.'];
  }
  if (phase === 'pick') return zh ? ['要查看自己拥有的异画，请先前往', '选择账号。'] : ['To see which you own, pick an account in ', '.'];
  return zh ? ['要查看自己拥有的异画，请先前往', '同步一次游戏数据。'] : ['To see which you own, sync your account in ', '.'];
}

/** 卡牌图鉴：左边是卡面，点一张在右边看大图、效果和它的异画。 */
export function CardsPage() {
  const codex = useCodex('cards');
  const { zh, hits, needle, setQuery } = codex;
  const library = useLibrary(false, 'inventory');
  const mods = useArtMods('card');
  // 从玩家资料的“异画”过来，先看异画。返回来时看的是记着的那一栏，不再管它。
  const forArt = (useLocation().state as { xsTab?: string } | null)?.xsTab === 'art';
  const [tab, setTab] = useKept<Tab>('cards.tab', forArt || (hits && !hits.card.size && hits.art.size) ? 'art' : 'cards');
  const [type, setType] = useKept('cards.type', 'all');
  const [selected, setSelected] = useKept('cards.selected', 0);
  /** 右边临时换着看的卡面版本；undefined 表示就看左边点的那张。 */
  const [version, setVersion] = useState<CardVersion>();
  const [motion, setMotion] = useKept('motion', true);

  const ownedArts = library.account?.snapshot.altArts;
  const ownedIds = useMemo(() => ownedArts && new Set(ownedArts), [ownedArts]);
  const owned = (art: AltArt) => (!ownedIds ? '' : ownedIds.has(art.id) ? (zh ? '已拥有' : 'Owned') : zh ? '未拥有' : 'Not owned');
  /** 这一栏里的全部，还没按搜索和类型筛。 */
  const shelf = tab === 'art' ? artShelf : tab === 'dedicated' ? dedicatedShelf : cardShelf;
  const { pick, onlyReplaced } = mods;
  const replaced = useMemo(() => shelf.filter(entry => modOf({ pick }, entry)), [shelf, pick]);
  const matches = tab === 'art' ? hits?.art : hits?.card;
  const entries = useMemo(() => {
    const ordered = ranked(onlyReplaced ? replaced : shelf, matches);
    return type === 'all' || tab === 'art' ? ordered : ordered.filter(({ card }) => card.type === Number(type));
  }, [onlyReplaced, replaced, shelf, matches, type, tab]);

  const picked = entries.find((entry) => entry.id === selected) ?? entries[0];
  const select = useCallback((id: number) => {
    setSelected(id);
    setVersion(undefined);
  }, [setSelected]);
  const cells = useCells(entries.map((entry) => String(entry.id)), String(picked?.id), (key) => select(Number(key)));
  const openCard = (id: number) => {
    setTab('cards');
    setQuery('');
    setType('all');
    mods.setOnlyReplaced(false);
    select(id);
    cells.reveal(String(id), { focus: true });
  };
  usePicked(openCard, () => cells.reveal(String(selected)));

  const shown = picked && shownEntry(picked, version);
  const foot = tab === 'art' && !ownedArts && footWords(library.phase, zh);
  const dedicatedHits = hits && dedicatedShelf.filter(entry => hits.card.has(entry.id)).length;
  const tabs: Array<[Tab, string, string?]> = [
    ['cards', zh ? '全部卡牌' : 'All', hits ? String(hits.card.size) : undefined],
    ['dedicated', zh ? '角色专属' : 'Character', hits ? String(dedicatedHits) : undefined],
    ['art', zh ? '异画' : 'Alternate art', hits ? String(hits.art.size) : undefined],
  ];

  return (
    <CodexPage
      codex={codex}
      title={zh ? `一共 ${cards.length} 张卡牌，${altArts.length} 张异画。` : `${cards.length} cards and ${altArts.length} alternate arts.`}
      mods={<ModArtBar mods={mods} count={replaced.length} unit="张" zh={zh} />}
      filters={
        <>
          <Choice<Tab>
            label={zh ? '显示范围' : 'Show'}
            value={tab}
            options={tabs}
            onChange={(next) => {
              setTab(next);
              setVersion(undefined);
            }}
          />
          {tab !== 'art' && (
            <select className="xs-select" aria-label={zh ? '卡牌类型' : 'Card type'} value={type} onChange={(event) => setType(event.target.value)}>
              <option value="all">{zh ? '所有类型' : 'All types'}</option>
              {usedTypes.map((id) => (
                <option key={id} value={id}>
                  {cardTypes[id] || '其他'}
                </option>
              ))}
            </select>
          )}
        </>
      }
      hint={zh ? '搜索名称、效果或编号' : 'Search names and effects'}
      count={zh ? `${entries.length} 张` : `${entries.length}`}
      view={`${tab} ${type} ${mods.onlyReplaced}`}
      onEnter={cells.enter}
      side={
        shown && (
          <CardSide
            entry={shown}
            mods={mods}
            motion={motion}
            needle={needle}
            owned={owned}
            zh={zh}
            onMotion={() => setMotion(!motion)}
            onVersion={art => setVersion({ owner: picked, art })}
            onCard={openCard}
          />
        )
      }
    >
      {entries.length ? (
        <div {...cells.area}>
          <CodexWall
            rows={entries}
            hits={tab === 'art' ? hits?.art : hits?.card}
            label={zh ? '卡牌' : 'Cards'}
            mentioned={zh ? '效果中提到' : 'Mentioned in effects'}
            className="xs-codex-grid"
          >
            {(entry, line) => (
              <CardTile
                entry={entry}
                mods={mods}
                needle={needle}
                line={line}
                zh={zh}
                ownership={entry.art ? owned(entry.art) : ''}
                active={picked?.id === entry.id}
                select={select}
                {...cells.cell(String(entry.id))}
              />
            )}
          </CodexWall>
          {foot && (
            <p className="xs-codex-foot">
              {foot[0]}
              <Link className="xs-link xs-inline-link" to="/player/profile">
                {zh ? '玩家资料' : 'Player profile'}
              </Link>
              {foot[1]}
            </p>
          )}
        </div>
      ) : (
        <CodexNothing
          codex={codex}
          what={zh ? '卡牌' : 'cards'}
          behind={hits ? hits.card.size || hits.art.size : 0}
          onReset={() => {
            setTab(hits && !hits.card.size ? 'art' : 'cards');
            setType('all');
            mods.setOnlyReplaced(false);
          }}
        />
      )}
    </CodexPage>
  );
}

function CardSide({
  entry,
  mods,
  motion,
  needle,
  owned,
  zh,
  onMotion,
  onVersion,
  onCard,
}: {
  entry: Entry;
  mods: ArtMods;
  motion: boolean;
  needle: string;
  owned: (art: AltArt) => string;
  zh: boolean;
  onMotion: () => void;
  onVersion: (art: AltArt | null) => void;
  onCard: (id: number) => void;
}) {
  const { card, art } = entry;
  const mod = modOf(mods, entry);
  /** 哪一张的动画放不了：它就是一张静态图，不给“停止动画”。 */
  const figure = `${mods.channel}:${mods.installationId}:${entry.id}`;
  const [stuck, setStuck] = useState('');
  const moves = !!(videoOf(art) || spineOf(art)) && stuck !== figure && !(mod && mods.showMod);
  const versions = useMemo(() => altArts.filter(one => one.cardId === card.id), [card]);
  const related = useMemo(() => card.relatedCards.flatMap(id => (id !== card.id && cardById.get(id)) || []), [card]);
  const users = useMemo(() => usersOf(card), [card]);
  const name = art?.name || card.name || `#${card.id}`;
  return (
    <CodexSide id={String(card.id)} label={name}>
      <div className="xs-codex-face">
        <CardFigure key={figure} entry={entry} mods={mods} play={moves && motion} onFail={() => setStuck(figure)} />
        <div className="xs-codex-named">
          <h2 className="xs-figure-line">{name}</h2>
          {moves && (
            <button type="button" className="xs-link" onClick={onMotion}>
              {motion ? (zh ? '停止动画' : 'Stop') : zh ? '播放动画' : 'Play'}
            </button>
          )}
          <div className="xs-chip-row">
            <span className="xs-tag xs-tag--plain">{typeName(card)}</span>
            {card.cost > 0 && <span className="xs-tag xs-tag--plain">{zh ? `费用 ${card.cost}` : `Cost ${card.cost}`}</span>}
            {card.dedicated && <span className="xs-tag xs-tag--plain">{zh ? '角色专属' : 'Character card'}</span>}
            {art && owned(art) && <span className="xs-tag xs-tag--plain">{owned(art)}</span>}
          </div>
        </div>
      </div>
      <GameProse text={cardText(card)} needle={needle} except={card.id} empty={zh ? '游戏未提供这张卡牌的效果说明。' : 'The game gives no description.'} />
      {art && art.description !== art.name && <GameProse text={art.description} />}
      <ModNote override={mod} showing={mods.showMod} zh={zh} />
      {card.comment && <GameProse text={card.comment} />}

      {versions.length > 0 && (
        <section>
          <h3 className="xs-h-section">{zh ? '卡面' : 'Art'}</h3>
          <ul className="xs-codex-grid xs-codex-grid--small">
            {[null, ...versions].map((one) => (
              <li key={one?.id ?? 0}>
                <CodexCell name={one ? (zh ? '异画' : 'Alternate') : zh ? '原卡面' : 'Original'} aria-pressed={art?.id === one?.id} onClick={() => onVersion(one)}>
                  <CardStill entry={entryOf(card, one)} mods={mods} />
                </CodexCell>
              </li>
            ))}
          </ul>
        </section>
      )}
      {users.length > 0 && (
        <section>
          <h3 className="xs-h-section">{zh ? '哪些角色会用到' : 'Used by'}</h3>
          <ul className="xs-codex-links">
            {users.map((one) => (
              <li key={one.id}>
                <Goto book="characters" id={one.id}>
                  {libraryCharacterName(one)}
                </Goto>
              </li>
            ))}
          </ul>
        </section>
      )}
      {related.length > 0 && (
        <section>
          <h3 className="xs-h-section">{zh ? '相关卡牌' : 'Related cards'}</h3>
          <ul className="xs-codex-grid xs-codex-grid--small">
            {related.map((one) => (
              <li key={one.id}>
                <CodexCell name={one.name || `#${one.id}`} onClick={() => onCard(one.id)}>
                  <CardStill entry={entryOf(one)} mods={mods} />
                </CodexCell>
              </li>
            ))}
          </ul>
        </section>
      )}
      <p className="xs-codex-number">{zh ? `卡牌编号 ${card.number || card.id}` : `Card ${card.number || card.id}`}</p>
    </CodexSide>
  );
}
