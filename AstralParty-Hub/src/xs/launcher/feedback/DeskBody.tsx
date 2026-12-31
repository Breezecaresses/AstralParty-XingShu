import { useState } from 'react';
import type { FeedbackSeed } from '../../../shared/feedbackLink';
import '../../feedback/feedback.css';
import { NewDot } from '../../feedback/NewDot';
import { useReplyNews } from '../../feedback/useReplyNews';
import { useZh } from '../../web/shell';
import './feedback.css';
import { FeedbackBody } from './FeedbackBody';
import { WishBody } from './WishBody';

type Tab = 'feedback' | 'wishes';

/** 小猫打开的面板里两块：问题反馈、MOD 许愿，和网页上的是同一份。外框和小猫在 FeedbackSpot。 */
export default function DeskBody({ seed, onClose }: { seed: FeedbackSeed | null; onClose: () => void }) {
  const zh = useZh();
  const news = useReplyNews();
  // 哪一块有新进展就先打开哪一块，直接看自己写的。只在打开、换一块时看一次。
  const [now, setNow] = useState<{ tab: Tab; startMine: boolean; switched: boolean }>(() => {
    if (seed) return { tab: 'feedback', startMine: false, switched: false };
    const tab = news.wishes && !news.feedback ? 'wishes' : 'feedback';
    return { tab, startMine: Boolean(news[tab]), switched: false };
  });
  const names: Array<[Tab, string]> = [['feedback', zh ? '问题反馈' : 'Feedback'], ['wishes', zh ? 'MOD 许愿' : 'Wishes']];
  const tabs = (
    <div className="xs-fb-tabs" role="group" aria-label={zh ? '反馈与许愿' : 'Feedback and wishes'}>
      {names.map(([tab, name]) => (
        <button key={tab} type="button" aria-pressed={now.tab === tab} onClick={() => now.tab !== tab && setNow({ tab, startMine: Boolean(news[tab]), switched: true })}>
          {name}
          {news[tab] && <NewDot />}
        </button>
      ))}
    </div>
  );
  return now.tab === 'wishes'
    ? <WishBody startMine={now.startMine} switched={now.switched} tabs={tabs} onClose={onClose} />
    : <FeedbackBody seed={now.switched ? null : seed} startMine={now.startMine} switched={now.switched} tabs={tabs} onClose={onClose} />;
}
