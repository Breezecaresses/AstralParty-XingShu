import { useRef, useState } from 'react';
import { useLocation, useSearchParams } from 'react-router-dom';
import { Page } from '../Page';
import { SHAPES } from '../shapes';
import { useZh } from '../shell';
import { Way, type Step } from '../Way';
import '../mods/rows.css';
import './wishes.css';
import { PluginFeedbackBoard } from './PluginFeedbackBoard';
import { WishBoard } from './WishBoard';

/**
 * 社区共创两格：
 * 1. Mod 许愿台（/wishes）—— 玩家许愿最想实装的模组，按“我也想要”票数排行；
 * 2. 插件问题总反馈（/feedback 或 /wishes?tab=feedback）—— 汇总全部官方模块、社区模组与双端启动器的故障反馈。
 */
export function WishesPage() {
  const zh = useZh();
  const { pathname } = useLocation();
  const [params] = useSearchParams();
  const box = useRef<HTMLDivElement>(null);

  const tab: 'wishes' | 'feedback' =
    pathname === '/feedback' || params.get('tab') === 'feedback' ? 'feedback' : 'wishes';

  const steps: Step[] = [
    { id: 'wishes', label: zh ? 'Mod 许愿台' : 'Mod Wishlist', to: '/wishes', glyph: SHAPES.wish },
    { id: 'feedback', label: zh ? '插件总反馈' : 'Plugin Issues', to: '/feedback', glyph: SHAPES.flag },
  ];

  const [seen, setSeen] = useState({ tab, turned: false });
  if (seen.tab !== tab) setSeen({ tab, turned: true });

  const title =
    tab === 'wishes'
      ? zh ? 'Mod 许愿台' : 'Mod Wishlist'
      : zh ? '插件问题总反馈' : 'Plugin Issue Tracker';

  return (
    <Page title={title} className="xsws">
      <div ref={box} className="xsw-wrap xsl-two xsl-deck" data-turned={seen.turned || undefined}>
        <Way label={zh ? '许愿与反馈' : 'Wishlist and feedback'} steps={steps} on={tab} />
        {tab === 'wishes' ? <WishBoard box={box} /> : <PluginFeedbackBoard box={box} />}
      </div>
    </Page>
  );
}
