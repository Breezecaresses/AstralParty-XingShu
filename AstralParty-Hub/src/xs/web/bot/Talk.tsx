import { useLayoutEffect, useRef, type ReactNode } from 'react';
import type { BotCommandItem, BotFaqItem } from '../../../pages/workshop-atelier/botGuideData';
import { Mark } from '../../launcher/Glyph';
import { Clauses } from '../Clauses';
import { BrandMark } from '../shapes';
import { useZh } from '../shell';
import { isCalm } from '../useMedia';
import { BIND, bitsOf, canName, copiedSaid, firstOf, HELP, linesOf, LOGIN, needOf, othersOf, questionOf, quoted, sendOf, slotName, spoken } from './facts';
import { useCopied } from './useCopy';

/**
 * 画成聊天的样子：靠右的是人发的话，靠左的是星枢说的。黄色的都能发出去，点了就复制。
 * 指令和说明的原文在 botGuideData.ts，由写 Bot 的人维护，只有中文。
 */

/** 一句能发的话。要自己填的地方画成虚线框，复制时停在它前面。 */
export function Say({ command, spot }: { command: string; spot: string }) {
  const zh = useZh();
  const { copied, copy } = useCopied();
  const text = useRef<HTMLSpanElement>(null);
  const done = copied?.spot === spot && copied.ok;
  return (
    <button
      type="button"
      className="xsbt-say"
      data-done={done || undefined}
      aria-label={zh ? `复制指令：${spoken(command, zh)}` : `Copy the command ${spoken(command, zh)}`}
      onClick={({ currentTarget }) => {
        // 苹果的浏览器点按钮不给焦点，右边那一块靠焦点知道说的是哪一条。
        currentTarget.focus({ preventScroll: true });
        if (text.current) copy(spot, sendOf(command).text, copiedSaid(command, zh), zh ? '没有复制上，已替你选中，请手动复制。' : 'It was not copied. The text is selected, please copy it by hand.', text.current);
      }}
    >
      <span className="xsbt-bubble" lang="zh-CN">
        <span ref={text}>{bitsOf(command).map((bit, i) => (bit.slot ? <i key={i}>{slotName(bit.slot, zh)}</i> : bit.text))}</span>
        <em aria-hidden="true"><Mark name="check" /></em>
      </span>
    </button>
  );
}

/** 一行说明。spots 是归它管的那几句：复制好以后，说明的地方换成“已复制”，不另占地方。 */
export function Note({ text, spots, lang }: { text: string; spots: readonly string[]; lang?: string }) {
  const { copied } = useCopied();
  const said = copied && spots.includes(copied.spot) ? copied.said : '';
  return <p className="xsbt-swap" data-said={said ? '' : undefined}><span lang={lang}>{text}</span>{said && <b>{said}</b>}</p>;
}

/** 靠右的一句，下面的小字写发出去会看到什么。 */
export function Line({ command, note, spot, lang }: { command: string; note: string; spot: string; lang?: string }) {
  return (
    <div className="xsbt-line">
      <Say command={command} spot={spot} />
      <Note text={quoted(note)} spots={[spot]} lang={lang} />
    </div>
  );
}

/** 原文里的一段或几段。指令用黄字，短的不拆成两行。 */
export function Prose({ text }: { text: string }) {
  return linesOf(text).map((line, i) => <p key={i}>{line.map((part, j) => (part.code ? <b key={j} className={part.text.length <= 12 ? 'xsw-whole' : undefined}>{part.text}</b> : part.text))}</p>);
}

/** 靠左的一段：星枢说的。 */
export function Answer({ children, lang }: { children: ReactNode; lang?: string }) {
  return <div className="xsbt-answer" lang={lang}>{children}</div>;
}

/** 靠左的一段，里面有能发的话。spot 后面接上那句话自己，就是它的编号。 */
function Offer({ text, commands, spot }: { text: string; commands: readonly string[]; spot: string }) {
  return (
    <div className="xsbt-answer xsbt-offer">
      <Note text={text} spots={commands.map((command) => `${spot}/${command}`)} />
      <div>{commands.map((command) => <Say key={command} command={command} spot={`${spot}/${command}`} />)}</div>
    </div>
  );
}

