import { useId } from 'react';
import type { BotCommandItem, BotFaqItem } from '../../../pages/workshop-atelier/botGuideData';
import { Mark } from '../../launcher/Glyph';
import { Clauses } from '../Clauses';
import { useZh } from '../shell';
import { howOf, namesOf, needOf, questionOf, quoted } from './facts';
import { CommandTalk, FaqTalk, Say } from './Talk';
import { useCopied } from './useCopy';

/** 一行共有的：id 是右边认它用的编号；wide 是右边放得下聊天窗口，放不下的才在这一行下面展开（open）。 */
interface Row {
  id: string;
  on: boolean;
  wide: boolean;
  open: boolean;
  onFlip: () => void;
}

/** 窄的时候才有：整行除了气泡，点哪里都能展开。 */
export function Opener({ open, label, panel, onFlip }: { open: boolean; label: string; panel: string; onFlip: () => void }) {
  return <button type="button" className="xsbt-open" aria-expanded={open} aria-controls={open ? panel : undefined} aria-label={label} onClick={onFlip}><Mark name="down" /></button>;
}

/** 一行一条指令。整行点哪里都是复制第一个名字；ask 是心里想的那句话，写在前面，有它就不写用途。 */
export function CommandRow({ id, item, ask, on, wide, open, onFlip }: Row & { item: BotCommandItem; ask?: string }) {
  const zh = useZh();
  const panel = useId();
  const { copied } = useCopied();
  const names = namesOf(item.command);
  const said = names.some((_, i) => copied?.spot === `${id}/${i}`) ? copied?.said : '';
  const need = needOf(item.auth, zh);
  const bubbles = <span className="xsbt-names">{names.map((name, i) => <Say key={name} command={name} spot={`${id}/${i}`} />)}</span>;
  const done = said && <b>{said}</b>;
  return (
    <li id={ask ? undefined : `cmd-${item.id}`} className={`xsbt-row${ask ? ' xsbt-row--ask' : ''}`} data-id={id} data-on={on || undefined} data-open={open || undefined}>
      <div className="xsbt-head">
        {ask ? (
          <>
            <span className="xsbt-ask xsbt-swap" data-said={said ? '' : undefined}><span>{ask}{need && <small>{need}</small>}</span>{done}</span>
            {bubbles}
          </>
        ) : (
          <>
            {bubbles}
            <span className="xsbt-use xsbt-swap" data-said={said ? '' : undefined}><span lang="zh-CN">{quoted(item.summary)}</span>{done}</span>
            {need && <span className="xsbt-need">{need}</span>}
          </>
        )}
        {!wide && <Opener open={open} label={howOf(item.command, zh)} panel={panel} onFlip={onFlip} />}
      </div>
      {open && <div id={panel} className="xsbt-talk xsbt-inline"><CommandTalk item={item} spot={`${id}/talk`} /></div>}
    </li>
  );
}

/** 一行一个问题。右边放得下时，点它是到右边去看回答：里面的字长，键盘要能滚。 */
export function FaqRow({ id, faq, on, wide, open, onFlip }: Row & { faq: BotFaqItem }) {
  const panel = useId();
  return (
    <li id={id} className="xsbt-row xsbt-row--faq" data-id={id} data-on={on || undefined} data-open={open || undefined}>
      <div className="xsbt-head">
        <button
          type="button"
          className="xsbt-question"
          lang="zh-CN"
          aria-expanded={wide ? undefined : open}
          aria-controls={open ? panel : undefined}
          onClick={({ currentTarget }) => {
            // 苹果的浏览器点按钮不给焦点，右边那一块靠焦点知道说的是哪一条。
            currentTarget.focus({ preventScroll: true });
            onFlip();
          }}
        >
          <Clauses text={questionOf(faq)} />
        </button>
        <Mark name={wide ? 'go' : 'down'} />
      </div>
      {open && <div id={panel} className="xsbt-talk xsbt-inline"><FaqTalk faq={faq} under /></div>}
    </li>
  );
}
