import { useState, type FormEvent } from 'react';
import {
  updatePluginFeedbackAdmin,
  type PluginFeedbackItem,
  type PluginFeedbackStatus,
} from '../../../shared/platformAccountClient';
import { Dialog } from '../Dialog';
import { Field, Result } from '../form/parts';
import { useSaving } from '../form/useSaving';
import { useZh } from '../shell';
import { FB_STATUSES, fbStatusName } from './facts';

export function HandleFeedback({
  item,
  onClose,
  onDone,
}: {
  item: PluginFeedbackItem;
  onClose: () => void;
  onDone: (next: Partial<PluginFeedbackItem>) => void;
}) {
  const zh = useZh();
  const [status, setStatus] = useState<PluginFeedbackStatus>(item.status);
  const [adminReply, setAdminReply] = useState(item.adminReply);
  const { busy, said, run } = useSaving();

  const save = async (event: FormEvent) => {
    event.preventDefault();
    if (busy) return;
    const next = await run(() => updatePluginFeedbackAdmin(item.id, { status, adminReply: adminReply.trim() }), '');
    if (!next) return;
    onDone({
      status: next.status,
      adminReply: next.adminReply,
      repliedBy: next.repliedBy,
      repliedAt: next.repliedAt,
    });
  };

  return (
    <Dialog title={zh ? '处理插件问题反馈' : 'Respond to report'} lead={item.title} busy={busy} onClose={onClose}>
      <form className="xsf-form" onSubmit={(event) => void save(event)}>
        <div className="xsw-field">
          <span>{zh ? '处理进度' : 'Status'}</span>
          <div className="xsw-seg" role="group" aria-label={zh ? '处理进度' : 'Status'}>
            {FB_STATUSES.map((step) => (
              <button key={step} type="button" aria-pressed={status === step} onClick={() => !busy && setStatus(step)}>
                {fbStatusName(step, zh)}
              </button>
            ))}
          </div>
        </div>
        <Field label={zh ? '官方回复' : 'Official reply'} hint={zh ? '所有人都看得到；留空表示清空回复。' : 'Visible to everyone. Leave empty to clear.'}>
          {(control) => (
            <textarea
              {...control}
              className="xs-input"
              rows={6}
              value={adminReply}
              readOnly={busy}
              onChange={(event) => setAdminReply(event.target.value)}
            />
          )}
        </Field>
        <div className="xsf-save">
          <button type="submit" className="xs-btn xs-btn--primary" aria-busy={busy || undefined} aria-disabled={busy || undefined}>
            {busy ? (zh ? '正在保存…' : 'Saving…') : zh ? '保存回复' : 'Save'}
          </button>
          <Result said={said} />
        </div>
      </form>
    </Dialog>
  );
}
