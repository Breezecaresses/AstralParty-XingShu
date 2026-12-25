import { ModGlyph } from './Glyph';
import './mods.css';
import './flip.css';

/**
 * 整行就是一个开关：图形、名字、开关，点哪里都是切换。
 * 模组页的行点名字是选中，右边有说明卡；安卓版没有说明卡，用这个，指着时说它做什么。
 */
export function FlipRow({
  id,
  name,
  hint,
  on,
  why = '',
  stop = true,
  onStop,
  onFlip,
}: {
  /** 官方模组的短编号，比如 hand-monitor。 */
  id: string;
  name: string;
  hint: string;
  on: boolean;
  /** 现在不能切换的原因，写了就不能点。不用 disabled，键盘焦点才不会丢。 */
  why?: string;
  /** 整张清单只占一个 Tab 位时，现在是不是轮到这一行。 */
  stop?: boolean;
  onStop?: (id: string) => void;
  onFlip: (id: string) => void;
}) {
  return (
    <li className="xs-mrow xs-flip" data-on={on || undefined} data-held={Boolean(why) || undefined}>
      <span className="xs-mrow-pick" aria-hidden="true">
        <span className="xs-mrow-art">
          <ModGlyph id={`xingshu.launcher.${id}`} name={name} />
        </span>
        <span className="xs-mrow-text">
          <span className="xs-mrow-name">{name}</span>
          <span className="xs-mrow-line">{hint}</span>
        </span>
      </span>
      <button
        type="button"
        role="switch"
        className="xs-switch"
        data-mod={id}
        aria-checked={on}
        aria-label={name}
        aria-disabled={Boolean(why) || undefined}
        tabIndex={stop ? 0 : -1}
        title={why || hint}
        onFocus={() => onStop?.(id)}
        onClick={() => {
          if (!why) onFlip(id);
        }}
      >
        <span className="xs-switch-track" />
      </button>
    </li>
  );
}
