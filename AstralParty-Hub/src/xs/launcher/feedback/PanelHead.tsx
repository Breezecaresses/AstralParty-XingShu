import type { ReactNode, Ref } from 'react';
import { useZh } from '../../web/shell';
import { Mark } from '../Glyph';

/** 面板最上面一行：清单这一步是两块的切换和“写”，其余几步是返回和这一步的名字。 */
export function PanelHead({ titleRef, title, tabs, backTo, onBack, write, onWrite, onClose }: {
  titleRef: Ref<HTMLHeadingElement>;
  title: string;
  /** 不是空的就是清单这一步。 */
  tabs: ReactNode;
  backTo: string;
  onBack: () => void;
  write: string;
  onWrite: () => void;
  onClose: () => void;
}) {
  const zh = useZh();
  const close = zh ? '关闭' : 'Close';
  return (
    <header className="xs-fb-head">
      {!tabs && (
        <button type="button" className="xs-fb-icon" aria-label={backTo} title={backTo} onClick={onBack}>
          <Mark name="back" />
        </button>
      )}
      <h2 ref={titleRef} className={tabs ? 'xs-sr' : 'xs-h-section'} tabIndex={-1}>{title}</h2>
      {tabs}
      {tabs && (
        <button type="button" className="xs-btn xs-btn--primary xs-btn--sm" onClick={onWrite}>
          <Mark name="plus" />
          {write}
        </button>
      )}
      <button type="button" className="xs-fb-icon" aria-label={close} title={close} onClick={onClose}>
        <Mark name="close" />
      </button>
    </header>
  );
}
