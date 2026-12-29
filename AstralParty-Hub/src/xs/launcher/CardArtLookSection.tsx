import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { Link } from 'react-router-dom';
import { cardTypes, gameCatalog, plainGameText, type LibraryCard } from '../../shared/gameLibrary';
import { assetUrl, installedArtworkUrl } from '../../shared/runtime';
import {
  autoBindCardArtChoices,
  canonicalCardKey,
  CARD_ART_CROP_FIT,
  CARD_ART_CROP_FOLLOW,
  CARD_ART_MODE_CUSTOM,
  CARD_ART_MODE_FOLLOW,
  CARD_ART_MODE_VANILLA,
  countCardArtChoices,
  effectiveCardCrop,
  parseCardArtChoices,
  setCardArtCrop,
  setCardArtCustom,
  setCardArtFollow,
  setCardArtVanilla,
  type CardArtChoiceEntry,
  type CardArtCrop,
} from './cardArtPolicy';
import { Choice, SettingRow, Swap, SwitchRow, formatBytes } from './controls';
import { errorText } from './errorText';
import { EntryGlyph, Mark } from './Glyph';
import { useLaunch } from './launchController';
import { useModsHold } from './ModRows';
import { useMods, type ModItem } from './modsController';
import { notForNow, pausedNote } from './pluginIssue';
import { cardArtMediaUrl, type CardArtConfig, type CardArtMedia, type useCardArt } from './useCardArt';

type CardCategory = 'all' | 'attack' | 'defense' | 'effect' | 'dedicated' | 'edited';

interface CardRosterItem {
  imageKey: string;
  id: number;
  name: string;
  type: number;
  cost: number;
  dedicated: boolean;
  description: string;
  searchHaystack: string;
}

const CARD_ROSTER: CardRosterItem[] = (() => {
  const byKey = new Map<string, CardRosterItem>();
  const aliases = new Map<string, string[]>();
  for (const card of gameCatalog.cards as LibraryCard[]) {
    const key = canonicalCardKey(card.image);
    if (!key) continue;
    const lower = key.toLowerCase();
    const list = aliases.get(lower) ?? [];
    list.push(card.name || '', String(card.id), card.number || '');
    aliases.set(lower, list);
    if (!byKey.has(lower)) {
      byKey.set(lower, {
        imageKey: key,
        id: card.id,
        name: card.name || `#${card.id}`,
        type: card.type,
        cost: card.cost,
        dedicated: Boolean(card.dedicated),
        description: plainGameText(card.description || ''),
        searchHaystack: '',
      });
    }
  }
  const out: CardRosterItem[] = [];
  for (const [lower, item] of byKey.entries()) {
    const typeLabel = cardTypes[item.type] || '其他';
    const extra = aliases.get(lower)?.join(' ') ?? '';
    item.searchHaystack = `${item.name} ${item.imageKey} ${item.id} ${typeLabel} ${extra}`.toLowerCase();
    out.push(item);
  }
  return out;
})();

function officialCardArtUrl(imageKey: string, installationId: string): string {
  const fromGame = installedArtworkUrl(imageKey, installationId);
  if (fromGame) return fromGame;
  const catalogPath = gameCatalog.assets[imageKey];
  return catalogPath ? assetUrl(catalogPath, installationId) : '';
}

function matchesCategory(card: CardRosterItem, category: CardCategory, entry: CardArtChoiceEntry): boolean {
  if (category === 'all') return true;
  if (category === 'edited') return entry.mode !== CARD_ART_MODE_FOLLOW;
  if (category === 'dedicated') return card.dedicated;
  if (category === 'attack') return card.type === 1;
  if (category === 'defense') return card.type === 2 || card.type === 4;
  return card.type === 3 || card.type >= 5;
}

