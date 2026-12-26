import { useCallback, useEffect, useLayoutEffect, useRef, useState, type FormEvent } from 'react';
import {
  createModComment, deleteModComment, openPlatformAuthModal, togglePinModComment, usePlatformAccount,
  type ModCommentItem, type ModCommentListResponse,
} from '../../../shared/platformAccountClient';
import { Mark } from '../../launcher/Glyph';
import { Avatar } from '../Avatar';
import { readNickname, saveNickname } from '../guest';
import { useZh } from '../shell';
import { TwoStep } from '../TwoStep';
import { whyNot } from '../whyNot';
import { readComments } from './readComments';
import { Ago } from './Ago';

const LIMIT = 800;
const PAGE = 10;

/** 写到一半的留言，每个模组记一份：登录、换账号、去看别的模组，回来都还在。关掉网页就没有了。 */
const drafts = new Map<string, { text: string; reply: ModCommentItem | null }>();

function One({ comment, busy, onReply, onPin, onDelete }: { comment: ModCommentItem; busy: boolean; onReply: () => void; onPin: () => void; onDelete: () => void }) {
  const zh = useZh();
  const role = comment.authorIsOwner ? (zh ? '作者' : 'Author') : comment.authorIsOfficial ? (zh ? '星枢官方' : 'XingShu') : '';
  return (
    <li>
      <Avatar name={comment.authorName} url={comment.authorAvatarUrl} lazy />
      <div>
        <p className="xsd-talk-who">
          <strong>{comment.authorName}</strong>
          {role && <em>{role}</em>}
          {comment.isPinned && <em>{zh ? '置顶' : 'Pinned'}</em>}
          <Ago at={comment.createdAt} />
        </p>
        {comment.replyTo && <blockquote>{zh ? '回复' : 'Reply to'} {comment.replyTo.authorName}{zh ? '：' : ': '}{comment.replyTo.excerpt}</blockquote>}
        <p className="xsd-talk-text">{comment.content}</p>
        <p className="xsd-talk-acts">
          <button type="button" className="xs-link" onClick={onReply}>{zh ? '回复' : 'Reply'}</button>
          {comment.canPin && <button type="button" className="xs-link" aria-disabled={busy || undefined} onClick={onPin}>{comment.isPinned ? (zh ? '取消置顶' : 'Unpin') : zh ? '置顶' : 'Pin'}</button>}
          {comment.canDelete && <TwoStep label={zh ? '删除' : 'Delete'} sure={zh ? '确定删除？' : 'Delete it?'} busy={busy} onSure={onDelete} />}
        </p>
      </div>
    </li>
  );
}

/** 看过的留言。返回时一开始就在，页面和离开时一样高，才停得回原处；读到新的再换上。 */
const read = new Map<string, ModCommentListResponse>();

