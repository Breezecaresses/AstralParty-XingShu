import React, { useEffect, useMemo, useRef, useState } from 'react';
import { Plus, Search, X } from 'lucide-react';
import { useTranslation } from '../../i18n';
import {
  ALL_GAME_EMOTES,
  ANIMATED_GAME_EMOTES,
  DEFAULT_REACTION_EMOTE_ID,
  FEATURED_EMOTE_IDS,
  GAME_EMOTE_GROUPS,
  emoteImageUrl,
  findEmoteMeta,
} from '../../shared/gameEmotes';
import {
  setPlatformModReaction,
  usePlatformAccount,
} from '../../shared/platformAccountClient';
import type { WorkshopReactionCount } from '../../shared/workshopClient';

export interface EmoteReactionUpdate {
  reactions: WorkshopReactionCount[];
  reactionTotal: number;
  viewerEmoteId: string | null;
  viewerEmoteIds?: string[];
}

interface EmoteReactionBarProps {
  modId: string;
  reactions?: WorkshopReactionCount[];
  reactionTotal?: number;
  viewerEmoteId?: string | null;
  viewerEmoteIds?: string[];
  mode: 'card' | 'detail';
  onUpdated?: (next: EmoteReactionUpdate) => void;
}

export const EmoteReactionBar: React.FC<EmoteReactionBarProps> = ({
  modId,
  reactions = [],
  viewerEmoteId,
  viewerEmoteIds,
  mode,
  onUpdated,
}) => {
  const { locale } = useTranslation();
  const zh = locale === 'zh-CN';
  const platform = usePlatformAccount();

  const [pickerOpen, setPickerOpen] = useState(false);
  const [alignRight, setAlignRight] = useState(false);
  const [busy, setBusy] = useState(false);
  const [searchText, setSearchText] = useState('');
  const [selectedCharId, setSelectedCharId] = useState<string>('featured');
  const [errMsg, setErrMsg] = useState('');
  const [tabsDragging, setTabsDragging] = useState(false);
  const [pillsDragging, setPillsDragging] = useState(false);
  const wrapRef = useRef<HTMLDivElement | null>(null);
  const pillsScrollRef = useRef<HTMLDivElement | null>(null);
  const pillsDragRef = useRef<{ active: boolean; startY: number; startScroll: number; moved: boolean; suppressUntil: number }>({
    active: false,
    startY: 0,
    startScroll: 0,
    moved: false,
    suppressUntil: 0,
  });
  const charTabsRef = useRef<HTMLDivElement | null>(null);
  const tabDragRef = useRef<{ active: boolean; startX: number; startScroll: number; moved: boolean; suppressUntil: number }>({
    active: false,
    startX: 0,
    startScroll: 0,
    moved: false,
    suppressUntil: 0,
  });

  const activeEmoteIds = useMemo(() => {
    const fromSnap = platform.reactionsMulti[modId];
    if (fromSnap && fromSnap.length > 0) return fromSnap;
    const singleSnap = platform.reactions[modId];
    if (singleSnap) return [singleSnap];
    if (viewerEmoteIds && viewerEmoteIds.length > 0) return viewerEmoteIds;
    return viewerEmoteId ? [viewerEmoteId] : [];
  }, [platform.reactionsMulti, platform.reactions, modId, viewerEmoteIds, viewerEmoteId]);

  const activeEmoteSet = useMemo(() => new Set(activeEmoteIds), [activeEmoteIds]);
  const activeEmoteId = activeEmoteIds[0] ?? null;

  useEffect(() => {
    if (!pickerOpen) return;
    const onPointerDown = (e: MouseEvent) => {
      if (wrapRef.current && !wrapRef.current.contains(e.target as Node)) {
        setPickerOpen(false);
      }
    };
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape') setPickerOpen(false);
    };
    const onOtherPicker = (e: Event) => {
      if ((e as CustomEvent<string>).detail !== modId) {
        setPickerOpen(false);
      }
    };
    window.addEventListener('mousedown', onPointerDown);
    window.addEventListener('keydown', onKeyDown);
    window.addEventListener('xs:emote-picker-open', onOtherPicker as EventListener);
    return () => {
      window.removeEventListener('mousedown', onPointerDown);
      window.removeEventListener('keydown', onKeyDown);
      window.removeEventListener('xs:emote-picker-open', onOtherPicker as EventListener);
    };
  }, [pickerOpen, modId]);

  const displayedPills = useMemo(() => {
    const base = [...reactions];
    const existingIds = new Set(base.map((r) => r.emoteId));
    for (const eid of activeEmoteIds) {
      if (!existingIds.has(eid)) {
        base.unshift({ emoteId: eid, count: 1 });
        existingIds.add(eid);
      }
    }
    return base;
  }, [reactions, activeEmoteIds]);

  const hiddenCount = 0;

  const visibleEmotes = useMemo(() => {
    const q = searchText.trim().toLowerCase();
    if (q) {
      return ALL_GAME_EMOTES.filter(
        (em) =>
          em.name.toLowerCase().includes(q) ||
          em.characterName.toLowerCase().includes(q) ||
          em.characterEnName.toLowerCase().includes(q) ||
          em.id.toLowerCase().includes(q),
      ).slice(0, 72);
    }
    if (selectedCharId === 'featured') {
      const featuredSet = new Set(FEATURED_EMOTE_IDS);
      return ALL_GAME_EMOTES.filter((em) => featuredSet.has(em.id));
    }
    if (selectedCharId === 'animated') {
      return ANIMATED_GAME_EMOTES;
    }
    if (selectedCharId === 'all') {
      return ALL_GAME_EMOTES.slice(0, 96);
    }
    const group = GAME_EMOTE_GROUPS.find((g) => g.id === selectedCharId);
    return group ? group.emotes : [];
  }, [searchText, selectedCharId]);

  const triggerReaction = async (
    emoteId: string,
    action: 'toggle' | 'set' | 'remove' | 'clear' = 'toggle',
    closeAfter = false,
  ) => {
    if (busy) return;
    setBusy(true);
    setErrMsg('');
    try {
      const res = await setPlatformModReaction(modId, emoteId, action);
      onUpdated?.({
        reactions: res.reactions,
        reactionTotal: res.reactionTotal,
        viewerEmoteId: res.viewerEmoteId,
        viewerEmoteIds: res.viewerEmoteIds,
      });
      if (closeAfter) setPickerOpen(false);
    } catch (err) {
      setErrMsg(err instanceof Error ? err.message : String(err));
    } finally {
      setBusy(false);
    }
  };

  const togglePicker = (e: React.MouseEvent) => {
    e.preventDefault();
    e.stopPropagation();
    setErrMsg('');
    setPickerOpen((prev) => {
      const next = !prev;
      if (next) {
        if (wrapRef.current && typeof window !== 'undefined') {
          const rect = wrapRef.current.getBoundingClientRect();
          setAlignRight(rect.left + 372 > window.innerWidth - 12);
        }
        window.dispatchEvent(new CustomEvent('xs:emote-picker-open', { detail: modId }));
      }
      return next;
    });
  };

  const activeMeta = activeEmoteId ? findEmoteMeta(activeEmoteId) : null;
  const triggerEmoteSrc = emoteImageUrl(activeEmoteId || DEFAULT_REACTION_EMOTE_ID);

  return (
    <div
      ref={wrapRef}
      className={`mr-emote-bar ${mode === 'detail' ? 'is-detail' : 'is-card'} ${pickerOpen ? 'is-open' : ''}`}
      onClick={(e) => e.stopPropagation()}
    >
      <div
        ref={pillsScrollRef}
        className={`mr-emote-pills-scroll ${pillsDragging ? 'is-dragging' : ''}`}
        onPointerDown={(e) => e.stopPropagation()}
        onMouseDown={(e) => {
          if (e.button !== 0) return;
          const el = pillsScrollRef.current;
          if (!el || el.scrollHeight <= el.clientHeight + 2) return;
          e.stopPropagation();
          pillsDragRef.current = {
            active: true,
            startY: e.clientY,
            startScroll: el.scrollTop,
            moved: false,
            suppressUntil: pillsDragRef.current.suppressUntil,
          };
          const onMove = (mv: MouseEvent) => {
            if (!pillsDragRef.current.active) return;
            const dy = mv.clientY - pillsDragRef.current.startY;
            if (!pillsDragRef.current.moved && Math.abs(dy) > 5) {
              pillsDragRef.current.moved = true;
              setPillsDragging(true);
            }
            if (pillsDragRef.current.moved) {
              el.scrollTop = pillsDragRef.current.startScroll - dy;
              mv.preventDefault();
            }
          };
          const onUp = () => {
            if (pillsDragRef.current.moved) {
              pillsDragRef.current.suppressUntil = Date.now() + 180;
            }
            pillsDragRef.current.active = false;
            pillsDragRef.current.moved = false;
            setPillsDragging(false);
            window.removeEventListener('mousemove', onMove);
            window.removeEventListener('mouseup', onUp);
          };
          window.addEventListener('mousemove', onMove);
          window.addEventListener('mouseup', onUp);
        }}
        onClickCapture={(e) => {
          if (Date.now() < pillsDragRef.current.suppressUntil) {
            e.preventDefault();
            e.stopPropagation();
          }
        }}
      >
        {displayedPills.map((item) => {
          const meta = findEmoteMeta(item.emoteId);
          const isMine = activeEmoteSet.has(item.emoteId);
          const label = meta
            ? `${zh ? meta.characterName : meta.characterEnName} · ${meta.name}`
            : item.emoteId;
          return (
            <button
              key={item.emoteId}
              type="button"
              disabled={busy}
              className={`mr-emote-pill ${isMine ? 'is-active' : ''}`}
              title={
                isMine
                  ? `${label}（${zh ? '再次点击取消此表情回应' : 'Click to remove this sticker'}）`
                  : `${label}（${zh ? '点击叠加此角色表情回应' : 'Click to add this sticker'}）`
              }
              onClick={(e) => {
                e.preventDefault();
                e.stopPropagation();
                void triggerReaction(item.emoteId, 'toggle', false);
              }}
            >
              <img src={emoteImageUrl(item.emoteId)} alt={label} loading="lazy" />
              <span className="mr-tabular">{item.count}</span>
            </button>
          );
        })}

        {hiddenCount > 0 && (
          <span className="mr-emote-more" title={zh ? '打开表情面板查看全部' : 'Open picker for all'}>
            +{hiddenCount}
          </span>
        )}

        {mode === 'detail' ? (
          <button
            type="button"
            className={`mr-emote-trigger-btn ${activeEmoteIds.length > 0 ? 'is-active' : ''}`}
            aria-expanded={pickerOpen}
            aria-label={zh ? '添加或管理角色表情包回应（支持多选）' : 'Add character sticker reactions'}
            title={
              activeEmoteIds.length > 0
                ? zh
                  ? `已回应 ${activeEmoteIds.length} 个表情，点击继续添加或取消`
                  : `${activeEmoteIds.length} stickers reacted · click to add more`
                : zh
                  ? '使用游戏内角色表情包回应（支持多选）'
                  : 'React with Astral Party stickers'
            }
            onClick={togglePicker}
          >
            <img
              src={triggerEmoteSrc}
              alt=""
              className={activeEmoteIds.length > 0 ? 'is-selected-sticker' : 'is-default-sticker'}
            />
            <span>
              {activeEmoteIds.length > 0
                ? zh
                  ? `加表情 (${activeEmoteIds.length})`
                  : `Add (${activeEmoteIds.length})`
                : zh
                  ? '表情回应'
                  : 'React'}
            </span>
            <Plus size={13} />
          </button>
        ) : (
          <button
            type="button"
            className={`mr-emote-add-btn ${activeEmoteIds.length > 0 ? 'is-active' : ''}`}
            aria-expanded={pickerOpen}
            aria-label={zh ? '添加或管理角色表情包（支持多选）' : 'Add character stickers'}
            title={
              activeEmoteIds.length > 0
                ? zh
                  ? `已回应 ${activeEmoteIds.length} 个角色表情，点击继续添加或取消`
                  : `${activeEmoteIds.length} stickers reacted · click to add more`
                : zh
                  ? '点击选择《吉星派对》角色表情包回应（支持多选）'
                  : 'React with Astral Party character stickers'
            }
            onClick={togglePicker}
          >
            <img
              src={triggerEmoteSrc}
              alt=""
              className="mr-emote-add-sticker"
            />
            <span>
              {activeEmoteIds.length > 0
                ? zh
                  ? `加表情 (${activeEmoteIds.length})`
                  : `Add (${activeEmoteIds.length})`
                : zh
                  ? '加表情'
                  : 'React'}
            </span>
            <Plus size={12} />
          </button>
        )}
      </div>

      {pickerOpen && (
        <div
          className={`mr-emote-popover ${alignRight ? 'is-right' : 'is-left'}`}
          role="dialog"
          aria-label={zh ? '选择游戏内角色表情包' : 'Astral Party Sticker Picker'}
        >
          <div className="mr-emote-pop-head">
            <div className="mr-emote-search-box">
              <Search size={13} />
              <input
                type="text"
                value={searchText}
                onChange={(e) => setSearchText(e.target.value)}
                placeholder={zh ? '搜索角色名或表情名…' : 'Search character or sticker…'}
                autoFocus
              />
              {searchText && (
                <button type="button" onClick={() => setSearchText('')} aria-label={zh ? '清空搜索' : 'Clear'}>
                  <X size={12} />
                </button>
              )}
            </div>
            <button
              type="button"
              className="mr-emote-close-btn"
              onClick={() => setPickerOpen(false)}
              aria-label={zh ? '关闭表情面板' : 'Close'}
            >
              <X size={14} />
            </button>
          </div>

          {!searchText.trim() && (
            <div
              ref={charTabsRef}
              className={`mr-emote-char-tabs ${tabsDragging ? 'is-dragging' : ''}`}
              role="tablist"
              aria-label={zh ? '按角色筛选' : 'Filter by character'}
              onPointerDown={(e) => {
                if (e.button !== 0) return;
                const el = charTabsRef.current;
                if (!el) return;
                tabDragRef.current = {
                  active: true,
                  startX: e.clientX,
                  startScroll: el.scrollLeft,
                  moved: false,
                  suppressUntil: tabDragRef.current.suppressUntil,
                };
              }}
              onPointerMove={(e) => {
                const st = tabDragRef.current;
                const el = charTabsRef.current;
                if (!st.active || !el) return;
                const dx = e.clientX - st.startX;
                if (!st.moved && Math.abs(dx) > 4) {
                  st.moved = true;
                  setTabsDragging(true);
                  try {
                    el.setPointerCapture(e.pointerId);
                  } catch {
                    // Ignore capture errors on synthetic events.
                  }
                }
                if (st.moved) {
                  e.preventDefault();
                  el.scrollLeft = st.startScroll - dx;
                }
              }}
              onPointerUp={(e) => {
                const st = tabDragRef.current;
                if (!st.active) return;
                if (st.moved) {
                  st.suppressUntil = performance.now() + 160;
                  try {
                    charTabsRef.current?.releasePointerCapture(e.pointerId);
                  } catch {
                    // Ignore.
                  }
                }
                st.active = false;
                st.moved = false;
                setTabsDragging(false);
              }}
              onPointerCancel={() => {
                tabDragRef.current.active = false;
                tabDragRef.current.moved = false;
                setTabsDragging(false);
              }}
              onClickCapture={(e) => {
                if (performance.now() < tabDragRef.current.suppressUntil) {
                  e.preventDefault();
                  e.stopPropagation();
                }
              }}
              onWheel={(e) => {
                const el = charTabsRef.current;
                if (!el || Math.abs(e.deltaY) <= Math.abs(e.deltaX)) return;
                el.scrollLeft += e.deltaY;
                e.preventDefault();
              }}
            >
              <button
                type="button"
                className={selectedCharId === 'featured' ? 'is-active' : ''}
                onClick={() => setSelectedCharId('featured')}
              >
                {zh ? '推荐常用' : 'Featured'}
              </button>
              <button
                type="button"
                className={selectedCharId === 'animated' ? 'is-active' : ''}
                onClick={() => setSelectedCharId('animated')}
              >
                {zh ? `动态表情 (${ANIMATED_GAME_EMOTES.length})` : `Animated (${ANIMATED_GAME_EMOTES.length})`}
              </button>
              <button
                type="button"
                className={selectedCharId === 'all' ? 'is-active' : ''}
                onClick={() => setSelectedCharId('all')}
              >
                {zh ? '全部角色' : 'All'}
              </button>
              {GAME_EMOTE_GROUPS.map((g) => (
                <button
                  key={g.id}
                  type="button"
                  className={selectedCharId === g.id ? 'is-active' : ''}
                  onClick={() => setSelectedCharId(g.id)}
                >
                  {g.emotes[0] && (
                    <img
                      src={emoteImageUrl(g.emotes[0].id)}
                      alt=""
                      className="mr-emote-tab-avatar"
                      loading="lazy"
                    />
                  )}
                  <span>{zh ? g.name : g.enName}</span>
                </button>
              ))}
            </div>
          )}

          {errMsg && <p className="mr-emote-error">{errMsg}</p>}

          <div className="mr-emote-grid">
            {visibleEmotes.length === 0 ? (
              <div className="mr-emote-empty">
                {zh ? '未找到匹配的角色表情包' : 'No matching stickers'}
              </div>
            ) : (
              visibleEmotes.map((em, idx) => {
                const isSelected = activeEmoteSet.has(em.id);
                const charDisplay = zh ? em.characterName : em.characterEnName;
                return (
                  <button
                    key={em.id}
                    type="button"
                    disabled={busy}
                    className={`mr-emote-option ${isSelected ? 'is-active' : ''}`}
                    title={`${charDisplay} · ${em.name}`}
                    onClick={() => void triggerReaction(em.id, 'toggle', false)}
                  >
                    <img
                      src={emoteImageUrl(em.id)}
                      alt={`${charDisplay} ${em.name}`}
                      loading={idx < 12 ? 'eager' : 'lazy'}
                    />
                    {em.animated && (
                      <em className="mr-emote-anim-tag" aria-label={zh ? '动态表情' : 'Animated'}>
                        {zh ? '动' : 'GIF'}
                      </em>
                    )}
                    <span>{em.name}</span>
                  </button>
                );
              })
            )}
          </div>

          {activeEmoteIds.length > 0 && (
            <div className="mr-emote-pop-foot">
              <span className="mr-emote-current-label">
                {activeEmoteId && <img src={emoteImageUrl(activeEmoteId)} alt="" />}
                <span>
                  {activeEmoteIds.length > 1
                    ? zh
                      ? `已选 ${activeEmoteIds.length} 个表情（支持无限叠加）`
                      : `${activeEmoteIds.length} stickers selected`
                    : activeMeta
                      ? `${zh ? activeMeta.characterName : activeMeta.characterEnName} · ${activeMeta.name}`
                      : activeEmoteId}
                </span>
              </span>
              <button
                type="button"
                disabled={busy}
                className="mr-emote-clear-btn"
                onClick={() => void triggerReaction('', 'clear', false)}
              >
                {activeEmoteIds.length > 1 ? (zh ? '清空全部' : 'Clear all') : zh ? '取消引用' : 'Remove'}
              </button>
            </div>
          )}
        </div>
      )}
    </div>
  );
};