export function CardArtLookSection({
  cardArt,
  desktop,
  ready,
  tabs,
  footnote,
}: {
  cardArt: ReturnType<typeof useCardArt>;
  desktop: boolean;
  ready: boolean;
  tabs: ReactNode;
  footnote: ReactNode;
}) {
  const launch = useLaunch();
  const mods = useMods();
  const { zh, installationId } = launch;
  const { state, busy } = cardArt;

  const [query, setQuery] = useState('');
  const [category, setCategory] = useState<CardCategory>('all');
  const [selectedKey, setSelectedKey] = useState<string>(() => CARD_ROSTER[0]?.imageKey ?? '');
  const [picking, setPicking] = useState<'single' | 'batch' | null>(null);
  const [notice, setNotice] = useState<{ text: string; bad?: boolean } | null>(null);
  const [turnedOn, setTurnedOn] = useState(false);
  const [resetArmed, setResetArmed] = useState(false);
  const said = useRef<HTMLParagraphElement>(null);

  useEffect(() => {
    if (notice?.bad) said.current?.scrollIntoView({ block: 'nearest' });
  }, [notice]);

  useEffect(() => {
    if (!resetArmed) return undefined;
    const timer = window.setTimeout(() => setResetArmed(false), 4000);
    return () => window.clearTimeout(timer);
  }, [resetArmed]);

  const failed = (issue: unknown) => setNotice({ text: errorText(issue, zh), bad: true });

  const cfg = state?.config;
  const choiceMap = useMemo(() => parseCardArtChoices(cfg?.choices ?? ''), [cfg?.choices]);
  const editedCount = choiceMap.size;

  const fileByRel = useMemo(() => {
    const map = new Map<string, CardArtMedia>();
    for (const file of state?.files ?? []) {
      map.set(file.relativePath.toLowerCase(), file);
    }
    return map;
  }, [state?.files]);

  const modimgSet = useMemo(() => {
    const set = new Set<string>();
    for (const key of state?.modimgKeys ?? []) {
      set.add(canonicalCardKey(key).toLowerCase());
    }
    return set;
  }, [state?.modimgKeys]);

  const fileUsageCount = useMemo(() => {
    const counts = new Map<string, number>();
    for (const item of choiceMap.values()) {
      if (item.entry.mode === CARD_ART_MODE_CUSTOM && item.entry.file) {
        const lower = item.entry.file.toLowerCase();
        counts.set(lower, (counts.get(lower) ?? 0) + 1);
      }
    }
    return counts;
  }, [choiceMap]);

  const entryOf = (imageKey: string): CardArtChoiceEntry =>
    choiceMap.get(canonicalCardKey(imageKey).toLowerCase())?.entry ?? {
      mode: CARD_ART_MODE_FOLLOW,
      crop: CARD_ART_CROP_FOLLOW,
      file: '',
    };

  const filteredCards = useMemo(() => {
    const needle = query.trim().toLowerCase();
    return CARD_ROSTER.filter((card) => {
      const entry =
        choiceMap.get(card.imageKey.toLowerCase())?.entry ?? {
          mode: CARD_ART_MODE_FOLLOW,
          crop: CARD_ART_CROP_FOLLOW,
          file: '',
        };
      if (!matchesCategory(card, category, entry)) return false;
      if (needle && !card.searchHaystack.includes(needle)) return false;
      return true;
    });
  }, [query, category, choiceMap]);

  const selectedCard = useMemo(() => {
    const exact = CARD_ROSTER.find((card) => card.imageKey.toLowerCase() === selectedKey.toLowerCase());
    if (exact) return exact;
    return filteredCards[0] ?? CARD_ROSTER[0] ?? null;
  }, [selectedKey, filteredCards]);

  const selectedEntry = selectedCard ? entryOf(selectedCard.imageKey) : entryOf('');
  const selectedFile =
    selectedEntry.mode === CARD_ART_MODE_CUSTOM && selectedEntry.file
      ? fileByRel.get(selectedEntry.file.toLowerCase()) ?? null
      : null;
  const selectedHasModimg = selectedCard ? modimgSet.has(selectedCard.imageKey.toLowerCase()) : false;

  const issue = launch.pluginIssue ?? (launch.conflict ? launch.blocker : null);
  const noPlugin = Boolean(issue) || launch.disk?.state === 'installable';
  const cardMod = mods.items.find((item) => item.officialMod?.id === 'card-art-choice');
  const modOff = mods.ready && cardMod !== undefined && !cardMod.enabled;
  const paused = !noPlugin && Boolean(cardMod?.paused);
  const shows = !noPlugin && !modOff && !paused;
  const when = !shows
    ? ''
    : launch.action === 'running'
      ? zh ? '游戏内约 0.5 秒自动同步刷新。' : 'Syncs into the running game within half a second.'
      : zh ? '下次进入游戏即可看到。' : 'Applies on the next launch.';

  const savePatch = (patch: Partial<CardArtConfig>, done = '') => {
    setNotice(null);
    cardArt.change(patch).then(() => done && setNotice({ text: done }), failed);
  };

  const applyForSelected = (nextChoices: string, done: string, enableIfNeeded = false) => {
    const patch: Partial<CardArtConfig> = { choices: nextChoices };
    if (enableIfNeeded && cfg && !cfg.enabled) patch.enabled = true;
    savePatch(patch, done);
  };

  const pickSingleImage = async () => {
    if (!ready || busy || picking || !selectedCard || !cfg) return;
    setPicking('single');
    setNotice(null);
    try {
      const paths = await invoke<string[]>('customize_pick_files', {
        title: zh ? `为“${selectedCard.name}”选择自定义卡面图片` : `Pick custom artwork for ${selectedCard.name}`,
        filter: `${zh ? '卡面图片' : 'Card images'} (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg`,
        multi: false,
      });
      if (!paths?.length) return;
      const result = await cardArt.importImages(paths);
      const pickedFile = result.imported[0];
      if (!pickedFile) return;
      const nextChoices = setCardArtCustom(result.state.config.choices, selectedCard.imageKey, pickedFile);
      await cardArt.change({ enabled: true, choices: nextChoices });
      setNotice({
        text: zh
          ? `已将“${selectedCard.name}”替换为 ${pickedFile}。${when}`
          : `Set ${selectedCard.name} to ${pickedFile}. ${when}`,
      });
    } catch (err) {
      failed(err);
    } finally {
      setPicking(null);
    }
  };

  const pickBatchImages = async () => {
    if (!ready || busy || picking || !cfg) return;
    setPicking('batch');
    setNotice(null);
    try {
      const paths = await invoke<string[]>('customize_pick_files', {
        title: zh ? '批量导入手牌素材（PNG / JPG）' : 'Import custom card images (PNG / JPG)',
        filter: `${zh ? '卡面图片' : 'Card images'} (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg`,
        multi: true,
      });
      if (!paths?.length) return;
      const result = await cardArt.importImages(paths);
      const bound = autoBindCardArtChoices(result.state.config.choices, result.imported, CARD_ROSTER);
      if (bound.matched > 0) {
        await cardArt.change({ enabled: true, choices: bound.choices });
        setNotice({
          text: zh
            ? `已导入 ${result.imported.length} 张素材，并按文件名自动匹配 ${bound.matched} 张手牌。${when}`
            : `Imported ${result.imported.length} image(s) and auto-matched ${bound.matched} card(s). ${when}`,
        });
      } else {
        setNotice({
          text: zh
            ? `已导入 ${result.imported.length} 张素材。选中左侧手牌后，在下方素材画廊点击即可绑定。`
            : `Imported ${result.imported.length} image(s). Pick a card and click any image below to bind it.`,
        });
      }
    } catch (err) {
      failed(err);
    } finally {
      setPicking(null);
    }
  };

  const runAutoBindAll = () => {
    if (!state || !cfg || state.files.length === 0) return;
    const bound = autoBindCardArtChoices(
      cfg.choices,
      state.files.map((f) => f.relativePath),
      CARD_ROSTER,
    );
    if (bound.matched === 0) {
      setNotice({
        text: zh
          ? '未找到按牌名、编号或 UT_HandCard_ 命名的匹配图片；你可以选中卡牌后点下方素材手动指定。'
          : 'No filenames matched a card name, ID, or UT_HandCard_ key. Pick a card and click an image below.',
      });
      return;
    }
    applyForSelected(
      bound.choices,
      zh ? `已按文件名自动匹配 ${bound.matched} 张手牌。${when}` : `Auto-matched ${bound.matched} card(s) by filename. ${when}`,
      true,
    );
  };

  const removeImage = (relativePath: string) => {
    if (busy) return;
    setNotice(null);
    cardArt
      .dropImage(relativePath)
      .then(() => setNotice({ text: zh ? `已删除 ${relativePath}。` : `Deleted ${relativePath}.` }), failed);
  };

  const reading = zh ? '正在读取自定义手牌配置…' : 'Reading custom card settings…';
  const headline = !desktop
    ? zh ? '自定义手牌要在星枢启动器里操作。' : 'Custom card artwork needs the XingShu launcher.'
    : !installationId
      ? launch.target.busy ? reading : zh ? '先告诉星枢游戏装在哪，才能自定义手牌。' : 'Tell XingShu where the game is before customizing card art.'
      : !state
        ? cardArt.unread ? (zh ? '未能读取自定义手牌配置。' : 'Could not read custom card settings.') : reading
        : editedCount > 0 && issue
          ? zh ? `你的自定义手牌${issue.effect}。` : `Your custom card artwork ${issue.effect}.`
          : editedCount > 0 && paused
            ? zh ? `你的自定义手牌${notForNow(zh)}。` : 'Your custom card artwork will not show for now.'
            : editedCount > 0 && modOff
              ? zh ? '你的自定义手牌暂时不会生效。' : 'Your custom card artwork will not show for now.'
              : editedCount > 0 && noPlugin
                ? zh ? '安装星枢插件后，你的自定义手牌才会生效。' : 'Your custom card artwork takes effect once the XingShu plugin is installed.'
                : editedCount > 0 && cfg && !cfg.enabled
                  ? zh ? `已暂停自定义手牌（保留 ${editedCount} 张设置）。` : `Custom card artwork is paused (${editedCount} saved).`
                  : editedCount > 0
                    ? zh ? `已为 ${editedCount} 张手牌设置自定义卡面。` : `${editedCount} card${editedCount === 1 ? '' : 's'} customized.`
                    : zh ? '手牌现在全部跟随默认卡面。' : 'All cards are following their default artwork.';

  const effectiveCropForSelected = effectiveCardCrop(selectedEntry.crop, cfg?.cropMode ?? 0);
  const customFitStyle = effectiveCropForSelected === CARD_ART_CROP_FIT ? 'contain' : 'cover';

  return (
    <div className="xs-page xs-page--pick xs-lobby xs-cardart" data-update-busy={picking || busy ? 'true' : undefined}>
      <div className="xs-page-main">
        {tabs}
        <header className="xs-look-head">
          <h1 className="xs-h-page">{headline}</h1>
          {state ? (
            <p className="xs-muted">
              {zh
                ? `给单张手牌指定自己的 PNG / JPG 图片，或强行还原为游戏原版；与整套 modimg 卡包和平共存，并和游戏内“功能中心 → 自定义手牌”实时互通。`
                : 'Assign your own PNG / JPG picture or force vanilla artwork per card. Works alongside modimg packs and stays synced with the in-game center.'}
            </p>
          ) : Boolean(cardArt.unread) && ready ? (
            <p className="xs-muted">{errorText(cardArt.unread, zh)}</p>
          ) : null}

          {desktop && !installationId && !launch.target.busy && (
            <div className="xs-look-actions">
              <button type="button" className="xs-btn xs-btn--primary" onClick={() => launch.setLocationOpen(true)}>
                {zh ? '选择游戏位置' : 'Pick the game folder'}
              </button>
            </div>
          )}
          {!state && Boolean(cardArt.unread) && ready && (
            <div className="xs-look-actions">
              <button type="button" className="xs-btn xs-btn--primary" onClick={() => void cardArt.read()}>
                {zh ? '重试' : 'Try again'}
              </button>
            </div>
          )}

          {editedCount > 0 && issue ? (
            <div className="xs-note xs-look-note xs-lobby-note">
              <p>
                {zh
                  ? `自定义手牌由星枢插件加载。${issue.title}，这里的设置${issue.effect}。`
                  : `Custom card artwork is loaded by the XingShu plugin. ${issue.title}, so these settings ${issue.effect}.`}
              </p>
              <Link className="xs-btn xs-btn--outline xs-btn--sm" to="/extensions/launcher">
                {zh ? '前往模组页查看' : 'See the Mods page'}
              </Link>
            </div>
          ) : editedCount > 0 && paused && cardMod ? (
            <p className="xs-look-aside">
              {zh
                ? `自定义手牌由官方模组“${cardMod.name}”加载。${pausedNote(zh, launch.pausedUntil)}`
                : `Custom card artwork is loaded by “${cardMod.name}”. ${pausedNote(zh, launch.pausedUntil)}`}
            </p>
          ) : editedCount > 0 && modOff && cardMod ? (
            <CardModOffNote mod={cardMod} zh={zh} onTry={() => setTurnedOn(true)} />
          ) : editedCount > 0 && noPlugin ? (
            <p className="xs-look-aside">
              {zh ? '自定义手牌由星枢插件加载。从星枢启动游戏时会自动安装插件。' : 'Launching from XingShu installs the plugin automatically.'}
            </p>
          ) : editedCount > 0 && turnedOn && cardMod ? (
            <p className="xs-look-aside" role="status">
              {zh ? `已启用“${cardMod.name}”，下次启动游戏时生效。` : `${cardMod.name} is on. Takes effect on the next launch.`}
            </p>
          ) : null}
        </header>

        {state && (
          <>
            <section aria-labelledby="xs-cardart-roster">
              <div className="xs-cardart-bar">
                <h2 className="xs-h-section" id="xs-cardart-roster">
                  {zh ? '选择手牌' : 'Pick a card'}
                  <span className="xs-muted xs-cardart-num">
                    {filteredCards.length} / {CARD_ROSTER.length}
                  </span>
                </h2>
                <input
                  type="search"
                  className="xs-cardart-search"
                  value={query}
                  onChange={(event) => setQuery(event.target.value)}
                  placeholder={zh ? '搜牌名、类型或编号…' : 'Search card name, type or ID…'}
                  aria-label={zh ? '搜索手牌' : 'Search cards'}
                />
              </div>

              <div className="xs-cardart-filters">
                <Choice<CardCategory>
                  label={zh ? '按手牌分类筛选' : 'Filter cards by category'}
                  value={category}
                  onChange={setCategory}
                  options={[
                    ['all', zh ? '全部' : 'All'],
                    ['attack', zh ? '攻击' : 'Attack'],
                    ['defense', zh ? '防御' : 'Defense'],
                    ['effect', zh ? '效果' : 'Effect'],
                    ['dedicated', zh ? '专属' : 'Unique'],
                    ['edited', zh ? '已设' : 'Edited', editedCount > 0 ? String(editedCount) : undefined],
                  ]}
                />
              </div>

              {filteredCards.length === 0 ? (
                <p className="xs-muted xs-cardart-empty">
                  {category === 'edited' && editedCount === 0
                    ? zh ? '还没有单独设置任何手牌。点“全部”选一张卡开始替换。' : 'No cards customized yet. Switch to All to pick one.'
                    : zh ? '没有找到匹配的手牌。' : 'No matching cards found.'}
                </p>
              ) : (
                <ul className="xs-cardart-grid">
                  {filteredCards.map((card) => {
                    const entry = entryOf(card.imageKey);
                    const picked = selectedCard?.imageKey.toLowerCase() === card.imageKey.toLowerCase();
                    const customMedia =
                      entry.mode === CARD_ART_MODE_CUSTOM && entry.file
                        ? fileByRel.get(entry.file.toLowerCase()) ?? null
                        : null;
                    const effCrop = effectiveCardCrop(entry.crop, cfg?.cropMode ?? 0);
                    const artSrc = customMedia
                      ? cardArtMediaUrl(installationId, customMedia)
                      : officialCardArtUrl(card.imageKey, installationId);
                    const hasModimg = modimgSet.has(card.imageKey.toLowerCase());
                    return (
                      <li key={card.imageKey} className="xs-cardart-tile" data-on={picked || undefined}>
                        <button
                          type="button"
                          className="xs-cardart-btn"
                          aria-pressed={picked}
                          onClick={() => setSelectedKey(card.imageKey)}
                        >
                          <span className="xs-cardart-thumb">
                            <CardThumbImage
                              src={artSrc}
                              alt={card.name}
                              fit={customMedia ? (effCrop === CARD_ART_CROP_FIT ? 'contain' : 'cover') : 'cover'}
                            />
                            {entry.mode === CARD_ART_MODE_CUSTOM ? (
                              <span className="xs-cardart-badge is-custom">
                                {customMedia ? (zh ? '自定义' : 'Custom') : zh ? '缺图' : 'Missing'}
                              </span>
                            ) : entry.mode === CARD_ART_MODE_VANILLA ? (
                              <span className="xs-cardart-badge is-vanilla">{zh ? '原版' : 'Vanilla'}</span>
                            ) : hasModimg ? (
                              <span className="xs-cardart-badge is-modimg">{zh ? '卡包' : 'Pack'}</span>
                            ) : null}
                          </span>
                          <span className="xs-cardart-name">{card.name}</span>
                          <span className="xs-cardart-meta">
                            {cardTypes[card.type] || '其他'}
                            {card.cost > 0 ? (zh ? ` · ${card.cost}费` : ` · ${card.cost}`) : ''}
                          </span>
                        </button>
                      </li>
                    );
                  })}
                </ul>
              )}
            </section>

            <section aria-labelledby="xs-cardart-files-title">
              <div className="xs-look-section-head">
                <h2 className="xs-h-section" id="xs-cardart-files-title">
                  {zh ? '已添加的素材' : 'Your card images'}
                  <span className="xs-muted xs-cardart-num">{state.files.length}</span>
                </h2>
                <div className="xs-cardart-tools">
                  <button
                    type="button"
                    className="xs-link"
                    disabled={busy || Boolean(picking)}
                    onClick={() => void pickBatchImages()}
                  >
                    {zh ? '批量导入图片' : 'Import images'}
                  </button>
                  {state.files.length > 0 && (
                    <button type="button" className="xs-link" disabled={busy || Boolean(picking)} onClick={runAutoBindAll}>
                      {zh ? '按文件名自动匹配' : 'Auto-match'}
                    </button>
                  )}
                  <OpenCardArtFolder installationId={installationId} zh={zh} onFail={failed} />
                </div>
              </div>

              {state.files.length === 0 ? (
                <p className="xs-muted xs-small">
                  {zh
                    ? '素材目录（xingshu/custom_cards）目前为空。点击右侧“选择图片替换”，或上方“批量导入图片”直接添加 PNG / JPG 图片；无需改名。'
                    : 'Your xingshu/custom_cards folder is empty. Pick an image on the right or import PNG / JPG files above — no renaming needed.'}
                </p>
              ) : (
                <ul className="xs-cardart-files">
                  {state.files.map((file) => {
                    const boundHere =
                      selectedEntry.mode === CARD_ART_MODE_CUSTOM &&
                      selectedEntry.file.toLowerCase() === file.relativePath.toLowerCase();
                    const usedCount = fileUsageCount.get(file.relativePath.toLowerCase()) ?? 0;
                    return (
                      <li key={file.relativePath} className="xs-lobby-item xs-cardart-file" data-on={boundHere || undefined}>
                        <button
                          type="button"
                          className="xs-lobby-pick"
                          aria-pressed={boundHere}
                          title={file.relativePath}
                          onClick={() => {
                            if (!selectedCard || !cfg || boundHere) return;
                            const next = setCardArtCustom(cfg.choices, selectedCard.imageKey, file.relativePath);
                            applyForSelected(
                              next,
                              zh ? `已将“${selectedCard.name}”设为 ${file.fileName}。${when}` : `Set ${selectedCard.name} to ${file.fileName}. ${when}`,
                              true,
                            );
                          }}
                        >
                          <span className="xs-cardart-file-pic">
                            <CardThumbImage src={cardArtMediaUrl(installationId, file)} alt={file.fileName} fit="cover" />
                          </span>
                          <span className="xs-lobby-name">
                            {boundHere && <span className="xs-dot" aria-hidden="true" />}
                            <span>{file.relativePath}</span>
                          </span>
                          <span className="xs-lobby-facts">
                            {boundHere
                              ? zh ? '当前卡正在使用' : 'On this card'
                              : usedCount > 0
                                ? zh ? `已用于 ${usedCount} 张卡` : `Used on ${usedCount}`
                                : formatBytes(file.sizeBytes)}
                          </span>
                        </button>
                        <DeleteCardFile name={file.relativePath} zh={zh} onConfirm={() => removeImage(file.relativePath)} />
                      </li>
                    );
                  })}
                </ul>
              )}
            </section>
          </>
        )}

        {footnote}
      </div>

      {ready && (
        <aside className="xs-page-side" aria-label={zh ? '手牌预览与设置' : 'Card preview and settings'}>
          {selectedCard && state && cfg ? (
            <>
              <div className="xs-cardart-side-head">
                <div>
                  <h2 className="xs-h-section">{selectedCard.name}</h2>
                  <p className="xs-muted xs-small xs-cardart-num">
                    {cardTypes[selectedCard.type] || '其他'}
                    {selectedCard.cost > 0 ? (zh ? ` · 费用 ${selectedCard.cost}` : ` · Cost ${selectedCard.cost}`) : ''}
                    {` · ${selectedCard.imageKey}`}
                  </p>
                </div>
              </div>

              <div className="xs-cardart-compare">
                <button
                  type="button"
                  className="xs-cardart-slot"
                  data-on={selectedEntry.mode === CARD_ART_MODE_VANILLA || undefined}
                  onClick={() => {
                    if (selectedEntry.mode === CARD_ART_MODE_VANILLA) return;
                    applyForSelected(
                      setCardArtVanilla(cfg.choices, selectedCard.imageKey),
                      zh ? `已强制“${selectedCard.name}”使用游戏原版卡面。${when}` : `Forced ${selectedCard.name} to vanilla artwork. ${when}`,
                      true,
                    );
                  }}
                >
                  <span className="xs-cardart-slot-frame">
                    <CardThumbImage src={officialCardArtUrl(selectedCard.imageKey, installationId)} alt={selectedCard.name} fit="cover" />
                  </span>
                  <span className="xs-cardart-slot-label">
                    {selectedEntry.mode === CARD_ART_MODE_VANILLA && <span className="xs-dot" aria-hidden="true" />}
                    <span>{zh ? '游戏原版' : 'Vanilla'}</span>
                  </span>
                </button>

                <button
                  type="button"
                  className="xs-cardart-slot"
                  data-on={selectedEntry.mode === CARD_ART_MODE_CUSTOM || undefined}
                  onClick={() => void pickSingleImage()}
                >
                  <span className="xs-cardart-slot-frame" data-empty={!selectedFile || undefined}>
                    {selectedFile ? (
                      <CardThumbImage src={cardArtMediaUrl(installationId, selectedFile)} alt={selectedFile.fileName} fit={customFitStyle} />
                    ) : (
                      <span className="xs-lobby-none">
                        <EntryGlyph name="look" />
                        <span>{zh ? '点击选图' : 'Pick image'}</span>
                      </span>
                    )}
                  </span>
                  <span className="xs-cardart-slot-label">
                    {selectedEntry.mode === CARD_ART_MODE_CUSTOM && <span className="xs-dot" aria-hidden="true" />}
                    <span title={selectedEntry.file || undefined}>
                      {selectedEntry.mode === CARD_ART_MODE_CUSTOM
                        ? selectedFile?.fileName || (zh ? '文件已缺失' : 'Missing file')
                        : zh ? '自定义图' : 'Custom'}
                    </span>
                  </span>
                </button>
              </div>

              <div className="xs-lobby-actions">
                <button
                  type="button"
                  className="xs-btn xs-btn--primary"
                  aria-disabled={Boolean(picking) || busy || undefined}
                  aria-busy={picking === 'single' || undefined}
                  onClick={() => void pickSingleImage()}
                >
                  <Swap
                    words={zh ? ['选择图片替换', '更换自定义图', '正在导入…'] : ['Pick custom image', 'Change image', 'Importing…']}
                    now={
                      picking === 'single' && busy
                        ? zh ? '正在导入…' : 'Importing…'
                        : selectedEntry.mode === CARD_ART_MODE_CUSTOM
                          ? zh ? '更换自定义图' : 'Change image'
                          : zh ? '选择图片替换' : 'Pick custom image'
                    }
                  />
                </button>
                <button
                  type="button"
                  className="xs-btn xs-btn--outline"
                  aria-pressed={selectedEntry.mode === CARD_ART_MODE_VANILLA}
                  onClick={() =>
                    applyForSelected(
                      setCardArtVanilla(cfg.choices, selectedCard.imageKey),
                      zh ? `已强制“${selectedCard.name}”使用游戏原版卡面。${when}` : `Forced ${selectedCard.name} to vanilla artwork. ${when}`,
                      true,
                    )
                  }
                >
                  {zh ? '强制原版' : 'Force vanilla'}
                </button>
                {selectedEntry.mode !== CARD_ART_MODE_FOLLOW && (
                  <button
                    type="button"
                    className="xs-link"
                    onClick={() =>
                      applyForSelected(
                        setCardArtFollow(cfg.choices, selectedCard.imageKey),
                        zh ? `“${selectedCard.name}”已恢复跟随默认。${when}` : `${selectedCard.name} now follows default. ${when}`,
                      )
                    }
                  >
                    {zh ? '恢复跟随默认' : 'Follow default'}
                  </button>
                )}
              </div>

              {notice && (
                <p ref={said} className={notice.bad ? 'xs-lobby-say xs-setp-bad' : 'xs-lobby-say'} role={notice.bad ? 'alert' : 'status'}>
                  {notice.text}
                </p>
              )}

              <p className="xs-muted xs-small">
                {selectedEntry.mode === CARD_ART_MODE_FOLLOW
                  ? selectedHasModimg
                    ? zh ? '当前状态：跟随默认（检测到已安装外部 modimg 卡包，将优先显示卡包）。' : 'Following default (external modimg pack detected).'
                    : zh ? '当前状态：跟随默认（显示游戏原版卡面）。' : 'Following default (vanilla artwork).'
                  : selectedEntry.mode === CARD_ART_MODE_VANILLA
                    ? zh ? '当前状态：强制原版（忽略外部 modimg 卡包，始终显示官方原版卡面）。' : 'Forced vanilla (ignores external modimg packs).'
                    : zh
                      ? `当前状态：自定义图（${selectedEntry.file}）。其他玩家看到的仍为原版。`
                      : `Custom image (${selectedEntry.file}). Other players still see vanilla art.`}
              </p>

              {selectedCard.description && <p className="xs-muted xs-small xs-cardart-desc">{selectedCard.description}</p>}

              <section className="xs-setlist" aria-labelledby="xs-cardart-how">
                <h2 className="xs-h-section xs-page-section" id="xs-cardart-how">
                  {zh ? '游戏内显示方式' : 'How it shows in the game'}
                </h2>
                <div className="xs-rows">
                  <SwitchRow
                    title={zh ? '启用自定义手牌' : 'Enable custom card artwork'}
                    note={zh ? '关闭时保留所有配置，全部手牌暂回默认卡面。' : 'Turn off to pause all overrides without losing your choices.'}
                    checked={cfg.enabled}
                    onChange={(enabled) =>
                      savePatch(
                        { enabled },
                        enabled
                          ? zh ? `已启用自定义手牌。${when}` : `Enabled custom card artwork. ${when}`
                          : zh ? `已暂停自定义手牌。${when}` : `Paused custom card artwork. ${when}`,
                      )
                    }
                  />
                  {selectedEntry.mode === CARD_ART_MODE_CUSTOM && (
                    <SettingRow
                      title={zh ? '本张卡裁剪方式' : 'Crop for this card'}
                      note={zh ? '仅作用于当前选中的手牌，不选则跟随下方默认方式。' : 'Applies only to the selected card.'}
                    >
                      <Choice<'0' | '1' | '2'>
                        label={zh ? '本张卡裁剪方式' : 'Crop for this card'}
                        value={String(selectedEntry.crop) as '0' | '1' | '2'}
                        onChange={(val) => {
                          const crop = Number(val) as CardArtCrop;
                          applyForSelected(
                            setCardArtCrop(cfg.choices, selectedCard.imageKey, crop),
                            zh ? `已更新“${selectedCard.name}”裁剪方式。${when}` : `Updated crop mode for ${selectedCard.name}. ${when}`,
                          );
                        }}
                        options={[
                          ['0', zh ? '跟随默认' : 'Default'],
                          ['1', zh ? '铺满' : 'Fill'],
                          ['2', zh ? '留边' : 'Fit'],
                        ]}
                      />
                    </SettingRow>
                  )}
                  <SettingRow
                    title={zh ? '默认图片适配方式' : 'Default non-square fit'}
                    note={
                      cfg.cropMode === 1
                        ? zh ? '保留完整画面并在边缘透明留空，防止切掉角色头部。' : 'Keeps the whole picture with transparent padding.'
                        : zh ? '按 1:1 居中裁切铺满卡框，视觉最贴近原版手牌。' : 'Center-crops to 1:1 square to fill the card frame.'
                    }
                  >
                    <Choice<'0' | '1'>
                      label={zh ? '默认图片适配方式' : 'Default non-square fit'}
                      value={cfg.cropMode === 1 ? '1' : '0'}
                      onChange={(val) =>
                        savePatch(
                          { cropMode: val === '1' ? 1 : 0 },
                          zh ? `已更新默认图片适配方式。${when}` : `Updated default image fit. ${when}`,
                        )
                      }
                      options={[
                        ['0', zh ? '居中铺满' : 'Fill'],
                        ['1', zh ? '完整留边' : 'Fit'],
                      ]}
                    />
                  </SettingRow>
                  {editedCount > 0 && (
                    <SettingRow
                      title={zh ? '全部恢复默认' : 'Reset all cards'}
                      note={zh ? `当前共有 ${editedCount} 张单卡设置，清空不会删除已导入的图片。` : `Clears ${editedCount} override(s) without deleting imported files.`}
                    >
                      <button
                        type="button"
                        className="xs-btn xs-btn--outline xs-btn--sm"
                        onBlur={() => setResetArmed(false)}
                        onClick={() => {
                          if (!resetArmed) {
                            setResetArmed(true);
                            return;
                          }
                          setResetArmed(false);
                          const prevCount = countCardArtChoices(cfg.choices);
                          savePatch(
                            { choices: '' },
                            zh ? `已将 ${prevCount} 张手牌全部恢复为默认。${when}` : `Reset ${prevCount} card(s) to default. ${when}`,
                          );
                        }}
                      >
                        {resetArmed ? (zh ? '再次点击清空' : 'Click again') : zh ? '恢复默认' : 'Reset all'}
                      </button>
                    </SettingRow>
                  )}
                </div>
              </section>
            </>
          ) : (
            <div className="xs-cardart-side-empty">
              <EntryGlyph name="look" />
              <span>{zh ? '正在加载手牌预览…' : 'Loading card preview…'}</span>
            </div>
          )}
        </aside>
      )}
    </div>
  );
}