/** 留言。不登录也能留，写个昵称就行；删自己的留言靠这台设备上记着的身份。 */
export function Comments({ modId, near }: { modId: string; near: boolean }) {
  const zh = useZh();
  const { user, loaded } = usePlatformAccount();
  const mine = `${user?.id ?? ''}|${modId}`;
  const [list, setList] = useState(() => read.get(mine) ?? null);
  /** 要看第几页。还没有读到时，下面的清单是原来那一页的。 */
  const [page, setPage] = useState(list?.page ?? 1);
  const [error, setError] = useState('');
  const [text, setText] = useState(() => drafts.get(modId)?.text ?? '');
  const [name, setName] = useState(readNickname);
  const [reply, setReply] = useState(() => drafts.get(modId)?.reply ?? null);
  /** 正在发布，或者正在置顶、删除别的。 */
  const [busy, setBusy] = useState<'' | 'post' | 'change'>('');
  const [note, setNote] = useState<{ ok: boolean; text: string } | null>(null);
  const field = useRef<HTMLTextAreaElement>(null);
  const top = useRef<HTMLDivElement>(null);
  // 只认最后一次读取的结果：翻得快、换了账号，晚到的都不要。
  const turn = useRef(0);
  /** 新的清单画出来以后做什么：翻了页的回到开头，删掉一条的给焦点找个去处。 */
  const after = useRef<'' | 'turned' | 'deleted'>('');

  useEffect(() => {
    if (text || reply) drafts.set(modId, { text, reply });
    else drafts.delete(modId);
  }, [modId, text, reply]);

  const load = useCallback(async (to: number) => {
    turn.current += 1;
    const now = turn.current;
    setError('');
    setPage(to);
    try {
      let next = await readComments(modId, to, PAGE);
      // 这一页的都删掉了，看前一页。
      if (!next.items.length && to > 1) next = await readComments(modId, to - 1, PAGE);
      if (now !== turn.current) return;
      read.set(mine, next);
      setList(next);
      setPage(next.page);
    } catch (reason) {
      if (now === turn.current) setError(whyNot(reason, zh, zh ? '留言没有读到。' : 'Comments did not load.'));
    }
  }, [modId, mine, zh]);

  useEffect(() => {
    if (near) void load(read.get(mine)?.page ?? 1);
    return () => {
      turn.current += 1;
    };
  }, [near, load, mine]);

  useLayoutEffect(() => {
    const what = after.current;
    after.current = '';
    if (what === 'turned') top.current?.scrollIntoView({ block: 'start' });
    // 刚才点的按钮跟着那条留言一起没有了：接着按 Tab，从清单的开头往下走。
    if (what === 'turned' || (what === 'deleted' && (!document.activeElement || document.activeElement === document.body))) top.current?.focus({ preventScroll: true });
  }, [list]);

  const act = async (kind: 'post' | 'change', task: () => Promise<unknown>, to: number) => {
    if (busy) return false;
    setBusy(kind);
    setNote(null);
    try {
      await task();
      // 发出去就是成功了，不等清单重新读完。
      if (kind === 'post') void load(to);
      else await load(to);
      return true;
    } catch (reason) {
      setNote({ ok: false, text: whyNot(reason, zh, zh ? '没有成功，请稍后重试。' : 'That did not work. Please try again later.') });
      return false;
    } finally {
      setBusy('');
    }
  };

  const length = [...text.trim()].length;
  const send = async (event?: FormEvent) => {
    event?.preventDefault();
    if (busy) return;
    if (length < 2) {
      setNote({ ok: false, text: zh ? '留言至少要写两个字。' : 'Write at least 2 characters.' });
      field.current?.focus();
      return;
    }
    if (!user) saveNickname(name.trim());
    const sent = text.trim();
    const to = reply?.id ?? null;
    const done = await act('post', async () => {
      await createModComment(modId, { content: sent, parentId: to, guestName: user ? undefined : name.trim() });
      // 人可能已经离开了这一页：草稿在这里收掉，回来时输入框里就不会还是刚发过的那段。
      if (drafts.get(modId)?.text.trim() === sent) drafts.delete(modId);
    }, 1);
    if (!done) return;
    // 等的时候又写了别的，留着。
    setText((now) => (now.trim() === sent ? '' : now));
    setReply((now) => ((now?.id ?? null) === to ? null : now));
    setNote({ ok: true, text: zh ? '留言已发布。' : 'Comment posted.' });
  };

  const pages = list ? Math.max(1, Math.ceil(list.total / (list.pageSize || PAGE))) : 1;
  /** 没有读到新的一页时，画着的还是原来那一页。 */
  const on = error && list ? list.page : page;
  const turnTo = (to: number) => {
    if (to < 1 || to > pages) return;
    after.current = 'turned';
    void load(to);
  };

  return (
    <div className="xsd-talk">
      <form onSubmit={(event) => void send(event)}>
        {reply && (
          <p className="xsd-talk-to">
            <span>{zh ? '回复' : 'Replying to'} {reply.authorName}{zh ? '：' : ': '}{reply.content}</span>
            <button type="button" className="xsw-icon-btn" onClick={() => { setReply(null); field.current?.focus(); }} aria-label={zh ? '不回复这条了' : 'Cancel the reply'}><Mark name="close" /></button>
          </p>
        )}
        <textarea
          ref={field}
          className="xs-input"
          value={text}
          maxLength={LIMIT}
          rows={3}
          placeholder={zh ? '用着怎么样？遇到问题也可以写在这里，作者会看到。' : 'How does it work for you? The author reads this.'}
          aria-label={zh ? '写留言' : 'Write a comment'}
          onChange={(event) => setText(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === 'Enter' && (event.ctrlKey || event.metaKey) && !event.nativeEvent.isComposing) void send();
          }}
        />
        <div className="xsd-talk-send">
          {loaded && !user && (
            <>
              <input className="xs-input" value={name} maxLength={24} placeholder={zh ? '昵称，可以不写' : 'Name (optional)'} aria-label={zh ? '昵称' : 'Name'} onChange={(event) => setName(event.target.value)} />
              <button type="button" className="xs-link" onClick={() => openPlatformAuthModal('login')}>{zh ? '登录后用自己的名字留言' : 'Sign in to use your own name'}</button>
            </>
          )}
          {length > LIMIT - 100 && <small>{zh ? `还能写 ${LIMIT - length} 个字` : `${LIMIT - length} left`}</small>}
          <button type="submit" className="xs-btn xs-btn--primary" aria-disabled={Boolean(busy) || undefined} aria-busy={busy === 'post' || undefined}>{busy === 'post' ? (zh ? '正在发布…' : 'Posting…') : zh ? '发布留言' : 'Post'}</button>
        </div>
        {/* 这一行一直在，后写进去的话读屏软件才会念。 */}
        <div role="status">{note?.ok && <p className="xsd-said">{note.text}</p>}</div>
        {note && !note.ok && <p className="xsw-error" role="alert">{note.text}</p>}
      </form>

      <div ref={top} className="xsd-talk-list" tabIndex={-1} role="group" aria-label={zh ? '留言' : 'Comments'} aria-busy={(!error && (list ? page !== list.page : near)) || undefined}>
        {!list ? (
          !error && <p className="xsd-talk-none">{zh ? '正在读取留言…' : 'Loading comments…'}</p>
        ) : !list.items.length ? (
          <p className="xsd-talk-none">{zh ? '还没有人留言。' : 'No comments yet.'}</p>
        ) : (
          <ul>
            {list.items.map((comment) => (
              <One
                key={comment.id}
                comment={comment}
                busy={Boolean(busy)}
                onReply={() => {
                  setReply(comment);
                  field.current?.focus();
                }}
                onPin={() => void act('change', () => togglePinModComment(modId, comment.id), list.page)}
                onDelete={() => {
                  after.current = 'deleted';
                  void act('change', () => deleteModComment(modId, comment.id), list.page);
                }}
              />
            ))}
          </ul>
        )}
        {/* 已经显示着的留言不拿走。写在清单和翻页按钮之间：刚点的多半就是下面那两个。 */}
        {error && (
          <p className="xsd-talk-none" role="alert">
            {error}
            <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={() => { top.current?.focus({ preventScroll: true }); void load(page); }}>{zh ? '重新读取' : 'Try again'}</button>
          </p>
        )}
        {list && pages > 1 && (
          <nav className="xsd-talk-pages" aria-label={zh ? '留言翻页' : 'Comment pages'}>
            <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-disabled={on <= 1 || undefined} onClick={() => turnTo(on - 1)}>{zh ? '上一页' : 'Previous'}</button>
            <span>{on} / {pages}</span>
            <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-disabled={on >= pages || undefined} onClick={() => turnTo(on + 1)}>{zh ? '下一页' : 'Next'}</button>
          </nav>
        )}
      </div>
    </div>
  );
}
