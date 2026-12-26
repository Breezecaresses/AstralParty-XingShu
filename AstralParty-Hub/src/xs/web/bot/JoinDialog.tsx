import { useRef } from 'react';
import { Dialog } from '../Dialog';
import { useZh } from '../shell';
import { GROUP_QQ } from './facts';
import { Note, Say } from './Talk';
import { useCopied } from './useCopy';

/** 主力交流群的群号，点了复制。 */
export function CopyGroup({ spot, main = false }: { spot: string; main?: boolean }) {
  const zh = useZh();
  const { copy } = useCopied();
  const number = useRef<HTMLSpanElement>(null);
  return (
    <button
      type="button"
      className={`xs-btn ${main ? 'xs-btn--primary' : 'xs-btn--outline'}`}
      onClick={() => {
        if (number.current) copy(spot, GROUP_QQ, zh ? '已复制群号，在 QQ 里搜索就能加入。' : 'Copied. Search for it in QQ to join.', zh ? '没有复制上，已替你选中群号，请手动复制。' : 'It was not copied. The number is selected, please copy it by hand.', number.current);
      }}
    >
      {zh ? '复制群号' : 'Copy the group number'}<span ref={number} className="xsbt-group">{GROUP_QQ}</span>
    </button>
  );
}

/** 把 Bot 加进自己的群：先后三步。第二步的几个叫法，QQ 每一版写得不一样。常见问题里也写了一份（facts.ts），改的时候一起改。 */
export function JoinDialog({ onClose }: { onClose: () => void }) {
  const zh = useZh();
  const { copied } = useCopied();
  const said = copied?.spot.startsWith('join') ? copied.said : '';
  return (
    <Dialog title={zh ? '把星枢加进你的群' : 'Add XingShu to your group'} onClose={onClose}>
      <ol className="xsbt-steps">
        <li>
          <Note text={zh ? '先进交流群，问管理员怎么把星枢加进你的群。' : 'Join the community group and ask an admin there how to add the bot to yours.'} spots={['join']} />
          <CopyGroup spot="join" />
        </li>
        <li>
          <p>{zh ? '群主打开“群设置”里的“群机器人”，选“星枢”，打开“全量消息”。只有群主能改。' : 'The group owner opens the bot settings of the group, picks 星枢, and turns on 全量消息 (all messages). Only the owner can do this.'}</p>
          <small>{zh ? '有的版本叫“机器人管理”和“获取群内全部消息”，还要打开“机器人主动在群聊内发言”。' : 'Some versions call it 获取群内全部消息. Turn on 机器人主动在群聊内发言 as well.'}</small>
        </li>
        <li>
          <Note text={zh ? '在群里发一句试试。不用 @ 也有回应，说明已经打开。' : 'Send this in the group. If it answers without an @, you are done.'} spots={['join/try']} />
          <Say command="趴手牌" spot="join/try" />
        </li>
      </ol>
      <p className="xsbt-steps-foot">{zh ? '没有打开“全量消息”的群，每次都要先 @星枢。打开以后，平常聊天它也不会插话。' : 'Without that setting, people have to @ the bot first. Once it is on, the bot still stays out of normal chat.'}</p>
      {/* 弹窗开着时，读屏软件听不到外面的那一行。 */}
      <p className="xs-sr" role="status">{said}</p>
    </Dialog>
  );
}
