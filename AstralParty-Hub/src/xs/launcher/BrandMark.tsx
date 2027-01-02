import { BRAND_PATHS, SIDE } from '../brand/figure';
import { useDot } from '../web/figures/Figure';

/** 星枢的标志。size 是最多能有多宽，再按屏幕上的点往下取整，每一格才一样宽：39 在各种缩放下是 32 到 38。 */
export function XsMark({ size = 39, className }: { size?: number; className?: string }) {
  const dot = useDot();
  // 多出来的 0.02 是怕除出 31.9999 个点。
  const wide = Math.max(1, Math.floor((size + 0.02) / (SIDE * dot))) * SIDE * dot;
  return (
    <span className={className ? `xs-mark ${className}` : 'xs-mark'} style={{ width: wide, height: wide }} aria-hidden="true">
      <svg className="xs-mark-svg" viewBox={`0 0 ${SIDE} ${SIDE}`} width={wide} height={wide} shapeRendering="crispEdges">
        {BRAND_PATHS.map(([colour, path]) => <path key={colour} fill={colour} d={path} />)}
      </svg>
    </span>
  );
}
