import { useState, type FormEvent } from 'react';
import { updateBotFeedbackAdmin, type BotFeedbackItem } from '../../../../shared/platformAccountClient';
import { Dialog } from '../../Dialog';
import { Field, Result } from '../../form/parts';
import { useSaving } from '../../form/useSaving';
import { useZh } from '../../shell';
import { statusName, STEPS } from './facts';

/** 写到一半的留着，只留最后写的那一条：不小心点到弹窗外面、登录过期要重新登录，回来都还在。 */
let draft: Pick<BotFeedbackItem, 'id' | 'status' | 'adminReply'> | null = null;

/** 管理员：改处理进度，写回复。回复留空就是没有回复。 */
export function Handle({ item, onClose, onDone }: { item: BotFeedbackItem; onClose: () => void; onDone: (next: Partial<BotFeedbackItem>) => void }) {
  const zh = useZh();
  const [{ status, adminReply }, setNow] = useState(() => (draft?.id === item.id ? draft : item));
  const edit = (next: Partial<BotFeedbackItem>) => {
    draft = { id: item.id, status, adminReply, ...next };
    setNow(draft);
  };
  const { busy, said, run } = useSaving();
  const save = async (event: FormEvent) => {
    event.preventDefault();
    if (busy) return;
    const next = await run(() => updateBotFeedbackAdmin(item.id, { status, adminReply: adminReply.trim() }), '');
    if (!next) return;
    draft = null;
    onDone({ status: next.status, adminReply: next.adminReply, repliedBy: next.repliedBy, repliedAt: next.repliedAt });
  };
  return (
    <Dialog title={zh ? '处理这一条反馈' : 'Answer this feedback'} lead={item.title} busy={busy} onClose={onClose}>
      <form className="xsf-form" onSubmit={(event) => void save(event)}>
        <div className="xsw-field">
          <span>{zh ? '处理到哪一步' : 'Status'}</span>
          <div className="xsw-seg" role="group" aria-label={zh ? '处理到哪一步' : 'Status'}>
            {STEPS.map((step) => <button key={step} type="button" aria-pressed={status === step} onClick={() => !busy && edit({ status: step })}>{statusName(step, zh)}</button>)}
          </div>
        </div>
        <Field label={zh ? '回复' : 'Answer'} hint={zh ? '所有人都看得到。留空就是不写回复。' : 'Everyone can read it. Leave it empty for no answer.'}>
          {(control) => <textarea {...control} className="xs-input" rows={6} value={adminReply} readOnly={busy} onChange={(event) => edit({ adminReply: event.target.value })} />}
        </Field>
        <div className="xsf-save xsbt-send">
          <button type="submit" className="xs-btn xs-btn--primary" aria-busy={busy || undefined} aria-disabled={busy || undefined}>{busy ? (zh ? '正在保存…' : 'Saving…') : zh ? '保存' : 'Save'}</button>
          <Result said={said} />
        </div>
      </form>
    </Dialog>
  );
}
