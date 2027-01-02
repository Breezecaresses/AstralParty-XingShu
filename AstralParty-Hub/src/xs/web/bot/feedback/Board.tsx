import { useRef, useState, type ReactNode, type RefObject } from 'react';
import { Link } from 'react-router-dom';
import type { BotFeedbackItem, BotFeedbackStatus } from '../../../../shared/platformAccountClient';
import { Mark } from '../../../launcher/Glyph';
import { Head } from '../../account/Head';
import { Clauses } from '../../Clauses';
import { Ago } from '../../mod/Ago';
import { useMiddle, usePointed } from '../../mods/Rows';
import { useZh } from '../../shell';
import { Once } from '../../Once';
import { TwoStep } from '../../TwoStep';
import { Answer, Chat, Prose } from '../Talk';
import { useOpen } from '../useOpen';
import { filtersOf, kindName, leadOf, pagesOf, statusName, voteName } from './facts';
import { Handle } from './Handle';
import { useBoard } from './useBoard';
import { Write } from './Write';

const LINES = { zh: ['QQ 机器人，', '哪里不对写这里。'], en: ['QQ bot issue?', 'Report it here.'] };

/** 处理到哪一步：空格是待处理，半格是排查中，满格是已解决，中间一道是已关闭。旁边都有字。 */
const Step = ({ status }: { status: BotFeedbackStatus }) => <i className="xsbt-step" data-status={status} aria-hidden="true" />;

/** 有同样的情况，按一下加一；再按一下收回。 */
function Vote({ item, busy, onVote }: { item: BotFeedbackItem; busy: boolean; onVote: () => void }) {
  const zh = useZh();
  return (
    <Once className="xsbt-vote" aria-pressed={item.viewerVoted} aria-busy={busy || undefined} onPick={onVote}>
      <Mark name={item.viewerVoted ? 'check' : 'plus'} />{voteName(item.kind, zh)}{item.upvotes > 0 && <b>{item.upvotes}</b>}
    </Once>
  );
}

/** 一条反馈和它的回复，画成聊天的样子。children 是能对它做的事；under 是就展开在那一条下面，不再重复标题。 */
function FeedbackTalk({ item, under = false, children }: { item: BotFeedbackItem; under?: boolean; children?: ReactNode }) {
  const zh = useZh();
  return (
    <>
      <div className="xsbt-line">
        <div className="xsbt-asked">{!under && <strong>{item.title}</strong>}<p>{item.detail}</p></div>
        <p>{item.authorName}{item.canManage && item.authorUid !== null && <span className="xsbt-uid">UID {item.authorUid}</span>}<Ago at={item.createdAt} /></p>
      </div>
      {item.adminReply ? (
        <div className="xsbt-line xsbt-line--back">
          <Answer><Prose text={item.adminReply} /></Answer>
          <p>{item.repliedBy || (zh ? '星枢官方' : 'XingShu')}{item.repliedAt > 0 && <Ago at={item.repliedAt} />}</p>
        </div>
      ) : (
        <Answer><p>{item.status === 'open' ? (zh ? '已经收到，还没有回复。' : 'Received. No answer yet.') : zh ? `${statusName(item.status, zh)}，没有写回复。` : `${statusName(item.status, zh)}. No answer was written.`}</p></Answer>
      )}
      {item.canManage && item.contact && <Answer><p>{zh ? '联系方式，只有管理员看得到：' : 'Contact, shown to admins only: '}<b>{item.contact}</b></p></Answer>}
      {children && <div className="xsbt-acts">{children}</div>}
    </>
  );
}

