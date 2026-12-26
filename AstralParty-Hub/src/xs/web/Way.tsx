import type { CSSProperties } from 'react';
import { Link, type LinkProps } from 'react-router-dom';
import { Shape } from './shapes';

export interface Step {
  id: string;
  label: string;
  to: LinkProps['to'];
  glyph: readonly string[];
  /** 这一格里有事没做完，比如填了没保存：角上多一个黄点，话念给读屏软件听。 */
  note?: string;
  /** 有几件事等着：黄点里写出个数，和 note 一起用。 */
  count?: number;
}

/**
 * 同一处的几页，一页一格，粉块站在现在这一格；换一格时它滑过去。
 * 每一格都是普通的链接：能在新标签页打开，浏览器的“返回”回到上一格。样子在 web.css。
 */
export function Way({ label, steps, on }: { label: string; steps: readonly Step[]; on: string }) {
  const at = steps.findIndex((step) => step.id === on);
  return (
    <nav className="xsw-way" aria-label={label} style={{ '--of': steps.length, '--n': at } as CSSProperties}>
      {at >= 0 && <i aria-hidden="true" />}
      {steps.map((step) => (
        <Link key={step.id} to={step.to} aria-current={step.id === on ? 'page' : undefined}>
          <Shape paths={step.glyph} />
          <span>{step.label}</span>
          {step.note && <em data-count={step.count ? true : undefined}>{step.count ? <b aria-hidden="true">{step.count > 99 ? '99+' : step.count}</b> : null}<b className="xs-sr">{step.note}</b></em>}
        </Link>
      ))}
    </nav>
  );
}
