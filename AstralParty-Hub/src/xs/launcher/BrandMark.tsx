import { useId } from 'react';

/**
 * 透明底色的星枢原版标志（四角星 + 立体星轨 + 金色卫星球）。
 * 图形主体使用 currentColor，随系统与启动器的浅色 / 夜间配色实时切换。
 */
export function XsMark({ size = 30, className }: { size?: number; className?: string }) {
  const uid = useId().replace(/[^a-zA-Z0-9_-]/g, '');
  const goldId = `xs-mark-gold-${uid}`;
  const starMaskId = `xs-mark-star-${uid}`;
  const orbitMaskId = `xs-mark-orbit-${uid}`;

  return (
    <span
      className={className ? `xs-mark ${className}` : 'xs-mark'}
      style={{ width: size, height: size }}
      aria-hidden="true"
    >
      <svg
        className="xs-mark-svg"
        viewBox="0 0 128 128"
        width={size}
        height={size}
        fill="none"
        xmlns="http://www.w3.org/2000/svg"
      >
        <defs>
          <radialGradient id={goldId} cx="35%" cy="30%" r="70%">
            <stop offset="0%" stopColor="#ffec99" />
            <stop offset="48%" stopColor="#f5b82e" />
            <stop offset="100%" stopColor="#e68a00" />
          </radialGradient>

          <mask id={starMaskId}>
            <rect width="128" height="128" fill="#ffffff" />
            <path d="M56.5 53 L76 64 L56.5 75 L60.5 64 Z" fill="#000000" />
            <g transform="rotate(-32 64 64)">
              <path d="M122 64 A58 25.5 0 0 1 6 64 L14 64 A50 14.5 0 0 0 114 64 Z" fill="#000000" />
            </g>
          </mask>

          <mask id={orbitMaskId}>
            <rect width="128" height="128" fill="#ffffff" />
            <circle cx="97.2" cy="30.8" r="9" fill="#000000" />
            <circle cx="30.8" cy="97.2" r="7.5" fill="#000000" />
          </mask>
        </defs>

        <g mask={`url(#${orbitMaskId})`}>
          <g transform="rotate(-32 64 64)">
            <path
              d="M8 64 A56 22 0 0 1 120 64 L116 64 A52 18 0 0 0 12 64 Z"
              fill="currentColor"
              fillOpacity="0.38"
            />
          </g>
        </g>

        <g mask={`url(#${starMaskId})`}>
          <path d="M64 16 L78 50 L112 64 L78 78 L64 112 L50 78 L16 64 L50 50 Z" fill="currentColor" />
          <polygon points="64,64 112,64 78,78 64,112" fill="var(--xs-bg, #ffffff)" fillOpacity="0.18" />
        </g>

        <g mask={`url(#${orbitMaskId})`}>
          <g transform="rotate(-32 64 64)">
            <path d="M120 64 A56 23 0 0 1 8 64 L12 64 A52 17 0 0 0 116 64 Z" fill="currentColor" />
          </g>
        </g>

        <circle cx="97.2" cy="30.8" r="6.2" fill={`url(#${goldId})`} />

        <path
          d="M30.8 91.5 L32.5 95.5 L36.5 97.2 L32.5 98.9 L30.8 102.9 L29.1 98.9 L25.1 97.2 L29.1 95.5 Z"
          fill="currentColor"
          fillOpacity="0.92"
        />
      </svg>
    </span>
  );
}