/** 还没有指着哪一条的时候：怎么写，查起来最快。 */
function HowTalk() {
  const zh = useZh();
  return (
    <>
      <Answer><p>{zh ? '写清楚这三样，查起来最快：' : 'These three things help the most:'}</p></Answer>
      <p className="xsbt-asked">{zh ? '在哪里发的：群里还是私聊' : 'Where you sent it: a group or a private chat'}</p>
      <p className="xsbt-asked">{zh ? '发了什么：原样抄下来' : 'What you sent, word for word'}</p>
      <p className="xsbt-asked">{zh ? '它回了什么，应该回什么' : 'What came back, and what you expected'}</p>
      <Answer><p>{zh ? '在 QQ 群或私聊里直接发「趴反馈 遇到的问题」也会同步到这里。写的内容所有人都看得到，不要写密码和验证码；联系方式只有管理员看得到。' : 'You can also send “趴反馈 <details>” in QQ to post here. Everyone can read what you write, so leave out passwords and codes. Only admins see your contact.'}</p></Answer>
    </>
  );
}

/** 问题反馈：左边是大家写过的，指着哪一条，右边就是那一条和它的回复。 */
export function Board({ box }: { box: RefObject<HTMLElement | null> }) {
  const zh = useZh();
  const top = useRef<HTMLDivElement>(null);
  const board = useBoard(top);
  const { list, old, filter, page, trouble, reading, busy, failed } = board;
  const { at, wide, hear, cross } = usePointed(box, '');
  const { open, flip } = useOpen(box, wide, 'bot:feedback');
  // 退回来时选着的那一步可能在屏幕外面。清单晚一点才读到的，按钮画出来以后再带一次。
  const types = useRef<HTMLDivElement>(null);
  useMiddle(types, list ? filter : '');
  const [writing, setWriting] = useState(false);
  const [handling, setHandling] = useState<BotFeedbackItem | null>(null);
  const [sent, setSent] = useState(false);

  // 换了一步却没有读到：上一步的不留在这一步下面。
  const mine = old && trouble ? null : list;
  const items = mine?.items ?? [];
  const on = items.find(({ id }) => id === at);
  const pages = mine ? pagesOf(mine) : 1;

  const vote = (item: BotFeedbackItem) => <Vote item={item} busy={busy.includes(item.id)} onVote={() => board.vote(item)} />;
  /** 右边放得下时，投票在那一行上；放不下时，和别的一起放在展开的内容里。 */
  const acts = (item: BotFeedbackItem) => (!wide || item.canManage || item.canDelete) && (
    <>
      {!wide && vote(item)}
      {item.canManage && <button type="button" className="xsbt-act" onClick={() => setHandling(item)}>{item.adminReply ? (zh ? '修改回复' : 'Edit the answer') : zh ? '处理这一条' : 'Answer this'}</button>}
      {item.canDelete && <TwoStep className="xsbt-act" label={zh ? '删除' : 'Delete'} sure={zh ? '确定删除？' : 'Delete it?'} busy={busy.includes(item.id)} onSure={() => board.remove(item)} />}
    </>
  );

  return (
    <>
      <div className="xsl-main" {...hear} onKeyDown={(event) => cross(event, on?.id)}>
        <div data-id="">
          <Head lines={LINES[zh ? 'zh' : 'en']}>
            <p className="xsa-lead"><Clauses text={leadOf(list?.counts, zh)} /></p>
            <div className="xsw-acts">
              <button type="button" className="xs-btn xs-btn--primary" onClick={() => { setSent(false); setWriting(true); }}>{zh ? '写一条反馈' : 'Write feedback'}</button>
              <Link className="xs-btn xs-btn--quiet" to="/bot">{zh ? '查看 Bot 指令教程' : 'Browse Bot guide'}</Link>
            </div>
          </Head>
          <p className="xsbt-fine" role="status">{sent ? (zh ? '反馈已提交，回复会写在那一条里。' : 'Sent. The answer will show up there.') : ''}</p>
        </div>

        <div ref={top} className="xsbt-board" tabIndex={-1} role="group" aria-label={zh ? '大家写过的反馈' : 'Feedback so far'} aria-busy={reading || undefined}>
          <div className="xsl-bar" data-id="">
            <div ref={types} className="xsl-types" role="group" aria-label={zh ? '按处理进度看' : 'Show by status'}>
              {list && filtersOf(list.counts, filter).map(({ id, count }) => (
                <button key={id} type="button" aria-pressed={filter === id} onClick={() => board.look(id)}>{id && <Step status={id} />}{id ? statusName(id, zh) : zh ? '全部' : 'All'}<b>{count}</b></button>
              ))}
            </div>
            <button type="button" className="xs-link" aria-busy={reading || undefined} onClick={board.again}>{reading ? (zh ? '正在读取…' : 'Loading…') : zh ? '重新读取' : 'Reload'}</button>
          </div>

          {trouble && <p className="xsw-error" role="alert">{trouble}</p>}
          {list && !items.length && !trouble && !old && <p className="xsbt-empty">{filter ? (zh ? '这一类现在没有。' : 'Nothing here right now.') : zh ? '还没有人写过，你可以写第一条。' : 'Nothing yet. Yours can be the first.'}</p>}

          <ul className="xsbt-rows" data-old={old || undefined}>
            {items.map((item) => {
              const shown = !wide && open.includes(item.id);
              const why = failed?.id === item.id && <p className="xsw-error" role="alert">{failed.text}</p>;
              return (
                <li key={item.id} className="xsbt-row xsbt-row--said" data-id={item.id} data-on={(wide && item === on) || undefined} data-open={shown || undefined}>
                  <div className="xsbt-head">
                    <Step status={item.status} />
                    <div className="xsbt-title">
                      <button
                        type="button"
                        aria-expanded={wide ? undefined : shown}
                        aria-controls={shown ? `fb-${item.id}` : undefined}
                        onClick={({ currentTarget }) => {
                          // 苹果的浏览器点按钮不给焦点，右边那一块靠焦点知道说的是哪一条。
                          currentTarget.focus({ preventScroll: true });
                          flip(item.id);
                        }}
                      >
                        {item.title}
                      </button>
                      <p>
                        <span>{statusName(item.status, zh)}</span>
                        <span>{kindName(item.kind, zh)}</span>
                        {item.commandRef && <span className="xsbt-about">{item.commandRef}</span>}
                        <Ago at={item.createdAt} />
                      </p>
                    </div>
                    {wide ? vote(item) : <Mark name="down" />}
                  </div>
                  {/* 展开着的，按钮在里面：没有成功的原因紧挨着它写。 */}
                  {!shown && why}
                  {shown && <div id={`fb-${item.id}`} className="xsbt-talk xsbt-inline"><FeedbackTalk item={item} under>{why}{acts(item)}</FeedbackTalk></div>}
                </li>
              );
            })}
          </ul>

          {pages > 1 && (
            <nav className="xsbt-pages" aria-label={zh ? '反馈的页码' : 'Feedback pages'}>
              <button type="button" className="xs-btn xs-btn--outline" aria-disabled={page <= 1 || undefined} onClick={() => page > 1 && board.look(filter, page - 1)}>{zh ? '上一页' : 'Previous'}</button>
              <span>{zh ? `第 ${page} 页，共 ${pages} 页` : `Page ${page} of ${pages}`}</span>
              <button type="button" className="xs-btn xs-btn--outline" aria-disabled={page >= pages || undefined} onClick={() => page < pages && board.look(filter, page + 1)}>{zh ? '下一页' : 'Next'}</button>
            </nav>
          )}
        </div>
      </div>

      {wide && (
        <div className="xsl-side" onKeyDown={(event) => cross(event, on?.id)}>
          {on ? (
            <Chat id={on.id} label={on.title} tag={<em className="xsbt-state"><Step status={on.status} />{statusName(on.status, zh)}</em>} still={!acts(on)}>
              <FeedbackTalk item={on}>{acts(on)}</FeedbackTalk>
            </Chat>
          ) : <Chat id="how" label={zh ? '怎么写，查起来最快' : 'What to write'} still><HowTalk /></Chat>}
        </div>
      )}

      {writing && (
        <Write
          onClose={() => setWriting(false)}
          onSent={() => {
            setWriting(false);
            setSent(true);
            board.fresh();
          }}
        />
      )}
      {handling && (
        <Handle
          item={handling}
          onClose={() => setHandling(null)}
          onDone={(next) => {
            board.handled(handling.id, next);
            setHandling(null);
          }}
        />
      )}
    </>
  );
}
