import { useState, type FormEvent } from 'react';
import { updatePluginFeedbackAdmin, type PluginFeedbackItem, type PluginFeedbackStatus } from '../../shared/platformAccountClient';
import { useSaving } from '../web/form/useSaving';

/** 管理员处理一条反馈：改进度、写回复，网页和启动器共用。 */
export function useHandleFeedback(item: PluginFeedbackItem, onDone: (next: Partial<PluginFeedbackItem>) => void) {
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

  return { status, setStatus, adminReply, setAdminReply, busy, said, save };
}
