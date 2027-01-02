import { useRef, useState } from 'react';
import { useLocation, useSearchParams } from 'react-router-dom';
import { useReplyNews } from '../../feedback/useReplyNews';
import { Page } from '../Page';
import { SHAPES } from '../shapes';
import { useZh } from '../shell';
import { Way, type Step } from '../Way';
import '../mods/rows.css';
import '../../feedback/feedback.css';
import '../bot/bot.css';
import './wishes.css';
import { Board as BotFeedbackBoard } from '../bot/feedback/Board';
import { wishesTabOf } from './facts';
import { PluginFeedbackBoard } from './PluginFeedbackBoard';
import { WishBoard } from './WishBoard';

/**
 * 社区共创三格：
 * 1. Mod 许愿台（/wishes）—— 玩家许愿最想实装的模组，按“我也想要”票数排行；
 * 2. 问题反馈（/feedback 或 /wishes?tab=feedback）—— 启动器、模组和网页的问题都写在这里；
 * 3. Bot 反馈（/bot-feedback 或 /wishes?tab=bot-feedback）—— QQ 机器人的故障、指令问题与功能建议。
 */
export function WishesPage() {
  const zh = useZh();
  const { pathname } = useLocation();
  const [params] = useSearchParams();
  const box = useRef<HTMLDivElement>(null);

  const tab = wishesTabOf(pathname, params);

  const news = useReplyNews();
  const fresh = zh ? '有新进展' : 'New progress';
  const steps: Step[] = [
    { id: 'wishes', label: zh ? 'Mod 许愿台' : 'Mod Wishlist', to: '/wishes', glyph: SHAPES.wish, note: news.wishes ? fresh : undefined },
    { id: 'feedback', label: zh ? '问题反馈' : 'Feedback', to: '/feedback', glyph: SHAPES.flag, note: news.feedback ? fresh : undefined },
    { id: 'bot-feedback', label: zh ? 'Bot 反馈' : 'Bot Feedback', to: '/bot-feedback', glyph: SHAPES.bot },
  ];

  const [seen, setSeen] = useState({ tab, turned: false });
  if (seen.tab !== tab) setSeen({ tab, turned: true });

  const title =
    tab === 'wishes'
      ? zh ? 'Mod 许愿台' : 'Mod Wishlist'
      : tab === 'feedback'
        ? zh ? '问题反馈' : 'Feedback'
        : zh ? 'Bot 反馈' : 'Bot Feedback';

  return (
    <Page title={title} className={tab === 'bot-feedback' ? 'xsws xsws--bot' : 'xsws'}>
      <div ref={box} className="xsw-wrap xsl-two xsl-deck" data-turned={seen.turned || undefined}>
        <Way label={zh ? '许愿与反馈' : 'Wishlist and feedback'} steps={steps} on={tab} />
        {tab === 'wishes' ? <WishBoard box={box} /> : tab === 'feedback' ? <PluginFeedbackBoard box={box} /> : <BotFeedbackBoard box={box} />}
      </div>
    </Page>
  );
}
