import { useEffect, useState, type MouseEvent } from 'react';
import { Mark } from '../launcher/Glyph';
import { copyText } from './copyText';
import { Dialog } from './Dialog';
import { useZh } from './shell';

export const DISCORD_URL = 'https://discord.gg/dxVS6ZF393';
export const CONTACT_EMAIL = 'breezecaresses@gmail.com';

const GROUPS = [
  { zh: '一群', en: 'Group 1', value: '1080908767' },
  { zh: '二群', en: 'Group 2', value: '1022045661' },
  { zh: '测试群', en: 'Beta testers', value: '540929823' },
];

/** QQ 群号。整行可点，点了就复制；没复制上就照实说，请用户自己选中。 */
export function ContactDialog({ onClose }: { onClose: () => void }) {
  const zh = useZh();
  const [done, setDone] = useState<{ value: string; ok: boolean } | null>(null);

  useEffect(() => {
    if (!done?.ok) return;
    const timer = window.setTimeout(() => setDone(null), 2000);
    return () => window.clearTimeout(timer);
  }, [done]);

  const copy = async (event: MouseEvent<HTMLButtonElement>, value: string) => {
    const number = event.currentTarget.querySelector('strong');
    const ok = await copyText(value);
    // 没复制上就替用户选中群号，按一下复制键就行。
    if (!ok && number) window.getSelection()?.selectAllChildren(number);
    setDone({ value, ok });
  };

  return (
    <Dialog
      title={zh ? '加入 QQ 群' : 'Join the QQ groups'}
      lead={zh ? '反馈问题、讨论模组，或者找人一起玩。点一下即可复制群号。' : 'Report problems, talk about mods or find people to play with. Click to copy a group number.'}
      onClose={onClose}
    >
      <ul className="xsw-groups">
        {GROUPS.map((group) => (
          <li key={group.value}>
            <button type="button" onClick={(event) => void copy(event, group.value)}>
              <span>{zh ? group.zh : group.en}</span>
              <strong>{group.value}</strong>
              <em data-done={(done?.value === group.value && done.ok) || undefined}>
                {done?.value !== group.value ? (
                  zh ? '复制' : 'Copy'
                ) : done.ok ? (
                  <><Mark name="check" />{zh ? '已复制' : 'Copied'}</>
                ) : zh ? (
                  '已选中，请手动复制'
                ) : (
                  'Selected, copy it by hand'
                )}
              </em>
            </button>
          </li>
        ))}
      </ul>
      <p className="xs-sr" role="status">
        {done?.ok ? (zh ? `群号 ${done.value} 已复制，在 QQ 里搜索即可加入。` : `${done.value} copied. Search for it in QQ to join.`) : ''}
      </p>
    </Dialog>
  );
}
