import { useEffect, useLayoutEffect, useMemo, useRef, useState, type ReactNode, type RefObject } from 'react';
import { Link } from 'react-router-dom';
import type { BotCommandItem, BotFaqItem } from '../../../pages/workshop-atelier/botGuideData';
import { DISCORD_URL } from '../../../shared/contact';
import { Head } from '../account/Head';
import { Clauses } from '../Clauses';
import { usePointed } from '../mods/Rows';
import { Lens } from '../shapes';
import { useShell, useZh } from '../shell';
import { useKept } from '../stats/useKept';
import { FINGER, isCalm, SMALL } from '../useMedia';
import { useSettled } from '../useSettled';
import { useSlash } from '../useSlash';
import { FAQS, findCommands, findFaqs, howOf, questionOf, quickOf, type Group, type Spot } from './facts';
import { CopyGroup, JoinDialog } from './JoinDialog';
import { CommandRow, FaqRow } from './Rows';
import { Chat, CommandTalk, FaqTalk, Need, StartTalk } from './Talk';
import { useCopied } from './useCopy';
import { useOpen } from './useOpen';

/** 清单里的一行：右边认它用的编号，说的是哪一条。 */
interface Entry {
  id: string;
  command?: BotCommandItem;
  faq?: BotFaqItem;
  ask?: string;
}

const fromCommands = (commands: readonly BotCommandItem[]): Entry[] => commands.map((command) => ({ id: command.id, command }));
const fromFaqs = (faqs: readonly BotFaqItem[]): Entry[] => faqs.map((faq) => ({ id: faq.id, faq }));

/** 搜不到的时候给的几个词。 */
const TRY = ['手牌', '战绩', '扫店', '开车', '焚决'];

const FAQ_LINES = { zh: ['没有回应，', '先看这里。'], en: ['No answer?', 'Start here.'] };
const START_LINES = { zh: ['想查什么，', '在群里问一句就行。'], en: ['Whatever you need,', 'just ask in the chat.'] };

/** 开始页大标题下面的几个按钮。 */
function Doors({ onJoin }: { onJoin: () => void }) {
  const zh = useZh();
  const { openContact } = useShell();
  const { copied } = useCopied();
  const said = copied?.spot === 'start/group' ? copied.said : '';
  return (
    <>
      <div className="xsw-acts">
        <CopyGroup spot="start/group" main />
        <button type="button" className="xs-btn xs-btn--outline" onClick={onJoin}>{zh ? '把星枢加进我的群' : 'Add it to my group'}</button>
        <button type="button" className="xs-btn xs-btn--quiet" onClick={openContact}>{zh ? '其他 QQ 群' : 'Other QQ groups'}</button>
        <a className="xs-btn xs-btn--quiet" href={DISCORD_URL} target="_blank" rel="noreferrer">Discord</a>
      </div>
      <p className="xsbt-fine xsbt-swap" data-said={said ? '' : undefined}>
        <Clauses text={zh ? '进了交流群就能用，不用 @，直接发。私聊它也可以。大部分指令不用登录。' : 'Join the QQ group and send a message, no @ needed. Private chat works too. Most commands work without signing in.'} />
        {said && <b>{said}</b>}
      </p>
    </>
  );
}

