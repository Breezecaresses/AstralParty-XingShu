import { useEffect, useState } from 'react';
import { oncePerPress, pacer } from './twice';

/**
 * 做了就收不回的动作，点两次才执行：第一次换成“确定……？”，四秒内不再点就变回来。双击只算一次。
 * ready：第一次点的时候先看能不能做，返回 false 就不往下问，原因由它自己说。
 * describedby：说的是哪一个，写在哪里（id）。一排好几个“移除”，只听名字分不清。
 */
export function TwoStep({ label, sure, busy = false, className = 'xs-link', describedby, ready, onSure }: {
  label: string;
  sure: string;
  busy?: boolean;
  className?: string;
  describedby?: string;
  ready?: () => boolean;
  onSure: () => void;
}) {
  const [asking, setAsking] = useState(false);
  const [tooSoon] = useState(pacer);
  useEffect(() => {
    if (!asking) return undefined;
    const timer = window.setTimeout(() => setAsking(false), 4000);
    return () => window.clearTimeout(timer);
  }, [asking]);
  return (
    <button
      type="button"
      className={className}
      data-asking={asking || undefined}
      aria-describedby={describedby}
      aria-disabled={busy || undefined}
      onBlur={() => setAsking(false)}
      onKeyDown={oncePerPress}
      onClick={({ timeStamp }) => {
        if (tooSoon(timeStamp) || busy) return;
        if (asking) onSure();
        setAsking(!asking && (!ready || ready()));
      }}
    >
      {asking ? sure : label}
    </button>
  );
}
