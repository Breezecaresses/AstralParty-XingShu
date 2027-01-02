import { memo, useEffect, useId, useRef, useState } from 'react';
import { assetUrl } from '../../../shared/runtime';
import { useZh } from '../shell';
import { mutatorKind, mutatorLines, mutatorName, mutatorOf, mutatorToneLabel, type MutatorMeta } from './mutators';
import './mutator.css';

export { mutatorLines, mutatorName, mutatorOf, mutatorText, poolMutatorsFor, type MutatorMeta } from './mutators';

/** 畸变小图标方块：使用 public/catalog/UT_Mutator_*.webp，带极性细标。 */
export const MutatorTile = memo(function MutatorTile({ id, size = 'md', className = '' }: { id: number; size?: 'sm' | 'md' | 'lg'; className?: string }) {
  const meta = mutatorOf(id);
  const kind = meta ? mutatorKind(meta.tone) : 'twist';
  return (
    <span className={`xs-tile xsm-tile xsm-tile--${size} ${className}`.trim()} data-kind={kind} data-core={meta?.core || undefined} aria-hidden="true">
      {meta?.image
        ? <img src={assetUrl(`catalog/UT_Mutator_${meta.image}.webp`)} alt="" width="128" height="128" loading="lazy" draggable={false} />
        : <span className="xsm-fallback">✦</span>}
    </span>
  );
});

/** 单个可交互畸变徽章：悬停、键盘聚焦或移动端点击展示完整多行效果说明。 */
export const MutatorBadge = memo(function MutatorBadge({
  id,
  compact = false,
  active = false,
  onSelect,
}: {
  id: number;
  compact?: boolean;
  active?: boolean;
  onSelect?: (id: number) => void;
}) {
  const zh = useZh();
  const meta: MutatorMeta | undefined = mutatorOf(id);
  const [open, setOpen] = useState(false);
  const tipId = useId();
  const boxRef = useRef<HTMLSpanElement>(null);

  useEffect(() => {
    if (!open) return undefined;
    const onDown = (event: PointerEvent) => {
      if (boxRef.current && event.target instanceof Node && !boxRef.current.contains(event.target)) {
        setOpen(false);
      }
    };
    const onKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape') setOpen(false);
    };
    document.addEventListener('pointerdown', onDown, { capture: true });
    document.addEventListener('keydown', onKey);
    return () => {
      document.removeEventListener('pointerdown', onDown, { capture: true });
      document.removeEventListener('keydown', onKey);
    };
  }, [open]);

  const name = mutatorName(id, zh);
  const kind = meta ? mutatorKind(meta.tone) : 'twist';
  const lines = meta ? mutatorLines(meta.desc) : [];

  const handleClick = (event: React.MouseEvent) => {
    if (onSelect) {
      event.preventDefault();
      event.stopPropagation();
      onSelect(id);
      return;
    }
    event.preventDefault();
    event.stopPropagation();
    setOpen((was) => !was);
  };

  return (
    <span
      ref={boxRef}
      className="xsm-badge-wrap"
      data-open={open || undefined}
      onMouseEnter={() => setOpen(true)}
      onMouseLeave={() => setOpen(false)}
    >
      <button
        type="button"
        className={`xsm-badge ${compact ? 'xsm-badge--compact' : ''}`.trim()}
        data-kind={kind}
        data-core={meta?.core || undefined}
        data-active={active || undefined}
        aria-expanded={onSelect ? undefined : open}
        aria-pressed={onSelect ? active : undefined}
        aria-describedby={open && lines.length > 0 ? tipId : undefined}
        onClick={handleClick}
        onFocus={() => setOpen(true)}
        onBlur={(event) => {
          if (!boxRef.current?.contains(event.relatedTarget as Node | null)) setOpen(false);
        }}
      >
        <MutatorTile id={id} size="sm" />
        <span className="xsm-badge-name">{name}</span>
        {meta?.core && !compact && <em className="xsm-core-tag">{zh ? '核心' : 'Core'}</em>}
      </button>
      {open && (
        <span id={tipId} role="tooltip" className="xsm-pop">
          <span className="xsm-pop-head">
            <MutatorTile id={id} size="md" />
            <span className="xsm-pop-meta">
              <strong>{name}</strong>
              <small>
                {meta?.core && <span className="xsm-pill xsm-pill--core">{zh ? '极限核心畸变' : 'Extreme core'}</span>}
                {meta && <span className="xsm-pill" data-kind={kind}>{mutatorToneLabel(meta.tone, zh)}</span>}
              </small>
            </span>
          </span>
          {lines.length > 0 ? (
            <span className="xsm-pop-body">
              {lines.map((line, i) => <span key={i}>{line}</span>)}
            </span>
          ) : (
            <span className="xsm-pop-body"><span>{zh ? '暂无词条说明。' : 'No description available.'}</span></span>
          )}
        </span>
      )}
    </span>
  );
});

/** 一组地图畸变徽章（核心词条自动排在最前）：可用于统计、回放页头与战绩列表。 */
export const MutatorStrip = memo(function MutatorStrip({
  ids,
  compact = false,
  activeId = 0,
  label,
  onSelect,
  className = '',
}: {
  ids: readonly number[];
  compact?: boolean;
  activeId?: number;
  label?: string;
  onSelect?: (id: number) => void;
  className?: string;
}) {
  const zh = useZh();
  if (!ids || ids.length === 0) return null;
  const ordered = [...new Set(ids.filter((id) => Number.isSafeInteger(id) && id > 0))]
    .sort((a, b) => Number(Boolean(mutatorOf(b)?.core)) - Number(Boolean(mutatorOf(a)?.core)) || a - b);
  if (!ordered.length) return null;
  return (
    <div className={`xsm-strip ${compact ? 'xsm-strip--compact' : ''} ${className}`.trim()} role="group" aria-label={label ?? (zh ? '本局地图畸变' : 'Map mutators')}>
      {!compact && label && <span className="xsm-strip-label">{label}</span>}
      {ordered.map((id) => (
        <MutatorBadge key={id} id={id} compact={compact} active={activeId === id} onSelect={onSelect} />
      ))}
    </div>
  );
});
