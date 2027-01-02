import { useMemo, useRef, useState, type CSSProperties } from 'react';
import { Navigate, useLocation, useSearchParams } from 'react-router-dom';
import { BOT_CATEGORIES } from '../../../pages/workshop-atelier/botGuideData';
import { PAGE_GLYPHS } from '../../launcher/glyphPaths';
import { Page } from '../Page';
import { SHAPES } from '../shapes';
import { useZh } from '../shell';
import { Way, type Step } from '../Way';
import { Guide } from './Guide';
import { botFeedbackRedirectOf, FAQS, groupsOf, spotOf, type GroupGlyph } from './facts';
import { CopyProvider, useCopy } from './useCopy';
import '../mods/rows.css';
import './bot.css';

const glyphOf = (name: GroupGlyph) => (name === 'talk' ? SHAPES.talk : PAGE_GLYPHS[name]);

/** 手机上一行排六格，粉块要知道自己在第几行第几列。 */
const COLUMNS = 6;

/**
 * QQ 群里的 Bot 怎么用。一类指令一格，最后一格是常见问题（Bot 反馈已归入“许愿反馈”）。
 * 看哪一格写在地址里（?section=），#cmd-编号 指着某一条：旧教程发出去的链接都还有效。
 */
export function BotPage() {
  const zh = useZh();
  const [params] = useSearchParams();
  const { hash, search } = useLocation();
  const box = useRef<HTMLDivElement>(null);
  const copying = useCopy();
  const groups = useMemo(() => groupsOf(BOT_CATEGORIES, zh), [zh]);
  const asked = params.get('section');
  const redirectTarget = botFeedbackRedirectOf(search);
  const spot = useMemo(() => spotOf(asked, hash, groups, FAQS), [asked, hash, groups]);
  const { section, all, item } = spot;

  const to = (id: string) => ({ search: id ? `?section=${id}` : '' });
  const steps: Step[] = [
    { id: '', label: zh ? '开始' : 'Start', to: to(''), glyph: SHAPES.bot },
    ...groups.map(({ id, cell, glyph }) => ({ id, label: cell, to: to(id), glyph: glyphOf(glyph) })),
    { id: 'faq', label: zh ? '常见问题' : 'FAQ', to: to('faq'), glyph: SHAPES.question },
  ];
  const at = steps.findIndex(({ id }) => id === section);

  /** 换过格子的，右边翻一下；刚打开的不翻。 */
  const [seen, setSeen] = useState({ section, turned: false });
  if (seen.section !== section) setSeen({ section, turned: true });

  if (redirectTarget) return <Navigate to={redirectTarget} replace />;

  const title = section === '' ? 'Bot' : `${groups.find(({ id }) => id === section)?.title ?? steps[at]?.label ?? 'Bot'} · Bot`;
  return (
    <Page title={title} className="xsbt">
      <CopyProvider value={copying}>
        <div ref={box} className="xsw-wrap xsl-two xsl-deck" data-turned={seen.turned || undefined} style={{ '--col': at % COLUMNS, '--row': Math.floor(at / COLUMNS) } as CSSProperties}>
          <Way label={zh ? 'Bot 教程' : 'Bot guide'} steps={steps} on={section} />
          <Guide key={`${section}|${all}|${item}`} spot={spot} groups={groups} box={box} />
        </div>
      </CopyProvider>
    </Page>
  );
}