function CardThumbImage({ src, alt, fit }: { src: string; alt: string; fit: 'cover' | 'contain' }) {
  const [broken, setBroken] = useState(false);
  useEffect(() => setBroken(false), [src]);
  if (!src || broken) {
    return (
      <span className="xs-lobby-none">
        <EntryGlyph name="cards" />
      </span>
    );
  }
  return <img src={src} alt={alt} loading="lazy" decoding="async" style={{ objectFit: fit }} onError={() => setBroken(true)} />;
}

function DeleteCardFile({ name, zh, onConfirm }: { name: string; zh: boolean; onConfirm: () => void }) {
  const [armed, setArmed] = useState(false);
  useEffect(() => {
    if (!armed) return undefined;
    const timer = window.setTimeout(() => setArmed(false), 4000);
    return () => window.clearTimeout(timer);
  }, [armed]);
  return (
    <button
      type="button"
      className="xs-lobby-del"
      data-armed={armed || undefined}
      aria-label={armed ? (zh ? `再次点击，从游戏中删除 ${name}` : `Click again to delete ${name}`) : zh ? `删除 ${name}` : `Delete ${name}`}
      title={armed ? undefined : zh ? '从游戏中删除' : 'Delete from the game'}
      onBlur={() => setArmed(false)}
      onClick={() => {
        if (armed) onConfirm();
        setArmed(!armed);
      }}
    >
      {armed ? (zh ? '再次点击删除' : 'Click again') : <Mark name="close" />}
    </button>
  );
}

