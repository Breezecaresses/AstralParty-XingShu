import { useRef, useState } from 'react';
import { useLocation, useSearchParams } from 'react-router-dom';
import { useReplyNews } from '../../feedback/useReplyNews';
import { Page } from '../Page';
import { SHAPES } from '../shapes';
import { useZh } from '../shell';
import { Way, type Step } from '../Way';
import '../mods/rows.css';
import '../../feedback/feedback.css';
import './wishes.css';
import { PluginFeedbackBoard } from './PluginFeedbackBoard';
import { WishBoard } from './WishBoard';

/**
 * 社区共创两格：
 * 1. Mod 许愿台（/wishes）—— 玩家许愿最想实装的模组，按“我也想要”票数排行；
 * 2. 问题反馈（/feedback 或 /wishes?tab=feedback）—— 启动器、模组和网页的问题都写在这里。
 */
export function WishesPage() {
  const zh = useZh();
  const { pathname } = useLocation();
  const [params] = useSearchParams();
  const box = useRef<HTMLDivElement>(null);

  const tab: 'wishes' | 'feedback' =
    pathname === '/feedback' || params.get('tab') === 'feedback' ? 'feedback' : 'wishes';

  const news = useReplyNews();
  const fresh = zh ? '有新进展' : 'New progress';
  const steps: Step[] = [
    { id: 'wishes', label: zh ? 'Mod 许愿台' : 'Mod Wishlist', to: '/wishes', glyph: SHAPES.wish, note: news.wishes ? fresh : undefined },
    { id: 'feedback', label: zh ? '问题反馈' : 'Feedback', to: '/feedback', glyph: SHAPES.flag, note: news.feedback ? fresh : undefined },
  ];

  const [seen, setSeen] = useState({ tab, turned: false });
  if (seen.tab !== tab) setSeen({ tab, turned: true });

  const title =
    tab === 'wishes'
      ? zh ? 'Mod 许愿台' : 'Mod Wishlist'
      : zh ? '问题反馈' : 'Feedback';

  return (
    <Page title={title} className="xsws">
      <div ref={box} className="xsw-wrap xsl-two xsl-deck" data-turned={seen.turned || undefined}>
        <Way label={zh ? '许愿与反馈' : 'Wishlist and feedback'} steps={steps} on={tab} />
        {tab === 'wishes' ? <WishBoard box={box} /> : <PluginFeedbackBoard box={box} />}
      </div>
    </Page>
  );
}
