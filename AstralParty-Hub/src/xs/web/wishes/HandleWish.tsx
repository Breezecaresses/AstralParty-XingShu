import { useState, type FormEvent } from 'react';
import { updateModWishAdmin, type ModWishItem, type ModWishStatus } from '../../../shared/platformAccountClient';
import { Dialog } from '../Dialog';
import { Field, Result } from '../form/parts';
import { useSaving } from '../form/useSaving';
import { useCatalog } from '../mods/catalog';
import { Pick } from '../Pick';
import { useZh } from '../shell';
import { WISH_STATUSES, wishStatusName } from './facts';

export function HandleWish({
  item,
  onClose,
  onDone,
}: {
  item: ModWishItem;
  onClose: () => void;
  onDone: (next: Partial<ModWishItem>) => void;
}) {
  const zh = useZh();
  const { items: mods } = useCatalog();
  const [status, setStatus] = useState<ModWishStatus>(item.status);
  const [adminReply, setAdminReply] = useState(item.adminReply);
  const [implementedModId, setImplementedModId] = useState(item.implementedModId);
  const { busy, said, run } = useSaving();

  const save = async (event: FormEvent) => {
    event.preventDefault();
    if (busy) return;
    const next = await run(
      () =>
        updateModWishAdmin(item.id, {
          status,
          adminReply: adminReply.trim(),
          implementedModId: implementedModId.trim(),
        }),
      '',
    );
    if (!next) return;
    onDone({
      status: next.status,
      adminReply: next.adminReply,
      repliedBy: next.repliedBy,
      repliedAt: next.repliedAt,
      implementedModId: next.implementedModId,
    });
  };

  return (
    <Dialog title={zh ? '更新许愿进度' : 'Update wish status'} lead={item.title} busy={busy} wide onClose={onClose}>
      <form className="xsf-form" onSubmit={(event) => void save(event)}>
        <div className="xsw-field">
          <span>{zh ? '当前进度' : 'Status'}</span>
          <div className="xsw-seg" role="group" aria-label={zh ? '当前进度' : 'Status'}>
            {WISH_STATUSES.map((step) => (
              <button key={step} type="button" aria-pressed={status === step} onClick={() => !busy && setStatus(step)}>
                {wishStatusName(step, zh)}
              </button>
            ))}
          </div>
        </div>

        <div className="xsw-field">
          <span>{zh ? '关联已实装的工坊模组（可选）' : 'Link shipped workshop mod (optional)'}</span>
          <Pick
            boxed
            label={zh ? '选择已实装模组' : 'Select shipped mod'}
            value={mods.some((m) => m.id === implementedModId) ? implementedModId : ''}
            onChange={(val) => setImplementedModId(val)}
          >
            <option value="">{zh ? '暂不关联模组' : 'No linked mod'}</option>
            {mods.map((m) => (
              <option key={m.id} value={m.id}>
                {m.name}
              </option>
            ))}
          </Pick>
        </div>

        <Field label={zh ? '官方进展说明' : 'Official note'} hint={zh ? '所有人都看得到；留空表示清空说明。' : 'Visible to everyone. Leave blank to clear.'}>
          {(control) => (
            <textarea
              {...control}
              className="xs-input"
              rows={5}
              value={adminReply}
              readOnly={busy}
              onChange={(event) => setAdminReply(event.target.value)}
            />
          )}
        </Field>

        <div className="xsf-save">
          <button type="submit" className="xs-btn xs-btn--primary" aria-busy={busy || undefined} aria-disabled={busy || undefined}>
            {busy ? (zh ? '正在保存…' : 'Saving…') : zh ? '保存进度' : 'Save'}
          </button>
          <Result said={said} />
        </div>
      </form>
    </Dialog>
  );
}