function OpenCardArtFolder({ installationId, zh, onFail }: { installationId: string; zh: boolean; onFail: (issue: unknown) => void }) {
  return (
    <button type="button" className="xs-link" onClick={() => void invoke('customize_open_card_art_dir', { installationId }).catch(onFail)}>
      {zh ? '打开素材文件夹' : 'Open the folder'}
    </button>
  );
}

function CardModOffNote({ mod, zh, onTry }: { mod: ModItem; zh: boolean; onTry: () => void }) {
  const mods = useMods();
  const { held, why } = useModsHold();
  const working = mods.pendingKey === mod.key;
  const failed = mods.notice?.kind === 'error' && mods.notice.about?.key === mod.key ? mods.notice.text : '';
  const words = zh ? ['启用此模组', '正在启用…'] : ['Turn it on', 'Turning on…'];
  return (
    <div className="xs-note xs-look-note xs-lobby-note">
      <p role={failed ? 'alert' : undefined}>
        {failed ||
          (zh
            ? `自定义手牌由官方模组“${mod.name}”加载，它尚未启用。${why}`
            : `Custom card artwork is loaded by the official mod “${mod.name}”, which is off. ${why}`)}
      </p>
      <button
        type="button"
        className="xs-btn xs-btn--outline xs-btn--sm"
        aria-disabled={held || working || undefined}
        aria-busy={working || undefined}
        onClick={() => {
          if (held || working) return;
          onTry();
          void mods.toggle(mod);
        }}
      >
        <Swap words={words} now={words[working ? 1 : 0]} />
      </button>
    </div>
  );
}