/** 一条指令怎么发。spot 用来区分同一条指令在页面上的几处。 */
export function CommandTalk({ item, spot }: { item: BotCommandItem; spot: string }) {
  const zh = useZh();
  const others = othersOf(item);
  const first = firstOf(item.auth);
  return (
    <>
      {item.examples.map(({ cmd, note }, i) => <Line key={cmd} command={cmd} note={note} spot={`${spot}/${item.id}/${i}`} lang="zh-CN" />)}
      <Answer lang="zh-CN"><Prose text={[item.details, ...(item.tips ?? [])].join('\n')} /></Answer>
      {canName(item) && <Answer><p>{zh ? '也可以在指令后面 @ 一位群友。' : 'You can also @ someone in the group after the command.'}</p></Answer>}
      {others.length > 0 && <Offer text={zh ? '还可以发：' : 'You can also send:'} commands={others} spot={`${spot}/${item.id}`} />}
      {first && (
        <Offer
          text={first === LOGIN ? (zh ? '还没有授权的，先发这一句：' : 'Not authorized yet? Send this first:') : zh ? '还没有绑定 UID 的，先发这一句：' : 'No UID linked yet? Send this first:'}
          commands={[first]}
          spot={`${spot}/${item.id}/first`}
        />
      )}
    </>
  );
}

/** 一问一答。under 是就展开在那个问题下面：不再重复一遍问题。 */
export function FaqTalk({ faq, under = false }: { faq: BotFaqItem; under?: boolean }) {
  return (
    <>
      {!under && <p className="xsbt-asked" lang="zh-CN"><Clauses text={questionOf(faq)} /></p>}
      <Answer lang="zh-CN"><Prose text={faq.answer} /></Answer>
      {faq.bullets?.map((bullet) => <Answer key={bullet} lang="zh-CN"><Prose text={bullet} /></Answer>)}
    </>
  );
}

/** 第一次用，照着发的几句。 */
export function StartTalk() {
  const zh = useZh();
  const lines = [
    [BIND, zh ? '告诉它你的 UID，只用发一次。' : 'Tell it your UID. You only do this once.'],
    ['/战绩', zh ? '你最近的十局。' : 'Your last ten matches.'],
    ['趴手牌', zh ? '正在打的这一局，大家手里有什么牌。' : 'What everyone is holding in your current match.'],
    [LOGIN, zh ? '看好友、扫店、打小镇这些，要先授权。' : 'Needed first for your friend list, shopping, the town and so on.'],
  ];
  return (
    <>
      <Answer><p><Clauses text={zh ? '第一次用，照着发这几句。点一下就能复制。' : 'New here? Send these, one by one. Click to copy.'} /></p></Answer>
      {lines.map(([command, note], i) => <Line key={command} command={command} note={note} spot={`start/${i}`} />)}
      <Offer text={zh ? '不知道发什么的时候：' : 'Whenever you are not sure what to send:'} commands={[HELP]} spot="start" />
    </>
  );
}

/** 要先做什么，写在聊天窗口右上角。 */
export function Need({ auth }: { auth: BotCommandItem['auth'] }) {
  const need = needOf(auth, useZh());
  return need ? <em className="xs-tag">{need}</em> : null;
}

/**
 * 右边的聊天窗口。换了一样东西（id 不同）就翻一下，从头看起。
 * 里面的字比窗口长时自己滚动。still 是里面没有能点的东西：Tab 会停在窗口上，键盘才滚得动它。
 */
export function Chat({ id, label, tag, still = false, children }: { id: string; label: string; tag?: ReactNode; still?: boolean; children: ReactNode }) {
  const zh = useZh();
  const box = useRef<HTMLElement>(null);
  const talk = useRef<HTMLDivElement>(null);
  const shown = useRef(id);
  useLayoutEffect(() => {
    if (shown.current === id) return;
    shown.current = id;
    talk.current?.scrollTo({ top: 0, behavior: 'instant' });
    if (!isCalm()) box.current?.animate([{ transform: 'perspective(1100px) rotateY(-46deg) scale(.97)' }, {}], { duration: 170, easing: 'cubic-bezier(.2,0,0,1)' });
  }, [id]);
  return (
    <section ref={box} className="xsbt-chat" aria-label={label}>
      <header><BrandMark /><b className="xs-serif">{zh ? '星枢' : 'XingShu'}</b>{tag}</header>
      <div ref={talk} className="xsbt-talk" tabIndex={still ? 0 : -1}>{children}</div>
    </section>
  );
}