/** 一格：上面一句大标题，左边是能发的指令（或者问题），右边是聊天的样子。 */
export function Guide({ spot: { section, all, item }, groups, box }: { spot: Spot; groups: readonly Group[]; box: RefObject<HTMLElement | null> }) {
  const zh = useZh();
  const { at, wide, hear, cross } = usePointed(box, item);
  // 在地址栏里改了 # 的，历史里还算原来那一条：记的时候带上是哪一格、哪一条，不然会拿到上一格的。
  const kept = `bot:${section}:${item}`;
  const [query, setQuery] = useKept(`${kept}:query`, '');
  const [every, setEvery] = useKept(`${kept}:every`, all);
  const { open, flip } = useOpen(box, wide, `${kept}:open`, item ? [item] : []);
  const [joining, setJoining] = useState(false);
  const find = useRef<HTMLDivElement>(null);
  const field = useRef<HTMLInputElement>(null);
  const whole = useRef<HTMLElement>(null);
  useSlash(field);

  /**
   * 手机和平板上，弹出来的键盘挡住下半屏：去搜索框时把这一行带到最上面，找到的才看得见。
   * 去过一次以后，下面一直留够高：找到的多一条少一条，这一行都不动。
   */
  const [risen, setRisen] = useState(0);
  const rise = () => {
    if (window.matchMedia(`${FINGER}, ${SMALL}`).matches) setRisen((times) => times + 1);
  };
  useLayoutEffect(() => {
    if (risen) find.current?.scrollIntoView({ block: 'start', behavior: isCalm() ? 'instant' : 'smooth' });
  }, [risen]);

  const group = groups.find(({ id }) => id === section);
  const asking = section === 'faq';
  const starting = !group && !asking;
  const searching = query.trim() !== '';
  const total = useMemo(() => groups.reduce((sum, { commands }) => sum + commands.length, 0), [groups]);

  /** 左边一段一段的清单。 */
  const parts = useMemo<{ title: string; rows: Entry[] }[]>(() => {
    if (searching) {
      const commands = findCommands(groups, query);
      const faqs = findFaqs(FAQS, query);
      return [
        { title: zh ? `找到 ${commands.length} 条指令` : `${commands.length} ${commands.length === 1 ? 'command' : 'commands'}`, rows: fromCommands(commands) },
        { title: zh ? `${faqs.length} 个常见问题` : `${faqs.length} ${faqs.length === 1 ? 'question' : 'questions'}`, rows: fromFaqs(faqs) },
      ].filter(({ rows }) => rows.length);
    }
    if (asking) return [{ title: zh ? '常见问题' : 'Questions', rows: fromFaqs(FAQS) }];
    if (group) return [{ title: group.title, rows: fromCommands(group.commands) }];
    return [
      { title: zh ? '常用的几句' : 'Asked most often', rows: quickOf(groups, zh).map(({ ask, command }) => ({ id: `quick/${command.id}`, command, ask })) },
      ...(every ? groups.map(({ title, commands }) => ({ title, rows: fromCommands(commands) })) : []),
    ];
  }, [searching, query, groups, zh, asking, group, every]);

  const rows = parts.flatMap((part) => part.rows);
  // 开始页平时右边是“第一次用”的那几句，指到一条才换。
  const on = rows.find(({ id }) => id === at) ?? (starting && !searching ? undefined : rows[0]);
  // 找的是什么也念出来：换了一个词、条数碰巧一样时，字也变了，读屏软件才会再念。
  const word = query.trim();
  const tally = useSettled(
    !searching ? ''
      : rows.length ? (zh ? `“${word}”：` : `“${word}”: `) + parts.map(({ title }) => title).join(zh ? '，' : ', ')
        : zh ? `没有找到“${word}”` : `Nothing found for “${word}”`,
  );

  // 旧教程的“指令总览”：打开就看到全部指令。返回时停在离开的地方，不动。
  useEffect(() => {
    if (all && window.scrollY === 0) whole.current?.scrollIntoView();
    // 只在刚打开时做一次。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const clear = () => {
    setQuery('');
    field.current?.focus();
  };

  const row = (entry: Entry): ReactNode => {
    const shared = { id: entry.id, on: wide && entry === on, wide, open: !wide && open.includes(entry.id), onFlip: () => flip(entry.id) };
    if (entry.command) return <CommandRow key={entry.id} {...shared} item={entry.command} ask={entry.ask} />;
    return entry.faq && <FaqRow key={entry.id} {...shared} faq={entry.faq} />;
  };

  const lines = group ? group.lines : (asking ? FAQ_LINES : START_LINES)[zh ? 'zh' : 'en'];
  /** 清单标题下面那句：点了会怎样。只搜到问题的，说的是问题。 */
  const how = !rows.length ? (zh ? '换一个说法试试，或者找下面这几个。' : 'Try another word, or one of these.')
    : rows[0].command ? (zh ? '点一下就复制，到群里粘贴。有虚线框的，粘贴以后接着填。' : 'Click to copy, then paste it in the group. Fill in any dashed box after pasting.')
      : wide ? (zh ? '点一个问题，右边就是回答。' : 'Pick a question to read the answer.')
        : zh ? '点开一个问题看回答。' : 'Open a question to read the answer.';
  const start = <Chat id="start" label={zh ? '第一次用，照着发这几句' : 'What to send first'}><StartTalk /></Chat>;

  return (
    <>
      <div className="xsl-main" {...hear} onKeyDown={(event) => cross(event, on?.id)}>
        <div data-id="">
          <Head lines={lines}>
            {starting && <Doors onJoin={() => setJoining(true)} />}
          </Head>
          {section === 'account' && (
            <p className="xsbt-fine"><Clauses text={zh ? '想让它每天自动做，授权以后再发一次“趴托管”，选好要做的几项。' : 'To have it done every day, send 趴托管 once you have authorized, and choose what it should do.'} /></p>
          )}
          {section === 'account' && (
            <p className="xs-note xsbt-safe">{zh ? '只在“趴登录”给的官方授权页里输入手机号、验证码或扫码。不要把验证码、密码发到群里。' : 'Enter your phone number or code, or scan, only on the official page that 趴登录 gives you. Never post a code or password in a group.'}</p>
          )}
          {section === 'tools' && (
            <p className="xsbt-fine"><Clauses text={zh ? '想和它聊天，在群里 @星枢，后面写想说的话。' : 'To chat with it, @ it in the group and type what you want to say.'} /></p>
          )}
          {starting && !wide && start}
        </div>

        <div ref={find} className="xsbt-find">
          <div>
            <h2 className="xs-serif">{parts[0]?.title ?? (zh ? '没有找到' : 'Nothing found')}</h2>
            <p><Clauses text={how} /></p>
          </div>
          <label className="xsl-search">
            <Lens />
            <input
              ref={field}
              type="search"
              value={query}
              enterKeyHint="search"
              placeholder={zh ? '搜索指令或问题' : 'Search commands'}
              aria-label={zh ? '在全部指令和常见问题里找' : 'Search all commands and questions'}
              onFocus={rise}
              onChange={(event) => setQuery(event.target.value)}
            />
          </label>
        </div>

        <div className="xsbt-parts" data-tall={risen > 0 || undefined}>
          {parts.map(({ title, rows: list }, i) => (
            <section key={i} ref={i === 1 ? whole : undefined} className="xsbt-part">
              {i > 0 && <h2 className="xs-serif">{title}</h2>}
              <ul className="xsbt-rows">{list.map(row)}</ul>
              {i === 0 && starting && !searching && (
                <button type="button" className="xs-btn xs-btn--outline xsbt-every" aria-expanded={every} onClick={() => setEvery(!every)}>
                  {every ? (zh ? '收起全部指令' : 'Hide the full list') : zh ? `查看全部 ${total} 条指令` : `See all ${total} commands`}
                </button>
              )}
            </section>
          ))}

          {searching && !rows.length && (
            <div className="xsw-acts xsbt-none">
              {TRY.map((one) => <button key={one} type="button" className="xs-btn xs-btn--outline xs-btn--sm" lang="zh-CN" onClick={() => { setQuery(one); field.current?.focus(); }}>{one}</button>)}
              <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={clear}>{zh ? '清空搜索' : 'Clear'}</button>
            </div>
          )}
        </div>
        {asking && !searching && (
          <p className="xsbt-more">{zh ? '还是没有解决？' : 'Still stuck?'}<Link to={{ search: '?section=feedback' }}>{zh ? '写一条反馈' : 'Send feedback'}</Link></p>
        )}
        <p className="xs-sr" role="status">{tally}</p>
      </div>

      {wide && (
        <div className="xsl-side" onKeyDown={(event) => cross(event, on?.id)}>
          {on?.command ? (
            <Chat id={on.command.id} label={howOf(on.command.command, zh)} tag={<Need auth={on.command.auth} />}><CommandTalk item={on.command} spot="talk" /></Chat>
          ) : on?.faq ? (
            <Chat id={on.faq.id} label={questionOf(on.faq)} still><FaqTalk faq={on.faq} /></Chat>
          ) : start}
        </div>
      )}

      {joining && <JoinDialog onClose={() => setJoining(false)} />}
    </>
  );
}
