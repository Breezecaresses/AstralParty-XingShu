import { deleteWorkshopProject } from '../../../../shared/platformAccountClient';
import { useZh } from '../../shell';
import { TwoStep } from '../../TwoStep';
import { handFocus } from '../../focus';
import { Result } from '../../form/parts';
import { Part } from './Part';
import { privateName } from './rules';
import { useManage, useTask } from './useManage';

/** 删除这个模组。内置的模组服务器不让删，那时整节都不显示。 */
export function Remove({ onGone }: { onGone: () => void }) {
  const zh = useZh();
  const { item, mod, own } = useManage();
  const { busy, said, run } = useTask('remove');
  return (
    <Part
      id="remove"
      title={zh ? '删除这个模组' : 'Delete this mod'}
      lead={zh ? '模组页、所有版本的文件和图片都会永久移除，不能恢复。' : 'The mod page, every uploaded file and all pictures are removed for good. This cannot be undone.'}
    >
      {item.visibility !== 'private' && <p className="xsf-fine">{zh ? `只是暂时不想让别人看到时，在“资料”里把“谁能看到”改为“${privateName(own, zh)}”即可。` : `To hide it for now instead, set “Who can see it” to “${privateName(own, zh)}” under Details.`}</p>}
      <div className="xsf-save">
        <TwoStep
          className="xs-btn xs-btn--outline"
          label={busy ? (zh ? '正在删除…' : 'Deleting…') : zh ? `删除“${mod.title}”` : `Delete “${mod.title}”`}
          sure={zh ? '确定删除？删除以后不能恢复' : 'Delete it for good?'}
          busy={busy}
          onSure={() => void run(async () => {
            await deleteWorkshopProject(item.id);
            return null;
          }, '').then((result) => (result === false ? handFocus(document.getElementById('xsm-remove-title')) : onGone()))}
        />
        <Result said={said} />
      </div>
    </Part>
  );
}
