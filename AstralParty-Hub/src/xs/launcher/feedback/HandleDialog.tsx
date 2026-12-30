import { useId } from 'react';
import { createPortal } from 'react-dom';
import type { PluginFeedbackItem } from '../../../shared/platformAccountClient';
import { FB_STATUSES, fbStatusName } from '../../feedback/facts';
import { useHandleFeedback } from '../../feedback/useHandleFeedback';
import { useScheme } from '../../scheme';
import { Choice, Swap } from '../controls';
import { modalLayer, useModalKeys } from '../modal';
import { Field } from './FeedbackWrite';

/** 管理员处理一条反馈。面板只有 440 宽，又要一边看一边写，所以另开一个对话框。 */
export function HandleDialog({ item, zh, onClose, onDone }: {
  item: PluginFeedbackItem;
  zh: boolean;
  onClose: () => void;
  onDone: (next: Partial<PluginFeedbackItem>) => void;
}) {
  const id = useId();
  const { scheme } = useScheme();
  const { status, setStatus, adminReply, setAdminReply, busy, said, save } = useHandleFeedback(item, onDone);
  useModalKeys(true, (event) => {
    if (event.key === 'Escape' && !busy) onClose();
  });

  const [label, saving] = zh ? ['保存回复', '正在保存…'] : ['Save', 'Saving…'];
  return createPortal(
    <div className="xs-portal" data-xs-scheme={scheme}>
      <div
        className="xs-dialog-backdrop xs-dialog-backdrop--top"
        ref={modalLayer}
        onMouseDown={(event) => {
          if (event.target === event.currentTarget && !busy) onClose();
        }}
      >
        <form className="xs-card xs-dialog xs-dialog--narrow xs-fb-handle" role="dialog" aria-modal="true" aria-busy={busy} aria-labelledby={id} onSubmit={(event) => void save(event)}>
          <div className="xs-dialog-text">
            <h2 className="xs-h-page" id={id}>{zh ? '处理问题反馈' : 'Respond to report'}</h2>
            <p className="xs-muted">{item.title}</p>
          </div>
          <div className="xs-fb-field">
            <span className="xs-fb-label">{zh ? '处理进度' : 'Status'}</span>
            <Choice label={zh ? '处理进度' : 'Status'} value={status} disabled={busy} options={FB_STATUSES.map((step) => [step, fbStatusName(step, zh)])} onChange={setStatus} />
          </div>
          <Field label={zh ? '官方回复' : 'Official reply'} note={zh ? '所有人都看得到；留空表示清空回复。' : 'Visible to everyone. Leave empty to clear.'}>
            {(control) => <textarea {...control} className="xs-input" rows={6} value={adminReply} readOnly={busy} onChange={(event) => setAdminReply(event.target.value)} />}
          </Field>
          {said && !said.good && <p className="xs-fb-bad" role="alert">{said.text}</p>}
          <div className="xs-dialog-foot">
            <button type="button" className="xs-btn xs-btn--quiet" aria-disabled={busy || undefined} onClick={() => !busy && onClose()}>{zh ? '取消' : 'Cancel'}</button>
            <button type="submit" className="xs-btn xs-btn--primary" aria-busy={busy || undefined} aria-disabled={busy || undefined}>
              <Swap words={[label, saving]} now={busy ? saving : label} />
            </button>
          </div>
        </form>
      </div>
    </div>,
    document.body,
  );
}
