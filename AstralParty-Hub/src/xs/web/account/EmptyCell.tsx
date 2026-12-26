import { useNavigate } from 'react-router-dom';
import { Shape } from '../shapes';

/** 右边那一格还空着：点它去放东西。给鼠标的一块大地方，同样的按钮在左边另有一个。 */
export function EmptyCell({ to, onPick, glyph }: { to?: string; onPick?: () => void; glyph: readonly string[] }) {
  const navigate = useNavigate();
  return (
    <div className="xsa-empty" aria-hidden="true" onClick={() => (to ? void navigate(to) : onPick?.())}><Shape paths={glyph} /></div>
  );
}
