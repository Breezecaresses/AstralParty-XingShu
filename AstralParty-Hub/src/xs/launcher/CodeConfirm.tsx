import { useEffect, useRef } from 'react';
import { modalLayer, useModalKeys } from './modal';
import { useMods } from './modsController';

/**
 * 安装含代码的模组之前要先确认。清单、右边的卡片、窄窗口底部那一条、介绍页都能点安装，
 * 所以确认只有这一个对话框，放在外壳里，哪一页点的都弹出来。
 */
export function CodeConfirm() {
  const { zh, codeConfirm, confirmCodeInstall, cancelCodeInstall } = useMods();
  const back = useRef<HTMLButtonElement>(null);
  const open = Boolean(codeConfirm);

  useEffect(() => {
    // 默认停在“取消”上：连着按回车不会没看清就装上。
    if (open) back.current?.focus();
  }, [open]);

  useModalKeys(open, (event) => {
    if (event.key === 'Escape') cancelCodeInstall();
  });

  if (!codeConfirm) return null;

  return (
    <div
      className="xs-dialog-backdrop"
      ref={modalLayer}
      onMouseDown={(event) => {
        if (event.target === event.currentTarget) cancelCodeInstall();
      }}
    >
      <div className="xs-card xs-dialog xs-dialog--narrow" role="alertdialog" aria-modal="true" aria-labelledby="xs-code-title" aria-describedby="xs-code-text">
        <div className="xs-dialog-text">
          <h2 className="xs-h-page xs-code-title" id="xs-code-title">
            {zh ? `安装“${codeConfirm.name}”？` : `Install ${codeConfirm.name}?`}
          </h2>
          <p className="xs-code-text" id="xs-code-text">
            {zh
              ? '此模组包含程序代码。上架前已由星枢管理员审核，但代码能做的事远多于替换图片，请只安装你信任的作者的模组。'
              : 'This mod contains code. It was reviewed before listing, but only install code from authors you trust.'}
          </p>
        </div>
        <div className="xs-dialog-foot">
          <button type="button" className="xs-btn xs-btn--outline" ref={back} onClick={cancelCodeInstall}>
            {zh ? '取消' : 'Cancel'}
          </button>
          <button type="button" className="xs-btn xs-btn--primary" onClick={confirmCodeInstall}>
            {zh ? '我已了解，安装' : 'I understand, install'}
          </button>
        </div>
      </div>
    </div>
  );
}
